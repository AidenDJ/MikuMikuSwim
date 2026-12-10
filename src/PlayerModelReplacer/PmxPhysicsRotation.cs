using System;
using UnityEngine;
namespace MikuPlayerReplacer
{
    internal static class PmxPhysicsRotation
    {
        // PMX/ MMD rigid transforms use XYZ Euler rotations. Unity's Euler
        // convenience API uses a different order; composing the axes explicitly
        // keeps body shapes, joint frames and angular limits in one convention.
        public static Quaternion FromGameDegrees(Vector3 degrees)
        {return Quaternion.AngleAxis(degrees.x,Vector3.right)*Quaternion.AngleAxis(degrees.y,Vector3.up)*Quaternion.AngleAxis(degrees.z,Vector3.forward);}
        public static Quaternion FromSource(Vector3 radians)
        {return FromGameDegrees(new Vector3(-radians.x,radians.y,-radians.z)*MmsMath.Rad2Deg);}
        public static Vector3 ContinuousAngles(Quaternion q,Vector3 reference)
        {
            float n=q.x*q.x+q.y*q.y+q.z*q.z+q.w*q.w;if(n<1e-12f)return reference;float s=2f/n;
            float m02=s*(q.x*q.z+q.y*q.w),m12=s*(q.y*q.z-q.x*q.w),m22=1-s*(q.x*q.x+q.y*q.y),m01=s*(q.x*q.y-q.z*q.w),m00=1-s*(q.y*q.y+q.z*q.z);
            Vector3 a=new Vector3((float)Math.Atan2(-m12,m22),(float)Math.Asin(Math.Max(-1,Math.Min(1,m02))),(float)Math.Atan2(-m01,m00))*MmsMath.Rad2Deg;
            if(Math.Abs(m02)>.999999f){float sign=m02>=0?1f:-1f,m10=s*(q.x*q.y+q.z*q.w),m11=1-s*(q.x*q.x+q.z*q.z);float sum=sign*(float)Math.Atan2(m10,m11)*MmsMath.Rad2Deg;float previous=reference.x+sign*reference.z;float delta=Mathf.DeltaAngle(previous,sum)*.5f;a.x=reference.x+delta;a.z=reference.z+sign*delta;}
            Vector3 b=new Vector3(a.x+180,180-a.y,a.z+180);
            for(int i=0;i<3;i++){a[i]=reference[i]+Mathf.DeltaAngle(reference[i],a[i]);b[i]=reference[i]+Mathf.DeltaAngle(reference[i],b[i]);}
            return (a-reference).sqrMagnitude<=(b-reference).sqrMagnitude?a:b;
        }
    }
}
