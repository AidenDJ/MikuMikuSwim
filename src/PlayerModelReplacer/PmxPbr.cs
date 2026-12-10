using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;

namespace MikuPlayerReplacer
{
    internal sealed class PmxPbrData
    {
        public string Normal,MetallicMap,RoughnessMap,SmoothnessMap,Occlusion,Emission,Height,Packed;
        public string Layout="RMO";
        public float NormalScale=1,Metallic=0,Roughness=.5f,OcclusionStrength=1,HeightScale=.02f;
        public Color EmissionColor=Color.white;
        public bool FlipNormalY;
        public bool HasMaps {get{return new[]{Normal,MetallicMap,RoughnessMap,SmoothnessMap,Occlusion,Emission,Height,Packed}.Any(p=>!string.IsNullOrEmpty(p));}}
    }

    // PMX has diffuse/sphere/toon slots, but no standard PBR slots. Discover
    // unambiguous companion files; explicit per-material metadata takes priority.
    internal static class PmxPbrDiscovery
    {
        private static readonly HashSet<string> Images=new HashSet<string>(new[]{".png",".jpg",".jpeg",".tga",".bmp",".dds"},StringComparer.OrdinalIgnoreCase);
        public static void Apply(PmxData model,string path)
        {
            string root=Path.GetDirectoryName(Path.GetFullPath(path));
            var index=new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach(var file in Directory.EnumerateFiles(root,"*",SearchOption.AllDirectories).Where(f=>Images.Contains(Path.GetExtension(f))))
            {
                string key=Stem(file);List<string> files;if(!index.TryGetValue(key,out files))index[key]=files=new List<string>();files.Add(file);
            }
            Dictionary<string,object> overrides=null;
            string config=Path.ChangeExtension(path,".mms-materials.json");if(!File.Exists(config))config=Path.Combine(root,"mms-materials.json");
            if(File.Exists(config))
            {
                var document=VrmReader.Json.Parse(File.ReadAllText(config,Encoding.UTF8)) as Dictionary<string,object>;
                object values;if(document==null||!document.TryGetValue("materials",out values)||(overrides=values as Dictionary<string,object>)==null)
                    throw new InvalidDataException("PBR material configuration requires a materials object: "+config);
            }
            foreach(var material in model.Materials)
            {
                var p=new PmxPbrData();
                var keys=new[]{Base(Stem(material.Texture??"")),Stem(material.Name??""),Stem(material.EnglishName??"")}.Where(k=>k.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                Func<string[],string> find=suffixes=>Find(index,keys,suffixes,root,material.Texture);
                p.Normal=find(new[]{"_normal","_normalgl","_normal_gl","_nrm","_nor","_n"});
                if(p.Normal==null){p.Normal=find(new[]{"_normaldx","_normal_dx"});p.FlipNormalY=p.Normal!=null;}
                p.MetallicMap=find(new[]{"_metallic","_metalness","_metal"});p.RoughnessMap=find(new[]{"_roughness","_rough"});
                p.SmoothnessMap=find(new[]{"_smoothness","_smooth"});p.Occlusion=find(new[]{"_occlusion","_ao"});
                p.Emission=find(new[]{"_emission","_emissive"});p.Height=find(new[]{"_height","_displacement"});
                foreach(string layout in new[]{"RMO","ORM","RMA"})
                {p.Packed=find(new[]{"_"+layout.ToLowerInvariant()});if(p.Packed!=null){p.Layout=layout;break;}}
                Dictionary<string,object> settings=null;object value;
                if(overrides!=null&&(overrides.TryGetValue(material.Name??"",out value)||overrides.TryGetValue(material.EnglishName??"",out value)))settings=value as Dictionary<string,object>;
                if(settings!=null)
                {
                    if(settings.TryGetValue("enabled",out value)&&!Convert.ToBoolean(value)){material.Pbr=null;continue;}
                    p.Normal=Map(settings,"normal",p.Normal,root);p.MetallicMap=Map(settings,"metallicMap",p.MetallicMap,root);
                    p.RoughnessMap=Map(settings,"roughnessMap",p.RoughnessMap,root);p.SmoothnessMap=Map(settings,"smoothnessMap",p.SmoothnessMap,root);
                    p.Occlusion=Map(settings,"occlusion",p.Occlusion,root);p.Emission=Map(settings,"emission",p.Emission,root);
                    p.Height=Map(settings,"height",p.Height,root);p.Packed=Map(settings,"packed",p.Packed,root);
                    if(settings.TryGetValue("layout",out value))p.Layout=Convert.ToString(value).ToUpperInvariant();
                    if(p.Layout!="RMO"&&p.Layout!="ORM"&&p.Layout!="RMA")throw new InvalidDataException("Unknown PBR packed layout: "+p.Layout);
                    p.NormalScale=Number(settings,"normalScale",p.NormalScale,0,8);p.Roughness=Number(settings,"roughness",p.Roughness,0,1);
                    p.Metallic=Number(settings,"metallic",p.Metallic,0,1);p.OcclusionStrength=Number(settings,"occlusionStrength",1,0,1);
                    p.HeightScale=Number(settings,"heightScale",.02f,0,.08f);
                    if(settings.TryGetValue("flipNormalY",out value))p.FlipNormalY=Convert.ToBoolean(value);
                    if(settings.TryGetValue("emissionColor",out value))
                    {var rgb=value as List<object>;if(rgb==null||rgb.Count!=3)throw new InvalidDataException("emissionColor must have three components");var c=rgb.Select(v=>Convert.ToSingle(v,CultureInfo.InvariantCulture)).ToArray();if(c.Any(v=>float.IsNaN(v)||float.IsInfinity(v)||v<0))throw new InvalidDataException("Invalid emissionColor");p.EmissionColor=new Color(c[0],c[1],c[2],1);}
                }
                material.Pbr=p.HasMaps||settings!=null?p:null;
            }
        }
        private static float Number(Dictionary<string,object> settings,string key,float fallback,float min,float max)
        {object v;if(!settings.TryGetValue(key,out v))return fallback;float n=Convert.ToSingle(v,CultureInfo.InvariantCulture);if(float.IsNaN(n)||float.IsInfinity(n)||n<min||n>max)throw new InvalidDataException("Invalid PBR value: "+key);return n;}
        private static string Map(Dictionary<string,object> settings,string key,string fallback,string root)
        {
            object value;if(!settings.TryGetValue(key,out value))return fallback;
            string name=Convert.ToString(value);if(string.IsNullOrWhiteSpace(name))return null;
            string full=Path.GetFullPath(Path.Combine(root,name.Replace('/',Path.DirectorySeparatorChar)));
            if(!full.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!File.Exists(full))throw new InvalidDataException("PBR map must exist inside the model folder: "+name);
            return full;
        }
        private static string Stem(string path)
        {
            // Material labels may contain Windows-invalid filename characters.
            string name=path.Replace('\\','/');name=name.Substring(name.LastIndexOf('/')+1);int dot=name.LastIndexOf('.');if(dot>0)name=name.Substring(0,dot);
            return Regex.Replace(name.ToLowerInvariant(),@"_\d{2}_\d{2}_\d{4}$","");
        }
        private static string Base(string name)
        {return Regex.Replace(name,@"(?:_basecolor|_base_color|_albedo|_diffuse|_color|_col|_da|_d|_c)$","");}
        private static string Find(Dictionary<string,List<string>> index,string[] keys,string[] suffixes,string root,string diffuse)
        {
            string adjacent=null;
            try{adjacent=Path.GetDirectoryName(Path.Combine(root,TexturePaths.Normalize(diffuse??"")));}
            catch(ArgumentException){}catch(NotSupportedException){}
            foreach(string key in keys)foreach(string suffix in suffixes)
            {
                List<string> hits;if(!index.TryGetValue(key+suffix,out hits))continue;
                var nearby=hits.Where(f=>string.Equals(Path.GetDirectoryName(f),adjacent,StringComparison.OrdinalIgnoreCase)).ToArray();
                if(nearby.Length==1)return nearby[0];if(hits.Count==1)return hits[0];
            }
            return null; // Ambiguous duplicates require explicit metadata.
        }
    }

    internal static class PmxSphereRendering
    {
        public static bool Supported(MaterialData data)
        {return !string.IsNullOrEmpty(data.Sphere)&&(data.SphereMode==1||data.SphereMode==2);}
        public static void Bind(Material material,MaterialData data,Func<string,Texture2D> load)
        {
            if(!Supported(data))return;
            var map=load(data.Sphere);
            if(map==null){if(NativeVrmLoader.Log!=null)NativeVrmLoader.Log("PMX sphere FAILED material="+data.Name+" mode="+data.SphereMode+" reference="+data.Sphere);return;}
            if(NativeVrmLoader.Log!=null)NativeVrmLoader.Log("PMX sphere bound material="+data.Name+" mode="+data.SphereMode+" reference="+data.Sphere+" size="+map.width+"x"+map.height);
            material.SetTexture("_MMSSphereMap",map);material.SetFloat("_MMSSphereMode",data.SphereMode);
        }
        public static Material Create(MaterialData data,Shader shader,Func<string,Texture2D> load,bool blend,float cutoff)
        {
            var plain=new MaterialData{Name=data.Name,Texture=data.Texture,Diffuse=data.Diffuse,Alpha=data.Alpha,Cull=data.Cull,Pbr=new PmxPbrData{Metallic=0,Roughness=1}};
            var material=PmxPbrRendering.Create(plain,shader,load(data.Texture),(path,linear)=>null,p=>null,blend,cutoff);
            material.SetOverrideTag("MMS_PmxPBR","");material.SetOverrideTag("MMS_PmxSphere","1");material.name="Miku_Sphere_"+data.Name;
            material.SetFloat("_MMSSphereUseSpecular",1);material.SetColor("_MMSSphereSpecular",data.PmxSpecular);
            material.SetFloat("_Glossiness",1-Mathf.Pow(2f/(Mathf.Max(0,data.PmxSpecularPower)+2f),.25f));
            Bind(material,data,load);return material;
        }
    }
    internal static class PmxPbrRendering
    {
        public static Material CreateDiffuse(MaterialData data,Shader shader,Texture2D texture,bool blend,float cutoff)
        {
            var plain=new MaterialData{Name=data.Name,Texture=data.Texture,Diffuse=data.Diffuse,Alpha=data.Alpha,Cull=data.Cull,Pbr=new PmxPbrData{Metallic=0,Roughness=1}};
            var material=Create(plain,shader,texture,(path,linear)=>null,p=>null,blend,cutoff);
            material.SetOverrideTag("MMS_PmxDiffuse","1");return material;
        }
        public static bool IsCompatible(Material material,MaterialData data)
        {return (data.Pbr!=null||PmxSphereRendering.Supported(data)||(material!=null&&material.GetTag("MMS_PmxDiffuse",false)=="1"))&&material!=null&&material.shader!=null&&material.shader.name=="MMS/NativePBR"&&(material.GetTag("MMS_PmxPBR",false)=="1"||material.GetTag("MMS_PmxSphere",false)=="1");}
        private sealed class EmissionState {public Color Color;public Texture Map;}
        private static readonly Dictionary<Material,EmissionState> Emissions=new Dictionary<Material,EmissionState>();
        public static Material Create(MaterialData data,Shader shader,Texture diffuse,Func<string,bool,Texture2D> load,Func<PmxPbrData,Texture2D> packed,bool blend,float cutoff)
        {
            var p=data.Pbr;var m=new Material(shader);m.name="Miku_PBR_"+data.Name;m.SetOverrideTag("MMS_PmxPBR","1");
            m.mainTexture=diffuse??Texture2D.whiteTexture;var tint=data.Diffuse;tint.a=blend?data.Alpha:1;m.color=tint;
            m.SetFloat("_Cull",data.Cull);m.SetFloat("_Cutoff",cutoff);m.SetFloat("_Metallic",p.Metallic);m.SetFloat("_Glossiness",1-p.Roughness);
            if(p.Normal!=null){m.SetTexture("_BumpMap",load(p.Normal,true));m.SetFloat("_BumpScale",p.NormalScale);m.EnableKeyword("_NORMALMAP");}
            if(p.Packed!=null||p.MetallicMap!=null||p.RoughnessMap!=null||p.SmoothnessMap!=null||p.Occlusion!=null)
            {var map=packed(p);m.SetTexture("_MetallicGlossMap",map);m.SetFloat("_GlossMapScale",1);m.EnableKeyword("_METALLICGLOSSMAP");m.SetTexture("_OcclusionMap",map);m.SetFloat("_OcclusionStrength",p.OcclusionStrength);}
            if(p.Height!=null){m.SetTexture("_ParallaxMap",load(p.Height,true));m.SetFloat("_Parallax",p.HeightScale);m.EnableKeyword("_PARALLAXMAP");}
            if(p.Emission!=null){m.SetTexture("_EmissionMap",load(p.Emission,false));m.SetColor("_EmissionColor",p.EmissionColor);m.EnableKeyword("_EMISSION");}
            else m.SetColor("_EmissionColor",Color.black);
            m.SetInt("_SrcBlend",blend?(int)BlendMode.SrcAlpha:(int)BlendMode.One);m.SetInt("_DstBlend",blend?(int)BlendMode.OneMinusSrcAlpha:(int)BlendMode.Zero);m.SetInt("_ZWrite",blend?0:1);
            m.SetFloat("_Mode",blend?3:cutoff>0?1:0);
            m.SetOverrideTag("RenderType",blend?"Transparent":cutoff>0?"TransparentCutout":"Opaque");m.renderQueue=blend?3000:cutoff>0?2450:2000;
            if(blend)m.EnableKeyword("_ALPHABLEND_ON");else if(cutoff>0)m.EnableKeyword("_ALPHATEST_ON");
            foreach(var dead in Emissions.Keys.Where(k=>k==null).ToArray())Emissions.Remove(dead);Emissions[m]=new EmissionState{Color=m.GetColor("_EmissionColor"),Map=m.GetTexture("_EmissionMap")};
            return m;
        }
        public static void Glow(Material material,bool selected,float strength)
        {GlowWithEmission(material,selected,strength,1f);}
        public static void GlowWithEmission(Material material,bool selected,float strength,float authoredScale)
        {
            EmissionState original;if(!Emissions.TryGetValue(material,out original))return;
            var color=original.Color*Mathf.Max(0,authoredScale);Texture map=original.Map;
            if(material.HasProperty("_MMSMaterialGlow"))material.SetFloat("_MMSMaterialGlow",selected?Mathf.Max(0,strength):0f);
            else if(selected&&strength>0){color=(material.HasProperty("_Color")?material.color:Color.white)*strength;map=material.mainTexture;}
            material.SetTexture("_EmissionMap",map);material.SetColor("_EmissionColor",color);
            if(color.maxColorComponent>0)material.EnableKeyword("_EMISSION");else material.DisableKeyword("_EMISSION");
        }
        public static Texture2D Pack(PmxPbrData p,Shader shader,Func<string,bool,Texture2D> load)
        {
            var material=new Material(shader);var maps=new[]{p.Packed,p.MetallicMap,p.RoughnessMap,p.SmoothnessMap,p.Occlusion};int width=1,height=1;
            string[] names={"_Packed","_Metal","_Rough","_Smooth","_AO"};
            RenderTexture target=null;var active=RenderTexture.active;bool srgb=MmsGraphics.SRGBWrite;
            try
            {
                for(int i=0;i<maps.Length;i++)if(maps[i]!=null){var map=load(maps[i],true);material.SetTexture(names[i],map);material.SetFloat(names[i]+"On",1);width=Math.Max(width,map.width);height=Math.Max(height,map.height);}
                material.SetFloat("_Layout",p.Layout=="ZMD_P"?2:p.Layout=="ORM"?1:0);material.SetFloat("_Metallic",p.Metallic);material.SetFloat("_Roughness",p.Roughness);
                target=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);MmsGraphics.SRGBWrite=false;
                Graphics.Blit(Texture2D.whiteTexture,target,material);RenderTexture.active=target;
                var output=new Texture2D(width,height,TextureFormat.RGBA32,true,true);
                try{output.ReadPixels(new Rect(0,0,width,height),0,0);output.Apply(true,true);return output;}
                catch{UnityEngine.Object.Destroy(output);throw;}
            }
            finally{RenderTexture.active=active;MmsGraphics.SRGBWrite=srgb;if(target!=null)RenderTexture.ReleaseTemporary(target);UnityEngine.Object.Destroy(material);}
        }
        public static Texture2D Load(string path,bool linear,bool flipNormalY=false,bool normal=false)
        {
            byte[] bytes=File.ReadAllBytes(path);NativeMemoryBudget.Require((long)MmsGraphics.EstimateDecodeBytes(bytes));
            Texture2D texture=null;
            try
            {
                string ext=Path.GetExtension(path).ToLowerInvariant();
                if(ext==".tga"||ext==".bmp"||ext==".dds"||ext==".sph"||ext==".spa")
                {
                    var decoded=TextureDecoder.Decode(bytes);if(decoded==null)throw new InvalidDataException("Unsupported PBR image: "+path);
                    try{texture=new Texture2D(decoded.width,decoded.height,TextureFormat.RGBA32,true,linear);texture.SetPixels32(decoded.GetPixels32());texture.Apply();}
                    finally{UnityEngine.Object.Destroy(decoded);}
                }
                else{texture=new Texture2D(2,2,TextureFormat.RGBA32,true,linear);if(!texture.LoadImage(bytes))throw new InvalidDataException("Invalid PBR image: "+path);}
                if(normal)
                {var source=texture.GetPixels32();var pixels=new Color32[source.Length];for(int n=0;n<pixels.Length;n++)pixels[n]=source[n];for(int i=0;i<pixels.Length;i++){pixels[i].a=255;if(flipNormalY)pixels[i].g=(byte)(255-pixels[i].g);}texture.SetPixels32(pixels);texture.Apply();}
                int limit=NativeVrmLoader.TextureLimit(NativeMemoryBudget.AvailableCommit());
                if(texture.width>limit||texture.height>limit)
                {
                    float ratio=(float)limit/Math.Max(texture.width,texture.height);int w=Math.Max(1,(int)(texture.width*ratio)),h=Math.Max(1,(int)(texture.height*ratio));
                    var target=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32,linear?RenderTextureReadWrite.Linear:RenderTextureReadWrite.sRGB);var active=RenderTexture.active;bool srgb=MmsGraphics.SRGBWrite;
                    Texture2D resized=null;
                    try{MmsGraphics.SRGBWrite=!linear&&QualitySettings.activeColorSpace==UnityEngine.ColorSpace.Linear;Graphics.Blit(texture,target);RenderTexture.active=target;resized=new Texture2D(w,h,TextureFormat.RGBA32,true,linear);resized.ReadPixels(new Rect(0,0,w,h),0,0);resized.Apply(true,true);}
                    catch{if(resized!=null)UnityEngine.Object.Destroy(resized);throw;}
                    finally{RenderTexture.active=active;MmsGraphics.SRGBWrite=srgb;RenderTexture.ReleaseTemporary(target);}
                    UnityEngine.Object.Destroy(texture);texture=resized;
                }
                else texture.Apply(true,true);
                texture.name=Path.GetFileName(path);texture.wrapMode=TextureWrapMode.Repeat;texture.anisoLevel=4;return texture;
            }
            catch{if(texture!=null)UnityEngine.Object.Destroy(texture);throw;}
        }
    }
}
