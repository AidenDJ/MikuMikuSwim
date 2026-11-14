using System;
using UnityEngine;
namespace MikuPlayerReplacer
{
    // World-space particles. Only the attachment point is kinematic; bending
    // preserves local rest curvature without pulling the whole strand to its pose.
    internal sealed class HairDynamics
    {
        readonly Vector3[] velocity,before,predicted,restDirection,restOffsets;
        readonly float[] lengths;
        public Vector3 Flow;
        public Vector3 Velocity(int index){return velocity[index];}
        public void SetVelocity(int index,Vector3 value){velocity[index]=value;}
        Vector3 lastAnchor;bool initialized;
        public HairDynamics(Vector3[] points,float[] segmentLengths,Vector3[] restLocal)
        {
            restOffsets=(Vector3[])restLocal.Clone();
            int n=points.Length;velocity=new Vector3[n];before=new Vector3[n];predicted=new Vector3[n];restDirection=new Vector3[n-1];lengths=segmentLengths;
            for(int i=0;i<restDirection.Length;i++)restDirection[i]=(restLocal[i+1]-restLocal[i]).normalized;
        }
        public void Step(Vector3[] points,float dt,Matrix4x4 root,Vector3 restAnchor,float gravity,float damping,float bend,Action contact)
        {
            if(dt<=0||points.Length<2)return;
            Vector3 anchor=root.MultiplyPoint3x4(restAnchor);
            if(!initialized||(anchor-lastAnchor).sqrMagnitude>1f)
            {Array.Clear(velocity,0,velocity.Length);for(int i=0;i<points.Length;i++)points[i]=root.MultiplyPoint3x4(restAnchor)+root.MultiplyVector(RestOffset(i));initialized=true;}
            lastAnchor=anchor;
            int steps=Mathf.Clamp(Mathf.CeilToInt(dt*120f),1,6);float h=Mathf.Min(dt,.05f)/steps;
            float drag=Mathf.Exp(-Mathf.Max(0,damping)*h),curvature=1f-Mathf.Exp(-Mathf.Max(0,bend)*h);
            for(int step=0;step<steps;step++)
            {
                Array.Copy(points,before,points.Length);points[0]=anchor;
                for(int i=1;i<points.Length;i++)
                {velocity[i]=velocity[i]*drag+(Vector3.down*gravity+Flow)*h;points[i]+=velocity[i]*h;}
                for(int i=1;i<points.Length;i++)
                {
                    Vector3 direction=points[i]-points[i-1];
                    if(direction.sqrMagnitude<1e-12f)direction=root.MultiplyVector(restDirection[i-1]);
                    if(i>1)
                    {
                        Vector3 parent=points[i-1]-points[i-2];
                        Vector3 restParent=root.MultiplyVector(restDirection[i-2]);
                        Vector3 target=Quaternion.FromToRotation(restParent,parent)*root.MultiplyVector(restDirection[i-1]);
                        direction=Vector3.Slerp(direction.normalized,target.normalized,curvature);
                    }
                    points[i]=points[i-1]+direction.normalized*lengths[i-1];
                }
                Array.Copy(points,predicted,points.Length);
                if(contact!=null)contact();
                for(int i=1;i<points.Length;i++)
                {
                    Vector3 correction=points[i]-predicted[i];float norm=correction.sqrMagnitude;
                    if(norm>1e-12f){float inward=Vector3.Dot(velocity[i],correction);if(inward<0)velocity[i]-=correction*(inward/norm);}
                    // Length constraints remove longitudinal energy without
                    // turning contact projection into a bounce impulse.
                    velocity[i]=Vector3.ProjectOnPlane(velocity[i],points[i]-points[i-1]);
                }
            }
        }
        Vector3 RestOffset(int i){return restOffsets[i]-restOffsets[0];}
        public void Reset(){initialized=false;Array.Clear(velocity,0,velocity.Length);}
    }
}
