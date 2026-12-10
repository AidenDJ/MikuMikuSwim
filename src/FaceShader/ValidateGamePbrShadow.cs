using System;using System.IO;using UnityEditor;using UnityEngine;using UnityEngine.Rendering;
// Local-only test fixture: game shader extracted from the user's installation,
// never distributed with the plugin or package.
public static class ValidateGamePbrShadow {
 public static void Run(){try{
 string root=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
 var bundle=AssetBundle.LoadFromFile(Path.Combine(root,"build/game-shader-inspect/game-deferred-fixture"));var shader=bundle.LoadAllAssets<Shader>()[0];if(shader.name!="Hidden/Internal-DeferredShadingCustom")throw new Exception("Wrong game fixture");
 var material=new Material(shader);material.EnableKeyword("DIRECTIONAL_COOKIE");material.EnableKeyword("SHADOWS_SCREEN");material.EnableKeyword("UNITY_HDR_ON");
 var quad=new Mesh();quad.vertices=new[]{new Vector3(-1,-1,.5f),new Vector3(1,-1,.5f),new Vector3(1,1,.5f),new Vector3(-1,1,.5f)};quad.normals=new[]{Vector3.forward,Vector3.forward,Vector3.forward,Vector3.forward};quad.triangles=new[]{0,2,1,0,3,2,0,1,2,0,2,3};
 var target=new RenderTexture(32,32,0,RenderTextureFormat.ARGBFloat);target.Create();var values=new float[4];int index=0;
 foreach(float alpha in new[]{1f,0f})foreach(float shadow in new[]{1f,0f}){
 var cmd=new CommandBuffer();cmd.SetRenderTarget(target);cmd.ClearRenderTarget(false,true,Color.clear);cmd.SetViewProjectionMatrices(Matrix4x4.identity,Matrix4x4.identity);
 cmd.SetGlobalVector("_ProjectionParams",new Vector4(1,.1f,10,.1f));cmd.SetGlobalVector("_ZBufferParams",new Vector4(0,1,0,1));cmd.SetGlobalMatrix("unity_CameraToWorld",Matrix4x4.identity);cmd.SetGlobalVector("_WorldSpaceCameraPos",new Vector4(0,0,20,1));
 cmd.SetGlobalFloat("_LightAsQuad",1);cmd.SetGlobalVector("_LightDir",new Vector4(0,0,-1,0));cmd.SetGlobalVector("_LightColor",Vector4.one);cmd.SetGlobalVector("_LightShadowData",Vector4.zero);cmd.SetGlobalVector("unity_ShadowFadeCenterAndType",Vector4.zero);
 cmd.SetGlobalFloat("_UweFogEnabled",0);cmd.SetGlobalFloat("_UweVolumeTextureSlices",1);cmd.SetGlobalVector("_UweTopAmbientColor",Vector4.zero);cmd.SetGlobalVector("_UweBottomAmbientColor",Vector4.zero);
 cmd.SetGlobalTexture("_CameraDepthTexture",Solid(new Color(.5f,.5f,.5f,.5f)));material.SetTexture("_ShadowMapTexture",Solid(new Color(shadow,shadow,shadow,shadow)));cmd.SetGlobalTexture("_CameraGBufferTexture0",Texture2D.whiteTexture);cmd.SetGlobalTexture("_CameraGBufferTexture1",Texture2D.blackTexture);cmd.SetGlobalTexture("_CameraGBufferTexture2",Solid(new Color(.5f,.5f,1,alpha)));cmd.SetGlobalTexture("_UweScatteringTexture",Texture2D.whiteTexture);cmd.SetGlobalTexture("_UweEmissiveTexture",Texture2D.blackTexture);
 cmd.DrawMesh(quad,Matrix4x4.identity,material,0,0);Graphics.ExecuteCommandBuffer(cmd);cmd.Release();RenderTexture.active=target;var read=new Texture2D(32,32,TextureFormat.RGBAFloat,false,true);read.ReadPixels(new Rect(0,0,32,32),0,0);read.Apply();var color=read.GetPixel(16,16);values[index++]=color.r;Debug.Log("GAME_PBR_SHADOW alpha="+alpha+" shadow="+shadow+" color="+color);UnityEngine.Object.DestroyImmediate(read);RenderTexture.active=null;
 }
 if(Mathf.Abs(values[0]-values[1])>.02f||Mathf.Abs(values[2]-values[3])<.2f)throw new Exception("Game shadow gate not reproduced");
 Debug.Log("GAME_PBR_SHADOW_ALL_PASS");EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
 static Texture2D Solid(Color color){var t=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);t.SetPixel(0,0,color);t.Apply();return t;}
}
