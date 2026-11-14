using UnityEngine;
namespace MikuPlayerReplacer
{
    internal static class EyeAnchor
    {
        // First-person look pivots at the eyes. Rotating around the neck and
        // translating the entire avatar to recover the eye point moves the
        // chest into the camera at steep downward pitch.
        public static void RotateHead(Transform head,Vector3 localEye,Quaternion target,float weight)
        {
            Vector3 eye=head.TransformPoint(localEye);
            head.rotation=Quaternion.Slerp(head.rotation,target,weight);
            head.position+=eye-head.TransformPoint(localEye);
        }
    }
}
