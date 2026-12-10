"""Small lifetime/timestep fixes to the pinned official UniVRM 0.99.4 sources."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1] / 'build/native-vrm-project/Assets/VRM10/Runtime'

def replace(path, old, new):
    source = path.read_text(encoding='utf-8-sig')
    if new in source:
        return
    if old not in source:
        raise RuntimeError('Unexpected SDK source: ' + str(path))
    path.write_text(source.replace(old, new), encoding='utf-8')

# Destroying an inactive cached asset must not create a new physics runtime.
replace(ROOT / 'Components/Vrm10Instance/Vrm10Instance.cs',
        'Runtime.Dispose();', 'if (m_runtime != null) m_runtime.Dispose();')
# Preserve the public API while allowing the game driver to supply a bounded dt.
replace(ROOT / 'FastSpringBone/System/FastSpringBoneScheduler.cs',
        'public JobHandle Schedule()\n        {',
        'public JobHandle Schedule() { return Schedule(Time.deltaTime); }\n\n        public JobHandle Schedule(float deltaTime)\n        {')
replace(ROOT / 'FastSpringBone/System/FastSpringBoneScheduler.cs',
        'DeltaTime = Time.deltaTime,', 'DeltaTime = deltaTime,')

# AssetBundle shaders are not reliably registered with Shader.Find in a player.
assets = ROOT.parents[1]
factory = assets / 'VRMShaders/GLTF/IO/Runtime/Material/Importer/MaterialFactory.cs'
replace(factory, 'public class MaterialFactory : IResponsibilityForDestroyObjects\n    {',
        'public class MaterialFactory : IResponsibilityForDestroyObjects\n    {\n'
        '        public static Func<string, Shader> ShaderResolver;\n'
        '        public static Shader ResolveShader(string name)\n        {\n'
        '            var shader = ShaderResolver == null ? null : ShaderResolver(name);\n'
        '            return shader != null ? shader : Shader.Find(name);\n        }')
replace(factory, 'var shader = Shader.Find(shaderName);', 'var shader = ResolveShader(shaderName);')
for filename in ['OcclusionMetallicRoughnessConverter.cs', 'NormalConverter.cs']:
    path = assets / 'VRMShaders/GLTF/IO/Runtime/Texture/Converter' / filename
    source = path.read_text(encoding='utf-8-sig')
    path.write_text(source.replace('new Material(Shader.Find(', 'new Material(MaterialFactory.ResolveShader('), encoding='utf-8')

# Failed/canceled imports never transfer their textures to RuntimeGltfInstance.
# Clearing only the cache orphaned every successfully decoded texture.
factory = assets / 'VRMShaders/GLTF/IO/Runtime/Texture/Importer/TextureFactory.cs'
replace(factory, 'public void Dispose()\n        {\n            _textureCache.Clear();',
        'public void Dispose()\n        {\n'
        '            foreach (var texture in _textureCache.Values.Distinct())\n'
        '                if (texture != null) UnityObjectDestoyer.DestroyRuntimeOrEditor(texture);\n'
        '            _textureCache.Clear();')
replace(factory, 'Texture2D occlusionTexture = default;\n\n                        if (texDesc.Index0 != null)',
        'Texture2D occlusionTexture = default;\n                        try\n                        {\n                        if (texDesc.Index0 != null)')
replace(factory, 'UnityObjectDestoyer.DestroyRuntimeOrEditor(metallicRoughnessTexture);\n'
        '                        UnityObjectDestoyer.DestroyRuntimeOrEditor(occlusionTexture);\n'
        '                        return combinedTexture;',
        'return combinedTexture;\n                        }\n                        finally\n                        {\n'
        '                            UnityObjectDestoyer.DestroyRuntimeOrEditor(metallicRoughnessTexture);\n'
        '                            UnityObjectDestoyer.DestroyRuntimeOrEditor(occlusionTexture);\n                        }')

# Copy directly from the GLB segment instead of allocating a second full BIN
# byte array just to upload it to the native array.
replace(assets / 'UniGLTF/Runtime/UniGLTF/IO/NativeArrayManager.cs',
        'array.CopyFrom(data.ToArray());',
        'NativeArray<T>.Copy(data.Array, data.Offset, array, 0, data.Count);')

# Zero-only morph accessors often repeat the same vertex count hundreds of
# times. Share their immutable zero input; sparse mutable outputs remain unique.
manager=assets / 'UniGLTF/Runtime/UniGLTF/IO/NativeArrayManager.cs'
replace(manager, 'List<IDisposable> m_disposables = new List<IDisposable>();',
        'List<IDisposable> m_disposables = new List<IDisposable>();\n'
        '        readonly Dictionary<Tuple<Type, int>, object> m_zeroArrays = new Dictionary<Tuple<Type, int>, object>();\n'
        '        public NativeArray<T> GetZeroArray<T>(int size) where T : struct\n        {\n'
        '            var key = Tuple.Create(typeof(T), size);\n'
        '            if (!m_zeroArrays.TryGetValue(key, out var array))\n'
        '            { array = CreateNativeArray<T>(size); m_zeroArrays.Add(key, array); }\n'
        '            return (NativeArray<T>)array;\n        }')
replace(manager, 'm_disposables.Clear();', 'm_disposables.Clear();\n            m_zeroArrays.Clear();')
replace(assets / 'UniGLTF/Runtime/UniGLTF/IO/GltfData.cs',
        ': NativeArrayManager.CreateNativeArray<T>(vertexAccessor.count)',
        ': (vertexAccessor.sparse == null || vertexAccessor.sparse.count == 0\n'
        '                    ? NativeArrayManager.GetZeroArray<T>(vertexAccessor.count)\n'
        '                    : NativeArrayManager.CreateNativeArray<T>(vertexAccessor.count))')

# Carry texture purpose to the decoder so normal detail has its own bounded
# resolution budget, instead of silently using the color-map limit.
replace(assets / 'VRMShaders/GLTF/IO/Runtime/Texture/Importer/DeserializingTextureInfo.cs',
        'public byte[] ImageData { get; }',
        'public byte[] ImageData { get; }\n        public bool IsNormalMap { get; set; }')
factory=assets / 'VRMShaders/GLTF/IO/Runtime/Texture/Importer/TextureFactory.cs'
source=factory.read_text(encoding='utf-8-sig')
before,marker,tail=source.partition('case TextureImportTypes.NormalMap:')
normal,following,after=tail.partition('case TextureImportTypes.StandardMap:')
if not marker or not following:
    raise RuntimeError('Normal texture import branch unavailable')
if 'IsNormalMap = true' not in normal:
    old='ColorSpace.Linear, texDesc.Sampler),'
    if old not in normal:
        raise RuntimeError('Normal texture decoder call unavailable')
    normal=normal.replace(old,'ColorSpace.Linear, texDesc.Sampler) { IsNormalMap = true },',1)
    factory.write_text(before+marker+normal+following+after,encoding='utf-8')

# Keep opaque MToon surfaces in the game's depth/G-buffer composition, retaining
# the original toon/rim/matcap/outline color computation.
shader_dir=assets / 'VRMShaders/VRM/MToon/MToon/Resources/Shaders'
import shutil
shutil.copyfile(Path(__file__).resolve().parents[1] / 'src/FaceShader/MToonDeferred.cginc', shader_dir / 'MToonDeferred.cginc')
shader=shader_dir / 'MToon.shader'
source=shader.read_text(encoding='utf-8-sig')
if 'Name "MMS_DEFERRED"' not in source:
    passes=[]
    for outline in (False, True):
        name='MMS_DEFERRED_OUTLINE' if outline else 'MMS_DEFERRED'
        vertex='vert_forward_base_outline' if outline else 'vert_forward_base'
        cull='_OutlineCullMode' if outline else '_CullMode'
        extra=('#pragma multi_compile _ MTOON_OUTLINE_WIDTH_WORLD MTOON_OUTLINE_WIDTH_SCREEN\n'
               '#pragma multi_compile _ MTOON_OUTLINE_COLOR_FIXED MTOON_OUTLINE_COLOR_MIXED\n'
               '#define MTOON_CLIP_IF_OUTLINE_IS_NONE\n') if outline else ''
        passes.append(f'''
        Pass
        {{
            Name "{name}"
            Tags {{ "LightMode" = "Deferred" }}
            Cull [{cull}]
            ZWrite On ZTest LEqual Blend One Zero
            {'Offset 1, 1' if outline else ''}
            CGPROGRAM
            #pragma target 3.0
            #pragma exclude_renderers nomrt
            #pragma vertex {vertex}
            #pragma fragment frag_mms_deferred
            #pragma multi_compile _ _NORMALMAP
            #pragma multi_compile _ _ALPHATEST_ON _ALPHABLEND_ON
            #pragma multi_compile_prepassfinal
            {extra}
            #include "./MToonDeferred.cginc"
            ENDCG
        }}
''')
    source=source.replace('        // Forward Base\n',''.join(passes)+'\n        // Forward Base\n',1)
    shader.write_text(source,encoding='utf-8')

# Preserve the independent model-fill channel after SDK preparation.
import runpy
runpy.run_path(str(Path(__file__).resolve().parent / "patch_model_fill_shaders.py"))
