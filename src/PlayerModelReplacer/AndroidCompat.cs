#if ANDROID_PORT
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;

namespace VRMShaders
{
    /// <summary>
    /// The desktop build waits for the next rendered frame through UniVRM's
    /// <c>IAwaitCaller</c>. Android ships no UniVRM at all, so this shim keeps the
    /// incremental texture/material prefetch in the same shape: the continuation
    /// runs after the next <see cref="MikuPlayerReplacer.AndroidFramePump"/> tick.
    /// </summary>
    public sealed class RuntimeOnlyAwaitCaller
    {
        public Task NextFrame()
        {
            return MikuPlayerReplacer.AndroidFramePump.NextFrame();
        }
    }
}

namespace MikuPlayerReplacer
{
    /// <summary>
    /// Completes the pending batch on the Unity main thread each frame.
    /// Inline continuations preserve Unity thread affinity in IL2CPP. Used by the
    /// Android stand-in for UniVRM's await caller; the desktop plugin gets this
    /// behaviour from UniVRM itself.
    /// </summary>
    internal static class AndroidFramePump
    {
        private static readonly List<TaskCompletionSource<bool>> Waiting =
            new List<TaskCompletionSource<bool>>();
        private static bool _installed;

        private sealed class MainThreadContext : System.Threading.SynchronizationContext
        {
            private readonly System.Collections.Concurrent.ConcurrentQueue<Action> jobs = new System.Collections.Concurrent.ConcurrentQueue<Action>();
            public override void Post(System.Threading.SendOrPostCallback callback, object state)
            { jobs.Enqueue(() => callback(state)); }
            public void Drain()
            {
                int count = jobs.Count;
                while (count-- > 0 && jobs.TryDequeue(out var job))
                { try { job(); } catch (Exception e) { Debug.LogError(e.ToString()); } }
            }
        }
        private static readonly MainThreadContext Context = new MainThreadContext();
        public static void Install()
        {
            System.Threading.SynchronizationContext.SetSynchronizationContext(Context);
            EnsureDriver();
        }

        public static Task NextFrame()
        {
            EnsureDriver();
            var source = new TaskCompletionSource<bool>();
            Waiting.Add(source);
            return source.Task;
        }

        private static void EnsureDriver()
        {
            if (_installed && Driver.Instance != null) return;
            _installed = true;
            var go = new GameObject("MMS_AndroidFramePump");
            go.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Driver>();
        }

        internal sealed class Driver : MonoBehaviour
        {
            internal static Driver Instance;

            private void Awake()
            {
                Instance = this;
            }

            private void Update()
            {
                System.Threading.SynchronizationContext.SetSynchronizationContext(Context);
                Context.Drain();
                if (Waiting.Count == 0) return;
                var done = Waiting.ToArray();
                Waiting.Clear();
                foreach (var source in done) source.TrySetResult(true);
            }

            private void OnDestroy()
            {
                if (Instance == this) Instance = null;
            }
        }
    }

    // ---------------------------------------------------------------------
    // VRM stand-ins.
    //
    // The Android port is PMX-only: the game's IL2CPP metadata contains no
    // UniVRM types and the managed UniVRM libraries cannot be bound through
    // Il2CppInterop. The importer is excluded from the Android build and these
    // declarations keep the PMX pipeline compiling. Any attempt to load a VRM
    // model reports that it is unsupported instead of failing halfway through.
    // ---------------------------------------------------------------------

    internal sealed class NativeVrmAsset
    {
        public GameObject Instance;
        public int[] BonePaths;
        public Dictionary<Transform, int> NodeIndices = new Dictionary<Transform, int>();
        public Dictionary<int, int> ViewFlags = new Dictionary<int, int>();
        public int HeadIndex;
        public int NeckIndex = -1;
        public int LeftEyeIndex = -1;
        public int RightEyeIndex = -1;
        public readonly HashSet<Mesh> Meshes = new HashSet<Mesh>();
        public bool IsAlive { get { return false; } }

        public void Dispose() { }
        public Transform Resolve(Transform root, int index) { return root; }
        public Transform Map(Transform root, Transform source) { return null; }
        public Transform[] RestorePose(Transform root, IList<BoneData> metadata) { return new Transform[0]; }
    }

    internal static class NativeVrmCache
    {
        public static void Trim(IDictionary<string, ModelData> cache, ISet<NativeVrmAsset> keep)
        {
            var remove = new List<string>();
            foreach (var pair in cache)
                if (pair.Value != null && pair.Value.NativeVrm != null && !keep.Contains(pair.Value.NativeVrm))
                    remove.Add(pair.Key);
            foreach (string key in remove)
            {
                var asset = cache[key].NativeVrm;
                cache.Remove(key);
                if (asset != null) asset.Dispose();
            }
        }
    }

    internal static class NativeVrmLoader
    {
        /// <summary>Shown whenever a VRM model is selected on Android.</summary>
        internal const string VrmUnsupported =
            "VRM 模型在安卓端暂不支持，请把 PMX 模型放进 Models/ 后重启游戏。";

        public static Action<string> Log;
        public static int MaxTextureSize = 4096;
        public static int MaxNormalTextureSize = 4096;
        public static bool PreserveOriginal4K = true;
        public static string CacheDirectory = DefaultCacheDirectory();

        private static string DefaultCacheDirectory()
        {
            string directory = System.IO.Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            return System.IO.Path.Combine(
                string.IsNullOrEmpty(directory) ? System.IO.Path.GetTempPath() : directory,
                "Cache", "NativeVRM");
        }

        public static int NormalTextureLimit(ulong available)
        {
            int limit = Mathf.Clamp(MaxNormalTextureSize, 256, 8192);
            if (PreserveOriginal4K) return Math.Max(4096, limit);
            if (available < 384UL * 1024 * 1024) return Math.Min(limit, 512);
            if (available < 768UL * 1024 * 1024) return Math.Min(limit, 1024);
            if (available < 2UL * 1024 * 1024 * 1024) return Math.Min(limit, 2048);
            return limit;
        }

        public static int TextureLimit(ulong available)
        {
            int limit = Mathf.Clamp(MaxTextureSize, 256, 8192);
            if (PreserveOriginal4K) return Math.Max(4096, limit);
            if (available < 768UL * 1024 * 1024) return Math.Min(limit, 512);
            if (available < 2UL * 1024 * 1024 * 1024) return Math.Min(limit, 1024);
            return limit;
        }

        private static readonly HashSet<Mesh> InstanceMeshes = new HashSet<Mesh>();
        private static readonly Dictionary<Material, Material> MaterialSources = new Dictionary<Material, Material>();
        private static readonly Dictionary<string, Shader> Shaders = new Dictionary<string, Shader>();

        public static bool Owns(Mesh mesh) { return mesh != null && InstanceMeshes.Contains(mesh); }
        public static void RegisterMesh(Mesh mesh) { if (mesh != null) InstanceMeshes.Add(mesh); }
        public static void ForgetMesh(Mesh mesh) { InstanceMeshes.Remove(mesh); }

        public static void RegisterMaterial(Material material, Material source)
        {
            if (material == null || source == null) return;
            foreach (var dead in new List<Material>(MaterialSources.Keys)) if (dead == null) MaterialSources.Remove(dead);
            MaterialSources[material] = source;
        }

        public static void ApplyGlow(Material material, bool selected, float strength)
        {
            ApplyGlowWithEmission(material, selected, strength, 1f);
        }

        public static void ApplyGlowWithEmission(Material material, bool selected, float strength, float authoredScale)
        {
            Material source;
            if (material == null || !MaterialSources.TryGetValue(material, out source) || source == null) return;
            material.CopyPropertiesFromMaterial(source);
            if (!material.HasProperty("_EmissionColor")) return;
            Texture emission = source.HasProperty("_EmissionMap") ? source.GetTexture("_EmissionMap") : null;
            Color original = source.GetColor("_EmissionColor"), color = original * Mathf.Max(0, authoredScale);
            if (material.HasProperty("_MMSMaterialGlow")) material.SetFloat("_MMSMaterialGlow", selected ? Mathf.Max(0, strength) : 0f);
            else if (selected)
            {
                emission = source.mainTexture;
                color = (source.HasProperty("_Color") ? source.color : Color.white) * Mathf.Max(0, strength);
            }
            if (material.HasProperty("_EmissionMap")) material.SetTexture("_EmissionMap", emission);
            material.SetColor("_EmissionColor", color);
            if (color.maxColorComponent > 0) material.EnableKeyword("_EMISSION");
            else material.DisableKeyword("_EMISSION");
        }

        public static void Forget(NativeVrmAsset asset) { }
        public static void ReleaseAll() { }

        /// <summary>
        /// The desktop plugin ships an embedded shader bundle (MMS/NativePBR,
        /// Hidden/MMS/PmxMaps and friends) built for Windows. AssetBundles are
        /// platform specific, so on Android the same names resolve to the game's
        /// own shader set instead of throwing.
        /// </summary>
        internal static Shader GetShader(string name)
        {
            Shader cached;
            if (Shaders.TryGetValue(name, out cached) && cached != null) return cached;
            Shader shader = null;
            try { shader = Shader.Find(name); }
            catch (Exception) { }
            if (shader == null) shader = FallbackShader();
            if (shader == null)
                throw new NotSupportedException("Shader unavailable on Android: " + name);
            Shaders[name] = shader;
            return shader;
        }

        private static Shader FallbackShader()
        {
            string[] candidates =
            {
                "MarmosetUBER",
                "Universal Render Pipeline/Lit",
                "Universal Render Pipeline/Simple Lit",
                "Standard",
                "Legacy Shaders/Diffuse",
                "Sprites/Default",
                "UI/Default",
            };
            foreach (string candidate in candidates)
            {
                Shader shader = null;
                try { shader = Shader.Find(candidate); }
                catch (Exception) { }
                if (shader != null) return shader;
            }
            if (Log != null) Log("No fallback shader was found for the Android build.");
            return null;
        }

        public static Task<ModelData> LoadAsync(string path, string modelName, bool incremental)
        {
            return Task.FromException<ModelData>(new NotSupportedException(VrmUnsupported));
        }

        public static Task<ModelData> LoadPreviewAsync(string path, string modelName, Func<bool> current)
        {
            return Task.FromException<ModelData>(new NotSupportedException(VrmUnsupported));
        }
    }

    internal sealed class NativeVrmPreview : IDisposable
    {
        public double MaxStepMs;
        public NativeVrmPreview(NativeVrmAsset asset, IList<Material> materials, int layer) { }
        public bool Step() { return true; }
        public GameObject Take() { return null; }
        public void Dispose() { }
    }

    internal sealed class NativeVrmBinding : MonoBehaviour
    {
        public NativeVrmAsset Asset;
        public Renderer FirstRenderer { get { return null; } }
        private NativeVrmLighting _lighting;

        public static NativeVrmBinding Attach(GameObject root, NativeVrmAsset asset, IList<Material> materials, int layer)
        {
            return null;
        }

        public static NativeVrmBinding AttachPlayer(GameObject root, NativeVrmAsset asset, IList<Material> materials,
            int layer, Transform head, Transform neck)
        {
            return null;
        }

        public void BindLighting(Func<Vector4[]> coefficients, Func<float> exposure)
        {
            _lighting = gameObject.AddComponent<NativeVrmLighting>();
            _lighting.Bind(coefficients, exposure);
        }

        public void BindSpecular(Func<Texture> cube, Func<Vector4> decode)
        {
            if (_lighting != null) _lighting.BindSpecular(cube, decode);
        }

        public void SetFirstPerson(bool first) { }
        public void RestoreVisibility() { }
        public void Simulate(float deltaTime) { }
    }

    internal sealed class NativeVrmVisibility : MonoBehaviour
    {
        public bool Third;
    }

    /// <summary>
    /// The authored PMX joint backend (Rigidbody + ConfigurableJoint hair) needs
    /// <c>ConfigurableJoint.xMotion</c> and friends, which this IL2CPP build
    /// strips — the game itself never touches them. The backend is excluded on
    /// Android and <see cref="MikuPlayerReplacer.MikuPlayerReplacerPlugin.CanUseGameNativeHair"/>
    /// always returns false, so this type only has to exist for member references.
    /// </summary>
    internal sealed class NativePmxHairPhysics : IDisposable
    {
        public object NeckCollider { get { return null; } }
        public string Revision { get { return "none (android)"; } }
        public int DynamicCount { get { return 0; } }
        public float RootLimitErrorDegrees { get { return 0f; } }
        public bool Owns(Transform bone) { return false; }
        public void Dispose() { }
    }

    /// <summary>The water effect quality tiers the console offers; the water
    /// shaders themselves are not part of the Android core build.</summary>
    internal enum WaterEffectQuality { Low, Medium, High }

    /// <summary>
    /// Cross-fades the game's ambient probe when the environment changes. The
    /// desktop implementation blends cubemaps on the GPU with
    /// <c>ReflectionProbe.BlendCubemap</c> and <c>SystemInfo.graphicsDeviceType</c>,
    /// neither of which the mobile build keeps. Here the values are forwarded as
    /// is: the native lighting bridge still sees the game's current sky.
    /// </summary>
    internal sealed class EnvironmentTransition : IDisposable
    {
        private readonly Vector4[] _sh = new Vector4[7];
        private Texture _cube;
        private Vector4 _decode;

        public bool DiffuseChanging { get { return false; } }
        public Vector4[] SH { get { return _sh; } }
        public Texture Cube { get { return _cube; } }
        public Vector4 Decode { get { return _decode; } }

        public void Step(Vector4[] values, Texture cube, Vector4 decode, float dt)
        {
            if (values != null) Array.Copy(values, _sh, Math.Min(values.Length, _sh.Length));
            _cube = cube;
            _decode = decode;
        }

        public void Dispose()
        {
            _cube = null;
        }
    }
}
#endif
