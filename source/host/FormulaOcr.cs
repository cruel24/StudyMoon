using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// V11.3.7：把原卷上的公式选项与分段函数公式转成 LaTeX 文本，前端用 KaTeX 渲染，不再把原卷裁图塞给用户。
class OcrFormulaBlock {
 public double X,Y,W,H;
 public string Latex="";
}
static class FormulaOcr {
 static DateTime _nextRetryUtc=DateTime.MinValue;
 static string _urlCache="";
 static void Dbg(string s){
  if(Environment.GetEnvironmentVariable("STUDYMOON_DEBUG")!="1")return;
  try{File.AppendAllText(Path.Combine(Path.GetTempPath(),"sm_formula_debug.log"),DateTime.Now.ToString("HH:mm:ss.fff")+" "+s+"\r\n");}catch{}
 }
 // V11.5 rec2：统一规范化开关关闭时只做识别，不再对公式 / LaTeX 串规范化；读策略失败默认开启（与既有默认行为一致）。
 static bool NormalizeEnabled(){
  try{return RecognitionPolicy.Load(App.Store).NormalizeLatex;}catch{return true;}
 }
 // V11.5 rec2：子链路（选项公式 / 分段块）外部公式引擎门控，与主链路 Ocr.cs:1122 同口径：
 // globalFormula 开启 + 引擎已配置 + (UseExternalFormula 且 (light 档 || FormulaReview 复核开关开启))；读策略失败按关闭处理（与既有 url 空不调用一致）。
 static bool AllowExtFormula(){
  try{
   RecognitionPolicy p=RecognitionPolicy.Load(App.Store);
   if(p==null||!p.GlobalFormula)return false;
   if(EngineClient.Url(p,"formula").Length==0)return false;
   return p.UseExternalFormula&&(p.Mode=="light"||p.FormulaReview);
  }catch{return false;}
 }

 static int GrayFromBitmap(Bitmap bmp,out byte[] gray,out int w,out int h){
  w=bmp.Width;h=bmp.Height;gray=new byte[w*h];
  try{
   using(Bitmap rgb=new Bitmap(w,h,PixelFormat.Format24bppRgb)){
    using(Graphics g=Graphics.FromImage(rgb)){
     g.InterpolationMode=InterpolationMode.NearestNeighbor;
     g.PixelOffsetMode=PixelOffsetMode.Half;
     g.DrawImage(bmp,new Rectangle(0,0,w,h),0,0,w,h,GraphicsUnit.Pixel);
    }
    BitmapData bd=rgb.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
    try{
     int stride=bd.Stride;byte[] buf=new byte[stride*h];Marshal.Copy(bd.Scan0,buf,0,stride*h);
     for(int y=0;y<h;y++){
      int ro=y*w,bo=y*stride;
      for(int x=0;x<w;x++){int idx=bo+x*3;int b=buf[idx],gg=buf[idx+1],r=buf[idx+2];gray[ro+x]=(byte)((r*77+gg*150+b*29)>>8);}
     }
    }finally{rgb.UnlockBits(bd);}
   }
   return 1;
  }catch{return 0;}
 }

 static byte[] CropGray(byte[] gray,int w,int h,int x0,int y0,int x1,int y1){
  x0=Math.Max(0,Math.Min(w-1,x0));x1=Math.Max(x0,Math.Min(w-1,x1));
  y0=Math.Max(0,Math.Min(h-1,y0));y1=Math.Max(y0,Math.Min(h-1,y1));
  int cw=x1-x0+1,ch=y1-y0+1;byte[] o=new byte[cw*ch];
  for(int y=0;y<ch;y++)Buffer.BlockCopy(gray,(y0+y)*w+x0,o,y*cw,cw);
  return o;
 }

 static string FormulaUrl(){
  if(_urlCache.Length>0)return _urlCache;
  try{_urlCache=EngineClient.Url(RecognitionPolicy.Load(App.Store),"formula")??"";}catch{_urlCache="";}
  return _urlCache;
 }
 static string CallFormulaBase64(string b64){
  if(string.IsNullOrEmpty(b64)){Dbg("call skipped: empty b64");return "";}
  if(!AllowExtFormula()){Dbg("call skipped: policy disallows external formula");return "";}
  string url=FormulaUrl();
  if(url.Length==0){Dbg("call skipped: url empty");return "";}
  if(DateTime.UtcNow<_nextRetryUtc){Dbg("call skipped: circuit");return "";}
  try{
   Dictionary<string,object> res=EngineClient.Formula(App.Store,b64,"",15000);
   if(res==null||!res.ContainsKey("ok")||!(res["ok"] is bool)||!(bool)res["ok"]){
    Dbg("formula failed: "+(res!=null&&res.ContainsKey("error")?Convert.ToString(res["error"]):"null/okfalse"));
    _nextRetryUtc=DateTime.UtcNow.AddSeconds(15);return "";
   }
   if(!res.ContainsKey("formulas")||!(res["formulas"] is List<object>)){Dbg("formula no list");return "";}
   foreach(object fo in (List<object>)res["formulas"]){
    Dictionary<string,object> fm=MiniJson.Obj(fo);if(fm==null||!fm.ContainsKey("latex"))continue;
    string latex=Convert.ToString(fm["latex"],CultureInfo.InvariantCulture)??"";
    latex=CleanLatex(latex);
    if(latex.Length>0){latex=NormalizeEnabled()?FormulaNormalizer.Normalize(latex):latex;Dbg("formula ok: "+latex);return latex;}
   }
   Dbg("formula empty latex");
  }catch(Exception ex){Dbg("formula ex: "+ex.Message);_nextRetryUtc=DateTime.UtcNow.AddSeconds(15);}
  return "";
 }
 static string CleanLatex(string s){
  s=(s??"").Trim();
  while(s.StartsWith("\\ ")||s.StartsWith("\\,")||s.StartsWith("\\;"))s=s.Substring(2).Trim();
  while(s.EndsWith(".")||s.EndsWith("。")||s.EndsWith(";")||s.EndsWith("；"))s=s.Substring(0,s.Length-1).Trim();
  return s;
 }
 // 公式小图：白底、阈值去浅灰水印、按包围盒紧裁、放大 2x 并在四周留白
 static string BoxToBase64(byte[] gray,int w,int h,int x0,int y0,int x1,int y1,double scale,int pad){
  x0=Math.Max(0,Math.Min(w-1,x0));x1=Math.Max(x0,Math.Min(w-1,x1));
  y0=Math.Max(0,Math.Min(h-1,y0));y1=Math.Max(y0,Math.Min(h-1,y1));
  int bw=x1-x0+1,bh=y1-y0+1;
  if(bw<2||bh<2)return "";
  using(Bitmap bmp=new Bitmap(bw,bh,PixelFormat.Format24bppRgb)){
   for(int y=0;y<bh;y++)for(int x=0;x<bw;x++){
    int v=gray[(y0+y)*w+x0+x];if(v>175)v=255;
    bmp.SetPixel(x,y,Color.FromArgb(v,v,v));
   }
   int ow=Math.Max(2,(int)Math.Round(bw*scale))+pad*2,oh=Math.Max(2,(int)Math.Round(bh*scale))+pad*2;
   using(Bitmap canvas=new Bitmap(ow,oh,PixelFormat.Format24bppRgb)){
    using(Graphics g=Graphics.FromImage(canvas)){
     g.Clear(Color.White);g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
     g.DrawImage(bmp,new Rectangle(pad,pad,(int)Math.Round(bw*scale),(int)Math.Round(bh*scale)),0,0,bw,bh,GraphicsUnit.Pixel);
    }
    using(MemoryStream ms=new MemoryStream()){
     canvas.Save(ms,ImageFormat.Png);return Convert.ToBase64String(ms.ToArray());
    }
   }
  }
 }
 static void TrimInk(byte[] gray,int w,int h,out int x0,out int y0,out int x1,out int y1){
  x0=w;y0=h;x1=-1;y1=-1;
  for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(gray[y*w+x]<235){if(x<x0)x0=x;if(x>x1)x1=x;if(y<y0)y0=y;if(y>y1)y1=y;}
  if(x1<x0||y1<y0){x0=0;y0=0;x1=w-1;y1=h-1;}
 }

 static string RecognizeBox(byte[] gray,int w,int h,int x0,int y0,int x1,int y1,double scale){
  if(x1<x0||y1<y0)return "";
  string b64=BoxToBase64(gray,w,h,x0,y0,x1,y1,scale,20);
  return CallFormulaBase64(b64);
 }

 // ---------- 选项公式：先去标签字母、句点与浅灰水印，再逐项识别 ----------
 struct Comp { public int X0,Y0,X1,Y1,Area; }
 static List<Comp> Components(byte[] gray,int w,int h,int[] labels){
  _compPos=new List<Comp>();_compPos.Add(new Comp());
  int n=0;int[] stack=new int[w*h];
  for(int i=0;i<w*h;i++)labels[i]=0;
  for(int sy=0;sy<h;sy++)for(int sx=0;sx<w;sx++){
   int idx=sy*w+sx;if(gray[idx]>=175||labels[idx]!=0)continue;
   n++;int sp=0;stack[sp++]=idx;labels[idx]=n;
   int x0=sx,x1=sx,y0=sy,y1=sy,area=0;
   while(sp>0){
    int p=stack[--sp];int y=p/w,x=p-y*w;area++;
    if(x<x0)x0=x;if(x>x1)x1=x;if(y<y0)y0=y;if(y>y1)y1=y;
    for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
     if(dx==0&&dy==0)continue;int nx=x+dx,ny=y+dy;if(nx<0||ny<0||nx>=w||ny>=h)continue;
     int q=ny*w+nx;if(gray[q]<175&&labels[q]==0){labels[q]=n;stack[sp++]=q;}
    }
   }
   Comp c=new Comp();c.X0=x0;c.Y0=y0;c.X1=x1;c.Y1=y1;c.Area=area;
   _compPos.Add(c);
  }
  List<Comp> list=new List<Comp>();
  for(int i=1;i<=n;i++)list.Add(_compPos[i]);
  return list;
 }
 [ThreadStatic] static List<Comp> _compPos=null;
 static string RecognizeOptionRegion(Bitmap src,OcrOptionRegion reg){
  if(src==null||reg==null||reg.W<4||reg.H<4)return "";
  int sx=(int)Math.Round(reg.X),sy=(int)Math.Round(reg.Y),sw=(int)Math.Round(reg.W),sh=(int)Math.Round(reg.H);
  using(Bitmap crop=new Bitmap(Math.Max(2,sw),Math.Max(2,sh),PixelFormat.Format24bppRgb)){
   using(Graphics g=Graphics.FromImage(crop)){g.DrawImage(src,new Rectangle(0,0,crop.Width,crop.Height),sx,sy,sw,sh,GraphicsUnit.Pixel);}
   byte[] gray;int w,h;if(GrayFromBitmap(crop,out gray,out w,out h)==0)return "";
   _compPos=new List<Comp>();
   int[] labels=new int[w*h];
   List<Comp> comps=Components(gray,w,h,labels);
   if(comps.Count==0)return "";
   bool[] drop=new bool[_compPos.Count];
   for(int i=1;i<_compPos.Count;i++){
    Comp c=_compPos[i];int ch=c.Y1-c.Y0+1;
    if(c.Area<Math.Max(2,h*0.018)){drop[i]=true;continue;}
    // 选项标号后的“.”：小高度、小面积、靠左
    if(c.X1<w*0.30&&ch<h*0.35&&c.Area<h*0.8){drop[i]=true;continue;}
   }
   // 选项字母 A/B/C/D：最左侧大构件，且与后续公式之间有明显间隔
   List<int> big=new List<int>();
   for(int i=1;i<_compPos.Count;i++)if(!drop[i])big.Add(i);
   big.Sort(delegate(int a,int b){return _compPos[a].X0.CompareTo(_compPos[b].X0);});
   if(big.Count>1){
    Comp c0=_compPos[big[0]];
    if(c0.X1<w*0.25){
     int minNext=w+1;
     for(int j=1;j<big.Count;j++){Comp cj=_compPos[big[j]];if(cj.X0>c0.X1&&cj.X0<minNext)minNext=cj.X0;}
     if(minNext<w+1&&minNext-c0.X1>=Math.Max(2,w*0.015))drop[big[0]]=true;
    }
   }
   // 清除被丢弃构件与浅灰水印
   byte[] clean=new byte[w*h];
   for(int y=0;y<h;y++)for(int x=0;x<w;x++){
    int idx=y*w+x;int v=gray[idx];
    if(v>175||(labels[idx]>0&&drop[labels[idx]]))v=255;
    clean[idx]=(byte)v;
   }
   int x0,y0,x1,y1;TrimInk(clean,w,h,out x0,out y0,out x1,out y1);
   string boxRaw=RecognizeBox(clean,w,h,x0,y0,x1,y1,2.0);
   return NormalizeEnabled()?FormulaNormalizer.Normalize(boxRaw):boxRaw;
  }
 }
 public static void RecognizeOptionFormulas(Bitmap src,List<OcrOptionGroup> groups){
  if(src==null||groups==null||groups.Count==0)return;
  if(!AllowExtFormula()){Dbg("RecognizeOptionFormulas skipped: policy disallows external formula");return;}
  Dbg("RecognizeOptionFormulas groups="+groups.Count+" url="+FormulaUrl());
  if(FormulaUrl().Length==0)return;
  foreach(OcrOptionGroup g in groups){
   if(g==null||g.Options==null)continue;
   Dbg("group formula="+g.Formula+" opts="+g.Options.Count+" box="+g.X+","+g.Y+","+g.W+","+g.H);
   foreach(OcrOptionRegion o in g.Options){
    if(o==null)continue;
    try{o.Latex=RecognizeOptionRegion(src,o);Dbg("opt "+o.Key+" latex="+o.Latex);}catch(Exception ex){Dbg("opt ex: "+ex.Message);o.Latex="";}
   }
  }
 }

 // ---------- 第21题这类分段函数：整图交公式引擎会被识别成乱码，改为按行列切格逐格识别 ----------
 static bool IsCjk(char c){return c>=0x4e00&&c<=0x9fff;}
 static int CjkCount(string s){int n=0;if(s!=null)foreach(char c in s)if(IsCjk(c))n++;return n;}
 static bool OverlapOptionGroup(OcrTextLine l,List<OcrOptionGroup> groups){
  if(l==null||groups==null)return false;
  double lx=l.X,ly=l.Y,lx2=l.X+l.W,ly2=l.Y+l.H;
  foreach(OcrOptionGroup g in groups){
   if(g==null)continue;double gx0=g.X-4,gy0=g.Y-4,gx1=g.X+g.W+4,gy1=g.Y+g.H+4;
   double ix=Math.Max(0,Math.Min(lx2,gx1)-Math.Max(lx,gx0)),iy=Math.Max(0,Math.Min(ly2,gy1)-Math.Max(ly,gy0));
   if(ix*iy>0.35*Math.Max(1,l.W*l.H))return true;
  }
  return false;
 }
 static bool HasHole(byte[] gray,int w,int h,int x0,int y0,int x1,int y1){
  int bw=x1-x0+1,bh=y1-y0+1;if(bw<4||bh<4)return false;
  bool[] vis=new bool[bw*bh];int[] st=new int[bw*bh];int sp=0;
  // 从 bbox 边界所有白像素做泛洪，未访问到的白像素即被墨迹包围的孔
  for(int x=0;x<bw;x++){int[] ys={0,bh-1};foreach(int y in ys){int p=y*bw+x;if(gray[(y0+y)*w+x0+x]>=175&&!vis[p]){vis[p]=true;st[sp++]=p;}}}
  for(int y=0;y<bh;y++){int[] xs={0,bw-1};foreach(int x in xs){int p=y*bw+x;if(gray[(y0+y)*w+x0+x]>=175&&!vis[p]){vis[p]=true;st[sp++]=p;}}}
  while(sp>0){int p=st[--sp];int y=p/bw,x=p-y*bw;
   if(x>0){int q=p-1;if(!vis[q]&&gray[(y0+y)*w+x0+x-1]>=175){vis[q]=true;st[sp++]=q;}}
   if(x+1<bw){int q=p+1;if(!vis[q]&&gray[(y0+y)*w+x0+x+1]>=175){vis[q]=true;st[sp++]=q;}}
   if(y>0){int q=p-bw;if(!vis[q]&&gray[(y0+y-1)*w+x0+x]>=175){vis[q]=true;st[sp++]=q;}}
   if(y+1<bh){int q=p+bw;if(!vis[q]&&gray[(y0+y+1)*w+x0+x]>=175){vis[q]=true;st[sp++]=q;}}
  }
  for(int y=0;y<bh;y++)for(int x=0;x<bw;x++){
   int p=y*bw+x;if(gray[(y0+y)*w+x0+x]>=175&&!vis[p])return true;
  }
  return false;
 }
 static bool IsZeroCell(byte[] gray,int w,int h,int x0,int y0,int x1,int y1){
  int bw=x1-x0+1,bh=y1-y0+1;if(bh<6)return false;
  double asp=(double)bw/bh;if(asp<0.32||asp>0.82)return false;
  return HasHole(gray,w,h,x0,y0,x1,y1);
 }
 static string RecognizePiecewise(Bitmap src,int rx,int ry,int rw,int rh){
  if(src==null||rw<40||rh<28)return "";
  rx=Math.Max(0,Math.Min(src.Width-2,rx));ry=Math.Max(0,Math.Min(src.Height-2,ry));
  rw=Math.Min(rw,src.Width-rx);rh=Math.Min(rh,src.Height-ry);
  using(Bitmap crop=new Bitmap(rw,rh,PixelFormat.Format24bppRgb)){
   using(Graphics g=Graphics.FromImage(crop)){g.DrawImage(src,new Rectangle(0,0,rw,rh),rx,ry,rw,rh,GraphicsUnit.Pixel);}
   byte[] gray;int w,h;if(GrayFromBitmap(crop,out gray,out w,out h)==0)return "";
   int[] labels=new int[w*h];_compPos=new List<Comp>();
   List<Comp> comps=Components(gray,w,h,labels);
   int braceId=0;int bestH=0;
   for(int i=1;i<_compPos.Count;i++){
    Comp c=_compPos[i];int cw=c.X1-c.X0+1,ch=c.Y1-c.Y0+1;
    if(ch>bestH&&ch>=h*0.5&&cw<=Math.Max(h*0.18,42)&&c.X0<w*0.42&&c.Area>30){bestH=ch;braceId=i;}
   }
   if(braceId==0)return "";
   Comp bz=_compPos[braceId];
   // 前缀（如 ψ(x)=）：大括号左侧，垂直方向只取大括号中段，避免带入上方中文/下方空白影响公式引擎
   string prefix="";
   if(bz.X0>12){
    int bh=bz.Y1-bz.Y0+1;
    int py0=Math.Max(0,bz.Y0+(int)Math.Round(bh*0.28));
    int py1=Math.Min(h-1,bz.Y0+(int)Math.Round(bh*0.72));
    int pw=bz.X0-2,ph=py1-py0+1;
    if(pw>10&&ph>10){
     byte[] pre=CropGray(gray,w,h,0,py0,pw-1,py1);
     for(int i=0;i<pre.Length;i++)if(pre[i]>175)pre[i]=255;
     int px0,pyy0,px1,pyy1;TrimInk(pre,pw,ph,out px0,out pyy0,out px1,out pyy1);
     prefix=CleanLatex(RecognizeBox(pre,pw,ph,px0,pyy0,px1,pyy1,2.0));
    }
   }
   // 横向投影切行（排除大括号与左侧前缀）
   int startX=bz.X1+3;if(startX>=w-4)return "";
   List<int[]> rows=new List<int[]>();
   int st=-1,last=-1;
   for(int y=0;y<h;y++){
    int cnt=0;for(int x=startX;x<w;x++)if(labels[y*w+x]>0&&labels[y*w+x]!=braceId)cnt++;
    if(cnt>=1){if(st<0)st=y;last=y;}
    else if(st>=0&&y-last>Math.Max(4,(int)Math.Round(h*0.035))){rows.Add(new int[]{st,last});st=-1;}
   }
   if(st>=0)rows.Add(new int[]{st,last});
   List<int[]> keep=new List<int[]>();
   foreach(int[] r in rows)if(r[1]-r[0]+1>=Math.Max(5,h*0.10))keep.Add(r);
   if(keep.Count<2||keep.Count>4)return "";
   List<string> parts=new List<string>();
   foreach(int[] r in keep){
    int ry0=r[0],ry1=r[1];
    // 行内纵向投影切列：表达式列与条件列之间应有明显空隙
    List<int[]> runs=new List<int[]>();int cst=-1,clast=-1;
    for(int x=startX;x<w;x++){
     int cnt=0;for(int y=ry0;y<=ry1;y++)if(labels[y*w+x]>0&&labels[y*w+x]!=braceId)cnt++;
     if(cnt>=1){if(cst<0)cst=x;clast=x;}
     else if(cst>=0&&x-clast>Math.Max(4,(int)Math.Round(w*0.010))){runs.Add(new int[]{cst,clast});cst=-1;}
    }
    if(cst>=0)runs.Add(new int[]{cst,clast});
    if(runs.Count<2)return "";
    int split=-1,gapMax=0;
    for(int i=0;i<runs.Count-1;i++){int gap=runs[i+1][0]-runs[i][1];if(gap>gapMax){gapMax=gap;split=i;}}
    if(gapMax<Math.Max(16,(int)Math.Round(w*0.055)))return "";
    int lx0=runs[0][0],lx1=runs[split][1],rx0=runs[split+1][0],rx1=runs[runs.Count-1][1];
    // 收紧左/右单元格的纵向墨迹范围
    int ly0=ry1+1,ly1=ry0-1,ryt0=ry1+1,ryt1=ry0-1;
    for(int x=lx0;x<=lx1;x++)for(int y=ry0;y<=ry1;y++)if(labels[y*w+x]>0&&labels[y*w+x]!=braceId){if(y<ly0)ly0=y;if(y>ly1)ly1=y;}
    for(int x=rx0;x<=rx1;x++)for(int y=ry0;y<=ry1;y++)if(labels[y*w+x]>0&&labels[y*w+x]!=braceId){if(y<ryt0)ryt0=y;if(y>ryt1)ryt1=y;}
    if(ly1<ly0||ryt1<ryt0)return "";
    string left=CleanLatex(IsZeroCell(gray,w,h,lx0,ly0,lx1,ly1)?"0":RecognizeBox(gray,w,h,lx0,ly0,lx1,ly1,2.0));
    string right=CleanLatex(RecognizeBox(gray,w,h,rx0,ryt0,rx1,ryt1,2.0));
    if(left.Length==0||right.Length==0)return "";
    parts.Add(left+" & "+right);
   }
   if(parts.Count<2)return "";
   if(prefix.Length==0)prefix="";
   StringBuilder sb=new StringBuilder();
   sb.Append(prefix);
   if(prefix.Length>0&&!prefix.EndsWith("=")&&!prefix.EndsWith("="))sb.Append("");
   sb.Append("\\begin{cases}");
   for(int i=0;i<parts.Count;i++){if(i>0)sb.Append(" \\\\ ");sb.Append(parts[i]);}
   sb.Append("\\end{cases}");
   string casesRaw=sb.ToString();
   return NormalizeEnabled()?FormulaNormalizer.Normalize(casesRaw):casesRaw;
  }
 }
 public static List<OcrFormulaBlock> FindBlocks(Bitmap src,List<OcrBox> boxes,List<OcrTextLine> lines,List<OcrOptionGroup> optionGroups){
  List<OcrFormulaBlock> blocks=new List<OcrFormulaBlock>();
  if(src==null||lines==null||lines.Count==0||!AllowExtFormula()||FormulaUrl().Length==0){Dbg("FindBlocks early lines="+(lines==null?0:lines.Count)+" url="+FormulaUrl());return blocks;}
  Dbg("FindBlocks lines="+lines.Count+" optionGroups="+(optionGroups==null?0:optionGroups.Count));
  // 候选数学行：中文极少，含数学符号或公式片段
  bool[] math=new bool[lines.Count];
  for(int i=0;i<lines.Count;i++){
   OcrTextLine l=lines[i];if(l==null||string.IsNullOrWhiteSpace(l.Text))continue;
   string t=l.Text.Trim();
   if(t.Length>90||CjkCount(t)>2)continue;
   if(OverlapOptionGroup(l,optionGroups))continue;
   bool sym=t.IndexOf('{')>=0||t.IndexOf('√')>=0||t.IndexOf('≤')>=0||t.IndexOf('≥')>=0||t.IndexOf('>')>=0||t.IndexOf('<')>=0||t.IndexOf('=')>=0;
   if(sym)math[i]=true;
  }
  bool[] used=new bool[lines.Count];
  int mathCount=0;foreach(bool b in math)if(b)mathCount++;
  Dbg("FindBlocks mathCount="+mathCount);
  for(int i=0;i<lines.Count;i++){
   if(math[i])Dbg("math line y="+lines[i].Y+" x="+lines[i].X+" w="+lines[i].W+" h="+lines[i].H+" text="+lines[i].Text);
  }
  for(int i=0;i<lines.Count;i++){
   if(!math[i]||used[i])continue;
   if(lines[i].Text.IndexOf('{')!=-1){
    // 以含“{”的公式行为锚点，向上/下吸纳相邻的短数学行
    List<int> cluster=new List<int>();cluster.Add(i);
    for(int pass=0;pass<2;pass++){
     int topIdx=cluster[0],botIdx=cluster[0];
     foreach(int idx in cluster){if(lines[idx].Y<lines[topIdx].Y)topIdx=idx;if(lines[idx].Y>lines[botIdx].Y)botIdx=idx;}
     int up=NearestMathLine(lines,math,used,cluster,topIdx,-1);
     if(up>=0){cluster.Add(up);continue;}
     int down=NearestMathLine(lines,math,used,cluster,botIdx,1);
     if(down>=0)cluster.Add(down);
    }
    if(cluster.Count<2){Dbg("anchor i="+i+" no neighbor cluster=1");continue;}
    int x0=int.MaxValue,y0=int.MaxValue,x1=0,y1=0;
    foreach(int idx in cluster){OcrTextLine l=lines[idx];x0=Math.Min(x0,(int)Math.Floor(l.X));y0=Math.Min(y0,(int)Math.Floor(l.Y));x1=Math.Max(x1,(int)Math.Ceiling(l.X+l.W));y1=Math.Max(y1,(int)Math.Ceiling(l.Y+l.H));}
    int rx=Math.Max(0,x0-8),ry=Math.Max(0,y0-8),rw=Math.Min(src.Width-rx,x1-x0+16),rh=Math.Min(src.Height-ry,y1-y0+18);
    string latex=null;
    try{latex=RecognizePiecewise(src,rx,ry,rw,rh);}catch(Exception ex){Dbg("piecewise ex "+ex.Message);latex=null;}
    Dbg("anchor i="+i+" cluster="+cluster.Count+" rect="+rx+","+ry+","+rw+","+rh+" latex="+(latex??"null"));
    if(!string.IsNullOrEmpty(latex)&&latex.IndexOf("\\begin{cases}")>=0){
     OcrFormulaBlock fb=new OcrFormulaBlock();fb.X=rx;fb.Y=ry;fb.W=rw;fb.H=rh;fb.Latex=latex;blocks.Add(fb);
     foreach(int idx in cluster)used[idx]=true;
    }
   }
  }
  return blocks;
 }
 static int NearestMathLine(List<OcrTextLine> lines,bool[] math,bool[] used,List<int> cluster,int curIdx,int dir){
  OcrTextLine cur=lines[curIdx];int pick=-1;double best=double.MaxValue;
  for(int j=0;j<lines.Count;j++){
   if(j==curIdx||used[j]||!math[j]||cluster.Contains(j))continue;
   OcrTextLine b=lines[j];
   double gap=dir<0?(cur.Y-(b.Y+b.H)):(b.Y-(cur.Y+cur.H));
   double maxH=Math.Max(cur.H,b.H);
   if(gap<-maxH*0.5||gap>maxH*1.8+14)continue;
   double overlap=Math.Min(cur.X+cur.W,b.X+b.W)-Math.Max(cur.X,b.X);
   if(overlap<Math.Min(cur.W,b.W)*0.25)continue;
   double dist=Math.Abs(b.Y-cur.Y);
   if(dist<best){best=dist;pick=j;}
  }
  return pick;
 }
}