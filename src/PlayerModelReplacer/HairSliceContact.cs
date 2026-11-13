using UnityEngine;
namespace MikuPlayerReplacer
{
    internal static class HairSliceContact
    {
        // Contact against the measured elliptical cross-section, not a circle
        // with its largest radius. Such circles inflate a flat back into a ball.
        public static Vector3 Resolve(Vector3 origin,Vector3 point,Vector3 shell0,Vector3 shell1,
            float length,Vector3 rest,ClothCollisionPose pose,Vector3[] frames,Vector2[] radii,
            float y0,float step,float cap,float margin)
        {
            if(!pose.Valid||frames.Length==0||step<=0)return point;
            for(int pass=0;pass<2;pass++)for(int k=1;k<=4;k++)
            {
                float f=k*.25f;Vector3 shell=Vector3.Lerp(shell0,shell1,f);
                Vector3 sample=Vector3.Lerp(origin,point,f)+shell,local=pose.ToLocal(sample);
                float index=(local.y-y0)/step-.5f,fade=1;
                float outside=index<-.5f?(-index-.5f)*step:index>frames.Length-.5f?(index-frames.Length+.5f)*step:0;
                if(outside>0){if(cap<=0||outside>=cap)continue;fade=Mathf.Sqrt(1-outside*outside/(cap*cap));}
                index=Mathf.Clamp(index,0,frames.Length-1);int a=(int)index,b=Mathf.Min(a+1,frames.Length-1);float t=index-a;
                Vector3 center=Vector3.Lerp(frames[a],frames[b],t);Vector2 radius=Vector2.Lerp(radii[a],radii[b],t)*fade;
                radius+=Vector2.one*(margin/Mathf.Max(.0001f,Mathf.Abs(pose.Scale)));
                if(radius.x<.0001f||radius.y<.0001f)continue;
                float x=local.x-center.x,z=local.z-center.z;
                if(x*x/(radius.x*radius.x)+z*z/(radius.y*radius.y)>=1)continue;
                Vector3 normal=new Vector3(x/(radius.x*radius.x),0,z/(radius.y*radius.y));
                if(normal.sqrMagnitude<1e-10f){normal=pose.InverseRotation*rest;normal.y=0;}
                if(normal.sqrMagnitude<1e-10f)normal=Vector3.back;
                normal.Normalize();float support=Mathf.Sqrt(radius.x*radius.x*normal.x*normal.x+radius.y*radius.y*normal.z*normal.z);
                Vector3 surface=new Vector3(center.x+radius.x*radius.x*normal.x/support,local.y,center.z+radius.y*radius.y*normal.z/support);
                Vector3 worldNormal=Quaternion.Inverse(pose.InverseRotation)*normal;
                float plane=Vector3.Dot(pose.ToWorld(surface)-shell-origin,worldNormal)/f;
                float cosine=plane/length;if(cosine>1||cosine< -1)continue;
                Vector3 direction=(point-origin).normalized;
                if(Vector3.Dot(direction,worldNormal)>=cosine)continue;
                Vector3 tangent=Vector3.ProjectOnPlane(direction,worldNormal);
                if(tangent.sqrMagnitude<1e-10f)tangent=Vector3.ProjectOnPlane(rest,worldNormal);
                if(tangent.sqrMagnitude<1e-10f)tangent=Vector3.Cross(worldNormal,Mathf.Abs(worldNormal.y)<.8f?Vector3.up:Vector3.right);
                point=origin+length*(worldNormal*cosine+tangent.normalized*Mathf.Sqrt(Mathf.Max(0,1-cosine*cosine)));
            }
            return point;
        }
    }
}
