using System;using System.IO;using System.Reflection;using UnityEngine;using UnityEngine.Rendering;using UnityEditor;
public static class ValidatePbrDayNight {
 static Shader shader; static Mesh quad; static Cubemap cube;
 public static void Run(){try{
 string root=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
 var asm=Assembly.LoadFile(Path.Combine(root,"build/adaptive-ik/PlayerModelReplacer.dll"));shader=(Shader)asm.GetType("MikuPlayerReplacer.NativeVrmLoader").GetMethod("GetShader",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{"MMS/NativePBR"});
 quad=new Mesh();quad.vertices=new[]{new Vector3(-1,-1,.5f),new Vector3(1,-1,.5f),new Vector3(1,1,.5f),new Vector3(-1,1,.5f)};quad.normals=new[]{Vector3.forward,Vector3.forward,Vector3.forward,Vector3.forward};quad.tangents=new[]{new Vector4(1,0,0,1),new Vector4(1,0,0,1),new Vector4(1,0,0,1),new Vector4(1,0,0,1)};quad.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};quad.triangles=new[]{0,2,1,0,3,2,0,1,2,0,2,3};
 cube=new Cubemap(4,TextureFormat.RGBA32,true);foreach(CubemapFace f in new[]{CubemapFace.PositiveX,CubemapFace.NegativeX,CubemapFace.PositiveY,CubemapFace.NegativeY,CubemapFace.PositiveZ,CubemapFace.NegativeZ}){var colors=new Color[16];for(int i=0;i<16;i++)colors[i]=Color.white;cube.SetPixels(colors,f);}cube.Apply(true);
 var matte=new Material(shader);matte.SetFloat("_Metallic",0);matte.SetFloat("_Glossiness",0);matte.SetColor("_Color",Color.white);matte.EnableKeyword("UNITY_HDR_ON");matte.EnableKeyword("LIGHTPROBE_SH");matte.SetFloat("_IBLreductionAtNight",.99f);
 float preview=Render(matte,0,1,1,false),outside=Render(matte,1,1,1,false),inside=Render(matte,1,0,0,false);
 Debug.Log("PBR_DAYNIGHT diffuse preview="+preview+" outdoors="+outside+" indoors="+inside);
 if(preview<.05f||outside>.01f||inside<.05f)throw new Exception("Diffuse environment policy failed");
 var metal=new Material(matte);metal.SetFloat("_Metallic",1);metal.SetFloat("_Glossiness",.5f);
 float day=Render(metal,1,1,1,true),night=Render(metal,1,1,0,true),indoorSpec=Render(metal,1,0,0,true);
 Debug.Log("PBR_DAYNIGHT specular day="+day+" night="+night+" indoor="+indoorSpec);
 if(day<.05f||night>day*.03f||indoorSpec<day*.95f)throw new Exception("Night reflection reduction failed");
 matte.SetColor("_EmissionColor",new Color(.2f,.2f,.2f));matte.EnableKeyword("_EMISSION");float emitDay=Render(matte,1,1,1,false),emitNight=Render(matte,1,1,0,false);
 Debug.Log("PBR_DAYNIGHT emission day="+emitDay+" night="+emitNight);if(emitDay<.05f||Mathf.Abs(emitDay-emitNight)>.001f)throw new Exception("Authored emission was attenuated");
 ValidateSphere(asm);
 Debug.Log("PBR_DAYNIGHT_ALL_PASS");EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
 static object Field(object value,string name){return value.GetType().GetField(name).GetValue(value);}
 static void ValidateSphere(Assembly asm){
 string folder=Path.GetDirectoryName(Directory.GetFiles("G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models","YYB racing miku 2022.pmx",SearchOption.AllDirectories)[0]);
 var parsed=asm.GetType("MikuPlayerReplacer.PmxReader").GetMethod("Read").Invoke(null,new object[]{Directory.GetFiles(folder,"*.pmx")[0]});var converted=asm.GetType("MikuPlayerReplacer.PmxConverter").GetMethod("Convert").Invoke(null,new object[]{parsed,"sphere test"});var sphereType=asm.GetType("MikuPlayerReplacer.PmxSphereRendering");int count=0;
 foreach(var data in (System.Collections.IList)Field(converted,"Materials"))if((bool)sphereType.GetMethod("Supported").Invoke(null,new[]{data})){
 string map=(string)Field(data,"Sphere");if(!File.Exists(Path.Combine(folder,map)))throw new Exception("Lost sphere path: "+map);
 var material=(Material)sphereType.GetMethod("Create").Invoke(null,new object[]{data,shader,(Func<string,Texture2D>)(name=>Texture2D.whiteTexture),false,.04f});if(material.GetFloat("_MMSSphereMode")!=2||material.GetTexture("_MMSSphereMap")==null)throw new Exception("Sphere binding missing");if(!(bool)asm.GetType("MikuPlayerReplacer.PmxPbrRendering").GetMethod("IsCompatible").Invoke(null,new[]{(object)material,data}))throw new Exception("Sphere material rejected by reuse guard");count++;UnityEngine.Object.DestroyImmediate(material);}
 foreach(string imagePath in Directory.GetFiles(Path.Combine(folder,"spa"))){var image=(Texture2D)asm.GetType("MikuPlayerReplacer.PmxPbrRendering").GetMethod("Load").Invoke(null,new object[]{imagePath,false,false,false});if(image.width<2||image.height<2)throw new Exception("Sphere image decode failed");UnityEngine.Object.DestroyImmediate(image);}
 if(count!=10)throw new Exception("Wrong racing sphere count: "+count);Debug.Log("PMX_SPHERE_RACING_PASS materials="+count);
 var m=new Material(shader);m.EnableKeyword("UNITY_HDR_ON");m.EnableKeyword("LIGHTPROBE_SH");m.SetFloat("_Metallic",0);m.SetFloat("_Glossiness",0);var tex=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);tex.SetPixel(0,0,new Color(.2f,.2f,.2f,1));tex.Apply();m.SetTexture("_MMSSphereMap",tex);
 float baseline=Render(m,0,1,1,false);m.SetFloat("_MMSSphereMode",1);float multiply=Render(m,0,1,1,false);m.SetFloat("_MMSSphereMode",2);float add=Render(m,0,1,1,false);Debug.Log("PMX_SPHERE_RENDER baseline="+baseline+" multiply="+multiply+" add="+add);
 if(Mathf.Abs(multiply-baseline*.2f)>.01f||(add-baseline<.1f||add-baseline>.3f))throw new Exception("Sphere composition failed");float darkSphere=Render(m,1,1,0,false);if(darkSphere>.01f)throw new Exception("Sphere still emits in game darkness");Debug.Log("PMX_SPHERE_GAME_DARK value="+darkSphere);ForwardSphere(m);UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(m);
 }
 static void ForwardSphere(Material material){
 foreach(var light in UnityEngine.Object.FindObjectsOfType<Light>())light.enabled=false;RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.black;RenderSettings.ambientProbe=new SphericalHarmonicsL2();
 material.SetColor("_EmissionColor",new Color(.1f,.1f,.1f));material.EnableKeyword("_EMISSION");var go=GameObject.CreatePrimitive(PrimitiveType.Sphere);go.layer=29;go.GetComponent<Renderer>().sharedMaterial=material;
 var camera=new GameObject("sphere forward test").AddComponent<Camera>();camera.enabled=false;camera.cullingMask=1<<29;camera.transform.position=new Vector3(0,0,-3);camera.renderingPath=RenderingPath.Forward;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;var rt=new RenderTexture(32,32,24,RenderTextureFormat.ARGBFloat);camera.targetTexture=rt;
 float baseline=0,add=0;foreach(float mode in new[]{0f,2f}){material.SetFloat("_MMSSphereMode",mode);camera.Render();var previous=RenderTexture.active;RenderTexture.active=rt;var read=new Texture2D(32,32,TextureFormat.RGBAFloat,false,true);read.ReadPixels(new Rect(0,0,32,32),0,0);read.Apply();float value=read.GetPixel(16,16).r;RenderTexture.active=previous;UnityEngine.Object.DestroyImmediate(read);if(mode==0)baseline=value;else add=value;}
 Debug.Log("PMX_SPHERE_FORWARD baseline="+baseline+" add="+add);if(Mathf.Abs(add-baseline)>.01f)throw new Exception("Sphere still glows without lighting");UnityEngine.Object.DestroyImmediate(go);UnityEngine.Object.DestroyImmediate(camera.gameObject);rt.Release();UnityEngine.Object.DestroyImmediate(rt);
 }
 static float Render(Material m,float game,float affected,float scalar,bool specular){
 var targets=new RenderTexture[4];var ids=new RenderTargetIdentifier[4];for(int i=0;i<4;i++){targets[i]=new RenderTexture(32,32,i==0?24:0,RenderTextureFormat.ARGBFloat);targets[i].Create();ids[i]=targets[i];}
 var block=new MaterialPropertyBlock();block.SetFloat("_MMSGameLighting",game);block.SetFloat("_AffectedByDayNightCycle",affected);block.SetFloat("_Outdoors",1);foreach(string c in new[]{"r","g","b"}){block.SetVector("unity_SHA"+c,new Vector4(0,0,0,1));block.SetVector("unity_SHB"+c,Vector4.zero);}block.SetVector("unity_SHC",Vector4.zero);block.SetTexture("unity_SpecCube0",specular?(Texture)cube:Texture2D.blackTexture);block.SetVector("unity_SpecCube0_HDR",new Vector4(1,1,0,0));block.SetTexture("unity_SpecCube1",cube);block.SetVector("unity_SpecCube1_HDR",new Vector4(specular?1:0,1,0,0));block.SetVector("unity_SpecCube0_BoxMin",new Vector4(0,0,0,1));
 var cmd=new CommandBuffer();cmd.SetRenderTarget(ids,targets[0]);cmd.ClearRenderTarget(true,true,Color.clear);cmd.SetViewProjectionMatrices(Matrix4x4.identity,Matrix4x4.identity);cmd.SetGlobalVector("_WorldSpaceCameraPos",new Vector4(0,0,2,1));cmd.SetGlobalFloat("_UweLocalLightScalar",scalar);cmd.DrawMesh(quad,Matrix4x4.identity,m,0,m.FindPass("DEFERRED"),block);Graphics.ExecuteCommandBuffer(cmd);cmd.Release();
 var previous=RenderTexture.active;RenderTexture.active=targets[3];var image=new Texture2D(32,32,TextureFormat.RGBAFloat,false,true);image.ReadPixels(new Rect(0,0,32,32),0,0);image.Apply();float value=image.GetPixel(16,16).r;RenderTexture.active=previous;UnityEngine.Object.DestroyImmediate(image);foreach(var t in targets){t.Release();UnityEngine.Object.DestroyImmediate(t);}return value;
 }
}
