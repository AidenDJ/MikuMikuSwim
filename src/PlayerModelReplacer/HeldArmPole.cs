using UnityEngine;

namespace MikuPlayerReplacer
{
    internal static class HeldArmPole
    {
        public static Vector3 Anatomical(int side,Vector3 direction,Quaternion torso)
        {
            Vector3 outward=torso*(side==0?Vector3.left:Vector3.right),down=torso*Vector3.down,front=torso*Vector3.forward;
            float headward=Vector3.Dot(direction,torso*Vector3.up);
            // Looking toward the feet must not inherit the headward-swimming
            // chest-front bias. It pushes a down-reaching elbow up/in front.
            float frontWeight=.45f*(1-Mathf.InverseLerp(-.25f,-.85f,headward));
            Vector3 pole=Vector3.ProjectOnPlane(outward*.7f+down*.55f+front*frontWeight,direction);
            if(headward>.65f)
            {
                Vector3 ventral=Vector3.ProjectOnPlane(front,direction);float length=ventral.sqrMagnitude;
                if(length>1e-8f&&Vector3.Dot(pole,ventral)<0){pole-=ventral*(Vector3.Dot(pole,ventral)/length);pole+=ventral.normalized*.2f;}
            }
            if(pole.sqrMagnitude<1e-6f)pole=Vector3.ProjectOnPlane(outward,direction);
            if(pole.sqrMagnitude<1e-6f)pole=Vector3.ProjectOnPlane(down,direction);
            return pole.normalized;
        }
        public static Vector3 Constrain(int side,Vector3 candidate,Vector3 direction,Quaternion torso)
        {
            Vector3 safe=Anatomical(side,direction,torso);candidate=Vector3.ProjectOnPlane(candidate,direction);
            if(candidate.sqrMagnitude<1e-8f)return safe;candidate.Normalize();float alignment=Vector3.Dot(candidate,safe);
            Vector3 limited=alignment<=0?safe:alignment>=.5f?candidate:Vector3.RotateTowards(safe,candidate,MmsMath.PI/3,0).normalized;
            if(Vector3.Dot(direction,torso*Vector3.up)>.65f)
            {Vector3 ventral=Vector3.ProjectOnPlane(torso*Vector3.forward,direction);if(ventral.sqrMagnitude>1e-8f&&Vector3.Dot(limited,ventral)<0)return safe;}
            return limited;
        }
    }
}
