using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MikuPlayerReplacer
{
    // Read-only sparse skinning. Fluid follows connected mesh edges in the current pose.
    internal sealed class RunoffSkin : IDisposable
    {
        internal readonly SkinnedMeshRenderer Source;
        internal readonly int[] Links, Offset, Seeds;
        internal readonly float Area;
        readonly Vector3[] vertices, normals;
        readonly BoneWeight[] weights;
        readonly Transform[] bones;
        readonly Matrix4x4[] bind, matrices;
        readonly int[] stamps;
        int frame;
        readonly SkinnedMeshRenderer coat;
        readonly MaterialPropertyBlock[] slots;
        internal float Moisture, Ceiling;
        internal RunoffSkin(SkinnedMeshRenderer source, int quota)
        {
            Source=source;
            var mesh=source.sharedMesh;
            vertices=mesh.vertices; normals=mesh.normals; weights=mesh.boneWeights;
            bones=source.bones; bind=mesh.bindposes;
            matrices=new Matrix4x4[Math.Min(bind.Length,bones.Length)];
            stamps=new int[matrices.Length];
            var tri=mesh.triangles;
            Offset=new int[vertices.Length+1];
            var cumulative=new float[tri.Length/3];
            var matrix=source.localToWorldMatrix;
            for(int i=0;i<tri.Length;i+=3)
            {
                int a=tri[i], b=tri[i+1], c=tri[i+2];
                Area+=Vector3.Cross(matrix.MultiplyVector(vertices[b]-vertices[a]),matrix.MultiplyVector(vertices[c]-vertices[a])).magnitude*.5f;
                cumulative[i/3]=Area;
                Offset[a+1]+=2; Offset[b+1]+=2; Offset[c+1]+=2;
            }
            for(int i=1;i<Offset.Length;i++) Offset[i]+=Offset[i-1];
            Links=new int[Offset[vertices.Length]];
            var cursor=(int[])Offset.Clone();
            for(int i=0;i<tri.Length;i+=3)
            for(int k=0;k<3;k++)
            {
                int a=tri[i+k];
                Links[cursor[a]++]=tri[i+(k+1)%3]; Links[cursor[a]++]=tri[i+(k+2)%3];
            }
            Seeds=new int[Math.Min(quota,cumulative.Length)];
            int face=0;
            for(int i=0;i<Seeds.Length;i++)
            {
                while(face+1<cumulative.Length && cumulative[face]<Area*(i+.5f)/Seeds.Length)face++;
                Seeds[i]=tri[face*3+i%3];
            }
            var go=new GameObject("Runoff coating") { layer=source.gameObject.layer, hideFlags=HideFlags.DontSave };
            go.transform.SetParent(source.transform,false);
            coat=go.AddComponent<SkinnedMeshRenderer>();
            coat.sharedMesh=mesh; coat.rootBone=source.rootBone; coat.bones=bones;
            coat.localBounds=source.localBounds; coat.shadowCastingMode=ShadowCastingMode.Off;
            var materials=new Material[mesh.subMeshCount];
            for(int i=0;i<materials.Length;i++) materials[i]=RunoffMesh.Glass;
            coat.sharedMaterials=materials; coat.enabled=false;
            slots=new MaterialPropertyBlock[materials.Length];
            var originals=source.sharedMaterials;
            for(int i=0;i<slots.Length;i++)
            {
                var slot=slots[i]=new MaterialPropertyBlock();
                slot.SetFloat("_Coat",1);
                if(i>=originals.Length || !originals[i] || originals[i].renderQueue<2450 || !originals[i].HasProperty("_MainTex"))continue;
                var m=originals[i];
                if(m.mainTexture)slot.SetTexture("_Mask",m.mainTexture);
                var scale=m.mainTextureScale;var offset=m.mainTextureOffset;
                slot.SetVector("_Mask_ST",new Vector4(scale.x,scale.y,offset.x,offset.y));
            }
        }

        public void Refresh() { frame++; }
        Vector3 Transform(int index, int bone, float weight, bool normal)
        {
            if(weight<=0)return Vector3.zero;
            Matrix4x4 m=Source.localToWorldMatrix;
            if(bone>=0 && bone<matrices.Length && bones[bone])
            {
                if(stamps[bone]!=frame)
                {
                    matrices[bone]=bones[bone].localToWorldMatrix*bind[bone];
                    stamps[bone]=frame;
                }
                m=matrices[bone];
            }
            return weight*(normal?m.MultiplyVector(normals[index]):m.MultiplyPoint3x4(vertices[index]));
        }
        public Vector3 At(int i,bool normal=false)
        {
            if(normal && normals.Length!=vertices.Length)return Vector3.up;
            if(i>=weights.Length || weights[i].weight0<=0)
                return normal?Source.transform.TransformDirection(normals[i]):Source.transform.TransformPoint(vertices[i]);
            var w=weights[i];
            var v=Transform(i,w.boneIndex0,w.weight0,normal)+Transform(i,w.boneIndex1,w.weight1,normal)
                +Transform(i,w.boneIndex2,w.weight2,normal)+Transform(i,w.boneIndex3,w.weight3,normal);
            return normal?v.normalized:v;
        }
        public bool Visible => Source && Source.enabled && Source.gameObject.activeInHierarchy && Source.shadowCastingMode!=ShadowCastingMode.ShadowsOnly;
        public void Display(float sea)
        {
            coat.enabled=Visible && Moisture>.002f && Source.bounds.max.y>sea;
            if(!coat.enabled)return;
            for(int i=0;i<coat.sharedMesh.blendShapeCount;i++)
                coat.SetBlendShapeWeight(i,Source.GetBlendShapeWeight(i));
            for(int i=0;i<slots.Length;i++)
            {
                var block=slots[i];
                block.SetFloat("_Wet",Moisture*.78f);
                block.SetFloat("_Sea",sea);block.SetFloat("_Top",Source.bounds.min.y+Ceiling);
                coat.SetPropertyBlock(block,i);
            }
        }
        public void Dispose(){if(coat)UnityEngine.Object.Destroy(coat.gameObject);}
    }

    internal sealed class CharacterRunoff : IDisposable
    {
        const int Budget=80;
        const float SoakedDepth=.00085f;
        readonly RunoffMesh mesh;
        readonly Transform owner;
        readonly List<RunoffSkin> skins=new List<RunoffSkin>();
        readonly List<Channel> channels=new List<Channel>(Budget);
        sealed class Channel
        {
            public RunoffSkin Skin;
            public int Seed, From, To;
            public float Along, Speed, Film, Bead, Area, ExitTime;
            public Vector3 Anchor, Velocity;
            public bool Tracked, Submerged;
        }
        public float Wetness {get;private set;}
        float time;
        public CharacterRunoff(Transform owner,SkinnedMeshRenderer[] sources)
        {this.owner=owner;mesh=new RunoffMesh("Character runoff",Budget*2,owner.gameObject.layer);}
        public IEnumerator Prepare(SkinnedMeshRenderer[] sources)
        {
            int remaining=Budget;
            for(int i=0;i<sources.Length && remaining>0;i++)
            {
                var source=sources[i];
                if(!source || !source.sharedMesh || !source.sharedMesh.isReadable)continue;
                var skin=new RunoffSkin(source,Math.Max(1,remaining/(sources.Length-i)));
                skins.Add(skin); remaining-=skin.Seeds.Length;
                foreach(int seed in skin.Seeds)
                    channels.Add(new Channel{Skin=skin,Seed=seed,From=seed,To=seed,Area=skin.Area/skin.Seeds.Length});
                yield return null;
            }
            float area=0;
            foreach(var c in channels)area+=c.Area;
            foreach(var c in channels)c.Area*=Mathf.Min(1,2.5f/Mathf.Max(.001f,area));
        }
        public void RestoreWetness(float value)
        {
            Wetness=Mathf.Clamp01(value);
            foreach(var c in channels)
            {
                c.Film=c.Area*SoakedDepth*Wetness;
                c.Submerged=Wetness>=.99f;
            }
            foreach(var s in skins){s.Moisture=Wetness;s.Ceiling=s.Source.bounds.size.y;}
        }
        public void InvalidateVisibility(){time=.03334f;}
        public bool Step(float dt,float sea,bool inside,bool submerged,Camera camera,RunoffFloor floor)
        {
            time+=dt;
            if(time<1f/30)return Wetness>.001f;
            dt=Mathf.Min(time,.10f);time=0;
            float level=inside?-100000:float.IsNaN(sea)?(submerged?100000:-100000):sea;
            mesh.Begin();
            foreach(var s in skins)
            {
                if(!s.Source)continue;
                s.Refresh();
                var bounds=s.Source.bounds;
                if(level>bounds.min.y)
                {
                    s.Ceiling=Mathf.Max(s.Ceiling,Mathf.Min(bounds.size.y,level-bounds.min.y));
                    s.Moisture=1;
                }
                else s.Moisture=Mathf.Max(0,s.Moisture-dt/65);
                if(s.Moisture<=0)s.Ceiling=0;
                s.Display(level);
            }
            float sum=0,area=0;
            foreach(var c in channels)
            {
                if(!c.Skin.Source)continue;
                if(c.Film+c.Bead<=0 && level<c.Skin.Source.bounds.min.y){c.Tracked=false;continue;}
                Simulate(c,dt,level,floor,camera);
                sum+=Mathf.Min(c.Area,(c.Film+c.Bead)/SoakedDepth);
            }
            foreach(var c in channels)area+=c.Area;
            Wetness=Mathf.Clamp01(sum/Mathf.Max(.001f,area));
            return mesh.End() || Wetness>.001f;
        }
        void Simulate(Channel c,float dt,float sea,RunoffFloor floor,Camera camera)
        {
            var skin=c.Skin;
            Vector3 anchor=skin.At(c.Seed);
            bool tracked=c.Tracked && (anchor-c.Anchor).sqrMagnitude<1;
            Vector3 vel=tracked?Vector3.ClampMagnitude((anchor-c.Anchor)/dt,8):Vector3.zero;
            Vector3 g=Physics.gravity-(tracked?Vector3.ClampMagnitude((vel-c.Velocity)/dt,25):Vector3.zero);
            bool wet=anchor.y<sea;
            if(!wet && c.Submerged)c.ExitTime=.85f;
            if(wet)
            {
                c.ExitTime=0;
                if(!c.Submerged && tracked && vel.y<-.6f)
                    floor.SurfaceSplash(new Vector3(anchor.x,sea+.003f,anchor.z),vel,owner);
                c.Film=c.Area*SoakedDepth;c.Bead=0;c.From=c.To=c.Seed;c.Along=c.Speed=0;
            }
            c.Anchor=anchor;c.Velocity=vel;c.Tracked=true;c.Submerged=wet;
            if(wet)return;
            // The loosely entrained outer layer sheds immediately on every emergence.
            // Each jet represents a finite slug with the same water debited from the film.
            if(c.ExitTime>0)
            {
                float remaining=Mathf.Max(0,c.Film-c.Area*.00020f);
                float slug=remaining*(1-Mathf.Exp(-dt*5));
                var outward=skin.At(c.Seed,true);
                if(slug>1e-9f && floor.Jet(anchor+outward*.008f,vel+outward*.23f+Vector3.down*.65f,slug,owner))
                    c.Film-=slug;
                c.ExitTime=Mathf.Max(0,c.ExitTime-dt);
            }
            c.Film=Mathf.Max(0,c.Film-c.Area*dt*.00000045f);
            float mobile=Mathf.Max(0,c.Film-c.Area*.000012f);
            float feed=mobile*(1-Mathf.Exp(-dt*(.35f+3*mobile/Mathf.Max(1e-10f,c.Area*SoakedDepth))));
            c.Film-=feed;
            float exposedArea=4.84f*Mathf.Pow(c.Bead,2f/3);
            c.Bead=Mathf.Max(0,c.Bead-exposedArea*.00000045f*dt)+feed;
            if(c.Bead<2e-10f)return;
            Vector3 start=skin.At(c.From), end=skin.At(c.To);
            if(c.From==c.To)
            {
                float best=.08f;
                for(int i=skin.Offset[c.From];i<skin.Offset[c.From+1];i++)
                {
                    int next=skin.Links[i];
                    Vector3 d=skin.At(next)-start;
                    float slope=Vector3.Dot(g,d)/Mathf.Max(.00001f,d.magnitude);
                    if(slope>best){best=slope;c.To=next;end=start+d;}
                }
            }
            Vector3 axis=end-start;
            float length=axis.magnitude;
            Vector3 direction=length>.00001f?axis/length:Vector3.zero;
            float radius=Mathf.Clamp(Mathf.Pow(c.Bead*.23873f,1f/3),.0004f,.0045f);
            float drive=Vector3.Dot(g,direction)-.000004f/(radius*radius);
            c.Speed=Mathf.Clamp((c.Speed+drive*dt)/(1+6*dt),0,.8f);
            c.Along=Mathf.Min(1,c.Along+c.Speed*dt/Mathf.Max(.00001f,length));
            Vector3 head=Vector3.Lerp(start,end,c.Along);
            Vector3 n=Vector3.Lerp(skin.At(c.From,true),skin.At(c.To,true),c.Along).normalized;
            if(head.y<sea){c.Bead=0;c.From=c.To=c.Seed;c.Along=0;return;}
            bool visible=skin.Visible && (!camera || (head-camera.transform.position).sqrMagnitude<144);
            if(visible)
            {
                var q=Quaternion.FromToRotation(Vector3.up,n);
                mesh.Add(head+n*radius*.68f,q,new Vector3(radius,radius*.95f,radius),1);
                float trail=Mathf.Min(length*c.Along,.075f,c.Speed*.18f);
                if(trail>.002f)
                    mesh.Add(head-direction*trail*.5f+n*radius*.23f,Quaternion.FromToRotation(Vector3.up,direction),
                        new Vector3(radius*.68f,trail*.5f+radius*.2f,radius*.68f),.95f);
            }
            // A pendant drop separates when its weight overcomes rim tension.
            float load=c.Bead*998*Mathf.Max(c.From==c.To?2:0,Vector3.Dot(g,n));
            if(load>2*MmsMath.PI*radius*.072f*.55f)
            {
                float packet=Mathf.Min(c.Bead,4.18879f*radius*radius*radius);
                if(floor.Emit(head+n*radius,vel+direction*c.Speed,packet,owner))
                {
                    c.Bead-=packet;
                    if(c.From==c.To){c.From=c.To=c.Seed;c.Speed=0;c.Along=0;}
                }
            }
            if(c.Along>=1){c.From=c.To;c.Along=0;}
        }
        public void Dispose(){foreach(var s in skins)s.Dispose();mesh.Dispose();}
    }
}
