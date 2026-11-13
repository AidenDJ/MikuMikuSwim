using UnityEngine;

namespace MikuPlayerReplacer
{
    internal static class HairMotion
    {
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
    }
}
