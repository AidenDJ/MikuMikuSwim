using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
namespace MikuPlayerReplacer
{
    internal sealed class CatalogPath
    {
        public string Id,Label,Path;
    }
    internal static class ModelCatalogPaths
    {
        public static List<CatalogPath> Read(string root)
        {
            var result=new List<CatalogPath>();
            if(!Directory.Exists(root))return result;
            string prefix=System.IO.Path.GetFullPath(root).TrimEnd('\\','/')+System.IO.Path.DirectorySeparatorChar;
            var saved=new Dictionary<string,CatalogPath>(StringComparer.OrdinalIgnoreCase);
            string manifest=System.IO.Path.Combine(root,".mms-catalog.json");
            if(File.Exists(manifest))
            {
                var document=VrmReader.Json.Parse(File.ReadAllText(manifest)) as Dictionary<string,object>;object items;
                if(document!=null&&document.TryGetValue("models",out items))foreach(var item in (List<object>)items)
                {
                    var row=(Dictionary<string,object>)item;
                    string path=System.IO.Path.GetFullPath(System.IO.Path.Combine(root,(string)row["path"]));
                    if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;
                    saved[path]=new CatalogPath{Id=(string)row["id"],Label=(string)row["label"],Path=path};
                }
            }
            var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
#if ANDROID_PORT
            // Keep VRM files on disk, but do not offer an importer this build lacks.
            var files=Directory.GetFiles(root,"*",SearchOption.AllDirectories).Where(p=>System.IO.Path.GetExtension(p).Equals(".pmx",StringComparison.OrdinalIgnoreCase)).OrderBy(p=>p,StringComparer.OrdinalIgnoreCase).ToArray();
#else
            var files=Directory.GetFiles(root,"*",SearchOption.AllDirectories).Where(p=>Array.IndexOf(new[]{".pmx",".vrm"},System.IO.Path.GetExtension(p).ToLowerInvariant())>=0).OrderBy(p=>p,StringComparer.OrdinalIgnoreCase).ToArray();
#endif
            // Persisted IDs survive moving complete model directories into categories.
            foreach(string file in files)
            {
                var local=ModelLocalSettings.Read(file);object id,label;
                if(local!=null&&local.TryGetValue("id",out id))
                    saved[file]=new CatalogPath{Id=(string)id,Label=local.TryGetValue("label",out label)?(string)label:System.IO.Path.GetFileNameWithoutExtension(file),Path=file};
                CatalogPath row;if(saved.TryGetValue(file,out row)&&used.Add(row.Id))result.Add(row);
            }
            foreach(var group in files.Where(p=>!saved.ContainsKey(p)).GroupBy(p=>System.IO.Path.GetDirectoryName(p),StringComparer.OrdinalIgnoreCase))
            {
                var variants=group.ToList();int primary=variants.FindIndex(p=>System.IO.Path.GetFileName(p).Equals("model.pmx",StringComparison.OrdinalIgnoreCase)||System.IO.Path.GetFileName(p).Equals("model.vrm",StringComparison.OrdinalIgnoreCase));if(primary<0)primary=0;
                string folder=group.Key.Equals(root,StringComparison.OrdinalIgnoreCase)?null:System.IO.Path.GetFileName(group.Key);
                for(int i=0;i<variants.Count;i++)
                {
                    string stem=System.IO.Path.GetFileNameWithoutExtension(variants[i]);string id=folder==null?stem:i==primary?folder:folder+"/"+stem;
                    string original=id;int suffix=2;while(!used.Add(id))id=original+" ("+(suffix++)+")";
                    result.Add(new CatalogPath{Id=id,Label=folder==null?System.IO.Path.GetFileName(variants[i]):variants.Count>1?folder+" · "+stem:folder,Path=variants[i]});
                }
            }
            return result;
        }
    }
}
