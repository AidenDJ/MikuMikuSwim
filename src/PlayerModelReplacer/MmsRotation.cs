using UnityEngine;
namespace MikuPlayerReplacer {
 internal static class MmsRotation {
#if ANDROID_PORT
 public static Quaternion Mul(Quaternion a,Quaternion b)=>new Quaternion{x=a.w*b.x+a.x*b.w+a.y*b.z-a.z*b.y,y=a.w*b.y+a.y*b.w+a.z*b.x-a.x*b.z,z=a.w*b.z+a.z*b.w+a.x*b.y-a.y*b.x,w=a.w*b.w-a.x*b.x-a.y*b.y-a.z*b.z};
 public static Vector3 Mul(Quaternion q,Vector3 v){float x=q.x*2,y=q.y*2,z=q.z*2;float xx=q.x*x,yy=q.y*y,zz=q.z*z,xy=q.x*y,xz=q.x*z,yz=q.y*z,wx=q.w*x,wy=q.w*y,wz=q.w*z;return MmsVector.Create((1-yy-zz)*v.x+(xy-wz)*v.y+(xz+wy)*v.z,(xy+wz)*v.x+(1-xx-zz)*v.y+(yz-wx)*v.z,(xz-wy)*v.x+(yz+wx)*v.y+(1-xx-yy)*v.z);}
 public static Quaternion Inverse(Quaternion q){float d=q.x*q.x+q.y*q.y+q.z*q.z+q.w*q.w;if(d==0)return new Quaternion{w=1};return new Quaternion{x=-q.x/d,y=-q.y/d,z=-q.z/d,w=q.w/d};}
#else
 public static Quaternion Mul(Quaternion a,Quaternion b)=>a*b;
 public static Vector3 Mul(Quaternion a,Vector3 b)=>a*b;
 public static Quaternion Inverse(Quaternion q)=>Quaternion.Inverse(q);
#endif
 }
}
