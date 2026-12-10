using System;using System.Collections.Generic;using UnityEngine;using UnityEngine.Rendering;
namespace MikuPlayerReplacer
{
 internal static class CameraHairGeometry
 {
  private static float Segment(Vector3 p,Vector3 a,Vector3 b){Vector3 d=b-a;float t=d.sqrMagnitude>1e-15f?Mathf.Clamp01(Vector3.Dot(p-a,d)/d.sqrMagnitude):0;return (p-a-d*t).sqrMagnitude;}
  public static float DistanceSquared(Vector3 p,Vector3 a,Vector3 b,Vector3 c)
  {
   Vector3 ab=b-a,ac=c-a,ap=p-a;if(Vector3.Cross(ab,ac).sqrMagnitude<1e-16f)return Mathf.Min(Segment(p,a,b),Mathf.Min(Segment(p,a,c),Segment(p,b,c)));float d1=Vector3.Dot(ab,ap),d2=Vector3.Dot(ac,ap);if(d1<=0&&d2<=0)return ap.sqrMagnitude;
   Vector3 bp=p-b;float d3=Vector3.Dot(ab,bp),d4=Vector3.Dot(ac,bp);if(d3>=0&&d4<=d3)return bp.sqrMagnitude;
   float vc=d1*d4-d3*d2;if(vc<=0&&d1>=0&&d3<=0)return (p-(a+ab*(d1/(d1-d3)))).sqrMagnitude;
   Vector3 cp=p-c;float d5=Vector3.Dot(ab,cp),d6=Vector3.Dot(ac,cp);if(d6>=0&&d5<=d6)return cp.sqrMagnitude;
   float vb=d5*d2-d1*d6;if(vb<=0&&d2>=0&&d6<=0)return (p-(a+ac*(d2/(d2-d6)))).sqrMagnitude;
   float va=d3*d6-d5*d4;if(va<=0&&d4-d3>=0&&d5-d6>=0)return (p-(b+(c-b)*((d4-d3)/(d4-d3+d5-d6)))).sqrMagnitude;
   float sum=va+vb+vc;if(Mathf.Abs(sum)<1e-15f)return Mathf.Min(ap.sqrMagnitude,Mathf.Min(bp.sqrMagnitude,cp.sqrMagnitude));
   return (p-(a+ab*(vb/sum)+ac*(vc/sum))).sqrMagnitude;
  }
 }
 public sealed partial class MikuPlayerReplacerPlugin
 {
  private Mesh _cameraHairMesh,_cameraHeadMesh;private Vector3[] _cameraHairVertices,_cameraHairWorld;private BoneWeight[] _cameraHairWeights;private Matrix4x4[] _cameraHairBind,_cameraHairMatrices;
  private Transform[] _cameraHairBones;private int[][] _cameraHairBase,_cameraHeadBase;private bool[][] _cameraHairCandidates,_cameraHairHidden;private int[] _cameraHairHeadSlots,_cameraHairUsedVertices,_cameraHairUsedBones;
  private List<int>[] _cameraHairKept,_cameraHairShadow;private int _cameraHairHiddenCount;private float _cameraHairNextLog,_cameraHairNextUpdate;private Vector3 _cameraHairLastEye;
  private void RestoreCinematicHair()
  {
   if(_cameraHairMesh!=null&&_cameraHairBase!=null)for(int slot=0;slot<_cameraHairBase.Length;slot++)_cameraHairMesh.SetTriangles(_cameraHairBase[slot],slot,false);
   if(_cameraHeadMesh!=null&&_cameraHeadBase!=null)for(int slot=0;slot<_cameraHeadBase.Length;slot++)_cameraHeadMesh.SetTriangles(_cameraHeadBase[slot],slot,false);
   if(_waterDrops!=null)_waterDrops.InvalidateVisibility();
   if(_realtimeWater!=null)_realtimeWater.InvalidateVisibility();
   _cameraHairHiddenCount=0;_cameraHairMesh=_cameraHeadMesh=null;_cameraHairBase=_cameraHeadBase=null;_cameraHairVertices=_cameraHairWorld=null;_cameraHairBones=null;
  }
  private bool PrepareCinematicHair()
  {
   if(_hairRenderer==null||_headRenderer==null||_hairRenderer.sharedMesh==null)return false;
   var mesh=_hairRenderer.sharedMesh;if(_cameraHairMesh==mesh)return true;RestoreCinematicHair();
   var head=_headRenderer.sharedMesh;if(head==null||head.vertexCount!=mesh.vertexCount)return false;
   _cameraHairMesh=mesh;_cameraHeadMesh=head;_cameraHairVertices=mesh.vertices;_cameraHairWorld=new Vector3[mesh.vertexCount];_cameraHairWeights=mesh.boneWeights;_cameraHairBind=mesh.bindposes;_cameraHairBones=_hairRenderer.bones;_cameraHairMatrices=new Matrix4x4[_cameraHairBones.Length];
   int headIndex;if(_diagIndexByName==null||!_diagIndexByName.TryGetValue("head_rig",out headIndex)||headIndex>=_cameraHairBind.Length){RestoreCinematicHair();return false;}
   Vector3 center=_cameraHairBind[headIndex].inverse.MultiplyPoint3x4(Vector3.zero);var usedVertices=new HashSet<int>();var usedBones=new HashSet<int>();
   _cameraHairKept=new List<int>[mesh.subMeshCount];_cameraHairShadow=new List<int>[head.subMeshCount];
   _cameraHairBase=new int[mesh.subMeshCount][];_cameraHairCandidates=new bool[mesh.subMeshCount][];_cameraHairHidden=new bool[mesh.subMeshCount][];_cameraHairHeadSlots=new int[mesh.subMeshCount];_cameraHeadBase=new int[head.subMeshCount][];
   for(int i=0;i<head.subMeshCount;i++){_cameraHeadBase[i]=head.GetTriangles(i);_cameraHairShadow[i]=new List<int>(_cameraHeadBase[i].Length+1024);}
   var headMaterials=_headRenderer.sharedMaterials;var hairMaterials=_hairRenderer.sharedMaterials;
   for(int slot=0;slot<mesh.subMeshCount;slot++){
    var triangles=mesh.GetTriangles(slot);_cameraHairKept[slot]=new List<int>(triangles.Length);_cameraHairBase[slot]=triangles;_cameraHairCandidates[slot]=new bool[triangles.Length/3];_cameraHairHidden[slot]=new bool[triangles.Length/3];_cameraHairHeadSlots[slot]=-1;
    for(int h=0;h<headMaterials.Length;h++)if(headMaterials[h]==hairMaterials[slot]){_cameraHairHeadSlots[slot]=h;break;}
    for(int i=0;i<triangles.Length;i+=3){int a=triangles[i],b=triangles[i+1],c=triangles[i+2];bool candidate=(_cameraHairVertices[a]-center).sqrMagnitude<.32f*.32f||(_cameraHairVertices[b]-center).sqrMagnitude<.32f*.32f||(_cameraHairVertices[c]-center).sqrMagnitude<.32f*.32f;_cameraHairCandidates[slot][i/3]=candidate;if(candidate){usedVertices.Add(a);usedVertices.Add(b);usedVertices.Add(c);}}
   }
   _cameraHairUsedVertices=new int[usedVertices.Count];usedVertices.CopyTo(_cameraHairUsedVertices);
   foreach(int v in _cameraHairUsedVertices){var w=_cameraHairWeights[v];if(w.weight0>0)usedBones.Add(w.boneIndex0);if(w.weight1>0)usedBones.Add(w.boneIndex1);if(w.weight2>0)usedBones.Add(w.boneIndex2);if(w.weight3>0)usedBones.Add(w.boneIndex3);}
   _cameraHairUsedBones=new int[usedBones.Count];usedBones.CopyTo(_cameraHairUsedBones);return true;
  }
  private void UpdateCinematicHairClip(Camera camera,bool active)
  {
   if(!active||camera==null||_nativeBinding!=null){if(_cameraHairMesh!=null)RestoreCinematicHair();return;}
   long started=System.Diagnostics.Stopwatch.GetTimestamp();
   if(!PrepareCinematicHair())return;
   if(Time.unscaledTime<_cameraHairNextUpdate&&(camera.transform.position-_cameraHairLastEye).sqrMagnitude<.0625f)return;
   _cameraHairNextUpdate=Time.unscaledTime+1f/30f;_cameraHairLastEye=camera.transform.position;
   foreach(int b in _cameraHairUsedBones)if(b>=0&&b<_cameraHairBones.Length&&_cameraHairBones[b]!=null)_cameraHairMatrices[b]=_cameraHairBones[b].localToWorldMatrix*_cameraHairBind[b];
   foreach(int v in _cameraHairUsedVertices){var w=_cameraHairWeights[v];Vector3 p=_cameraHairVertices[v];_cameraHairWorld[v]=_cameraHairMatrices[w.boneIndex0].MultiplyPoint3x4(p)*w.weight0;if(w.weight1>0)_cameraHairWorld[v]+=_cameraHairMatrices[w.boneIndex1].MultiplyPoint3x4(p)*w.weight1;if(w.weight2>0)_cameraHairWorld[v]+=_cameraHairMatrices[w.boneIndex2].MultiplyPoint3x4(p)*w.weight2;if(w.weight3>0)_cameraHairWorld[v]+=_cameraHairMatrices[w.boneIndex3].MultiplyPoint3x4(p)*w.weight3;}
   Vector3 eye=camera.transform.position,near=eye+camera.transform.forward*camera.nearClipPlane;float radius=Mathf.Clamp(.04f+camera.nearClipPlane*Mathf.Tan(camera.fieldOfView*.5f*MmsMath.Deg2Rad)*Mathf.Sqrt(1+camera.aspect*camera.aspect),.09f,.22f),squared=radius*radius;bool changed=false;int hiddenCount=0;
   for(int slot=0;slot<_cameraHairBase.Length;slot++){var triangles=_cameraHairBase[slot];for(int i=0;i<triangles.Length;i+=3){bool hidden=false;if(_cameraHairCandidates[slot][i/3]){Vector3 a=_cameraHairWorld[triangles[i]],b=_cameraHairWorld[triangles[i+1]],c=_cameraHairWorld[triangles[i+2]];hidden=CameraHairGeometry.DistanceSquared(eye,a,b,c)<squared||CameraHairGeometry.DistanceSquared(near,a,b,c)<squared;}if(hidden)hiddenCount++;if(hidden!=_cameraHairHidden[slot][i/3]){changed=true;_cameraHairHidden[slot][i/3]=hidden;}}}
   _cameraHairHiddenCount=hiddenCount;if(hiddenCount>0)SetHeadHidden(true);if(!changed)return;
   var shadow=_cameraHairShadow;for(int h=0;h<shadow.Length;h++){shadow[h].Clear();shadow[h].AddRange(_cameraHeadBase[h]);}
   for(int slot=0;slot<_cameraHairBase.Length;slot++){var kept=_cameraHairKept[slot];kept.Clear();var triangles=_cameraHairBase[slot];int headSlot=_cameraHairHeadSlots[slot];for(int i=0;i<triangles.Length;i+=3){var target=_cameraHairHidden[slot][i/3]&&headSlot>=0?shadow[headSlot]:kept;target.Add(triangles[i]);target.Add(triangles[i+1]);target.Add(triangles[i+2]);}_cameraHairMesh.SetTriangles(kept.ToArray(),slot,false);}
   for(int h=0;h<shadow.Length;h++)_cameraHeadMesh.SetTriangles(shadow[h].ToArray(),h,false);
   if(_waterDrops!=null)_waterDrops.InvalidateVisibility();
   if(_realtimeWater!=null)_realtimeWater.InvalidateVisibility();
   if(_verbose.Value&&Time.unscaledTime>=_cameraHairNextLog){_cameraHairNextLog=Time.unscaledTime+1;Logger.LogInfo("Cinematic hair contact: hidden="+hiddenCount+" triangles, skin="+_cameraHairUsedVertices.Length+" vertices; cpu="+((System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency).ToString("F2")+"ms; shadows retained");}
  }
 }
}
