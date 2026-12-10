using System;using UnityEngine;
namespace MikuPlayerReplacer
{
    internal static class HairVelocityConstraint
    {
        // Equal and opposite impulses share the correction instead of copying
        // a parent's radial velocity into its child at a curved/contacting bend.
        // Each projection removes energy relative to the translating attachment.
        public static void Project(Vector3[] points,Vector3[] velocity,int passes)
        {
            for(int pass=0;pass<passes;pass++)
            {
                for(int i=1;i<points.Length;i++)Pair(points,velocity,i);
                for(int i=points.Length-1;i>0;i--)Pair(points,velocity,i);
            }
        }
        public static void DampBends(Vector3[] points,Vector3[] velocity,float fraction)
        {
            // A bending damper acts on relative angular motion, not on the
            // whole strand translation. Symmetric impulses only remove energy.
            fraction=Mathf.Clamp01(fraction);
            for(int i=velocity.Length-1;i>0;i--){Vector3 d=points[i]-points[i-1];Vector3 tangent=Vector3.ProjectOnPlane(velocity[i]-velocity[i-1],d);Vector3 impulse=tangent*(fraction*(i==1?1f:.5f));velocity[i]-=impulse;if(i>1)velocity[i-1]+=impulse;}
        }
        private static void Pair(Vector3[] p,Vector3[] v,int i)
        {
            Vector3 d=p[i]-p[i-1];float n=d.sqrMagnitude;if(n<1e-12f)return;d/=(float)Math.Sqrt(n);
            float relative=Vector3.Dot(v[i]-v[i-1],d);
            if(i==1)v[i]-=d*relative;
            else{Vector3 impulse=d*(relative*.5f);v[i]-=impulse;v[i-1]+=impulse;}
        }
    }
}
