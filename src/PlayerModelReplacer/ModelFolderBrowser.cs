using System;using System.Collections.Generic;
namespace MikuPlayerReplacer {
 internal sealed class ModelFolderRow {public string Folder,Label;public int ModelIndex=-1;}
 internal static class ModelFolderBrowser {
  public static string Parent(string path){int slash=path.LastIndexOf('/');return slash<0?"":path.Substring(0,slash);}
  public static string ExistingFolder(IList<string> folders,string current){while(current.Length>0){foreach(string folder in folders)if(string.Equals(folder,current,StringComparison.OrdinalIgnoreCase)||folder.StartsWith(current+"/",StringComparison.OrdinalIgnoreCase))return current;current=Parent(current);}return "";}
  public static List<ModelFolderRow> Rows(IList<string> folders,string current){
   var result=new List<ModelFolderRow>();var children=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);string prefix=current.Length==0?"":current+"/";
   for(int i=0;i<folders.Count;i++){string folder=folders[i];if(string.Equals(folder,current,StringComparison.OrdinalIgnoreCase)){result.Add(new ModelFolderRow{ModelIndex=i});continue;}if(!folder.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;string rest=folder.Substring(prefix.Length);if(rest.Length==0)continue;int slash=rest.IndexOf('/');children.Add(slash<0?rest:rest.Substring(0,slash));}
   var rows=new List<ModelFolderRow>();if(current.Length>0)rows.Add(new ModelFolderRow{Folder=Parent(current),Label="‹  ..   Models/"+current});foreach(string child in children)rows.Add(new ModelFolderRow{Folder=prefix+child,Label="▶  "+child+"/"});rows.AddRange(result);return rows;
  }
 }
}
