using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UniGLTF;
using UniJSON;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VRMShaders;

public static class ValidateRoughness
{
    public static void Run()
    {
        try
        {
            string workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
            string plugin="G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/PlayerModelReplacer.dll";
            AppDomain.CurrentDomain.AssemblyResolve+=(sender,args)=>
            {
                string file=new AssemblyName(args.Name).Name+".dll";
                foreach(string folder in new[]{"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"})if(File.Exists(Path.Combine(folder,file)))return Assembly.LoadFile(Path.Combine(folder,file));return null;
            };
            var assembly=Assembly.LoadFile(plugin);var loader=assembly.GetType("MikuPlayerReplacer.NativeVrmLoader",true);
            var getShader=loader.GetMethod("GetShader",BindingFlags.Static|BindingFlags.NonPublic);
            var shader=(Shader)getShader.Invoke(null,new object[]{"MMS/NativePBR"});
            var quad=GameObject.CreatePrimitive(PrimitiveType.Quad);quad.layer=28;var renderer=quad.GetComponent<Renderer>();
            var cameraObject=new GameObject("RoughnessCamera");var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.cullingMask=1<<28;
            camera.transform.position=new Vector3(0,0,-2);camera.fieldOfView=28;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
            camera.renderingPath=RenderingPath.DeferredShading;camera.allowHDR=false;camera.allowMSAA=false;
            var target=new RenderTexture(64,64,24,RenderTextureFormat.ARGB32);camera.targetTexture=target;var gbuffer=new RenderTexture(64,64,0,RenderTextureFormat.ARGB32);
            var command=new CommandBuffer();command.Blit(BuiltinRenderTextureType.GBuffer1,gbuffer);camera.AddCommandBuffer(CameraEvent.AfterGBuffer,command);
            string reportFolder=Path.Combine(workspace,"build/roughness-check");Directory.CreateDirectory(reportFolder);var report=new List<string>();int count=0;
            foreach(string name in new[]{"Om","Jaiboi"})
            {
                string path="G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models/"+name+"/"+name+".vrm";string json;
                using(var reader=new BinaryReader(File.OpenRead(path))){reader.BaseStream.Position=12;int length=reader.ReadInt32();reader.ReadUInt32();json=System.Text.Encoding.UTF8.GetString(reader.ReadBytes(length));}
                using(var data=GlbLowLevelParser.ParseGltf(path,json,null,null,new MigrationFlags()))
                for(int i=0;i<data.GLTF.materials.Count;i++)
                {
                    MaterialDescriptor descriptor;if(!GltfPbrMaterialImporter.TryCreateParam(data,i,out descriptor))throw new Exception("PBR descriptor unavailable");
                    var material=new Material(shader);
                    foreach(var value in descriptor.FloatValues)material.SetFloat(value.Key,value.Value);
                    foreach(var value in descriptor.Colors)material.SetColor(value.Key,value.Value);
                    foreach(var value in descriptor.Vectors)material.SetVector(value.Key,value.Value);
                    foreach(var action in descriptor.Actions)action(material);
                    // Test the source PBR parameters without decoding large maps.
                    material.DisableKeyword("_ALPHATEST_ON");material.DisableKeyword("_ALPHABLEND_ON");material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                    material.SetInt("_SrcBlend",1);material.SetInt("_DstBlend",0);material.SetInt("_ZWrite",1);material.renderQueue=2000;material.mainTexture=Texture2D.whiteTexture;material.color=Color.white;
                    renderer.sharedMaterial=material;float rough=data.GLTF.materials[i].pbrMetallicRoughness.roughnessFactor;
                    if(data.GLTF.materials[i].pbrMetallicRoughness.metallicRoughnessTexture!=null)throw new Exception("Source fixture now has a roughness texture; extend map test");
                    float smooth=material.GetFloat("_Glossiness");var pixels=Read(camera,gbuffer);var pixel=pixels[32*64+32];
                    if(Math.Abs(smooth-(1-rough))>.001f||Math.Abs(pixel.a-smooth)>.008f||pixel.maxColorComponent<.01f)throw new Exception("Roughness was lost in G-buffer: "+name+"/"+descriptor.Name+" "+pixel);
                    string row=name+" | "+descriptor.Name+" | roughness="+rough.ToString("F6")+" | smoothness="+smooth.ToString("F6")+" | GBuffer1.a="+pixel.a.ToString("F6");
                    report.Add(row);Debug.Log("ROUGHNESS_MATERIAL_PASS "+row);count++;UnityEngine.Object.DestroyImmediate(material);
                }
            }
            var map=new Texture2D(2,2,TextureFormat.RGBA32,false,true);map.SetPixels(new[]{new Color(.7f,.2f,.4f,1),new Color(.7f,.8f,.4f,1),new Color(.7f,.2f,.4f,1),new Color(.7f,.8f,.4f,1)});map.Apply();
            var packed=OcclusionMetallicRoughnessConverter.Import(map,1,.5f,null,false);
            CheckMap(renderer,shader,packed,camera,gbuffer,.9f,.6f,"glTF G*factor");
            var pmxType=assembly.GetType("MikuPlayerReplacer.PmxPbrData",true);var rendering=assembly.GetType("MikuPlayerReplacer.PmxPbrRendering",true);
            foreach(string layout in new[]{"RMO","ORM","RMA"})
            {
                var p=Activator.CreateInstance(pmxType);pmxType.GetField("Packed").SetValue(p,"synthetic");pmxType.GetField("Layout").SetValue(p,layout);
                var pmxMap=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
                Color a=layout=="ORM"?new Color(.7f,.2f,.4f,1):new Color(.2f,.4f,.7f,1),b=layout=="ORM"?new Color(.7f,.8f,.4f,1):new Color(.8f,.4f,.7f,1);
                pmxMap.SetPixels(new[]{a,b,a,b});pmxMap.Apply();
                Func<string,bool,Texture2D> load=(file,linear)=>pmxMap;
                var output=(Texture2D)rendering.GetMethod("Pack").Invoke(null,new object[]{p,(Shader)getShader.Invoke(null,new object[]{"Hidden/MMS/PmxMaps"}),load});
                CheckMap(renderer,shader,output,camera,gbuffer,.8f,.2f,"PMX "+layout);UnityEngine.Object.DestroyImmediate(pmxMap);UnityEngine.Object.DestroyImmediate(output);
            }
            var scalar=new Material(shader);scalar.SetFloat("_Metallic",0);scalar.mainTexture=Texture2D.whiteTexture;renderer.sharedMaterial=scalar;
            scalar.SetFloat("_Glossiness",0);float roughEnd=Read(camera,gbuffer)[2080].a;scalar.SetFloat("_Glossiness",1);float smoothEnd=Read(camera,gbuffer)[2080].a;
            if(roughEnd>.01f||smoothEnd<.99f)throw new Exception("Scalar roughness endpoint ignored");
            Debug.Log("ROUGHNESS_ENDPOINT_PASS rough1="+roughEnd+" rough0="+smoothEnd);
            File.WriteAllLines(Path.Combine(reportFolder,"materials.txt"),report);
            Debug.Log("ROUGHNESS_ALL_PASS materials="+count+" packedLayouts=4 installedPlugin="+plugin);
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static void CheckMap(Renderer renderer,Shader shader,Texture map,Camera camera,RenderTexture target,float left,float right,string label)
    {
        var material=new Material(shader);renderer.sharedMaterial=material;material.SetTexture("_MetallicGlossMap",map);material.SetFloat("_GlossMapScale",1);material.EnableKeyword("_METALLICGLOSSMAP");
        var image=Read(camera,target);float a=image[32*64+16].a,b=image[32*64+47].a;
        if(Math.Abs(a-left)>.025f||Math.Abs(b-right)>.025f)throw new Exception("Packed roughness not applied: "+label+" "+a+" / "+b);
        Debug.Log("ROUGHNESS_MAP_GBUFFER_PASS "+label+" smoothness="+a+" / "+b);UnityEngine.Object.DestroyImmediate(material);
    }
    private static Color[] Read(Camera camera,RenderTexture target)
    {
        camera.Render();var active=RenderTexture.active;RenderTexture.active=target;var image=new Texture2D(64,64,TextureFormat.RGBA32,false,true);
        try{image.ReadPixels(new Rect(0,0,64,64),0,0);image.Apply();return image.GetPixels();}
        finally{RenderTexture.active=active;UnityEngine.Object.DestroyImmediate(image);}
    }
}
