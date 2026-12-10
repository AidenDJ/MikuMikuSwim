using System;using System.Collections.Generic;using UnityEngine;
namespace MikuPlayerReplacer {
 internal static class PmxUnboundHair {
  // PMX explicitly permits a rigid body with bone=-1. Such a body can still be
  // a joint-chain link; discarding it disconnects both of its neighbours.
  internal static MmdHairDefinition Expand(MmdHairDefinition source,ref Transform[] bones,Transform armature,List<Transform> owned){
   if(source.SourceBones==null)return source;int n=source.Bodies.Length;var links=new List<int>[n];for(int i=0;i<n;i++)links[i]=new List<int>();
   foreach(var j in source.Joints)if(j.Type==0&&j.RigidA>=0&&j.RigidB>=0&&j.RigidA<n&&j.RigidB<n){links[j.RigidA].Add(j.RigidB);links[j.RigidB].Add(j.RigidA);}
   var seeds=new List<int>();for(int i=0;i<n;i++){var b=source.Bodies[i];if(b.Mode>0&&b.Bone>=0&&b.Bone<source.Hair.Length&&b.Bone<source.BoneMap.Length&&source.BoneMap[b.Bone]>=0&&source.BoneMap[b.Bone]<bones.Length&&source.Hair[b.Bone])seeds.Add(i);}
   Func<int,int> depth=i=>{int k=0,b=source.Bodies[i].Bone;while(b>=0&&b<source.SourceBones.Length&&k<source.SourceBones.Length){k++;b=source.SourceBones[b].Parent;}return k;};seeds.Sort((a,b)=>depth(a)!=depth(b)?depth(a).CompareTo(depth(b)):a.CompareTo(b));
   var queue=new Queue<int>(seeds);var upstream=new int[n];for(int i=0;i<n;i++)upstream[i]=-1;var unbound=new List<int>();
   while(queue.Count>0){int from=queue.Dequeue();foreach(int to in links[from]){var b=source.Bodies[to];if(b.Mode<=0||b.Bone>=0||upstream[to]>=0)continue;upstream[to]=from;unbound.Add(to);queue.Enqueue(to);}}
   if(unbound.Count==0)return source;
   int old=source.SourceBones.Length,total=old+unbound.Count;var metadata=new PmxBone[total];Array.Copy(source.SourceBones,metadata,old);var map=new int[total];Array.Copy(source.BoneMap,map,source.BoneMap.Length);var hair=new bool[total];Array.Copy(source.Hair,hair,source.Hair.Length);var fixedRoots=new bool[total];Array.Copy(source.Fixed,fixedRoots,source.Fixed.Length);var parents=new int[total];for(int i=0;i<old;i++)parents[i]=source.PhysicsParents!=null&&i<source.PhysicsParents.Length&&source.PhysicsParents[i]>=0?source.PhysicsParents[i]:metadata[i].Parent;
   var bodyData=(PmxRigidBody[])source.Bodies.Clone();var rig=new List<Transform>(bones);var synthetic=new Dictionary<int,int>();
   foreach(int index in unbound){var b=source.Bodies[index];int bone=old+synthetic.Count,previous=upstream[index];int parent=synthetic.ContainsKey(previous)?synthetic[previous]:source.Bodies[previous].Bone;synthetic[index]=bone;
    metadata[bone]=new PmxBone{Name="MMS_UnboundPhysics_"+index,Parent=parent,Position=b.Position};parents[bone]=parent;hair[bone]=true;map[bone]=rig.Count;
    var proxy=new GameObject(metadata[bone].Name).transform;proxy.gameObject.hideFlags=HideFlags.DontSave;proxy.SetParent(parent>=0&&parent<map.Length&&map[parent]>=0&&map[parent]<rig.Count?rig[map[parent]]:armature,false);proxy.position=armature.TransformPoint(new Vector3(-b.Position.x,b.Position.y,-b.Position.z)*.08f);proxy.rotation=armature.rotation;rig.Add(proxy);owned.Add(proxy);
    bodyData[index]=new PmxRigidBody{Name=b.Name,EnglishName=b.EnglishName,Bone=bone,Mode=b.Mode,Group=b.Group,NonCollisionMask=b.NonCollisionMask,Shape=b.Shape,Size=b.Size,Position=b.Position,Rotation=b.Rotation,Mass=b.Mass,MoveDamping=b.MoveDamping,RotationDamping=b.RotationDamping,Bounce=b.Bounce,Friction=b.Friction,HasJoint=b.HasJoint};
    // Preserve the physical parent path through the synthetic link, without
    // changing the model's authored transform hierarchy or skinning weights.
    foreach(int child in links[index]){int raw=source.Bodies[child].Bone;if(raw>=0&&raw<old&&parents[raw]==parent)parents[raw]=bone;}
   }
   bones=rig.ToArray();Debug.Log("MMS_UNBOUND_HAIR_DRIVERS count="+unbound.Count+" authorJoints=retained originalSkin=unchanged");
   return new MmdHairDefinition(bodyData,source.Joints,map,hair,fixedRoots){SourceBones=metadata,PhysicsParents=parents};
  }
 }
}
