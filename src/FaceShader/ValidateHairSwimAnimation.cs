using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static partial class ValidateHairRuntimeMotion
{
    static void SwimAnimation(Transform model,Transform[] bones,int head,string name,string workspace)
    {
        var map=(string[,])T("MikuPlayerReplacerPlugin").GetField("BaseMap",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).GetValue(null);
        if(Environment.GetEnvironmentVariable("MMS_SWIM_NO_CONTACT")=="1"){Set(NativePrototype,"CollisionsEnabled",false);Set(NativePrototype,"NeckBridgeEnabled",false);}
        if(Environment.GetEnvironmentVariable("MMS_SWIM_NO_NECK")=="1")Set(NativePrototype,"NeckBridgeEnabled",false);
        var rest=bones.Select(b=>b.rotation).ToArray();
        var bodies=((IEnumerable)Get(NativePrototype,"output")).Cast<object>().ToArray();
        if(Environment.GetEnvironmentVariable("MMS_SWIM_NO_REST_OVERLAP")=="1"){
            var fixedBodies=((IEnumerable)Get(NativePrototype,"bodies")).Cast<object>().Where(b=>!(bool)Get(b,"Dynamic")).ToArray();int ignored=0;
            foreach(var body in bodies)foreach(var other in fixedBodies){var a=(Collider)Get(body,"Collider");var b=(Collider)Get(other,"Collider");if(!a.enabled||!b.enabled||Physics.GetIgnoreCollision(a,b))continue;var ar=(Rigidbody)Get(body,"Rigid");var br=(Rigidbody)Get(other,"Rigid");Vector3 direction;float depth;if(Physics.ComputePenetration(a,ar.position,ar.rotation,b,br.position,br.rotation,out direction,out depth)&&depth>.0005f){Physics.IgnoreCollision(a,b,true);ignored++;}}
            Debug.Log("SWIM_REST_OVERLAP_IGNORED model="+name+" pairs="+ignored);
        }
        Debug.Log("SWIM_BODY_GROUPS model="+name+" groups="+string.Join(",",bodies.GroupBy(b=>(int)Get(Get(b,"Source"),"Group")).Select(g=>g.Key+":"+g.Count()).ToArray()));
        if(Environment.GetEnvironmentVariable("MMS_SWIM_NO_HAIR_SELF")=="1"){for(int i=0;i<bodies.Length;i++)for(int k=0;k<i;k++)Physics.IgnoreCollision((Collider)Get(bodies[i],"Collider"),(Collider)Get(bodies[k],"Collider"),true);}
        var recoveryBodies=bodies.Where(b=>bones[head].InverseTransformPoint(((Transform)Get(b,"Bone")).position).magnitude>.3f).ToArray();
        var driven=bodies.Select(b=>(Transform)Get(b,"Bone")).ToArray();
        bool contactAudit=Environment.GetEnvironmentVariable("MMS_SWIM_CONTACT_AUDIT")=="1";
        if(contactAudit){SwimContactAudit.Entries.Clear();foreach(var body in ((IEnumerable)Get(NativePrototype,"bodies")).Cast<object>()){var rb=(Rigidbody)Get(body,"Rigid");rb.gameObject.name=(string)Get(Get(body,"Source"),"Name");if((bool)Get(body,"Dynamic"))rb.gameObject.AddComponent<SwimContactAudit>();}}
        var previous=new Vector3[driven.Length];var velocity=new Vector3[driven.Length];
        var jitter=new List<float>();var speed=new List<float>();var peaks=new float[driven.Length];
        double cpu=0;float time=0,maxProne=0,minUp=1;int samples=0;Vector3 travel=Vector3.zero;var proneProperty=NativePrototype.GetType().GetProperty("ProneBlend");var guideProperty=NativePrototype.GetType().GetProperty("ProneGuideCount");
        using(var motion=new LabGameMotion(System.IO.Path.Combine(workspace,"build/hair-physics-lab/GameAnimations")))
        {
            for(int frame=0;frame<1500;frame++)
            {
                float dt=new[]{1f/45,1f/90,1f/60,1f/75}[frame%4];time+=dt;
                string clip=time<1||time>16?"player_swim_idle":"player_swim_forward";
                if(time>1&&time<16)travel+=Vector3.forward*(dt*2.5f);model.position=travel;
                motion.Sample(clip,time,true);motion.Apply(model,bones,rest,map);
                var timer=System.Diagnostics.Stopwatch.StartNew();Call(NativePrototype,"Simulate",dt,true);cpu+=timer.Elapsed.TotalMilliseconds;
                for(int i=0;i<driven.Length;i++)
                {
                    Vector3 local=bones[head].InverseTransformPoint(driven[i].position),v=(local-previous[i])/dt;
                    if(time>4&&time<15)
                    {
                        if(i==0){if(proneProperty!=null)maxProne=Mathf.Max(maxProne,(float)proneProperty.GetValue(NativePrototype,null));var torso=Get(NativePrototype,"bridgeNeck") as Transform;if(torso!=null)minUp=Mathf.Min(minUp,Mathf.Abs(Vector3.Dot(torso.up,Vector3.up)));}
                        float residual=(v-velocity[i]).magnitude*dt;
                        jitter.Add(residual);speed.Add(v.magnitude);peaks[i]=Mathf.Max(peaks[i],residual);samples++;
                    }
                    previous[i]=local;velocity[i]=v;
                }
            }
        }
        if(contactAudit)foreach(var entry in SwimContactAudit.Entries.Values.OrderByDescending(e=>e.Impulse).Take(12))Debug.Log("SWIM_CONTACT model="+name+" pair="+entry.Pair+" impulse="+entry.Impulse+" speed="+entry.Speed+" depthMm="+entry.Depth*1000);
        Debug.Log("SWIM_PRONE_GUIDES model="+name+" peakBlend="+maxProne+" minTorsoUp="+minUp+" blend="+(proneProperty!=null?proneProperty.GetValue(NativePrototype,null):null)+" guides="+(guideProperty!=null?guideProperty.GetValue(NativePrototype,null):null));
        jitter.Sort();speed.Sort();
        foreach(int i in Enumerable.Range(0,driven.Length).OrderByDescending(i=>peaks[i]).Take(8))Debug.Log("SWIM_ANIMATION_BONE model="+name+" bone="+driven[i].name+" peakJitterMm="+peaks[i]*1000);
        Debug.Log("SWIM_ANIMATION_RESULT model="+name+" clip=player_swim_forward speed=2.5 dt=45/60/75/90 samples="+samples+" jitterP95Mm="+jitter[(int)(jitter.Count*.95f)]*1000+" jitterP99Mm="+jitter[(int)(jitter.Count*.99f)]*1000+" jitterMaxMm="+jitter[jitter.Count-1]*1000+" relativeSpeedP99="+speed[(int)(speed.Count*.99f)]+" meanCpuMs="+cpu/1500);
        if(Environment.GetEnvironmentVariable("MMS_AIR_RECOVERY")=="1"&&recoveryBodies.Length>0)AirRecovery(recoveryBodies,bones[head],name);
        if(Environment.GetEnvironmentVariable("MMS_INERTIA_STEP")=="1"&&recoveryBodies.Length>0)InertiaStep(recoveryBodies,model,bones[head],name);
        string reference=Environment.GetEnvironmentVariable("MMS_SWIM_REFERENCE_LOG");
        if(!string.IsNullOrEmpty(reference)){
            string line=System.IO.File.ReadLines(reference).First(l=>l.Contains("SWIM_ANIMATION_RESULT model="+name+" clip="));
            Func<string,float> metric=key=>float.Parse(System.Text.RegularExpressions.Regex.Match(line,key+@"=([0-9.Ee+-]+)").Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture);
            float p99=jitter[(int)(jitter.Count*.99f)]*1000,peak=jitter[jitter.Count-1]*1000;
            if(float.IsNaN(p99)||p99>metric("jitterP99Mm")*.75f||peak>metric("jitterMaxMm"))throw new Exception("Swim regression: jitter must improve >=25%, peak must not grow versus identical-motion reference: "+name);
            if(cpu/1500>metric("meanCpuMs")+1)throw new Exception("Swim CPU cost grew >1 ms: "+name);
            Debug.Log("SWIM_REFERENCE_REGRESSION_PASS model="+name+" jitterRatio="+p99/metric("jitterP99Mm")+" peakRatio="+peak/metric("jitterMaxMm"));
        }

    }
    static void InertiaStep(object[] bodies,Transform model,Transform head,string name){
        Set(NativePrototype,"AirGravity",6f);
        Vector3 stepAxis=Environment.GetEnvironmentVariable("MMS_STEP_FORWARD")=="1"?Vector3.forward:Vector3.right;
        foreach(bool wet in new[]{false,true}){
            for(int i=0;i<360;i++)Call(NativePrototype,"Simulate",1f/90,wet);
            var rest=bodies.Select(b=>head.InverseTransformPoint(((Transform)Get(b,"Bone")).position)).ToArray();var peaks=new float[bodies.Length];var forward=new float[bodies.Length];float stopPeak=0;
            for(int frame=0;frame<540;frame++){
                foreach(var body in bodies)((Rigidbody)Get(body,"Rigid")).WakeUp();
                if(frame>=90&&frame<180)model.position+=stepAxis*(3f/90);Call(NativePrototype,"Simulate",1f/90,wet);
                Vector3 direction=head.InverseTransformDirection(stepAxis).normalized;
                for(int i=0;i<bodies.Length;i++){Vector3 delta=head.InverseTransformPoint(((Transform)Get(bodies[i],"Bone")).position)-rest[i];float d=delta.magnitude;peaks[i]=Mathf.Max(peaks[i],d);if(frame>=180){stopPeak=Mathf.Max(stopPeak,d);forward[i]=Mathf.Max(forward[i],Vector3.Dot(delta,direction));}}
            }
            foreach(int side in new[]{-1,1}){var values=Enumerable.Range(0,bodies.Length).Where(i=>((Vector3)Get(Get(bodies[i],"Source"),"Position")).x*side>.03f).Select(i=>peaks[i]).ToArray();if(values.Length>0)Debug.Log("SIDE_STEP_RESPONSE model="+name+" wet="+wet+" side="+side+" probes="+values.Length+" meanPeakMm="+values.Average()*1000);}
            Debug.Log("INERTIA_STEP_RESULT model="+name+" wet="+wet+" speed=3 probes="+bodies.Length+" meanPeakMm="+peaks.Average()*1000+" maxPeakMm="+peaks.Max()*1000+" stopPeakMm="+stopPeak*1000+" meanForwardOvershootMm="+forward.Average()*1000);
        }
    }
    static void AirRecovery(object[] bodies,Transform head,string name){
        if(bodies.Length==0)throw new Exception("No long-hair probes for recovery test: "+name);
        Func<float> height=()=>bodies.Average(b=>head.InverseTransformPoint(((Transform)Get(b,"Bone")).position).y);
        Set(NativePrototype,"AirGravity",-6f);for(int i=0;i<360;i++)Call(NativePrototype,"Simulate",1f/90,false);
        float start=height();Set(NativePrototype,"AirGravity",6f);var samples=new List<float>();
        for(int i=0;i<540;i++){Call(NativePrototype,"Simulate",1f/90,false);samples.Add(height());}
        float finish=samples[samples.Count-1],half=(start+finish)*.5f;int frame=samples.FindIndex(y=>y<=half);
        Debug.Log("AIR_RECOVERY_RESULT model="+name+" probes="+bodies.Length+" startY="+start+" finalY="+finish+" drop1s="+(start-samples[89])+" drop6s="+(start-finish)+" halfSeconds="+(frame<0?-1:(frame+1)/90f));
    }

}

public sealed class SwimContactAudit:MonoBehaviour {
 public sealed class Entry{public string Pair;public float Impulse,Speed,Depth;}
 public static readonly Dictionary<long,Entry> Entries=new Dictionary<long,Entry>();
 void OnCollisionEnter(Collision collision){Record(collision);}void OnCollisionStay(Collision collision){Record(collision);}
 void Record(Collision collision){int a=GetInstanceID(),b=collision.collider.GetInstanceID();long key=((long)(uint)a<<32)|(uint)b;Entry e;if(!Entries.TryGetValue(key,out e))Entries[key]=e=new Entry{Pair=name+" / "+collision.collider.name};e.Impulse=Mathf.Max(e.Impulse,collision.impulse.magnitude);e.Speed=Mathf.Max(e.Speed,collision.relativeVelocity.magnitude);for(int i=0;i<collision.contactCount;i++)e.Depth=Mathf.Max(e.Depth,-collision.GetContact(i).separation);}
}
