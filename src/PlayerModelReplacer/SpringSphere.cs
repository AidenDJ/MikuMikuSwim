using System;
using UnityEngine;
namespace MikuPlayerReplacer
{
    internal static class SpringSphere
    {
        // Intersect the fixed-length endpoint sphere with a collider sphere.
        // Alternating push-out / length projection can jump between two sides.
        public static Vector3 Resolve(Vector3 origin,Vector3 point,Vector3 center,float length,float radius,Vector3 rest,out bool contact)
        {
            contact=false;
            float dx=point.x-center.x,dy=point.y-center.y,dz=point.z-center.z;
            if(radius<=0||length<=0||dx*dx+dy*dy+dz*dz>=radius*radius)return point;
            float ax=center.x-origin.x,ay=center.y-origin.y,az=center.z-origin.z;
            float distance=(float)Math.Sqrt(ax*ax+ay*ay+az*az);
            // No feasible endpoint exists if the entire segment is inside.
            // This is an authored root overlap, not a direction to bounce towards.
            if(distance+length<=radius+1e-6f||distance<1e-7f)return point;
            ax/=distance;ay/=distance;az/=distance;
            float cosine=(distance*distance+length*length-radius*radius)/(2*distance*length);
            cosine=Math.Max(-1,Math.Min(1,cosine));
            float px=point.x-origin.x,py=point.y-origin.y,pz=point.z-origin.z;
            float along=px*ax+py*ay+pz*az;
            float tx=px-ax*along,ty=py-ay*along,tz=pz-az*along;
            float tangent=(float)Math.Sqrt(tx*tx+ty*ty+tz*tz);
            if(tangent<1e-6f)
            {
                along=rest.x*ax+rest.y*ay+rest.z*az;
                tx=rest.x-ax*along;ty=rest.y-ay*along;tz=rest.z-az*along;
                tangent=(float)Math.Sqrt(tx*tx+ty*ty+tz*tz);
                if(tangent<1e-6f)
                {
                    if(Math.Abs(ax)<.8f){tx=0;ty=az;tz=-ay;}
                    else{tx=-az;ty=0;tz=ax;}
                    tangent=(float)Math.Sqrt(tx*tx+ty*ty+tz*tz);
                }
            }
            float scale=(float)Math.Sqrt(Math.Max(0,1-cosine*cosine))/tangent;
            contact=true;
            return new Vector3(origin.x+length*(ax*cosine+tx*scale),
                origin.y+length*(ay*cosine+ty*scale),origin.z+length*(az*cosine+tz*scale));
        }
    }
}
