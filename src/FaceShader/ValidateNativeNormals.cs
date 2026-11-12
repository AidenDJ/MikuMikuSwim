using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

public static class ValidateNativeNormals
{
    public static void Run()
    {
        try
        {
            var bundle=AssetBundle.LoadFromFile(System.IO.Path.Combine(Application.dataPath,"../Output/mms-vrm-shaders"));
            var shader=bundle.LoadAllAssets<Shader>().First(s=>s.name=="MMS/NativePBR");
            var image=new Texture2D(2,2,TextureFormat.RGBA32,false,true);image.SetPixels(Enumerable.Repeat(new Color(.8f,.5f,.9f,1),4).ToArray());image.Apply();
            foreach(var s in new[]{Shader.Find("Standard"),shader})
            {
                var m=new Material(s);m.SetTexture("_BumpMap",image);m.EnableKeyword("_NORMALMAP");
                Validate(new[]{m});UnityEngine.Object.DestroyImmediate(m);
            }
            UnityEditor.EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);UnityEditor.EditorApplication.Exit(1);}
    }
    public static void Validate(IReadOnlyList<Material> materials)
    {
        var sources=materials.Where(m=>(m.shader.name=="MMS/NativePBR"||m.shader.name=="Standard")&&m.GetTexture("_BumpMap")!=null).ToArray();
        if(sources.Length==0)return;
        var quad=GameObject.CreatePrimitive(PrimitiveType.Quad);quad.layer=28;
        var renderer=quad.GetComponent<Renderer>();
        var cameraObject=new GameObject("NativeNormalCamera");var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;
        camera.transform.position=new Vector3(0,0,-2);camera.cullingMask=1<<28;camera.fieldOfView=28;
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.allowHDR=false;camera.allowMSAA=false;
        camera.renderingPath=RenderingPath.DeferredShading;
        var target=new RenderTexture(64,64,24,RenderTextureFormat.ARGB32);camera.targetTexture=target;
        var normals=new RenderTexture(64,64,0,RenderTextureFormat.ARGB32);
        var command=new CommandBuffer();command.Blit(BuiltinRenderTextureType.GBuffer2,normals);camera.AddCommandBuffer(CameraEvent.AfterGBuffer,command);
        var synthetic=new Texture2D(2,2,TextureFormat.RGBA32,false,true);synthetic.SetPixels(Enumerable.Repeat(new Color(.8f,.5f,.9f,1),4).ToArray());synthetic.Apply();
        var material=new Material(sources[0]);renderer.sharedMaterial=material;
        try
        {
            material.SetTexture("_MainTex",Texture2D.whiteTexture);material.SetColor("_Color",Color.white);
            material.DisableKeyword("_ALPHATEST_ON");material.DisableKeyword("_ALPHABLEND_ON");material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.SetInt("_SrcBlend",1);material.SetInt("_DstBlend",0);material.SetInt("_ZWrite",1);material.renderQueue=2000;
            material.SetTexture("_BumpMap",synthetic);material.SetFloat("_BumpScale",1);
            material.DisableKeyword("_NORMALMAP");var flat=Read(camera,normals);
            material.EnableKeyword("_NORMALMAP");var bumped=Read(camera,normals);
            if(camera.actualRenderingPath!=RenderingPath.DeferredShading)throw new Exception("Normal regression test did not use deferred rendering");
            float delta=Difference(flat,bumped);
            Debug.Log("NATIVE_NORMAL_DIAGNOSTIC shader="+material.shader.name+" path="+camera.actualRenderingPath+" flat="+flat[2080]+" bumped="+bumped[2080]+" tangents="+quad.GetComponent<MeshFilter>().sharedMesh.tangents.Length+" keywords="+string.Join(",",material.shaderKeywords));
            if(delta<.05f)throw new Exception("Native synthetic normal map has no G-buffer effect: "+delta);
            Debug.Log("NATIVE_SYNTHETIC_NORMAL_PASS delta="+delta);
            float best=0;
            foreach(var source in sources)
            {
                if(!source.IsKeywordEnabled("_NORMALMAP"))throw new Exception("Native normal keyword missing: "+source.name);
                material.SetTexture("_BumpMap",source.GetTexture("_BumpMap"));material.SetFloat("_BumpScale",source.GetFloat("_BumpScale"));
                material.DisableKeyword("_NORMALMAP");flat=Read(camera,normals);
                material.EnableKeyword("_NORMALMAP");bumped=Read(camera,normals);
                delta=Difference(flat,bumped);best=Mathf.Max(best,delta);
                Debug.Log("NATIVE_SOURCE_NORMAL_SAMPLE "+source.name+" scale="+source.GetFloat("_BumpScale")+" delta="+delta);
            }
            if(best<.002f)throw new Exception("Native source normal maps have no visible G-buffer detail: "+best);
            Debug.Log("NATIVE_SOURCE_NORMAL_PASS materials="+sources.Length+" bestDelta="+best);
            material.DisableKeyword("_NORMALMAP");material.SetTexture("_MainTex",Texture2D.blackTexture);
            material.SetTexture("_EmissionMap",Texture2D.whiteTexture);material.SetColor("_EmissionColor",new Color(.5f,.2f,.1f,1));
            material.DisableKeyword("_EMISSION");var noEmission=Read(camera,target);
            material.EnableKeyword("_EMISSION");var emission=Read(camera,target);
            if(Difference(noEmission,emission)<.05f)throw new Exception("Native emission keyword has no pixel effect");
            Debug.Log("NATIVE_EMISSION_PIXEL_PASS shader="+material.shader.name);
        }
        finally
        {
            camera.RemoveCommandBuffer(CameraEvent.AfterGBuffer,command);command.Dispose();target.Release();normals.Release();
            UnityEngine.Object.DestroyImmediate(cameraObject);UnityEngine.Object.DestroyImmediate(quad);UnityEngine.Object.DestroyImmediate(material);
            UnityEngine.Object.DestroyImmediate(synthetic);UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(normals);
        }
    }
    private static Color[] Read(Camera camera,RenderTexture target)
    {
        camera.Render();var active=RenderTexture.active;RenderTexture.active=target;var image=new Texture2D(64,64,TextureFormat.RGBA32,false,true);
        try{image.ReadPixels(new Rect(0,0,64,64),0,0);image.Apply();return image.GetPixels();}
        finally{RenderTexture.active=active;UnityEngine.Object.DestroyImmediate(image);}
    }
    private static float Difference(Color[] a,Color[] b)
    {float total=0;for(int i=0;i<a.Length;i++)total+=Mathf.Abs(a[i].r-b[i].r)+Mathf.Abs(a[i].g-b[i].g)+Mathf.Abs(a[i].b-b[i].b);return total/a.Length;}
}
