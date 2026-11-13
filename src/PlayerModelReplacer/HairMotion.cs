using UnityEngine;

namespace MikuPlayerReplacer
{
    internal static class HairMotion
    {
        // Implicit damped prediction followed by structural and compliant bend
        // constraints. Bend acts on curvature, rather than aiming every joint
        // independently at a cone, so a sheet keeps its authored silhouette.
        public static void Integrate(Vector3[] p,Vector3[] previous,Vector3[] velocity,Vector3[] rest,float[] lengths,
            Transform root,float dt,float lastStep,float stiffness,float wetGravity,float dryGravity,
            float wetDrag,float dryDrag,bool surface,float waterY,bool dry)
        {IntegrateWithFlow(p,previous,velocity,rest,lengths,root,dt,lastStep,stiffness,wetGravity,dryGravity,wetDrag,dryDrag,surface,waterY,dry,0f,0f,0f,1f);}
        public static void IntegrateWithFlow(Vector3[] p,Vector3[] previous,Vector3[] velocity,Vector3[] rest,float[] lengths,
            Transform root,float dt,float lastStep,float stiffness,float wetGravity,float dryGravity,
            float wetDrag,float dryDrag,bool surface,float waterY,bool dry,float flow,float phase,float time,float gravityScale)
        {
            float ratio=lastStep>0?Mathf.Clamp(dt/lastStep,.25f,4f):1;
            for(int i=1;i<p.Length;i++)
            {
                var current=p[i];float air=dry?1:surface?Mathf.Clamp01((current.y-waterY+.05f)/.1f):0;
                var v=(current-previous[i])*ratio*Mathf.Exp(-Mathf.Lerp(wetDrag,dryDrag,air)*dt);
                v=Vector3.ClampMagnitude(v,2*dt);
                float depth=(float)i/(p.Length-1);
                float wave=time*1.2f+phase-depth*2f;
                Vector3 waterForce=new Vector3(Mathf.Sin(wave),.25f*Mathf.Sin(wave*.7f),.7f*Mathf.Cos(wave*.9f))
                    *(flow*10f*depth*depth*(1-air));
                Vector3 displacement=v+(waterForce+Vector3.down*(Mathf.Lerp(wetGravity,dryGravity,air)*gravityScale))*dt*dt;
                previous[i]=current;
                // The caller removes positional constraint energy. Include the
                // external forces here, otherwise it also erases gravity/current.
                velocity[i]=displacement;p[i]=current+displacement;
            }
            p[0]=root.TransformPoint(rest[0]);
            float compliance=1f/(Mathf.Max(.01f,stiffness)*20000f*dt*dt);
            for(int pass=0;pass<6;pass++)
            {
                for(int i=1;i+1<p.Length;i++)
                {
                    // A span length has two mirrored solutions and no material
                    // orientation: curly hair could flip to the other solution.
                    // Constrain the signed rest curvature in the attachment frame.
                    Vector3 wanted=root.TransformVector(rest[i]-(rest[i-1]+rest[i+1])*.5f);
                    Vector3 error=p[i]-(p[i-1]+p[i+1])*.5f-wanted;
                    float left=i==1?0:1;
                    Vector3 correction=error/(1.25f+.25f*left+compliance*(1f+12f*Mathf.Pow((float)i/(p.Length-1),2f)));
                    p[i]-=correction;p[i-1]+=correction*(.5f*left);p[i+1]+=correction*.5f;
                }
                for(int i=1;i<p.Length;i++)
                {
                    var delta=p[i]-p[i-1];float length=delta.magnitude;
                    if(length>1e-7f)p[i]=p[i-1]+delta*(lengths[i-1]/length);
                }
            }
        }
        public static void Transport(Vector3[] points,Vector3[] previous,Vector3[] velocities,
            Vector3 oldRoot,Vector3 root,Quaternion turn,float carry)
        {
            var rotation=Quaternion.Slerp(Quaternion.identity,turn,carry);
            var lag=(root-oldRoot)*(1f-carry);
            for(int i=0;i<points.Length;i++)
            {
                points[i]=root+rotation*(points[i]-oldRoot)-lag;
                previous[i]=root+rotation*(previous[i]-oldRoot)-lag;
                velocities[i]=rotation*velocities[i];
            }
        }
        public static Vector3 Contact(Vector3 sample,Vector3 pushed,Vector3 authoredPush)
        {
            Vector3 correction=pushed-sample;float length=correction.magnitude;
            if(length<1e-7f)return sample;
            var normal=correction/length;
            // Hair pivots can be inside an approximate head/back collider at
            // rest. Preserve that overlap; only resolve additional penetration.
            float allowance=Mathf.Max(0f,Vector3.Dot(authoredPush,normal));
            return sample+normal*Mathf.Max(0f,length-allowance);
        }
        public static void Limit(Vector3[] points,Vector3[] rest,float[] lengths,Transform root)
        {
            for(int i=1;i<points.Length;i++)
            {
                var reference=root.TransformVector(rest[i]-rest[i-1]).normalized;
                var direction=points[i]-points[i-1];
                float angle=Mathf.Lerp(50f,80f,(float)(i-1)/Mathf.Max(1,points.Length-2))*Mathf.Deg2Rad;
                direction=direction.sqrMagnitude>1e-10f?direction.normalized:reference;
                direction=Vector3.RotateTowards(reference,direction,angle,0f);
                points[i]=points[i-1]+direction*lengths[i-1];
            }
        }
    }
}
