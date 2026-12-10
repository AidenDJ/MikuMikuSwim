using System;using System.IO;using System.Linq;using UnityEngine;using UnityEngine.Rendering;using UnityEditor;
public static class ValidateModelFillRender {
 public static void Run(){try{
 var bundle=AssetBundle.LoadFromFile(Path.GetFullPath("Output/mms-vrm-shaders"));if(bundle==null)throw new Exception("Missing bundle");var shaders=bundle.LoadAllAssets<Shader>();
 foreach(var light in UnityEngine.Object.FindObjectsOfType<Light>())light.enabled=false;RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.black;RenderSettings.ambientIntensity=0;RenderSettings.reflectionIntensity=0;RenderSettings.fog=false;
 var camera=new GameObject("fill render camera").AddComponent<Camera>();camera.transform.position=new Vector3(0,0,-2);camera.transform.LookAt(Vector3.zero);camera.orthographic=true;camera.orthographicSize=.7f;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.renderingPath=RenderingPath.Forward;camera.allowHDR=false;
 var target=new RenderTexture(64,64,24,RenderTextureFormat.ARGB32);camera.targetTexture=target;var quad=GameObject.CreatePrimitive(PrimitiveType.Quad);var tex=new Texture2D(2,2);tex.SetPixels(Enumerable.Repeat(new Color(.5f,.25f,.125f,1),4).ToArray());tex.Apply();
 foreach(string name in new[]{"MMS/NativePBR","VRM/MToon","VRM10/MToon10"}){
 var shader=shaders.First(s=>s.name==name);if(ShaderUtil.ShaderHasError(shader))throw new Exception("Shader compile error: "+name);var m=new Material(shader);m.mainTexture=tex;m.color=Color.white;m.SetColor("_EmissionColor",new Color(0,0,.05f,1));m.EnableKeyword("_EMISSION");if(m.HasProperty("_OutlineWidth"))m.SetFloat("_OutlineWidth",0);quad.GetComponent<Renderer>().sharedMaterial=m;
 Color off=Sample(camera,target,m,0),on=Sample(camera,target,m,.4f),reset=Sample(camera,target,m,0);
 if(on.r-off.r<.035f||Mathf.Abs(reset.r-off.r)>.015f||m.GetColor("_EmissionColor").b!=.05f)throw new Exception("Fill does not brighten/reset independently: "+name+" off="+off+" on="+on+" reset="+reset);
 Debug.Log("MODEL_FILL_RENDER_PASS shader="+name+" off="+off+" fill="+on+" reset="+reset);m.SetColor("_EmissionColor",Color.black);m.DisableKeyword("_EMISSION");m.SetFloat("_MMSMaterialGlow",.5f);m.color=new Color(.5f,1f,1f,1f);
 Color painted=Sample(camera,target,m,0);if(Mathf.Abs(painted.r-.125f)>.025f||Mathf.Abs(painted.g-.125f)>.025f||Mathf.Abs(painted.b-.0625f)>.025f)throw new Exception("Selected glow loses albedo tint without authored emission: "+name+" "+painted);
 var ribbon=new Texture2D(2,2);ribbon.LoadImage(File.ReadAllBytes("G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models/虚拟歌手/初音未来/銀獅式初音ミク_セレブレーション_ver1.03/ribon.png"));m.mainTexture=ribbon;m.color=Color.white;m.SetFloat("_Cutoff",.2f);m.SetFloat("_AlphaMode",1);m.EnableKeyword("_ALPHATEST_ON");Color ribbonPixel=Sample(camera,target,m,0);Color expected=ribbon.GetPixelBilinear(.5109375f,.5109375f)*.5f;if(Mathf.Abs(ribbonPixel.r-expected.r)>.03f||Mathf.Abs(ribbonPixel.g-expected.g)>.03f||Mathf.Abs(ribbonPixel.b-expected.b)>.03f)throw new Exception("Actual ribbon glow is missing/wrong color: "+name+" "+ribbonPixel+" expected="+expected);
 Debug.Log("SELECTED_GLOW_COLOR_RENDER_PASS shader="+name+" tint="+painted+" ribbon="+ribbonPixel+" authoredEmission=off");UnityEngine.Object.DestroyImmediate(ribbon);
 UnityEngine.Object.DestroyImmediate(m);
 }
 Debug.Log("MODEL_FILL_RENDER_ALL_PASS");EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
 static Color Sample(Camera camera,RenderTexture target,Material material,float fill){material.SetFloat("_MMSModelFill",fill);camera.Render();var old=RenderTexture.active;RenderTexture.active=target;var tex=new Texture2D(64,64,TextureFormat.RGBA32,false);tex.ReadPixels(new Rect(0,0,64,64),0,0);tex.Apply();Color c=tex.GetPixel(32,32);UnityEngine.Object.DestroyImmediate(tex);RenderTexture.active=old;return c;}
}
