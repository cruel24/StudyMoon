using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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
class OcrTextLine {
 public string Text="";public double X,Y,W,H;public int Col;
 public double X2{get{return X+W;}}
 public double Bottom{get{return Y+H;}}
}
// V11.3.6：分式/根号等公式选项在 OCR 里会被拆碎，这里记录按原卷像素切出的选项区域（像素坐标）
class OcrOptionRegion {
 public string Key="",Latex="";public double X,Y,W,H;
}
class OcrOptionGroup {
 public double X,Y,W,H;public bool Formula;
 public List<OcrOptionRegion> Options=new List<OcrOptionRegion>();
}
class OcrDoc {
 public bool Ok;
 public string Text="",RawText="",Info="";
 public List<string> Tables=new List<string>();
 // V11.3.5：页面 OCR 的真实行坐标（按阅读顺序）与检测到的题图区域（归一化 0..1）
 public int ImgW=0, ImgH=0;
 public List<OcrBox> Boxes=new List<OcrBox>();
 public List<OcrTextLine> LayoutLines=new List<OcrTextLine>();
 public List<double[]> Figures=new List<double[]>();
 public List<OcrOptionGroup> OptionGroups=new List<OcrOptionGroup>();
 // V11.3.7：分段函数等无法整图识别的公式块（像素坐标 + LaTeX）
 public List<OcrFormulaBlock> FormulaBlocks=new List<OcrFormulaBlock>();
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
 public string SelectedEngine="";
 public string ExternalEngine="";
 public string ExternalOcrError="";
 public string ExternalFormulaEngine="";
 public string ExternalFormulaError="";
 public bool ExternalForced=false;
 public bool ExternalEnhanced=false;
 // V11.5：实际走过的引擎链路（外部公式引擎 → 本地引擎 → 系统 OCR → 兜底文本合并）与降级原因，便于验收排错
 public List<string> Chain=new List<string>();
 public string FormulaEngineUsed="";
 public bool GlobalFormula=true;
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
 static bool IsSpreadTwoColumn(List<OcrBox> valid,List<List<OcrBox>> rows,bool preferSpread,out double splitX){
  splitX=0;
  if(!preferSpread||valid==null||rows==null||rows.Count<8)return false;
  double minX=double.MaxValue,maxX=double.MinValue;
  foreach(var w in valid){
   if(w==null)continue;
   if(w.X<minX)minX=w.X;
   double rr=w.X+w.W;if(rr>maxX)maxX=rr;
  }
  double span=maxX-minX;if(span<160)return false;
  // V11.3.4：两栏/跨页扫描件检测。按 x 方向投影统计“每列像素被文字框覆盖次数”，在中部找投影密度显著低于均值的装订沟；
  // 不要求完全空白，因为扫描件中缝常有竖排“装订线”/水印文字被识别成少量文字框，仍可稳定找到低密度谷。
  int B=200;double[] dens=new double[B];
  foreach(var w in valid){
   if(w==null)continue;
   double l=w.X-minX,r=w.X+w.W-minX;
   int a=(int)Math.Floor(l/span*(B-1)),b=(int)Math.Floor(r/span*(B-1));
   if(a<0)a=0;if(b>=B)b=B-1;
   for(int k=a;k<=b;k++)dens[k]+=1;
  }
  double mean=0;foreach(double d in dens)mean+=d;mean/=B;
  int win=Math.Max(2,(int)Math.Ceiling(B*0.025));
  int lo=(int)Math.Floor(B*0.36),hi=(int)Math.Ceiling(B*0.64);
  int bestSt=-1;double bestSum=double.MaxValue;
  for(int st=lo;st+win<=hi;st++){
   double s=0;for(int k=st;k<st+win;k++)s+=dens[k];
   if(s<bestSum){bestSum=s;bestSt=st;}
  }
  if(bestSt<0)return false;
  double valley=bestSum/win;
  if(valley>Math.Max(4.0,mean*0.30))return false;
  double sx=minX+((bestSt+win/2.0)/B)*span;
  int left=0,right=0,leftChars=0,rightChars=0;
  foreach(var row in rows){
   if(row==null||row.Count==0)continue;
   bool hasL=false,hasR=false;int lc=0,rc=0;
   foreach(var w in row){
    if(w==null)continue;int n=(w.Text??"").Trim().Length;
    if(w.CX<sx){hasL=true;lc+=n;}else{hasR=true;rc+=n;}
   }
   if(hasL){left++;leftChars+=lc;}
   if(hasR){right++;rightChars+=rc;}
  }
  if(left<5||right<5||leftChars<80||rightChars<80)return false;
  splitX=sx;return true;
 }
 public static void Build(List<OcrBox> words,out string text,out List<string> tables){
  Build(words,out text,out tables,false);
 }
 public static void Build(List<OcrBox> words,out string text,out List<string> tables,bool preferSpread){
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
  // V11.3.4：两栏试卷/跨页扫描先按左栏→右栏顺序重排，避免横排跨栏交错导致题号乱序和漏题
  double spreadX;
  if(IsSpreadTwoColumn(valid,rows,preferSpread,out spreadX)){
   var leftBoxes=new List<OcrBox>();var rightBoxes=new List<OcrBox>();
   double fullSpan=valid.Max(w=>w.X+w.W)-valid.Min(w=>w.X);
   foreach(var w in valid){
    // 位于中缝附近且窄而高的竖排“装订线”/水印残框丢弃，避免被插进左右栏正文
    bool gutterMark=Math.Abs(w.CX-spreadX)<Math.Max(18,fullSpan*0.035)&&w.W<Math.Max(24,fullSpan*0.02)&&w.H>w.W*1.6;
    if(gutterMark)continue;
    if(w.CX<spreadX)leftBoxes.Add(w);else rightBoxes.Add(w);
   }
   string lt,rt;List<string> ltab,rtab;
   Build(leftBoxes,out lt,out ltab,false);
   Build(rightBoxes,out rt,out rtab,false);
   tables=new List<string>();
   if(ltab!=null&&ltab.Count>0)tables.AddRange(ltab);
   if(rtab!=null&&rtab.Count>0)tables.AddRange(rtab);
   lt=(lt??"").TrimEnd();rt=(rt??"").TrimStart();
   if(lt.Length>0&&rt.Length>0)text=lt+"\n"+rt;
   else text=lt+rt;
   return;
  }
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
   // V11.3.4：选择题选项常被识别成 2×2 网格（A/B 一行、C/D 一行）；这是选项排版不是数据表格，
   // 不能转成 Markdown 表格，否则切题器拿不到 A/B/C/D 选项。
   int totalCells=0,optionCells=0;
   foreach(var row in grid)foreach(var cell in row){
    string ct=(cell??"").Trim();if(ct.Length==0)continue;totalCells++;
    if(System.Text.RegularExpressions.Regex.IsMatch(ct,@"^[A-HＡ-Ｈ]\s*[.．、,，:：)）]"))optionCells++;
   }
   if(totalCells>0&&optionCells*2>=totalCells&&optionCells>=2)continue;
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
 static List<List<OcrBox>> ClusterRows(List<OcrBox> valid,double mh){
  var rows=new List<List<OcrBox>>();var centers=new List<double>();
  foreach(OcrBox w in valid.OrderBy(x=>x.CY).ThenBy(x=>x.X)){
   int target=-1;
   for(int i=rows.Count-1;i>=0&&i>=rows.Count-3;i--){if(Math.Abs(w.CY-centers[i])<=mh*0.62){target=i;break;}}
   if(target<0){rows.Add(new List<OcrBox>{w});centers.Add(w.CY);}
   else{rows[target].Add(w);centers[target]=(centers[target]*0.8+w.CY*0.2);}
  }
  for(int i=0;i<rows.Count;i++)rows[i]=rows[i].OrderBy(w=>w.X).ToList();
  return rows;
 }
 static void AddLayoutRows(List<OcrBox> boxes,double mh,List<OcrTextLine> outLines,int col){
  if(boxes==null||boxes.Count==0)return;
  var rows=ClusterRows(boxes,mh);
  double gap=Math.Max(mh*1.2,16.0);
  foreach(var row in rows){
   if(row==null||row.Count==0)continue;
   var cells=ToCells(row,gap);
   string line=cells!=null&&cells.Count>0?string.Join(" ",cells.ToArray()):JoinWords(row);
   line=(line??"").Trim();
   if(line.Length==0)continue;
   double minX=double.MaxValue,minY=double.MaxValue,maxX=double.MinValue,maxY=double.MinValue;
   foreach(OcrBox w in row){
    if(w.X<minX)minX=w.X;if(w.Y<minY)minY=w.Y;
    double rr=w.X+w.W,bb=w.Y+w.H;if(rr>maxX)maxX=rr;if(bb>maxY)maxY=bb;
   }
   OcrTextLine ol=new OcrTextLine();ol.Text=line;ol.X=minX;ol.Y=minY;ol.W=Math.Max(1,maxX-minX);ol.H=Math.Max(1,maxY-minY);ol.Col=col;
   outLines.Add(ol);
  }
 }
 // V11.3.5：输出与 OCR 文本同序的“真实行框”。两栏跨页先左栏后右栏，每行保留自己在页面中的 x/y/w/h，
 // 前端不再用“均分整页宽度的假行框”，题块高亮/裁切/题图定位才能精确到栏内。
 public static List<OcrTextLine> BuildLayout(List<OcrBox> words,bool preferSpread){
  var outLines=new List<OcrTextLine>();
  if(words==null||words.Count==0)return outLines;
  var rawValid=words.Where(w=>w!=null&&!string.IsNullOrEmpty(w.Text)&&!string.IsNullOrWhiteSpace(w.Text)).ToList();
  if(rawValid.Count==0)return outLines;
  // V11.3.5：丢弃斜向大水印（如“末练”633px 高）这类异常高框，否则它会和正文行合并成一个超大行框，再次造成跨栏划区
  var hs0=rawValid.Select(w=>Math.Max(4.0,w.H)).ToList();double mh0=Math.Max(6.0,Median(hs0));
  double maxBoxH=Math.Max(mh0*4.2,80.0);
  var valid=rawValid.Where(w=>w.H>1&&w.W>1&&w.H<=maxBoxH).ToList();
  if(valid.Count==0)valid=rawValid;
  var hs=valid.Select(w=>Math.Max(4.0,w.H)).ToList();double mh=Math.Max(6.0,Median(hs));
  var rows=ClusterRows(valid,mh);
  double spreadX;
  if(IsSpreadTwoColumn(valid,rows,preferSpread,out spreadX)){
   var leftBoxes=new List<OcrBox>();var rightBoxes=new List<OcrBox>();
   double fullSpan=valid.Max(w=>w.X+w.W)-valid.Min(w=>w.X);
   foreach(var w in valid){
    bool gutterMark=Math.Abs(w.CX-spreadX)<Math.Max(18,fullSpan*0.035)&&w.W<Math.Max(24,fullSpan*0.02)&&w.H>w.W*1.6;
    if(gutterMark)continue;
    if(w.CX<spreadX)leftBoxes.Add(w);else rightBoxes.Add(w);
   }
   AddLayoutRows(leftBoxes,mh,outLines,0);
   AddLayoutRows(rightBoxes,mh,outLines,1);
   return outLines;
  }
  AddLayoutRows(valid,mh,outLines,0);
  return outLines;
 }
 // V11.3.5：在扫描页里找“非文字图形块”（题图/装置图/坐标图）。思路：
 // 1) 缩到 600px 宽二值化，丢掉浅灰水印（亮度约 180+ 不算墨迹）；
 // 2) 用 OCR 文字框（外扩 4px）把已知文字全部擦白；再清掉贯穿整页的装订线/边框；
 // 3) 按行投影得到连续墨迹带，带内按列空白切成独立图块，过滤太小/太扁的公式残渣。
 public static List<double[]> FindFigures(Bitmap src,List<OcrBox> boxes,List<OcrTextLine> lines){
  var res=new List<double[]>();
  if(src==null||src.Width<80||src.Height<80)return res;
  int W=600;int H=Math.Max(1,(int)Math.Round(W*(double)src.Height/src.Width));
  bool[] ink=new bool[W*H];
  using(Bitmap small=new Bitmap(W,H,PixelFormat.Format24bppRgb)){
   using(Graphics g=Graphics.FromImage(small)){
    g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
    g.DrawImage(src,new Rectangle(0,0,W,H),0,0,src.Width,src.Height,GraphicsUnit.Pixel);
   }
   BitmapData bd=small.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
   try{
    int stride=bd.Stride;byte[] buf=new byte[stride*H];Marshal.Copy(bd.Scan0,buf,0,stride*H);
    for(int y=0;y<H;y++)for(int x=0;x<W;x++){
     int idx=y*stride+x*3;int b=buf[idx],gg=buf[idx+1],r=buf[idx+2];
     double lum=0.299*r+0.587*gg+0.114*b;
     if(lum<150)ink[y*W+x]=true;
    }
   }finally{small.UnlockBits(bd);}
  }
  // 擦掉 OCR 文字框（盒子坐标与 src 同像素坐标系）
  double sx=(double)W/src.Width,sy=(double)H/src.Height;
  Action<double,double,double,double> clearRect=(bx,by,bw,bh)=>{
   if(bw<=0||bh<=0)return;
   int pad=4;
   int x0=Math.Max(0,(int)Math.Floor(bx*sx)-pad),x1=Math.Min(W-1,(int)Math.Ceiling((bx+bw)*sx)+pad);
   int y0=Math.Max(0,(int)Math.Floor(by*sy)-pad),y1=Math.Min(H-1,(int)Math.Ceiling((by+bh)*sy)+pad);
   for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)ink[y*W+x]=false;
  };
  if(boxes!=null)foreach(OcrBox b in boxes){if(b!=null)clearRect(b.X,b.Y,b.W,b.H);}
  if(lines!=null)foreach(OcrTextLine l in lines){if(l!=null)clearRect(l.X,l.Y,l.W,l.H);}
  // 清掉贯穿整页的竖线（中缝/外边框）与横线
  int[] colCnt=new int[W];int[] rowCnt=new int[H];
  for(int y=0;y<H;y++)for(int x=0;x<W;x++)if(ink[y*W+x]){colCnt[x]++;rowCnt[y]++;}
  for(int x=0;x<W;x++)if(colCnt[x]>H*0.35){for(int y=0;y<H;y++)ink[y*W+x]=false;}
  rowCnt=new int[H];for(int y=0;y<H;y++){int c=0;for(int x=0;x<W;x++)if(ink[y*W+x])c++;rowCnt[y]=c;}
  for(int y=0;y<H;y++)if(rowCnt[y]>W*0.35){for(int x=0;x<W;x++)ink[y*W+x]=false;}
  // 行投影分段：连续非空行合并为一条候选带（允许 2px 断缝）
  int yy=3;
  while(yy<H-3){
   int rowInk=0;for(int x=3;x<W-3;x++)if(ink[yy*W+x])rowInk++;
   if(rowInk<2){yy++;continue;}
   int y0=yy,lastInk=yy,gap=0;yy++;
   while(yy<H-3){
    int c=0;for(int x=3;x<W-3;x++)if(ink[yy*W+x])c++;
    if(c>=2){lastInk=yy;gap=0;}else{gap++;if(gap>2)break;}
    yy++;
   }
   int y1=lastInk+1;
   int bh=y1-y0;
   if(bh<22||bh>H*0.55)continue;
   int total=0;int minX=W,maxX=0;
   for(int y=y0;y<y1;y++)for(int x=3;x<W-3;x++)if(ink[y*W+x]){total++;if(x<minX)minX=x;if(x>maxX)maxX=x;}
   if(total<180||maxX-minX<36)continue;
   // 带内按列空白切分成多个独立图块（如并排的“1题图 / 2题图”）
   int splitGap=Math.Max(18,(int)Math.Round(W*0.035));
   int[] bc=new int[W];for(int y=y0;y<y1;y++)for(int x=3;x<W-3;x++)if(ink[y*W+x])bc[x]++;
   int xx=3;
   while(xx<W-3){
    if(bc[xx]<1){xx++;continue;}
    int x0=xx,lastX=xx,g=0;xx++;
    while(xx<W-3){
     if(bc[xx]>=1){lastX=xx;g=0;}else{g++;if(g>splitGap)break;}
     xx++;
    }
    int x1=lastX+1;
    int cw=x1-x0;if(cw<36)continue;
    // 跨页双栏页里单个题图不应横跨大半页；跨两栏的“标题+边框+公式残片”带直接丢掉
    if(cw>W*0.46)continue;
    int minY=H,maxY=0,inkC=0;
    for(int y=y0;y<y1;y++)for(int x=x0;x<x1;x++)if(ink[y*W+x]){inkC++;if(y<minY)minY=y;if(y>maxY)maxY=y;}
    int ch=maxY-minY+1;
    if(inkC<110||ch<28||cw<40)continue;
    // 太“空”的细线框通常是分隔线/横线残影
    if(inkC<Math.Max(120,cw*ch*0.012))continue;
    int pad=5;
    int fx0=Math.Max(0,x0-pad),fy0=Math.Max(0,minY-pad);
    int fx1=Math.Min(W,x1+pad),fy1=Math.Min(H,maxY+1+pad);
    double nx=(double)fx0/W,ny=(double)fy0/H,nw=(double)(fx1-fx0)/W,nh=(double)(fy1-fy0)/H;
    bool dup=false;
    foreach(double[] old in res){
     double ox=old[0],oy=old[1],ow=old[2],oh=old[3];
     double ix=Math.Max(0,Math.Min(nx+nw,ox+ow)-Math.Max(nx,ox));
     double iy=Math.Max(0,Math.Min(ny+nh,oy+oh)-Math.Max(ny,oy));
     if(ix*iy>Math.Min(nw*nh,ow*oh)*0.5){dup=true;break;}
    }
    if(!dup)res.Add(new double[]{Math.Round(nx,4),Math.Round(ny,4),Math.Round(nw,4),Math.Round(nh,4)});
   }
  }
  res.Sort((a,b)=>a[1].CompareTo(b[1])!=0?a[1].CompareTo(b[1]):a[0].CompareTo(b[0]));
  return res;
 }
 // V11.3.6：定位 2×2 排列的选择题选项组，并按原卷墨迹投影切出 A/B/C/D 四个独立区域。
 // 背景：外部 OCR 会把分式拆成分子/分母、根号拆成符号与内部表达式（如第4题 A 被拆成 A/K/-1），
 // 文本拼不回来；直接裁原卷选项像素给前端展示，既准确又保留公式排版。
 class OcrOptAnchor { public char Key; public double X,Y,W,H; public bool Strong; public double CX{get{return X+W/2;}} public double CY{get{return Y+H/2;}} }
 static bool TryOptionAnchor(OcrBox b,out OcrOptAnchor an){
  an=null;
  if(b==null||string.IsNullOrWhiteSpace(b.Text)||b.W<3||b.H<5)return false;
  string t=b.Text.Trim();
  if(t.Length==0)return false;
  char c=t[0];
  if(c>='Ａ'&&c<='Ｈ')c=(char)('A'+(c-'Ａ'));
  if(c<'A'||c>'H')return false;
  string rest=t.Length>1?t.Substring(1).TrimStart():"";
  bool bare=rest.Length==0;
  bool strong=!bare&&"．.、,，:：)）".IndexOf(rest[0])>=0;
  if(!bare&&!strong)return false;
  an=new OcrOptAnchor();an.Key=c;an.X=b.X;an.Y=b.Y;an.W=b.W;an.H=b.H;an.Strong=strong;
  return true;
 }
 static List<int[]> OptionInkRuns(byte[] gray,int W,int H,int x0,int x1,int y0,int y1,double mh){
  var runs=new List<int[]>();
  x0=Math.Max(0,Math.Min(W-2,x0));x1=Math.Max(x0+1,Math.Min(W-1,x1));
  y0=Math.Max(0,Math.Min(H-1,y0));y1=Math.Max(y0,Math.Min(H-1,y1));
  int mergeGap=Math.Max(10,(int)Math.Round(mh*0.24));
  int st=-1,last=-1;
  for(int y=y0;y<=y1;y++){
   int cnt=0;int row=y*W;
   for(int x=x0;x<=x1;x++)if(gray[row+x]<125)cnt++;
   if(cnt>=2){if(st<0)st=y;last=y;}
   else if(st>=0&&y-last>mergeGap){runs.Add(new int[]{st,last+1});st=-1;}
  }
  if(st>=0)runs.Add(new int[]{st,last+1});
  int minH=Math.Max(8,(int)Math.Round(mh*0.16));
  runs.RemoveAll(r=>(r[1]-r[0])<minH);
  // 若被噪声拆成 3 段以上，反复合并间距最小的一对，最终保留上下两行选项
  while(runs.Count>2){
   int bi=0;int bgap=int.MaxValue;
   for(int i=0;i<runs.Count-1;i++){int g=runs[i+1][0]-runs[i][1];if(g<bgap){bgap=g;bi=i;}}
   runs[bi]=new int[]{runs[bi][0],runs[bi+1][1]};runs.RemoveAt(bi+1);
  }
  return runs;
 }
 public static List<OcrOptionGroup> FindOptionGroups(Bitmap src,List<OcrBox> boxes,List<OcrTextLine> lines){
  var groups=new List<OcrOptionGroup>();
  if(src==null||boxes==null||boxes.Count<4||src.Width<200||src.Height<200)return groups;
  int W=src.Width,H=src.Height;
  // 1) 统一转 24bpp 灰度，后续按亮度做墨迹投影
  byte[] gray=new byte[W*H];
  try{
   using(Bitmap rgb=new Bitmap(W,H,PixelFormat.Format24bppRgb)){
    using(Graphics g=Graphics.FromImage(rgb)){
     g.InterpolationMode=InterpolationMode.NearestNeighbor;
     g.PixelOffsetMode=PixelOffsetMode.Half;
     g.DrawImage(src,new Rectangle(0,0,W,H),0,0,W,H,GraphicsUnit.Pixel);
    }
    BitmapData bd=rgb.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
    try{
     int stride=bd.Stride;byte[] buf=new byte[stride*H];Marshal.Copy(bd.Scan0,buf,0,stride*H);
     for(int y=0;y<H;y++){
      int ro=y*W,bo=y*stride;
      for(int x=0;x<W;x++){int idx=bo+x*3;int b=buf[idx],gg=buf[idx+1],r=buf[idx+2];gray[ro+x]=(byte)((r*77+gg*150+b*29)>>8);}
     }
    }finally{rgb.UnlockBits(bd);}
   }
  }catch{return groups;}
  // 2) 有效框、行高基准与分栏位置
  var rawValid=boxes.Where(w=>w!=null&&!string.IsNullOrWhiteSpace(w.Text)&&w.W>1&&w.H>1).ToList();
  if(rawValid.Count<4)return groups;
  var hs0=rawValid.Select(w=>Math.Max(4.0,w.H)).ToList();double mh0=Math.Max(6.0,Median(hs0));
  var valid=rawValid.Where(w=>w.H<=Math.Max(mh0*4.2,80.0)).ToList();
  if(valid.Count<4)valid=rawValid;
  var hs=valid.Select(w=>Math.Max(4.0,w.H)).ToList();double mh=Math.Max(6.0,Median(hs));
  var rows=ClusterRows(valid,mh);
  double splitX=0;bool spread=IsSpreadTwoColumn(valid,rows,true,out splitX);
  // 3) 收集选项字母锚点（A/B/C/D 单独成框，或与选项文字粘在同一框）
  var anchors=new List<OcrOptAnchor>();
  foreach(var w in valid){
   OcrOptAnchor an;if(!TryOptionAnchor(w,out an))continue;
   if(an.H<mh*0.35||an.H>mh*3.6)continue;
   if(!an.Strong&&an.W>an.H*2.8)continue;
   if(an.X<2||an.X>W*0.92||an.Y<2||an.Y>H*0.92)continue;
   anchors.Add(an);
  }
  if(anchors.Count<3)return groups;
  double colTol=Math.Max(28,W*0.035);
  double minSep=Math.Max(80,W*0.08);
  // 4) 以左上角 A 为起点匹配 2×2 选项组：同一行右侧有 B，下方同列有 C，B 下方有 D（D 标号漏检时按 C 行补）
  foreach(var a in anchors.Where(x=>x.Key=='A').OrderBy(x=>x.Y).ThenBy(x=>x.X)){
   bool covered=false;
   foreach(var og in groups){
    double gx0=og.X,gy0=og.Y,gx1=og.X+og.W,gy1=og.Y+og.H;
    if(a.CX>=gx0-12&&a.CX<=gx1+12&&a.CY>=gy0-12&&a.CY<=gy1+12){covered=true;break;}
   }
   if(covered)continue;
   OcrOptAnchor b=null;double bestB=double.MaxValue;
   foreach(var q in anchors){
    if(q.Key!='B')continue;
    if(spread&&((a.X<splitX)!=(q.X<splitX)))continue;
    if(q.X-a.X<minSep)continue;
    double dy=Math.Abs(q.CY-a.CY);
    if(dy>Math.Max(a.H,q.H)*0.7)continue;
    double score=dy*8+Math.Abs((q.X-a.X)-W*0.2);
    if(score<bestB){bestB=score;b=q;}
   }
   if(b==null)continue;
   OcrOptAnchor c=null;double bestC=double.MaxValue;
   foreach(var q in anchors){
    if(q.Key!='C')continue;
    if(spread&&((a.X<splitX)!=(q.X<splitX)))continue;
    if(q.Y<a.Y+Math.Max(a.H,b.H)*1.12)continue;
    if(Math.Abs(q.X-a.X)>colTol)continue;
    double score=(q.Y-a.Y)*2+Math.Abs(q.X-a.X)*3;
    if(score<bestC){bestC=score;c=q;}
   }
   if(c==null)continue;
   OcrOptAnchor d=null;double bestD=double.MaxValue;
   foreach(var q in anchors){
    if(q.Key!='D')continue;
    if(spread&&((b.X<splitX)!=(q.X<splitX)))continue;
    if(q.Y<b.Y+Math.Max(a.H,b.H)*1.12)continue;
    if(Math.Abs(q.X-b.X)>colTol)continue;
    if(Math.Abs(q.Y-c.Y)>Math.Max(c.H,mh*2.2)*1.15)continue;
    double score=Math.Abs(q.Y-c.Y)*2+Math.Abs(q.X-b.X)*3;
    if(score<bestD){bestD=score;d=q;}
   }
   // 分栏边界：左栏选项不能裁进右栏，右栏不能裁进页边装订线
   double colL=0,colR=W-8;
   if(spread){
    if(a.X<splitX){colL=0;colR=splitX-8;}
    else{colL=splitX;colR=W-8;}
   }
   int xL0=Math.Max((int)colL,Math.Min((int)a.X,(int)c.X)-10);
   int xL1=Math.Max(xL0+24,(int)b.X-10);
   int xR0=Math.Max((int)colL,(int)b.X-4);
   int xR1=Math.Min(W-1,(int)colR);
   if(xL1-xL0<40||xR1-xR0<40)continue;
   // 选项组下方第一条真正的正文/题目行，作为裁切下界，避免带进下一题文字
   double row2Y=c.Y;
   double nextY=H-6;
   double minNextW=Math.Max(120,(colR-colL)*0.26);
   foreach(var w in valid){
    if(w.Y<=row2Y+mh*0.7)continue;
    if(w.X+w.W<colL||w.X>colR)continue;
    if(w.W<minNextW&&w.Text.Trim().Length<14)continue;
    if(w.H>mh*4.0)continue;
    if(w.Y<nextY)nextY=w.Y;
   }
   int yStart=(int)Math.Max(0,Math.Min(a.Y,c.Y)-mh*0.45);
   int yEnd=(int)Math.Min(H-1,nextY-6);
   if(yEnd-yStart<30)continue;
   // 右栏可能一直裁到页面边框/装订线（整列贯穿的竖线会被当成一整段墨迹），从右往左找第一个“正常高度”的墨迹簇，
 // 跳过贯穿上下边界的长竖线簇，收紧到最后一个真实选项笔画
   int bandH=Math.Max(1,yEnd-yStart+1);
   int borderLim=(int)(bandH*0.55);
   int scanX=xR1;
   while(scanX>xR0){
    int cc0=0;for(int y=yStart;y<=yEnd;y++)if(gray[y*W+scanX]<125)cc0++;
    if(cc0==0){scanX--;continue;}
    int clusterRight=scanX;
    int cx=scanX,gap=0,maxCol=0,minY=yEnd,maxY=yStart,inkCols=0;
    while(cx>xR0&&gap<=4){
     int cc=0,cMin=yEnd,cMax=yStart;
     for(int y=yStart;y<=yEnd;y++)if(gray[y*W+cx]<125){cc++;if(y<cMin)cMin=y;if(y>cMax)cMax=y;}
     if(cc>0){inkCols++;if(cc>maxCol)maxCol=cc;if(cMin<minY)minY=cMin;if(cMax>maxY)maxY=cMax;gap=0;}
     else gap++;
     cx--;
    }
    int vert=maxY-minY+1;
    if(inkCols>0&&(maxCol>borderLim||vert>bandH*0.9)){scanX=cx;continue;}
    xR1=Math.Min(xR1,clusterRight+7);
    break;
   }
   var leftRuns=OptionInkRuns(gray,W,H,xL0,xL1,yStart,yEnd,mh);
   var rightRuns=OptionInkRuns(gray,W,H,xR0,xR1,yStart,yEnd,mh);
   if(leftRuns.Count!=2||rightRuns.Count!=2)continue;
   int maxRunH=0;
   foreach(var rr in leftRuns)if(rr[1]-rr[0]>maxRunH)maxRunH=rr[1]-rr[0];
   foreach(var rr in rightRuns)if(rr[1]-rr[0]>maxRunH)maxRunH=rr[1]-rr[0];
   if(maxRunH<Math.Max(10,mh*0.5)||maxRunH>Math.Max(mh*3.6,110))continue;
   bool formula=maxRunH>mh*1.30;
   var regs=new List<OcrOptionRegion>();
   // 从每个选项行带里按实际墨迹求紧致包围盒
   Func<char,int[],int,int,OcrOptionRegion> makeReg=(key,run,rx0,rx1)=>{
    int iy0=Math.Max(0,run[0]),iy1=Math.Min(H-1,run[1]-1);
    rx0=Math.Max(0,Math.Min(W-1,rx0));rx1=Math.Max(rx0+1,Math.Min(W-1,rx1));
    int minX=rx1+1,maxX=rx0-1,minY=iy1+1,maxY=iy0-1,ink=0;
    for(int y=iy0;y<=iy1;y++){
     int ro=y*W;
     for(int x=rx0;x<=rx1;x++)if(gray[ro+x]<125){ink++;if(x<minX)minX=x;if(x>maxX)maxX=x;if(y<minY)minY=y;if(y>maxY)maxY=y;}
    }
    if(ink<12||maxX<minX||maxY<minY)return null;
    int pad=6;
    int bx0=Math.Max(0,minX-pad),by0=Math.Max(0,minY-pad),bx1=Math.Min(W-1,maxX+pad),by1=Math.Min(H-1,maxY+pad);
    OcrOptionRegion o=new OcrOptionRegion();o.Key=key.ToString();o.X=bx0;o.Y=by0;o.W=bx1-bx0+1;o.H=by1-by0+1;return o;
   };
   var rA=makeReg('A',leftRuns[0],xL0,xL1);var rC=makeReg('C',leftRuns[1],xL0,xL1);
   var rB=makeReg('B',rightRuns[0],xR0,xR1);var rD=makeReg('D',rightRuns[1],xR0,xR1);
   if(rA==null||rB==null||rC==null||rD==null)continue;
   regs.Add(rA);regs.Add(rB);regs.Add(rC);regs.Add(rD);
   double gx=double.MaxValue,gy=double.MaxValue,gx2=double.MinValue,gy2=double.MinValue;
   foreach(var o in regs){if(o.X<gx)gx=o.X;if(o.Y<gy)gy=o.Y;if(o.X+o.W>gx2)gx2=o.X+o.W;if(o.Y+o.H>gy2)gy2=o.Y+o.H;}
   var grp=new OcrOptionGroup();grp.X=gx;grp.Y=gy;grp.W=gx2-gx;grp.H=gy2-gy;grp.Formula=formula;grp.Options=regs;
   // 单组最小尺寸防误检（选项组宽度至少 18% 页宽、高度至少 1.8 倍行高）
   if(grp.W<W*0.18||grp.H<mh*1.8)continue;
   groups.Add(grp);
  }
  groups=groups.OrderBy(g=>g.Y).ThenBy(g=>g.X).ToList();
  return groups;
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
  public bool external=false; public bool paddle=false; public double extConf=0.9;
  public List<OcrBox> boxes=new List<OcrBox>(); public List<string> tables=new List<string>();
  public int chars=0; public double m1=0; public Dictionary<string,object> chem=null; public int chemCount=0; public double chemMin=0;
  public string source="windows",engine="Windows OCR"; public double score=0;
  public double garb=0; // 乱码率 GarbageRatio(Ocr.cs:1300)，择优/兜底跨引擎比较用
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

 static OcrDoc RecognizeFileRaw(string path){return RecognizeFileRawLayout(path,false);}
 static OcrDoc RecognizeFileRawLayout(string path,bool preferSpread){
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
      foreach(Windows.Media.Ocr.OcrLine line in result.Lines){
       if(line==null)continue;
       foreach(OcrWord word in line.Words){
        if(word==null||string.IsNullOrEmpty(word.Text))continue;
        boxes.Add(new OcrBox{Text=word.Text,X=word.BoundingRect.X,Y=word.BoundingRect.Y,W=word.BoundingRect.Width,H=word.BoundingRect.Height});
       }
      }
      doc.RawText=result.Text??"";
     }
     string text;List<string> tables;
     OcrTable.Build(boxes,out text,out tables,preferSpread);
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
 static PassResult RunVariantRetry(Bitmap src,string work,int mode,string label,bool preferSpread=false){
  PassResult pr=new PassResult();pr.variant=label;
  try{
   string fp=Path.Combine(work,"retry_"+mode+".png");
   using(Bitmap prep=PrepareVariant(src,mode))prep.Save(fp,ImageFormat.Png);
   OcrDoc raw=Task.Run(()=>RecognizeFileRawLayout(fp,preferSpread)).Result;
   if(raw!=null&&raw.Ok){
    pr.ok=true;pr.text=raw.Text??"";pr.raw=raw.RawText??"";pr.tables=raw.Tables??new List<string>();
    List<OcrBox> bx;if(BoxStore.TryGetValue(raw,out bx)&&bx!=null)pr.boxes=bx;
    pr.chars=NonWsLen(pr.text);
    pr.chem=ChemParser.AnalyzeText(pr.text,0.8);
    Dictionary<string,object> cs=MiniJson.Obj(pr.chem.ContainsKey("summary")?pr.chem["summary"]:null);
    pr.chemCount=cs!=null&&cs.ContainsKey("count")?(int)Convert.ToInt64(cs["count"]):0;
    pr.chemMin=cs!=null&&cs.ContainsKey("minScore")?(double)Convert.ToDouble(cs["minScore"],CultureInfo.InvariantCulture):0;
    pr.garb=GarbageRatio(pr.text);
   }else{pr.ok=false;pr.err=raw!=null?raw.Info:"OCR 失败";}
  }catch(Exception ex){pr.ok=false;pr.err=ex.Message;}
  return pr;
 }

 // V10.6-M：forceExternal/forceFormula/forceEnhance 来自截图窗口「外部增强重识别」等明确用户动作，
 // 允许在轻量模式下临时调用已配置的外部引擎；普通自动识别仍严格遵守三档策略。
 public static OcrDoc ReadBitmapEx(Bitmap src,bool forceExternal,bool forceFormula,bool forceEnhance){
  return ReadBitmapExLayout(src,forceExternal,forceFormula,forceEnhance,false);
 }
 public static OcrDoc ReadBitmapExLayout(Bitmap src,bool forceExternal,bool forceFormula,bool forceEnhance,bool preferSpread){
  return ReadBitmapExLayout(src,forceExternal,forceFormula,forceEnhance,preferSpread,false);
 }
 // V12.0.0/V12.1.0：批量 PDF 扫描页解析使用的快速单遍 OCR（优先本地 PP-OCRv6，失败回退 Windows OCR baseline；跳过外部引擎/多版本/自动重试），
 // 质量不足时由前端再回退到完整质量链路；用于解决大文件扫描页解析数分钟卡住的问题。
 public static OcrDoc ReadBitmapExLayout(Bitmap src,bool forceExternal,bool forceFormula,bool forceEnhance,bool preferSpread,bool fast){
  if(src==null)return OcrDoc.Fail("没有可识别的图片");
  RecognitionPolicy policy=RecognitionPolicy.Load(null);
  try{if(App.Store!=null)policy=RecognitionPolicy.Load(App.Store);}catch{policy=RecognitionPolicy.Load(null);}
  // V11.5：全局公式 / LaTeX 识别总开关。调用方传参只能加成，不能关闭它；关闭时整条公式检测/规范化链路不跑。
  bool globalFormula=policy.GlobalFormula;
  string work=Path.Combine(Path.GetTempPath(),"sm_ocr_"+Guid.NewGuid().ToString("N"));
  try{
   Directory.CreateDirectory(work);
   double qs,qc,qr,qn,q0;
   double dummyW=0;
   OcrQuality.Assess(src,dummyW,out qs,out qc,out qr,out qn,out q0);
   int passCount=fast?1:Math.Min(policy.MaxOcrPasses,OcrQuality.PassCount(q0));
   if(passCount<1)passCount=1;
   string[] names=new string[]{"baseline","light","strong","invert"};
   List<PassResult> passes=new List<PassResult>();
   // V12.1.0：所有入口统一以本地 PP-OCRv6 为主引擎。完整质量链路也先跑 PP-OCRv6 单遍：
   // 非空且乱码率正常（<=0.30）直接采用，不再跑 Windows OCR 多版本变体；仅失败/空/乱码率过高时才回退 Windows OCR 多版本对照。
   bool paddleOk=false;
   if(!fast){
    OcrDoc paddleDoc=null;
    try{paddleDoc=PaddleOcr.TryRead(src,preferSpread);}catch{}
    if(paddleDoc!=null&&paddleDoc.Ok&&!string.IsNullOrWhiteSpace(paddleDoc.Text)){
     double pg=GarbageRatio(paddleDoc.Text);
     if(pg<=0.30&&NonWsLen(paddleDoc.Text)>0){
      paddleOk=true;
      PassResult pp=new PassResult();
      pp.ok=true;pp.paddle=true;pp.variant="paddleocr";pp.source="paddle";
      pp.engine=string.IsNullOrEmpty(paddleDoc.SelectedEngine)?paddleDoc.ModeLabel:paddleDoc.SelectedEngine;
      pp.text=paddleDoc.Text??"";pp.raw=paddleDoc.RawText??"";pp.tables=paddleDoc.Tables??new List<string>();
      pp.boxes=paddleDoc.Boxes??new List<OcrBox>();
      pp.chars=NonWsLen(pp.text);
      pp.chem=ChemParser.AnalyzeText(pp.text,0.8);
      Dictionary<string,object> pcs=MiniJson.Obj(pp.chem.ContainsKey("summary")?pp.chem["summary"]:null);
      pp.chemCount=pcs!=null&&pcs.ContainsKey("count")?(int)Convert.ToInt64(pcs["count"]):0;
      pp.chemMin=pcs!=null&&pcs.ContainsKey("minScore")?(double)Convert.ToDouble(pcs["minScore"],CultureInfo.InvariantCulture):0;
      pp.garb=pg;
      passes.Add(pp);
     }
    }
   }
   int initialPasses=passCount;
   if(!fast&&!paddleOk){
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
      OcrDoc raw=Task.Run(()=>RecognizeFileRawLayout(fp,preferSpread)).Result;
      PassResult pr=new PassResult();pr.variant=names[mode];
      if(raw!=null&&raw.Ok){
       pr.ok=true;pr.text=raw.Text??"";pr.raw=raw.RawText??"";pr.tables=raw.Tables??new List<string>();
       List<OcrBox> bx;if(BoxStore.TryGetValue(raw,out bx)&&bx!=null)pr.boxes=bx;
       pr.chars=NonWsLen(pr.text);
       pr.chem=ChemParser.AnalyzeText(pr.text,0.8);
       Dictionary<string,object> cs=MiniJson.Obj(pr.chem.ContainsKey("summary")?pr.chem["summary"]:null);
       pr.chemCount=cs!=null&&cs.ContainsKey("count")?(int)Convert.ToInt64(cs["count"]):0;
       pr.chemMin=cs!=null&&cs.ContainsKey("minScore")?(double)Convert.ToDouble(cs["minScore"],CultureInfo.InvariantCulture):0;
       pr.garb=GarbageRatio(pr.text);
      }else{pr.ok=false;pr.err=raw!=null?raw.Info:"OCR 失败";}
      passes.Add(pr);
     }catch(Exception ex){PassResult pr=new PassResult();pr.ok=false;pr.variant=names[mode];pr.err=ex.Message;passes.Add(pr);}
    }
   }
   }
   passCount=passes.Count;
   // ---- V10.6-M optional external OCR engine ----
   // 修复旧版两个体验问题：1) 均衡模式配置外部 OCR 后只在低质量时调用，真实外部库几乎用不上；
   // 2) 外部 OCR 只发送原图，低清晰度截图送过去仍然糊。现在外部优先模式下始终调用，并在
   // 低质量或用户强制重识别时发送增强版本；结果与系统 OCR 同时保留为可切换对照候选。
   string extB64=null; Dictionary<string,object> extOcrRes=null; string extOcrErr="";
   string extUrl=EngineClient.Url(policy,"ocr");
   bool extConfigured=!fast&&((policy.UseExternalOcr&&extUrl.Length>0)||(forceExternal&&extUrl.Length>0));
   if(extConfigured){
    bool winAny=false;int winCharsBefore=0;
    foreach(PassResult pr in passes){if(pr.ok){winAny=true;if(pr.chars>winCharsBefore)winCharsBefore=pr.chars;}}
    // V12.1.0：外部 OCR 降为对照/兜底 —— PP-OCRv6 识别正常时默认不再调用外部 OCR（仅开启「外部 OCR 对照」或手动重识别时调用）；
    // PP-OCRv6 失败/空/乱码后回退 Windows OCR 时，外部 OCR 仅在低质量、高精度档或手动触发时作兜底。
    bool onDemand;
    if(paddleOk) onDemand=forceExternal||(policy.ExternalOcrPriority&&policy.Mode!="light");
    else onDemand=forceExternal||policy.ExternalOcrPriority||(policy.Mode=="high")||!winAny||q0<0.65||winCharsBefore<12;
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
        // V11.3.4：外部 OCR（RapidOCR/Paddle）同样按横向行输出；对 PDF 扫描页用同一套两栏几何重排，
        // 否则跨页双栏试卷整行交错，后续无论本地规则还是外部模型切题都会题号重复/漏题。
        // 注意必须使用原始检测框 boxes（逐段），不能使用已按整行合并的 lines，否则左页行与右页行先被并成一条跨中缝长行。
        if(preferSpread){
         List<OcrBox> rawBoxes=ParseExternalBoxes(extOcrRes,true);
         if(rawBoxes!=null&&rawBoxes.Count>0)pr.boxes=rawBoxes;
         if(rawBoxes!=null&&rawBoxes.Count>0){
          try{
           string rtext;List<string> rtables;
           OcrTable.Build(rawBoxes,out rtext,out rtables,true);
           if(!string.IsNullOrWhiteSpace(rtext)&&NonWsLen(rtext)>=NonWsLen(pr.text)*0.75){
            pr.text=rtext;pr.raw=rtext;
            if(rtables!=null&&rtables.Count>0)pr.tables=rtables;
           }
          }catch{}
         }
        }else{
         pr.boxes=ParseExternalBoxes(extOcrRes);
        }
        pr.chars=NonWsLen(pr.text);pr.chem=ChemParser.AnalyzeText(pr.text,0.8);
        Dictionary<string,object> cs=MiniJson.Obj(pr.chem.ContainsKey("summary")?pr.chem["summary"]:null);
        pr.chemCount=cs!=null&&cs.ContainsKey("count")?(int)Convert.ToInt64(cs["count"]):0;
        pr.chemMin=cs!=null&&cs.ContainsKey("minScore")?(double)Convert.ToDouble(cs["minScore"],CultureInfo.InvariantCulture):0;
        pr.garb=GarbageRatio(pr.text);
        passes.Add(pr);
       }else{extOcrErr="外部 OCR 返回了空文本";}
      }else{extOcrErr=extOcrRes!=null&&extOcrRes.ContainsKey("error")?Convert.ToString(extOcrRes["error"],CultureInfo.InvariantCulture):"外部 OCR 未返回有效结果";}
     }catch(Exception ex){extOcrErr=ex.Message;extOcrRes=new Dictionary<string,object>{{"ok",false},{"error",ex.Message}};}
    }
   }
   bool anyWindowText=false;foreach(PassResult p0 in passes){if(p0.ok&&p0.chars>0){anyWindowText=true;break;}}
   if(!fast&&!paddleOk&&!anyWindowText){
    // 首次调用 Windows OCR 偶发整体返回空（引擎初始化/COM 尚未就绪），稍等后重跑原图与反色变体各一次
    System.Threading.Thread.Sleep(350);
    passes.Add(RunVariantRetry(src,work,0,"baseline-retry",preferSpread));
    bool retryOk=false;foreach(PassResult p0 in passes){if(p0.ok&&p0.chars>0){retryOk=true;break;}}
    if(!retryOk)passes.Add(RunVariantRetry(src,work,3,"invert-retry",preferSpread));
   }
   PassResult winBest=null,extBest=null,paddleBest=null;
   foreach(PassResult pr in passes){
    if(!pr.ok)continue;
    if(pr.external){if(extBest==null||ScorePass(pr,false,0)>ScorePass(extBest,false,0))extBest=pr;}
    else{if(pr.paddle&&paddleBest==null)paddleBest=pr;if(winBest==null||ScorePass(pr,false,0)>ScorePass(winBest,false,0))winBest=pr;}
   }
   int winChars=winBest!=null?winBest.chars:0;
   PassResult best=null;double bestRank=-1;int okCount=0;
   bool extPriority=policy.ExternalOcrPriority||forceExternal;
   foreach(PassResult pr in passes){
    if(!pr.ok)continue;okCount++;
    pr.score=ScorePass(pr,extPriority,winChars);
    if(pr.score>bestRank){bestRank=pr.score;best=pr;}
   }
   // 本地 PP-OCRv6 正常时始终是主结果；外部 OCR 仅作可切换对照（除非用户手动点「外部增强重识别」forceExternal）。
   if(paddleOk&&paddleBest!=null&&!forceExternal&&best!=null&&best.external){best=paddleBest;}
   // V11.5 空文兜底：首选结果为空但其它引擎/变体出字时，自动切换到有文本的结果，绝不整块空白；记录降级原因。
   string degradeReason="";
   if(best==null||(best.chars==0&&best.text.Trim().Length==0)){
    PassResult alt=winBest!=null&&winBest.chars>0?winBest:(extBest!=null&&extBest.chars>0?extBest:null);
    if(alt==null){foreach(PassResult pr in passes){if(pr.ok&&pr.chars>0){alt=pr;break;}}}
    if(alt!=null){best=alt;degradeReason="首选引擎结果为空，已降级到"+(alt.external?"外部 OCR":"系统 OCR")+"并保留其文本";}
   }
   // 乱码兜底：首选乱码率 >0.30 且另有更干净（乱码率更低、出字）结果时切换；全为乱码则保留评分最高者。
   if(best!=null&&best.ok&&best.garb>0.30){
    PassResult clean=null;
    foreach(PassResult pr in passes){
     if(!pr.ok||pr.chars==0)continue;
     if(pr.garb<best.garb&&(clean==null||pr.garb<clean.garb))clean=pr;
    }
    if(clean!=null){best=clean;degradeReason=(degradeReason.Length>0?degradeReason+"；":"")+"首选结果乱码率过高，已切换到较清晰的"+(clean.external?"外部 OCR":"系统 OCR")+"结果";}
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
   if(best.paddle)winM1=Clamp(0.68+0.18*q0+0.14*charFactor,0.20,0.985);
   double m1;
   if(best.external)m1=Clamp(0.70*best.extConf+0.18*(0.55+0.45*q0)+0.12*agreement-(q0<0.4?0.08:0),0.15,0.985);
   else if(best.paddle)m1=winM1;
   else if(extOk)m1=Clamp(winM1*0.82+0.18*extConf,0.15,0.985);
   else m1=winM1;
   Dictionary<string,object> chem=best.chem??ChemParser.AnalyzeText(best.text,0.8);
   Dictionary<string,object> csum=MiniJson.Obj(chem.ContainsKey("summary")?chem["summary"]:null);
   bool hasChem=csum!=null&&csum.ContainsKey("hasChemistry")&&(bool)csum["hasChemistry"];
   double chemMin=csum!=null&&csum.ContainsKey("minScore")?Convert.ToDouble(csum["minScore"],CultureInfo.InvariantCulture):m1;
   // ---- V10.6-M optional external formula engine ----
   Dictionary<string,object> extFormula=null;List<object> extFormulas=new List<object>();double extFormulaConf=0;string extFormulaErr="";
   // V11.5：公式检测候选判定；外部公式引擎仅在全局开关开启、已配置、且档位允许（或用户强制加成）时调用。
   // V11.5 rec2：轻量档同样允许主动调用外部公式引擎（配置 + 全局开关开启即可）；均衡 / 高精度仍保留复核开关约束。
   bool looksFormula=globalFormula&&(forceFormula||LooksFormula(best.text,hasChem));
   bool allowExtFormula=!fast&&globalFormula&&(EngineClient.Url(policy,"formula").Length>0)&&(forceFormula||(policy.UseExternalFormula&&(policy.Mode=="light"||policy.FormulaReview)));
   if(allowExtFormula&&looksFormula){
    try{
     if(extB64==null)extB64=ToBase64PngVariant(src,q0<0.75?1:0);
     Dictionary<string,object> fr=EngineClient.Formula(App.Store,extB64,best.text,forceFormula?20000:15000);
     if(fr!=null&&fr.ContainsKey("ok")&&(bool)fr["ok"]){
      List<object> formulaList=fr.ContainsKey("formulas")&&fr["formulas"] is List<object>?(List<object>)fr["formulas"]:new List<object>();
      double sum=0;int cnt=0;
      foreach(object fo in formulaList){
       Dictionary<string,object> fm=MiniJson.Obj(fo);if(fm==null)continue;
       Dictionary<string,object> fm2=new Dictionary<string,object>(fm);
       if(!fm2.ContainsKey("source")||Convert.ToString(fm2["source"]).Length==0)fm2["source"]="external-formula";
       if(!fm2.ContainsKey("original")||Convert.ToString(fm2["original"]).Length==0)fm2["original"]=best.text.Trim();
       if(policy.NormalizeLatex&&fm2.ContainsKey("latex"))fm2["latex"]=FormulaNormalizer.Normalize(Convert.ToString(fm2["latex"],CultureInfo.InvariantCulture));
       string fx=fm2.ContainsKey("latex")?Convert.ToString(fm2["latex"],CultureInfo.InvariantCulture):"";
       // 空 / 乱码候选丢弃：不进入融合与候选列表，结果回退到本地规则降级链，避免把乱码 LaTeX 带给用户。
       if(string.IsNullOrWhiteSpace(fx)||GarbageRatio(fx)>0.30)continue;
       extFormulas.Add(fm2);cnt++;
       double fc=0.85;if(fm2.ContainsKey("confidence")){try{fc=Convert.ToDouble(fm2["confidence"],CultureInfo.InvariantCulture);}catch{fc=0.85;}}
       fc=Clamp(fc,0.3,0.99);sum+=fc;
      }
      if(cnt>0){extFormulaConf=sum/cnt;extFormula=fr;}
      else{extFormulaErr="外部公式引擎未返回可用候选（空 / 乱码），已降级到本地规则";}
     }else{extFormulaErr=fr!=null&&fr.ContainsKey("error")?Convert.ToString(fr["error"],CultureInfo.InvariantCulture):"外部公式引擎未返回有效结果";}
    }catch(Exception ex){extFormulaErr=ex.Message;}
   }
   List<Dictionary<string,object>> inputs=new List<Dictionary<string,object>>();
   string primaryLabel=best.paddle?("M1 本地 "+best.engine):(best.external?"M1 外部 OCR":"M1 Windows OCR");
   if(hasChem){
    inputs.Add(ModelFusion.Input("M1",primaryLabel,0.28,m1));
    if(extOk&&!best.external)inputs.Add(ModelFusion.Input("M1E","M1 外部 OCR 对照",0.18,extConf));
    if(extOk&&best.external&&winBest!=null)inputs.Add(ModelFusion.Input("M1W",paddleOk?"M1 本地 PP-OCRv6 对照":"M1 Windows OCR 对照",0.12,winM1));
    inputs.Add(ModelFusion.Input("M2","M2 化学表达式解析器",0.25,chemMin));
   }else{
    inputs.Add(ModelFusion.Input("M1",primaryLabel,0.30,m1));
    if(extOk&&!best.external)inputs.Add(ModelFusion.Input("M1E","M1 外部 OCR 对照",0.18,extConf));
    if(extOk&&best.external&&winBest!=null)inputs.Add(ModelFusion.Input("M1W",paddleOk?"M1 本地 PP-OCRv6 对照":"M1 Windows OCR 对照",0.12,winM1));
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
   if(!fast&&(policy.UseExternalLayout||forceExternal)&&EngineClient.Url(policy,"layout").Length>0){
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
   doc.ImgW=src.Width;doc.ImgH=src.Height;
   try{doc.LayoutLines=OcrTable.BuildLayout(best.boxes,preferSpread);}catch{doc.LayoutLines=new List<OcrTextLine>();}
   if(preferSpread){
    try{doc.Figures=OcrTable.FindFigures(src,best.boxes,doc.LayoutLines);}catch{doc.Figures=new List<double[]>();}
   }
   // V11.3.6：无论单页还是两栏跨页，都按原卷像素定位公式类 2×2 选项组
   try{doc.OptionGroups=OcrTable.FindOptionGroups(src,best.boxes,doc.LayoutLines);}catch{doc.OptionGroups=new List<OcrOptionGroup>();}
   // V11.3.7 / V11.5：全局开关开启时，把选项公式与分段函数转成 LaTeX 文本，并统一规范化；开关关闭则整条链路不跑。
   if(globalFormula){
    try{FormulaOcr.RecognizeOptionFormulas(src,doc.OptionGroups);}catch{}
    try{doc.FormulaBlocks=FormulaOcr.FindBlocks(src,best.boxes,doc.LayoutLines,doc.OptionGroups);}catch{doc.FormulaBlocks=new List<OcrFormulaBlock>();}
    if(policy.NormalizeLatex){
     try{foreach(OcrOptionGroup og in doc.OptionGroups){if(og==null||og.Options==null)continue;foreach(OcrOptionRegion or in og.Options){if(or!=null)or.Latex=FormulaNormalizer.Normalize(or.Latex);}}}catch{}
     try{foreach(OcrFormulaBlock block in doc.FormulaBlocks){if(block!=null)block.Latex=FormulaNormalizer.Normalize(block.Latex);}}catch{}
    }
   }else{doc.FormulaBlocks=new List<OcrFormulaBlock>();}
   doc.Quality=Math.Round(q0,3);doc.QualityS=Math.Round(qs,3);doc.QualityC=Math.Round(qc,3);doc.QualityR=Math.Round(qr,3);doc.QualityN=Math.Round(qn,3);
   doc.Confidence=Math.Round(conf,4);doc.Decision=decision;doc.DecisionLabel=decisionLabel;
   double altSim=altOther!=null?TextSimilarity(best.text,altOther.text):1.0;
   doc.NeedsReview=decision!="show"||chemNeeds||(extFormulaConf>0&&extFormulaConf<0.80)||(alternatives.Count>1&&altSim<0.55);
   doc.Fusion=fusion;doc.QualityInfo=QualityMap(q0,qs,qc,qr,qn);doc.Chem=chem;doc.ChemCandidates=cands;doc.ChemIssues=issues;
   doc.BestVariant=best.variant;doc.Passes=passCount;
   doc.Mode=policy.Mode;doc.ModeLabel=policy.ModeLabel;doc.Structure=structure;
   doc.ExternalOcr=extOcrRes;doc.ExternalFormula=extFormula;doc.ExternalFormulas=extFormulas;doc.ExternalLayout=extLayout;
   doc.SelectedSource=best.paddle?"paddle":(best.external?"external":"windows");
   doc.SelectedEngine=best.paddle?best.engine:(best.external?(extOcrRes!=null&&extOcrRes.ContainsKey("engine")?Convert.ToString(extOcrRes["engine"],CultureInfo.InvariantCulture):"external-ocr"):"Windows OCR");
   doc.ExternalEngine=extOk?(extOcrRes!=null&&extOcrRes.ContainsKey("engine")?Convert.ToString(extOcrRes["engine"],CultureInfo.InvariantCulture):"external-ocr"):"";
   doc.ExternalOcrError=extOcrErr;doc.Alternatives=alternatives;
   doc.ExternalFormulaEngine=extFormula!=null&&extFormula.ContainsKey("engine")?Convert.ToString(extFormula["engine"],CultureInfo.InvariantCulture):"";
   doc.ExternalFormulaError=extFormulaErr;doc.ExternalForced=forceExternal||forceFormula;doc.ExternalEnhanced=forceEnhance||(extConfigured&&(q0<0.65||policy.ExternalOcrPriority));
   // V11.5：记录实际引擎链路与降级原因；全局开关状态随结果回传，便于前端展示与排错。
   doc.GlobalFormula=globalFormula;
   bool hasWindowsPass=false;foreach(PassResult p0 in passes){if(p0.ok&&!p0.external&&!p0.paddle){hasWindowsPass=true;break;}}
   if(paddleOk)doc.Chain.Add("paddleocr");
   if(hasWindowsPass)doc.Chain.Add("windows-ocr");
   if(extOk)doc.Chain.Add("external-ocr");
   if(extFormula!=null)doc.Chain.Add("external-formula");
   if(degradeReason.Length>0)doc.Chain.Add("fallback:text-merge");
   doc.FormulaEngineUsed=extFormula!=null?doc.ExternalFormulaEngine:(globalFormula&&(doc.FormulaBlocks.Count>0||doc.OptionGroups.Count>0||extFormulas.Count>0)?"local-rules":"none");
   doc.RetakeHint=retake?"图像质量较低（Q="+q0.ToString("0.00",CultureInfo.InvariantCulture)+"），已尝试增强识别，建议放大后重新截图。":"";
   if(degradeReason.Length>0)doc.RetakeHint=(doc.RetakeHint.Length>0?doc.RetakeHint+"；":"")+degradeReason;
   // V11.5 rec2：外部公式引擎失败 / 无可用候选时，把降级原因追加到 RetakeHint，主文本仍保留在结果中。
   if(extFormula==null&&extFormulaErr.Length>0&&globalFormula){
    doc.RetakeHint=(doc.RetakeHint.Length>0?doc.RetakeHint+"；":"")+"外部公式引擎未出可用结果："+TrimErr(extFormulaErr)+"，已保留本地识别结果";
   }
   doc.Fusion["quality"]=QualityMap(q0,qs,qc,qr,qn);
   doc.Fusion["m1"]=Math.Round(m1,4);doc.Fusion["passes"]=passCount;doc.Fusion["agreement"]=Math.Round(agreement,3);doc.Fusion["bestVariant"]=best.variant;
   doc.Fusion["chemCount"]=segCount;doc.Fusion["chemNeedsConfirm"]=chemNeeds;
   doc.Fusion["mode"]=policy.Mode;doc.Fusion["modeLabel"]=policy.ModeLabel;
   doc.Fusion["externalOcrUsed"]=extOk;doc.Fusion["externalFormulaUsed"]=extFormula!=null;doc.Fusion["externalFormulasCount"]=extFormulas.Count;
   doc.Fusion["layoutReviewByExternal"]=layoutExternal;doc.Fusion["externalOcrPriority"]=policy.ExternalOcrPriority;doc.Fusion["selectedSource"]=doc.SelectedSource;
   doc.Fusion["paddleUsed"]=paddleOk;doc.Fusion["selectedEngine"]=doc.SelectedEngine;
   string info="已识别 "+NonWsLen(doc.Text)+" 字"+(doc.Tables.Count>0?"，还原 "+doc.Tables.Count+" 个表格":"");
   info+="，置信度 "+Math.Round(conf*100)+"%（"+decisionLabel+"）";
   if(segCount>0)info+="，化学表达式 "+segCount+" 处";
   if(best.paddle)info+="，本地 PP-OCRv6 主识别（"+best.engine+"）";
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
  double conf=pr.paddle?0.96:(pr.external?Clamp(pr.extConf,0.3,0.99):0.80);
  double baseScore=pr.chars*1.0+pr.chemCount*1.8+pr.chemMin*2.5;
  double garb=pr.garb;
  double score=baseScore*(0.72+0.28*conf)*(1.0-Math.Min(0.85,garb*2.5));
  if(garb>0.30)score*=0.5; // 乱码率越线额外降权，避免长乱码压过短干净结果
  if(pr.paddle)score*=1.10; // 本地 PP-OCRv6 为主引擎
  if(pr.external){
   if(externalPriority&&winChars>0&&pr.chars>=winChars*0.62)score*=1.12;
   if(pr.chars<6)score*=0.6;
  }
  return score;
 }
 static Dictionary<string,object> AltMap(PassResult pr,bool selected,double q0,double winM1){
  Dictionary<string,object> m=new Dictionary<string,object>();
  string src=pr.paddle?"paddle":(pr.external?"external":"windows");
  string vlabel=pr.variant=="baseline"?"原图":pr.variant=="light"?"轻度增强":pr.variant=="strong"?"强增强":pr.variant=="invert"?"反色增强":pr.variant=="paddleocr"?"PP-OCRv6":"增强";
  m["source"]=src;
  m["label"]=pr.paddle?("本地 "+pr.engine):(pr.external?("外部 OCR"+(pr.engine.Length>0?" · "+pr.engine:"")):("系统 OCR · "+vlabel));
  m["text"]=pr.text;m["engine"]=pr.engine;m["selected"]=selected;m["chars"]=(long)pr.chars;m["score"]=Math.Round(pr.score,2);
  m["confidence"]=pr.paddle?0.97:(pr.external?Math.Round(pr.extConf,3):Math.Round(Clamp(winM1+0.06,0.4,0.96),3));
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
 static List<OcrBox> ParseExternalBoxes(Dictionary<string,object> d){return ParseExternalBoxes(d,false);}
 static List<OcrBox> ParseExternalBoxes(Dictionary<string,object> d,bool preferRawBoxes){
  List<OcrBox> res=new List<OcrBox>();
  if(d==null)return res;
  object src=null;
  if(preferRawBoxes&&d.ContainsKey("boxes")&&d["boxes"] is List<object>&&((List<object>)d["boxes"]).Count>0)src=d["boxes"];
  else if(d.ContainsKey("lines")&&d["lines"] is List<object>&&((List<object>)d["lines"]).Count>0)src=d["lines"];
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
 // V11.5：所有入口统一走全局策略。forceExternal/forceFormula/forceEnhance 仅作为额外加成，不能关闭全局公式识别；
 // 首选结果为空时，ReadBitmapExLayout 内部已补跑增强/反色变体并做跨引擎兜底，这里再按配置外部 OCR 兜底一次，避免偶发文本丢失。
 public static OcrDoc ReadFileAuto(string imagePath){
  return ReadFileAutoLayout(imagePath,false,false,false,false);
 }
 public static OcrDoc ReadFileAutoLayout(string imagePath,bool preferSpread){
  return ReadFileAutoLayout(imagePath,preferSpread,false,false,false);
 }
 // 链级去重节流：同一图片（路径+栏版）在冷却窗口内只跑一次整链，避免重复 RPC / 双击重复识别；
 // 缓存首轮结果（含失败/空文），窗口内不再重跑整链。
 static readonly Dictionary<string,long> _chainThrottle=new Dictionary<string,long>();
 static readonly Dictionary<string,OcrDoc> _chainCache=new Dictionary<string,OcrDoc>();
 const long ChainRetryCooldownMs=15000;
 static string ChainKey(string imagePath,bool preferSpread){return (imagePath??"")+"|"+preferSpread;}
 static void PruneChainCache(){
  if(_chainThrottle.Count<=64)return;
  long cutoff=DateTime.UtcNow.Ticks-ChainRetryCooldownMs*TimeSpan.TicksPerMillisecond;
  List<string> dead=new List<string>();
  foreach(var kv in _chainThrottle){if(kv.Value<cutoff)dead.Add(kv.Key);}
  foreach(string k in dead){_chainThrottle.Remove(k);_chainCache.Remove(k);}
 }
 public static OcrDoc ReadFileAutoLayout(string imagePath,bool preferSpread,bool forceExternal,bool forceFormula,bool forceEnhance){
  string key=ChainKey(imagePath,preferSpread);
  long now=DateTime.UtcNow.Ticks;
  lock(_chainThrottle){
   long last;
   if(_chainThrottle.TryGetValue(key,out last)&&(now-last)/TimeSpan.TicksPerMillisecond<ChainRetryCooldownMs){
    OcrDoc cached;_chainCache.TryGetValue(key,out cached);
    return cached??OcrDoc.Fail("识别请求过于频繁，请稍后重试");
   }
   _chainThrottle[key]=now;
   PruneChainCache();
  }
  OcrDoc first=ReadFileExLayout(imagePath,forceExternal,forceFormula,forceEnhance,preferSpread);
  _chainCache[key]=first;
  if(first!=null&&first.Ok&&!string.IsNullOrWhiteSpace(first.Text))return first;
  // 二轮允许条件：① 首轮失败/空文；② 外部 OCR 端点已按策略配置；③ 二轮不再 forceExternal/forceFormula，
  //    仅保留 forceEnhance 兜底增强，不绕过档位单引擎 / 公式复核开关；④ 首轮已打过的引擎，二轮按策略门控再试。
  try{
   RecognitionPolicy policy=RecognitionPolicy.Load(App.Store);
   if(EngineClient.Url(policy,"ocr").Length>0){
    OcrDoc second=ReadFileExLayout(imagePath,false,false,forceEnhance,preferSpread);
    _chainCache[key]=second;
    if(second!=null&&second.Ok&&!string.IsNullOrWhiteSpace(second.Text))return second;
    if(first==null||!first.Ok)return second!=null?second:first;
   }
  }catch{}
  return first??OcrDoc.Fail("无法读取图片");
 }
 public static OcrDoc ReadFileEx(string imagePath,bool forceExternal,bool forceFormula,bool forceEnhance){
  return ReadFileExLayout(imagePath,forceExternal,forceFormula,forceEnhance,false);
 }
 public static OcrDoc ReadFileExLayout(string imagePath,bool forceExternal,bool forceFormula,bool forceEnhance,bool preferSpread){
  try{using(var bmp=new Bitmap(imagePath))return ReadBitmapExLayout(bmp,forceExternal,forceFormula,forceEnhance,preferSpread);}
  catch(Exception ex){return OcrDoc.Fail("无法读取图片："+ex.Message);}
 }
 public static OcrDoc ReadFileFastLayout(string imagePath,bool preferSpread,bool forceEnhance){
  // V12.0.0/V12.1.0：先走移植的 PaddleOCRSharp 6.2.0（优先 PP-OCRv6 medium，单遍速度快、中文/版面准确率明显优于 Windows OCR）；
  // 缺模型/初始化失败/空结果时自动回退到 Windows OCR 单遍快速链路。
  try{
   OcrDoc pd=PaddleOcr.TryRead(imagePath,preferSpread);
   if(pd!=null&&pd.Ok&&!string.IsNullOrWhiteSpace(pd.Text))return pd;
  }catch{}
  try{using(var bmp=new Bitmap(imagePath))return ReadBitmapExLayout(bmp,false,false,forceEnhance,preferSpread,true);}
  catch(Exception ex){return OcrDoc.Fail("无法读取图片："+ex.Message);}
 }
}
