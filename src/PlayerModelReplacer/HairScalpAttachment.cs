using UnityEngine;
namespace MikuPlayerReplacer
{
    internal static class HairScalpAttachment
    {
        public static int Pin(Vector3[] points,Vector3[] previous,Vector3[] velocity,Vector3[] rest,float[] length,Transform root)
        {
            float arc=0;int pinned=0;
            for(int i=1;i<points.Length;i++)
            {
                arc+=length[i-1];if(arc>.10f && i>1)break;
                points[i]=root.TransformPoint(rest[i]);previous[i]=points[i];velocity[i]=Vector3.zero;pinned=i;
            }
            return pinned;
        }
    }
}
