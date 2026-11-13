using UnityEngine;
namespace MikuPlayerReplacer
{
    internal static class HairCapsuleContact
    {
        // Resolve samples on the fixed-length segment by transforming their
        // exclusion sphere into endpoint space. Never push endpoints apart.
        public static Vector3 Resolve(Vector3 origin,Vector3 point,Vector3 shell0,Vector3 shell1,
            Vector3 a,Vector3 b,float length,float radius,Vector3 rest)
        {
            for(int pass=0;pass<2;pass++)for(int k=1;k<=4;k++)
            {
                float f=k/4f;Vector3 shell=Vector3.Lerp(shell0,shell1,f);
                Vector3 sample=Vector3.Lerp(origin,point,f)+shell,axis=b-a;
                float t=axis.sqrMagnitude>1e-10f?Mathf.Clamp01(Vector3.Dot(sample-a,axis)/axis.sqrMagnitude):0f;
                Vector3 center=a+axis*t;
                Vector3 endpointCenter=origin+(center-shell-origin)/f;
                bool contact;
                point=SpringSphere.Resolve(origin,point,endpointCenter,length,radius/f,rest,out contact);
            }
            return point;
        }
    }
}
