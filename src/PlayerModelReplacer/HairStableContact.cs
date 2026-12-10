using System;
using UnityEngine;
namespace MikuPlayerReplacer
{
    internal static class HairStableContact
    {
        // A deeply buried point has two possible exit sides. Keep the last
        // contact side instead of switching through the neck's medial surface.
        public static Vector3 Resolve(Vector3 point,Vector3 pushed,Vector3 previous,Func<Vector3,Vector3> project)
        {
            var correction=pushed-point;float depth=correction.magnitude;
            if(depth<.001f||previous.sqrMagnitude<.5f||Vector3.Dot(correction/depth,previous)>.35f)return pushed;
            var result=point+previous*depth;
            for(int pass=0;pass<6;pass++)
            {
                var next=project(result);var delta=next-result;
                if(delta.sqrMagnitude<1e-10f)return result;
                if(Vector3.Dot(delta,previous)>=0)return next;
                result+=previous*delta.magnitude;
            }
            return project(result);
        }
    }
}
