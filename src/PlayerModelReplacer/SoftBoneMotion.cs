using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace MikuPlayerReplacer
{
    // Small soft parts need an angular response, not the unconstrained world-space
    // tail used for long hair. Never translate/scale a skin bone to fake elasticity.
    internal sealed class SoftBoneSettings
    {
        public int Kind; // 1 breast, 2 ear
        public float Limit, Damping, Frequency;
        public static SoftBoneSettings Create(int kind, float drag)
        {
            return new SoftBoneSettings { Kind=kind, Limit=kind==1?12f:22f,
                Damping=kind==1?Mathf.Lerp(.65f,1f,Mathf.Clamp01(drag)):Mathf.Lerp(.9f,1.25f,Mathf.Clamp01(drag)), Frequency=kind==1?12f:14f };
        }
        private static readonly Regex Ear=new Regex(@"(^|[^a-z])(ears?)([lr0-9_ .-]|$)|^ear[lr][0-9]*$",RegexOptions.IgnoreCase);
        public static int Identify(string name)
        {
            string n=(name??"").ToLowerInvariant();
            // Chest is a humanoid torso joint; earrings are rigid accessories.
            if(n=="chest" || n=="upperchest" || n.Contains("earring") || n.Contains("耳飾") || n.Contains("耳环"))return 0;
            if(n.Contains("breast")||n.Contains("bust")||n.Contains("boob")||n.Contains("乳")||n.Contains("胸"))return 1;
            if(n.Contains("耳")||n.Contains("mimi")||Ear.IsMatch(n))return 2;
            return 0;
        }
    }

    internal sealed class SoftBoneMotion
    {
        public readonly Transform Bone;
        public readonly SoftBoneSettings Settings;
        private readonly Quaternion _rest;
        private readonly Vector3 _axis;
        private Vector3 _lastPosition,_lastVelocity,_angle,_velocity;
        private Quaternion _lastRotation,_lastPose;
        private bool _ready;
        public SoftBoneMotion(Transform bone,SoftBoneSettings settings,Vector3 axis,int depth)
        {
            Bone=bone;Settings=new SoftBoneSettings {Kind=settings.Kind,Damping=settings.Damping,
                Frequency=settings.Frequency,Limit=settings.Limit/(settings.Kind==1?(depth+1):((depth+1)*(depth+1)))};
            _rest=bone.localRotation;
            _axis=MmsVector.SqrMagnitude(axis)>1e-8f?(MmsRotation.Mul(_rest,MmsVector.Normalize(axis))):(MmsRotation.Mul(_rest,Vector3.forward));
        }
        public void Step(float dt,bool enabled)
        {
            if(Bone==null || Bone.parent==null)return;
            if(enabled&&dt<=0f&&_ready){Bone.localRotation=_lastPose;return;}
            Transform parent=Bone.parent;
            Vector3 position=Bone.position;Quaternion rotation=parent.rotation;
            if(!enabled || !_ready || dt<=0f || dt>.1f || MmsVector.SqrMagnitude((MmsVector.Sub(position,_lastPosition)))>.5625f
                || Quaternion.Angle(rotation,_lastRotation)>100f)
            {
                _angle=_velocity=_lastVelocity=Vector3.zero;_ready=true;
                _lastPosition=position;_lastRotation=rotation;Bone.localRotation=_rest;_lastPose=_rest;return;
            }
            Vector3 speed=MmsVector.Div((MmsVector.Sub(position,_lastPosition)),dt);
            Vector3 acceleration=MmsVector.ClampMagnitude(MmsVector.Div((MmsVector.Sub(speed,_lastVelocity)),dt),50f);
            Quaternion turn=MmsRotation.Mul(MmsRotation.Inverse(_lastRotation),rotation);
            if(turn.w<0f)turn=new Quaternion(-turn.x,-turn.y,-turn.z,-turn.w);
            float degrees;Vector3 turnAxis;turn.ToAngleAxis(out degrees,out turnAxis);
            Vector3 turnSpeed=degrees<.001f?Vector3.zero:MmsVector.ClampMagnitude(MmsVector.Mul(turnAxis,(degrees/dt)),720f);
            // Parent-local acceleration avoids feeding continuous forward speed
            // into the spring. Constant swimming therefore settles to rest.
            Vector3 drive=MmsVector.Sub(MmsVector.Mul(-MmsVector.Cross(_axis,parent.InverseTransformDirection(acceleration))
,(Settings.Kind==1?65f:90f)),MmsVector.Mul(turnSpeed,(Settings.Kind==1?2f:3f)));
            int steps=Mathf.Max(1,Mathf.CeilToInt(dt*120f));float h=dt/steps,w=Settings.Frequency;
            for(int i=0;i<steps;i++)
            {
                _velocity+=MmsVector.Mul((MmsVector.Sub(MmsVector.Sub(drive,MmsVector.Mul(_angle,(w*w))),MmsVector.Mul(_velocity,(2f*Settings.Damping*w)))),h);
                _angle+=MmsVector.Mul(_velocity,h);
                if(MmsVector.SqrMagnitude(_angle)>Settings.Limit*Settings.Limit)
                {
                    _angle=MmsVector.ClampMagnitude(_angle,Settings.Limit);
                    // Remove outward velocity with the pose correction, so a
                    // limit never stores an impulse for the following frame.
                    if(MmsVector.SqrMagnitude(_angle)>1e-10f)
                    {Vector3 outward=MmsVector.Normalize(_angle);float v=MmsVector.Dot(_velocity,outward);if(v>0f)_velocity-=MmsVector.Mul(outward,v);}
                    else _velocity=Vector3.zero;
                }
            }
            float angle=MmsVector.Magnitude(_angle);
            Bone.localRotation=MmsRotation.Mul((angle>1e-5f?Quaternion.AngleAxis(angle,MmsVector.Div(_angle,angle)):Quaternion.identity),_rest);
            _lastPose=Bone.localRotation;
            _lastPosition=position;_lastRotation=rotation;_lastVelocity=speed;
        }
    }
}
