using UnityEngine;

namespace MikuPlayerReplacer
{
    internal static class HairMotion
    {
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
