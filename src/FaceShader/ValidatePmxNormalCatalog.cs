using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class ValidatePmxNormalCatalog
{
    [Serializable] public class Mapping {public string material,normal;}
    [Serializable] public class Row {public string model;public int normalMaterials;public List<Mapping> mappings=new List<Mapping>();}
    [Serializable] public class Report {public List<Row> models=new List<Row>();}
    public static void Run()
    {
        try
        {
            string workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
            AppDomain.CurrentDomain.AssemblyResolve+=(sender,args)=>
            {
                string file=new AssemblyName(args.Name).Name+".dll";
                foreach(string folder in new[]{"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"})
                    if(File.Exists(Path.Combine(folder,file)))return Assembly.LoadFile(Path.Combine(folder,file));
                return null;
            };
            var assembly=Assembly.LoadFile(Path.Combine(workspace,"build/adaptive-ik/PlayerModelReplacer.dll"));
            Func<string,Type> type=name=>assembly.GetType("MikuPlayerReplacer."+name,true);
            var loader=type("NativeVrmLoader");var shader=(Shader)loader.GetMethod("GetShader",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{"MMS/NativePBR"});
            var load=type("PmxPbrRendering").GetMethod("Load");var report=new Report();var checkedMaps=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string modelRoot=Path.GetFullPath("G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models");int overrides=0;
            foreach(string path in File.ReadAllLines(Path.Combine(workspace,"build/native-vrm-support/pmx-normal-paths.txt")))
            {
                var data=type("PmxReader").GetMethod("Read").Invoke(null,new object[]{path});
                var materials=(IList)Get(data,"Materials");string relative=Path.GetFullPath(path).Substring(modelRoot.Length+1);
                string profile=Path.Combine(workspace,"model-overrides",Path.ChangeExtension(relative,".mms-materials.json"));
                if(File.Exists(profile))
                {
                    var json=type("VrmReader").GetNestedType("Json",BindingFlags.Public|BindingFlags.NonPublic);
                    var document=(Dictionary<string,object>)json.GetMethod("Parse",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public).Invoke(null,new object[]{File.ReadAllText(profile)});
                    var settings=(Dictionary<string,object>)document["materials"];
                    foreach(var material in materials)
                    {
                        object value;if(!settings.TryGetValue((string)Get(material,"Name"),out value))continue;
                        var config=(Dictionary<string,object>)value;var pbr=Get(material,"Pbr")??Activator.CreateInstance(type("PmxPbrData"));
                        Set(pbr,"Normal",Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path),(string)config["normal"])));
                        Set(pbr,"NormalScale",Convert.ToSingle(config["normalScale"]));Set(pbr,"FlipNormalY",Convert.ToBoolean(config["flipNormalY"]));Set(material,"Pbr",pbr);overrides++;
                    }
                }
                var row=new Row{model=relative};var gpuMaterials=new List<Material>();var textures=new List<Texture2D>();
                try
                {
                    foreach(var material in materials)
                    {
                        var pbr=Get(material,"Pbr");if(pbr==null)continue;string normal=(string)Get(pbr,"Normal");if(string.IsNullOrEmpty(normal))continue;
                        row.normalMaterials++;row.mappings.Add(new Mapping{material=(string)Get(material,"Name"),normal=normal});
                        if(!checkedMaps.Add(normal))continue;
                        var texture=(Texture2D)load.Invoke(null,new object[]{normal,true,(bool)Get(pbr,"FlipNormalY"),true});textures.Add(texture);
                        var m=new Material(shader);m.name=(string)Get(material,"Name");m.SetTexture("_BumpMap",texture);m.SetFloat("_BumpScale",(float)Get(pbr,"NormalScale"));m.EnableKeyword("_NORMALMAP");gpuMaterials.Add(m);
                    }
                    if(row.normalMaterials==0)throw new Exception("No normal material matched in candidate model: "+relative);
                    if(gpuMaterials.Count>0)ValidateNativeNormals.Validate(gpuMaterials);
                    Debug.Log("PMX_NORMAL_MODEL_PASS "+relative+" normalMaterials="+row.normalMaterials+" newGpuMaps="+gpuMaterials.Count);
                    report.models.Add(row);
                }
                finally{foreach(var material in gpuMaterials)UnityEngine.Object.DestroyImmediate(material);foreach(var texture in textures)UnityEngine.Object.DestroyImmediate(texture);}
            }
            if(overrides!=1)throw new Exception("Expected one confirmed head-accessory mapping, got "+overrides);
            File.WriteAllText(Path.Combine(workspace,"build/native-vrm-support/pmx-normal-verified.json"),JsonUtility.ToJson(report,true));
            ValidatePmxPbr.Validate(assembly,workspace);
            Debug.Log("PMX_NORMAL_CATALOG_ALL_PASS models="+report.models.Count+" images="+checkedMaps.Count+" explicitMappings="+overrides);
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static object Get(object obj,string field){return obj.GetType().GetField(field).GetValue(obj);}
    private static void Set(object obj,string field,object value){obj.GetType().GetField(field).SetValue(obj,value);}
}
