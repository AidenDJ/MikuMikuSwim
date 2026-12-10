using System;using System.IO;using System.Linq;using System.Reflection;using System.Collections;using System.Collections.Generic;using UnityEditor;using UnityEngine;
public static class InspectSecondaryModels {
 static BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 static object G(object o,string n){return o.GetType().GetField(n,F).GetValue(o);}
 public static void Run(){try{
 string root=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
 AppDomain.CurrentDomain.AssemblyResolve+=(s,a)=>{string f=new AssemblyName(a.Name).Name+".dll";foreach(string d in new[]{Path.Combine(root,"build"),"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"})if(File.Exists(Path.Combine(d,f)))return Assembly.LoadFile(Path.Combine(d,f));return null;};
 var asm=Assembly.LoadFile(Path.Combine(root,"build/MMS.Player.Audit.dll"));var reader=asm.GetType("MikuPlayerReplacer.PmxReader",true);var converter=asm.GetType("MikuPlayerReplacer.PmxConverter",true);
 foreach(string folder in new[]{"Nikke-Marian","Nikke-Anis"}){
 string path=Directory.GetFiles("G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models/胜利女神：妮姬/"+folder,"*.pmx")[0];object data=reader.GetMethod("Read").Invoke(null,new object[]{path});var kinds=(int[])converter.GetMethod("ClassifySecondaryMotion").Invoke(null,new[]{data});var bones=(IList)G(data,"Bones");var bodies=(IList)G(data,"RigidBodies");var joints=(IList)G(data,"Joints");var mats=(IList)G(data,"Materials");var indices=(int[])G(data,"Indices");var vb=(int[][])G(data,"VertexBones");var vw=(float[][])G(data,"VertexWeights");var support=new Dictionary<string,float>[bones.Count];for(int i=0;i<bones.Count;i++)support[i]=new Dictionary<string,float>();int offset=0;
 foreach(var mat in mats){string name=(string)G(mat,"Name");int count=(int)G(mat,"SurfaceCount");var used=new HashSet<int>();for(int k=offset;k<offset+count;k++)used.Add(indices[k]);offset+=count;foreach(int v in used)for(int k=0;k<4;k++){int b=vb[v][k];float w=vw[v][k];if(b>=0&&b<bones.Count&&w>.01f){float old;support[b].TryGetValue(name,out old);support[b][name]=old+w;}}}
 using(var output=new StreamWriter(Path.Combine(root,"build/secondary-"+folder+".txt"))){output.WriteLine(folder+" bones="+bones.Count+" bodies="+bodies.Count+" joints="+joints.Count);
 for(int i=0;i<bones.Count;i++){var b=bones[i];output.WriteLine("BONE "+i+" "+G(b,"Name")+" parent="+G(b,"Parent")+" kind="+kinds[i]+" pos="+G(b,"Position")+" mats="+string.Join(",",support[i].OrderByDescending(p=>p.Value).Take(4).Select(p=>p.Key+":"+p.Value.ToString("F1")).ToArray()));}
 for(int i=0;i<bodies.Count;i++){var b=bodies[i];output.WriteLine("BODY "+i+" "+G(b,"Name")+" bone="+G(b,"Bone")+" mode="+G(b,"Mode")+" mass="+G(b,"Mass")+" group="+G(b,"Group")+" mask="+G(b,"NonCollisionMask")+" size="+G(b,"Size"));}
 foreach(var j in joints)output.WriteLine("JOINT "+G(j,"Name")+" a="+G(j,"RigidA")+" b="+G(j,"RigidB")+" min="+G(j,"RotationMin")+" max="+G(j,"RotationMax"));}
 }
 Debug.Log("SECONDARY_DIAGNOSTICS_PASS");EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
