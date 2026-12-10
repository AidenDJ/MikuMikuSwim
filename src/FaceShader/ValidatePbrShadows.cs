using System;using System.IO;using System.Reflection;using UnityEngine;using UnityEngine.Rendering;using UnityEditor;
public static class ValidatePbrShadows{
 public static void Build(){try{
 string workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
 File.Copy(Path.Combine(workspace,"src/FaceShader/NativePBR.shader"),"Assets/NativeBuild/NativePBR.shader",true);
 AssetDatabase.ImportAsset("Assets/NativeBuild/NativePBR.shader",ImportAssetOptions.ForceSynchronousImport);
 var paths=System.Linq.Enumerable.ToList(System.Linq.Enumerable.Select(AssetDatabase.FindAssets("t:Shader",new[]{"Assets/VRMShaders"}),AssetDatabase.GUIDToAssetPath));
 paths.AddRange(new[]{"Assets/NativeBuild/NativePBR.shader","Assets/NativeBuild/PmxMaps.shader","Assets/NativeBuild/NativeVariants.shadervariants","Assets/NativeBuild/Standard.mat","Assets/NativeBuild/Unlit_Texture.mat"});
 File.WriteAllText("Assets/NativeBuild/GameDeferredFixture.shader","Shader \"Hidden/MMS/GameDeferredFixture\" { SubShader { Pass { } } }");
 AssetDatabase.ImportAsset("Assets/NativeBuild/GameDeferredFixture.shader",ImportAssetOptions.ForceSynchronousImport);
 var builds=new[]{new AssetBundleBuild{assetBundleName="mms-vrm-shaders",assetNames=paths.ToArray()},new AssetBundleBuild{assetBundleName="game-deferred-fixture",assetNames=new[]{"Assets/NativeBuild/GameDeferredFixture.shader"}}};
 if(BuildPipeline.BuildAssetBundles("Output",builds,BuildAssetBundleOptions.ForceRebuildAssetBundle,BuildTarget.StandaloneWindows64)==null)throw new Exception("Shader build failed");
 Debug.Log("PBR_SHADOW_BUILD_PASS");EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
 public static void Run(){try{
 string workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
 var asm=Assembly.LoadFile(Path.Combine(workspace,"build/adaptive-ik/PlayerModelReplacer.dll"));var loader=asm.GetType("MikuPlayerReplacer.NativeVrmLoader");var shader=(Shader)loader.GetMethod("GetShader",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{"MMS/NativePBR"});

 QualitySettings.shadows=ShadowQuality.All;QualitySettings.shadowDistance=50;QualitySettings.shadowResolution=ShadowResolution.High;QualitySettings.shadowCascades=2;
 RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.black;
 foreach(var l in UnityEngine.Object.FindObjectsOfType<Light>())l.enabled=false;
 var light=new GameObject("shadow light").AddComponent<Light>();light.type=LightType.Directional;light.transform.rotation=Quaternion.Euler(55,-30,0);light.shadows=LightShadows.Hard;light.shadowStrength=1;light.shadowBias=.01f;light.shadowNormalBias=.01f;light.cullingMask=1<<29;
 var floor=GameObject.CreatePrimitive(PrimitiveType.Plane);floor.layer=29;floor.transform.localScale=Vector3.one*.7f;
 var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);cube.layer=29;cube.transform.position=new Vector3(0,.5f,0);var blocker=cube.GetComponent<Renderer>();
 var camera=new GameObject("shadow camera").AddComponent<Camera>();camera.enabled=false;camera.transform.position=new Vector3(2,3,-4);camera.transform.LookAt(Vector3.zero);camera.cullingMask=1<<29;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.renderingPath=RenderingPath.DeferredShading;
 var target=new RenderTexture(128,128,24,RenderTextureFormat.ARGB32);camera.targetTexture=target;
 foreach(var sh in new[]{Shader.Find("Standard"),shader}){
 var material=new Material(sh);material.color=Color.white;material.SetFloat("_Metallic",0);material.SetFloat("_Glossiness",0);floor.GetComponent<Renderer>().sharedMaterial=material;floor.GetComponent<Renderer>().receiveShadows=true;blocker.sharedMaterial=material;
 blocker.shadowCastingMode=ShadowCastingMode.Off;camera.Render();var off=Read(target);blocker.shadowCastingMode=ShadowCastingMode.On;camera.Render();var on=Read(target);double difference=0;int changed=0;
 for(int i=0;i<off.Length;i++){float d=Mathf.Abs(off[i].r-on[i].r)+Mathf.Abs(off[i].g-on[i].g)+Mathf.Abs(off[i].b-on[i].b);difference+=d;if(d>.03f)changed++;}
 Debug.Log("PBR_SHADOW_RENDER shader="+sh.name+" changedPixels="+changed+" delta="+difference+" mean="+Mean(on));
 float alpha=CaptureAlpha(camera,floor.GetComponent<Renderer>(),material);Debug.Log("PBR_GBUFFER shader="+sh.name+" alpha="+alpha);
 if(Mathf.Abs(alpha-(sh.name=="Standard"?1:0))>.01f)throw new Exception("Incorrect GBuffer solar flag");
 if(changed<10)throw new Exception("Shader does not cast/receive a visible shadow: "+sh.name);
 }
 Debug.Log("PBR_SHADOW_RENDER_ALL_PASS");EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
 static float CaptureAlpha(Camera camera,Renderer renderer,Material material){
 var buffers=new RenderTexture[4];var ids=new RenderTargetIdentifier[4];for(int i=0;i<4;i++){buffers[i]=new RenderTexture(128,128,i==0?24:0,RenderTextureFormat.ARGB32);buffers[i].Create();ids[i]=buffers[i];}
 var cmd=new CommandBuffer();cmd.SetRenderTarget(ids,buffers[0]);cmd.ClearRenderTarget(true,true,new Color(1,0,1,.7f));var quad=new Mesh();quad.vertices=new[]{new Vector3(-1,-1,.5f),new Vector3(1,-1,.5f),new Vector3(1,1,.5f),new Vector3(-1,1,.5f)};quad.normals=new[]{Vector3.up,Vector3.up,Vector3.up,Vector3.up};quad.tangents=new[]{new Vector4(1,0,0,1),new Vector4(1,0,0,1),new Vector4(1,0,0,1),new Vector4(1,0,0,1)};quad.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};quad.triangles=new[]{0,2,1,0,3,2,0,1,2,0,2,3};cmd.SetViewProjectionMatrices(Matrix4x4.identity,Matrix4x4.identity);cmd.DrawMesh(quad,Matrix4x4.identity,material,0,material.FindPass("DEFERRED"));Graphics.ExecuteCommandBuffer(cmd);cmd.Release();Color color=Read(buffers[2])[64*128+64];if(Mathf.Abs(color.g-1)>.1f)throw new Exception("Deferred buffer geometry missing: "+color);foreach(var b in buffers){b.Release();UnityEngine.Object.DestroyImmediate(b);}return color.a;
 }
 static float Mean(Color[] colors){float sum=0;foreach(var c in colors)sum+=c.r+c.g+c.b;return sum/colors.Length/3;}
 static Color[] Read(RenderTexture target){var previous=RenderTexture.active;RenderTexture.active=target;var image=new Texture2D(128,128,TextureFormat.RGBA32,false);image.ReadPixels(new Rect(0,0,128,128),0,0);image.Apply();var pixels=image.GetPixels();UnityEngine.Object.DestroyImmediate(image);RenderTexture.active=previous;return pixels;}
}
