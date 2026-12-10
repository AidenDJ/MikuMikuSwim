using System;using System.IO;using System.Linq;using System.Collections;using System.Reflection;using UnityEngine;using UnityEditor;
public static class ValidateUniversalHairGeometry{
public static void Run(){try{
string workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
var asm=Assembly.LoadFile(Path.Combine(workspace,"build/adaptive-ik/PlayerModelReplacer.dll"));var reader=asm.GetType("MikuPlayerReplacer.PmxReader");var converter=asm.GetType("MikuPlayerReplacer.PmxConverter");var geometry=asm.GetType("MikuPlayerReplacer.LongHairGeometry");
string catalog="G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models";int checkedModels=0;
foreach(string folder in Directory.GetDirectories(catalog,"*",SearchOption.AllDirectories)){
string name=Path.GetFileName(folder);if(!(name=="YYB Miku"||name=="Nikke-Rapi"||name=="琳奈_泳装"||name.StartsWith("春田原皮_")||name.StartsWith("YYB racing miku")))continue;
string path=Directory.GetFiles(folder,"*.pmx",SearchOption.AllDirectories).First();var source=reader.GetMethod("Read").Invoke(null,new object[]{path});var data=converter.GetMethod("Convert").Invoke(null,new object[]{source,name});
var metadata=(IList)data.GetType().GetField("Bones").GetValue(data);var root=new GameObject("geometry test");var bones=new Transform[metadata.Count];
for(int i=0;i<bones.Length;i++)bones[i]=new GameObject("bone").transform;
for(int i=0;i<bones.Length;i++){var b=metadata[i];int parent=(int)b.GetType().GetField("Parent").GetValue(b);bones[i].SetParent(parent>=0?bones[parent]:root.transform,false);bones[i].localPosition=(Vector3)b.GetType().GetField("LocalPos").GetValue(b);bones[i].localRotation=(Quaternion)b.GetType().GetField("LocalRot").GetValue(b);}
Vector3 head=Vector3.zero;for(int i=0;i<bones.Length;i++)if((string)metadata[i].GetType().GetField("Name").GetValue(metadata[i])=="head_rig")head=bones[i].position;
var mesh=((IList)data.GetType().GetField("Meshes").GetValue(data)).Cast<object>().First(m=>(int)m.GetType().GetField("Role").GetValue(m)==1);
var mask=(bool[])geometry.GetMethod("HairMask").Invoke(null,new object[]{data,mesh,null});var plan=geometry.GetMethod("Build").Invoke(null,new object[]{mesh,mask,head});
geometry.GetMethod("SeparateAttachments").Invoke(null,new object[]{plan,data,mesh});
var originalGroups=(int[])((int[])plan.GetType().GetField("VertexGroup").GetValue(plan)).Clone();
var originalRoots=(Vector3[])((Vector3[])plan.GetType().GetField("Roots").GetValue(plan)).Clone();
var originalWeights=(BoneWeight[])mesh.GetType().GetField("Weights").GetValue(mesh);
var claimedDynamic=new System.Collections.Generic.HashSet<int>();
for(int v=0;v<originalGroups.Length;v++)if(originalGroups[v]>=0){var w=originalWeights[v];int[] ids={w.boneIndex0,w.boneIndex1,w.boneIndex2,w.boneIndex3};float[] amounts={w.weight0,w.weight1,w.weight2,w.weight3};for(int k=0;k<4;k++)if(amounts[k]>.001f&&(int)metadata[ids[k]].GetType().GetField("AuthoredBodyMode").GetValue(metadata[ids[k]])>0)claimedDynamic.Add(ids[k]);}
int joined=(int)geometry.GetMethod("AttachRemainders").Invoke(null,new object[]{plan,data,mesh,mask,head});
var finalGroups=(int[])plan.GetType().GetField("VertexGroup").GetValue(plan);
int recoveredDynamic=0;
for(int v=0;v<originalGroups.Length;v++)if(mask[v]&&originalGroups[v]<0&&claimedDynamic.Contains(originalWeights[v].boneIndex0)){
if(finalGroups[v]<0)throw new Exception("Claimed dynamic root strip left static: "+name+" vertex="+v);
recoveredDynamic++;
}
Debug.Log("DYNAMIC_ROOT_COVERAGE_PASS model="+name+" recovered="+recoveredDynamic);
for(int v=0;v<originalGroups.Length;v++)if(originalGroups[v]>=0&&originalGroups[v]!=finalGroups[v])throw new Exception("Existing ownership changed");
var finalRoots=(Vector3[])plan.GetType().GetField("Roots").GetValue(plan);if(!originalRoots.SequenceEqual(finalRoots))throw new Exception("Existing root moved");
Debug.Log("REMAINDER_ATTACHMENT_PASS model="+name+" joined="+joined);
var roots=(Vector3[])plan.GetType().GetField("Roots").GetValue(plan);var groups=(int[])plan.GetType().GetField("VertexGroup").GetValue(plan);int count=(int)plan.GetType().GetField("VertexCount").GetValue(plan);
if(name=="YYB Miku"&&roots.Length!=2)throw new Exception("Stable twintails split into extra chains");
if(roots.Length<1||roots.Length>16||count<30)throw new Exception("No usable geometric chains: "+name);
if(groups.Count(g=>g>=0)!=count||groups.Any(g=>g>=roots.Length))throw new Exception("Invalid ownership: "+name);
var vertices=(Vector3[])mesh.GetType().GetField("Vertices").GetValue(mesh);var seamOwners=new System.Collections.Generic.Dictionary<Vector3Int,int>();int seamChecks=0;
for(int v=0;v<vertices.Length;v++)if(mask[v]){
Vector3 pos=vertices[v];var key=new Vector3Int(Mathf.RoundToInt(pos.x*10000f),Mathf.RoundToInt(pos.y*10000f),Mathf.RoundToInt(pos.z*10000f));int owner;
if(seamOwners.TryGetValue(key,out owner)){if(owner!=groups[v])throw new Exception("Coincident hair seam has different chain owners: "+name);seamChecks++;}else seamOwners[key]=groups[v];}
Debug.Log("HAIR_SEAM_OWNERSHIP_PASS model="+name+" pairs="+seamChecks);

float upperEdge=0;int longEdges=0;var triangles=(int[][])mesh.GetType().GetField("Indices").GetValue(mesh);
foreach(var list in triangles)for(int t=0;t+2<list.Length;t+=3)for(int e=0;e<3;e++){int a=list[t+e],b=list[t+(e+1)%3];if(groups[a]<0||groups[a]!=groups[b])continue;float top=roots[groups[a]].y;if(Mathf.Max(vertices[a].y,vertices[b].y)<top-.3f)continue;float length=Vector3.Distance(vertices[a],vertices[b]);upperEdge=Mathf.Max(upperEdge,length);if(length>.12f)longEdges++;}
if(roots.Length==1){float top=float.MinValue;for(int v=0;v<vertices.Length;v++)if(groups[v]>=0)top=Mathf.Max(top,vertices[v].y);var xs=new System.Collections.Generic.List<float>();for(int v=0;v<vertices.Length;v++)if(groups[v]>=0&&vertices[v].y>top-.1f)xs.Add(vertices[v].x);xs.Sort();float gap=0,cut=0;for(int j=15;j+15<xs.Count;j++){float d=xs[j]-xs[j-1];if(d>gap){gap=d;cut=(xs[j]+xs[j-1])*.5f;}}Debug.Log("HAIR_ATTACHMENT_GAP model="+name+" gap="+gap+" cut="+cut+" upper="+xs.Count);}
Debug.Log("HAIR_UPPER_GEOMETRY model="+name+" maxEdge="+upperEdge+" longEdges="+longEdges);

Debug.Log("UNIVERSAL_GEOMETRIC_PASS model="+name+" chains="+roots.Length+" vertices="+count);checkedModels++;UnityEngine.Object.DestroyImmediate(root);
}
if(checkedModels<5)throw new Exception("Missing reported regression models");
Debug.Log("UNIVERSAL_GEOMETRIC_ALL_PASS models="+checkedModels);EditorApplication.Exit(0);
}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}}
