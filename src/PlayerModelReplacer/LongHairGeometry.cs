using System;
using System.Collections.Generic;
using UnityEngine;

namespace MikuPlayerReplacer
{
    // Data-only grouping before the shared root-dense bundle solver.
    internal sealed class LongHairPlan
    {
        public int[] VertexGroup;
        public Vector3[] Roots;
        public int VertexCount;
    }
    internal static class LongHairGeometry
    {
        // Skin the mesh to the same joints that the solver actually poses.
        public static float ChainCoordinate(Vector3 point,Vector3[] joints)
        {
            float best=float.MaxValue,coordinate=0;
            for(int i=0;i+1<joints.Length;i++)
            {
                Vector3 delta=joints[i+1]-joints[i];float length=delta.sqrMagnitude;
                float t=length>1e-10f?Mathf.Clamp01(Vector3.Dot(point-joints[i],delta)/length):0;
                float distance=(point-joints[i]-delta*t).sqrMagnitude;
                if(distance<best){best=distance;coordinate=i+t;}
            }
            return coordinate;
        }
        public static float SliceCoordinate(float height,Vector3[] joints)
        {
            if(joints.Length<2||height>=joints[0].y)return 0;
            for(int i=0;i+1<joints.Length;i++)if(height>=joints[i+1].y){float span=joints[i].y-joints[i+1].y;return i+(span>1e-8f?Mathf.Clamp01((joints[i].y-height)/span):0);}
            return joints.Length-1;
        }
        // Rotate the complete rest frame into the simulated aim before using
        // its up vector. Projecting the unrotated head up onto the aim becomes
        // singular at a 90-degree head pitch and reverses the hair card's roll.
        public static Vector3 TransportUp(Vector3 from,Vector3 up,Vector3 to)
        {
            from.Normalize();to.Normalize();
            Vector3 axis=up-from*Vector3.Dot(up,from);
            if(axis.sqrMagnitude<1e-8f)axis=Vector3.Cross(from,Mathf.Abs(from.y)<.9f?Vector3.up:Vector3.right);
            axis.Normalize();
            if(Vector3.Dot(from,to)<-.9999f)return axis;
            Vector3 moved=Quaternion.FromToRotation(from,to)*axis;
            return (moved-to*Vector3.Dot(moved,to)).normalized;
        }
        public static bool IsHairMaterialName(string name)
        {
            string lower=(name ?? "").ToLowerInvariant();
            foreach(string key in new[]{"hair","髪","髮","发","ヘア","ウィッグ","ツインテ","ponytail"})
                if(lower.IndexOf(key,StringComparison.Ordinal)>=0) return true;
            return false;
        }
        public static bool[] HairMask(ModelData data,MeshData mesh,Func<int,bool> hairMaterial)
        {
            if(hairMaterial==null)hairMaterial=_=>false;
            bool[] hair=new bool[mesh.Vertices.Length];
            for(int s=0;s<mesh.Indices.Length;s++)
                if(hairMaterial(mesh.SubMeshMaterials[s]))
                    foreach(int v in mesh.Indices[s]) if(v>=0 && v<hair.Length) hair[v]=true;
            for(int v=0;v<hair.Length;v++)
            {
                BoneWeight w=mesh.Weights[v]; float amount=0f;
                amount+=HairWeight(data,w.boneIndex0,w.weight0); amount+=HairWeight(data,w.boneIndex1,w.weight1);
                amount+=HairWeight(data,w.boneIndex2,w.weight2); amount+=HairWeight(data,w.boneIndex3,w.weight3);
                if(amount>=.65f) hair[v]=true;
            }
            return hair;
        }
        private static float HairWeight(ModelData data,int bone,float weight)
        { return bone>=0 && bone<data.Bones.Count && PmxConverter.IsSecondaryHair(data.Bones[bone])?weight:0f; }
        // Two tied roots can be close enough for geometric union to merge
        // them. A real gap in the upper attachment row distinguishes them
        // from a continuous loose-hair curtain. Seed source-bone ownership in
        // that row, then carry it down the authored hierarchy to the tips.
        public static int SeparateAttachments(LongHairPlan plan,ModelData data,MeshData mesh)
        {
            if(plan.Roots.Length!=1)return 0;
            var upper=new List<int>();float top=float.MinValue,minX=float.MaxValue,maxX=float.MinValue;
            for(int v=0;v<plan.VertexGroup.Length;v++)if(plan.VertexGroup[v]>=0)top=Mathf.Max(top,mesh.Vertices[v].y);
            for(int v=0;v<plan.VertexGroup.Length;v++)if(plan.VertexGroup[v]>=0&&mesh.Vertices[v].y>top-.1f){upper.Add(v);minX=Mathf.Min(minX,mesh.Vertices[v].x);maxX=Mathf.Max(maxX,mesh.Vertices[v].x);}
            upper.Sort((a,b)=>mesh.Vertices[a].x.CompareTo(mesh.Vertices[b].x));float gap=0,cut=0;
            for(int i=15;i+15<upper.Count;i++){float d=mesh.Vertices[upper[i]].x-mesh.Vertices[upper[i-1]].x;if(d>gap){gap=d;cut=(mesh.Vertices[upper[i]].x+mesh.Vertices[upper[i-1]].x)*.5f;}}
            if(gap<.04f||gap<(maxX-minX)*.2f)return 0;
            int n=data.Bones.Count;var votes=new Dictionary<long,float>();Vector3[] roots=new Vector3[2];int[] hits=new int[2];
            foreach(int v in upper){int group=mesh.Vertices[v].x<cut?0:1;roots[group]+=mesh.Vertices[v];hits[group]++;var w=mesh.Weights[v];Vote(votes,n,w.boneIndex0,group,w.weight0);Vote(votes,n,w.boneIndex1,group,w.weight1);Vote(votes,n,w.boneIndex2,group,w.weight2);Vote(votes,n,w.boneIndex3,group,w.weight3);}
            if(hits[0]<15||hits[1]<15)return 0;for(int g=0;g<2;g++)roots[g]/=hits[g];int[] owner=new int[n];
            for(int bone=0;bone<n;bone++){owner[bone]=-1;if(!PmxConverter.IsSecondaryHair(data.Bones[bone]))continue;float left,right;votes.TryGetValue(((long)bone<<32),out left);votes.TryGetValue(((long)bone<<32)|1,out right);if(left>right*2)owner[bone]=0;else if(right>left*2)owner[bone]=1;}
            for(int v=0;v<plan.VertexGroup.Length;v++)if(plan.VertexGroup[v]>=0){var w=mesh.Weights[v];int group=-1;float best=0;Pick(data,owner,w.boneIndex0,w.weight0,ref group,ref best);Pick(data,owner,w.boneIndex1,w.weight1,ref group,ref best);Pick(data,owner,w.boneIndex2,w.weight2,ref group,ref best);Pick(data,owner,w.boneIndex3,w.weight3,ref group,ref best);plan.VertexGroup[v]=group>=0?group:mesh.Vertices[v].x<cut?0:1;}
            plan.Roots=roots;return 1;
        }
        // A UV/material island can be too short to seed a chain but still be
        // skinned to bones claimed by a long bundle. Give those remaining cards
        // the same owner before imported bones are skipped and weights replaced.
        public static int AttachRemainders(LongHairPlan plan,ModelData data,MeshData mesh,bool[] hair,Vector3 head)
        {
            var votes=new Dictionary<long,float>();int n=data.Bones.Count;
            for(int v=0;v<plan.VertexGroup.Length;v++)
            {
                int group=plan.VertexGroup[v];if(group<0)continue;var w=mesh.Weights[v];
                Vote(votes,n,w.boneIndex0,group,w.weight0);Vote(votes,n,w.boneIndex1,group,w.weight1);
                Vote(votes,n,w.boneIndex2,group,w.weight2);Vote(votes,n,w.boneIndex3,group,w.weight3);
            }
            int[] owner=new int[n];float[] best=new float[n];for(int b=0;b<n;b++)owner[b]=-1;
            foreach(var pair in votes){int bone=(int)(pair.Key>>32),group=(int)pair.Key;if(pair.Value>best[bone]&&PmxConverter.IsSecondaryHair(data.Bones[bone])){best[bone]=pair.Value;owner[bone]=group;}}
            int attached=0;Vector3 scalp=head+new Vector3(0,.07f,0);
            for(int v=0;v<plan.VertexGroup.Length;v++)
            {
                if(plan.VertexGroup[v]>=0||!hair[v])continue;Vector3 p=mesh.Vertices[v];
                var w=mesh.Weights[v];int group=-1;float weight=0;
                // A dynamic source bone can span the scalp cutoff as well as
                // the selected tail. It is skipped by the imported solver once
                // claimed, so leaving its upper vertices out freezes that strip.
                // Direct ownership is deliberate: ancestor ownership alone must
                // not turn the static cap or a neighbouring short lock into tail.
                PickDynamicOwner(data,owner,w.boneIndex0,w.weight0,ref group,ref weight);
                PickDynamicOwner(data,owner,w.boneIndex1,w.weight1,ref group,ref weight);
                PickDynamicOwner(data,owner,w.boneIndex2,w.weight2,ref group,ref weight);
                PickDynamicOwner(data,owner,w.boneIndex3,w.weight3,ref group,ref weight);
                if(group>=0){plan.VertexGroup[v]=group;attached++;continue;}
                if((p-scalp).sqrMagnitude<.14f*.14f&&p.y>head.y-.03f)continue;
                Pick(data,owner,w.boneIndex0,w.weight0,ref group,ref weight);Pick(data,owner,w.boneIndex1,w.weight1,ref group,ref weight);
                Pick(data,owner,w.boneIndex2,w.weight2,ref group,ref weight);Pick(data,owner,w.boneIndex3,w.weight3,ref group,ref weight);
                if(group<0||p.y>plan.Roots[group].y+.03f)continue;
                plan.VertexGroup[v]=group;attached++;
            }
            plan.VertexCount+=attached;return attached;
        }
        static void Vote(Dictionary<long,float> votes,int count,int bone,int group,float weight)
        {if(bone<0||bone>=count||weight<=0)return;long key=((long)bone<<32)|(uint)group;float old;votes.TryGetValue(key,out old);votes[key]=old+weight;}
        static void PickDynamicOwner(ModelData data,int[] owner,int bone,float weight,ref int group,ref float best)
        {
            if(bone<0||bone>=owner.Length||owner[bone]<0||weight<=best)return;
            var source=data.Bones[bone];
            if(source.AuthoredBodyMode<=0||!PmxConverter.IsSecondaryHair(source))return;
            group=owner[bone];best=weight;
        }
        static void Pick(ModelData data,int[] owner,int bone,float weight,ref int group,ref float best)
        {
            if(weight<=best)return;
            for(int guard=0;bone>=0&&bone<owner.Length&&guard<owner.Length;guard++,bone=data.Bones[bone].Parent)
            {if(owner[bone]>=0){group=owner[bone];best=weight;return;}}
        }
        private static int Root(int[] parent,int i)
        { while(parent[i]!=i) { parent[i]=parent[parent[i]]; i=parent[i]; } return i; }
        private static void Union(int[] parent,int a,int b)
        { a=Root(parent,a); b=Root(parent,b); if(a!=b) parent[b]=a; }
        public static LongHairPlan Build(MeshData mesh,bool[] hair,Vector3 head)
        {
            int count=mesh.Vertices.Length;
            if(hair==null || hair.Length!=count) throw new ArgumentException("Hair mask size");
            int[] parent=new int[count], groups=new int[count];
            for(int i=0;i<count;i++) { parent[i]=i; groups[i]=-1; }
            foreach(int[] triangles in mesh.Indices)
                for(int t=0;t+2<triangles.Length;t+=3)
                {
                    int a=triangles[t],b=triangles[t+1],c=triangles[t+2];
                    if(a<0 || b<0 || c<0 || a>=count || b>=count || c>=count || !hair[a] || !hair[b] || !hair[c]) continue;
                    Union(parent,a,b); Union(parent,a,c);
                }
            // MMD splits coincident vertices at UV/material/normal seams. They
            // still belong to one continuous strand, so join their topology
            // before deciding whether a piece is long enough to be simulated.
            var seams=new Dictionary<Vector3Int,int>();
            for(int v=0;v<count;v++)if(hair[v])
            {
                Vector3 p=mesh.Vertices[v];var key=new Vector3Int(Mathf.RoundToInt(p.x*10000f),Mathf.RoundToInt(p.y*10000f),Mathf.RoundToInt(p.z*10000f));int other;
                if(seams.TryGetValue(key,out other))Union(parent,v,other);else seams[key]=v;
            }
            Dictionary<int,List<int>> shells=new Dictionary<int,List<int>>();
            for(int i=0;i<count;i++) if(hair[i])
            {
                int key=Root(parent,i); List<int> vertices;
                if(!shells.TryGetValue(key,out vertices)) shells[key]=vertices=new List<int>();
                vertices.Add(i);
            }
            List<List<int>> pieces=new List<List<int>>(); List<Vector3> roots=new List<Vector3>();
            Vector3 scalp=head+new Vector3(0,.07f,0);
            foreach(List<int> vertices in shells.Values)
            {
                if(vertices.Count<30) continue;
                float minY=float.MaxValue,maxY=float.MinValue,minZ=float.MaxValue,maxZ=float.MinValue;
                foreach(int v in vertices)
                { Vector3 p=mesh.Vertices[v]; minY=Math.Min(minY,p.y); maxY=Math.Max(maxY,p.y); minZ=Math.Min(minZ,p.z); maxZ=Math.Max(maxZ,p.z); }
                if(minY>=head.y-.25f || maxY-minY<.2f || maxY-minY<=.45f && maxZ-minZ<=.35f) continue;
                List<int> selected=new List<int>(); float top=float.MinValue;
                foreach(int v in vertices)
                {
                    Vector3 p=mesh.Vertices[v];
                    // Hair caps connected to long back hair remain rigid at the skull.
                    if((p-scalp).sqrMagnitude<.14f*.14f && p.y>head.y-.03f) continue;
                    selected.Add(v); top=Math.Max(top,p.y);
                }
                if(selected.Count<30 || top-minY<.2f) continue;
                Vector3 root=Vector3.zero; int hits=0;
                foreach(int v in selected) if(mesh.Vertices[v].y>=top-.08f) { root+=mesh.Vertices[v]; hits++; }
                if(hits==0) continue;
                pieces.Add(selected); roots.Add(root/hits);
            }
            int[] bundles=new int[pieces.Count]; for(int i=0;i<bundles.Length;i++) bundles[i]=i;
            for(int i=0;i<roots.Count;i++) for(int j=0;j<i;j++)
                if((roots[i]-roots[j]).sqrMagnitude<.13f*.13f) Union(bundles,i,j);
            // A disconnected lower card can begin halfway down a tail. Attach it to
            // the nearby upper strip at that height instead of leaving it as its own
            // rootless bundle: a bundle whose root sits below the skull is not a
            // twintail, so it never gets a chain and hangs in mid air (YYB's inner
            // 右HB/左HB strips). Merging is geometric only - authored PMX parenting
            // and the mesh are untouched.
            for(int i=0;i<roots.Count;i++)
            {
                int nearest=-1; float best=.13f*.13f;
                for(int j=0;j<roots.Count;j++)
                {
                    if(roots[j].y<=roots[i].y+.13f) continue;
                    foreach(int v in pieces[j])
                    {
                        float distance=(mesh.Vertices[v]-roots[i]).sqrMagnitude;
                        if(distance<best) { best=distance; nearest=j; }
                    }
                }
                if(nearest>=0) Union(bundles,i,nearest);
            }
            Dictionary<int,float> anchorHeight=new Dictionary<int,float>();
            for(int i=0;i<roots.Count;i++)
            {
                int key=Root(bundles,i); float top;
                if(!anchorHeight.TryGetValue(key,out top) || roots[i].y>top) anchorHeight[key]=roots[i].y;
            }
            Dictionary<int,int> groupIds=new Dictionary<int,int>(); List<Vector3> centers=new List<Vector3>(); List<int> weights=new List<int>();
            for(int i=0;i<pieces.Count;i++)
            {
                int key=Root(bundles,i),group;
                if(!groupIds.TryGetValue(key,out group))
                { group=groupIds.Count; groupIds[key]=group; centers.Add(Vector3.zero); weights.Add(0); }
                // Lower islands contribute geometry, not a second root anchor: the
                // centre must stay at the top of the tail, otherwise the chain's
                // first joint ends up halfway down the hair.
                if(roots[i].y>=anchorHeight[key]-.08f)
                { centers[group]+=roots[i]*pieces[i].Count; weights[group]+=pieces[i].Count; }
                foreach(int v in pieces[i]) groups[v]=group;
            }
            for(int i=0;i<centers.Count;i++) if(weights[i]>0) centers[i]/=weights[i];
            int total=0; foreach(int group in groups) if(group>=0) total++;
            return new LongHairPlan { VertexGroup=groups, Roots=centers.ToArray(), VertexCount=total };
        }
    }
}
