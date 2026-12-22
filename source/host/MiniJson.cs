using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

static class MiniJson {
 public static string Write(object v){var sb=new StringBuilder();WriteValue(sb,v);return sb.ToString();}
 static void WriteValue(StringBuilder sb,object v){
  if(v==null){sb.Append("null");return;}
  string s=v as string;if(s!=null){WriteString(sb,s);return;}
  if(v is bool){sb.Append((bool)v?"true":"false");return;}
  if(v is int||v is long||v is short||v is byte){sb.Append(Convert.ToInt64(v,CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));return;}
  if(v is float||v is double||v is decimal){
   double d=Convert.ToDouble(v,CultureInfo.InvariantCulture);
   if(double.IsNaN(d)||double.IsInfinity(d))sb.Append("null");else sb.Append(d.ToString("R",CultureInfo.InvariantCulture));
   return;
  }
  IDictionary<string,object> dict=v as IDictionary<string,object>;
  if(dict!=null){
   sb.Append('{');bool first=true;
   foreach(var kv in dict){if(!first)sb.Append(',');first=false;WriteString(sb,kv.Key);sb.Append(':');WriteValue(sb,kv.Value);}
   sb.Append('}');return;
  }
  IDictionary idict=v as IDictionary;
  if(idict!=null){
   sb.Append('{');bool first=true;
   foreach(DictionaryEntry kv in idict){if(!first)sb.Append(',');first=false;WriteString(sb,Convert.ToString(kv.Key,CultureInfo.InvariantCulture));sb.Append(':');WriteValue(sb,kv.Value);}
   sb.Append('}');return;
  }
  IEnumerable list=v as IEnumerable;
  if(list!=null){
   sb.Append('[');bool first=true;
   foreach(object item in list){if(!first)sb.Append(',');first=false;WriteValue(sb,item);}
   sb.Append(']');return;
  }
  WriteString(sb,v.ToString());
 }
 static void WriteString(StringBuilder sb,string s){
  sb.Append('"');
  foreach(char c in s){
   switch(c){
    case '"':sb.Append("\\\"");break;
    case '\\':sb.Append("\\\\");break;
    case '\b':sb.Append("\\b");break;
    case '\f':sb.Append("\\f");break;
    case '\n':sb.Append("\\n");break;
    case '\r':sb.Append("\\r");break;
    case '\t':sb.Append("\\t");break;
    default:
     if(c<0x20)sb.Append("\\u").Append(((int)c).ToString("x4"));
     else sb.Append(c);
     break;
   }
  }
  sb.Append('"');
 }
 public static object Parse(string s){
  if(s==null)throw new FormatException("空内容");
  int i=0;object v=ParseValue(s,ref i);SkipWs(s,ref i);
  if(i<s.Length)throw new FormatException("多余内容");
  return v;
 }
 public static object TryParse(string s){try{return Parse(s);}catch{return null;}}
 static void SkipWs(string s,ref int i){while(i<s.Length&&char.IsWhiteSpace(s[i]))i++;}
 static object ParseValue(string s,ref int i){
  SkipWs(s,ref i);if(i>=s.Length)throw new FormatException("意外结束");
  char c=s[i];
  if(c=='{')return ParseObject(s,ref i);
  if(c=='[')return ParseArray(s,ref i);
  if(c=='"')return ParseString(s,ref i);
  if(c=='t'){Expect(s,ref i,"true");return true;}
  if(c=='f'){Expect(s,ref i,"false");return false;}
  if(c=='n'){Expect(s,ref i,"null");return null;}
  if(c=='-'||(c>='0'&&c<='9'))return ParseNumber(s,ref i);
  throw new FormatException("无法识别字符");
 }
 static void Expect(string s,ref int i,string word){
  if(i+word.Length>s.Length||string.CompareOrdinal(s,i,word,0,word.Length)!=0)throw new FormatException("无法识别内容");
  i+=word.Length;
 }
 static Dictionary<string,object> ParseObject(string s,ref int i){
  var d=new Dictionary<string,object>();i++;SkipWs(s,ref i);
  if(i<s.Length&&s[i]=='}'){i++;return d;}
  while(true){
   SkipWs(s,ref i);if(i>=s.Length||s[i]!='"')throw new FormatException("缺少键名");
   string k=ParseString(s,ref i);SkipWs(s,ref i);if(i>=s.Length||s[i]!=':')throw new FormatException("缺少冒号");i++;
   d[k]=ParseValue(s,ref i);SkipWs(s,ref i);
   if(i>=s.Length)throw new FormatException("对象未结束");
   if(s[i]==','){i++;continue;}
   if(s[i]=='}'){i++;return d;}
   throw new FormatException("对象格式有误");
  }
 }
 static List<object> ParseArray(string s,ref int i){
  var a=new List<object>();i++;SkipWs(s,ref i);
  if(i<s.Length&&s[i]==']'){i++;return a;}
  while(true){
   a.Add(ParseValue(s,ref i));SkipWs(s,ref i);
   if(i>=s.Length)throw new FormatException("数组未结束");
   if(s[i]==','){i++;continue;}
   if(s[i]==']'){i++;return a;}
   throw new FormatException("数组格式有误");
  }
 }
 static string ParseString(string s,ref int i){
  var sb=new StringBuilder();i++;
  while(i<s.Length){
   char c=s[i++];
   if(c=='"')return sb.ToString();
   if(c=='\\'){
    if(i>=s.Length)throw new FormatException("转义不完整");
    char e=s[i++];
    switch(e){
     case '"':sb.Append('"');break;
     case '\\':sb.Append('\\');break;
     case '/':sb.Append('/');break;
     case 'b':sb.Append('\b');break;
     case 'f':sb.Append('\f');break;
     case 'n':sb.Append('\n');break;
     case 'r':sb.Append('\r');break;
     case 't':sb.Append('\t');break;
     case 'u':
      if(i+4>s.Length)throw new FormatException("转义不完整");
      sb.Append((char)int.Parse(s.Substring(i,4),NumberStyles.HexNumber,CultureInfo.InvariantCulture));i+=4;break;
     default:sb.Append(e);break;
    }
   }else sb.Append(c);
  }
  throw new FormatException("字符串未结束");
 }
 static object ParseNumber(string s,ref int i){
  int start=i;bool isFloat=false;
  if(s[i]=='-')i++;
  while(i<s.Length&&s[i]>='0'&&s[i]<='9')i++;
  if(i<s.Length&&s[i]=='.'){isFloat=true;i++;while(i<s.Length&&s[i]>='0'&&s[i]<='9')i++;}
  if(i<s.Length&&(s[i]=='e'||s[i]=='E')){isFloat=true;i++;if(i<s.Length&&(s[i]=='+'||s[i]=='-'))i++;while(i<s.Length&&s[i]>='0'&&s[i]<='9')i++;}
  string t=s.Substring(start,i-start);if(t.Length==0||t=="-")throw new FormatException("数字格式有误");
  if(!isFloat){long l;if(long.TryParse(t,NumberStyles.Integer,CultureInfo.InvariantCulture,out l))return l;}
  return double.Parse(t,NumberStyles.Float,CultureInfo.InvariantCulture);
 }
 public static Dictionary<string,object> Obj(object o){return o as Dictionary<string,object>;}
 public static string Str(Dictionary<string,object> o,string key,string def){
  if(o==null)return def;object v;if(!o.TryGetValue(key,out v)||v==null)return def;
  string s=v as string;if(s!=null)return s;return Convert.ToString(v,CultureInfo.InvariantCulture);
 }
 public static List<string> Strings(object o){
  var list=new List<string>();if(o==null)return list;
  string one=o as string;if(one!=null){if(one.Length>0)list.Add(one);return list;}
  IEnumerable en=o as IEnumerable;if(en==null)return list;
  foreach(object item in en){
   if(item==null)continue;string s=item as string;
   if(s==null){
    if(item is IDictionary||item is IEnumerable)continue;
    s=Convert.ToString(item,CultureInfo.InvariantCulture);
   }
   if(s!=null&&s.Trim().Length>0)list.Add(s.Trim());
  }
  return list;
 }
}