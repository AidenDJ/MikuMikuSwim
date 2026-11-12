using System;
using System.IO;
using UnityEditor;
using UnityEngine;
public static class BuildFaceShader
{
    public static void Run()
    {
        var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Face.shader");
        if(shader==null || ShaderUtil.ShaderHasError(shader))throw new Exception("Face shader compile failed");
        PlayerSettings.colorSpace=ColorSpace.Gamma;
        RenderSettings.fog=false;
        var texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
        var expected=new Color(.8f,.6f,.4f,1);
        texture.SetPixels(new[]{expected,expected,expected,expected});texture.Apply();
        var material=new Material(shader);material.mainTexture=texture;material.SetFloat("_Cull",0);
        var target=new RenderTexture(16,16,0,RenderTextureFormat.ARGB32);
        Graphics.Blit(texture,target,material);
        RenderTexture.active=target;
        var read=new Texture2D(16,16,TextureFormat.RGBA32,false);
        read.ReadPixels(new Rect(0,0,16,16),0,0);read.Apply();
        var actual=read.GetPixel(8,8);
        if(Math.Abs(actual.r-expected.r)>.03f || Math.Abs(actual.g-expected.g)>.03f || Math.Abs(actual.b-expected.b)>.03f)
            throw new Exception("Face render mismatch: "+actual+" expected "+expected);
        File.WriteAllBytes("face-render.png",read.EncodeToPNG());
        Debug.Log("FACE_RENDER_PASS "+actual+" device="+SystemInfo.graphicsDeviceType);
        foreach(float alpha in new[]{.01f,.1f,.2f})
        {
            var background=new Color(.2f,.4f,.6f,1);
            RenderTexture.active=target;GL.Clear(true,true,background);
            material.SetColor("_MMSFaceTint",new Color(1,1,1,alpha));
            material.SetFloat("_SrcBlend",5);material.SetFloat("_DstBlend",10);material.SetFloat("_ZWrite",0);
            RenderSettings.fog=true;RenderSettings.fogStartDistance=0;RenderSettings.fogEndDistance=.01f;
            RenderSettings.fogColor=Color.blue;Shader.SetGlobalColor("_Color",Color.blue);
            Graphics.Blit(texture,target,material);RenderTexture.active=target;
            read.ReadPixels(new Rect(0,0,16,16),0,0);read.Apply();actual=read.GetPixel(8,8);
            var composed=expected*alpha+background*(1-alpha);
            if(Math.Abs(actual.r-composed.r)>.02f||Math.Abs(actual.g-composed.g)>.02f||Math.Abs(actual.b-composed.b)>.02f)
                throw new Exception("Overlay/fog mismatch alpha="+alpha+" actual="+actual+" expected="+composed);
        }
        Debug.Log("FACE_OVERLAY_FOG_PASS alpha=0.01,0.1,0.2");
        Directory.CreateDirectory("Output");
        var build=new AssetBundleBuild { assetBundleName="mms-face-shader",assetNames=new[]{"Assets/Face.shader"} };
        if(BuildPipeline.BuildAssetBundles("Output",new[]{build},BuildAssetBundleOptions.ForceRebuildAssetBundle,BuildTarget.StandaloneWindows64)==null)
            throw new Exception("Face bundle failed");
        Debug.Log("FACE_BUNDLE_PASS");
    }
}
