using System;using System.Collections.Generic;using UnityEngine;
namespace MikuPlayerReplacer
{
    // Geometry-only work: the worker never reads a Renderer, Material or Texture.
    internal static class EmissionSurface
    {
        internal sealed class Patch {public int Slot,Bone;public float Area;public Vector3 Position,Normal;public Color Color;}
        private struct SurfacePoint {public Vector3 Position,Normal;}
        private sealed class Group {public int Bone;public float Area;public Vector3 Center;public Color Color;public readonly List<SurfacePoint> Points=new List<SurfacePoint>();}
        public static float Range(float area){return Mathf.Clamp(40f*Mathf.Sqrt(Mathf.Max(0f,area)),.2f,8f);}
        public static float Intensity(float radiance,float area){float emitting=Mathf.Max(0f,area);return Mathf.Max(0f,radiance)*emitting/(emitting+.01f);}
        public static List<Patch> Measure(Vector3[] vertices,Vector3[] normals,Vector2[] uv,BoneWeight[] weights,int[][] slots,Color[][] samples,Matrix4x4 world)
        {
            var result=new List<Patch>();
            for(int slot=0;slot<slots.Length;slot++)
            {
                var indices=slots[slot];if(indices==null)continue;var groups=new Dictionary<long,Group>();
                for(int k=0;k+2<indices.Length;k+=3)
                {
                    int a=indices[k],b=indices[k+1],c=indices[k+2];
                    Vector3 ab=vertices[b]-vertices[a],ac=vertices[c]-vertices[a];
                    float area=Vector3.Cross(world.MultiplyVector(ab),world.MultiplyVector(ac)).magnitude*.5f;if(area<1e-12f)continue;
                    Vector2 ua=uv!=null&&uv.Length>a?uv[a]:Vector2.zero,ub=uv!=null&&uv.Length>b?uv[b]:Vector2.zero,uc=uv!=null&&uv.Length>c?uv[c]:Vector2.zero;
                    int hits=0;Color color=Color.clear;Vector3 luminousCenter=Vector3.zero;
                    foreach(Vector3 sampleWeight in SurfaceSamples)
                    {
                        Color sample=SampleUv(samples[slot],ua*sampleWeight.x+ub*sampleWeight.y+uc*sampleWeight.z);
                        if(!Bright(sample))continue;hits++;color+=sample;luminousCenter+=vertices[a]*sampleWeight.x+vertices[b]*sampleWeight.y+vertices[c]*sampleWeight.z;
                    }
                    if(hits==0)continue;color/=hits;area*=hits/(float)SurfaceSamples.Length;
                    int bone=weights!=null&&weights.Length>a?Dominant(weights[a]):-1;
                    Vector3 center=luminousCenter/hits;
                    Vector3 normal=normals!=null&&normals.Length>c?(normals[a]+normals[b]+normals[c]).normalized:Vector3.Cross(ab,ac).normalized;
                    if(normal.sqrMagnitude<.5f)normal=Vector3.Cross(ab,ac).normalized;
                    int axis=Mathf.Abs(normal.x)>Mathf.Abs(normal.y)?(Mathf.Abs(normal.x)>Mathf.Abs(normal.z)?0:2):(Mathf.Abs(normal.y)>Mathf.Abs(normal.z)?1:2);
                    long key=((long)(bone+1)<<3)|(uint)(axis*2+(normal[axis]<0?0:1));Group group;
                    if(!groups.TryGetValue(key,out group))groups[key]=group=new Group{Bone=bone};
                    group.Area+=area;group.Center+=center*area;group.Color+=color*area;
                    group.Points.Add(new SurfacePoint{Position=center,Normal=normal});
                }
                foreach(var pair in groups)
                {
                    var group=pair.Value;Vector3 center=group.Center/group.Area;float nearest=float.MaxValue;SurfacePoint selected=new SurfacePoint();
                    foreach(var point in group.Points){float d=(point.Position-center).sqrMagnitude;if(d<nearest){nearest=d;selected=point;}}
                    result.Add(new Patch{Slot=slot,Bone=group.Bone,Area=group.Area,Color=group.Color/group.Area,Position=selected.Position,Normal=selected.Normal});
                }
            }
            return result;
        }
        private static readonly Vector3[] SurfaceSamples=MakeSamples();
        private static Vector3[] MakeSamples()
        {
            var samples=new List<Vector3>(16);
            for(int i=0;i<4;i++)for(int j=0;j<4-i;j++)
            {
                float x=(i+1f/3f)/4f,y=(j+1f/3f)/4f;samples.Add(new Vector3(1-x-y,x,y));
                if(i+j<3){x=(i+2f/3f)/4f;y=(j+2f/3f)/4f;samples.Add(new Vector3(1-x-y,x,y));}
            }
            return samples.ToArray();
        }
        private static bool Bright(Color c){return c.a>=.05f&&Mathf.Max(c.r,Mathf.Max(c.g,c.b))>=.04f;}
        private static Color Sample(Color[] pixels,Vector2[] uv,int vertex)
        {
            if(pixels==null||uv==null||uv.Length<=vertex)return Color.white;return SampleUv(pixels,uv[vertex]);
        }
        private static Color SampleUv(Color[] pixels,Vector2 p)
        {
            if(pixels==null)return Color.white;int size=(int)Math.Sqrt(pixels.Length);
            int x=Mathf.Clamp((int)(Mathf.Repeat(p.x,1)*size),0,size-1),y=Mathf.Clamp((int)(Mathf.Repeat(p.y,1)*size),0,size-1);return pixels[y*size+x];
        }
        private static int Dominant(BoneWeight w){int bone=w.boneIndex0;float best=w.weight0;if(w.weight1>best){bone=w.boneIndex1;best=w.weight1;}if(w.weight2>best){bone=w.boneIndex2;best=w.weight2;}return w.weight3>best?w.boneIndex3:bone;}
    }
}
