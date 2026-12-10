using System;
using System.Collections.Generic;
using UnityEngine;

namespace MikuPlayerReplacer
{
    // Impact footprints are support-local elliptical caps. Their footprint grows
    // by coalescence and impact spreading, then persists as a drying contact mark.
    internal sealed class RunoffFloor : IDisposable
    {
        const int MaxFlight=128, MaxPools=120;
        struct Packet
        {
            public Vector3 P,V;
            public float Volume,Age;
            public Transform Actor;
            public bool Spray,Jet;
        }
        sealed class Pool
        {
            public Collider Support;
            public Vector3 Local,Normal,Axis;
            public float Water,Radius,Aspect,Stain;
        }
        readonly List<Packet> drops=new List<Packet>(MaxFlight);
        readonly List<Pool> pools=new List<Pool>(MaxPools);
        readonly RaycastHit[] hits=new RaycastHit[12];
        readonly RunoffMesh mesh;
        readonly Transform player;
        float clock;
        public float Ocean=-100000;
        public RunoffFloor(Transform owner){player=owner;mesh=new RunoffMesh("Runoff spray and footprints",MaxFlight+MaxPools,0);}
        public bool Emit(Vector3 p,Vector3 v,float water,Transform actor)
        {return Spawn(p,v,water,actor,false);}
        public bool Jet(Vector3 p,Vector3 v,float water,Transform actor)
        {return Spawn(p,v,water,actor,false,true);}
        bool Spawn(Vector3 p,Vector3 v,float water,Transform actor,bool spray,bool jet=false)
        {
            if(drops.Count>=MaxFlight || water<=0)return false;
            drops.Add(new Packet{P=p,V=v,Volume=water,Actor=actor,Spray=spray,Jet=jet});return true;
        }
        public void SurfaceSplash(Vector3 p,Vector3 velocity,Transform actor)
        {
            if(drops.Count>MaxFlight*3/4)return;
            Scatter(p,Vector3.up,Vector3.zero,Mathf.Min(5,-velocity.y),2.4e-8f,actor);
        }
        float Scatter(Vector3 p,Vector3 n,Vector3 support,float speed,float amount,Transform actor)
        {
            Vector3 side=Vector3.Cross(n,Mathf.Abs(n.y)<.8f?Vector3.up:Vector3.forward).normalized;
            Vector3 across=Vector3.Cross(side,n);
            float emitted=0;
            for(int k=0;k<3;k++)
            {
                float a=(drops.Count*.618f+k*2.0944f);
                var v=support+speed*(n*.38f+(side*Mathf.Cos(a)+across*Mathf.Sin(a))*.31f);
                if(Spawn(p+n*.002f,v,amount/3,actor,true))emitted+=amount/3;
            }
            return emitted;
        }
        public bool Step(float dt,float liquidTime,float stainTime,bool visible,Camera camera)
        {
            clock+=dt;
            float tick=0;
            if(clock>=1f/30){tick=Mathf.Min(clock,.12f);clock=0;}
            if(tick>0) Advance(tick);
            mesh.Begin();
            foreach(var d in drops)
            {
                if(!visible || !InView(camera,d.P))continue;
                float r=Mathf.Pow(d.Volume*.23873f,1f/3);
                float stretch=d.Jet?Mathf.Clamp(d.V.magnitude*.035f/Mathf.Max(r,.001f),2,14):1.13f;
                float width=r/Mathf.Sqrt(stretch);
                var predicted=d.P+d.V*clock;
                mesh.Add(predicted,Quaternion.FromToRotation(Vector3.up,d.V.normalized),new Vector3(width,r*stretch,width),1);
            }
            return DisplayPools(dt,liquidTime,stainTime,visible,camera);
        }
        void Advance(float dt)
        {
            for(int i=drops.Count-1;i>=0;i--)
            {
                var d=drops[i];
                float r=Mathf.Pow(d.Volume*.23873f,1f/3);
                d.V=(d.V+Physics.gravity*dt)/(1+dt*.00021f*d.V.magnitude/Mathf.Max(.0004f,r));
                Vector3 move=d.V*dt;
                int count=Physics.RaycastNonAlloc(d.P,move.normalized,hits,move.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                int best=-1;float near=float.PositiveInfinity;
                for(int j=0;j<count;j++)
                {
                    var h=hits[j];
                    if(h.distance>=near || h.point.y<Ocean || (d.Actor && h.transform.IsChildOf(d.Actor)) || (player && h.transform.IsChildOf(player)))continue;
                    best=j;near=h.distance;
                }
                if(best>=0)
                {
                    var h=hits[best];Vector3 support=h.rigidbody?h.rigidbody.GetPointVelocity(h.point):Vector3.zero;
                    var relative=d.V-support;
                    float impact=Mathf.Max(0,-Vector3.Dot(relative,h.normal));
                    float weber=998*impact*impact*2*r/.072f;
                    float airborne=0;
                    if(!d.Spray && weber>55)airborne=Scatter(h.point,h.normal,support,impact,d.Volume*Mathf.Min(.25f,(weber-55)*.001f),d.Actor);
                    Deposit(h,relative,d.Volume-airborne);
                    Remove(i);continue;
                }
                d.P+=move;d.Age+=dt;
                if(d.P.y<Ocean || d.Age>4){Remove(i);continue;}
                drops[i]=d;
            }
        }
        bool DisplayPools(float dt,float liquidTime,float stainTime,bool visible,Camera camera)
        {
            for(int i=pools.Count-1;i>=0;i--)
            {
                var p=pools[i];
                if(!p.Support){pools.RemoveAt(i);continue;}
                var t=p.Support.transform;
                var centre=t.TransformPoint(p.Local);
                // A submerged cabin stays dry inside when the swimmer leaves it.
                float target=Mathf.Sqrt(p.Water/(MmsMath.PI*.00028f));
                p.Radius=Mathf.Max(p.Radius,Mathf.Lerp(p.Radius,target,1-Mathf.Exp(-dt*5)));
                float area=MmsMath.PI*p.Radius*p.Radius;
                p.Water=Mathf.Max(0,p.Water-area*.00028f*dt/Mathf.Max(1,liquidTime));
                if(p.Water<=0)p.Stain-=dt/Mathf.Max(1,stainTime);
                if(p.Stain<=0){pools.RemoveAt(i);continue;}
                if(!visible || !InView(camera,centre))continue;
                var n=t.TransformDirection(p.Normal);
                float depth=p.Water/Mathf.Max(1e-9f,area);
                var q=Quaternion.LookRotation(t.TransformDirection(p.Axis),n);
                mesh.Add(centre+n*.00018f,q,new Vector3(p.Radius/p.Aspect,Mathf.Max(.00008f,depth*1.5f),p.Radius*p.Aspect),
                    Mathf.Lerp(.48f*p.Stain,.97f,Mathf.Clamp01(depth/.0001f)));
            }
            return mesh.End();
        }
        static bool InView(Camera camera,Vector3 p){return !camera || (camera.transform.position-p).sqrMagnitude<225;}
        void Remove(int i){drops[i]=drops[drops.Count-1];drops.RemoveAt(drops.Count-1);}
        void Deposit(RaycastHit h,Vector3 velocity,float water)
        {
            var t=h.collider.transform;
            Pool match=null;
            foreach(var p in pools)
            {
                if(p.Support!=h.collider || Vector3.Dot(t.TransformDirection(p.Normal),h.normal)<.97f)continue;
                Vector3 delta=t.TransformPoint(p.Local)-h.point;
                if(Mathf.Abs(Vector3.Dot(delta,h.normal))<.003f && delta.magnitude<p.Radius+.009f){match=p;break;}
            }
            if(match==null)
            {
                if(pools.Count==MaxPools)
                {
                    int driest=0;
                    for(int i=1;i<pools.Count;i++)if(pools[i].Water<pools[driest].Water)driest=i;
                    pools.RemoveAt(driest);
                }
                Vector3 flow=Vector3.ProjectOnPlane(velocity,h.normal);
                var axis=flow.sqrMagnitude>.0001f?flow.normalized:Vector3.Cross(h.normal,Mathf.Abs(h.normal.y)<.9f?Vector3.up:Vector3.right).normalized;
                match=new Pool{Support=h.collider,Local=t.InverseTransformPoint(h.point),Normal=t.InverseTransformDirection(h.normal),
                    Axis=t.InverseTransformDirection(axis),Aspect=1+.35f*Mathf.Clamp01(flow.magnitude/2),Radius=Mathf.Max(.001f,Mathf.Pow(water*.23873f,1f/3)*2)};
                pools.Add(match);
            }
            match.Water+=water;match.Stain=1;
        }
        public void Dispose(){mesh.Dispose();}
    }
}
