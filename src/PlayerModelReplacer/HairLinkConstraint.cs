using UnityEngine;
namespace MikuPlayerReplacer
{
    // A compliant distance connection from the authored PMX joint graph.
    // Small slack permits the joint's angular movement without a rigid hair sheet.
    internal static class HairLinkConstraint
    {
        public static void Corrections(Vector3 a,Vector3 b,float rest,float wa,float wb,out Vector3 da,out Vector3 db)
        {
            da=db=Vector3.zero;
            Vector3 delta=b-a;float distance=delta.magnitude,total=wa+wb;
            if(distance<1e-7f || total<=0f)return;
            float slack=Mathf.Max(.002f,rest*.08f);
            float error=distance-rest;
            if(Mathf.Abs(error)<=slack)return;
            error-=Mathf.Sign(error)*slack;
            Vector3 correction=delta*(Mathf.Clamp(error*.5f,-.02f,.02f)/distance);
            da=correction*(wa/total);db=-correction*(wb/total);
        }
    }
}
