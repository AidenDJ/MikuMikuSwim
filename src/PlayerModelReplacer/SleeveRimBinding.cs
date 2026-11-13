using System;
using System.Collections.Generic;
using UnityEngine;

namespace MikuPlayerReplacer
{
    internal static class SleeveRimBinding
    {
        // Rebind only the small wrist-plane band of a sleeve. The bell and its
        // outline remain authored geometry; no tightening or vertex moving.
        public static int Apply(MeshData mesh,IList<MaterialData> materials,Transform[] bones,
            Dictionary<string,int> index,Transform space)
        {
            if(mesh.Vertices==null || mesh.Weights==null || mesh.Indices==null)return 0;
            var candidate=new bool[mesh.Vertices.Length];
            for(int s=0;s<mesh.Indices.Length;s++)
            {
                int m=mesh.SubMeshMaterials[s];if(m<0||m>=materials.Count)continue;
                string label=(materials[m].Name??"").ToLowerInvariant();
                // Gloves can share the sleeve atlas; preserve their skinning.
                if(label.Contains("glove")||label.Contains("手套")||label.Contains("手袋"))continue;
                string name=(label+" "+(materials[m].Texture??"")).ToLowerInvariant();
                if(!name.Contains("sleeve")&&!name.Contains("袖")&&!name.Contains("xiuzi"))continue;
                foreach(int v in mesh.Indices[s])candidate[v]=true;
            }
            int changed=0;
            foreach(string side in new[]{"L","R"})
            {
                int elbow,hand;if(!index.TryGetValue("elbow_"+side,out elbow)||!index.TryGetValue("hand_"+side,out hand))continue;
                Vector3 wrist=bones[hand].position;Vector3 axis=wrist-bones[elbow].position;
                float length=axis.magnitude;if(length<.02f)continue;axis/=length;
                float band=Mathf.Clamp(length*.12f,.015f,.035f),radius=Mathf.Clamp(length*.5f,.045f,.13f);
                for(int v=0;v<candidate.Length;v++)
                {
                    if(!candidate[v])continue;
                    Vector3 delta=space.TransformPoint(mesh.Vertices[v])-wrist;
                    float along=Vector3.Dot(delta,axis);
                    if(Mathf.Abs(along)>band || (delta-axis*along).sqrMagnitude>radius*radius)continue;
                    float amount=1f-Mathf.Abs(along)/band;amount=amount*amount*(3f-2f*amount);
                    if(amount<.01f)continue;
                    mesh.Weights[v]=Blend(mesh.Weights[v],elbow,amount);changed++;
                }
            }
            return changed;
        }
        private static BoneWeight Blend(BoneWeight source,int target,float amount)
        {
            var weights=new Dictionary<int,float>();
            int[] indices={source.boneIndex0,source.boneIndex1,source.boneIndex2,source.boneIndex3};
            float[] values={source.weight0,source.weight1,source.weight2,source.weight3};
            for(int i=0;i<4;i++)if(values[i]>0)
            {float value;weights.TryGetValue(indices[i],out value);weights[indices[i]]=value+values[i]*(1-amount);}
            float existing;weights.TryGetValue(target,out existing);weights[target]=existing+amount;
            var sorted=new List<KeyValuePair<int,float>>(weights);sorted.Sort((a,b)=>b.Value.CompareTo(a.Value));
            float sum=0;for(int i=0;i<Math.Min(4,sorted.Count);i++)sum+=sorted[i].Value;
            var output=new BoneWeight();
            for(int i=0;i<Math.Min(4,sorted.Count);i++)
            {int bone=sorted[i].Key;float value=sorted[i].Value/sum;
                if(i==0){output.boneIndex0=bone;output.weight0=value;}
                if(i==1){output.boneIndex1=bone;output.weight1=value;}
                if(i==2){output.boneIndex2=bone;output.weight2=value;}
                if(i==3){output.boneIndex3=bone;output.weight3=value;}}
            return output;
        }
    }
}
