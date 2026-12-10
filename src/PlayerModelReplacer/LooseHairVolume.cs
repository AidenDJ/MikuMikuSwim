using System;
using System.Collections.Generic;
using UnityEngine;
// References (algorithms, independently implemented):
// XPBD: https://mmacklin.com/xpbd.pdf
// Shape matching: https://cgl.ethz.ch/Downloads/Publications/Papers/2005/Mue05/Mue05.pdf
// Proper rotation fit: https://animation.rwth-aachen.de/media/papers/2016-MIG-StableRotation.pdf
namespace MikuPlayerReplacer
{
    public sealed partial class MikuPlayerReplacerPlugin
    {
        private sealed class HairVolumeNode
        {
            public ClothChain Chain; public int Index; public Vector3 Rest;public readonly List<HairVolumeNode> Aliases=new List<HairVolumeNode>();
            public Vector3 Position { get { return Chain.Points[Index]; } }
        }
        private sealed class HairVolumeCluster
        {
            public int[] Nodes; public Vector3[] Rest; public Quaternion Rotation=Quaternion.identity;
        }
        private readonly List<HairVolumeNode> _hairVolumeNodes=new List<HairVolumeNode>();
        private readonly List<HairVolumeCluster> _hairVolumeClusters=new List<HairVolumeCluster>();
        private sealed class HairVolumeEdge {public int A,B;public float Rest,Lambda;}
        private readonly List<HairVolumeEdge> _hairVolumeEdges=new List<HairVolumeEdge>();
        private double _hairVolumeCpuMs;private Vector3[] _hairVolumeStart;
        private Vector3[] _hairVolumeShift; private int[] _hairVolumeCount;
        private Vector4[] _hairVolumeFrames;
        private void ResetLooseHairVolume()
        {
            if(_hairVolumeNodes!=null)_hairVolumeNodes.Clear();
            if(_hairVolumeClusters!=null)_hairVolumeClusters.Clear();if(_hairVolumeEdges!=null)_hairVolumeEdges.Clear();
            _hairVolumeCpuMs=0;_looseHairTime=0;_hasHairFlowRoot=false;_hairVolumeStart=null;_hairVolumeShift=null;_hairVolumeCount=null;_hairVolumeFrames=null;
        }
        private void BuildLooseHairVolume()
        {
            ResetLooseHairVolume();if(!_authoredLooseHair||_headBone==null)return;
            float scale=Mathf.Max(.1f,Mathf.Abs(_container.lossyScale.x));
            foreach(var chain in _clothChains)if(chain.Hair&&!chain.Light&&chain.HasAuthoredHairPhysics)
            {
                chain.VolumeFrame=new Quaternion[chain.Bones.Length];
                for(int i=0;i<chain.Points.Length;i++)_hairVolumeNodes.Add(new HairVolumeNode{Chain=chain,Index=i,Rest=chain.Points[i]});
            }
            // A branch endpoint and its continuation are the same physical
            // particle. Keeping a second fixed copy makes two constraints fight
            // and sends an impulse down the strand when the parent is posed.
            var shared=new List<HairVolumeNode>();
            foreach(var node in _hairVolumeNodes){int match=-1;for(int i=0;i<shared.Count;i++)if((node.Index==0||shared[i].Index==0)&&(shared[i].Rest-node.Rest).sqrMagnitude<1e-8f*scale*scale){match=i;break;}
                if(match<0)shared.Add(node);else{var old=shared[match];if(old.Index==0&&node.Index>0){node.Aliases.Add(old);node.Aliases.AddRange(old.Aliases);old.Aliases.Clear();shared[match]=node;}else old.Aliases.Add(node);}}
            _hairVolumeNodes.Clear();_hairVolumeNodes.AddRange(shared);
            // Local neighbourhoods retain the authored cross-section, including
            // front/back layering. They do not pin a whole hairstyle to the head.
            for(int seed=0;seed<_hairVolumeNodes.Count;seed+=2)
            {
                var node=_hairVolumeNodes[seed];var nearby=new List<KeyValuePair<int,float>>();
                for(int j=0;j<_hairVolumeNodes.Count;j++)
                {
                    var other=_hairVolumeNodes[j];if(other.Chain==node.Chain)continue;
                    Vector3 offset=other.Rest-node.Rest;
                    if(Mathf.Abs(Vector3.Dot(offset,_headBone.up))>.075f*scale||offset.sqrMagnitude>.18f*.18f*scale*scale)continue;
                    nearby.Add(new KeyValuePair<int,float>(j,offset.sqrMagnitude));
                }
                nearby.Sort((a,b)=>a.Value.CompareTo(b.Value));if(nearby.Count<2)continue;
                int count=Math.Min(4,nearby.Count)+1;var ids=new int[count];ids[0]=seed;
                Vector3 center=node.Rest;for(int k=1;k<count;k++){ids[k]=nearby[k-1].Key;center+=_hairVolumeNodes[ids[k]].Rest;}center/=count;
                var rest=new Vector3[count];for(int k=0;k<count;k++)rest[k]=_hairVolumeNodes[ids[k]].Rest-center;
                _hairVolumeClusters.Add(new HairVolumeCluster{Nodes=ids,Rest=rest});
            }
            var seen=new HashSet<long>();foreach(var cluster in _hairVolumeClusters)for(int k=1;k<cluster.Nodes.Length;k++){int a=cluster.Nodes[0],b=cluster.Nodes[k];long key=((long)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);if(seen.Add(key))_hairVolumeEdges.Add(new HairVolumeEdge{A=a,B=b,Rest=Vector3.Distance(_hairVolumeNodes[a].Rest,_hairVolumeNodes[b].Rest)});}
            _hairVolumeStart=new Vector3[_hairVolumeNodes.Count];_hairVolumeShift=new Vector3[_hairVolumeNodes.Count];_hairVolumeCount=new int[_hairVolumeNodes.Count];_hairVolumeFrames=new Vector4[_hairVolumeNodes.Count];
            Logger.LogInfo("Authored loose-hair local volume: nodes="+_hairVolumeNodes.Count+" clusters="+_hairVolumeClusters.Count);
        }
        private static readonly Vector3[] HairVolumeAxes={Vector3.right,Vector3.up,Vector3.forward};
        private static Quaternion FitHairVolumeRotation(HairVolumeCluster cluster,List<HairVolumeNode> nodes,Vector3 center)
        {
            Vector3 a=Vector3.zero,b=Vector3.zero,c=Vector3.zero;
            for(int k=0;k<cluster.Nodes.Length;k++){Vector3 p=nodes[cluster.Nodes[k]].Position-center,r=cluster.Rest[k];a+=p*r.x;b+=p*r.y;c+=p*r.z;}
            Quaternion rotation=cluster.Rotation;
            float initial=Vector3.Dot(rotation*Vector3.right,a)+Vector3.Dot(rotation*Vector3.up,b)+Vector3.Dot(rotation*Vector3.forward,c);
            Vector3 torque=Vector3.Cross(rotation*Vector3.right,a)+Vector3.Cross(rotation*Vector3.up,b)+Vector3.Cross(rotation*Vector3.forward,c);
            if(initial<0||torque.sqrMagnitude>initial*initial*.25f){
                Quaternion best=rotation;float score=initial;
                foreach(var axis in HairVolumeAxes){var trial=Quaternion.AngleAxis(180,axis)*rotation;float value=Vector3.Dot(trial*Vector3.right,a)+Vector3.Dot(trial*Vector3.up,b)+Vector3.Dot(trial*Vector3.forward,c);if(value>score){best=trial;score=value;}}
                if(Vector3.Cross(c,b).sqrMagnitude>1e-20f){var trial=Quaternion.LookRotation(c,b);float value=Vector3.Dot(trial*Vector3.right,a)+Vector3.Dot(trial*Vector3.up,b)+Vector3.Dot(trial*Vector3.forward,c);if(value>score)best=trial;}
                rotation=best;
            }
            // Proper-rotation polar fit. Reflections are never accepted, so the
            // cross-section cannot turn inside out when the character dives.
            for(int iteration=0;iteration<12;iteration++)
            {
                Vector3 x=rotation*Vector3.right,y=rotation*Vector3.up,z=rotation*Vector3.forward;
                Vector3 omega=(Vector3.Cross(x,a)+Vector3.Cross(y,b)+Vector3.Cross(z,c))/(Mathf.Abs(Vector3.Dot(x,a)+Vector3.Dot(y,b)+Vector3.Dot(z,c))+1e-9f);
                float angle=omega.magnitude;if(angle<1e-4f){
                    float fit=Vector3.Dot(x,a)+Vector3.Dot(y,b)+Vector3.Dot(z,c);
                    if(fit<0f){Quaternion best=rotation;foreach(var axis in HairVolumeAxes){Quaternion trial=Quaternion.AngleAxis(180f,axis)*rotation;float score=Vector3.Dot(trial*Vector3.right,a)+Vector3.Dot(trial*Vector3.up,b)+Vector3.Dot(trial*Vector3.forward,c);if(score>fit){best=trial;fit=score;}}if(Quaternion.Angle(best,rotation)>.1f){rotation=best;continue;}}
                    break;
                }
                rotation=Quaternion.AngleAxis(Mathf.Min(angle,.5f)*MmsMath.Rad2Deg,omega/angle)*rotation;
            }
            return MmsMath.NormalizeQuaternion(rotation);
        }
        private static void VolumeShift(HairVolumeNode node,Vector3 shift){node.Chain.Points[node.Index]+=shift;node.Chain.Prev[node.Index]+=shift;foreach(var alias in node.Aliases){Vector3 correction=node.Position-alias.Position;alias.Chain.Points[alias.Index]+=correction;alias.Chain.Prev[alias.Index]+=correction;}}
        private void StoreVolumeStart(){for(int i=0;i<_hairVolumeNodes.Count;i++)_hairVolumeStart[i]=_hairVolumeNodes[i].Position;}
        private void ProjectVolumeContacts(bool collision){if(!collision||_mmdHair==null)return;for(int id=0;id<_hairVolumeNodes.Count;id++){
            var node=_hairVolumeNodes[id];if(node.Index==0)continue;Vector3 shift=node.Position-_hairVolumeStart[id];if(shift.sqrMagnitude<1e-12f)continue;
            int bone=Math.Min(node.Index-1,node.Chain.Bones.Length-1);Vector3 accepted=_mmdHair.SafeDisplacement(node.Chain.Bones[bone],_hairVolumeStart[id]+ShellOffset(node.Chain,bone),shift);VolumeShift(node,accepted-shift);
        }}
        private void SolveLooseHairVolume(float dt,bool collision)
        {
            if(!_authoredLooseHair||_hairVolumeClusters==null||_hairVolumeClusters.Count==0)return;
            long clock=System.Diagnostics.Stopwatch.GetTimestamp();foreach(var node in _hairVolumeNodes)VolumeShift(node,Vector3.zero);for(int i=0;i<_hairVolumeNodes.Count;i++)_hairVolumeStart[i]=_hairVolumeNodes[i].Position;
            float stiffness=_hairStiffness!=null?Mathf.Max(0,_hairStiffness.Value):5;
            foreach(var edge in _hairVolumeEdges)edge.Lambda=0;
            float alpha=stiffness>0?1e-4f*5f/stiffness/(dt*dt):1e10f;
            for(int iteration=0;iteration<2;iteration++){
              StoreVolumeStart();foreach(var edge in _hairVolumeEdges){
                var a=_hairVolumeNodes[edge.A];var b=_hairVolumeNodes[edge.B];if(!_activeHairChains.Contains(a.Chain)||!_activeHairChains.Contains(b.Chain))continue;
                float wa=a.Index>0&&!a.Chain.ShortSleeping?1f:0f,wb=b.Index>0&&!b.Chain.ShortSleeping?1f:0f;if(wa+wb==0)continue;
                Vector3 axis=a.Position-b.Position;float length=axis.magnitude;if(length<1e-6f)continue;axis/=length;
                // XPBD compliant distance constraint; lambda accumulates only
                // within this step, with compliance scaled by the step squared.
                float delta=(-(length-edge.Rest)-alpha*edge.Lambda)/(wa+wb+alpha);
                Vector3 da=axis*(wa*delta),db=-axis*(wb*delta),acceptedA=da,acceptedB=db;
                edge.Lambda+=delta;VolumeShift(a,acceptedA);VolumeShift(b,acceptedB);
            }ProjectVolumeContacts(collision);}
            float blend=1f-Mathf.Exp(-8f*Mathf.Sqrt(stiffness)*dt);
            for(int pass=0;pass<1;pass++)
            {
                StoreVolumeStart();Array.Clear(_hairVolumeShift,0,_hairVolumeShift.Length);Array.Clear(_hairVolumeCount,0,_hairVolumeCount.Length);Array.Clear(_hairVolumeFrames,0,_hairVolumeFrames.Length);
                foreach(var cluster in _hairVolumeClusters)
                {
                    bool active=true;Vector3 center=Vector3.zero;
                    foreach(int id in cluster.Nodes){var node=_hairVolumeNodes[id];if(!_activeHairChains.Contains(node.Chain))active=false;center+=node.Position;}
                    if(!active)continue;center/=cluster.Nodes.Length;
                    cluster.Rotation=FitHairVolumeRotation(cluster,_hairVolumeNodes,center);var q=cluster.Rotation;
                    for(int k=0;k<cluster.Nodes.Length;k++)
                    {
                        int id=cluster.Nodes[k];var node=_hairVolumeNodes[id];
                        _hairVolumeShift[id]+=center+q*cluster.Rest[k]-node.Position;_hairVolumeCount[id]++;
                        var sum=_hairVolumeFrames[id];Vector4 value=new Vector4(q.x,q.y,q.z,q.w);if(Vector4.Dot(sum,value)<0)value=-value;_hairVolumeFrames[id]=sum+value;
                    }
                }
                for(int id=0;id<_hairVolumeNodes.Count;id++)
                {
                    int count=_hairVolumeCount[id];if(count==0)continue;var node=_hairVolumeNodes[id];var chain=node.Chain;int i=node.Index;
                    if(i<chain.Bones.Length){Vector4 q=_hairVolumeFrames[id];chain.VolumeFrame[i]=MmsMath.NormalizeQuaternion(new Quaternion(q.x,q.y,q.z,q.w));foreach(var alias in node.Aliases)if(alias.Index<alias.Chain.Bones.Length)alias.Chain.VolumeFrame[alias.Index]=chain.VolumeFrame[i];}
                    if(i==0||chain.ShortSleeping)continue;
                    Vector3 shift=_hairVolumeShift[id]*(blend/count);
                    // Constraint projection changes shape, not impact velocity.
                    VolumeShift(node,shift);
                }
                ProjectVolumeContacts(collision);
            }
            _hairVolumeCpuMs=(System.Diagnostics.Stopwatch.GetTimestamp()-clock)*1000.0/System.Diagnostics.Stopwatch.Frequency;
        }
    }
}
