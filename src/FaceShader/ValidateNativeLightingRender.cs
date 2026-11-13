using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

public static class ValidateNativeLightingRender
{
    private static readonly HashSet<string> Done=new HashSet<string>();
    public static void Validate(Assembly assembly,IReadOnlyList<Material> materials)
    {
        foreach(var source in materials)
        {
            string shader=source.shader.name;
            if((shader!="Standard"&&shader!="MMS/NativePBR"&&shader!="VRM/MToon")||!Done.Add(shader))continue;
            var mode=RenderSettings.ambientMode;var ambient=RenderSettings.ambientLight;var probe=RenderSettings.ambientProbe;
            var lights=UnityEngine.Object.FindObjectsOfType<Light>().Where(l=>l.enabled).ToArray();foreach(var light in lights)light.enabled=false;
            var sphere=GameObject.CreatePrimitive(PrimitiveType.Sphere);sphere.layer=29;
            var renderer=sphere.GetComponent<Renderer>();var material=new Material(source);renderer.sharedMaterial=material;
            material.SetTexture("_MainTex",Texture2D.whiteTexture);material.SetColor("_Color",Color.white);
            if(material.HasProperty("_ShadeTexture"))material.SetTexture("_ShadeTexture",Texture2D.whiteTexture);
            if(material.HasProperty("_ShadeColor"))material.SetColor("_ShadeColor",Color.white);
            if(material.HasProperty("_EmissionColor"))material.SetColor("_EmissionColor",Color.black);
            if(material.HasProperty("_Metallic"))material.SetFloat("_Metallic",0);
            if(material.HasProperty("_OutlineWidth"))material.SetFloat("_OutlineWidth",0);
            var go=new GameObject("NativeLightProbeCamera");var camera=go.AddComponent<Camera>();camera.enabled=false;
            camera.transform.position=new Vector3(0,0,-3);camera.cullingMask=1<<29;camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(0,0,0,.2f);camera.allowHDR=false;camera.allowMSAA=false;
            var target=new RenderTexture(32,32,24,RenderTextureFormat.ARGB32);camera.targetTexture=target;
            var sh=new Vector4[9];sh[0]=new Vector4(.4f,.3f,.2f,0);
            var type=assembly.GetType("MikuPlayerReplacer.NativeVrmLighting",true);
            var component=sphere.AddComponent(type);
            type.GetMethod("Bind").Invoke(component,new object[]{(Func<Vector4[]>)(()=>sh),(Func<float>)(()=>1f)});
            try
            {
                RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.black;RenderSettings.ambientProbe=new SphericalHarmonicsL2();
                foreach(var path in new[]{RenderingPath.Forward,RenderingPath.DeferredShading})
                {
                    camera.renderingPath=path;renderer.SetPropertyBlock(null);renderer.lightProbeUsage=LightProbeUsage.Off;
                    Color dark=Read(camera,target);
                    type.GetMethod("Apply").Invoke(component,null);
                    Color lit=Read(camera,target);
                    if(lit.r<dark.r+.02f)throw new Exception("Native ambient did not reach "+shader+" in "+path+": "+dark+" -> "+lit);
                    if(Math.Abs(lit.a-1)>.02f)throw new Exception("Opaque native shader output alpha is "+lit.a);
                    Debug.Log("NATIVE_LIGHT_RENDER_PASS "+shader+" "+path+" dark="+dark+" lit="+lit);
                    if((shader=="MMS/NativePBR"||shader=="VRM/MToon")&&path==RenderingPath.DeferredShading)
                    {
                        if(material.FindPass(shader=="VRM/MToon"?"MMS_DEFERRED":"DEFERRED")<0)throw new Exception("Native opaque deferred pass missing: "+shader);
                        var buffer=new RenderTexture(32,32,0,RenderTextureFormat.ARGB32);
                        var command=new CommandBuffer();command.Blit(BuiltinRenderTextureType.GBuffer2,buffer);
                        camera.AddCommandBuffer(CameraEvent.AfterGBuffer,command);
                        try
                        {
                            Color normal=Read(camera,buffer);
                            if(normal.r<.2f||normal.r>.8f||normal.g<.2f||normal.g>.8f)throw new Exception("Native opaque surface missing from G-buffer: "+normal);
                            Debug.Log("NATIVE_PBR_GBUFFER_PASS shader="+shader+" normal="+normal);
                        }
                        finally{camera.RemoveCommandBuffer(CameraEvent.AfterGBuffer,command);command.Dispose();buffer.Release();UnityEngine.Object.DestroyImmediate(buffer);}
                    }
                }
                if(shader=="MMS/NativePBR")
                {
                    int probesBefore=UnityEngine.Object.FindObjectsOfType<ReflectionProbe>().Length;
                    var neighbour=GameObject.CreatePrimitive(PrimitiveType.Sphere);neighbour.layer=29;neighbour.transform.position=new Vector3(.8f,0,0);neighbour.transform.localScale=Vector3.one*.5f;
                    var neighbourMaterial=new Material(Shader.Find("Standard"));neighbourMaterial.SetFloat("_Metallic",1);neighbourMaterial.SetFloat("_Glossiness",1);neighbour.GetComponent<Renderer>().sharedMaterial=neighbourMaterial;
                    var black=new Cubemap(16,TextureFormat.RGBAHalf,true);var environment=new Cubemap(16,TextureFormat.RGBAHalf,true);
                    foreach(CubemapFace face in new[]{CubemapFace.PositiveX,CubemapFace.NegativeX,CubemapFace.PositiveY,CubemapFace.NegativeY,CubemapFace.PositiveZ,CubemapFace.NegativeZ})
                    {black.SetPixels(Enumerable.Repeat(Color.black,256).ToArray(),face);environment.SetPixels(Enumerable.Repeat(new Color(.5f,.25f,.1f,1),256).ToArray(),face);}
                    black.Apply(true,true);environment.Apply(true,true);
                    var reflection=RenderSettings.customReflection;var reflectionMode=RenderSettings.defaultReflectionMode;
                    try
                    {
                        RenderSettings.defaultReflectionMode=DefaultReflectionMode.Custom;RenderSettings.customReflection=black;
                        sh=new Vector4[9];material.SetFloat("_Metallic",1);material.SetFloat("_Glossiness",1);material.DisableKeyword("_METALLICGLOSSMAP");
                        foreach(var path in new[]{RenderingPath.Forward,RenderingPath.DeferredShading})
                        {
                            camera.renderingPath=path;renderer.SetPropertyBlock(null);type.GetMethod("Apply").Invoke(component,null);
                            Color without=Read(camera,target);
                            Color neighbourBefore=Read(camera,target,neighbour.transform.position);
                            type.GetMethod("BindSpecular").Invoke(component,new object[]{(Func<Texture>)(()=>environment),(Func<Vector4>)(()=>new Vector4(1,1,0,0))});
                            type.GetMethod("Apply").Invoke(component,null);Color reflected=Read(camera,target);
                            Color neighbourAfter=Read(camera,target,neighbour.transform.position);
                            if(UnityEngine.Object.FindObjectsOfType<ReflectionProbe>().Length!=probesBefore)throw new Exception("Native model created a world reflection volume");
                            if(Math.Abs(neighbourAfter.r-neighbourBefore.r)>.01||Math.Abs(neighbourAfter.g-neighbourBefore.g)>.01||Math.Abs(neighbourAfter.b-neighbourBefore.b)>.01)throw new Exception("Model reflection changed neighbouring material");
                            if(reflected.r<=without.r+.02f)throw new Exception("Native metallic environment reflection missing in "+path+": "+without+" -> "+reflected);
                            Debug.Log("NATIVE_PBR_REFLECTION_PASS "+path+" noCube="+without+" reflected="+reflected);
                            Debug.Log("NATIVE_REFLECTION_ISOLATION_PASS "+path+" neighbour="+neighbourBefore+" -> "+neighbourAfter+" probes="+probesBefore);
                            type.GetMethod("BindSpecular").Invoke(component,new object[]{(Func<Texture>)(()=>black),(Func<Vector4>)(()=>new Vector4(1,1,0,0))});
                        }
                    }
                    finally{RenderSettings.defaultReflectionMode=reflectionMode;RenderSettings.customReflection=reflection;UnityEngine.Object.DestroyImmediate(black);UnityEngine.Object.DestroyImmediate(environment);UnityEngine.Object.DestroyImmediate(neighbour);UnityEngine.Object.DestroyImmediate(neighbourMaterial);}
                }
                if(shader=="VRM/MToon")
                {
                    sh=new Vector4[9];type.GetMethod("Apply").Invoke(component,null);
                    var lightGo=new GameObject("MtoonDeferredLight");var light=lightGo.AddComponent<Light>();light.type=LightType.Point;light.range=10;light.intensity=3;lightGo.transform.position=new Vector3(0,0,-2);
                    try
                    {
                        foreach(var path in new[]{RenderingPath.Forward,RenderingPath.DeferredShading})
                        {camera.renderingPath=path;light.enabled=false;Color dark=Read(camera,target);light.enabled=true;Color lit=Read(camera,target);if(lit.r<dark.r+.02f)throw new Exception("MToon dynamic light missing in "+path);Debug.Log("MTOON_DYNAMIC_LIGHT_PASS "+path+" dark="+dark+" lit="+lit);}
                    }
                    finally{UnityEngine.Object.DestroyImmediate(lightGo);}
                }
            }
            finally
            {
                RenderSettings.ambientMode=mode;RenderSettings.ambientLight=ambient;RenderSettings.ambientProbe=probe;
                foreach(var light in lights)if(light!=null)light.enabled=true;
                UnityEngine.Object.DestroyImmediate(go);UnityEngine.Object.DestroyImmediate(sphere);UnityEngine.Object.DestroyImmediate(material);
                target.Release();UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }
    private static Color Read(Camera camera,RenderTexture target,Vector3? point=null)
    {
        camera.Render();var active=RenderTexture.active;RenderTexture.active=target;
        var texture=new Texture2D(32,32,TextureFormat.RGBA32,false);
        try{texture.ReadPixels(new Rect(0,0,32,32),0,0);texture.Apply();var at=point.HasValue?camera.WorldToViewportPoint(point.Value):new Vector3(.5f,.5f,1);return texture.GetPixel(Mathf.Clamp((int)(at.x*32),0,31),Mathf.Clamp((int)(at.y*32),0,31));}
        finally{RenderTexture.active=active;UnityEngine.Object.DestroyImmediate(texture);}
    }
}
