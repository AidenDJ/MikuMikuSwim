using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
public static class ValidateMtoonOutline
{
    public static void Run()
    {
        try
        {
            var bundle=AssetBundle.LoadFromFile(System.IO.Path.Combine(Application.dataPath,"../Output/mms-vrm-shaders"));
            var shader=bundle.LoadAllAssets<Shader>().First(s=>s.name=="VRM/MToon");var material=new Material(shader);
            material.EnableKeyword("MTOON_OUTLINE_WIDTH_WORLD");material.EnableKeyword("MTOON_OUTLINE_COLOR_FIXED");material.SetFloat("_OutlineCullMode",1);
            var sphere=GameObject.CreatePrimitive(PrimitiveType.Sphere);sphere.layer=28;sphere.GetComponent<Renderer>().sharedMaterial=material;
            var go=new GameObject("MtoonOutlineCamera");var camera=go.AddComponent<Camera>();camera.enabled=false;camera.transform.position=new Vector3(0,0,-3);camera.cullingMask=1<<28;
            camera.renderingPath=RenderingPath.DeferredShading;camera.allowHDR=false;camera.allowMSAA=false;
            var target=new RenderTexture(64,64,24,RenderTextureFormat.ARGB32);camera.targetTexture=target;var normals=new RenderTexture(64,64,0,RenderTextureFormat.ARGB32);
            var command=new CommandBuffer();command.Blit(BuiltinRenderTextureType.GBuffer2,normals);camera.AddCommandBuffer(CameraEvent.AfterGBuffer,command);
            material.SetFloat("_OutlineWidth",0);int before=Count(camera,normals);material.SetFloat("_OutlineWidth",10);int after=Count(camera,normals);
            Debug.Log("MTOON_DEFERRED_OUTLINE before="+before+" after="+after);
            if(after<=before)throw new Exception("Deferred MToon outline was skipped");
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static int Count(Camera camera,RenderTexture target)
    {
        camera.Render();var active=RenderTexture.active;RenderTexture.active=target;var image=new Texture2D(64,64,TextureFormat.RGBA32,false,true);
        try{image.ReadPixels(new Rect(0,0,64,64),0,0);image.Apply();return image.GetPixels().Count(c=>c.a>.9f);}
        finally{RenderTexture.active=active;UnityEngine.Object.DestroyImmediate(image);}
    }
}
