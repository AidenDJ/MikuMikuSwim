using System;
using System.Collections.Generic;
using UnityEngine;
namespace MikuPlayerReplacer {
 internal sealed class PmxHairStrands {
  public readonly bool[] Hair,AuthoredFlexibleRig;public readonly int[] Parent,Root;public readonly float[] Arc,Length;
  public PmxHairStrands(MmdHairDefinition data){
   Hair=(bool[])data.Hair.Clone();int n=data.Bodies.Length;Parent=new int[n];Root=new int[n];Arc=new float[n];Length=new float[n];for(int i=0;i<n;i++)Parent[i]=-1;
   bool changed;do{changed=false;foreach(var j in data.Joints){if(j.Type!=0||!Valid(j.RigidA,n)||!Valid(j.RigidB,n)||(j.MoveMax-j.MoveMin).sqrMagnitude+(j.RotationMax-j.RotationMin).sqrMagnitude>1e-10f)continue;var a=data.Bodies[j.RigidA];var b=data.Bodies[j.RigidB];if(a.Mode==0||b.Mode==0||!Valid(a.Bone,Hair.Length)||!Valid(b.Bone,Hair.Length))continue;
    if(Hair[a.Bone]&&!Hair[b.Bone]&&(data.SourceBones==null||!PmxConverter.IsHumanoidBone(data.SourceBones[b.Bone]))){Hair[b.Bone]=true;changed=true;}
    if(Hair[b.Bone]&&!Hair[a.Bone]&&(data.SourceBones==null||!PmxConverter.IsHumanoidBone(data.SourceBones[a.Bone]))){Hair[a.Bone]=true;changed=true;}
   }}while(changed);
   if(data.SourceBones!=null)foreach(var j in data.Joints){if(j.Type!=0||!Valid(j.RigidA,n)||!Valid(j.RigidB,n)||!Dynamic(data,j.RigidA)||!Dynamic(data,j.RigidB))continue;int a=j.RigidA,b=j.RigidB;if(Ancestor(data,a,b))OfferParent(data,a,b);else if(Ancestor(data,b,a))OfferParent(data,b,a);}
   // Mark driver-connected regions so generated follower compliance and
   // horizontal-swim adaptation can preserve the authored sculpted clumps.
   AuthoredFlexibleRig=new bool[n];var groups=new int[n];for(int i=0;i<n;i++)groups[i]=i;
   foreach(var j in data.Joints)if(j.Type==0&&Valid(j.RigidA,n)&&Valid(j.RigidB,n)&&Dynamic(data,j.RigidA)&&Dynamic(data,j.RigidB)){int a=Group(groups,j.RigidA),b=Group(groups,j.RigidB);if(a!=b)groups[b]=a;}
   foreach(var j in data.Joints)if(j.Type==0&&Valid(j.RigidA,n)&&Valid(j.RigidB,n)&&Dynamic(data,j.RigidA)&&Dynamic(data,j.RigidB)&&(Ancestor(data,j.RigidA,j.RigidB)||Ancestor(data,j.RigidB,j.RigidA))){Vector3 span=j.RotationMax-j.RotationMin;if(Mathf.Abs(span.x)>1e-5f||Mathf.Abs(span.z)>1e-5f)AuthoredFlexibleRig[Group(groups,j.RigidA)]=true;}
   for(int i=0;i<n;i++)AuthoredFlexibleRig[i]=AuthoredFlexibleRig[Group(groups,i)];
   var done=new bool[n];for(int i=0;i<n;i++)Resolve(data,i,done);
   var children=new List<int>[n];var ends=new float[n];
   for(int i=0;i<n;i++){if(Parent[i]>=0){if(children[Parent[i]]==null)children[Parent[i]]=new List<int>();children[Parent[i]].Add(i);}if(!Dynamic(data,i))continue;var body=data.Bodies[i];float tail=body.Size.y*.08f;if(data.SourceBones!=null&&Valid(body.Bone,data.SourceBones.Length)){var bone=data.SourceBones[body.Bone];tail=bone.Tail.magnitude*.08f;if(Valid(bone.TailBone,data.SourceBones.Length))tail=(data.SourceBones[bone.TailBone].Position-bone.Position).magnitude*.08f;}ends[i]=Arc[i]+Mathf.Max(.003f,Mathf.Min(tail,body.Size.magnitude*.16f));}
   var reached=new bool[n];for(int i=0;i<n;i++)Reach(i,children,ends,reached);
   var main=new int[n];for(int i=0;i<n;i++){main[i]=-1;if(children[i]!=null)foreach(int child in children[i])if(main[i]<0||ends[child]>ends[main[i]])main[i]=child;}
   var starts=new float[n];var started=new bool[n];for(int i=0;i<n;i++){Start(i,main,starts,started);Length[i]=Mathf.Max(.003f,ends[i]-starts[i]);}

  }
  public bool SparseRoot(MmdHairDefinition data,int i){var body=data.Bodies[i];return Dynamic(data,i)&&Parent[i]<0&&body.Mode==2&&body.Shape==2&&body.Size.y*.08f>.12f&&Length[i]>.35f;}
  public Vector3 BonePoint(MmdHairDefinition data,int i){var p=Position(data,i);return new Vector3(-p.x,p.y,-p.z)*.08f;}
  public Vector3 Direction(MmdHairDefinition data,int i){for(int k=0;k<Parent.Length;k++)if(Parent[k]==i){var v=BonePoint(data,k)-BonePoint(data,i);if(v.sqrMagnitude>1e-8f)return v.normalized;}return Vector3.down;}
  static float Reach(int i,List<int>[] children,float[] ends,bool[] done){if(done[i])return ends[i];done[i]=true;if(children[i]!=null)foreach(int child in children[i])ends[i]=Mathf.Max(ends[i],Reach(child,children,ends,done));return ends[i];}
  void Start(int i,int[] main,float[] starts,bool[] done){if(done[i])return;done[i]=true;int p=Parent[i];if(p<0)return;Start(p,main,starts,done);starts[i]=main[p]==i?starts[p]:Arc[p];}
  static int Group(int[] groups,int i){while(groups[i]!=i){groups[i]=groups[groups[i]];i=groups[i];}return i;}
  static bool Valid(int i,int n){return i>=0&&i<n;}
  public bool Dynamic(MmdHairDefinition d,int i){var b=d.Bodies[i];return b.Mode>0&&Valid(b.Bone,Hair.Length)&&Hair[b.Bone];}
  bool Ancestor(MmdHairDefinition d,int a,int b){int root=d.Bodies[a].Bone,index=d.Bodies[b].Bone;for(int k=0;Valid(index,d.SourceBones.Length)&&k<d.SourceBones.Length;k++){index=d.PhysicsParents!=null&&index<d.PhysicsParents.Length&&d.PhysicsParents[index]>=0?d.PhysicsParents[index]:d.SourceBones[index].Parent;if(index==root)return root!=d.Bodies[b].Bone;}return false;}
  void OfferParent(MmdHairDefinition d,int a,int b){if(Parent[b]<0||Ancestor(d,Parent[b],a))Parent[b]=a;}
  Vector3 Position(MmdHairDefinition d,int i){var b=d.Bodies[i];return d.SourceBones!=null&&Valid(b.Bone,d.SourceBones.Length)?d.SourceBones[b.Bone].Position:b.Position;}
  void Resolve(MmdHairDefinition d,int i,bool[] done){if(done[i])return;done[i]=true;int p=Parent[i];if(p<0){Root[i]=i;return;}Resolve(d,p,done);Root[i]=Root[p];Arc[i]=Arc[p]+Vector3.Distance(Position(d,p),Position(d,i))*.08f;}
 }
}
