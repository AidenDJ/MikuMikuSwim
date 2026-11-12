using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UniGLTF;
using VRM;
using VRMShaders;
public static class ValidateNativeVrm
{
    [Serializable] public class RuntimeAssembly { public string name; public string[] sources,references,dependencies,defines; }
    [Serializable] public class Manifest { public RuntimeAssembly[] assemblies; }
    public static void Run()
    {
        try
        {
            var assemblies=UnityEditor.Compilation.CompilationPipeline.GetAssemblies(UnityEditor.Compilation.AssembliesType.Player);
            var byName=assemblies.ToDictionary(a=>a.name);var required=new HashSet<string>();
            Action<string> visit=null;visit=name=>{if(!required.Add(name)||!byName.ContainsKey(name))return;foreach(var dependency in byName[name].assemblyReferences)visit(dependency.name);};
            visit("VRM");
            visit("VRM10");
            var manifest=new Manifest{assemblies=assemblies.Where(a=>required.Contains(a.name)).Select(a=>new RuntimeAssembly{name=a.name,sources=a.sourceFiles,references=a.compiledAssemblyReferences,dependencies=a.assemblyReferences.Select(r=>r.name).ToArray(),defines=a.defines.Where(d=>d!="UNITY_EDITOR"&&!d.StartsWith("UNITY_EDITOR_")).ToArray()}).ToArray()};
            File.WriteAllText("runtime-assemblies.json",JsonUtility.ToJson(manifest,true));
            var variants=new ShaderVariantCollection();
            Directory.CreateDirectory("Assets/NativeBuild");
            var workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
            File.Copy(Path.Combine(workspace,"src/FaceShader/NativePBR.shader"),"Assets/NativeBuild/NativePBR.shader",true);
            File.Copy(Path.Combine(workspace,"src/FaceShader/PmxMaps.shader"),"Assets/NativeBuild/PmxMaps.shader",true);
            AssetDatabase.ImportAsset("Assets/NativeBuild/PmxMaps.shader",ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset("Assets/NativeBuild/NativePBR.shader",ImportAssetOptions.ForceSynchronousImport);
            // A newly added PBR model can introduce feature combinations absent
            // from the local fixtures. Keep their Standard variants explicitly.
            foreach(var pbr in new[]{Shader.Find("Standard"),AssetDatabase.LoadAssetAtPath<Shader>("Assets/NativeBuild/NativePBR.shader")})
            for(int mask=0;mask<16;mask++)
                foreach(string alpha in new[]{"","_ALPHATEST_ON","_ALPHABLEND_ON","_ALPHAPREMULTIPLY_ON"})
                {
                    var keys=new List<string>();
                    if((mask&1)!=0)keys.Add("_NORMALMAP");
                    if((mask&2)!=0)keys.Add("_EMISSION");
                    if((mask&4)!=0)keys.Add("_METALLICGLOSSMAP");
                    if((mask&8)!=0)keys.Add("_PARALLAXMAP");
                    if(alpha!="")keys.Add(alpha);
                    foreach(var pass in new[]{PassType.ForwardBase,PassType.ForwardAdd,PassType.Deferred,PassType.ShadowCaster})
                        try{variants.Add(new ShaderVariantCollection.ShaderVariant(pbr,pass,keys.ToArray()));}catch(ArgumentException){}
                }
            foreach(string path in File.ReadAllLines("Models.txt"))
            {
                RuntimeGltfInstance instance;
                using(var parsed=new AutoGltfFileParser(path).Parse())
                {
                    var vrm10=UniVRM10.Vrm10Data.Parse(parsed);
                    if(vrm10!=null)
                    {
                        using(var importer=new UniVRM10.Vrm10Importer(vrm10))
                            instance=importer.LoadAsync(new ImmediateCaller()).GetAwaiter().GetResult();
                    }
                    else instance=VrmUtility.LoadAsync(path,new ImmediateCaller()).GetAwaiter().GetResult();
                }
                instance.ShowMeshes();int normal=0,emission=0;
                foreach(var m in instance.Materials)
                {
                    if(m.HasProperty("_BumpMap")&&m.GetTexture("_BumpMap")!=null)normal++;
                    if(m.HasProperty("_EmissionMap")&&m.GetTexture("_EmissionMap")!=null)emission++;
                    foreach(var pass in new[]{PassType.ForwardBase,PassType.ForwardAdd,PassType.Deferred,PassType.ShadowCaster})
                        try {variants.Add(new ShaderVariantCollection.ShaderVariant(m.shader,pass,m.shaderKeywords));}catch(ArgumentException){}
                    Debug.Log("NATIVE_MATERIAL "+m.name+" shader="+m.shader.name+" keywords="+string.Join(",",m.shaderKeywords));
                }
                string name=Path.GetFileNameWithoutExtension(path);
                if(name=="Jaiboi"||name=="Om")
                {
                if(normal!=(name=="Jaiboi"?21:6))throw new Exception("Normal maps missing: "+name+" "+normal);
                if(emission!=(name=="Jaiboi"?1:0))throw new Exception("Emission maps missing: "+name);
                var body=instance.Materials.First(m=>m.name==(name=="Jaiboi"?"BODY - BASE 1":"Body"));
                float roughness=name=="Jaiboi"?.190999985f:.203000009f;
                if(Math.Abs(body.GetFloat("_Glossiness")-(1-roughness))>.001f)throw new Exception("Roughness lost");
                if(name=="Jaiboi")
                {
                    var eye=instance.Materials.First(m=>m.name=="EYE NEW");
                    if(eye.GetFloat("_Metallic")!=1||!eye.IsKeywordEnabled("_EMISSION"))throw new Exception("Eye PBR lost");
                    if(Math.Abs(body.GetFloat("_Cutoff")-.428f)>.001f)throw new Exception("Alpha cutoff lost");
                }
                }
                Debug.Log("NATIVE_VRM_PASS "+name+" materials="+instance.Materials.Count+" normals="+normal+" emission="+emission);
                UnityEngine.Object.DestroyImmediate(instance.gameObject);
            }
            Directory.CreateDirectory("Assets/NativeBuild");
            AssetDatabase.DeleteAsset("Assets/NativeBuild/NativeVariants.shadervariants");
            AssetDatabase.CreateAsset(variants,"Assets/NativeBuild/NativeVariants.shadervariants");
            Directory.CreateDirectory("Output");
            var shaderPaths=AssetDatabase.FindAssets("t:Shader",new[]{"Assets/VRMShaders"}).Select(AssetDatabase.GUIDToAssetPath).ToList();
            shaderPaths.Add("Assets/NativeBuild/NativePBR.shader");
            shaderPaths.Add("Assets/NativeBuild/PmxMaps.shader");
            shaderPaths.Add("Assets/NativeBuild/NativeVariants.shadervariants");
            foreach(string shaderName in new[]{"Standard","Unlit/Texture"})
            {
                var shader=Shader.Find(shaderName);if(shader==null)continue;
                string carrier="Assets/NativeBuild/"+shaderName.Replace('/','_')+".mat";
                AssetDatabase.DeleteAsset(carrier);AssetDatabase.CreateAsset(new Material(shader),carrier);
                shaderPaths.Add(carrier);
            }
            var build=new AssetBundleBuild{assetBundleName="mms-vrm-shaders",assetNames=shaderPaths.ToArray()};
            if(BuildPipeline.BuildAssetBundles("Output",new[]{build},BuildAssetBundleOptions.ForceRebuildAssetBundle,BuildTarget.StandaloneWindows64)==null)
                throw new Exception("Native shader bundle failed");
            Debug.Log("NATIVE_SHADER_BUNDLE_PASS");
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
