using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
namespace MikuPlayerReplacer
{
    internal static class ModelLocalSettings
    {
        public static Dictionary<string,object> Read(string model)
        {try{string path=model+".mms.json";return File.Exists(path)?VrmReader.Json.Parse(File.ReadAllText(path,Encoding.UTF8)) as Dictionary<string,object>:null;}catch(IOException){return null;}catch(ArgumentException){return null;}catch(FormatException){return null;}}
        public static float HairProtection(Dictionary<string,object> row){object value;float number;if(row!=null&&row.TryGetValue("hairRootProtection",out value)&&float.TryParse(Convert.ToString(value,System.Globalization.CultureInfo.InvariantCulture),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out number)&&!float.IsNaN(number)&&!float.IsInfinity(number))return Math.Max(0,Math.Min(.2f,number));return .04f;}
        public static void SaveHairProtection(string model,float length)
        {
            lock(typeof(ModelLocalSettings)){
                string path=model+".mms.json";
                var row=File.Exists(path)?VrmReader.Json.Parse(File.ReadAllText(path,Encoding.UTF8)) as Dictionary<string,object>:new Dictionary<string,object>();
                if(row==null)throw new FormatException("Invalid model settings");
                row["hairRootProtection"]=Math.Max(0,Math.Min(.2f,length));
                var json=new StringBuilder();WriteJson(json,row);string text=json.Append('\n').ToString();
                File.WriteAllText(path+".tmp",text,new UTF8Encoding(false));if(File.Exists(path))File.Replace(path+".tmp",path,null);else File.Move(path+".tmp",path);
            }
        }
        private static void WriteJson(StringBuilder text,object value)
        {
            if(value==null){text.Append("null");return;}
            var map=value as Dictionary<string,object>;if(map!=null){text.Append('{');bool comma=false;foreach(var pair in map){if(comma)text.Append(',');comma=true;text.Append(Quote(pair.Key)).Append(':');WriteJson(text,pair.Value);}text.Append('}');return;}
            var list=value as List<object>;if(list!=null){text.Append('[');for(int i=0;i<list.Count;i++){if(i>0)text.Append(',');WriteJson(text,list[i]);}text.Append(']');return;}
            if(value is string){text.Append(Quote((string)value));return;}
            if(value is bool){text.Append((bool)value?"true":"false");return;}
            text.Append(Convert.ToString(value,System.Globalization.CultureInfo.InvariantCulture));
        }
        public static HashSet<string> Names(Dictionary<string,object> row,string key)
        {object value;if(row==null||!row.TryGetValue(key,out value))return null;var list=value as List<object>;return list==null?null:new HashSet<string>(list.Select(x=>(string)x),StringComparer.Ordinal);}
        public static string Quote(string text)
        {var s=new StringBuilder("\"");foreach(char c in text??""){switch(c){case '"':s.Append("\\\"");break;case '\\':s.Append("\\\\");break;case '\n':s.Append("\\n");break;case '\r':s.Append("\\r");break;case '\t':s.Append("\\t");break;default:if(c<32)s.Append("\\u"+((int)c).ToString("x4"));else s.Append(c);break;}}return s.Append('"').ToString();}
        public static void Save(string model,string id,string label,string[] hidden,string[] glow)
        {SaveWithStrength(model,id,label,hidden,glow,Strengths(Read(model)));}
        public static Dictionary<string,float> Strengths(Dictionary<string,object> row)
        {return Levels(row,"glowStrength");}
        public static Dictionary<string,float> LightStrengths(Dictionary<string,object> row)
        {return Levels(row,"lightStrength");}
        private static Dictionary<string,float> Levels(Dictionary<string,object> row,string key)
        {
            var result=new Dictionary<string,float>(StringComparer.Ordinal);object values;
            if(row!=null&&row.TryGetValue(key,out values))
            {var map=values as Dictionary<string,object>;if(map!=null)foreach(var pair in map){float value;try{value=Convert.ToSingle(pair.Value,System.Globalization.CultureInfo.InvariantCulture);}catch{continue;}if(!float.IsNaN(value)&&!float.IsInfinity(value))result[pair.Key]=Math.Max(0,Math.Min(3,value));}}
            return result;
        }
        public static void SaveWithStrength(string model,string id,string label,string[] hidden,string[] glow,Dictionary<string,float> strength)
        {
            var previous=Read(model);var disabled=Names(previous,"lightDisabled");
            SaveWithLighting(model,id,label,hidden,glow,strength,disabled!=null?disabled.ToArray():new string[0],LightStrengths(previous));
        }
        public static void SaveWithLighting(string model,string id,string label,string[] hidden,string[] glow,Dictionary<string,float> strength,string[] lightDisabled,Dictionary<string,float> lightStrength)
        {
            string path=model+".mms.json";
            string text="{\n  \"version\": 1,\n  \"id\": "+Quote(id)+",\n  \"label\": "+Quote(label)+",\n  \"hidden\": ["+string.Join(",",hidden.Select(Quote).ToArray())+"],\n  \"glow\": ["+string.Join(",",glow.Select(Quote).ToArray())+"]\n}\n";
            string map=string.Join(",",strength.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>Quote(p.Key)+":"+p.Value.ToString("R",System.Globalization.CultureInfo.InvariantCulture)).ToArray());
            text=text.Substring(0,text.LastIndexOf('}')).TrimEnd()+",\n  \"glowStrength\": {"+map+"}\n}\n";
            string lightMap=string.Join(",",lightStrength.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>Quote(p.Key)+":"+p.Value.ToString("R",System.Globalization.CultureInfo.InvariantCulture)).ToArray());
            text=text.Substring(0,text.LastIndexOf('}')).TrimEnd()+",\n  \"lightDisabled\": ["+string.Join(",",lightDisabled.OrderBy(n=>n,StringComparer.Ordinal).Select(Quote).ToArray())+"],\n  \"lightStrength\": {"+lightMap+"}\n}\n";
            lock(typeof(ModelLocalSettings)){var previous=Read(model);if(previous!=null&&previous.ContainsKey("hairRootProtection"))text=text.Substring(0,text.LastIndexOf('}')).TrimEnd()+",\n  \"hairRootProtection\": "+HairProtection(previous).ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"\n}\n";if(File.Exists(path)&&File.ReadAllText(path,Encoding.UTF8)==text)return;File.WriteAllText(path+".tmp",text,new UTF8Encoding(false));if(File.Exists(path))File.Replace(path+".tmp",path,null);else File.Move(path+".tmp",path);}
        }
    }
}
