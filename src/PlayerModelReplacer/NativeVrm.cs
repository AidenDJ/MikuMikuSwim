using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Threading;
using UniGLTF;
using UnityEngine;
using UnityEngine.Rendering;
using VRM;
using VRMShaders;
using UniVRM10;
using UniVRM10.FastSpringBones.Blittables;
using UniVRM10.FastSpringBones.System;

namespace MikuPlayerReplacer
{
    // The imported hierarchy, original meshes, morphs, bind poses and materials
    // remain owned by UniVRM. ModelData below is only metadata for the game driver.
    internal sealed class NativeVrmAsset
    {
        public RuntimeGltfInstance Instance;
        private bool _disposed;
        public bool IsAlive {get{return !_disposed&&Instance!=null;}}
        public int[][] BonePaths;
        public Dictionary<Transform,int> NodeIndices;
        public readonly Dictionary<int,FirstPersonFlag> ViewFlags=new Dictionary<int,FirstPersonFlag>();
        public int HeadIndex;
        public int NeckIndex=-1;
        // Humanoid eye nodes, resolved on the cloned player hierarchy. The
        // first-person pivot must use the actual eye point; the source eye
        // position is stored in the importer's parent space, which can carry a
        // 180 degree yaw that the cloned root does not share.
        public int LeftEyeIndex=-1;
        public int RightEyeIndex=-1;
        public readonly HashSet<Mesh> Meshes=new HashSet<Mesh>();
        public void Dispose()
        {
            if(_disposed)return;_disposed=true;
            if(Instance!=null)
            {
                if(Application.isPlaying)UnityEngine.Object.Destroy(Instance.gameObject);
                else UnityEngine.Object.DestroyImmediate(Instance.gameObject);
            }
            NativeVrmLoader.Forget(this);
        }
        public Transform Resolve(Transform root,int index)
        {
            foreach(int child in BonePaths[index])root=root.GetChild(child);
            return root;
        }
        public Transform Map(Transform root,Transform source)
        {if(source==null)return null;int index;if(!NodeIndices.TryGetValue(source,out index))throw new InvalidDataException("Native node is outside imported hierarchy: "+source.name);return Resolve(root,index);}
        public Transform[] RestorePose(Transform root,IList<BoneData> metadata)
        {
            var bones=new Transform[metadata.Count];
            for(int i=0;i<bones.Length;i++)bones[i]=Resolve(root,i);
            for(int i=0;i<bones.Length;i++)
            {
                var data=metadata[i];bones[i].localPosition=data.LocalPos;
                bones[i].localRotation=data.LocalRot;bones[i].localScale=data.LocalScale;
            }
            return bones;
        }
    }

    internal static class NativeVrmCache
    {
        public static void Trim(IDictionary<string,ModelData> cache,ISet<NativeVrmAsset> keep)
        {
            var remove=cache.Where(p=>p.Value!=null&&p.Value.NativeVrm!=null&&!keep.Contains(p.Value.NativeVrm)).Select(p=>p.Key).ToArray();
            foreach(string key in remove){var asset=cache[key].NativeVrm;cache.Remove(key);asset.Dispose();}
        }
    }

    internal static class NativeVrmLoader
    {
        public static Action<string> Log;
        public static int MaxTextureSize=4096;
        public static bool PreserveOriginal4K=true;
        public static string CacheDirectory=DefaultCacheDirectory();
        private static string DefaultCacheDirectory()
        {
            string directory=Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            return Path.Combine(string.IsNullOrEmpty(directory)?Path.GetTempPath():directory,"Cache","NativeVRM");
        }
        public static int MaxNormalTextureSize=4096;
        public static int NormalTextureLimit(ulong available)
        {
            int limit=Mathf.Clamp(MaxNormalTextureSize,256,8192);
            if(PreserveOriginal4K)return Math.Max(4096,limit);
            if(available<384UL*1024*1024)return Math.Min(limit,512);
            if(available<768UL*1024*1024)return Math.Min(limit,1024);
            if(available<2UL*1024*1024*1024)return Math.Min(limit,2048);
            return limit;
        }
        public static int TextureLimit(ulong available)
        {
            int limit=Mathf.Clamp(MaxTextureSize,256,8192);
            if(PreserveOriginal4K)return Math.Max(4096,limit);
            if(available<768UL*1024*1024)return Math.Min(limit,512);
            if(available<2UL*1024*1024*1024)return Math.Min(limit,1024);
            return limit;
        }
        private static readonly HashSet<NativeVrmAsset> Assets=new HashSet<NativeVrmAsset>();
        private static readonly HashSet<Mesh> InstanceMeshes=new HashSet<Mesh>();
        private static readonly Dictionary<Material,Material> MaterialSources=new Dictionary<Material,Material>();
        private static readonly Dictionary<string,Shader> Shaders=new Dictionary<string,Shader>();
        private static AssetBundle _shaderBundle;
        private static readonly SemaphoreSlim ImportGate=new SemaphoreSlim(1,1);
        private static readonly HashSet<string> WarmedVariants=new HashSet<string>();
        public static bool Owns(Mesh mesh){return mesh!=null&&(InstanceMeshes.Contains(mesh)||Assets.Any(a=>a.Meshes.Contains(mesh)));}
        public static void RegisterMesh(Mesh mesh){if(mesh!=null)InstanceMeshes.Add(mesh);}
        public static void ForgetMesh(Mesh mesh){InstanceMeshes.Remove(mesh);}
        public static void RegisterMaterial(Material material,Material source)
        {
            foreach(var dead in MaterialSources.Keys.Where(k=>k==null).ToArray())MaterialSources.Remove(dead);
            MaterialSources[material]=source;material.SetOverrideTag("MMS_NativeVRM","1");
        }
        public static void ApplyGlow(Material material,bool selected,float strength)
        {ApplyGlowWithEmission(material,selected,strength,1f);}
        public static void ApplyGlowWithEmission(Material material,bool selected,float strength,float authoredScale)
        {
            Material source;if(!MaterialSources.TryGetValue(material,out source)||source==null)return;
            material.CopyPropertiesFromMaterial(source);material.SetOverrideTag("MMS_NativeVRM","1");
            if(!material.HasProperty("_EmissionColor"))return;
            Texture emission=source.HasProperty("_EmissionMap")?source.GetTexture("_EmissionMap"):null;
            Color original=source.GetColor("_EmissionColor"),color=original*Mathf.Max(0,authoredScale);
            if(material.HasProperty("_MMSMaterialGlow"))material.SetFloat("_MMSMaterialGlow",selected?Mathf.Max(0,strength):0f);
            else if(selected){emission=source.mainTexture;color=(source.HasProperty("_Color")?source.color:Color.white)*Mathf.Max(0,strength);}
            if(material.HasProperty("_EmissionMap"))material.SetTexture("_EmissionMap",emission);
            material.SetColor("_EmissionColor",color);
            if(color.maxColorComponent>0)material.EnableKeyword("_EMISSION");else material.DisableKeyword("_EMISSION");
        }
        public static void Forget(NativeVrmAsset asset){Assets.Remove(asset);}
        public static void ReleaseAll(){foreach(var a in Assets.ToArray())a.Dispose();}

        private static void LoadShaders()
        {
            if(_shaderBundle!=null)return;
            using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream("MMS.NativeVrmShaders"))
            {
                if(source==null)throw new InvalidDataException("Native VRM shader resource is missing");
                var bytes=new byte[checked((int)source.Length)];int offset=0;
                while(offset<bytes.Length){int count=source.Read(bytes,offset,bytes.Length-offset);if(count==0)throw new EndOfStreamException();offset+=count;}
                _shaderBundle=AssetBundle.LoadFromMemory(bytes);
            }
            if(_shaderBundle==null)throw new InvalidDataException("Native VRM shader bundle could not load");
            foreach(var shader in _shaderBundle.LoadAllAssets<Shader>())
            {
                if(!shader.isSupported)continue;
                shader.hideFlags=HideFlags.DontUnloadUnusedAsset;Shaders[shader.name]=shader;
            }
            // Collections retain player variants in the bundle. Warm only the
            // selected model's variants below, not every model/feature at once.
            // Built-in shaders are dependency objects, not named Shader assets.
            // Explicit material carriers provide their exact bundled references.
            foreach(var carrier in _shaderBundle.LoadAllAssets<Material>())
                if(carrier.shader!=null&&carrier.shader.isSupported)
                {carrier.shader.hideFlags=HideFlags.DontUnloadUnusedAsset;Shaders[carrier.shader.name]=carrier.shader;}
            Shader pbr;if(Shaders.TryGetValue("MMS/NativePBR",out pbr))Shaders["Standard"]=pbr;
            if(!Shaders.ContainsKey("Standard"))throw new InvalidDataException("Native PBR shader missing from bundle");
            MaterialFactory.ShaderResolver=name=>{Shader shader;return Shaders.TryGetValue(name,out shader)?shader:null;};
            if(Log!=null)Log("Native VRM shaders: "+string.Join(", ",Shaders.Keys.ToArray()));
        }

        internal static Shader GetShader(string name)
        {LoadShaders();Shader shader;if(!Shaders.TryGetValue(name,out shader))throw new NotSupportedException("Bundled shader unavailable: "+name);return shader;}

        private static async Task WarmMaterials(IReadOnlyList<Material> materials,IAwaitCaller caller,Action guard)
        {
            foreach(var material in materials)
            {
                string key=material.shader.name+"|"+string.Join(" ",material.shaderKeywords.OrderBy(k=>k).ToArray());
                if(WarmedVariants.Contains(key))continue;guard();
                var variants=new ShaderVariantCollection();
                try
                {
                    foreach(var pass in new[]{PassType.ForwardBase,PassType.ForwardAdd,PassType.Deferred,PassType.ShadowCaster})
                        try{variants.Add(new ShaderVariantCollection.ShaderVariant(material.shader,pass,material.shaderKeywords));}catch(ArgumentException){}
                    variants.WarmUp();WarmedVariants.Add(key);
                }
                finally{if(Application.isPlaying)UnityEngine.Object.Destroy(variants);else UnityEngine.Object.DestroyImmediate(variants);}
                await caller.NextFrame();
            }
        }

        public static Task<ModelData> LoadAsync(string path,string modelName,bool incremental)
        {return LoadCore(path,modelName,incremental,null);}
        public static Task<ModelData> LoadPreviewAsync(string path,string modelName,Func<bool> current)
        {return LoadCore(path,modelName,true,current);}
        private static async Task<ModelData> LoadCore(string path,string modelName,bool incremental,Func<bool> current)
        {
            if(!incremental && ImportGate.CurrentCount==0)throw new InvalidOperationException("VRM 正在加载，请等待预览完成后再选择。");
            await ImportGate.WaitAsync();RuntimeGltfInstance instance=null;
            var timing=System.Diagnostics.Stopwatch.StartNew();long preparedMs=0,parsedMs=0,importedMs=0;BudgetCaller budget=null;
            try
            {
                Action guard=()=>{if(current!=null&&!current())throw new OperationCanceledException("VRM preview superseded");NativeMemoryBudget.Require(16L*1024*1024);};
                guard();LoadShaders();
                int textureLimit=TextureLimit(NativeMemoryBudget.AvailableCommit());
                int normalLimit=NormalTextureLimit(NativeMemoryBudget.AvailableCommit());
                long normalBudget=(long)Math.Min(768UL*1024*1024,Math.Max(64UL*1024*1024,NativeMemoryBudget.AvailableCommit()/3/(64UL*1024*1024)*(64UL*1024*1024)));
                if(PreserveOriginal4K)normalBudget=long.MaxValue;
                string cache=CacheDirectory;
                string prepared=incremental?await Task.Run(()=>NativeVrmPreprocessor.Prepare(path,cache,textureLimit,current,normalLimit,normalBudget))
                    :NativeVrmPreprocessor.Prepare(path,cache,textureLimit,current,normalLimit,normalBudget);
                guard();NativeMemoryBudget.Require(32L*1024*1024+new FileInfo(prepared).Length*2);
                if(Log!=null)Log("VRM native buffer: "+new FileInfo(path).Length/1048576+" -> "+new FileInfo(prepared).Length/1048576+" MB");
                if(Log!=null)Log("VRM texture limits: color="+textureLimit+" normalMaximum="+normalLimit+" quality="+(PreserveOriginal4K?"authored4k":"adaptive"));
                preparedMs=timing.ElapsedMilliseconds;
                // The low-level parser uses managed JSON and persistent native
                // buffers only. Keep disk I/O, JSON and buffer copying on a worker;
                // importers still create all Unity scene objects on the main thread.
                byte[] bytes=null;
                guard();
                var parsed=incremental?await Task.Run(()=>{bytes=File.ReadAllBytes(prepared);return new GlbLowLevelParser(path,bytes).Parse();}):new GlbLowLevelParser(path,bytes=File.ReadAllBytes(prepared)).Parse();
                parsedMs=timing.ElapsedMilliseconds;
                using(parsed)
                {
                    guard();
                    IAwaitCaller caller=incremental?(IAwaitCaller)(budget=new BudgetCaller(new RuntimeOnlyAwaitCaller())):new ImmediateCaller();
                    var vrm10=Vrm10Data.Parse(parsed);
                    if(vrm10!=null)
                    {
                        using(var importer=new DormantImporter10(vrm10))
                        {instance=await importer.LoadAsync(new DormantCaller(caller,()=>importer.ImportRoot,guard));importer.Completed=true;}
                    }
                    else
                    {
                        using(var importer=new DormantImporter(new VRMData(parsed)))
                        {instance=await importer.LoadAsync(new DormantCaller(caller,()=>importer.ImportRoot,guard));importer.Completed=true;}
                    }
                }
                bytes=null;parsed=null;
                importedMs=timing.ElapsedMilliseconds;
                if(NativeMemoryBudget.AvailableCommit()<512UL*1024*1024)GC.Collect();
                foreach(var material in instance.Materials)
                {
                    Shader shader;
                    if(material.shader==null||!Shaders.TryGetValue(material.shader.name,out shader))
                        throw new NotSupportedException("Native VRM shader unsupported: "+(material.shader!=null?material.shader.name:"null"));
                    var keywords=material.shaderKeywords;int queue=material.renderQueue;
                    material.shader=shader;material.shaderKeywords=keywords;material.renderQueue=queue;
                    ValidateOpaqueState(material);
                    material.hideFlags=HideFlags.DontUnloadUnusedAsset;
                }
                await WarmMaterials(instance.Materials,incremental?(IAwaitCaller)budget:new ImmediateCaller(),guard);
                foreach(var texture in instance.Textures)texture.hideFlags=HideFlags.DontUnloadUnusedAsset;
                // Converted packed maps are also GPU-only after import. Native
                // map conversion reads through Graphics.Blit, never GetPixels.
                foreach(var texture in instance.Textures.OfType<Texture2D>())
                    if(texture.isReadable)texture.Apply(false,true);
                if(Log!=null)foreach(var material in instance.Materials)
                    if(material.HasProperty("_BumpMap")&&material.GetTexture("_BumpMap")!=null)
                    {var normal=material.GetTexture("_BumpMap");Log("VRM normal "+material.name+": "+normal.width+"x"+normal.height+" scale="+material.GetFloat("_BumpScale")+" aniso="+normal.anisoLevel+" filtering="+QualitySettings.anisotropicFiltering);}
                foreach(var mesh in instance.Meshes)mesh.hideFlags=HideFlags.DontUnloadUnusedAsset;
                var data=Snapshot(instance,modelName);
                instance.gameObject.SetActive(false);
                if(Application.isPlaying)UnityEngine.Object.DontDestroyOnLoad(instance.gameObject);
                if(Log!=null)Log("Native UniVRM loaded "+modelName+": "+data.Bones.Count+" nodes, "+data.Materials.Count+" materials; original meshes and bind poses retained");
                if(Log!=null)Log("VRM load timing "+modelName+": cache="+preparedMs+"ms parse="+(parsedMs-preparedMs)+"ms import="+(importedMs-parsedMs)+"ms snapshot="+(timing.ElapsedMilliseconds-importedMs)+"ms yields="+(budget!=null?budget.Yields:0));
                return data;
            }
            catch
            {
                if(instance!=null)
                {
                    if(Application.isPlaying)UnityEngine.Object.Destroy(instance.gameObject);
                    else UnityEngine.Object.DestroyImmediate(instance.gameObject);
                }
                throw;
            }
            finally{ImportGate.Release();}
        }

        private sealed class DormantImporter:VRMImporterContext
        {
            public DormantImporter(VRMData data):base(data,textureDeserializer:new CompactVrmTextureDeserializer()){}
            public GameObject ImportRoot {get{return Root;}}
            public bool Completed;
            public override void Dispose(){base.Dispose();if(!Completed)DestroyPartial(Root,Nodes);}
        }
        internal static void ValidateOpaqueState(Material material)
        {
            if(material==null||material.shader==null)return;
            bool modern=material.shader.name=="VRM10/MToon10";
            bool legacy=material.shader.name=="VRM/MToon";
            if(!modern&&!legacy)return;
            string property=modern?"_AlphaMode":"_BlendMode";
            if(!material.HasProperty(property))return;int mode=Mathf.RoundToInt(material.GetFloat(property));
            if(mode!=0&&mode!=1)return; // Preserve genuine BLEND eyes and overlays.
            string prefix=modern?"_M_":"_";
            material.SetInt(prefix+"SrcBlend",(int)BlendMode.One);material.SetInt(prefix+"DstBlend",(int)BlendMode.Zero);material.SetInt(prefix+"ZWrite",1);
            // MASK is a hard cutout. Alpha-to-coverage made atlas mip alpha
            // look translucent in multisampled/forward portions of the game.
            material.SetInt(prefix+"AlphaToMask",0);
            material.DisableKeyword("_ALPHABLEND_ON");material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            if(mode==1)material.EnableKeyword("_ALPHATEST_ON");else material.DisableKeyword("_ALPHATEST_ON");
            material.SetOverrideTag("RenderType",mode==1?"TransparentCutout":"Opaque");material.renderQueue=mode==1?(int)RenderQueue.AlphaTest:(int)RenderQueue.Geometry;
        }
        private sealed class DormantImporter10:Vrm10Importer
        {
            public DormantImporter10(Vrm10Data data):base(data,textureDeserializer:new CompactVrmTextureDeserializer(),doNormalize:false){}
            public GameObject ImportRoot {get{return Root;}}
            public bool Completed;
            public override void Dispose(){base.Dispose();if(!Completed)DestroyPartial(Root,Nodes);}
        }
        private static void DestroyPartial(GameObject root,IEnumerable<Transform> nodes)
        {
            foreach(var node in nodes)if(node!=null)
            {if(Application.isPlaying)UnityEngine.Object.Destroy(node.gameObject);else UnityEngine.Object.DestroyImmediate(node.gameObject);}
            if(root!=null){if(Application.isPlaying)UnityEngine.Object.Destroy(root);else UnityEngine.Object.DestroyImmediate(root);}
        }

        private sealed class DormantCaller:IAwaitCaller
        {
            private readonly IAwaitCaller _inner;private readonly Func<GameObject> _root;private readonly Action _guard;
            public DormantCaller(IAwaitCaller inner,Func<GameObject> root,Action guard){_inner=inner;_root=root;_guard=guard;}
            public async Task NextFrame(){_guard();var root=_root();if(root!=null)root.SetActive(false);await _inner.NextFrame();_guard();}
            public Task Run(Action action){return _inner.Run(action);}
            public Task<T> Run<T>(Func<T> action){return _inner.Run(action);}
        }
        private sealed class BudgetCaller:IAwaitCaller
        {
            private readonly IAwaitCaller _inner;
            private readonly System.Diagnostics.Stopwatch _slice=System.Diagnostics.Stopwatch.StartNew();
            public int Yields;
            public BudgetCaller(IAwaitCaller inner){_inner=inner;}
            public Task NextFrame(){return _slice.ElapsedMilliseconds<4?Task.FromResult(0):YieldFrame();}
            private async Task YieldFrame(){Yields++;await _inner.NextFrame();_slice.Restart();}
            public Task Run(Action action){return _inner.Run(action);}
            public Task<T> Run<T>(Func<T> action){return _inner.Run(action);}
        }

        private static ModelData Snapshot(RuntimeGltfInstance instance,string name)
        {
            foreach(var spring in instance.GetComponentsInChildren<VRMSpringBone>(true))spring.enabled=false;
            foreach(var vrm in instance.GetComponentsInChildren<Vrm10Instance>(true))
            {vrm.UpdateType=Vrm10Instance.UpdateTypes.None;vrm.enabled=false;}
            // Initialize the humanoid's transform lookup without advancing physics.
            instance.gameObject.SetActive(true);
            var data=new ModelData();data.VrmSource=true;data.HasAuthoredSpringDefinition=true;
            var asset=new NativeVrmAsset{Instance=instance};data.NativeVrm=asset;
            var nodes=instance.GetComponentsInChildren<Transform>(true);
            var indices=new Dictionary<Transform,int>();for(int i=0;i<nodes.Length;i++)indices[nodes[i]]=i;
            asset.NodeIndices=indices;
            var sourceView=instance.GetComponent<VRMFirstPerson>();
            if(sourceView!=null)foreach(var flag in sourceView.Renderers)
                if(flag.Renderer!=null)asset.ViewFlags[indices[flag.Renderer.transform]]=flag.FirstPersonFlag;
            var sourceVrm10=instance.GetComponent<Vrm10Instance>();
            if(sourceVrm10!=null)foreach(var flag in sourceVrm10.Vrm.FirstPerson.Renderers)
            {
                var renderer=flag.GetRenderer(instance.transform);if(renderer==null)continue;
                asset.ViewFlags[indices[renderer.transform]]=flag.FirstPersonFlag==UniGLTF.Extensions.VRMC_vrm.FirstPersonType.thirdPersonOnly?FirstPersonFlag.ThirdPersonOnly:
                    flag.FirstPersonFlag==UniGLTF.Extensions.VRMC_vrm.FirstPersonType.firstPersonOnly?FirstPersonFlag.FirstPersonOnly:FirstPersonFlag.Auto;
            }
            var roles=new Dictionary<Transform,string>();var animator=instance.GetComponent<Animator>();
            if(animator==null||animator.avatar==null||!animator.avatar.isHuman)throw new InvalidDataException("VRM humanoid avatar missing");
            foreach(HumanBodyBones human in Enum.GetValues(typeof(HumanBodyBones)))
            {
                if(human==HumanBodyBones.LastBone)continue;
                string key=human.ToString();key=char.ToLowerInvariant(key[0])+key.Substring(1);string canonical;
                if(!VrmReader.HumanoidNames.TryGetValue(key,out canonical))continue;
                var bone=animator.GetBoneTransform(human);if(bone!=null&&!roles.ContainsKey(bone))roles[bone]=canonical;
            }
            if(!roles.Values.Contains("head_rig")||!roles.Values.Contains("hips"))throw new InvalidDataException("Native humanoid bone mapping is incomplete");
            var used=new HashSet<string>();asset.BonePaths=new int[nodes.Length][];
            var head=animator.GetBoneTransform(HumanBodyBones.Head);
            var leftEye=animator.GetBoneTransform(HumanBodyBones.LeftEye);var rightEye=animator.GetBoneTransform(HumanBodyBones.RightEye);
            if(head!=null && leftEye!=null && rightEye!=null)
            {
                data.HasEyeAnchor=true;
                // Keep the landmark in the head's own space. Saving it in the
                // importer parent space flipped Z on VRM 0.x roots and made the
                // first-person pivot six centimetres sit behind the head.
                data.EyePosition=head.InverseTransformPoint((leftEye.position+rightEye.position)*.5f);
                asset.LeftEyeIndex=indices[leftEye];asset.RightEyeIndex=indices[rightEye];
            }
            asset.HeadIndex=indices[animator.GetBoneTransform(HumanBodyBones.Head)];
            var neck=animator.GetBoneTransform(HumanBodyBones.Neck);if(neck!=null)asset.NeckIndex=indices[neck];
            for(int i=0;i<nodes.Length;i++)
            {
                var node=nodes[i];string role;if(!roles.TryGetValue(node,out role))role=i==0?"miku_root":node.name;
                if(!used.Add(role)){role=role+"_native_"+i;used.Add(role);}
                int parent=node.parent!=null&&indices.ContainsKey(node.parent)?indices[node.parent]:-1;
                data.Bones.Add(new BoneData{Name=role,Parent=parent,LocalPos=node.localPosition,LocalRot=node.localRotation,LocalScale=node.localScale,SecondaryMotion=0});
                var path=new List<int>();var current=node;
                while(current!=instance.transform){path.Add(current.GetSiblingIndex());current=current.parent;}
                path.Reverse();asset.BonePaths[i]=path.ToArray();
            }
            var materialIndices=new Dictionary<Material,int>();
            foreach(var material in instance.Materials)
            {
                materialIndices[material]=data.Materials.Count;
                Color color=material.HasProperty("_Color")?material.color:Color.white;
                data.Materials.Add(new MaterialData{Name=material.name,NativeMaterial=material,Diffuse=color,Alpha=color.a,Cull=2});
            }
            // Geometry here is for scale fitting only. It is never rebuilt for rendering.
            foreach(var renderer in instance.SkinnedMeshRenderers)
            {
                var source=renderer.sharedMesh;if(source==null)continue;asset.Meshes.Add(source);
                var vertices=source.vertices;var matrix=renderer.transform.localToWorldMatrix;
                for(int i=0;i<vertices.Length;i++)vertices[i]=matrix.MultiplyPoint3x4(vertices[i]);
                var weights=source.boneWeights;var rendererBones=renderer.bones;
                if(weights.Length!=vertices.Length)
                {
                    weights=new BoneWeight[vertices.Length];
                    int anchor=indices.ContainsKey(renderer.transform)?indices[renderer.transform]:0;
                    for(int i=0;i<weights.Length;i++)weights[i]=new BoneWeight{boneIndex0=anchor,weight0=1f};
                    rendererBones=nodes;
                }
                for(int i=0;i<weights.Length;i++)
                {
                    var w=weights[i];
                    w.boneIndex0=Remap(rendererBones,w.boneIndex0,indices);w.boneIndex1=Remap(rendererBones,w.boneIndex1,indices);
                    w.boneIndex2=Remap(rendererBones,w.boneIndex2,indices);w.boneIndex3=Remap(rendererBones,w.boneIndex3,indices);
                    weights[i]=w;
                }
                var normals=source.normals;var normalMatrix=matrix.inverse.transpose;
                if(normals.Length!=vertices.Length)normals=Enumerable.Repeat(Vector3.up,vertices.Length).ToArray();
                for(int i=0;i<normals.Length;i++)normals[i]=normalMatrix.MultiplyVector(normals[i]).normalized;
                var slots=renderer.sharedMaterials;var submeshes=new int[source.subMeshCount][];var materials=new int[submeshes.Length];
                for(int sub=0;sub<submeshes.Length;sub++)
                {
                    submeshes[sub]=source.GetTriangles(sub);int material;
                    materials[sub]=sub<slots.Length && materialIndices.TryGetValue(slots[sub],out material)?material:0;
                }
                var uv=source.uv;if(uv.Length!=vertices.Length)uv=new Vector2[vertices.Length];
                data.Meshes.Add(new MeshData{Name=name+"_NativeRigMetadata",Role=MeshData.RoleBody,Vertices=vertices,Normals=normals,Uvs=uv,Weights=weights,SubMeshMaterials=materials,Indices=submeshes});
            }
            foreach(var renderer in instance.MeshRenderers)
            {
                var filter=renderer.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)continue;
                asset.Meshes.Add(filter.sharedMesh);
            }
            Assets.Add(asset);return data;
        }
        private static int Remap(Transform[] bones,int local,Dictionary<Transform,int> indices)
        {int index;return local>=0&&local<bones.Length&&bones[local]!=null&&indices.TryGetValue(bones[local],out index)?index:0;}
    }

    // Lives on the cloned native root, keeping native first-person rendering and
    // physics separate from the PMX renderer/cloth reconstruction.
    internal sealed class NativeVrmBinding:MonoBehaviour
    {
        public NativeVrmAsset Asset;
        private sealed class Visibility{public Renderer Renderer;public bool First,Third;}
        private readonly List<Visibility> _visibility=new List<Visibility>();
        private readonly List<Action<float>> _physics=new List<Action<float>>();
        private readonly List<SoftBoneMotion> _softBones=new List<SoftBoneMotion>();
        private readonly List<Mesh> _ownedMeshes=new List<Mesh>();
        private readonly List<Material> _ownedMaterials=new List<Material>();
        private readonly List<Mesh> _registeredMeshes=new List<Mesh>();
        private FastSpringBoneBuffer _spring10;
        private FastSpringBoneBufferCombiner _combiner10;
        private FastSpringBoneScheduler _scheduler10;
        private IVrm10Constraint[] _constraints10;
        private NativeVrmLighting _lighting;
        public void BindLighting(Func<Vector4[]> coefficients,Func<float> exposure)
        {_lighting=gameObject.AddComponent<NativeVrmLighting>();_lighting.Bind(coefficients,exposure);}
        public void BindSpecular(Func<Texture> cube,Func<Vector4> decode)
        {if(_lighting!=null)_lighting.BindSpecular(cube,decode);}
        private int _physicsFrame=-1;
        // Kept for models whose neck opening is still in view after the
        // neck-pivot look. Off while testing the pivot path so the two effects
        // stay distinguishable.
        private const bool NativeNeckCapEnabled=false;
        private bool _firstPerson;
        private bool _viewLogged;
        public Renderer FirstRenderer {get{return _visibility.Select(v=>v.Renderer).OfType<SkinnedMeshRenderer>().OrderByDescending(r=>r.bounds.size.sqrMagnitude).FirstOrDefault();}}
        public static NativeVrmBinding Attach(GameObject root,NativeVrmAsset asset,IList<Material> materials,int layer)
        {return AttachCore(root,asset,materials,layer,null,null);}
        public static NativeVrmBinding AttachPlayer(GameObject root,NativeVrmAsset asset,IList<Material> materials,int layer,Transform head,Transform neck)
        {return AttachCore(root,asset,materials,layer,head,neck);}
        private static NativeVrmBinding AttachCore(GameObject root,NativeVrmAsset asset,IList<Material> materials,int layer,Transform head,Transform neck)
        {
            var owner=root.GetComponent<RuntimeGltfInstance>();
            if(owner!=null && owner.RuntimeResources.Count!=0)throw new InvalidOperationException("Cloned VRM unexpectedly owns source resources");
            var binding=root.AddComponent<NativeVrmBinding>();binding.Asset=asset;
            var sourceMaterials=asset.Instance.Materials;
            foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var skin=renderer as SkinnedMeshRenderer;
                if(skin!=null && skin.sharedMesh!=null)
                {skin.sharedMesh=UnityEngine.Object.Instantiate(skin.sharedMesh);binding._ownedMeshes.Add(skin.sharedMesh);}
                else
                {
                    var filter=renderer.GetComponent<MeshFilter>();
                    if(filter!=null&&filter.sharedMesh!=null)
                    {filter.sharedMesh=UnityEngine.Object.Instantiate(filter.sharedMesh);binding._ownedMeshes.Add(filter.sharedMesh);}
                }
                var slots=renderer.sharedMaterials;
                for(int i=0;i<slots.Length;i++)
                    for(int j=0;j<sourceMaterials.Count;j++)if(slots[i]==sourceMaterials[j]){slots[i]=materials[j];break;}
                renderer.sharedMaterials=slots;renderer.gameObject.layer=layer;
                binding._visibility.Add(new Visibility{Renderer=renderer,First=true,Third=true});
            }
            if(head==null)head=asset.Resolve(root.transform,asset.HeadIndex);
            if(neck==null&&asset.NeckIndex>=0)neck=asset.Resolve(root.transform,asset.NeckIndex);
            binding.BuildNativeViews(root,head,neck,layer);
            var vrm10=root.GetComponent<Vrm10Instance>();
            if(vrm10!=null){vrm10.UpdateType=Vrm10Instance.UpdateTypes.None;vrm10.enabled=false;}
            var source10=asset.Instance.GetComponent<Vrm10Instance>();
            if(source10!=null)
            {
                var constraints=new List<IVrm10Constraint>();
                foreach(var source in asset.Instance.GetComponentsInChildren<MonoBehaviour>(true).Where(c=>c is IVrm10Constraint))
                {
                    var target=MapComponent(asset,root.transform,source);
                    foreach(var field in source.GetType().GetFields(BindingFlags.Public|BindingFlags.Instance))
                    {var value=field.GetValue(source);field.SetValue(target,value is Transform?asset.Map(root.transform,(Transform)value):value);}
                    var awake=source.GetType().GetMethod("Awake",BindingFlags.NonPublic|BindingFlags.Instance);if(awake!=null)awake.Invoke(target,null);
                    constraints.Add((IVrm10Constraint)target);
                }
                binding._constraints10=constraints.ToArray();
                if(source10.SpringBone.Springs.Count>0)
                {
                    binding._spring10=new FastSpringBoneBuffer(source10.SpringBone.Springs.Select(s=>new FastSpringBoneSpring{
                        center=asset.Map(root.transform,s.Center),
                        colliders=s.ColliderGroups.SelectMany(g=>g.Colliders).Select(c=>new FastSpringBoneCollider{
                            Transform=asset.Map(root.transform,c.transform),Collider=new BlittableCollider{offset=c.Offset,radius=c.Radius,tail=c.Tail,
                                colliderType=c.ColliderType==VRM10SpringBoneColliderTypes.Sphere?BlittableColliderType.Sphere:BlittableColliderType.Capsule}}).ToArray(),
                        joints=s.Joints.Select(j=>new FastSpringBoneJoint{Transform=asset.Map(root.transform,j.transform),Joint=new BlittableJoint{
                            radius=j.m_jointRadius,dragForce=j.m_dragForce,gravityDir=j.m_gravityDir,
                            gravityPower=j.m_gravityPower,stiffnessForce=j.m_stiffnessForce}}).ToArray()}).ToArray());
                    binding._combiner10=new FastSpringBoneBufferCombiner();binding._combiner10.Register(binding._spring10);
                    binding._scheduler10=new FastSpringBoneScheduler(binding._combiner10);
                }
            }
            foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if(!binding._visibility.Exists(v=>v.Renderer==renderer))
                    binding._visibility.Add(new Visibility{Renderer=renderer,First=true,Third=false});
                renderer.gameObject.layer=layer;
                var tag=renderer.gameObject.AddComponent<NativeVrmVisibility>();
                tag.Third=binding._visibility.Find(v=>v.Renderer==renderer).Third;
                var skin=renderer as SkinnedMeshRenderer;var filter=renderer.GetComponent<MeshFilter>();
                Mesh mesh=skin!=null?skin.sharedMesh:filter!=null?filter.sharedMesh:null;
                if(mesh!=null){binding._registeredMeshes.Add(mesh);NativeVrmLoader.RegisterMesh(mesh);}
            }
            foreach(var animator in root.GetComponentsInChildren<Animator>(true))animator.enabled=false;
            var update=typeof(VRMSpringBone).GetMethod("UpdateProcess",BindingFlags.Instance|BindingFlags.NonPublic);
            if(update==null)throw new MissingMethodException("UniVRM spring update entry unavailable");
            foreach(var spring in root.GetComponentsInChildren<VRMSpringBone>(true))spring.enabled=false;
            foreach(var source in asset.Instance.GetComponentsInChildren<VRMSpringBoneColliderGroup>(true))
            {
                var target=(VRMSpringBoneColliderGroup)MapComponent(asset,root.transform,source);
                target.Colliders=source.Colliders.Select(c=>new VRMSpringBoneColliderGroup.SphereCollider{Offset=c.Offset,Radius=c.Radius}).ToArray();
            }
            foreach(var source in asset.Instance.GetComponentsInChildren<VRMSpringBone>(true))
            {
                var spring=(VRMSpringBone)MapComponent(asset,root.transform,source);
                spring.m_stiffnessForce=source.m_stiffnessForce;spring.m_gravityPower=source.m_gravityPower;spring.m_gravityDir=source.m_gravityDir;
                spring.m_dragForce=source.m_dragForce;spring.m_hitRadius=source.m_hitRadius;spring.m_center=asset.Map(root.transform,source.m_center);
                spring.RootBones=source.RootBones.Select(b=>asset.Map(root.transform,b)).ToList();
                spring.ColliderGroups=source.ColliderGroups==null?null:source.ColliderGroups.Where(c=>c!=null).Select(c=>(VRMSpringBoneColliderGroup)MapComponent(asset,root.transform,c)).ToArray();
                spring.Setup(true);
                spring.enabled=false;
                binding._physics.Add((Action<float>)Delegate.CreateDelegate(typeof(Action<float>),spring,update));
            }
            binding.BuildSoftMotion(root,asset,source10);
            binding.SetFirstPerson(false);return binding;
        }
        private void BuildSoftMotion(GameObject root,NativeVrmAsset asset,Vrm10Instance source10)
        {
            var authored=new Dictionary<Transform,float>();
            foreach(var spring in asset.Instance.GetComponentsInChildren<VRMSpringBone>(true))
                foreach(var bone in spring.RootBones)
                    if(bone!=null)foreach(var node in bone.GetComponentsInChildren<Transform>(true))authored[node]=spring.m_dragForce;
            if(source10!=null)foreach(var spring in source10.SpringBone.Springs)
                foreach(var joint in spring.Joints)authored[joint.transform]=joint.m_dragForce;
            var protectedBones=new HashSet<Transform>();
            var animator=asset.Instance.GetComponent<Animator>();
            if(animator!=null && animator.isHuman)
                for(int i=0;i<(int)HumanBodyBones.LastBone;i++)
                {var node=animator.GetBoneTransform((HumanBodyBones)i);if(node!=null)protectedBones.Add(node);}
            var settings=new Dictionary<Transform,SoftBoneSettings>();
            foreach(var entry in authored)
            {
                if(protectedBones.Contains(entry.Key))continue;
                int kind=0;
                for(var node=entry.Key;node!=null && authored.ContainsKey(node) && !protectedBones.Contains(node);node=node.parent)
                {
                    string name=node.name.ToLowerInvariant();
                    if(name.Contains("earring") || name.Contains("耳飾") || name.Contains("耳环"))break;
                    kind=SoftBoneSettings.Identify(name);if(kind!=0)break;
                }
                if(kind!=0)settings[entry.Key]=SoftBoneSettings.Create(kind,entry.Value);
            }
            foreach(var entry in settings.OrderBy(e=>asset.BonePaths[asset.NodeIndices[e.Key]].Length))
            {
                int depth=0;
                for(var p=entry.Key.parent;p!=null && settings.ContainsKey(p);p=p.parent)depth++;
                var bone=asset.Map(root.transform,entry.Key);
                Vector3 axis=bone.childCount>0?bone.GetChild(0).localPosition:Vector3.forward;
                _softBones.Add(new SoftBoneMotion(bone,entry.Value,axis,depth));
            }
            if(NativeVrmLoader.Log!=null)NativeVrmLoader.Log("Native bounded soft motion: "+_softBones.Count+" breast/ear bones");
        }
        private static Component MapComponent(NativeVrmAsset asset,Transform root,Component source)
        {
            var node=asset.Map(root,source.transform);var type=source.GetType();
            int ordinal=Array.IndexOf(source.GetComponents(type),source);var components=node.GetComponents(type);
            while(components.Length<=ordinal){node.gameObject.AddComponent(type);components=node.GetComponents(type);}
            return components[ordinal];
        }
        private void BuildNativeViews(GameObject root,Transform maskRoot,Transform neck,int layer)
        {
            var mapped=new Dictionary<Transform,int>();for(int i=0;i<Asset.BonePaths.Length;i++)mapped[Asset.Resolve(root.transform,i)]=i;
            foreach(var item in _visibility.ToArray())
            {
                FirstPersonFlag flag;int index;
                if(!mapped.TryGetValue(item.Renderer.transform,out index)||!Asset.ViewFlags.TryGetValue(index,out flag))flag=FirstPersonFlag.Auto;
                if(flag==FirstPersonFlag.ThirdPersonOnly){item.First=false;continue;}
                if(flag==FirstPersonFlag.FirstPersonOnly)item.Third=false;
                var skin=item.Renderer as SkinnedMeshRenderer;
                if(skin==null){if(item.Renderer.transform==maskRoot||item.Renderer.transform.IsChildOf(maskRoot))item.First=false;continue;}
                int[] erase=skin.bones.Select((bone,i)=>new{bone,i}).Where(v=>v.bone!=null&&(v.bone==maskRoot||v.bone.IsChildOf(maskRoot))).Select(v=>v.i).ToArray();
                if(erase.Length==0)continue;
                item.First=false;
                var mesh=UniGLTF.MeshUtility.BoneMeshEraser.CreateErasedMesh(skin.sharedMesh,erase);
                if(mesh.triangles.Length==0){if(Application.isPlaying)Destroy(mesh);else DestroyImmediate(mesh);continue;}
                var go=new GameObject("_headless_"+skin.name);go.layer=layer;go.transform.SetParent(skin.transform,false);
                var visible=go.AddComponent<SkinnedMeshRenderer>();visible.sharedMesh=mesh;visible.sharedMaterials=skin.sharedMaterials;
                visible.bones=skin.bones;visible.rootBone=skin.rootBone;visible.localBounds=skin.localBounds;visible.updateWhenOffscreen=false;
                _ownedMeshes.Add(mesh);_visibility.Add(new Visibility{Renderer=visible,First=true,Third=false});
                // The head/neck eraser cuts a hole in the neck. Seal it with the
                // same boundary-cap algorithm the PMX path uses, so looking down
                // sees skin instead of the body interior. The cap follows the
                // remaining neck ring and is first-person only.
                if(NativeNeckCapEnabled)
                {
                    try{BuildNeckCap(skin,mesh,erase.Length,maskRoot,neck,layer);}
                    catch(Exception error){Debug.LogWarning("MMS native neck cap failed on "+skin.name+": "+error);}
                }
            }
            if(!_visibility.Any(v=>!v.First))throw new InvalidDataException("Native first-person view has no head mask; refusing to expose the unmasked model");
        }
        private void BuildNeckCap(SkinnedMeshRenderer skin,Mesh erased,int eraseBones,Transform head,Transform neck,int layer)
        {
            if(skin==null||erased==null||head==null||neck==null||skin.sharedMesh==null)return;
            int triangles=0;for(int s=0;s<erased.subMeshCount;s++)triangles+=erased.GetTriangles(s).Length/3;
            if(triangles<64)return;
            var body=new MeshData{Name="NativeNeckCapBody",Vertices=erased.vertices,Uvs=erased.uv,
                Weights=erased.boneWeights,Indices=new int[erased.subMeshCount][],SubMeshMaterials=new int[erased.subMeshCount]};
            if(body.Weights==null||body.Weights.Length!=body.Vertices.Length)return;
            if(body.Uvs==null||body.Uvs.Length!=body.Vertices.Length)return;
            for(int s=0;s<erased.subMeshCount;s++)
            {
                body.Indices[s]=erased.GetTriangles(s);
                body.SubMeshMaterials[s]=s;
            }
            // Every source vertex is a valid seam key; Build only uses positions
            // to decide which erased vertices share the head/neck boundary.
            var headKeys=new MeshData{Vertices=skin.sharedMesh.vertices};
            Vector3 neckLocal=skin.transform.InverseTransformPoint(neck.position);
            Vector3 headLocal=skin.transform.InverseTransformPoint(head.position);
            MeshData cap=NeckCapGeometry.Build(body,headKeys,neckLocal,headLocal);
            if(cap==null)
            {
                if(triangles>=1000)Debug.Log("MMS native neck cap: no closed neck seam on "+skin.name+" tris="+triangles+" eraseBones="+eraseBones+" neck="+neckLocal.ToString("F3")+" head="+headLocal.ToString("F3"));
                return;
            }
            Mesh capMesh=new Mesh();
            capMesh.name="NativeNeckCap_"+skin.name;
            capMesh.vertices=cap.Vertices;
            capMesh.uv=cap.Uvs;
            capMesh.boneWeights=cap.Weights;
            capMesh.bindposes=skin.sharedMesh.bindposes;
            capMesh.subMeshCount=cap.Indices.Length;
            var capMaterials=new Material[cap.Indices.Length];
            Material[] sourceMaterials=skin.sharedMaterials;
            for(int i=0;i<cap.Indices.Length;i++)
            {
                capMesh.SetTriangles(cap.Indices[i],i);
                int slot=cap.SubMeshMaterials[i];
                Material source=slot>=0&&slot<sourceMaterials.Length?sourceMaterials[slot]:null;
                Material material=BuildNeckCapMaterial(source);
                _ownedMaterials.Add(material);
                capMaterials[i]=material;
            }
            capMesh.RecalculateNormals();
            capMesh.RecalculateBounds();
            var go=new GameObject("NativeNeckCap_"+skin.name);
            go.layer=layer;
            go.transform.SetParent(skin.transform,false);
            var renderer=go.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh=capMesh;renderer.sharedMaterials=capMaterials;
            renderer.bones=skin.bones;renderer.rootBone=skin.rootBone;renderer.localBounds=skin.localBounds;
            renderer.updateWhenOffscreen=true;renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;renderer.enabled=false;
            _ownedMeshes.Add(capMesh);
            _visibility.Add(new Visibility{Renderer=renderer,First=true,Third=false});
            Debug.Log("MMS native neck cap: "+skin.name+" -> "+cap.Vertices.Length+" seam vertices, "+cap.Indices.Length+" rings");
        }
        private static Material BuildNeckCapMaterial(Material source)
        {
            Shader shader=Shader.Find("Standard");
            if(shader==null)shader=source!=null?source.shader:null;
            if(shader==null)return null;
            var material=new Material(shader);
            material.name=(source!=null?source.name:"neck")+"_NeckCap";
            Texture texture=source!=null?source.mainTexture:null;
            if(texture==null&&source!=null&&source.HasProperty("_BaseMap"))texture=source.GetTexture("_BaseMap");
            if(texture!=null)material.mainTexture=texture;
            Color color=source!=null&&source.HasProperty("_Color")?source.color:
                source!=null&&source.HasProperty("_BaseColor")?source.GetColor("_BaseColor"):Color.white;
            color.a=1f;
            material.color=color;
            material.SetFloat("_Glossiness",0f);
            material.SetFloat("_SpecularHighlights",0f);
            material.SetInt("_SrcBlend",(int)BlendMode.One);
            material.SetInt("_DstBlend",(int)BlendMode.Zero);
            material.SetInt("_ZWrite",1);
            material.SetInt("_Cull",(int)CullMode.Off);
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue=(int)RenderQueue.Geometry;
            return material;
        }
        public void SetFirstPerson(bool first)
        {
            if(_viewLogged && _firstPerson==first)return;
            ApplyVisibility(first);
        }
        private void ApplyVisibility(bool first)
        {
            bool changed=!_viewLogged||_firstPerson!=first;
            _firstPerson=first;
            foreach(var item in _visibility)if(item.Renderer!=null)
            {
                bool visible=first?item.First:item.Third;
                // Full third-person geometry supplies the shadow even while its
                // head/neck is hidden from the first-person colour pass.
                item.Renderer.enabled=visible||item.Third;
                item.Renderer.shadowCastingMode=!visible&&item.Third?ShadowCastingMode.ShadowsOnly
                    :item.Third?ShadowCastingMode.On:ShadowCastingMode.Off;
            }
            if(changed&&NativeVrmLoader.Log!=null)
                NativeVrmLoader.Log("Native view: firstPerson="+first+" visible="+_visibility.Count(v=>first?v.First:v.Third)+" hidden="+_visibility.Count(v=>first?!v.First:!v.Third));
            _viewLogged=true;
        }
        public void RestoreVisibility(){ApplyVisibility(_firstPerson);}
        public void Simulate(float deltaTime)
        {
            if(_physicsFrame==Time.frameCount)return;_physicsFrame=Time.frameCount;
            if(_lighting!=null)_lighting.Apply();
            if(deltaTime<=0f)return;
            foreach(var update in _physics)update(Mathf.Clamp(deltaTime,0f,.05f));
            if(_constraints10!=null)foreach(var constraint in _constraints10)constraint.Process();
            if(_scheduler10!=null)_scheduler10.Schedule(Mathf.Clamp(deltaTime,0f,.05f)).Complete();
            // Apply last, after authored springs/constraints. Mixed VRM spring
            // groups can contain breasts, ears AND hair; never change the whole
            // group's drag or stiffness just to tame its short soft bones.
            foreach(var soft in _softBones)soft.Step(deltaTime,true);
        }
        private void OnDestroy()
        {
            if(_scheduler10!=null){_scheduler10.Dispose();_scheduler10=null;}
            if(_spring10!=null){_spring10.Dispose();_spring10=null;}
            foreach(var mesh in _registeredMeshes)NativeVrmLoader.ForgetMesh(mesh);
            foreach(var mesh in _ownedMeshes)if(mesh!=null)
            {
                if(Application.isPlaying)UnityEngine.Object.Destroy(mesh);
                else UnityEngine.Object.DestroyImmediate(mesh);
            }
            foreach(var material in _ownedMaterials)if(material!=null)
            {
                if(Application.isPlaying)UnityEngine.Object.Destroy(material);
                else UnityEngine.Object.DestroyImmediate(material);
            }
        }
    }
    internal sealed class NativeVrmVisibility:MonoBehaviour {public bool Third;}
}
