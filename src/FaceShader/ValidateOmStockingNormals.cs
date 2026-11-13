using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UniGLTF;

public static class ValidateOmStockingNormals
{
    [Serializable] private class SourceDoc {public SourceMat[] materials;public SourceTexture[] textures;public SourceImage[] images;public SourceView[] bufferViews;}
    [Serializable] private class SourceMat {public string name;public SourceNormal normalTexture;}
    [Serializable] private class SourceNormal {public int index;}
    [Serializable] private class SourceTexture {public int source;}
    [Serializable] private class SourceImage {public int bufferView;}
    [Serializable] private class SourceView {public int byteOffset,byteLength;}
    public static void Run()
    {
        try
        {
            string workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
            AppDomain.CurrentDomain.AssemblyResolve+=(sender,args)=>
            {
                string file=new AssemblyName(args.Name).Name+".dll";
                foreach(string folder in new[]{"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"})
                    if(File.Exists(Path.Combine(folder,file)))return Assembly.LoadFile(Path.Combine(folder,file));return null;
            };
            var assembly=Assembly.LoadFile(Path.Combine(workspace,"build/adaptive-ik/PlayerModelReplacer.dll"));
            var loader=assembly.GetType("MikuPlayerReplacer.NativeVrmLoader",true);
            string sourcePath=Path.GetFullPath("G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models/Om/Om.vrm");
            var prepare=assembly.GetType("MikuPlayerReplacer.NativeVrmPreprocessor",true).GetMethod("Prepare");
            string cache=(string)loader.GetField("CacheDirectory").GetValue(null);
            string first=(string)prepare.Invoke(null,new object[]{sourcePath,cache,2048,null,4096,128L*1024*1024});
            string second=(string)prepare.Invoke(null,new object[]{sourcePath,cache,2048,null,4096,192L*1024*1024});
            if(first!=second)throw new Exception("Equivalent normal budgets rebuilt separate caches");
            Debug.Log("VRM_CACHE_BUDGET_REUSE_PASS");
            var task=(Task)loader.GetMethod("LoadAsync").Invoke(null,new object[]{sourcePath,"Om",false});task.GetAwaiter().GetResult();
            var data=task.GetType().GetProperty("Result").GetValue(task);var asset=data.GetType().GetField("NativeVrm").GetValue(data);
            var instance=(RuntimeGltfInstance)asset.GetType().GetField("Instance").GetValue(asset);instance.gameObject.SetActive(true);
            var skin=instance.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(s=>s.name.StartsWith("Stockings"));
            var mesh=new Mesh();skin.BakeMesh(mesh);
            Debug.Log("OM_STOCKING_MESH vertices="+mesh.vertexCount+" tangents="+mesh.tangents.Length+" nonzero="+mesh.tangents.Count(t=>new Vector3(t.x,t.y,t.z).sqrMagnitude>.1f));
            var go=new GameObject("StockingNormalProbe");go.layer=28;go.transform.position=skin.transform.position;go.transform.rotation=skin.transform.rotation;go.transform.localScale=skin.transform.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.AddComponent<MeshRenderer>();
            var material=new Material(skin.sharedMaterial);renderer.sharedMaterial=material;
            var importedNormal=material.GetTexture("_BumpMap");Color[] nativeBumped=null;
            var cameraGo=new GameObject("StockingNormalCamera");var camera=cameraGo.AddComponent<Camera>();camera.enabled=false;
            var bounds=renderer.bounds;camera.transform.position=bounds.center+Vector3.forward*Mathf.Max(bounds.size.y*1.8f,.5f);camera.transform.LookAt(bounds.center);
            camera.fieldOfView=40;camera.cullingMask=1<<28;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
            camera.renderingPath=RenderingPath.DeferredShading;camera.allowHDR=false;camera.allowMSAA=false;
            var target=new RenderTexture(256,256,24,RenderTextureFormat.ARGB32);var normals=new RenderTexture(256,256,0,RenderTextureFormat.ARGB32);camera.targetTexture=target;
            var command=new CommandBuffer();command.Blit(BuiltinRenderTextureType.GBuffer2,normals);camera.AddCommandBuffer(CameraEvent.AfterGBuffer,command);
            foreach(var shader in new[]{material.shader,Shader.Find("Standard")})
            {
                material.shader=shader;
                foreach(bool clip in new[]{false,true})
                {
                    if(clip)material.EnableKeyword("_ALPHATEST_ON");else material.DisableKeyword("_ALPHATEST_ON");
                    material.DisableKeyword("_NORMALMAP");var flat=Read(camera,normals);
                    material.EnableKeyword("_NORMALMAP");var bumped=Read(camera,normals);
                    int geometry=0;float difference=0;
                    for(int i=0;i<flat.Length;i++)if(flat[i].a>.9f){geometry++;difference+=Mathf.Abs(flat[i].r-bumped[i].r)+Mathf.Abs(flat[i].g-bumped[i].g)+Mathf.Abs(flat[i].b-bumped[i].b);}
                    if(geometry==0)throw new Exception("Stocking probe has no geometry");
                    difference/=geometry;
                    Debug.Log("OM_STOCKING_NORMAL shader="+shader.name+" clip="+clip+" pixels="+geometry+" delta="+difference+" normalSize="+material.GetTexture("_BumpMap").width+" scale="+material.GetFloat("_BumpScale"));
                    if(shader.name=="MMS/NativePBR"&&clip)nativeBumped=bumped;
                    if(difference<.001f)throw new Exception("Stocking normal map has no pixel effect");
                }
            }
            byte[] originalBytes;
            using(var reader=new BinaryReader(File.OpenRead(sourcePath)))
            {
                reader.BaseStream.Position=12;int length=reader.ReadInt32();reader.ReadUInt32();var json=System.Text.Encoding.UTF8.GetString(reader.ReadBytes(length));
                var sourceDoc=JsonUtility.FromJson<SourceDoc>(json);var sourceMaterial=sourceDoc.materials.First(m=>m.name=="Set1");
                var image=sourceDoc.images[sourceDoc.textures[sourceMaterial.normalTexture.index].source];var view=sourceDoc.bufferViews[image.bufferView];
                reader.ReadUInt32();reader.ReadUInt32();reader.BaseStream.Position+=view.byteOffset;originalBytes=reader.ReadBytes(view.byteLength);
            }
            var original=new Texture2D(2,2,TextureFormat.RGBA32,true,true);original.LoadImage(originalBytes,true);
            material.SetTexture("_BumpMap",original);material.shader=Shader.Find("Standard");material.EnableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_NORMALMAP");var originalFlat=Read(camera,normals);material.EnableKeyword("_NORMALMAP");var originalBumped=Read(camera,normals);
            float originalDifference=0;int originalGeometry=0;
            for(int i=0;i<originalFlat.Length;i++)if(originalFlat[i].a>.9f){originalGeometry++;originalDifference+=Mathf.Abs(originalFlat[i].r-originalBumped[i].r)+Mathf.Abs(originalFlat[i].g-originalBumped[i].g)+Mathf.Abs(originalFlat[i].b-originalBumped[i].b);}
            Debug.Log("OM_STOCKING_ORIGINAL_NORMAL size="+original.width+" delta="+originalDifference/originalGeometry);
            float referenceError=0;for(int i=0;i<originalBumped.Length;i++)if(originalFlat[i].a>.9f)referenceError+=Mathf.Abs(nativeBumped[i].r-originalBumped[i].r)+Mathf.Abs(nativeBumped[i].g-originalBumped[i].g)+Mathf.Abs(nativeBumped[i].b-originalBumped[i].b);
            referenceError/=originalGeometry;
            if(referenceError>.005f)throw new Exception("Stocking normal detail differs from original reference: "+referenceError);
            Debug.Log("OM_STOCKING_REFERENCE_PASS error="+referenceError+" aniso="+importedNormal.anisoLevel);
            Debug.Log("OM_STOCKING_NORMAL_ALL_PASS");EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static Color[] Read(Camera camera,RenderTexture target)
    {
        camera.Render();var active=RenderTexture.active;RenderTexture.active=target;var image=new Texture2D(256,256,TextureFormat.RGBA32,false,true);
        try{image.ReadPixels(new Rect(0,0,256,256),0,0);image.Apply();return image.GetPixels();}
        finally{RenderTexture.active=active;UnityEngine.Object.DestroyImmediate(image);}
    }
}
