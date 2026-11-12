using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using MikuPlayerReplacer;
public static class ValidateLatFace
{
    public static void Run()
    {
        string path=File.ReadAllText("LatPath.txt").Trim();
        var source=PmxReader.Read(path);var indices=new List<int>();int cursor=0;string texture=null;
        foreach(var material in source.Materials)
        {
            if(material.Name=="顔"||material.Name=="顔エッジ")
            {
                texture=material.Texture;
                for(int i=cursor;i<cursor+material.SurfaceCount;i++)indices.Add(source.Indices[i]);
            }
            cursor+=material.SurfaceCount;
        }
        if(indices.Count==0)throw new Exception("No Lat face geometry");
        var bundle=AssetBundle.LoadFromFile("Output/mms-face-shader");
        if(bundle==null)throw new Exception("Face bundle load failed");
        var shader=bundle.LoadAsset<Shader>("Assets/Face.shader");
        if(shader==null||!shader.isSupported)throw new Exception("Bundled face shader unsupported");
        var mat=new Material(shader);mat.SetFloat("_Cull",1);
        mat.mainTexture=TextureDecoder.Decode(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(path),texture)));
        if(mat.mainTexture==null)throw new Exception("Lat face texture decode failed");
        var uv=new Vector2[source.Uvs.Length];for(int i=0;i<uv.Length;i++)uv[i]=new Vector2(source.Uvs[i].x,1-source.Uvs[i].y);
        var mesh=new Mesh();mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.vertices=source.Positions;mesh.uv=uv;mesh.SetTriangles(indices,0);
        var bounds=new Bounds(source.Positions[indices[0]],Vector3.zero);
        foreach(int i in indices)bounds.Encapsulate(source.Positions[i]);
        var face=new GameObject("Lat face verification");face.layer=31;
        face.AddComponent<MeshFilter>().sharedMesh=mesh;face.AddComponent<MeshRenderer>().sharedMaterial=mat;
        var cam=new GameObject("Face camera").AddComponent<Camera>();cam.cullingMask=1<<31;
        cam.orthographic=true;cam.orthographicSize=bounds.size.y*.6f;
        cam.transform.position=bounds.center+Vector3.back*(bounds.size.magnitude+1);
        cam.transform.LookAt(bounds.center);cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.black;
        cam.nearClipPlane=.01f;cam.farClipPlane=100;RenderSettings.fog=false;
        var target=new RenderTexture(256,256,24);cam.targetTexture=target;cam.Render();
        RenderTexture.active=target;var read=new Texture2D(256,256,TextureFormat.RGBA32,false);
        read.ReadPixels(new Rect(0,0,256,256),0,0);read.Apply();
        int visible=0;foreach(var pixel in read.GetPixels32())if(pixel.r>100&&pixel.g>70&&pixel.b>50)visible++;
        File.WriteAllBytes("lat-face-render.png",read.EncodeToPNG());
        if(visible<256*256/5)throw new Exception("Lat face still dark or missing: "+visible);
        Debug.Log("LAT_FACE_RENDER_PASS visible="+visible+" shader="+shader.name);
        var data=PmxConverter.Convert(source,"face-check");cursor=0;int overlays=0;
        for(int i=0;i<source.Materials.Count;i++)
        {
            var pm=source.Materials[i];var md=data.Materials[i];
            if(md.FlatOverlay)
            {
                var triangles=new int[pm.SurfaceCount];Array.Copy(source.Indices,cursor,triangles,0,triangles.Length);
                var layer=new Mesh();layer.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
                layer.vertices=source.Positions;layer.uv=uv;layer.SetTriangles(triangles,0);
                var layerMat=new Material(shader);var tint=md.Diffuse;tint.a=md.Alpha;
                layerMat.SetColor("_MMSFaceTint",tint);layerMat.SetFloat("_Cull",md.Cull);
                layerMat.SetFloat("_SrcBlend",5);layerMat.SetFloat("_DstBlend",10);layerMat.SetFloat("_ZWrite",0);
                layerMat.renderQueue=3000;
                var go=new GameObject(pm.Name);go.layer=31;go.AddComponent<MeshFilter>().sharedMesh=layer;
                go.AddComponent<MeshRenderer>().sharedMaterial=layerMat;overlays++;
            }
            cursor+=pm.SurfaceCount;
        }
        RenderSettings.fog=true;RenderSettings.fogColor=Color.blue;RenderSettings.fogStartDistance=0;RenderSettings.fogEndDistance=.01f;
        cam.Render();RenderTexture.active=target;read.ReadPixels(new Rect(0,0,256,256),0,0);read.Apply();
        int skin=0;foreach(var pixel in read.GetPixels32())if(pixel.r>100&&pixel.g>70&&pixel.b>50)skin++;
        File.WriteAllBytes("lat-face-composite.png",read.EncodeToPNG());
        if(overlays<3||skin<visible*.65f)throw new Exception("Face overlays cover skin: "+skin+" layers="+overlays);
        Debug.Log("LAT_FACE_COMPOSITE_PASS skin="+skin+" layers="+overlays+" fog=enabled");
        cursor=0;
        for(int i=0;i<source.Materials.Count;i++)
        {
            var pm=source.Materials[i];var md=data.Materials[i];
            if(!md.FlatFace&&!md.FlatOverlay)
            {
                var triangles=new int[pm.SurfaceCount];Array.Copy(source.Indices,cursor,triangles,0,triangles.Length);
                var part=new Mesh();part.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
                part.vertices=source.Positions;part.uv=uv;part.SetTriangles(triangles,0);
                var partMat=new Material(shader);partMat.SetFloat("_Cull",md.Cull);
                Texture2D tex=null;
                if(!string.IsNullOrEmpty(pm.Texture))
                {
                    byte[] bytes=File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(path),pm.Texture));
                    tex=TextureDecoder.Decode(bytes);
                    if(tex==null){tex=new Texture2D(2,2);if(!tex.LoadImage(bytes))throw new Exception("Texture failed: "+pm.Texture);}
                }
                partMat.mainTexture=tex??Texture2D.whiteTexture;
                var tint=md.Diffuse;tint.a=pm.Alpha;partMat.SetColor("_MMSFaceTint",tint);
                partMat.SetFloat("_SrcBlend",5);partMat.SetFloat("_DstBlend",10);
                partMat.SetFloat("_ZWrite",pm.Alpha>=.999f?1:0);partMat.renderQueue=pm.Alpha>=.999f?2000:3000;
                var go=new GameObject(pm.Name);go.layer=31;go.AddComponent<MeshFilter>().sharedMesh=part;
                go.AddComponent<MeshRenderer>().sharedMaterial=partMat;
            }
            cursor+=pm.SurfaceCount;
        }
        RenderSettings.fog=false;cam.Render();RenderTexture.active=target;read.ReadPixels(new Rect(0,0,256,256),0,0);read.Apply();
        File.WriteAllBytes("lat-whole-model-head.png",read.EncodeToPNG());
        Debug.Log("LAT_WHOLE_MODEL_RENDERED materials="+source.Materials.Count);
        var renderers=UnityEngine.Object.FindObjectsOfType<MeshRenderer>();
        foreach(var renderer in renderers)renderer.enabled=false;
        foreach(var renderer in renderers)
        {
            var diagnostic=new Material(shader);diagnostic.mainTexture=Texture2D.whiteTexture;
            diagnostic.SetFloat("_Cull",0);renderer.sharedMaterial=diagnostic;renderer.enabled=true;
            cam.Render();RenderTexture.active=target;read.ReadPixels(new Rect(0,0,256,256),0,0);read.Apply();
            bool nose=read.GetPixel(128,118).r>.5f,cheek=read.GetPixel(62,105).r>.5f;
            if(nose||cheek)Debug.Log("FACE_GAP_OWNER "+renderer.name+" nose="+nose+" cheek="+cheek);
            renderer.enabled=false;
        }
        bundle.Unload(false);
    }
}
