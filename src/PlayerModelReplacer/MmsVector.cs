using UnityEngine;
using System;
namespace MikuPlayerReplacer {
 internal static class MmsVector {
#if ANDROID_PORT
 public static Vector3 Create(float x=0,float y=0,float z=0){return new Vector3{x=x,y=y,z=z};}
 public static Vector3 Add(Vector3 a,Vector3 b)=>Create(a.x+b.x,a.y+b.y,a.z+b.z);
 public static Vector3 Sub(Vector3 a,Vector3 b)=>Create(a.x-b.x,a.y-b.y,a.z-b.z);
 public static Vector3 Mul(Vector3 a,float k)=>Create(a.x*k,a.y*k,a.z*k);
 public static Vector3 Mul(float k,Vector3 a)=>Mul(a,k);
 public static Vector3 Div(Vector3 a,float k)=>Create(a.x/k,a.y/k,a.z/k);
 public static float SqrMagnitude(Vector3 a)=>Dot(a,a);
 public static float Magnitude(Vector3 a)=>(float)Math.Sqrt(Dot(a,a));
 public static Vector3 Normalize(Vector3 a){float len=Magnitude(a);return len>1e-5f?Div(a,len):Create();}
 public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
 public static Vector3 Cross(Vector3 a,Vector3 b)=>Create(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
 public static float Distance(Vector3 a,Vector3 b){float x=a.x-b.x,y=a.y-b.y,z=a.z-b.z;return (float)Math.Sqrt(x*x+y*y+z*z);}
 public static Vector3 Lerp(Vector3 a,Vector3 b,float t){t=t<0?0:t>1?1:t;return Create(a.x+(b.x-a.x)*t,a.y+(b.y-a.y)*t,a.z+(b.z-a.z)*t);}
 public static Vector3 Project(Vector3 v,Vector3 n){float d=Dot(n,n);if(d<float.Epsilon)return Create();float k=Dot(v,n)/d;return Create(n.x*k,n.y*k,n.z*k);}
 public static Vector3 ProjectOnPlane(Vector3 v,Vector3 n){var p=Project(v,n);return Create(v.x-p.x,v.y-p.y,v.z-p.z);}
 public static Vector3 ClampMagnitude(Vector3 v,float max){float q=Dot(v,v);if(q<=max*max)return v;float k=max/(float)Math.Sqrt(q);return Create(v.x*k,v.y*k,v.z*k);}
#else
 public static Vector3 Create(float x=0,float y=0,float z=0)=>new Vector3(x,y,z);
 public static Vector3 Add(Vector3 a,Vector3 b)=>a+b;
 public static Vector3 Sub(Vector3 a,Vector3 b)=>a-b;
 public static Vector3 Mul(Vector3 a,float k)=>a*k;
 public static Vector3 Mul(float k,Vector3 a)=>k*a;
 public static Vector3 Div(Vector3 a,float k)=>a/k;
 public static float SqrMagnitude(Vector3 a)=>a.sqrMagnitude;
 public static float Magnitude(Vector3 a)=>a.magnitude;
 public static Vector3 Normalize(Vector3 a)=>a.normalized;
 public static float Dot(Vector3 a,Vector3 b)=>Vector3.Dot(a,b);
 public static Vector3 Cross(Vector3 a,Vector3 b)=>Vector3.Cross(a,b);
 public static float Distance(Vector3 a,Vector3 b)=>Vector3.Distance(a,b);
 public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>Vector3.Lerp(a,b,t);
 public static Vector3 Project(Vector3 a,Vector3 b)=>Vector3.Project(a,b);
 public static Vector3 ProjectOnPlane(Vector3 a,Vector3 b)=>Vector3.ProjectOnPlane(a,b);
 public static Vector3 ClampMagnitude(Vector3 a,float k)=>Vector3.ClampMagnitude(a,k);
#endif
 public static readonly Vector3 Zero=Create(),Up=Create(0,1,0),Down=Create(0,-1,0),Right=Create(1,0,0),Left=Create(-1,0,0),Forward=Create(0,0,1),Back=Create(0,0,-1),One=Create(1,1,1);
 }
}
