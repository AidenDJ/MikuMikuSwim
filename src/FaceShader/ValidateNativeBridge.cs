using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UniGLTF;
public static class ValidateNativeBridge
{
    public static async void Run()
    {
        try
        {
            var root=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
            AppDomain.CurrentDomain.AssemblyResolve+=(sender,args)=>{
                string name=new AssemblyName(args.Name).Name+".dll";
                foreach(string folder in new[]{"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"})
                {string file=Path.Combine(folder,name);if(File.Exists(file))return Assembly.LoadFile(file);}return null;
            };
            var assembly=Assembly.LoadFile(Path.Combine(root,"build/adaptive-ik/PlayerModelReplacer.dll"));
            ValidateHeldArmPole.Validate(assembly);
            ValidatePdaRefresh.Validate(assembly);
            var loader=assembly.GetType("MikuPlayerReplacer.NativeVrmLoader",true);
            loader.GetField("Log").SetValue(null,(Action<string>)(message=>Debug.Log(message)));
            var bindingType=assembly.GetType("MikuPlayerReplacer.NativeVrmBinding",true);
            loader.GetField("PreserveOriginal4K").SetValue(null,false);
            if((int)loader.GetMethod("TextureLimit").Invoke(null,new object[]{700UL*1024*1024})!=512)throw new Exception("Low-memory texture limit not selected");
            if((int)loader.GetMethod("NormalTextureLimit").Invoke(null,new object[]{700UL*1024*1024})!=1024
                ||(int)loader.GetMethod("NormalTextureLimit").Invoke(null,new object[]{128UL*1024*1024})!=512)throw new Exception("Normal-map low-memory policy invalid");
            loader.GetField("PreserveOriginal4K").SetValue(null,true);
            if((int)loader.GetMethod("TextureLimit").Invoke(null,new object[]{128UL*1024*1024})<4096)throw new Exception("Authored 4K was silently reduced");
            using(var arrays=new UniGLTF.NativeArrayManager())
            {
                var a=arrays.GetZeroArray<Vector3>(100);var b=arrays.GetZeroArray<Vector3>(100);
                if(!a.Equals(b)||a.Any(v=>v!=Vector3.zero))throw new Exception("Zero morph input cache invalid");
                var mutable=arrays.CreateNativeArray<Vector3>(100);mutable[0]=Vector3.one;
                if(a[0]!=Vector3.zero)throw new Exception("Sparse output aliases shared zero input");
            }
            Debug.Log("NATIVE_ZERO_MORPH_CACHE_PASS");
            await ValidateCompactTextures(assembly);
            ValidateGrid(assembly);
            var budget=assembly.GetType("MikuPlayerReplacer.NativeMemoryBudget",true).GetMethod("Check",BindingFlags.Static|BindingFlags.NonPublic);
            try{budget.Invoke(null,new object[]{0UL,1024L});throw new Exception("Memory pressure was accepted");}
            catch(TargetInvocationException error){if(!(error.InnerException is InvalidOperationException))throw;}
            budget.Invoke(null,new object[]{8UL*1024*1024*1024,1024L});Debug.Log("NATIVE_MEMORY_GUARD_PASS");
            int unityThread=System.Threading.Thread.CurrentThread.ManagedThreadId;
            var paths=File.ReadAllLines("Models.txt");
            foreach(string path in paths)
            {
                var task=(Task)loader.GetMethod("LoadAsync").Invoke(null,new object[]{path,Path.GetFileNameWithoutExtension(path),Application.isPlaying});
                await task;var data=task.GetType().GetProperty("Result").GetValue(task);
                if(System.Threading.Thread.CurrentThread.ManagedThreadId!=unityThread)throw new Exception("Import did not return to Unity thread");
                var asset=data.GetType().GetField("NativeVrm").GetValue(data);
                var instance=(RuntimeGltfInstance)asset.GetType().GetField("Instance").GetValue(asset);
                var eyeAnimator=instance.GetComponent<Animator>();
                var eyeL=eyeAnimator.GetBoneTransform(HumanBodyBones.LeftEye);var eyeR=eyeAnimator.GetBoneTransform(HumanBodyBones.RightEye);
                if(eyeL!=null && eyeR!=null)
                {
                    if(!(bool)data.GetType().GetField("HasEyeAnchor").GetValue(data))throw new Exception("Native eyes missing from metadata");
                    Vector3 center=(eyeL.position+eyeR.position)*.5f;
                    if(instance.transform.parent!=null)center=instance.transform.parent.InverseTransformPoint(center);
                    if(Vector3.Distance(center,(Vector3)data.GetType().GetField("EyePosition").GetValue(data))>.00001f)throw new Exception("Native eye coordinates incorrect");
                    Debug.Log("NATIVE_EYE_ANCHOR_PASS "+Path.GetFileName(path));
                }
                var textures=instance.Textures.OfType<Texture2D>().ToArray();
                ValidateNativeLighting(assembly,instance.Materials);
                ValidateNativeLightingRender.Validate(assembly,instance.Materials);
                ValidateNativeNormals.Validate(instance.Materials);
                var normalTextures=new HashSet<Texture>(instance.Materials.Where(m=>m.HasProperty("_BumpMap")).Select(m=>m.GetTexture("_BumpMap")).Where(t=>t!=null));
                if(textures.Any(t=>t.isReadable||t.width>4096||t.height>4096))throw new Exception("Native texture budget/readability regression");
                long textureBytes=textures.Sum(t=>UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t));
                Debug.Log("NATIVE_TEXTURE_MEMORY "+Path.GetFileName(path)+" count="+textures.Length+" residentBytes="+textureBytes+" maxColor=4096 maxNormal=4096 cpuCopies=0");
                var originalMeshes=instance.SkinnedMeshRenderers.Select(r=>r.sharedMesh).ToArray();
                var clone=UnityEngine.Object.Instantiate(instance.gameObject);
                var originalsByPath=new Transform[((int[][])asset.GetType().GetField("BonePaths").GetValue(asset)).Length];
                for(int i=0;i<originalsByPath.Length;i++)originalsByPath[i]=(Transform)asset.GetType().GetMethod("Resolve").Invoke(asset,new object[]{clone.transform,i});
                var metadata=data.GetType().GetField("Bones").GetValue(data);
                var restored=(Transform[])asset.GetType().GetMethod("RestorePose").Invoke(asset,new object[]{clone.transform,metadata});
                for(int i=0;i<restored.Length;i++)
                    if(restored[i]!=originalsByPath[i]||(Transform)asset.GetType().GetMethod("Resolve").Invoke(asset,new object[]{clone.transform,i})!=originalsByPath[i])throw new Exception("Player pose restoration changed native node paths");
                var cloneOwner=clone.GetComponent<RuntimeGltfInstance>();
                if(cloneOwner.RuntimeResources.Count!=0)throw new Exception("Clone owns source resources");
                foreach(var renderer in clone.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if(renderer.bones.Any(b=>b==null||!b.IsChildOf(clone.transform)))throw new Exception("Skin references source bones");
                var materials=instance.Materials.Select(m=>new Material(m)).ToList();
                // Player builds do not reliably retain runtime-added SDK
                // component serialization. Exercise that failure explicitly.
                foreach(var component in clone.GetComponentsInChildren<VRM.VRMFirstPerson>(true))UnityEngine.Object.DestroyImmediate(component);
                foreach(var spring in clone.GetComponentsInChildren<VRM.VRMSpringBone>(true)){spring.RootBones.Clear();spring.ColliderGroups=null;}
                var lost10=clone.GetComponent<UniVRM10.Vrm10Instance>();
                if(lost10!=null){lost10.Vrm=null;lost10.SpringBone=new UniVRM10.Vrm10InstanceSpringBone();}
                int headIndex=(int)asset.GetType().GetField("HeadIndex").GetValue(asset);
                var head=(Transform)asset.GetType().GetMethod("Resolve").Invoke(asset,new object[]{clone.transform,headIndex});
                int neckIndex=(int)asset.GetType().GetField("NeckIndex").GetValue(asset);
                var neck=neckIndex>=0?restored[neckIndex]:null;
                var binding=bindingType.GetMethod("AttachPlayer").Invoke(null,new object[]{clone,asset,materials,8,head,neck});
                var maskRoot=head;
                foreach(var spring in clone.GetComponentsInChildren<VRM.VRMSpringBone>(true))
                    if(spring.RootBones.Any(b=>b==null||!b.IsChildOf(clone.transform)))throw new Exception("Native spring was not rebound to clone bones");
                var originals=instance.SkinnedMeshRenderers.ToArray();
                foreach(var renderer in clone.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r=>!r.name.StartsWith("_headless_")))
                {
                    var original=originals.FirstOrDefault(r=>r.name==renderer.name);
                    if(original==null)continue;
                    var a=original.sharedMesh;var b=renderer.sharedMesh;
                    if(a.vertexCount!=b.vertexCount||a.blendShapeCount!=b.blendShapeCount||!a.bindposes.SequenceEqual(b.bindposes))
                        throw new Exception("Native mesh or bind poses changed: "+renderer.name);
                }
                clone.SetActive(true);
                bindingType.GetMethod("SetFirstPerson").Invoke(binding,new object[]{true});
                var visibility=bindingType.GetField("_visibility",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(binding) as IEnumerable;
                int hidden=0;
                foreach(var item in visibility)
                {
                    var type=item.GetType();var renderer=(Renderer)type.GetField("Renderer").GetValue(item);
                    bool visible=(bool)type.GetField("First").GetValue(item);
                    bool third=(bool)type.GetField("Third").GetValue(item);
                    if(renderer.enabled!=(visible||third))throw new Exception("First-person shadow caster was disabled");
                    if(!visible)hidden++;
                    var mode=!visible&&third?ShadowCastingMode.ShadowsOnly:third?ShadowCastingMode.On:ShadowCastingMode.Off;
                    if(renderer.shadowCastingMode!=mode)throw new Exception("First-person shadow/colour visibility mismatch");
                    var skin=renderer as SkinnedMeshRenderer;
                    if(visible&&skin!=null)
                    {
                        var erase=skin.bones.Select(bone=>bone!=null&&(bone==maskRoot||bone.IsChildOf(maskRoot))).ToArray();
                        var weights=skin.sharedMesh.boneWeights;
                        foreach(int vertex in skin.sharedMesh.triangles)
                        {
                            var w=weights[vertex];
                            if((w.weight0>.01f&&erase[w.boneIndex0])||(w.weight1>.01f&&erase[w.boneIndex1])||(w.weight2>.01f&&erase[w.boneIndex2])||(w.weight3>.01f&&erase[w.boneIndex3]))throw new Exception("Head-weighted triangle visible in first person: "+skin.name);
                        }
                    }
                }
                if(hidden==0)throw new Exception("No native head renderer is culled in first person");
                Debug.Log("NATIVE_PLAYER_POSE_HEAD_PASS "+Path.GetFileName(path)+" paths="+restored.Length+" hidden="+hidden);
                bindingType.GetMethod("SetFirstPerson").Invoke(binding,new object[]{false});
                var softBones=(IList)bindingType.GetField("_softBones",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(binding);
                var softRest=new Dictionary<Transform,Quaternion>();
                foreach(var motion in softBones)
                {var bone=(Transform)motion.GetType().GetField("Bone").GetValue(motion);softRest[bone]=bone.localRotation;}
                if((Path.GetFileNameWithoutExtension(path)=="Jaiboi" || Path.GetFileNameWithoutExtension(path)=="Om") && softBones.Count==0)
                    throw new Exception("Authored breast/ear spring was missed");
                for(int i=0;i<60;i++)
                {
                    clone.transform.position=new Vector3((float)Math.Sin(i*.1f)*.1f,0,0);
                    clone.transform.rotation=Quaternion.Euler(0,i,0);
                    bindingType.GetField("_physicsFrame",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(binding,-1);
                    bindingType.GetMethod("Simulate").Invoke(binding,new object[]{1f/60f});
                    foreach(var motion in softBones)
                    {
                        var bone=(Transform)motion.GetType().GetField("Bone").GetValue(motion);
                        var profile=motion.GetType().GetField("Settings").GetValue(motion);
                        float limit=(float)profile.GetType().GetField("Limit").GetValue(profile);
                        if(Quaternion.Angle(softRest[bone],bone.localRotation)>limit+.05f)throw new Exception("Native mixed spring bypassed soft angle limit: "+bone.name);
                    }
                    foreach(var bone in clone.GetComponentsInChildren<Transform>(true))
                        if(float.IsNaN(bone.position.x)||float.IsInfinity(bone.position.x))throw new Exception("Nonfinite native physics");
                }
                Debug.Log("NATIVE_SOFT_MIXED_GROUP_PASS "+Path.GetFileName(path)+" softBones="+softBones.Count);
                foreach(var mesh in originalMeshes)if(mesh==null)throw new Exception("Original mesh destroyed");
                int normals=materials.Count(m=>m.HasProperty("_BumpMap")&&m.GetTexture("_BumpMap")!=null);
                int expected=instance.Materials.Count(m=>m.HasProperty("_BumpMap")&&m.GetTexture("_BumpMap")!=null);
                if(normals!=expected)throw new Exception("Bridge lost normal maps");
                if(Path.GetFileNameWithoutExtension(path)=="Jaiboi"&&normals!=21)throw new Exception("Jaiboi normals incomplete");
                if(Path.GetFileNameWithoutExtension(path)=="Om"&&normals!=6)throw new Exception("Om normals incomplete");
                for(int i=0;i<materials.Count;i++)
                {
                    var source=instance.Materials[i];var target=materials[i];
                    foreach(string property in new[]{"_BumpMap","_EmissionMap","_OcclusionMap","_MetallicGlossMap"})
                        if(source.HasProperty(property)&&source.GetTexture(property)!=target.GetTexture(property))throw new Exception("Lost "+property);
                    foreach(string property in new[]{"_Glossiness","_Metallic","_BumpScale","_Cutoff"})
                        if(source.HasProperty(property)&&source.GetFloat(property)!=target.GetFloat(property))throw new Exception("Changed "+property);
                    if(!source.shaderKeywords.SequenceEqual(target.shaderKeywords)||source.renderQueue!=target.renderQueue)throw new Exception("Changed native transparency/keywords");
                }
                Debug.Log("NATIVE_BRIDGE_PASS "+Path.GetFileName(path)+" normals="+normals+" renderers="+clone.GetComponentsInChildren<Renderer>(true).Length+" frames=60 originalBindPoses=retained");
                await ValidateStaticPreview(assembly,asset,materials,instance,path);
                UnityEngine.Object.DestroyImmediate(clone);
                foreach(var material in materials)UnityEngine.Object.DestroyImmediate(material);
                asset.GetType().GetMethod("Dispose").Invoke(asset,null);
                if(Application.isPlaying)await Task.Yield();
            }
            if(Application.isPlaying)
            {
                var caller=new VRMShaders.RuntimeOnlyAwaitCaller();
                await caller.NextFrame();
                int before=Resources.FindObjectsOfTypeAll<Texture2D>().Length;
                for(int attempt=0;attempt<3;attempt++)
                {
                    int guards=0;
                    var canceled=(Task)loader.GetMethod("LoadPreviewAsync").Invoke(null,new object[]{paths[0],"CancelTest",(Func<bool>)(()=>++guards<20)});
                    try{await canceled;throw new Exception("Stale preview import did not stop");}
                    catch(OperationCanceledException){Debug.Log("NATIVE_PREVIEW_CANCEL_PASS checkpoints="+guards);}
                    await caller.NextFrame();await caller.NextFrame();
                    int after=Resources.FindObjectsOfTypeAll<Texture2D>().Length;
                    if(after>before)throw new Exception("Canceled import leaked textures: before="+before+" after="+after);
                }
                Debug.Log("NATIVE_CANCEL_TEXTURE_LIFETIME_PASS attempts=3");
            }
            loader.GetMethod("ReleaseAll").Invoke(null,null);
            if(Application.isPlaying)await ValidateSourceLifetime(assembly,loader,paths[0],paths[1]);
            ValidatePmxPbr.Validate(assembly,root);
            Debug.Log("NATIVE_BRIDGE_ALL_PASS");EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static async Task ValidateStaticPreview(Assembly assembly,object asset,List<Material> materials,RuntimeGltfInstance source,string path)
    {
        var type=assembly.GetType("MikuPlayerReplacer.NativeVrmPreview",true);
        var preview=Activator.CreateInstance(type,new object[]{asset,materials,8});
        int frames=0;var timer=System.Diagnostics.Stopwatch.StartNew();
        while(!(bool)type.GetMethod("Step").Invoke(preview,null)){frames++;if(Application.isPlaying)await Task.Yield();}
        var root=(GameObject)type.GetField("Root").GetValue(preview);
        if(root.GetComponentsInChildren<MonoBehaviour>(true).Length!=0 || root.GetComponentsInChildren<Animator>(true).Length!=0
            || root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length!=0)throw new Exception("Static preview constructed physics/avatar/skinning behaviours");
        foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
            if(mesh==null || mesh.vertexCount==0 || mesh.normals.Length!=mesh.vertexCount || mesh.uv.Length!=mesh.vertexCount
                || mesh.tangents.Length!=mesh.vertexCount)throw new Exception("Static preview lost mesh attributes");
            var skin=source.SkinnedMeshRenderers.FirstOrDefault(r=>r.name==renderer.name);
            if(skin!=null)
            {
                var expected=new Mesh();skin.BakeMesh(expected);
                if(!mesh.vertices.SequenceEqual(expected.vertices))throw new Exception("Static preview changed the rest pose");
                var p=renderer.transform.TransformPoint(mesh.vertices[0]);var q=skin.transform.TransformPoint(expected.vertices[0]);
                if(Vector3.Distance(p,q)>.0001f)throw new Exception("Preview transform does not match source");
                UnityEngine.Object.DestroyImmediate(expected);
            }
            if(renderer.enabled)throw new Exception("Incomplete PDA preview was visible in the world");
        }
        Debug.Log("NATIVE_STATIC_PREVIEW_PASS "+Path.GetFileName(path)+" frames="+(frames+1)+" renderers="+root.GetComponentsInChildren<Renderer>(true).Length
            +" peakStepMs="+type.GetField("MaxStepMs").GetValue(preview)+" totalMs="+timer.ElapsedMilliseconds+" sdkBehaviours=0");
        ((IDisposable)preview).Dispose();if(Application.isPlaying)await Task.Yield();
        if(source.SkinnedMeshRenderers.Any(r=>r.sharedMesh==null))throw new Exception("Preview disposal destroyed source assets");
        var canceled=Activator.CreateInstance(type,new object[]{asset,materials,8});
        type.GetMethod("Step").Invoke(canceled,null);((IDisposable)canceled).Dispose();
        if(Application.isPlaying)await Task.Yield();
        if(source.SkinnedMeshRenderers.Any(r=>r.sharedMesh==null))throw new Exception("Canceled preview destroyed source meshes");
    }
    private static void ValidateGrid(Assembly assembly)
    {
        var type=assembly.GetType("MikuPlayerReplacer.VertexSpatialGrid",true);
        var random=new System.Random(7921);var vertices=new Vector3[20000];
        for(int i=0;i<vertices.Length;i++)vertices[i]=new Vector3((float)random.NextDouble()*2-1,(float)random.NextDouble()*2-1,(float)random.NextDouble()*2-1);
        vertices[0]=new Vector3(-.05f,0,0);vertices[1]=Vector3.zero;vertices[2]=new Vector3(.05f,0,0);vertices[3]=vertices[0];
        var sources=Enumerable.Range(0,vertices.Length).Reverse().ToArray();
        var grid=Activator.CreateInstance(type,new object[]{vertices,sources,.05f});var query=type.GetMethod("Query");
        var candidates=new List<int>();long checks=0;
        for(int i=0;i<1000;i++)
        {
            var point=i<4?vertices[i]:vertices[random.Next(vertices.Length)];query.Invoke(grid,new object[]{point,candidates});
            var expected=sources.Where(j=>(vertices[j]-point).sqrMagnitude<=.05f*.05f).ToArray();
            var actual=candidates.Where(j=>(vertices[j]-point).sqrMagnitude<=.05f*.05f).ToArray();
            if(!expected.SequenceEqual(actual))throw new Exception("Grid differs from exhaustive decal search");checks+=candidates.Count;
        }
        Debug.Log("DECAL_GRID_PASS queries=1000 exhaustiveChecks=20000000 gridCandidates="+checks);
    }
    private static async Task ValidateCompactTextures(Assembly assembly)
    {
        var seed=new Texture2D(4096,1024,TextureFormat.RGBA32,false,true);
        seed.SetPixels32(Enumerable.Repeat(new Color32(64,128,192,102),4096*1024).ToArray());seed.Apply();
        byte[] png=seed.EncodeToPNG();UnityEngine.Object.DestroyImmediate(seed);
        var caller=Application.isPlaying?(VRMShaders.IAwaitCaller)new VRMShaders.RuntimeOnlyAwaitCaller():new VRMShaders.ImmediateCaller();
        var compact=(VRMShaders.ITextureDeserializer)Activator.CreateInstance(assembly.GetType("MikuPlayerReplacer.CompactVrmTextureDeserializer",true));
        foreach(var color in new[]{VRMShaders.ColorSpace.sRGB,VRMShaders.ColorSpace.Linear})
        {
            var info=new VRMShaders.DeserializingTextureInfo(png,"image/png",color,true,FilterMode.Bilinear,TextureWrapMode.Repeat,TextureWrapMode.Clamp);
            var baseline=await new VRMShaders.UnityTextureDeserializer().LoadTextureAsync(info,caller);
            var optimized=await compact.LoadTextureAsync(info,caller);
            long before=UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(baseline),after=UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(optimized);
            if(optimized.isReadable||optimized.width!=4096||optimized.height!=1024)throw new Exception("Original 4K dimensions/readability changed: "+optimized.width+"x"+optimized.height+" readable="+optimized.isReadable);
            var a=Sample(baseline);var b=Sample(optimized);
            if(Math.Abs(a.r-b.r)>.02||Math.Abs(a.g-b.g)>.02||Math.Abs(a.b-b.b)>.02||Math.Abs(a.a-b.a)>.01)throw new Exception("Texture color/alpha changed during resize");
            Debug.Log("ORIGINAL_4K_TEXTURE_PASS "+color+" before="+before+" after="+after+" alpha="+b.a);
            UnityEngine.Object.DestroyImmediate(baseline);UnityEngine.Object.DestroyImmediate(optimized);
        }
    }
    private static Color Sample(Texture texture)
    {
        var active=RenderTexture.active;bool srgb=GL.sRGBWrite;
        var rt=RenderTexture.GetTemporary(1,1,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
        var probe=new Texture2D(1,1,TextureFormat.RGBA32,false,true);
        try{GL.sRGBWrite=false;Graphics.Blit(texture,rt);RenderTexture.active=rt;probe.ReadPixels(new Rect(0,0,1,1),0,0);probe.Apply();return probe.GetPixel(0,0);}
        finally{GL.sRGBWrite=srgb;RenderTexture.active=active;RenderTexture.ReleaseTemporary(rt);UnityEngine.Object.DestroyImmediate(probe);}
    }
    private static void ValidateNativeLighting(Assembly assembly,IReadOnlyList<Material> materials)
    {
        var pack=assembly.GetType("MikuPlayerReplacer.NativeVrmLighting",true).GetMethod("Pack",BindingFlags.Static|BindingFlags.NonPublic);
        var sh=new Vector4[9];sh[0]=new Vector4(.25f,.2f,.15f,0);var packed=new Vector4[7];
        pack.Invoke(null,new object[]{sh,1f,packed});
        if(Math.Abs(packed[0].w-.25f)>.001f||Math.Abs(packed[1].w-.2f)>.001f||Math.Abs(packed[2].w-.15f)>.001f)throw new Exception("SH packing lost ambient constant");
        foreach(var source in materials)
            if(source.shader.name=="VRM/MToon"&&source.GetFloat("_BlendMode")==0)
                if(source.GetInt("_SrcBlend")!=1||source.GetInt("_DstBlend")!=0||source.GetInt("_ZWrite")!=1||source.IsKeywordEnabled("_ALPHABLEND_ON"))throw new Exception("Opaque MToon blend state invalid");
    }
    private static async Task ValidateSourceLifetime(Assembly assembly,Type loader,string first,string second)
    {
        var caller=new VRMShaders.RuntimeOnlyAwaitCaller();
        Func<string,Task<object>> load=async path=>{
            var task=(Task)loader.GetMethod("LoadAsync").Invoke(null,new object[]{path,"LifetimeTest",true});
            await task;return task.GetType().GetProperty("Result").GetValue(task);
        };
        Func<object,object> asset=data=>data.GetType().GetField("NativeVrm").GetValue(data);
        Func<object,bool> alive=owner=>(bool)owner.GetType().GetProperty("IsAlive").GetValue(owner);
        object a=await load(first),old=asset(a);
        var scene=UnityEngine.SceneManagement.SceneManager.CreateScene("MMS_VRM_Lifetime_Test");
        var unload=UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
        while(!unload.isDone)await caller.NextFrame();
        if(!alive(old))throw new Exception("Native source did not survive ordinary scene unload");
        var source=(RuntimeGltfInstance)old.GetType().GetField("Instance").GetValue(old);
        // Subnautica also explicitly clears DontDestroyOnLoad at StartScreen.
        UnityEngine.Object.DestroyImmediate(source.gameObject);
        if(alive(old))throw new Exception("Destroyed scene source still marked valid");
        old.GetType().GetMethod("Dispose").Invoke(old,null);
        a=await load(first);object b=await load(second),c=await load(first);
        object aa=asset(a),bb=asset(b),cc=asset(c);
        var dictionaryType=typeof(Dictionary<,>).MakeGenericType(typeof(string),a.GetType());
        var cache=(IDictionary)Activator.CreateInstance(dictionaryType);cache.Add("active",a);cache.Add("preview",b);cache.Add("unused",c);
        var keepType=typeof(HashSet<>).MakeGenericType(aa.GetType());var keep=Activator.CreateInstance(keepType);
        keepType.GetMethod("Add").Invoke(keep,new[]{aa});keepType.GetMethod("Add").Invoke(keep,new[]{bb});
        assembly.GetType("MikuPlayerReplacer.NativeVrmCache",true).GetMethod("Trim").Invoke(null,new[]{(object)cache,keep});
        if(!alive(aa)||!alive(bb)||alive(cc)||cache.Contains("unused"))throw new Exception("Native cache evicted worn/preview source or retained unused source");
        await caller.NextFrame();
        if(!alive(aa)||!alive(bb))throw new Exception("Deferred destruction removed protected sources");
        aa.GetType().GetMethod("Dispose").Invoke(aa,null);bb.GetType().GetMethod("Dispose").Invoke(bb,null);
        await caller.NextFrame();
        Debug.Log("NATIVE_SOURCE_LIFETIME_PASS sceneUnload=survived startupPurge=detected reload=passed activePreview=retained unused=evicted");
    }
}
