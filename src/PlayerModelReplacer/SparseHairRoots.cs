using System;
using System.Collections.Generic;
using UnityEngine;
namespace MikuPlayerReplacer {
 public sealed partial class MikuPlayerReplacerPlugin {
  private ModelData _sparseWeightData;private readonly Dictionary<MeshData,BoneWeight[]> _sparseOriginalWeights=new Dictionary<MeshData,BoneWeight[]>();
  private void PrepareSparseHairWeights(){
   if(_data==null||_data.MmdHair==null)return;if(!ReferenceEquals(_sparseWeightData,_data)){_sparseWeightData=_data;_sparseOriginalWeights.Clear();}
   foreach(var pair in _sparseOriginalWeights)pair.Key.Weights=(BoneWeight[])pair.Value.Clone();
   int head=_data.Bones.FindIndex(b=>b.Name=="head_rig");if(head<0)return;var d=_data.MmdHair;var profile=new PmxHairStrands(d);float protection=HairProtectionFor(_currentModelId);var sparse=new Dictionary<int,int>();for(int i=0;i<d.Bodies.Length;i++)if(profile.SparseRoot(d,i)&&protection<d.Bodies[i].Size.y*.08f*.95f)sparse[d.BoneMap[d.Bodies[i].Bone]]=i;
   if(sparse.Count==0)return;
   foreach(var md in _data.Meshes){BoneWeight[] original;if(!_sparseOriginalWeights.TryGetValue(md,out original))_sparseOriginalWeights[md]=original=(BoneWeight[])md.Weights.Clone();var weights=(BoneWeight[])original.Clone();
    for(int v=0;v<weights.Length;v++){var old=original[v];int[] ids={old.boneIndex0,old.boneIndex1,old.boneIndex2,old.boneIndex3};float[] ws={old.weight0,old.weight1,old.weight2,old.weight3};float added=0;bool changed=false;for(int k=0;k<4;k++){int body;if(ws[k]<=0||!sparse.TryGetValue(ids[k],out body))continue;float along=Vector3.Dot(md.Vertices[v]-profile.BonePoint(d,body),profile.Direction(d,body));float blend=Mathf.SmoothStep(0,1,Mathf.Clamp01((along-protection)/Mathf.Max(.01f,d.Bodies[body].Size.y*.08f-protection)));added+=ws[k]*(1-blend);ws[k]*=blend;changed=true;}if(!changed||added<=0)continue;int existing=Array.IndexOf(ids,head);if(existing>=0)ws[existing]+=added;else{int empty=0;for(int k=1;k<4;k++)if(ws[k]<ws[empty])empty=k;ids[empty]=head;ws[empty]=added;}float sum=ws[0]+ws[1]+ws[2]+ws[3];weights[v]=MmsBoneWeight.Create(ids[0],ids[1],ids[2],ids[3],ws[0]/sum,ws[1]/sum,ws[2]/sum,ws[3]/sum);}
    md.Weights=weights;
   }
   Logger.LogInfo("Sparse authored hair roots: "+sparse.Count+"; scalp blend length="+protection.ToString("F4")+"m");
  }
  private void RefreshSparseHairWeights(){PrepareSparseHairWeights();if(_data==null)return;foreach(var md in _data.Meshes){var renderer=md.Role==MeshData.RoleHead?_headRenderer:_bodyRenderer;if(renderer!=null&&renderer.sharedMesh!=null&&renderer.sharedMesh.vertexCount==md.Weights.Length)renderer.sharedMesh.boneWeights=md.Weights;if(md.Role==MeshData.RoleHead&&_hairRenderer!=null&&_hairRenderer.sharedMesh.vertexCount==md.Weights.Length)_hairRenderer.sharedMesh.boneWeights=md.Weights;}}
 }
}
