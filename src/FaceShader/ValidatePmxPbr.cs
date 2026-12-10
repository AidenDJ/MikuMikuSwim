using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class ValidatePmxPbr
{
    public static void Run()
    {
        try
        {
            string workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
            AppDomain.CurrentDomain.AssemblyResolve+=(sender,args)=>
            {
                string file=new AssemblyName(args.Name).Name+".dll";
                foreach(string folder in new[]{"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"})
                    if(File.Exists(Path.Combine(folder,file)))return Assembly.LoadFile(Path.Combine(folder,file));
                return null;
            };
            var assembly=Assembly.LoadFile(Path.Combine(workspace,"build/adaptive-ik/PlayerModelReplacer.dll"));
            Validate(assembly,workspace);EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void Validate(Assembly assembly,string workspace)
    {
        Func<string,Type> type=name=>assembly.GetType("MikuPlayerReplacer."+name,true);
        string root=Path.Combine(workspace,"build/pmx-pbr-tests/"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(Path.Combine(root,"tex/normalmap"));
        string path=Path.Combine(root,"fixture.pmx");File.WriteAllText(path,"");
        var image=new Texture2D(2,2,TextureFormat.RGBA32,false,true);image.SetPixels(Enumerable.Repeat(new Color(.2f,.6f,.8f,.1f),4).ToArray());image.Apply();
        string normal=Path.GetFullPath(Path.Combine(root,"tex/normalmap/body_n.png")),rmo=Path.GetFullPath(Path.Combine(root,"tex/normalmap/body_rmo_06_12_2025.png"));
        File.WriteAllBytes(normal,image.EncodeToPNG());File.WriteAllBytes(rmo,image.EncodeToPNG());
        var data=Activator.CreateInstance(type("PmxData"));var material=Activator.CreateInstance(type("PmxMaterial"));
        Set(material,"Name","Body");Set(material,"Texture","tex/body_d.png");((IList)Get(data,"Materials")).Add(material);
        var legacy=Activator.CreateInstance(type("PmxMaterial"));Set(legacy,"Name","Unrelated|<accessory>");Set(legacy,"Texture","tex/unrelated.png");((IList)Get(data,"Materials")).Add(legacy);
        var apply=type("PmxPbrDiscovery").GetMethod("Apply");apply.Invoke(null,new[]{data,(object)path});var pbr=Get(material,"Pbr");
        if(pbr==null||(string)Get(pbr,"Normal")!=normal||(string)Get(pbr,"Packed")!=rmo||Get(legacy,"Pbr")!=null)throw new Exception("PBR companion discovery failed: normal="+(pbr!=null?Get(pbr,"Normal"):null)+" expected="+normal+" packed="+(pbr!=null?Get(pbr,"Packed"):null));
        Debug.Log("PMX_PBR_DISCOVERY_PASS datedRmo=matched legacy=unchanged");
        Set(material,"Name","ClothAlpha");Set(material,"Texture","tex/body_da.png");
        apply.Invoke(null,new[]{data,(object)path});pbr=Get(material,"Pbr");
        if(pbr==null||(string)Get(pbr,"Normal")!=normal)throw new Exception("Diffuse-alpha normal companion not found");
        Set(material,"Name","Body");Set(material,"Texture","tex/body_d.png");
        Debug.Log("PMX_NORMAL_DIFFUSE_ALPHA_PASS");
        Directory.CreateDirectory(Path.Combine(root,"duplicate"));File.Copy(normal,Path.Combine(root,"duplicate/body_n.png"));
        apply.Invoke(null,new[]{data,(object)path});if(Get(Get(material,"Pbr"),"Normal")!=null)throw new Exception("Ambiguous normal silently selected");
        File.WriteAllText(Path.ChangeExtension(path,".mms-materials.json"),"{\"materials\":{\"Body\":{\"normal\":\"tex/normalmap/body_n.png\",\"normalScale\":1.7,\"flipNormalY\":true,\"layout\":\"ORM\"}}}");
        apply.Invoke(null,new[]{data,(object)path});pbr=Get(material,"Pbr");if((float)Get(pbr,"NormalScale")!=1.7f||!(bool)Get(pbr,"FlipNormalY"))throw new Exception("PBR override failed");
        Debug.Log("PMX_PBR_OVERRIDE_PASS ambiguity=explicit flipY=retained");
        var loader=type("NativeVrmLoader");var shader=(Shader)loader.GetMethod("GetShader",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{"MMS/NativePBR"});
        var packShader=(Shader)loader.GetMethod("GetShader",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{"Hidden/MMS/PmxMaps"});
        var render=type("PmxPbrRendering");var textures=new List<Texture2D>();
        Func<string,bool,Texture2D> load=(file,linear)=>{var tex=(Texture2D)render.GetMethod("Load").Invoke(null,new object[]{file,linear,false,false});textures.Add(tex);return tex;};
        Func<object,Texture2D> pack=value=>{var tex=(Texture2D)render.GetMethod("Pack").Invoke(null,new object[]{value,packShader,load});textures.Add(tex);return tex;};
        foreach(string layout in new[]{"RMO","RMA","ORM"})
        {
            Set(pbr,"Layout",layout);var tex=pack(pbr);var read=Read(tex);float red=layout=="ORM"?.8f:.6f,green=layout=="ORM"?.2f:.8f,alpha=layout=="ORM"?.4f:.8f;
            if(Math.Abs(read.r-red)>.02f||Math.Abs(read.g-green)>.02f||Math.Abs(read.a-alpha)>.02f)throw new Exception("Packed PBR channel error "+layout+": "+read);
            if(tex.isReadable)throw new Exception("Packed texture retains CPU copy");Debug.Log("PMX_PBR_PACK_PASS "+layout+" "+read);
        }
        var corrected=(Texture2D)render.GetMethod("Load").Invoke(null,new object[]{normal,true,true,true});textures.Add(corrected);var pixel=Read(corrected);
        if(Math.Abs(pixel.g-.4f)>.02f||Math.Abs(pixel.a-1)>.02f)throw new Exception("Normal Y/alpha conversion failed: "+pixel);
        var materialData=Activator.CreateInstance(type("MaterialData"));Set(materialData,"Name","Body");Set(materialData,"Pbr",pbr);Set(materialData,"Cull",0);
        var create=render.GetMethod("Create");var parameter=create.GetParameters()[4].ParameterType;var p=Expression.Parameter(parameter.GetMethod("Invoke").GetParameters()[0].ParameterType);
        var packedDelegate=Expression.Lambda(parameter,Expression.Invoke(Expression.Constant(pack),Expression.Convert(p,typeof(object))),p).Compile();
        var output=(Material)create.Invoke(null,new object[]{materialData,shader,Texture2D.whiteTexture,load,packedDelegate,false,.5f});
        if(!output.IsKeywordEnabled("_NORMALMAP")||!output.IsKeywordEnabled("_METALLICGLOSSMAP")||Math.Abs(output.GetFloat("_BumpScale")-1.7f)>.001f||output.GetFloat("_Cull")!=0)throw new Exception("PMX PBR material binding failed");
        if(!(bool)render.GetMethod("IsCompatible").Invoke(null,new[]{(object)output,materialData}))throw new Exception("PBR material would be rebuilt by the game-shader guard");
        Set(materialData,"Alpha",.35f);
        var blended=(Material)create.Invoke(null,new object[]{materialData,shader,Texture2D.whiteTexture,load,packedDelegate,true,.5f});
        if(!blended.IsKeywordEnabled("_ALPHABLEND_ON")||blended.GetInt("_ZWrite")!=0||blended.renderQueue!=3000||Math.Abs(blended.color.a-.35f)>.001f)throw new Exception("PMX PBR alpha mode failed");
        UnityEngine.Object.DestroyImmediate(blended);
        Debug.Log("PMX_PBR_ALPHA_REUSE_PASS alpha=preserved guard=compatible");
        render.GetMethod("Glow").Invoke(null,new object[]{output,true,.5f});if(!output.IsKeywordEnabled("_EMISSION"))throw new Exception("PBR highlight glow failed");
        render.GetMethod("Glow").Invoke(null,new object[]{output,false,.5f});if(output.IsKeywordEnabled("_EMISSION"))throw new Exception("PBR highlight did not restore authored emission");
        ValidateNativeNormals.Validate(new[]{output});
        UnityEngine.Object.DestroyImmediate(output);UnityEngine.Object.DestroyImmediate(image);foreach(var texture in textures)UnityEngine.Object.DestroyImmediate(texture);
        string models="G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models";int discovered=0;
        foreach(string name in new[]{"_可露凯衣装泳装","_可露凯速度之星_by_少女前线2：追放_26e724638f2399a35f38e6eac5555d90","拟花夜蛉ver1.2","YYB Miku"})
        {
            var pmx=Directory.GetFiles(Directory.GetDirectories(models,"*",SearchOption.AllDirectories).First(folder=>Path.GetFileName(folder)==name),"*.pmx",SearchOption.AllDirectories).First();
            var parsed=type("PmxReader").GetMethod("Read").Invoke(null,new object[]{pmx});int count=0;
            foreach(var item in (IList)Get(parsed,"Materials"))
            {
                if(Get(item,"Pbr")!=null){count++;var maps=Get(item,"Pbr");Debug.Log("PMX_PBR_SOURCE "+name+" material="+Get(item,"Name")+" normal="+Get(maps,"Normal")+" packed="+Get(maps,"Packed"));}
                else Debug.Log("PMX_PBR_LEGACY_SOURCE "+name+" material="+Get(item,"Name")+" diffuse="+Get(item,"Texture"));
            }
            if(count>0)
            {
                var converted=type("PmxConverter").GetMethod("Convert").Invoke(null,new[]{parsed,(object)name});
                int retained=0;foreach(var item in (IList)Get(converted,"Materials"))if(Get(item,"Pbr")!=null)retained++;
                if(retained!=count)throw new Exception("Converter lost PBR metadata");
                foreach(var meshData in (IList)Get(converted,"Meshes"))
                {
                    var mesh=new Mesh();mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;mesh.vertices=(Vector3[])Get(meshData,"Vertices");mesh.normals=(Vector3[])Get(meshData,"Normals");mesh.uv=(Vector2[])Get(meshData,"Uvs");
                    var groups=(int[][])Get(meshData,"Indices");mesh.subMeshCount=groups.Length;for(int i=0;i<groups.Length;i++)mesh.SetTriangles(groups[i],i);
                    mesh.RecalculateTangents();if(mesh.tangents.Length!=mesh.vertexCount||mesh.tangents.Any(t=>float.IsNaN(t.x)||float.IsInfinity(t.x)))throw new Exception("Invalid PMX tangent basis");UnityEngine.Object.DestroyImmediate(mesh);
                }
                Debug.Log("PMX_PBR_CONVERTER_TANGENT_PASS "+name);
            }
            discovered+=count;Debug.Log("PMX_PBR_MODEL_PASS "+name+" pbrMaterials="+count);
        }
        if(discovered==0)throw new Exception("No actual PMX companions were discovered");
        File.WriteAllText(Path.ChangeExtension(path,".mms-materials.json"),"{\"materials\":{\"Body\":{\"enabled\":false}}}");
        apply.Invoke(null,new[]{data,(object)path});if(Get(material,"Pbr")!=null)throw new Exception("Explicit PBR disable ignored");
        File.WriteAllText(Path.ChangeExtension(path,".mms-materials.json"),"{\"materials\":{\"Body\":{\"normal\":\"../outside.png\"}}}");
        try{apply.Invoke(null,new[]{data,(object)path});throw new Exception("Invalid PBR map path accepted");}
        catch(TargetInvocationException e){if(!(e.InnerException is InvalidDataException))throw;}
        Debug.Log("PMX_PBR_CONFIG_GUARD_PASS disable=honored invalidPath=rejected");
        Debug.Log("PMX_PBR_ALL_PASS");
    }
    private static object Get(object obj,string field){return obj.GetType().GetField(field).GetValue(obj);}
    private static void Set(object obj,string field,object value){obj.GetType().GetField(field).SetValue(obj,value);}
    private static Color Read(Texture2D source)
    {
        var active=RenderTexture.active;bool srgb=GL.sRGBWrite;var target=RenderTexture.GetTemporary(2,2,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);var image=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
        try{GL.sRGBWrite=false;Graphics.Blit(source,target);RenderTexture.active=target;image.ReadPixels(new Rect(0,0,2,2),0,0);image.Apply();return image.GetPixel(0,0);}
        finally{RenderTexture.active=active;GL.sRGBWrite=srgb;RenderTexture.ReleaseTemporary(target);UnityEngine.Object.DestroyImmediate(image);}
    }
}
