using System;
using System.Reflection;
using UnityEngine;
public static class ValidateHeldArmPole
{
    public static void Validate(Assembly assembly)
    {
        var type=assembly.GetType("MikuPlayerReplacer.HeldArmPole",true);var anatomical=type.GetMethod("Anatomical");var constrain=type.GetMethod("Constrain");int cases=0;
        foreach(int side in new[]{0,1})foreach(float pitch in new[]{-90f,-60f,0,60,90,150})
        foreach(Vector3 target in new[]{new Vector3(.15f,-.2f,.3f),Vector3.down,Vector3.up,Vector3.right,Vector3.forward,new Vector3(0,-.95f,.3f)})
        {
            var rotation=Quaternion.Euler(pitch,37,19);var direction=target.normalized;
            var baseline=(Vector3)anatomical.Invoke(null,new object[]{side,direction,Quaternion.identity});
            var rotated=(Vector3)anatomical.Invoke(null,new object[]{side,rotation*direction,rotation});
            if(Vector3.Angle(rotation*baseline,rotated)>.1f||Mathf.Abs(Vector3.Dot(rotated,rotation*direction))>.001f)throw new Exception("Elbow pole changed with world orientation");
            if(direction.y<-.85f&&direction.z>.1f&&Vector3.Dot(baseline,Vector3.forward)>.001f)throw new Exception("Downward reach inherited the headward/front elbow bias");
            foreach(float turn in new[]{-179f,-120f,-61f,-30f,0,30,61,179})
            {
                var candidate=Quaternion.AngleAxis(turn,rotation*direction)*rotated;
                var limited=(Vector3)constrain.Invoke(null,new object[]{side,candidate,rotation*direction,rotation});
                if(float.IsNaN(limited.x)||Mathf.Abs(Vector3.Dot(limited,rotation*direction))>.001f||Vector3.Dot(limited,rotated)<.49f)throw new Exception("Elbow safety cone failed");
                if(direction.y>.65f&&Vector3.Dot(limited,Vector3.ProjectOnPlane(rotation*Vector3.forward,rotation*direction))<-.001f)throw new Exception("Headward swim elbow dorsal flip");
                cases++;
            }
        }
        Debug.Log("HELD_ARM_POLE_PASS cases="+cases+" downwardReach=rearAllowed headwardSwim=ventralGuarded");
    }
}
