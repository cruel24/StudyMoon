using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;

class OcrBox {
 public string Text="";public double X,Y,W,H;
 public double CX{get{return X+W/2;}}
 public double CY{get{return Y+H/2;}}
}
class OcrDoc {
 public bool Ok;
 public string Text="",RawText="",Info="";
 public List<string> Tables=new List<string>();
 // ---- V10.1 model-core additions (M1 quality + M2 chemistry + M6 fusion) ----
 public double Quality=0, QualityS=0, QualityC=0, QualityR=0, QualityN=0;
 public double Confidence=0;
 public string Decision="", DecisionLabel="";
 public bool NeedsReview=false;
 public Dictionary<string,object> Fusion=null;
 public Dictionary<string,object> QualityInfo=null;
 public Dictionary<string,object> Chem=null;
 public List<object> ChemCandidates=new List<object>();
 public List<object> ChemIssues=new List<object>();
 public string BestVariant="baseline";
 public int Passes=1;
 public string RetakeHint="";
 // ---- V10.2-M additions: recognition mode, external engine review, layout structure ----
 public string Mode="balanced", ModeLabel="均衡模式";
 public Dictionary<string,object> Structure=null;
 public Dictionary<string,object> ExternalOcr=null;
 public Dictionary<string,object> ExternalFormula=null;
 public List<object> ExternalFormulas=new List<object>();
 public Dictionary<string,object> ExternalLayout=null;
 // ---- V10.6-M additions: 外部 OCR 对照候选 / 重识别诊断 / 外部公式引擎信息 ----
 public List<object> Alternatives=new List<object>();
 public string SelectedSource="windows";
 public string ExternalEngine="";
 public string ExternalOcrError="";
 public string ExternalFormulaEngine="";
 public string ExternalFormulaError="";
 public bool ExternalForced=false;
 public bool ExternalEnhanced=false;
 public static OcrDoc Fail(string info){return new OcrDoc{Ok=false,Info=info};}
}

/// <summary>Image quality score Q = w1*S + w2*C + w3*R + w4*N (see V10 model plan §2.2).</summary>
static class OcrQuality {
 public static double Clamp(double v,double lo,double hi){return v<lo?lo:(v>hi?hi:v);}
 static double Percentile(int[] hist,long total,double p){
  long target=(long)Math.Ceiling(total*p);long acc=0;
  for(int i=0;i<256;i++){acc+=hist[i];if(acc>=target)return i;}
  return 255;
 }
 /// <summary>Assess bitmap quality. R uses the pixel dimensions; call again with wordHeight for a refined score.</summary>
 public static void Assess(Bitmap src,double medianWordHeightPx,out double s,out double c,out double r,out double n,out double q){
  s=0.5;c=0.5;r=0.5;n=0.8;q=0;
  if(src==null)return;
  int sw=Math.Min(480,Math.Max(1,src.Width)), sh=Math.Min(480,Math.Max(1,src.Height));
  if(src.Width>=src.Height && sw<src.Width) sh=Math.Max(24,(int)Math.Round(sw*(double)src.Height/src.Width));
  else if(src.Height>src.Width && sh<src.Height) sw=Math.Max(24,(int)Math.Round(sh*(double)src.Width/src.Height));
  double[] lum=new double[sw*sh];
  try{
   using(Bitmap small=new Bitmap(sw,sh,PixelFormat.Format24bppRgb)){
    using(Graphics g=Graphics.FromImage(small)){
     g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
     g.DrawImage(src,new Rectangle(0,0,sw,sh));
    }
    int[] hist=new int[256];double sum=0,sum2=0;
    for(int y=0;y<sh;y++)for(int x=0;x<sw;x++){
     Color px=small.GetPixel(x,y);double l=0.299*px.R+0.587*px.G+0.114*px.B;
     lum[y*sw+x]=l;hist[(int)Math.Max(0,Math.Min(255,l))]++;sum+=l;sum2+=l*l;
    }
    long total=(long)sw*sh;
    double p2=Percentile(hist,total,0.02),p98=Percentile(hist,total,0.98);
    double contrast=Clamp((p98-p2)/210.0,0,1);
    // clarity: variance of Laplacian on subsampled grid
    double lapSum=0,lapSq=0;long lapN=0;int dotStep=src.Width>1200?1:1;
    int step=1;
    for(int y=1;y<sh-1;y+=step)for(int x=1;x<sw-1;x+=step){
     double v=4*lum[y*sw+x]-lum[(y-1)*sw+x]-lum[(y+1)*sw+x]-lum[y*sw+x-1]-lum[y*sw+x+1];
     lapSum+=v;lapSq+=v*v;lapN++;
    }
    double lapVar=0;
    if(lapN>0){double mean=lapSum/lapN;lapVar=Math.Max(0,lapSq/lapN-mean*mean);}
    double sharp=Clamp((Math.Log10(1+lapVar)-1.0)/2.6,0,1);
    // noise/cleanliness: proportion of high local deviation pixels
    long outlier=0;
    for(int y=1;y<sh-1;y+=step)for(int x=1;x<sw-1;x+=step){
     double avg=(lum[(y-1)*sw+x]+lum[(y+1)*sw+x]+lum[y*sw+x-1]+lum[y*sw+x+1])/4.0;
     if(Math.Abs(lum[y*sw+x]-avg)>62)outlier++;
    }
    double outlierPct=lapN>0?(double)outlier/lapN:0;
    double clean=Clamp(1.0-Math.Max(0,outlierPct-0.10)*4.0,0.25,1.0);
    // effective text resolution: median OCR word height if available, else image dimensions heuristics
    double res;
    if(medianWordHeightPx>0)res=Clamp(medianWordHeightPx/20.0,0,1);
    else res=Clamp(Math.Min(src.Width/1000.0,src.Height/260.0),0,1);
    s=sharp;c=contrast;r=res;n=clean;
    q=Clamp(0.35*sharp+0.25*contrast+0.25*res+0.15*clean,0,1);
   }
  }catch{
   q=Clamp(0.35*s+0.25*c+0.25*r+0.15*n,0,1);
  }
 }
 public static string Band(double q){
  if(q>=0.85)return "直接识别";
  if(q>=0.65)return "轻度增强";
  if(q>=0.40)return "多版本增强与复核";
  return "尝试识别并提示重新截图";
 }
 public static int PassCount(double q){
  if(q>=0.85)return 1;
  if(q>=0.65)return 2;
  if(q>=0.40)return 3;
  return 2;
 }
}

static class OcrTable {
 static double Median(List<double> xs){
  if(xs.Count==0)return 0;xs.Sort();return xs[xs.Count/2];
 }
 static bool IsAsciiWordChar(char c){return (c>='a'&&c<='z')||(c>='A'&&c<='Z')||(c>='0'&&c<='9');}
 public static string JoinWords(List<OcrBox> words){
  if(words==null||words.Count==0)return "";
  var sb=new StringBuilder();
  foreach(OcrBox w in words){
   if(string.IsNullOrEmpty(w.Text))continue;
   if(sb.Length>0){
    char a=sb[sb.Length-1],b=w.Text[0];
    if(IsAsciiWordChar(a)&&IsAsciiWordChar(b))sb.Append(' ');
   }
   sb.Append(w.Text);
  }
  return sb.ToString().Trim();
 }
 static string EscapeCell(string s){
  return (s??"").Replace("|","\\|").Replace("\r"," ").Replace("\n"," ").Trim();
 }
 public static string MarkdownTable(List<List<string>> rows){
  if(rows==null||rows.Count==0)return "";
  int cols=0;foreach(var r in rows)if(r.Count>cols)cols=r.Count;
  if(cols==0)return "";
  var sb=new StringBuilder();
  for(int i=0;i<rows.Count;i++){
   var r=rows[i];
   sb.Append('|');
   for(int j=0;j<cols;j++){
    string cell=j<r.Count?r[j]:"";if(i==0&&string.IsNullOrWhiteSpace(cell))cell="列"+(j+1);
    sb.Append(' ').Append(EscapeCell(cell)).Append(" |");
   }
   sb.Append('\n');
   if(i==0){sb.Append('|');for(int j=0;j<cols;j++)sb.Append(" --- |");sb.Append('\n');}
  }
  return sb.ToString().TrimEnd('\n');
 }
 static List<string> ToCells(List<OcrBox> rowWords,double threshold){
  var cells=new List<List<OcrBox>>();
  var cur=new List<OcrBox>();
  foreach(OcrBox w in rowWords){
   if(cur.Count>0){
    OcrBox prev=cur[cur.Count-1];double gap=w.X-(prev.X+prev.W);
    if(gap>threshold){cells.Add(cur);cur=new List<OcrBox>();}
   }
   cur.Add(w);
  }
  if(cur.Count>0)cells.Add(cur);
  var res=new List<string>();
  foreach(var c in cells)res.Add(JoinWords(c));
  return res;
 }
 // Rebuild grid from raw word boxes (used by OCR and by tests).
 public static void Build(List<OcrBox> words,out string text,out List<string> tables){
  tables=new List<string>();text="";
  if(words==null||words.Count==0)return;
  var valid=words.Where(w=>w!=null&&!string.IsNullOrEmpty(w.Text)&&!string.IsNullOrWhiteSpace(w.Text)).ToList();
  if(valid.Count==0)return;
  var hs=valid.Select(w=>Math.Max(4.0,w.H)).ToList();double mh=Math.Max(6.0,Median(hs));
  // 1. cluster by vertical center into visual rows
  var sorted=valid.OrderBy(w=>w.CY).ThenBy(w=>w.X).ToList();
  var rows=new List<List<OcrBox>>();var centers=new List<double>();
  foreach(OcrBox w in sorted){
   int target=-1;
   for(int i=rows.Count-1;i>=0&&i>=rows.Count-3;i--){if(Math.Abs(w.CY-centers[i])<=mh*0.62){target=i;break;}}
   if(target<0){rows.Add(new List<OcrBox>{w});centers.Add(w.CY);}
   else{rows[target].Add(w);centers[target]=(centers[target]*0.8+w.CY*0.2);}
  }
  for(int i=0;i<rows.Count;i++)rows[i]=rows[i].OrderBy(w=>w.X).ToList();
  // 2. split each row into cells by wide horizontal gaps
  double gap=Math.Max(mh*1.2,16.0);
  var rowCells=new List<List<string>>();
  foreach(var r in rows)rowCells.Add(ToCells(r,gap));
  int n=rows.Count;
  var tableAt=new Dictionary<int,List<List<string>>>();
  var consumed=new bool[n];
  int idx=0;
  while(idx<n){
   if(rowCells[idx].Count<2){idx++;continue;}
   int start=idx;while(idx<n&&rowCells[idx].Count>=2)idx++;
   int end=idx; // exclusive
   int count=end-start;if(count<2)continue;
   // 3. cluster left edges of cells
   var pts=new List<KeyValuePair<double,string>>();
   for(int r=start;r<end;r++){
    // re-derive cell left x from row words to align columns
    var lefts=CellLefts(rows[r],gap,rowCells[r].Count);
    for(int c=0;c<rowCells[r].Count&&c<lefts.Count;c++)pts.Add(new KeyValuePair<double,string>(lefts[c],rowCells[r][c]));
   }
   pts.Sort((a,b)=>a.Key.CompareTo(b.Key));
   var colCenters=new List<double>();
   var colSums=new List<double>();var colCounts=new List<int>();
   foreach(var p in pts){
    if(colCenters.Count>0&&p.Key-colCenters[colCenters.Count-1]<=Math.Max(mh*0.9,14.0)){
     colSums[colSums.Count-1]+=p.Key;colCounts[colCounts.Count-1]++;colCenters[colCenters.Count-1]=colSums[colSums.Count-1]/colCounts[colCounts.Count-1];
    }else{colCenters.Add(p.Key);colSums.Add(p.Key);colCounts.Add(1);}
   }
   int cols=colCenters.Count;if(cols<2)continue;
   // 4. build grid rows by nearest column center
   var grid=new List<List<string>>();int multi=0;
   for(int r=start;r<end;r++){
    var row=new List<string>();for(int c=0;c<cols;c++)row.Add("");
    var lefts=CellLefts(rows[r],gap,rowCells[r].Count);
    for(int c=0;c<rowCells[r].Count&&c<lefts.Count;c++){
     int best=0;double bd=double.MaxValue;
     for(int k=0;k<cols;k++){double dd=Math.Abs(lefts[c]-colCenters[k]);if(dd<bd){bd=dd;best=k;}}
     if(row[best].Length==0)row[best]=rowCells[r][c];else row[best]=row[best]+" "+rowCells[r][c];
    }
    int filled=row.Count(x=>!string.IsNullOrWhiteSpace(x));if(filled>=2)multi++;
    grid.Add(row);
   }
   if(cols<2||multi<2)continue;
   // acceptance: at least half the rows span two or more columns
   if(multi*2<count)continue;
   // 稀疏网格多数是“题号+题干一行、选项一行”这类版式，并非真正表格；按普通文本行输出，避免题干被 Markdown 表格吞掉或生成“列3/列4”占位表头
   if(cols>=3){
    int filledTotal=0;
    foreach(var row in grid)foreach(var cell in row)if(!string.IsNullOrWhiteSpace(cell))filledTotal++;
    if(filledTotal*5<=count*cols*3)continue;
   }
   tableAt[start]=grid;for(int r=start;r<end;r++)consumed[r]=true;
  }
  // 5. assemble text + markdown tables
  var outText=new StringBuilder();var seenTable=new HashSet<int>();
  for(int r=0;r<n;r++){
   if(consumed[r]){
    if(tableAt.ContainsKey(r)&&!seenTable.Contains(r)){
     if(outText.Length>0)outText.Append('\n');
     outText.Append(MarkdownTable(tableAt[r]));
     seenTable.Add(r);
    }
    continue;
   }
   string line=rowCells[r]!=null&&rowCells[r].Count>0?string.Join(" ",rowCells[r].ToArray()):JoinWords(rows[r]);
   if(line.Length==0)continue;
   if(outText.Length>0)outText.Append('\n');
   outText.Append(line);
  }
  foreach(var kv in tableAt.OrderBy(k=>k.Key))tables.Add(MarkdownTable(kv.Value));
  text=outText.ToString();
 }
 static List<double> CellLefts(List<OcrBox> words,double threshold,int expected){
  // compute left x of each cell; keeps same gap rule as ToCells
  var res=new List<double>();
  if(words==null||words.Count==0)return res;
  res.Add(words[0].X);
  for(int i=1;i<words.Count;i++){
   double g=words[i].X-(words[i-1].X+words[i-1].W);
   if(g>threshold)res.Add(words[i].X);
  }
  return res;
 }
 // Parse CSV (quotes supported) into a Markdown table.
 public static string FromCsv(string csv){
  var rows=ParseCsv(csv);if(rows.Count==0)return "";
  return MarkdownTable(rows);
 }
 public static List<List<string>> ParseCsv(string csv){
  var rows=new List<List<string>>();if(string.IsNullOrEmpty(csv))return rows;
  var field=new StringBuilder();var row=new List<string>();bool quote=false;
  for(int i=0;i<csv.Length;i++){
   char c=csv[i];
   if(quote){
    if(c=='"'){if(i+1<csv.Length&&csv[i+1]=='"'){field.Append('"');i++;}else quote=false;}
    else field.Append(c);
   }else{
    if(c=='"')quote=true;
    else if(c==','){row.Add(field.ToString().Trim());field.Length=0;}
    else if(c=='\r'){}
    else if(c=='\n'){row.Add(field.ToString().Trim());field.Length=0;if(row.Any(x=>x.Length>0))rows.Add(row);row=new List<string>();}
    else field.Append(c);
   }
  }
  if(field.Length>0||row.Count>0){row.Add(field.ToString().Trim());if(row.Any(x=>x.Length>0))rows.Add(row);}
  return rows;
 }
}

static class OcrReader {
 static Task<T> WaitFor<T>(IAsyncOperation<T> op){
  var t=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
  op.Completed=(o,s)=>{try{t.TrySetResult(o.GetResults());}catch(Exception e){t.TrySetException(e);}};
  return t.Task;
 }
 class PassResult {
  public bool ok; public string text="",raw="",err="",variant="baseline";
  public bool external=false; public double extConf=0.9;
  public List<OcrBox> boxes=new List<OcrBox>(); public List<string> tables=new List<string>();
  public int chars=0; public double m1=0; public Dictionary<string,object> chem=null; public int chemCount=0; public double chemMin=0;
  public string source="windows",engine="Windows OCR"; public double score=0;
 }
 public static bool Available{
  get{
   try{var langs=OcrEngine.AvailableRecognizerLanguages;return langs!=null&&langs.Count>0;}
   catch{return false;}
  }
 }
 public static string LanguageInfo(){
  try{
   var langs=OcrEngine.AvailableRecognizerLanguages;
   var sb=new StringBuilder();
   foreach(Language l in langs){if(sb.Length>0)sb.Append(", ");sb.Append(l.LanguageTag);}
   return sb.Length==0?"未安装 OCR 语言包":sb.ToString();
  }catch(Exception ex){return "不可用："+ex.Message;}
 }
 static double Clamp(double v,double lo,double hi){return v<lo?lo:(v>hi?hi:v);}

 // Build a scaled / grey / contrast-styled variant. mode 0 baseline, 1 light, 2 strong, 3 invert (dark-theme screenshots).
 static Bitmap PrepareVariant(Bitmap src,int mode){
  int w=src.Width,h=src.Height;double longSide=Math.Max(w,h),scale=1;
  if(mode==0){
   if(longSide<1100)scale=Math.Min(1.8,1300/longSide);
   else if(longSide>2600)scale=2600/longSide;
  }else if(mode==1){
   if(longSide<1500)scale=Math.Min(2.0,1500/longSide);
   else if(longSide>2600)scale=2600/longSide;
  }else if(mode==2){
   if(longSide<2100)scale=Math.Min(2.2,2100/longSide);
   else if(longSide>2800)scale=2800/longSide;
  }else{
   if(longSide<1500)scale=Math.Min(2.0,1500/longSide);
   else if(longSide>2600)scale=2600/longSide;
  }
  int nw=Math.Max(1,(int)Math.Round(w*scale)),nh=Math.Max(1,(int)Math.Round(h*scale));
  Bitmap bmp=new Bitmap(nw,nh,PixelFormat.Format24bppRgb);
  using(var g=Graphics.FromImage(bmp)){
   g.Clear(Color.White);g.InterpolationMode=InterpolationMode.HighQualityBicubic;
   g.PixelOffsetMode=PixelOffsetMode.HighQuality;
   if(mode==0){g.DrawImage(src,new Rectangle(0,0,nw,nh));}
   else{
    ColorMatrix cm;
    if(mode==3){
     // 深色模式截图（黑底白字）：反转为白底黑字并提升对比度，Windows OCR 对浅字暗底识别率很低
     float c=1.32f; float off=0.5f+0.5f*c;
     cm=new ColorMatrix(new float[][]{
      new float[]{-0.299f*c,-0.299f*c,-0.299f*c,0,0},
      new float[]{-0.587f*c,-0.587f*c,-0.587f*c,0,0},
      new float[]{-0.114f*c,-0.114f*c,-0.114f*c,0,0},
      new float[]{0,0,0,1,0},
      new float[]{off,off,off,0,1}
     });
    }else{
     float c=mode==1?1.22f:1.45f; float b=mode==1?0.02f:-0.02f;
     cm=new ColorMatrix(new float[][]{
      new float[]{0.299f*c,0.299f*c,0.299f*c,0,0},
      new float[]{0.587f*c,0.587f*c,0.587f*c,0,0},
      new float[]{0.114f*c,0.114f*c,0.114f*c,0,0},
      new float[]{0,0,0,1,0},
      new float[]{(0.5f-0.5f*c)+b,(0.5f-0.5f*c)+b,(0.5f-0.5f*c)+b,0,1}
     });
    }
    using(ImageAttributes ia=new ImageAttributes()){
     ia.SetColorMatrix(cm,ColorMatrixFlag.Default,ColorAdjustType.Bitmap);
     g.DrawImage(src,new Rectangle(0,0,nw,nh),0,0,w,h,GraphicsUnit.Pixel,ia);
    }
   }
  }
  return bmp;
 }

 static OcrDoc RecognizeFileRaw(string path){
  OcrEngine engine=null;
  try{
   var langs=OcrEngine.AvailableRecognizerLanguages;
   if(langs!=null){
    Language zh=null;
    foreach(Language l in langs){if(l.LanguageTag.StartsWith("zh",StringComparison.OrdinalIgnoreCase)){zh=l;break;}}
    if(zh!=null)engine=OcrEngine.TryCreateFromLanguage(zh);
   }
   if(engine==null)engine=OcrEngine.TryCreateFromUserProfileLanguages();
   if(engine==null)return OcrDoc.Fail("系统 OCR 不可用：请到 Windows 设置 → 时间和语言 → 语言中安装中文或英文语言包。");
   StorageFile file=WaitFor(StorageFile.GetFileFromPathAsync(path)).Result;
   var doc=new OcrDoc{Ok=true};
   using(var stream=WaitFor(file.OpenAsync(FileAccessMode.Read)).Result){
    BitmapDecoder decoder=WaitFor(BitmapDecoder.CreateAsync(stream)).Result;
    using(SoftwareBitmap bmp=WaitFor(decoder.GetSoftwareBitmapAsync()).Result){
     OcrResult result=WaitFor(engine.RecognizeAsync(bmp)).Result;
     var boxes=new List<OcrBox>();
     if(result!=null&&result.Lines!=null){
      foreach(OcrLine line in result.Lines){
       if(line==null)continue;
       foreach(OcrWord word in line.Words){
        if(word==null||string.IsNullOrEmpty(word.Text))continue;
        boxes.Add(new OcrBox{Text=word.Text,X=word.BoundingRect.X,Y=word.BoundingRect.Y,W=word.BoundingRect.Width,H=word.BoundingRect.Height});
       }
      }
      doc.RawText=result.Text??"";
     }
     string text;List<string> tables;
     OcrTable.Build(boxes,out text,out tables);
     if(string.IsNullOrWhiteSpace(text))text=doc.RawText;
     doc.Text=text??"";doc.Tables=tables;
     // keep boxes serialized in ExtraFields via RawText? We need them in caller; store on doc via local static table is awkward.
     // Encode boxes in a companion field using a private map keyed by doc instance.
     BoxStore.Add(doc,boxes);
    }
   }
   return doc;
  }catch(Exception ex){return OcrDoc.Fail("OCR 识别失败："+ex.Message);}
 }
 static readonly System.Runtime.CompilerServices.ConditionalWeakTable<OcrDoc,List<OcrBox>> BoxStore=new System.Runtime.CompilerServices.ConditionalWeakTable<OcrDoc,List<OcrBox>>();

 static int NonWsLen(string s){if(s==null)return 0;int n=0;foreach(char c in s)if(!char.IsWhiteSpace(c))n++;return n;}
 static double Median(List<double> xs){if(xs==null||xs.Count==0)return 0;xs.Sort();return xs[xs.Count/2];}
 static string NormCmp(string s){
  if(s==null)return "";StringBuilder sb=new StringBuilder();
  foreach(char c in s){if(char.IsLetterOrDigit(c)||c=='['||c==']'||c=='('||c==')'||c=='+'||c=='-'||c=='^')sb.Append(c);}
  return sb.ToString();
 }
 // bigram Jaccard similarity (0..1) between two OCR outputs
 static double TextSimilarity(string a,string b){
  string x=NormCmp(a),y=NormCmp(b);
  if(x.Length==0||y.Length==0)return 0;
  if(x==y)return 1.0;
  HashSet<string> sa=new HashSet<string>(),sb=new HashSet<string>();
  for(int i=0;i+1<x.Length;i++)sa.Add(x.Substring(i,2));
  for(int i=0;i+1<y.Length;i++)sb.Add(y.Substring(i,2));
  if(sa.Count==0||sb.Count==0)return x==y?1:0;
  int inter=0;foreach(string g in sa)if(sb.Contains(g))inter++;
  int uni=sa.Count+sb.Count-inter;
  return uni>0?(double)inter/uni:0;
 }

 static Dictionary<string,object> QualityMap(double q,double s,double c,double r,double n){
  Dictionary<string,object> m=new Dictionary<string,object>();
  m["Q"]=Math.Round(q,3);m["S"]=Math.Round(s,3);m["C"]=Math.Round(c,3);m["R"]=Math.Round(r,3);m["N"]=Math.Round(n,3);
  m["band"]=OcrQuality.Band(q);m["thresholds"]="Q≥0.85 直接识别；0.65–0.85 轻度增强；0.40–0.65 多版本复核；<0.40 提示重截";
  return m;
 }

 public static OcrDoc ReadBitmap(Bitmap src){ return ReadBitmapEx(src,false,false,false); }

 // 单独重跑一次指定预处理变体；用于首轮所有变体均未出字时的自愈重试
 static PassResult RunVariantRetry(Bitmap src,string work,int mode,string label){
  PassResult pr=new PassResult();pr.variant=label;
  try{
   string fp=Path.Combine(work,"retry_"+mode+".png");
   using(Bitmap prep=PrepareVariant(src,mode))prep.Save(fp,ImageFormat.Png);
   OcrDoc raw=Task.Run(()=>RecognizeFileRaw(fp)).Result;
   if(raw!=null&&raw.Ok){
    pr.ok=true;pr.text=raw.Text??"";pr.raw=raw.RawText??"";pr.tables=raw.Tables??new List<string>();
    List<OcrBox> bx;if(BoxStore.TryGetValue(raw,out bx)&&bx!=null)pr.boxes=bx;
    pr.chars=NonWsLen(pr.text);
    pr.chem=ChemParser.AnalyzeText(pr.text,0.8);
    Dictionary<string,object> cs=MiniJson.Obj(pr.chem.ContainsKey("summary")?pr.chem["summary"]:null);
    pr.chemCount=cs!=null&&cs.ContainsKey("count")?(int)Convert.ToInt64(cs["count"]):0;
    pr.chemMin=cs!=null&&cs.ContainsKey("minScore")?(double)Convert.ToDouble(cs["minScore"],CultureInfo.InvariantCulture):0;
   }else{pr.ok=false;pr.err=raw!=null?raw.Info:"OCR 失败";}
  }catch(Exception ex){pr.ok=false;pr.err=ex.Message;}
  return pr;
 }

 // V10.6-M：forceExternal/forceFormula/forceEnhance 来自截图窗口「外部增强重识别」等明确用户动作，
 // 允许在轻量模式下临时调用已配置的外部引擎；普通自动识别仍严格遵守三档策略。
 public static OcrDoc ReadBitmapEx(Bitmap src,bool forceExternal,bool forceFormula,bool forceEnhance){
  if(src==null)return OcrDoc.Fail("没有可识别的图片");
  RecognitionPolicy policy=RecognitionPolicy.Load(null);
  try{if(App.Store!=null)policy=RecognitionPolicy.Load(App.Store);}catch{policy=RecognitionPolicy.Load(null);}
  string work=Path.Combine(Path.GetTempPath(),"sm_ocr_"+Guid.NewGuid().ToString("N"));
  try{
   Directory.CreateDirectory(work);
   double qs,qc,qr,qn,q0;
   double dummyW=0;
   OcrQuality.Assess(src,dummyW,out qs,out qc,out qr,out qn,out q0);
   int passCount=Math.Min(policy.MaxOcrPasses,OcrQuality.PassCount(q0));
   if(passCount<1)passCount=1;
   string[] names=new string[]{"baseline","light","strong","invert"};
   List<PassResult> passes=new List<PassResult>();
   int initialPasses=passCount;
   for(int round=0;round<2;round++){
    int fromMode=round==0?0:initialPasses;
    int toMode=round==0?initialPasses:names.Length;
    if(round==1){
     int maxChars=0;foreach(PassResult p0 in passes){if(p0.ok&&p0.chars>maxChars)maxChars=p0.chars;}
     if(maxChars>=3)break; // 已识别到可用文字，无需追加变体
    }
    for(int mode=fromMode;mode<toMode;mode++){
     string fp=Path.Combine(work,"v"+mode+".png");
     try{
      using(Bitmap prep=PrepareVariant(src,mode))prep.Save(fp,ImageFormat.Png);
      OcrDoc raw=Task.Run(()=>RecognizeFileRaw(fp)).Result;
      PassResult pr=new PassResult();pr.variant=names[mode];
      if(raw!=null&&raw.Ok){
       pr.ok=true;pr.text=raw.Text??"";pr.raw=raw.RawText??"";pr.tables=raw.Tables??new List<string>();
       List<OcrBox> bx;if(BoxStore.TryGetValue(raw,out bx)&&bx!=null)pr.boxes=bx;
       pr.chars=NonWsLen(pr.text);
       pr.chem=ChemParser.AnalyzeText(pr.text,0.8);
       Dictionary<string,object> cs=MiniJson.Obj(pr.chem.ContainsKey("summary")?pr.chem["summary"]:null);
       pr.chemCount=cs!=null&&cs.ContainsKey("count")?(int)Convert.ToInt64(cs["count"]):0;
       pr.chemMin=cs!=null&&cs.ContainsKey("minScore")?(double)Convert.ToDouble(cs["minScore"],CultureInfo.InvariantCulture):0;
      }else{pr.ok=false;pr.err=raw!=null?raw.Info:"OCR 失败";}
      passes.Add(pr);
     }catch(Exception ex){PassResult pr=new PassResult();pr.ok=false;pr.variant=names[mode];pr.err=ex.Message;passes.Add(pr);}
    }
   }
   passCount=passes.Count;
   // ---- V10.6-M optional external OCR engine ----
   // 修复旧版两个体验问题：1) 均衡模式配置外部 OCR 后只在低质量时调用，真实外部库几乎用不上；
   // 2) 外部 OCR 只发送原图，低清晰度截图送过去仍然糊。现在外部优先模式下始终调用，并在
   // 低质量或用户强制重识别时发送增强版本；结果与系统 OCR 同时保留为可切换对照候选。
   string extB64=null; Dictionary<string,object> extOcrRes=null; string extOcrErr="";
   string extUrl=EngineClient.Url(policy,"ocr");
   bool extConfigured=((policy.UseExternalOcr&&extUrl.Length>0)||(forceExternal&&extUrl.Length>0));
   if(extConfigured){
    bool winAny=false;int winCharsBefore=0;
    foreach(PassResult pr in passes){if(pr.ok){winAny=true;if(pr.chars>winCharsBefore)winCharsBefore=pr.chars;}}
    bool onDemand=forceExternal||(policy.Mode=="high")||policy.ExternalOcrPriority||!winAny||q0<0.65||winCharsBefore<12;
    if(onDemand){
     try{
      int extVariantMode=(q0<0.65||forceEnhance)?(q0<0.40?2:1):0;
      extB64=ToBase64PngVariant(src,extVariantMode);
      // 外部服务刚启动时首次加载模型可能需要 8–15 秒；放宽超时并在连接失败时短暂重试一次
      extOcrRes=EngineClient.Ocr(App.Store,extB64,policy.Mode,forceExternal?30000:20000);
      bool extFirstOk=extOcrRes!=null&&extOcrRes.ContainsKey("ok")&&extOcrRes["ok"] is bool&&(bool)extOcrRes["ok"]&&extOcrRes.ContainsKey("text")&&!string.IsNullOrWhiteSpace(Convert.ToString(extOcrRes["text"],CultureInfo.InvariantCulture));
      long firstLatency=extOcrRes!=null&&extOcrRes.ContainsKey("latencyMs")?Convert.ToInt64(extOcrRes["latencyMs"],CultureInfo.InvariantCulture):99999;
      if(!extFirstOk&&!forceExternal&&firstLatency<2500)
      {
       System.Threading.Thread.Sleep(700);
       extOcrRes=EngineClient.Ocr(App.Store,extB64,policy.Mode,20000);
      }
      if(extOcrRes!=null&&extOcrRes.ContainsKey("ok")&&(bool)extOcrRes["ok"]){
       string etext=extOcrRes.ContainsKey("text")?Convert.ToString(extOcrRes["text"],CultureInfo.InvariantCulture):"";
       if(!string.IsNullOrWhiteSpace(etext)){
        PassResult pr=new PassResult();pr.variant="external";pr.external=true;pr.source="external";pr.ok=true;pr.text=etext;pr.raw=etext;
        pr.engine=extOcrRes.ContainsKey("engine")&&Convert.ToString(extOcrRes["engine"]).Length>0?Convert.ToString(extOcrRes["engine"]):"外部 OCR";
        pr.tables=ExtractStringList(extOcrRes,"tables");
        double ec=0.9;
        if(extOcrRes.ContainsKey("confidence")){try{ec=Convert.ToDouble(extOcrRes["confidence"],CultureInfo.InvariantCulture);}catch{ec=0.9;}}
        pr.extConf=Clamp(ec,0.3,0.99);
        pr.boxes=ParseExternalBoxes(extOcrRes);
        pr.chars=NonWsLen(pr.text);pr.chem=ChemParser.AnalyzeText(pr.text,0.8);
        Dictionary<string,object> cs=MiniJson.Obj(pr.chem.ContainsKey("summary")?pr.chem["summary"]:null);
        pr.chemCount=cs!=null&&cs.ContainsKey("count")?(int)Convert.ToInt64(cs["count"]):0;
        pr.chemMin=cs!=null&&cs.ContainsKey("minScore")?(double)Convert.ToDouble(cs["minScore"],CultureInfo.InvariantCulture):0;
        passes.Add(pr);
       }else{extOcrErr="外部 OCR 返回了空文本";}
      }else{extOcrErr=extOcrRes!=null&&extOcrRes.ContainsKey("error")?Convert.ToString(extOcrRes["error"],CultureInfo.InvariantCulture):"外部 OCR 未返回有效结果";}
     }catch(Exception ex){extOcrErr=ex.Message;extOcrRes=new Dictionary<string,object>{{"ok",false},{"error",ex.Message}};}
    }
   }
   bool anyWindowText=false;foreach(PassResult p0 in passes){if(p0.ok&&p0.chars>0){anyWindowText=true;break;}}
   if(!anyWindowText){
    // 首次调用 Windows OCR 偶发整体返回空（引擎初始化/COM 尚未就绪），稍等后重跑原图与反色变体各一次
    System.Threading.Thread.Sleep(350);
    passes.Add(RunVariantRetry(src,work,0,"baseline-retry"));
    bool retryOk=false;foreach(PassResult p0 in passes){if(p0.ok&&p0.chars>0){retryOk=true;break;}}
    if(!retryOk)passes.Add(RunVariantRetry(src,work,3,"invert-retry"));
   }
   PassResult winBest=null,extBest=null;
   foreach(PassResult pr in passes){
    if(!pr.ok)continue;
    if(pr.external){if(extBest==null||ScorePass(pr,false,0)>ScorePass(extBest,false,0))extBest=pr;}
    else{if(winBest==null||ScorePass(pr,false,0)>ScorePass(winBest,false,0))winBest=pr;}
   }
   int winChars=winBest!=null?winBest.chars:0;
   PassResult best=null;double bestRank=-1;int okCount=0;
   foreach(PassResult pr in passes){
    if(!pr.ok)continue;okCount++;
    pr.score=ScorePass(pr,policy.ExternalOcrPriority,winChars);
    if(pr.score>bestRank){bestRank=pr.score;best=pr;}
   }
   if(best==null||(best.chars==0&&best.text.Trim().Length==0)){
    string err=passes.Count>0&&!passes[0].ok?passes[0].err:"未识别到文字，请重新截图或让文字更清晰";
    OcrDoc fail=OcrDoc.Fail(err);fail.Quality=Math.Round(q0,3);fail.Passes=passCount;
    fail.Mode=policy.Mode;fail.ModeLabel=policy.ModeLabel;fail.ExternalOcr=extOcrRes;fail.ExternalOcrError=extOcrErr;
    fail.ExternalForced=forceExternal;return fail;
   }
   // refined resolution using median word box height
   List<double> hs=new List<double>();foreach(OcrBox b in best.boxes)hs.Add(Math.Max(4,b.H));
   double medH=Median(hs);
   OcrQuality.Assess(src,medH,out qs,out qc,out qr,out qn,out q0);
   double agreement=1.0;int compared=0;double sumSim=0;
   foreach(PassResult pr in passes){if(pr.ok&&pr!=best&&pr.chars>0){sumSim+=TextSimilarity(best.text,pr.text);compared++;}}
   if(compared>0)agreement=sumSim/compared;
   bool extOk=extBest!=null;double extConf=extOk?extBest.extConf:0;
   double charFactor=Clamp(best.chars/60.0,0,1);
   double winM1=Clamp(0.52+0.22*charFactor+0.16*q0+0.10*agreement-(q0<0.4?0.12:0),0.15,0.98);
   double m1;
   if(best.external)m1=Clamp(0.70*best.extConf+0.18*(0.55+0.45*q0)+0.12*agreement-(q0<0.4?0.08:0),0.15,0.985);
   else if(extOk)m1=Clamp(winM1*0.82+0.18*extConf,0.15,0.985);
   else m1=winM1;
   Dictionary<string,object> chem=best.chem??ChemParser.AnalyzeText(best.text,0.8);
   Dictionary<string,object> csum=MiniJson.Obj(chem.ContainsKey("summary")?chem["summary"]:null);
   bool hasChem=csum!=null&&csum.ContainsKey("hasChemistry")&&(bool)csum["hasChemistry"];
   double chemMin=csum!=null&&csum.ContainsKey("minScore")?Convert.ToDouble(csum["minScore"],CultureInfo.InvariantCulture):m1;
   // ---- V10.6-M optional external formula engine ----
   Dictionary<string,object> extFormula=null;List<object> extFormulas=new List<object>();double extFormulaConf=0;string extFormulaErr="";
   bool looksFormula=forceFormula||LooksFormula(best.text,hasChem);
   bool allowExtFormula=(EngineClient.Url(policy,"formula").Length>0)&&(forceFormula||(policy.UseExternalFormula&&policy.Mode!="light"&&policy.FormulaReview));
   if(allowExtFormula&&looksFormula){
    try{
     if(extB64==null)extB64=ToBase64PngVariant(src,q0<0.75?1:0);
     Dictionary<string,object> fr=EngineClient.Formula(App.Store,extB64,best.text,forceFormula?20000:15000);
     if(fr!=null&&fr.ContainsKey("ok")&&(bool)fr["ok"]){
      extFormula=fr;
      if(fr.ContainsKey("formulas")&&fr["formulas"] is List<object>){
       double sum=0;int cnt=0;
       foreach(object fo in (List<object>)fr["formulas"]){
        Dictionary<string,object> fm=MiniJson.Obj(fo);if(fm==null)continue;
        Dictionary<string,object> fm2=new Dictionary<string,object>(fm);
        if(!fm2.ContainsKey("source")||Convert.ToString(fm2["source"]).Length==0)fm2["source"]="external-formula";
        if(!fm2.ContainsKey("original")||Convert.ToString(fm2["original"]).Length==0)fm2["original"]=best.text.Trim();
        extFormulas.Add(fm2);cnt++;
        double fc=0.85;if(fm2.ContainsKey("confidence")){try{fc=Convert.ToDouble(fm2["confidence"],CultureInfo.InvariantCulture);}catch{fc=0.85;}}
        fc=Clamp(fc,0.3,0.99);sum+=fc;
       }
       if(cnt>0)extFormulaConf=sum/cnt;
      }
     }else{extFormulaErr=fr!=null&&fr.ContainsKey("error")?Convert.ToString(fr["error"],CultureInfo.InvariantCulture):"外部公式引擎未返回有效结果";}
    }catch(Exception ex){extFormulaErr=ex.Message;}
   }
   List<Dictionary<string,object>> inputs=new List<Dictionary<string,object>>();
   string primaryLabel=best.external?"M1 外部 OCR":"M1 Windows OCR";
   if(hasChem){
    inputs.Add(ModelFusion.Input("M1",primaryLabel,0.28,m1));
    if(extOk&&!best.external)inputs.Add(ModelFusion.Input("M1E","M1 外部 OCR 复核",0.18,extConf));
    if(extOk&&best.external&&winBest!=null)inputs.Add(ModelFusion.Input("M1W","M1 Windows OCR 对照",0.12,winM1));
    inputs.Add(ModelFusion.Input("M2","M2 化学表达式解析器",0.25,chemMin));
   }else{
    inputs.Add(ModelFusion.Input("M1",primaryLabel,0.30,m1));
    if(extOk&&!best.external)inputs.Add(ModelFusion.Input("M1E","M1 外部 OCR 复核",0.18,extConf));
    if(extOk&&best.external&&winBest!=null)inputs.Add(ModelFusion.Input("M1W","M1 Windows OCR 对照",0.12,winM1));
   }
   if(extFormulaConf>0)inputs.Add(ModelFusion.Input("M2F","M2 外部公式引擎",0.15,extFormulaConf));
   Dictionary<string,object> fb=null;try{fb=App.Store!=null?ModelFusion.LoadFeedback(App.Store):new Dictionary<string,object>();}catch{fb=new Dictionary<string,object>();}
   Dictionary<string,object> fusion=ModelFusion.Fuse(inputs,fb);
   double conf=fusion.ContainsKey("confidence")?Convert.ToDouble(fusion["confidence"],CultureInfo.InvariantCulture):m1;
   string decision=fusion.ContainsKey("decision")?Convert.ToString(fusion["decision"]):"mark";
   string decisionLabel=fusion.ContainsKey("decisionLabel")?Convert.ToString(fusion["decisionLabel"]):"";
   bool chemNeeds=csum!=null&&csum.ContainsKey("needsConfirm")&&(bool)csum["needsConfirm"];
   List<object> cands=new List<object>(),issues=new List<object>();
   int segCount=0;
   if(chem.ContainsKey("segments")){
    foreach(object so in chem["segments"] as List<object>){
     Dictionary<string,object> sm=MiniJson.Obj(so);if(sm==null)continue;segCount++;
     if(sm.ContainsKey("candidates")&&sm["candidates"] is List<object>){
      foreach(object co in (List<object>)sm["candidates"]){
       Dictionary<string,object> cm=MiniJson.Obj(co);if(cm==null)continue;
       Dictionary<string,object> c2=new Dictionary<string,object>(cm);
       c2["segmentOriginal"]=sm.ContainsKey("original")?sm["original"]:"";c2["segmentLatex"]=sm.ContainsKey("latex")?sm["latex"]:"";
       cands.Add(c2);
      }
     }
     if(sm.ContainsKey("issues")&&sm["issues"] is List<object>){
      foreach(object io in (List<object>)sm["issues"]){
       Dictionary<string,object> im=MiniJson.Obj(io);if(im==null)continue;
       Dictionary<string,object> i2=new Dictionary<string,object>(im);
       i2["segmentOriginal"]=sm.ContainsKey("original")?sm["original"]:"";
       issues.Add(i2);
      }
     }
    }
   }
   bool retake=q0<0.40;
   // ---- V10.6-M: 外部 OCR 结果对照候选（最佳系统 OCR vs 最佳外部 OCR，供截图窗口一键切换） ----
   List<object> alternatives=new List<object>();
   PassResult altOther=null;
   if(best.external)altOther=winBest;else altOther=extBest;
   if(altOther!=null&&altOther.chars>0){
    double sim=TextSimilarity(best.text,altOther.text);
    if(sim<0.995){
     alternatives.Add(AltMap(best,true,q0,winM1));
     alternatives.Add(AltMap(altOther,false,q0,winM1));
    }
   }
   if(alternatives.Count==0)alternatives.Add(AltMap(best,true,q0,winM1));
   // ---- layout / question structure (local rules + optional external layout engine) ----
   Dictionary<string,object> structure=QuestionAnalyzer.Analyze(best.text);
   Dictionary<string,object> extLayout=null;bool layoutExternal=false;
   if((policy.UseExternalLayout||forceExternal)&&EngineClient.Url(policy,"layout").Length>0){
    try{
     List<object> boxMaps=BoxesToMaps(best.boxes);
     Dictionary<string,object> lr=EngineClient.Layout(App.Store,best.text,boxMaps,8000);
     if(lr!=null&&lr.ContainsKey("ok")&&(bool)lr["ok"]){
      extLayout=lr;layoutExternal=true;
      foreach(string k in new string[]{"stem","options","optionsCount","userAnswer","correctAnswer","analysis","knowledgePoints","commonMistakes","derivedQuestions","formulas","structureSummary"}){
       if(lr.ContainsKey(k))structure[k]=lr[k];
      }
     }
    }catch{ }
   }
   OcrDoc doc=new OcrDoc();
   doc.Ok=true;doc.Text=best.text;doc.RawText=best.raw;doc.Tables=best.tables;
   doc.Quality=Math.Round(q0,3);doc.QualityS=Math.Round(qs,3);doc.QualityC=Math.Round(qc,3);doc.QualityR=Math.Round(qr,3);doc.QualityN=Math.Round(qn,3);
   doc.Confidence=Math.Round(conf,4);doc.Decision=decision;doc.DecisionLabel=decisionLabel;
   double altSim=altOther!=null?TextSimilarity(best.text,altOther.text):1.0;
   doc.NeedsReview=decision!="show"||chemNeeds||(extFormulaConf>0&&extFormulaConf<0.80)||(alternatives.Count>1&&altSim<0.55);
   doc.Fusion=fusion;doc.QualityInfo=QualityMap(q0,qs,qc,qr,qn);doc.Chem=chem;doc.ChemCandidates=cands;doc.ChemIssues=issues;
   doc.BestVariant=best.variant;doc.Passes=passCount;
   doc.Mode=policy.Mode;doc.ModeLabel=policy.ModeLabel;doc.Structure=structure;
   doc.ExternalOcr=extOcrRes;doc.ExternalFormula=extFormula;doc.ExternalFormulas=extFormulas;doc.ExternalLayout=extLayout;
   doc.SelectedSource=best.external?"external":"windows";
   doc.ExternalEngine=extOk?(extOcrRes!=null&&extOcrRes.ContainsKey("engine")?Convert.ToString(extOcrRes["engine"],CultureInfo.InvariantCulture):"external-ocr"):"";
   doc.ExternalOcrError=extOcrErr;doc.Alternatives=alternatives;
   doc.ExternalFormulaEngine=extFormula!=null&&extFormula.ContainsKey("engine")?Convert.ToString(extFormula["engine"],CultureInfo.InvariantCulture):"";
   doc.ExternalFormulaError=extFormulaErr;doc.ExternalForced=forceExternal||forceFormula;doc.ExternalEnhanced=forceEnhance||(extConfigured&&(q0<0.65||policy.ExternalOcrPriority));
   doc.RetakeHint=retake?"图像质量较低（Q="+q0.ToString("0.00",CultureInfo.InvariantCulture)+"），已尝试增强识别，建议放大后重新截图。":"";
   doc.Fusion["quality"]=QualityMap(q0,qs,qc,qr,qn);
   doc.Fusion["m1"]=Math.Round(m1,4);doc.Fusion["passes"]=passCount;doc.Fusion["agreement"]=Math.Round(agreement,3);doc.Fusion["bestVariant"]=best.variant;
   doc.Fusion["chemCount"]=segCount;doc.Fusion["chemNeedsConfirm"]=chemNeeds;
   doc.Fusion["mode"]=policy.Mode;doc.Fusion["modeLabel"]=policy.ModeLabel;
   doc.Fusion["externalOcrUsed"]=extOk;doc.Fusion["externalFormulaUsed"]=extFormula!=null;doc.Fusion["externalFormulasCount"]=extFormulas.Count;
   doc.Fusion["layoutReviewByExternal"]=layoutExternal;doc.Fusion["externalOcrPriority"]=policy.ExternalOcrPriority;doc.Fusion["selectedSource"]=doc.SelectedSource;
   string info="已识别 "+NonWsLen(doc.Text)+" 字"+(doc.Tables.Count>0?"，还原 "+doc.Tables.Count+" 个表格":"");
   info+="，置信度 "+Math.Round(conf*100)+"%（"+decisionLabel+"）";
   if(segCount>0)info+="，化学表达式 "+segCount+" 处";
   if(extOk)info+=best.external?"，采用外部 OCR 主识别":"，外部 OCR 已对照复核";
   if(alternatives.Count>1)info+="，保留 "+alternatives.Count+" 个结果可切换";
   if(extFormulas.Count>0)info+="，外部公式复核 "+extFormulas.Count+" 条";
   if(extOcrErr.Length>0)info+="，外部 OCR 未返回："+TrimErr(extOcrErr);
   if(extFormulaErr.Length>0)info+="，外部公式未返回："+TrimErr(extFormulaErr);
   if(structure.ContainsKey("optionsCount")&&Convert.ToInt32(structure["optionsCount"],CultureInfo.InvariantCulture)>0)info+="，版面试卷已分离 "+Convert.ToInt32(structure["optionsCount"],CultureInfo.InvariantCulture)+" 个选项";
   if(doc.RetakeHint.Length>0)info+="；"+doc.RetakeHint;
   doc.Info=info;
   return doc;
  }catch(AggregateException ae){
   Exception inner=ae.InnerException??ae;return OcrDoc.Fail("OCR 识别失败："+inner.Message);
  }catch(Exception ex){return OcrDoc.Fail("OCR 识别失败："+ex.Message);}
  finally{try{if(Directory.Exists(work))Directory.Delete(work,true);}catch{}}
 }
 static string ToBase64PngVariant(Bitmap src,int mode){
  using(Bitmap bmp=PrepareVariant(src,mode))return ToBase64Png(bmp);
 }
 static bool LooksFormula(string text,bool hasChem){
  if(hasChem)return true;
  string t=text??"";
  if(t.IndexOf('→')>=0||t.IndexOf('⇌')>=0||t.IndexOf("->")>=0||t.IndexOf("=>")>=0||t.IndexOf('=')>=0||t.IndexOf('^')>=0||t.IndexOf('_')>=0)return true;
  for(int i=0;i<t.Length;i++){
   char c=t[i];
   if(c>=0x2070&&c<=0x209F)return true; // 上下标 Unicode
   if((c=='['||c=='(')&&i+2<t.Length&&char.IsUpper(t[i+1]))return true; // 配合物/化学式
   if(char.IsUpper(c)&&i+1<t.Length&&char.IsLower(t[i+1])&&i+2<t.Length&&char.IsDigit(t[i+2]))return true; // H2O / CO2
  }
  return false;
 }
 static double GarbageRatio(string text){
  if(string.IsNullOrEmpty(text))return 0;
  int bad=0,n=0;
  foreach(char c in text){
   if(char.IsWhiteSpace(c))continue;n++;
   if(c=='\uFFFD'||c=='\u25A1'||c=='\u25AF'||c<32||(c>=0xE000&&c<=0xF8FF))bad++;
  }
  return n>0?(double)bad/n:0;
 }
 static double ScorePass(PassResult pr,bool externalPriority,int winChars){
  if(pr==null||!pr.ok)return -1;
  double conf=pr.external?Clamp(pr.extConf,0.3,0.99):0.80;
  double baseScore=pr.chars*1.0+pr.chemCount*1.8+pr.chemMin*2.5;
  double garb=GarbageRatio(pr.text);
  double score=baseScore*(0.72+0.28*conf)*(1.0-Math.Min(0.6,garb*2.0));
  if(pr.external){
   if(externalPriority&&winChars>0&&pr.chars>=winChars*0.62)score*=1.12;
   if(pr.chars<6)score*=0.6;
  }
  return score;
 }
 static Dictionary<string,object> AltMap(PassResult pr,bool selected,double q0,double winM1){
  Dictionary<string,object> m=new Dictionary<string,object>();
  string src=pr.external?"external":"windows";
  string vlabel=pr.variant=="baseline"?"原图":pr.variant=="light"?"轻度增强":pr.variant=="strong"?"强增强":pr.variant=="invert"?"反色增强":"增强";
  m["source"]=src;
  m["label"]=pr.external?("外部 OCR"+(pr.engine.Length>0?" · "+pr.engine:"")):("系统 OCR · "+vlabel);
  m["text"]=pr.text;m["engine"]=pr.engine;m["selected"]=selected;m["chars"]=(long)pr.chars;m["score"]=Math.Round(pr.score,2);
  m["confidence"]=pr.external?Math.Round(pr.extConf,3):Math.Round(Clamp(winM1+0.06,0.4,0.96),3);
  return m;
 }
 static List<object> BoxesToMaps(List<OcrBox> boxes){
  List<object> res=new List<object>();
  if(boxes==null)return res;
  int cnt=0;
  foreach(OcrBox b in boxes){
   if(b==null||string.IsNullOrEmpty(b.Text))continue;
   Dictionary<string,object> m=new Dictionary<string,object>();
   m["text"]=b.Text;m["x"]=Math.Round(b.X,1);m["y"]=Math.Round(b.Y,1);m["w"]=Math.Round(b.W,1);m["h"]=Math.Round(b.H,1);
   res.Add(m);cnt++;if(cnt>=400)break;
  }
  return res;
 }
 static List<OcrBox> ParseExternalBoxes(Dictionary<string,object> d){
  List<OcrBox> res=new List<OcrBox>();
  if(d==null)return res;
  object src=null;
  if(d.ContainsKey("lines")&&d["lines"] is List<object>&&((List<object>)d["lines"]).Count>0)src=d["lines"];
  else if(d.ContainsKey("boxes")&&d["boxes"] is List<object>)src=d["boxes"];
  if(src==null)return res;
  foreach(object bo in (List<object>)src){
   Dictionary<string,object> bm=MiniJson.Obj(bo);if(bm==null)continue;
   string txt=MiniJson.Str(bm,"text","").Trim();if(txt.Length==0)continue;
   OcrBox b=new OcrBox();b.Text=txt;
   try{
    b.X=bm.ContainsKey("x")?Convert.ToDouble(bm["x"],CultureInfo.InvariantCulture):0;
    b.Y=bm.ContainsKey("y")?Convert.ToDouble(bm["y"],CultureInfo.InvariantCulture):0;
    b.W=bm.ContainsKey("w")?Convert.ToDouble(bm["w"],CultureInfo.InvariantCulture):0;
    b.H=bm.ContainsKey("h")?Convert.ToDouble(bm["h"],CultureInfo.InvariantCulture):0;
   }catch{}
   res.Add(b);if(res.Count>=400)break;
  }
  return res;
 }
 static string TrimErr(string s){
  string t=(s??"").Trim().Replace("\r"," ").Replace("\n"," ");
  return t.Length>46?t.Substring(0,46)+"…":t;
 }
 public static List<OcrBox> GetBoxes(OcrDoc doc){
  List<OcrBox> bx;return doc!=null&&BoxStore.TryGetValue(doc,out bx)&&bx!=null?bx:new List<OcrBox>();
 }
 // V10.3-M：内置本地识别网关专用 —— 只跑 Windows OCR 原始识别，不调用任何外部 HTTP 引擎，避免递归
 public static OcrDoc ReadBitmapLocalOnly(Bitmap src){
  if(src==null)return OcrDoc.Fail("没有可识别的图片");
  string work=Path.Combine(Path.GetTempPath(),"sm_gw_ocr_"+Guid.NewGuid().ToString("N"));
  try{
   Directory.CreateDirectory(work);
   string fp=Path.Combine(work,"src.png");
   src.Save(fp,ImageFormat.Png);
   OcrDoc raw=Task.Run(()=>RecognizeFileRaw(fp)).Result;
   if(raw==null)return OcrDoc.Fail("OCR 失败");
   if(raw.Ok){raw.Confidence=0.86;raw.Decision="mark";raw.DecisionLabel="内置网关本地 OCR";raw.Mode="local-gateway";raw.ModeLabel="StudyMoon 内置本地识别网关";}
   return raw;
  }catch(Exception ex){return OcrDoc.Fail("内置 OCR 失败："+ex.Message);}
  finally{try{if(Directory.Exists(work))Directory.Delete(work,true);}catch{}}
 }
 static string ToBase64Png(Bitmap src){
  using(MemoryStream ms=new MemoryStream()){
   src.Save(ms,ImageFormat.Png);
   return Convert.ToBase64String(ms.ToArray());
  }
 }
 static List<string> ExtractStringList(Dictionary<string,object> d,string key){
  List<string> res=new List<string>();
  if(d==null||!d.ContainsKey(key)||!(d[key] is List<object>))return res;
  foreach(object o in (List<object>)d[key]){
   if(o==null)continue;
   if(o is string){string s=((string)o).Trim();if(s.Length>0)res.Add(s);}
   else{res.Add(MiniJson.Write(o));}
  }
  return res;
 }
 public static OcrDoc ReadFile(string imagePath){
  return ReadFileEx(imagePath,false,false,false);
 }
 // V10.9.1：普通识别为空时，ReadBitmapEx 已自动补跑增强/反色变体；若已配置外部 OCR 再强制兜底一次，避免偶发 OCR 文本丢失
 public static OcrDoc ReadFileAuto(string imagePath){
  OcrDoc first=ReadFileEx(imagePath,false,false,false);
  if(first!=null&&first.Ok&&!string.IsNullOrWhiteSpace(first.Text))return first;
  try{
   RecognitionPolicy policy=RecognitionPolicy.Load(App.Store);
   if(EngineClient.Url(policy,"ocr").Length>0){
    OcrDoc external=ReadFileEx(imagePath,true,true,true);
    if(external!=null&&external.Ok&&!string.IsNullOrWhiteSpace(external.Text))return external;
    if(first==null||!first.Ok)return external!=null?external:first;
   }
  }catch{}
  return first??OcrDoc.Fail("无法读取图片");
 }
 public static OcrDoc ReadFileEx(string imagePath,bool forceExternal,bool forceFormula,bool forceEnhance){
  try{using(var bmp=new Bitmap(imagePath))return ReadBitmapEx(bmp,forceExternal,forceFormula,forceEnhance);}
  catch(Exception ex){return OcrDoc.Fail("无法读取图片："+ex.Message);}
 }
}
