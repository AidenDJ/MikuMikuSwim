using System;
using System.Collections.Generic;
using UnityEngine;
namespace MikuPlayerReplacer
{
    internal sealed class MmdHairDefinition
    {
        public readonly PmxRigidBody[] Bodies;public readonly PmxJoint[] Joints;
        public readonly int[] BoneMap;public readonly bool[] Hair,Fixed;
        public MmdHairDefinition(PmxRigidBody[] bodies,PmxJoint[] joints,int[] map,bool[] hair,bool[] fixedRoots)
        {Bodies=bodies;Joints=joints;BoneMap=map;Hair=hair;Fixed=fixedRoots;}
    }
    internal sealed class AuthoredHairCollision:IDisposable
    {
        sealed class Primitive
        {
            public int Source,Shape;public bool Head,Hair;public Transform Bone;public Matrix4x4 Offset,World,Inverse,PreviousWorld;public bool HasPrevious;public Vector3 Size;public float Scale,Bound;public Vector3 Center;
        }
        sealed class AngularAttachment {public Transform Anchor;public Quaternion Frame,RestRelative;public Vector3 Min,Max;}
        readonly Dictionary<Transform,AngularAttachment> attachments=new Dictionary<Transform,AngularAttachment>();
        sealed class Candidate {public Primitive Body;public float Radius;public Vector3 Normal,ContactLocal;public int Epoch=-100;public float Friction;}
        int epoch;
        readonly Dictionary<Transform,Candidate[]> candidateCache=new Dictionary<Transform,Candidate[]>();
        readonly List<Primitive> headObstacles=new List<Primitive>();
        readonly MmdHairDefinition data;readonly List<Primitive> colliders=new List<Primitive>();
        readonly Dictionary<Transform,int> owners=new Dictionary<Transform,int>();readonly HashSet<long> linked=new HashSet<long>();
        public int Count {get{return colliders.Count;}}
        static long Pair(int a,int b){return ((long)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);}
        public AuthoredHairCollision(MmdHairDefinition definition,Transform[] bones,Transform armature)
        {
            data=definition;
            for(int i=0;i<data.Bodies.Length;i++)
            {
                var body=data.Bodies[i];int source=body.Bone;
                if(source<0||source>=data.BoneMap.Length)continue;int bone=data.BoneMap[source];
                if(bone<0||bone>=bones.Length)continue;
                if(body.Mode>0 && data.Hair[source])owners[bones[bone]]=i;
                // Animated body proxies and fully locked attachments are the
                // authored obstacles. Dynamic hair never collides with itself
                // through an additional automatically generated body volume.
                if(body.Mode!=0 && !data.Fixed[source])continue;
                if(body.Shape<0||body.Shape>2)continue;
                Vector3 p=new Vector3(-body.Position.x,body.Position.y,-body.Position.z)*.08f;
                Quaternion r=Quaternion.Euler(-body.Rotation.x*Mathf.Rad2Deg,body.Rotation.y*Mathf.Rad2Deg,-body.Rotation.z*Mathf.Rad2Deg);
                Matrix4x4 world=armature.localToWorldMatrix*Matrix4x4.TRS(p,r,Vector3.one);
                string name=bones[bone].name;
                var primitive=new Primitive{Source=i,Shape=body.Shape,Bone=bones[bone],Offset=bones[bone].worldToLocalMatrix*world,Size=body.Size*.08f,
                    Head=name=="head_rig"||name=="head"||name=="頭"||name=="头",Hair=data.Hair[source]};
                colliders.Add(primitive);if(primitive.Head)headObstacles.Add(primitive);
            }
            // Joint distance to animated anchors also supports MMD lattice
            // rigs whose deform bones are siblings rather than a bone chain.
            var depth=new int[data.Bodies.Length];var links=new List<int>[depth.Length];var pending=new Queue<int>();
            for(int i=0;i<depth.Length;i++){depth[i]=int.MaxValue;if(data.Bodies[i].Mode==0){depth[i]=0;pending.Enqueue(i);}}
            foreach(var joint in data.Joints)
            {
                int a=joint.RigidA,b=joint.RigidB;if(joint.Type!=0||a<0||b<0||a>=depth.Length||b>=depth.Length)continue;
                if(links[a]==null)links[a]=new List<int>();if(links[b]==null)links[b]=new List<int>();links[a].Add(b);links[b].Add(a);
            }
            while(pending.Count>0){int a=pending.Dequeue();if(links[a]==null)continue;foreach(int b in links[a])if(depth[b]==int.MaxValue){depth[b]=depth[a]+1;pending.Enqueue(b);}}
            foreach(var joint in data.Joints)
            {
                int a=joint.RigidA,b=joint.RigidB;if(a<0||b<0||a>=data.Bodies.Length||b>=data.Bodies.Length)continue;
                linked.Add(Pair(a,b));
                for(int side=0;side<2;side++)
                {
                    int own=side==0?a:b,other=side==0?b:a;
                    var body=data.Bodies[own];var anchor=data.Bodies[other];
                    if(body.Bone<0||anchor.Bone<0||body.Bone>=data.BoneMap.Length||anchor.Bone>=data.BoneMap.Length)continue;
                    if(joint.Type!=0 || body.Mode==0)continue;
                    int ownBone=data.BoneMap[body.Bone],anchorBone=data.BoneMap[anchor.Bone];
                    if(ownBone<0||anchorBone<0||ownBone>=bones.Length||anchorBone>=bones.Length)continue;
                    // Only ancestral constraints drive a bone. Lateral links must not
                    // make two dynamic strands constrain each other recursively.
                    if(bones[ownBone]==bones[anchorBone] || (anchor.Mode!=0&&!data.Fixed[anchor.Bone]&&!bones[ownBone].IsChildOf(bones[anchorBone])&&depth[other]>=depth[own]))continue;
                    Quaternion frame=armature.rotation*Quaternion.Euler(-joint.Rotation.x*Mathf.Rad2Deg,joint.Rotation.y*Mathf.Rad2Deg,-joint.Rotation.z*Mathf.Rad2Deg);
                    attachments[bones[ownBone]]=new AngularAttachment{Anchor=bones[anchorBone],Frame=Quaternion.Inverse(bones[anchorBone].rotation)*frame,RestRelative=Quaternion.Inverse(bones[anchorBone].rotation)*bones[ownBone].rotation,
                        Min=new Vector3(-joint.RotationMax.x,joint.RotationMin.y,-joint.RotationMax.z)*Mathf.Rad2Deg,
                        Max=new Vector3(-joint.RotationMin.x,joint.RotationMax.y,-joint.RotationMin.z)*Mathf.Rad2Deg};
                    if(side==0){var entry=attachments[bones[ownBone]];Vector3 lo=entry.Min;entry.Min=-entry.Max;entry.Max=-lo;}
                }
            }
            Refresh();
        }
        public void Refresh()
        {
            epoch++;
            foreach(var p in colliders)
            {
                Matrix4x4 next=p.Bone.localToWorldMatrix*p.Offset;
                p.PreviousWorld=p.HasPrevious?p.World:next;p.HasPrevious=true;p.World=next;
                p.Inverse=p.World.inverse;p.Scale=p.World.MultiplyVector(Vector3.right).magnitude;
                float scale=Mathf.Max(p.Scale,Mathf.Max(p.World.MultiplyVector(Vector3.up).magnitude,p.World.MultiplyVector(Vector3.forward).magnitude));
                p.Center=p.World.GetColumn(3);p.Bound=(p.Shape==0?p.Size.x:p.Shape==2?p.Size.x+p.Size.y*.5f:p.Size.magnitude)*scale;
            }
        }
        bool Eligible(Transform bone,Primitive target,out float radius)
        {
            radius=.002f;int own;
            if(!owners.TryGetValue(bone,out own))return !target.Hair;
            var a=data.Bodies[own];var b=data.Bodies[target.Source];
            radius=Mathf.Max(.001f,a.Size.x*.08f*target.Scale);
            return own!=target.Source&&!linked.Contains(Pair(own,target.Source))
                &&(a.NonCollisionMask&(1<<b.Group))==0&&(b.NonCollisionMask&(1<<a.Group))==0;
        }
        Candidate[] Candidates(Transform bone)
        {
            Candidate[] cached;if(candidateCache.TryGetValue(bone,out cached))return cached;
            var list=new List<Candidate>();
            foreach(var p in colliders)
            {
                float radius;if(!Eligible(bone,p,out radius))continue;
                int own;float friction=owners.TryGetValue(bone,out own)?data.Bodies[own].Friction*data.Bodies[p.Source].Friction:0f;
                list.Add(new Candidate{Body=p,Radius=radius,Friction=Mathf.Clamp(friction,0f,10f)});
            }
            cached=list.ToArray();candidateCache[bone]=cached;return cached;
        }
        static float Distance(Primitive p,Vector3 local,out Vector3 normal,out Vector3 surface)
        {
            if(p.Shape==0 || p.Shape==2)
            {
                Vector3 center=Vector3.zero;
                if(p.Shape==2)center.y=Mathf.Clamp(local.y,-p.Size.y*.5f,p.Size.y*.5f);
                Vector3 d=local-center;float length=d.magnitude;
                normal=length>1e-7f?d/length:Vector3.back;surface=center+normal*p.Size.x;
                return length-p.Size.x;
            }
            Vector3 q=new Vector3(Mathf.Abs(local.x)-p.Size.x,Mathf.Abs(local.y)-p.Size.y,Mathf.Abs(local.z)-p.Size.z);
            Vector3 outside=new Vector3(Mathf.Max(q.x,0),Mathf.Max(q.y,0),Mathf.Max(q.z,0));
            if(outside.sqrMagnitude>1e-12f)
            {
                surface=new Vector3(Mathf.Clamp(local.x,-p.Size.x,p.Size.x),Mathf.Clamp(local.y,-p.Size.y,p.Size.y),Mathf.Clamp(local.z,-p.Size.z,p.Size.z));
                normal=(local-surface).normalized;return outside.magnitude;
            }
            int axis=q.x>q.y?(q.x>q.z?0:2):(q.y>q.z?1:2);normal=Vector3.zero;normal[axis]=local[axis]<0?-1:1;
            surface=local;surface[axis]=normal[axis]*p.Size[axis];return q[axis];
        }
        public Quaternion BoundSwing(Transform bone,Quaternion swing)
        {
            AngularAttachment attachment;if(!attachments.TryGetValue(bone,out attachment))return swing;
            Quaternion frame=attachment.Anchor.rotation*attachment.Frame;
            Vector3 angles=(Quaternion.Inverse(frame)*swing*frame).eulerAngles;
            for(int axis=0;axis<3;axis++)
            {
                angles[axis]=Mathf.DeltaAngle(0,angles[axis]);
                if(attachment.Min[axis]<=attachment.Max[axis])angles[axis]=Mathf.Clamp(angles[axis],attachment.Min[axis],attachment.Max[axis]);
            }
            return frame*Quaternion.Euler(angles)*Quaternion.Inverse(frame);
        }
        public Quaternion ConstrainPose(Transform bone,Quaternion proposed,Vector3 localDirection,float length)
        {
            AngularAttachment attachment;
            if(!attachments.TryGetValue(bone,out attachment))return proposed;
            Quaternion reference=attachment.Anchor.rotation*attachment.RestRelative;
            Quaternion accepted=BoundSwing(bone,proposed*Quaternion.Inverse(reference))*reference;
            // PMX collision masks intentionally skip connected bodies. Preserve
            // the author's rest overlap while stopping the rendered fringe from
            // entering the skull beyond it.
            Vector3 authored=bone.position+reference*localDirection*length;
            for(int attempt=0;attempt<8;attempt++)
            {
                Vector3 endpoint=bone.position+accepted*localDirection*length;
                if(!DeeperSegment(bone,bone.position,endpoint,authored))break;
                accepted=BoundSwing(bone,Quaternion.Slerp(reference,accepted,.5f)*Quaternion.Inverse(reference))*reference;
            }
            return accepted;
        }
        public bool Deeper(Transform bone,Vector3 candidate,Vector3 authored)
        {
            foreach(var p in colliders)
            {
                float radius;if(!Eligible(bone,p,out radius))continue;
                if((candidate-p.Center).sqrMagnitude>Mathf.Pow(p.Bound+radius,2))continue;Vector3 n,s;
                float current=Distance(p,p.Inverse.MultiplyPoint3x4(candidate),out n,out s)*p.Scale;
                float rest=Distance(p,p.Inverse.MultiplyPoint3x4(authored),out n,out s)*p.Scale;
                if(current<Mathf.Min(radius,rest)-.001f)return true;
            }
            return false;
        }
        public bool DeeperSegment(Transform bone,Vector3 origin,Vector3 candidate,Vector3 authored)
        {
            // This is a render-surface safeguard. Directly linked MMD bodies
            // normally skip contact and rely on their angular joint; they still
            // must not allow the fringe surface to tunnel through the skull.
            foreach(var p in headObstacles)
                for(int step=1;step<=4;step++)
                {
                    float t=step*.25f;Vector3 n,s;
                    Vector3 current=Vector3.Lerp(origin,candidate,t),rest=Vector3.Lerp(origin,authored,t);
                    if((current-p.Center).sqrMagnitude>(p.Bound+.002f)*(p.Bound+.002f))continue;
                    float depth=Distance(p,p.Inverse.MultiplyPoint3x4(current),out n,out s)*p.Scale;
                    float baseline=Distance(p,p.Inverse.MultiplyPoint3x4(rest),out n,out s)*p.Scale;
                    if(depth<Mathf.Min(.002f,baseline)-.001f)return true;
                }
            return false;
        }
        public Vector3 FilterVelocity(Transform bone,Vector3 velocity)
        {return FilterContactVelocity(bone,velocity,velocity);}
        public Vector3 FilterContactVelocity(Transform bone,Vector3 velocity,Vector3 incoming)
        {return FilterContactRelativeVelocity(bone,velocity,incoming,true);}
        public Vector3 FilterContactRelativeVelocity(Transform bone,Vector3 velocity,Vector3 incoming,bool carrySurface)
        {
            foreach(var contact in Candidates(bone))
            {
                if(contact.Epoch!=epoch)continue;
                Vector3 normal=contact.Body.World.MultiplyVector(contact.Normal).normalized;
                // The integrator stores per-frame displacement. Carry the
                // normal component of a moving/rotating surface into that same
                // history rather than repeatedly correcting position alone.
                Vector3 bodyStep=carrySurface?contact.Body.World.MultiplyPoint3x4(contact.ContactLocal)
                    -contact.Body.PreviousWorld.MultiplyPoint3x4(contact.ContactLocal):Vector3.zero;
                if(bodyStep.sqrMagnitude>.0625f)bodyStep=Vector3.zero; // pose reset/teleport
                Vector3 relative=velocity-bodyStep;
                float inward=Vector3.Dot(relative,normal);
                float impulse=Mathf.Max(0f,Mathf.Max(-inward,-Vector3.Dot(incoming-bodyStep,normal)));
                if(inward<0f)relative-=normal*inward;
                Vector3 outward=normal*Mathf.Max(0f,Vector3.Dot(relative,normal));
                Vector3 tangent=relative-outward;float speed=tangent.magnitude;
                if(speed>1e-7f)tangent*=Mathf.Max(0f,1f-contact.Friction*impulse/speed);
                velocity=bodyStep+outward+tangent;
            }
            return velocity;
        }
        static void PreferredSurface(Primitive p,Vector3 local,Vector3 preferred,out Vector3 normal,out Vector3 surface)
        {
            normal=preferred.normalized;
            if(p.Shape==0||p.Shape==2)
            {
                Vector3 center=Vector3.zero;if(p.Shape==2)center.y=Mathf.Clamp(local.y,-p.Size.y*.5f,p.Size.y*.5f);
                surface=center+normal*p.Size.x;return;
            }
            int axis=Mathf.Abs(normal.x)>Mathf.Abs(normal.y)?(Mathf.Abs(normal.x)>Mathf.Abs(normal.z)?0:2):(Mathf.Abs(normal.y)>Mathf.Abs(normal.z)?1:2);
            float sign=normal[axis]<0?-1f:1f;normal=Vector3.zero;normal[axis]=sign;surface=local;surface[axis]=sign*p.Size[axis];
        }
        public Vector3 Resolve(Transform bone,Vector3 origin,Vector3 point,float length,Vector3 rest)
        {return ResolveSurface(bone,origin,point,length,rest,Vector3.zero,Vector3.zero,0f);}
        public Vector3 ResolveSurface(Transform bone,Vector3 origin,Vector3 point,float length,Vector3 rest,Vector3 shell0,Vector3 shell1,float padding)
        {
            if(length<1e-6f)return point;
            Candidate[] candidates=Candidates(bone);
            for(int pass=0;pass<2;pass++)foreach(var candidate in candidates)
            {
                Primitive p=candidate.Body;float radius=Mathf.Max(candidate.Radius,padding);
                Vector3 axis=point-origin;float fraction=Mathf.Clamp01(Vector3.Dot(p.Center-origin,axis)/Mathf.Max(1e-12f,axis.sqrMagnitude));
                float bound=p.Bound+radius+Mathf.Max(shell0.magnitude,shell1.magnitude);
                if((p.Center-origin-axis*fraction).sqrMagnitude>bound*bound)continue;
                for(int k=1;k<=4;k++)
                {
                    float f=k*.25f;Vector3 shell=Vector3.Lerp(shell0,shell1,f),sample=Vector3.Lerp(origin,point,f)+shell,normal,surface;
                    float distance=Distance(p,p.Inverse.MultiplyPoint3x4(sample),out normal,out surface)*p.Scale;
                    // Keep resting contact active inside the separation band. Losing
                    // it on every corrected frame alternated gravity and impact.
                    if(distance>=radius-.0005f)
                    {
                        if(distance<=radius+.0005f){candidate.Normal=normal;candidate.ContactLocal=p.Inverse.MultiplyPoint3x4(sample);candidate.Epoch=epoch;}
                        continue;
                    }
                    // Deep contacts retain their previous exit side. Tiny body
                    // movements must not flip a buried sample to the opposite face.
                    if(candidate.Epoch>=epoch-1 && candidate.Normal.sqrMagnitude>.5f
                        && distance<-.002f*p.Scale && Vector3.Dot(normal,candidate.Normal)<.25f)
                        PreferredSurface(p,p.Inverse.MultiplyPoint3x4(sample),candidate.Normal,out normal,out surface);
                    Vector3 worldNormal=p.World.MultiplyVector(normal).normalized;
                    float plane=(Vector3.Dot(p.World.MultiplyPoint3x4(surface)-shell-origin,worldNormal)+radius)/f;
                    float cosine=plane/length;if(cosine>1||cosine< -1)continue;
                    Vector3 direction=(point-origin).normalized;if(Vector3.Dot(direction,worldNormal)>=cosine)continue;
                    Vector3 tangent=Vector3.ProjectOnPlane(direction,worldNormal);
                    if(tangent.sqrMagnitude<1e-10f)tangent=Vector3.ProjectOnPlane(rest,worldNormal);
                    if(tangent.sqrMagnitude<1e-10f)tangent=Vector3.Cross(worldNormal,Mathf.Abs(worldNormal.y)<.8f?Vector3.up:Vector3.right);
                    point=origin+length*(worldNormal*cosine+tangent.normalized*Mathf.Sqrt(Mathf.Max(0,1-cosine*cosine)));
                    candidate.Normal=normal;candidate.ContactLocal=surface+normal*(radius/Mathf.Max(p.Scale,1e-6f));candidate.Epoch=epoch;
                }
            }
            return point;
        }
        public void Dispose(){}
    }
}
