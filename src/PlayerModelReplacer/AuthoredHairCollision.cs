using System;
using System.Collections.Generic;
using UnityEngine;
namespace MikuPlayerReplacer
{
    internal sealed class MmdHairDefinition
    {
        public readonly PmxRigidBody[] Bodies;public readonly PmxJoint[] Joints;public PmxBone[] SourceBones;public int[] PhysicsParents;
        public readonly int[] BoneMap;public readonly bool[] Hair,Fixed;
        public MmdHairDefinition(PmxRigidBody[] bodies,PmxJoint[] joints,int[] map,bool[] hair,bool[] fixedRoots)
        {Bodies=bodies;Joints=joints;BoneMap=map;Hair=hair;Fixed=fixedRoots;}
    }
    internal sealed class AuthoredHairCollision:IDisposable
    {
        sealed class Primitive
        {
            public int Source,Shape;public bool Head,Hair,Anatomical,HasPose,Moving;public Transform Bone;public Matrix4x4 Offset,World,PreviousWorld,Inverse;public Vector3 Size;public float Scale,Bound;public Vector3 Center,Extent;
        }
        sealed class AngularAttachment {public Transform Anchor;public Quaternion Frame,RestRelative;public Vector3 Min,Max,AngleReference;public bool HasAngleReference,Inverse;}
        readonly Dictionary<Transform,AngularAttachment> attachments=new Dictionary<Transform,AngularAttachment>();
        sealed class ContactSet {public int Epoch=-100;public bool Sorted;public readonly List<Candidate> Active=new List<Candidate>();}
        static readonly Comparison<Candidate> ContactOrder=(a,b)=>a.Order.CompareTo(b.Order);
        readonly Dictionary<Transform,ContactSet> contactSets=new Dictionary<Transform,ContactSet>();
        sealed class Candidate {public ContactSet Set;public int Order;public Primitive Body;public float Radius;public Vector3 Normal,LocalPoint;public int Epoch=-100;public float Friction;public float[] RestClearance;}
        int epoch;
        readonly Dictionary<Transform,Candidate[]> candidateCache=new Dictionary<Transform,Candidate[]>();
        readonly Dictionary<Transform,Candidate[]> headCandidateCache=new Dictionary<Transform,Candidate[]>();
        readonly HashSet<Transform> capturedRest=new HashSet<Transform>();
        readonly List<Primitive> headObstacles=new List<Primitive>();
        readonly MmdHairDefinition data;readonly List<Primitive> colliders=new List<Primitive>();
        readonly Dictionary<Transform,int> owners=new Dictionary<Transform,int>();readonly HashSet<long> linked=new HashSet<long>();
        public int Count {get{return colliders.Count;}}
        public int DebugBodyCount {get{return colliders.Count;}}
        public void DebugBody(int index,out Matrix4x4 matrix,out Vector3 size,out int shape,out string label){var body=colliders[index];matrix=body.World;size=body.Size;shape=body.Shape;label=body.Bone!=null?body.Bone.name:"";}
        public bool HasOwner(Transform bone){return owners.ContainsKey(bone);}
        public bool Moving {get;private set;}
        public bool HasTightAttachment(Transform[] bones){foreach(var bone in bones){AngularAttachment a;if(attachments.TryGetValue(bone,out a)){Vector3 span=MmsVector.Sub(a.Max,a.Min);if(span.x>0.1f&&span.z>0.1f&&span.x<=25f&&span.z<=25f)return true;}}return false;}
        public bool NearbyMoving(Transform[] bones,Vector3[] points)
        {
            for(int i=0;i<bones.Length;i++)foreach(var candidate in Candidates(bones[i]))
            {
                var p=candidate.Body;if(!p.Moving)continue;
                Vector3 a=points[i],axis=MmsVector.Sub(points[i+1],a);
                float t=Mathf.Clamp01(MmsVector.Dot(MmsVector.Sub(p.Center,a),axis)/Mathf.Max(1e-12f,MmsVector.SqrMagnitude(axis)));
                float reach=p.Bound+candidate.Radius+.05f;
                if(MmsVector.SqrMagnitude((MmsVector.Sub(MmsVector.Sub(p.Center,a),MmsVector.Mul(axis,t))))>reach*reach)continue;
                for(int sample=0;sample<=4;sample++)
                {
                    Vector3 normal,surface;
                    float distance=Distance(p,p.Inverse.MultiplyPoint3x4(MmsVector.Add(a,MmsVector.Mul(axis,(sample*.25f)))),out normal,out surface)*p.Scale;
                    if(distance<=candidate.Radius+.005f)return true;
                }
            }
            foreach(var p in headObstacles)if(p.Moving)return true;
            return false;
        }
        static long Pair(int a,int b){return ((long)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);}
        public AuthoredHairCollision(MmdHairDefinition definition,Transform[] bones,Transform armature)
        {
            data=definition;
            var dynamicBones=new HashSet<Transform>();foreach(var definitionBody in data.Bodies)if(definitionBody.Mode>0&&definitionBody.Bone>=0&&definitionBody.Bone<data.BoneMap.Length){int mapped=data.BoneMap[definitionBody.Bone];if(mapped>=0&&mapped<bones.Length)dynamicBones.Add(bones[mapped]);}
            for(int i=0;i<data.Bodies.Length;i++)
            {
                var body=data.Bodies[i];int source=body.Bone;
                if(source<0||source>=data.BoneMap.Length)continue;int bone=data.BoneMap[source];
                if(bone<0||bone>=bones.Length)continue;
                if(body.Mode>0)owners[bones[bone]]=i;
                // Animated body proxies and fully locked attachments are the
                // authored obstacles. Dynamic hair never collides with itself
                // through an additional automatically generated body volume.
                if(body.Mode!=0 && !data.Fixed[source])continue;
                if(body.Shape<0||body.Shape>2)continue;
                Vector3 p=MmsVector.Mul(MmsVector.Create(-body.Position.x,body.Position.y,-body.Position.z),.08f);
                Quaternion r=PmxPhysicsRotation.FromSource(body.Rotation);
                Matrix4x4 world=armature.localToWorldMatrix*Matrix4x4.TRS(p,r,Vector3.one);
                string name=bones[bone].name;Transform proxyBone=bones[bone];
                // A fully locked dynamic body follows its authored kinematic joint
                // anchor, not a secondary-motion bone that this solver also writes.
                if(body.Mode!=0&&data.Fixed[source])foreach(var joint in data.Joints){
                    if(joint.Type!=0||MmsVector.SqrMagnitude(joint.MoveMin)+MmsVector.SqrMagnitude(joint.MoveMax)+MmsVector.SqrMagnitude(joint.RotationMin)+MmsVector.SqrMagnitude(joint.RotationMax)>1e-10f)continue;
                    int other=joint.RigidA==i?joint.RigidB:joint.RigidB==i?joint.RigidA:-1;
                    if(other<0||other>=data.Bodies.Length)continue;var anchor=data.Bodies[other];
                    if(anchor.Mode!=0||anchor.Bone<0||anchor.Bone>=data.BoneMap.Length)continue;int mapped=data.BoneMap[anchor.Bone];
                    if(mapped>=0&&mapped<bones.Length){proxyBone=bones[mapped];break;}
                }
                if(body.Mode==0){bool simulatedAncestor=false;for(var parent=proxyBone.parent;parent!=null;parent=parent.parent){if(dynamicBones.Contains(parent))simulatedAncestor=true;if(simulatedAncestor&&(parent.name=="head_rig"||parent.name=="neck"||parent.name=="chest"||parent.name=="hips")){proxyBone=parent;break;}}}
                var primitive=new Primitive{Source=i,Shape=body.Shape,Bone=proxyBone,Offset=proxyBone.worldToLocalMatrix*world,Size=MmsVector.Mul(body.Size,.08f),
                    Anatomical=data.SourceBones!=null&&source<data.SourceBones.Length?PmxConverter.IsHumanoidBone(data.SourceBones[source]):name=="head_rig"||name=="head"||name=="neck"||name=="chest"||name=="hips",
                    Head=name=="head_rig"||name=="head"||name=="頭"||name=="头"||name=="neck"||name=="neck_rig",Hair=data.Hair[source]};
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
                    Quaternion frame=MmsRotation.Mul(armature.rotation,PmxPhysicsRotation.FromSource(joint.Rotation));
                    attachments[bones[ownBone]]=new AngularAttachment{Anchor=bones[anchorBone],Frame=MmsRotation.Mul(MmsRotation.Inverse(bones[anchorBone].rotation),frame),RestRelative=MmsRotation.Mul(MmsRotation.Inverse(bones[anchorBone].rotation),bones[ownBone].rotation),
                        Min=MmsVector.Mul(MmsVector.Create(-joint.RotationMax.x,joint.RotationMin.y,-joint.RotationMax.z),MmsMath.Rad2Deg),
                        Max=MmsVector.Mul(MmsVector.Create(-joint.RotationMin.x,joint.RotationMax.y,-joint.RotationMin.z),MmsMath.Rad2Deg),Inverse=side==0};
                }
            }
            Refresh();
        }
        public void Refresh()
        {
            foreach(var entry in attachments){var joint=entry.Value;Quaternion frame=MmsRotation.Mul(joint.Anchor.rotation,joint.Frame),reference=MmsRotation.Mul(joint.Anchor.rotation,joint.RestRelative);Quaternion swing=MmsRotation.Mul(entry.Key.rotation,MmsRotation.Inverse(reference));if(joint.Inverse)swing=MmsRotation.Inverse(swing);Vector3 angles=ContinuousJointAngles(MmsRotation.Mul(MmsRotation.Mul(MmsRotation.Inverse(frame),swing),frame),joint.HasAngleReference?joint.AngleReference:Vector3.zero);joint.AngleReference=angles;joint.HasAngleReference=true;}
            epoch++;Moving=false;
            foreach(var p in colliders)
            {
                Matrix4x4 next=p.Bone.localToWorldMatrix*p.Offset;
                p.Moving=false;
                if(p.HasPose&&(MmsVector.SqrMagnitude((MmsVector.Sub((Vector3)next.GetColumn(3),(Vector3)p.World.GetColumn(3))))>2.5e-9f
                    ||MmsVector.SqrMagnitude((MmsVector.Sub((Vector3)next.GetColumn(0),(Vector3)p.World.GetColumn(0))))>1e-8f
                    ||MmsVector.SqrMagnitude((MmsVector.Sub((Vector3)next.GetColumn(1),(Vector3)p.World.GetColumn(1))))>1e-8f)){Moving=true;p.Moving=true;}
                p.PreviousWorld=p.HasPose?p.World:next;p.World=next;p.HasPose=true;
                if(MmsVector.SqrMagnitude((MmsVector.Sub((Vector3)p.World.GetColumn(3),(Vector3)p.PreviousWorld.GetColumn(3))))>.25f)p.PreviousWorld=p.World;
                p.Inverse=p.World.inverse;p.Scale=MmsVector.Magnitude(p.World.MultiplyVector(Vector3.right));
                float scale=Mathf.Max(p.Scale,Mathf.Max(MmsVector.Magnitude(p.World.MultiplyVector(Vector3.up)),MmsVector.Magnitude(p.World.MultiplyVector(Vector3.forward))));
                Vector3 extent=p.Shape==1?p.Size:MmsVector.Create(p.Size.x,p.Size.x+(p.Shape==2?p.Size.y*.5f:0f),p.Size.x);
                p.Extent=MmsVector.Create(Mathf.Abs(p.World.m00)*extent.x+Mathf.Abs(p.World.m01)*extent.y+Mathf.Abs(p.World.m02)*extent.z,Mathf.Abs(p.World.m10)*extent.x+Mathf.Abs(p.World.m11)*extent.y+Mathf.Abs(p.World.m12)*extent.z,Mathf.Abs(p.World.m20)*extent.x+Mathf.Abs(p.World.m21)*extent.y+Mathf.Abs(p.World.m22)*extent.z);
                p.Center=p.World.GetColumn(3);p.Bound=(p.Shape==0?p.Size.x:p.Shape==2?p.Size.x+p.Size.y*.5f:MmsVector.Magnitude(p.Size))*scale;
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
            var list=new List<Candidate>();var contacts=new ContactSet();contactSets[bone]=contacts;
            foreach(var p in colliders)
            {
                float radius;if(!Eligible(bone,p,out radius))continue;
                int own;float friction=owners.TryGetValue(bone,out own)?data.Bodies[own].Friction*data.Bodies[p.Source].Friction:.5f*data.Bodies[p.Source].Friction;
                list.Add(new Candidate{Set=contacts,Order=list.Count,Body=p,Radius=radius,Friction=Mathf.Clamp(friction,0f,10f)});
            }
            cached=list.ToArray();candidateCache[bone]=cached;return cached;
        }
        static float Distance(Primitive p,Vector3 local,out Vector3 normal,out Vector3 surface)
        {
            if(p.Shape==0 || p.Shape==2)
            {
                Vector3 center=Vector3.zero;
                if(p.Shape==2)center.y=Mathf.Clamp(local.y,-p.Size.y*.5f,p.Size.y*.5f);
                Vector3 d=MmsVector.Sub(local,center);float length=MmsVector.Magnitude(d);
                normal=length>1e-7f?MmsVector.Div(d,length):Vector3.back;surface=MmsVector.Add(center,MmsVector.Mul(normal,p.Size.x));
                return length-p.Size.x;
            }
            Vector3 q=MmsVector.Create(Mathf.Abs(local.x)-p.Size.x,Mathf.Abs(local.y)-p.Size.y,Mathf.Abs(local.z)-p.Size.z);
            Vector3 outside=MmsVector.Create(Mathf.Max(q.x,0),Mathf.Max(q.y,0),Mathf.Max(q.z,0));
            if(MmsVector.SqrMagnitude(outside)>1e-12f)
            {
                surface=MmsVector.Create(Mathf.Clamp(local.x,-p.Size.x,p.Size.x),Mathf.Clamp(local.y,-p.Size.y,p.Size.y),Mathf.Clamp(local.z,-p.Size.z,p.Size.z));
                normal=MmsVector.Normalize((MmsVector.Sub(local,surface)));return MmsVector.Magnitude(outside);
            }
            int axis=q.x>q.y?(q.x>q.z?0:2):(q.y>q.z?1:2);normal=Vector3.zero;normal[axis]=local[axis]<0?-1:1;
            surface=local;surface[axis]=normal[axis]*p.Size[axis];return q[axis];
        }
        internal static Vector3 ContinuousJointAngles(Quaternion q,Vector3 reference)
        {return PmxPhysicsRotation.ContinuousAngles(q,reference);}
        public Quaternion BoundSwing(Transform bone,Quaternion swing)
        {
            AngularAttachment attachment;if(!attachments.TryGetValue(bone,out attachment))return swing;
            Quaternion frame=MmsRotation.Mul(attachment.Anchor.rotation,attachment.Frame);
            if(attachment.Inverse)swing=MmsRotation.Inverse(swing);
            Vector3 angles=ContinuousJointAngles(MmsRotation.Mul(MmsRotation.Mul(MmsRotation.Inverse(frame),swing),frame),attachment.AngleReference);
            for(int axis=0;axis<3;axis++)
            {
                if(attachment.Min[axis]<=attachment.Max[axis]&&attachment.Max[axis]-attachment.Min[axis]<359f)angles[axis]=Mathf.Clamp(angles[axis],attachment.Min[axis],attachment.Max[axis]);
            }
            Quaternion bounded=MmsRotation.Mul(MmsRotation.Mul(frame,PmxPhysicsRotation.FromGameDegrees(angles)),MmsRotation.Inverse(frame));return attachment.Inverse?MmsRotation.Inverse(bounded):bounded;
        }
        public Quaternion ConstrainJoint(Transform bone,Quaternion proposed)
        {
            AngularAttachment attachment;if(!attachments.TryGetValue(bone,out attachment))return proposed;
            Quaternion reference=MmsRotation.Mul(attachment.Anchor.rotation,attachment.RestRelative);
            return MmsRotation.Mul(BoundSwing(bone,MmsRotation.Mul(proposed,MmsRotation.Inverse(reference))),reference);
        }
        public Quaternion ConstrainPose(Transform bone,Quaternion proposed,Vector3 localDirection,float length)
        {
            AngularAttachment attachment;
            if(!attachments.TryGetValue(bone,out attachment))return proposed;
            Quaternion reference=MmsRotation.Mul(attachment.Anchor.rotation,attachment.RestRelative);
            Quaternion accepted=MmsRotation.Mul(BoundSwing(bone,MmsRotation.Mul(proposed,MmsRotation.Inverse(reference))),reference);
            // PMX collision masks intentionally skip connected bodies. Preserve
            // the author's rest overlap while stopping the rendered fringe from
            // entering the skull beyond it.
            Vector3 authored=MmsVector.Add(bone.position,MmsVector.Mul(MmsRotation.Mul(reference,localDirection),length));
            Vector3 target=MmsVector.Add(bone.position,MmsVector.Mul(MmsRotation.Mul(accepted,localDirection),length));
            if(DeeperSegment(bone,bone.position,target,authored))
            {
                // Solve for the contact angle, rather than repeatedly halving it.
                // A hard half-angle fallback alternated between two visible poses
                // as gravity and variable frame time crossed the skull boundary.
                Quaternion blocked=accepted,safe=MmsRotation.Mul(BoundSwing(bone,Quaternion.identity),reference);float free=0f,hit=1f;
                for(int attempt=0;attempt<10;attempt++)
                {
                    float fraction=(free+hit)*.5f;
                    Quaternion trial=Quaternion.Slerp(safe,blocked,fraction);
                    trial=MmsRotation.Mul(BoundSwing(bone,MmsRotation.Mul(trial,MmsRotation.Inverse(reference))),reference);
                    Vector3 endpoint=MmsVector.Add(bone.position,MmsVector.Mul(MmsRotation.Mul(trial,localDirection),length));
                    if(DeeperSegment(bone,bone.position,endpoint,authored))hit=fraction;else free=fraction;
                }
                accepted=Quaternion.Slerp(safe,blocked,free);
                accepted=MmsRotation.Mul(BoundSwing(bone,MmsRotation.Mul(accepted,MmsRotation.Inverse(reference))),reference);
            }
            return accepted;
        }
        // Render-surface diagnostic: compare signed distance with the bind
        // overlap, not with particle padding. Linked head shapes remain relevant
        // to the visible shell even when their physics collision mask is off.
        public float SurfacePenetration(Transform bone,Vector3 candidate,Vector3 authored)
        {
            float worst=0;
            foreach(var p in colliders){float radius;if(!p.Anatomical||data.Bodies[p.Source].Mode!=0)continue;
                if(MmsVector.SqrMagnitude((MmsVector.Sub(candidate,p.Center)))>p.Bound*p.Bound)continue;
                Vector3 n,s;float current=Distance(p,p.Inverse.MultiplyPoint3x4(candidate),out n,out s)*p.Scale;
                float rest=Distance(p,p.Inverse.MultiplyPoint3x4(authored),out n,out s)*p.Scale;
                worst=Mathf.Max(worst,Mathf.Min(0f,rest)-current);
            }
            return worst;
        }
        public sealed class SurfaceProbe {
            readonly AuthoredHairCollision owner;readonly float[][] clearances;public int BodyCount{get;private set;}
            readonly Dictionary<Vector3Int,List<int>> grid=new Dictionary<Vector3Int,List<int>>();readonly Stack<List<int>> pool=new Stack<List<int>>();readonly List<int> large=new List<int>();
            static Vector3Int Cell(Vector3 p){return new Vector3Int(Mathf.FloorToInt(p.x*4),Mathf.FloorToInt(p.y*4),Mathf.FloorToInt(p.z*4));}
            public void RebuildIndex(){foreach(var list in grid.Values){list.Clear();pool.Push(list);}grid.Clear();large.Clear();
                for(int j=0;j<clearances.Length;j++){if(clearances[j]==null)continue;var body=owner.colliders[j];Vector3Int lo=Cell(MmsVector.Sub(body.Center,body.Extent)),hi=Cell(MmsVector.Add(body.Center,body.Extent));long size=((long)hi.x-lo.x+1)*((long)hi.y-lo.y+1)*((long)hi.z-lo.z+1);if(size>512||grid.Count>8192){large.Add(j);continue;}
                    for(int x=lo.x;x<=hi.x;x++)for(int y=lo.y;y<=hi.y;y++)for(int z=lo.z;z<=hi.z;z++){var key=new Vector3Int(x,y,z);List<int> list;if(!grid.TryGetValue(key,out list))grid[key]=list=pool.Count>0?pool.Pop():new List<int>();list.Add(j);}
                }
            }
            void Check(int j,int sample,Vector3 point,ref float worst,ref Vector3 normal){var body=owner.colliders[j];if(MmsVector.SqrMagnitude((MmsVector.Sub(point,body.Center)))>body.Bound*body.Bound)return;Vector3 n,s;float distance=Distance(body,body.Inverse.MultiplyPoint3x4(point),out n,out s)*body.Scale;float depth=clearances[j][sample]-distance;if(depth>worst){worst=depth;normal=MmsVector.Normalize(body.World.MultiplyVector(n));}}

            internal SurfaceProbe(AuthoredHairCollision owner,Vector3[] rest){this.owner=owner;clearances=new float[owner.colliders.Count][];
                for(int j=0;j<clearances.Length;j++){var body=owner.colliders[j];if(owner.data.Bodies[body.Source].Mode!=0||body.Hair||!body.Anatomical)continue;BodyCount++;var row=clearances[j]=new float[rest.Length];for(int i=0;i<rest.Length;i++){Vector3 n,s;row[i]=Mathf.Min(0,Distance(body,body.Inverse.MultiplyPoint3x4(rest[i]),out n,out s)*body.Scale);}}
            }
            public float Penetration(int sample,Vector3 point,out Vector3 normal){float worst=0;normal=Vector3.zero;List<int> candidates;
                if(grid.TryGetValue(Cell(point),out candidates))foreach(int j in candidates)Check(j,sample,point,ref worst,ref normal);foreach(int j in large)Check(j,sample,point,ref worst,ref normal);return worst;
            }
            public float PenetrationReference(int sample,Vector3 point,out Vector3 normal){float worst=0;normal=Vector3.zero;for(int j=0;j<clearances.Length;j++)if(clearances[j]!=null)Check(j,sample,point,ref worst,ref normal);return worst;}
        }
        public SurfaceProbe CreateSurfaceProbe(Vector3[] rest){return new SurfaceProbe(this,rest);}
        public bool Deeper(Transform bone,Vector3 candidate,Vector3 authored)
        {
            foreach(var p in colliders)
            {
                float radius;if(!Eligible(bone,p,out radius))continue;
                if(MmsVector.SqrMagnitude((MmsVector.Sub(candidate,p.Center)))>Mathf.Pow(p.Bound+radius,2))continue;Vector3 n,s;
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
                    Vector3 current=MmsVector.Lerp(origin,candidate,t),rest=MmsVector.Lerp(origin,authored,t);
                    if(MmsVector.SqrMagnitude((MmsVector.Sub(current,p.Center)))>(p.Bound+.002f)*(p.Bound+.002f))continue;
                    float depth=Distance(p,p.Inverse.MultiplyPoint3x4(current),out n,out s)*p.Scale;
                    float baseline=Distance(p,p.Inverse.MultiplyPoint3x4(rest),out n,out s)*p.Scale;
                    if(depth<Mathf.Min(.002f,baseline)-.001f)return true;
                }
            return false;
        }
        public bool HasContact(Transform bone)
        {ContactSet set;return contactSets.TryGetValue(bone,out set)&&set.Epoch==epoch&&set.Active.Count>0;}
        void Touch(Candidate candidate,Vector3 normal,Vector3 sample)
        {
            var set=candidate.Set;
            if(set.Epoch!=epoch){set.Epoch=epoch;set.Active.Clear();set.Sorted=true;}
            if(candidate.Epoch!=epoch){set.Active.Add(candidate);set.Sorted=false;}
            candidate.Normal=normal;candidate.LocalPoint=candidate.Body.Inverse.MultiplyPoint3x4(sample);candidate.Epoch=epoch;
        }
        static bool SegmentReaches(Primitive p,Vector3 a,Vector3 b,float padding)
        {
            float x=p.Extent.x+padding,y=p.Extent.y+padding,z=p.Extent.z+padding;
            return !((a.x<p.Center.x-x&&b.x<p.Center.x-x)||(a.x>p.Center.x+x&&b.x>p.Center.x+x)
                ||(a.y<p.Center.y-y&&b.y<p.Center.y-y)||(a.y>p.Center.y+y&&b.y>p.Center.y+y)
                ||(a.z<p.Center.z-z&&b.z<p.Center.z-z)||(a.z>p.Center.z+z&&b.z>p.Center.z+z));
        }
        public Vector3 SafeDisplacement(Transform bone,Vector3 origin,Vector3 shift)
        {
            float length=MmsVector.Magnitude(shift);if(length<1e-6f)return shift;float accepted=1f;
            foreach(var candidate in Candidates(bone))
            {
                var body=candidate.Body;if(!SegmentReaches(body,origin,MmsVector.Add(origin,MmsVector.Mul(shift,accepted)),Mathf.Max(.002f,candidate.Radius)))continue;
                Vector3 normal,surface;float baseline=Distance(body,body.Inverse.MultiplyPoint3x4(origin),out normal,out surface)*body.Scale;
                float limit=Mathf.Min(candidate.Radius,baseline)-.0005f;
                // Distance to a convex primitive is convex along this line. An
                // outward/tangential direction cannot enter it later.
                if(MmsVector.Dot(MmsVector.Normalize(body.World.MultiplyVector(normal)),shift)>=0)continue;
                float travel=0f;
                for(int iteration=0;iteration<24;iteration++){
                    float distance=Distance(body,body.Inverse.MultiplyPoint3x4(MmsVector.Add(origin,MmsVector.Mul(shift,travel))),out normal,out surface)*body.Scale;
                    float clearance=distance-limit;
                    if(clearance<=.00001f){accepted=Mathf.Min(accepted,travel);break;}
                    float next=travel+clearance/length;
                    if(next>=accepted)break;
                    travel=next;
                    // Conservative advancement is deliberately fail-closed if
                    // contact is grazing and convergence uses the whole budget.
                    if(iteration==23)accepted=Mathf.Min(accepted,travel);
                }
            }
            return MmsVector.Mul(shift,accepted);
        }
        public Vector3 FilterVelocity(Transform bone,Vector3 velocity)
        {return FilterContactVelocity(bone,velocity,velocity);}

        // Position-level contact distributes its correction between neighbouring
        // free particles. A contact near a shoulder can bend the strand instead
        // of rotating an entire long segment round a fixed preceding endpoint.
        public void ResolveDistributed(Transform bone,ref Vector3 origin,ref Vector3 point,bool fixedOrigin,
            Vector3 rest0,Vector3 rest1,Vector3 shell0,Vector3 shell1,float padding,
            Vector3 restShell0,Vector3 restShell1,int samples=4)
        {
            samples=samples<2?4:Math.Min(4,samples);
            var candidates=Candidates(bone);
            if(!capturedRest.Contains(bone))
                CaptureRestSurface(bone,rest0,rest1,restShell0,restShell1,padding);
            float shellRadius=Mathf.Max(MmsVector.Magnitude(shell0),MmsVector.Magnitude(shell1));
            foreach(var candidate in candidates)
            {
                var p=candidate.Body;float radius=Mathf.Max(candidate.Radius,padding);
                if(!SegmentReaches(p,origin,point,radius+shellRadius))continue;
                Vector3 axis=MmsVector.Sub(point,origin);float fraction=Mathf.Clamp01(MmsVector.Dot(MmsVector.Sub(p.Center,origin),axis)/Mathf.Max(1e-12f,MmsVector.SqrMagnitude(axis)));
                float bound=p.Bound+radius+shellRadius;
                if(MmsVector.SqrMagnitude((MmsVector.Sub(MmsVector.Sub(p.Center,origin),MmsVector.Mul(axis,fraction))))>bound*bound)continue;
                Vector3 localA=p.Inverse.MultiplyPoint3x4(MmsVector.Add(origin,shell0)),localB=p.Inverse.MultiplyPoint3x4(MmsVector.Add(point,shell1));
                for(int k=1;k<=samples;k++)
                {
                    float f=k/(float)samples;Vector3 local=MmsVector.Create(localA.x+(localB.x-localA.x)*f,localA.y+(localB.y-localA.y)*f,localA.z+(localB.z-localA.z)*f),normal,surface;
                    float distance=Distance(p,local,out normal,out surface)*p.Scale;
                    float limit=Mathf.Min(radius,candidate.RestClearance[Math.Min(3,Math.Max(0,(int)Math.Round(f*4)-1))]*p.Scale);
                    if(distance>limit+.0005f)continue;
                    Vector3 sample=p.World.MultiplyPoint3x4(local);
                    if(candidate.Epoch>=epoch-1&&MmsVector.SqrMagnitude(candidate.Normal)>.5f&&distance<-.002f*p.Scale&&MmsVector.Dot(normal,candidate.Normal)<.25f)
                    {
                        PreferredSurface(p,p.Inverse.MultiplyPoint3x4(sample),candidate.Normal,out normal,out surface);
                        distance=MmsVector.Dot(MmsVector.Sub(sample,p.World.MultiplyPoint3x4(surface)),MmsVector.Normalize(p.World.MultiplyVector(normal)));
                    }
                    Touch(candidate,normal,sample);
                    float depth=limit-distance;if(depth<=0)continue;
                    float a=fixedOrigin?0:1-f,b=f,denominator=a*(1-f)+b*f;
                    if(denominator<1e-8f)continue;
                    Vector3 correction=MmsVector.Mul(MmsVector.Normalize(p.World.MultiplyVector(normal)),(depth/denominator));
                    origin+=MmsVector.Mul(correction,a);point+=MmsVector.Mul(correction,b);
                    // Contact moved both endpoints: refresh local endpoints before
                    // sampling the next quarter of this segment.
                    localA=p.Inverse.MultiplyPoint3x4(MmsVector.Add(origin,shell0));localB=p.Inverse.MultiplyPoint3x4(MmsVector.Add(point,shell1));
                }
            }
        }
        public Vector3 FilterContactVelocity(Transform bone,Vector3 velocity,Vector3 incoming)
        {
            ContactSet set;
            if(!contactSets.TryGetValue(bone,out set)||set.Epoch!=epoch)return velocity;
            if(!set.Sorted){set.Active.Sort(ContactOrder);set.Sorted=true;}
            foreach(var contact in set.Active)
            {
                Vector3 normal=MmsVector.Normalize(contact.Body.World.MultiplyVector(contact.Normal));
                // Verlet velocities are displacements over this step. Account
                // for translation and rotation of the animated contact surface.
                Vector3 surface=MmsVector.Sub(contact.Body.World.MultiplyPoint3x4(contact.LocalPoint),contact.Body.PreviousWorld.MultiplyPoint3x4(contact.LocalPoint));
                Vector3 relative=MmsVector.Sub(velocity,surface);
                float inward=MmsVector.Dot(relative,normal);
                float impulse=Mathf.Max(0f,Mathf.Max(-inward,-MmsVector.Dot(MmsVector.Sub(incoming,surface),normal)));
                if(inward<0f)relative-=MmsVector.Mul(normal,inward);
                float speed=MmsVector.Magnitude(relative);
                if(speed>1e-7f)relative*=Mathf.Max(0f,1f-contact.Friction*impulse/speed);
                velocity=MmsVector.Add(relative,surface);
            }
            return velocity;
        }
        static void PreferredSurface(Primitive p,Vector3 local,Vector3 preferred,out Vector3 normal,out Vector3 surface)
        {
            normal=MmsVector.Normalize(preferred);
            if(p.Shape==0||p.Shape==2)
            {
                Vector3 center=Vector3.zero;if(p.Shape==2)center.y=Mathf.Clamp(local.y,-p.Size.y*.5f,p.Size.y*.5f);
                surface=MmsVector.Add(center,MmsVector.Mul(normal,p.Size.x));return;
            }
            int axis=Mathf.Abs(normal.x)>Mathf.Abs(normal.y)?(Mathf.Abs(normal.x)>Mathf.Abs(normal.z)?0:2):(Mathf.Abs(normal.y)>Mathf.Abs(normal.z)?1:2);
            float sign=normal[axis]<0?-1f:1f;normal=Vector3.zero;normal[axis]=sign;surface=local;surface[axis]=sign*p.Size[axis];
        }
        public Vector3 Resolve(Transform bone,Vector3 origin,Vector3 point,float length,Vector3 rest)
        {return ResolveSurface(bone,origin,point,length,rest,Vector3.zero,Vector3.zero,0f);}
        public Vector3 ResolveSurface(Transform bone,Vector3 origin,Vector3 point,float length,Vector3 rest,Vector3 shell0,Vector3 shell1,float padding)
        {return ResolveSurfaceCore(bone,origin,point,length,rest,shell0,shell1,padding,false,origin,MmsVector.Add(origin,MmsVector.Mul(MmsVector.Normalize(rest),length)),shell0,shell1);}
        public void CaptureRestSurface(Transform bone,Vector3 rest0,Vector3 rest1,Vector3 shell0,Vector3 shell1,float padding)
        {
            foreach(var candidate in Candidates(bone))
            {
                var p=candidate.Body;candidate.RestClearance=new float[4];float radius=Mathf.Max(candidate.Radius,padding);
                for(int k=0;k<4;k++)
                {
                    float f=(k+1)*.25f;Vector3 normal,surface;
                    float distance=Distance(p,p.Inverse.MultiplyPoint3x4(MmsVector.Add(MmsVector.Lerp(rest0,rest1,f),MmsVector.Lerp(shell0,shell1,f))),out normal,out surface)*p.Scale;
                    candidate.RestClearance[k]=Mathf.Min(radius,distance)/Mathf.Max(1e-6f,p.Scale);
                }
            }
            capturedRest.Add(bone);
        }
        public Vector3 ResolveRestSurface(Transform bone,Vector3 origin,Vector3 point,float length,Vector3 rest0,Vector3 rest1,Vector3 shell0,Vector3 shell1,float padding)
        {return ResolveSurfaceCore(bone,origin,point,length,MmsVector.Sub(rest1,rest0),shell0,shell1,padding,true,rest0,rest1,shell0,shell1);}
        public Vector3 ResolveRestShellSurface(Transform bone,Vector3 origin,Vector3 point,float length,Vector3 rest0,Vector3 rest1,Vector3 shell0,Vector3 shell1,float padding,Vector3 restShell0,Vector3 restShell1)
        {return ResolveSurfaceCore(bone,origin,point,length,MmsVector.Sub(rest1,rest0),shell0,shell1,padding,true,rest0,rest1,restShell0,restShell1);}
        public Vector3 ResolveHeadSurface(Transform bone,Vector3 origin,Vector3 point,float length,Vector3 rest0,Vector3 rest1,Vector3 shell0,Vector3 shell1,float padding,Vector3 restShell0,Vector3 restShell1,bool includeLinkedHead=false)
        {return ResolveSurfaceCore(bone,origin,point,length,MmsVector.Sub(rest1,rest0),shell0,shell1,padding,true,rest0,rest1,restShell0,restShell1,true,includeLinkedHead);}
        private Vector3 ResolveSurfaceCore(Transform bone,Vector3 origin,Vector3 point,float length,Vector3 rest,Vector3 shell0,Vector3 shell1,float padding,bool preserveRest,Vector3 rest0,Vector3 rest1,Vector3 restShell0,Vector3 restShell1,bool headOnly=false,bool includeLinkedHead=false)
        {
            if(length<1e-6f)return point;
            // An earlier segment may have moved this origin during contact.
            // Enforce the next rod length before testing its swept surface.
            Vector3 axisFromOrigin=MmsVector.Sub(point,origin);
            point=MmsVector.Add(origin,MmsVector.Mul((MmsVector.SqrMagnitude(axisFromOrigin)>1e-12f?MmsVector.Normalize(axisFromOrigin):MmsVector.Normalize(rest)),length));
            Candidate[] candidates;
            if(headOnly)
            {
                if(!headCandidateCache.TryGetValue(bone,out candidates))
                {
                    var selected=new List<Candidate>();foreach(var candidate in Candidates(bone))if(candidate.Body.Head)selected.Add(candidate);
                    // The shell safeguard also protects head bodies excluded by a
                    // directly linked joint. Preserve authored rest overlap instead
                    // of leaving those bodies completely invisible to the surface.
                    if(includeLinkedHead)foreach(var head in headObstacles){bool exists=false;foreach(var c in selected)if(c.Body==head){exists=true;break;}if(!exists)selected.Add(new Candidate{Set=contactSets[bone],Order=colliders.Count+head.Source,Body=head,Radius=0f,Friction=.5f});}
                    headCandidateCache[bone]=candidates=selected.ToArray();
                }
            }
            else candidates=Candidates(bone);
            if(preserveRest&&!capturedRest.Contains(bone))CaptureRestSurface(bone,rest0,rest1,restShell0,restShell1,padding);
            float shellRadius=Mathf.Max(MmsVector.Magnitude(shell0),MmsVector.Magnitude(shell1));
            for(int pass=0;pass<(preserveRest?1:2);pass++)foreach(var candidate in candidates)
            {
                Primitive p=candidate.Body;float radius=Mathf.Max(candidate.Radius,padding);
                if(preserveRest&&candidate.RestClearance==null){candidate.RestClearance=new float[4];for(int r=0;r<4;r++){float f=(r+1)*.25f;Vector3 n,surface;float distance=Distance(p,p.Inverse.MultiplyPoint3x4(MmsVector.Add(MmsVector.Lerp(rest0,rest1,f),MmsVector.Lerp(restShell0,restShell1,f))),out n,out surface)*p.Scale;candidate.RestClearance[r]=Mathf.Min(radius,distance)/Mathf.Max(1e-6f,p.Scale);}}
                if(headOnly&&!p.Head)continue;
                if(!SegmentReaches(p,origin,point,radius+shellRadius))continue;
                Vector3 axis=MmsVector.Sub(point,origin);float fraction=Mathf.Clamp01(MmsVector.Dot(MmsVector.Sub(p.Center,origin),axis)/Mathf.Max(1e-12f,MmsVector.SqrMagnitude(axis)));
                float bound=p.Bound+radius+shellRadius;
                if(MmsVector.SqrMagnitude((MmsVector.Sub(MmsVector.Sub(p.Center,origin),MmsVector.Mul(axis,fraction))))>bound*bound)continue;
                for(int k=1;k<=4;k++)
                {
                    float f=k*.25f;Vector3 shell=MmsVector.Lerp(shell0,shell1,f),sample=MmsVector.Add(MmsVector.Lerp(origin,point,f),shell),normal,surface;
                    float contactRadius=radius;
                    if(preserveRest)contactRadius=Mathf.Min(radius,candidate.RestClearance[k-1]*p.Scale);
                    float distance=Distance(p,p.Inverse.MultiplyPoint3x4(sample),out normal,out surface)*p.Scale;
                    // Keep resting contact active inside the separation band. Losing
                    // it on every corrected frame alternated gravity and impact.
                    if(distance>=contactRadius-.0005f)
                    {
                        if(distance<=contactRadius+.0005f){Touch(candidate,normal,sample);}
                        continue;
                    }
                    // Deep contacts retain their previous exit side. Tiny body
                    // movements must not flip a buried sample to the opposite face.
                    if(candidate.Epoch>=epoch-1 && MmsVector.SqrMagnitude(candidate.Normal)>.5f
                        && distance<-.002f*p.Scale && MmsVector.Dot(normal,candidate.Normal)<.25f)
                        PreferredSurface(p,p.Inverse.MultiplyPoint3x4(sample),candidate.Normal,out normal,out surface);
                    Vector3 worldNormal=MmsVector.Normalize(p.World.MultiplyVector(normal));
                    float plane=(MmsVector.Dot(MmsVector.Sub(MmsVector.Sub(p.World.MultiplyPoint3x4(surface),shell),origin),worldNormal)+contactRadius)/f;
                    float cosine=plane/length;if(cosine>1||cosine< -1)continue;
                    Vector3 direction=MmsVector.Normalize((MmsVector.Sub(point,origin)));if(MmsVector.Dot(direction,worldNormal)>=cosine)continue;
                    Vector3 tangent=MmsVector.ProjectOnPlane(direction,worldNormal);
                    if(MmsVector.SqrMagnitude(tangent)<1e-10f)tangent=MmsVector.ProjectOnPlane(rest,worldNormal);
                    if(MmsVector.SqrMagnitude(tangent)<1e-10f)tangent=MmsVector.Cross(worldNormal,Mathf.Abs(worldNormal.y)<.8f?Vector3.up:Vector3.right);
                    point=MmsVector.Add(origin,MmsVector.Mul(length,(MmsVector.Add(MmsVector.Mul(worldNormal,cosine),MmsVector.Mul(MmsVector.Normalize(tangent),Mathf.Sqrt(Mathf.Max(0,1-cosine*cosine)))))));
                    Touch(candidate,normal,sample);
                }
            }
            return point;
        }
        public void Dispose(){}
    }
}
