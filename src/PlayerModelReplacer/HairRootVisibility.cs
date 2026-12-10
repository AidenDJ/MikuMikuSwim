using System;
using UnityEngine;
namespace MikuPlayerReplacer
{
    internal static class HairRootVisibility
    {
        public static void Complete(ModelData data,MeshData mesh,LongHairPlan plan,bool[] claimed,int head,bool[] visible)
        {
            if(plan==null||claimed==null)return;
            var owners=(bool[])claimed.Clone();
            for(int b=0;b<claimed.Length;b++)if(claimed[b])
                for(int p=data.Bones[b].Parent,guard=0;p>=0&&p<owners.Length&&p!=head&&guard++<owners.Length;p=data.Bones[p].Parent)
                {
                    if(!PmxConverter.IsSecondaryHair(data.Bones[p]))
                    {
                        // PMX commonly marks the first tail body kinematic. It
                        // still belongs to the visible attachment, even though
                        // it must not enter the dynamic solver.
                        if(data.Bones[p].AuthoredBodyMode==0)owners[p]=true;
                        break;
                    }
                    owners[p]=true;
                }
            for(int v=0;v<visible.Length;v++)
            {
                if(plan.VertexGroup[v]>=0){visible[v]=true;continue;}
                var w=mesh.Weights[v];float amount=Weight(owners,w.boneIndex0,w.weight0)+Weight(owners,w.boneIndex1,w.weight1)+Weight(owners,w.boneIndex2,w.weight2)+Weight(owners,w.boneIndex3,w.weight3);
                if(amount>=.5f)visible[v]=true;
            }
            // The former all-three-vertices split discarded triangles at the
            // attachment edge even with a zero trim length. Include one seam
            // ring without flooding the neighbouring face/cap topology.
            var initial=(bool[])visible.Clone();
            foreach(var indices in mesh.Indices)for(int t=0;t+2<indices.Length;t+=3)
            {int a=indices[t],b=indices[t+1],c=indices[t+2];if((initial[a]?1:0)+(initial[b]?1:0)+(initial[c]?1:0)>=2)visible[a]=visible[b]=visible[c]=true;}
        }
        private static float Weight(bool[] owners,int bone,float weight){return bone>=0&&bone<owners.Length&&owners[bone]?weight:0;}
    }
}
