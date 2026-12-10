using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace MikuPlayerReplacer
{
    // Authored PMX rigid-body backend shared by HairLab and gameplay. Its
    // colliders and joints remain in an isolated manually simulated scene.
    internal sealed class NativePmxHairPhysics:IDisposable
    {
        sealed class Body {public PmxRigidBody Source;public Rigidbody Rigid;public Collider Collider;public Transform Bone;public Vector3 OffsetPosition,BonePosition;public Quaternion OffsetRotation,BoneRotation,RestLocalRotation;public Transform Mode2Parent;public Body ParentProxy;public Vector3 Mode2Offset,Mode2ScaledOffset,ParentOffset,CenterOffset,PosePosition;public Quaternion ParentRotation=Quaternion.identity,PoseRotation;public bool Dynamic,LongStrand,SparseRoot;public float ChainLength,DampingRatio,MotionCoupling=1,FlowCoupling=1,Wetness,RestTimer,RollAngle,AuthorAngular;public Vector3 Size;public Body RenderParent,RenderChild,KinematicParent;public Vector3 KinematicOffset;public Quaternion KinematicRotation;public bool Protected;public Vector3 BindTangent,BindNormal,FrameTangent,FrameNormal;public Quaternion BindBoneRotation,AnchorRotation;public Transform FrameAnchor;public Vector3 RenderOffset;public int Depth;public Vector3 PreviousLocalPose,CurrentLocalPose;public Quaternion PreviousLocalRotation,CurrentLocalRotation;public Vector3 RestLocalPosition,StartPosition,TargetPosition,RenderedLocalPosition;public Quaternion RenderedLocalRotation;public Quaternion StartRotation,TargetRotation;}
        sealed class JointProbe {public Body A,B;public Quaternion FrameA,FrameB;public Vector3 Min,Max;public bool Root;}
        readonly List<JointProbe> jointProbes=new List<JointProbe>();
        sealed class ProneGuide {public ConfigurableJoint Joint;public float Low,High,Z;public ConfigurableJointMotion XMotion,ZMotion;}
        readonly List<ProneGuide> proneGuides=new List<ProneGuide>();float proneBlend,lastProne=-1;
        public float ProneBlend{get{return proneBlend;}}public int ProneGuideCount{get{return proneGuides.Count;}}

        public float RootLimitErrorDegrees {get;private set;}
        public float CrossStrandBendDegrees {get;private set;}
        void MeasureJoints(){RootLimitErrorDegrees=CrossStrandBendDegrees=0;foreach(var probe in jointProbes){Quaternion delta=Quaternion.Inverse(probe.A.Rigid.rotation*probe.FrameA)*(probe.B.Rigid.rotation*probe.FrameB);if(probe.Root){Vector3 angles=PmxPhysicsRotation.ContinuousAngles(delta,Vector3.zero);Vector3 allowed=new Vector3(Mathf.Clamp(angles.x,probe.Min.x,probe.Max.x),Mathf.Clamp(angles.y,probe.Min.y,probe.Max.y),Mathf.Clamp(angles.z,probe.Min.z,probe.Max.z));RootLimitErrorDegrees=Mathf.Max(RootLimitErrorDegrees,Quaternion.Angle(delta,PmxPhysicsRotation.FromGameDegrees(allowed)));}else CrossStrandBendDegrees=Mathf.Max(CrossStrandBendDegrees,Quaternion.Angle(Quaternion.identity,delta));}}
        readonly HashSet<Transform> drivenBones=new HashSet<Transform>();
        public bool Owns(Transform bone){return bone!=null&&drivenBones.Contains(bone);}
        public void ApplyPose(){if(!ready)return;if(gameplayStability){foreach(var body in output){body.Bone.localPosition=body.RenderedLocalPosition;body.Bone.localRotation=body.RenderedLocalRotation;}return;}InterpolatePose();foreach(var body in output)if(body.Bone!=null)body.Bone.SetPositionAndRotation(body.PosePosition,body.PoseRotation);foreach(var body in output)if(!body.LongStrand&&body.Source.Mode==2&&body.Mode2Parent!=null){body.Bone.position=body.Mode2Parent.TransformPoint(body.Mode2Offset);body.PosePosition=body.Bone.position;}}
        public void Suspend(){foreach(var body in output){body.Bone.localPosition=body.RestLocalPosition;body.Bone.localRotation=body.RestLocalRotation;body.Rigid.velocity=Vector3.zero;body.Rigid.angularVelocity=Vector3.zero;}ready=false;}
        private bool gameplayStability;
        private int maxSubsteps=8;
        private readonly List<ConfigurableJoint> solverJoints=new List<ConfigurableJoint>();
        public int LimitedHairLinks { get; private set; }
        public int RecoveredHairLinks { get; private set; }

        public void ConfigureGameplayStability()
        {
            gameplayStability=true;
            // Keep a fixed solver step and discard the oldest backlog in slow frames.
            maxSubsteps=Mathf.Clamp(720/Mathf.Max(1,output.Count),2,4);
            // Solve all authored rows and contacts together. Post-solve projection
            // can move a body through a collider and undo another row in a loop.
            foreach(var joint in solverJoints)
                joint.projectionMode=JointProjectionMode.None;
        }

        private void ApplyStabilizedPose(Body body,float dt,bool canRecoverRigid)
        {
            Transform bone=body.Bone;
            Transform parent=bone.parent;
            Vector3 local=parent==null?body.PosePosition:parent.InverseTransformPoint(body.PosePosition);
            Quaternion rotation=parent==null?body.PoseRotation:Quaternion.Inverse(parent.rotation)*body.PoseRotation;
            if(body.Source.Mode==2 && !body.LongStrand && body.Mode2Parent!=null)
            {
                Vector3 inherited=body.Mode2Parent.TransformPoint(body.Mode2Offset);
                local=parent==null?inherited:parent.InverseTransformPoint(inherited);
            }

            // A divergent rigid body must not drag the visible skinned link
            // away from its authored attachment to the parent bone.
            float limit=Mathf.Clamp(body.RestLocalPosition.magnitude*.22f,.004f,.035f);
            Vector3 displacement=local-body.RestLocalPosition;
            float distanceSq=displacement.sqrMagnitude;
            if(float.IsNaN(distanceSq)||float.IsInfinity(distanceSq))
            {
                local=body.RestLocalPosition;
                rotation=body.RestLocalRotation;
                LimitedHairLinks++;
            }
            else if(distanceSq>limit*limit)
            {
                local=body.RestLocalPosition+displacement*(limit/Mathf.Sqrt(distanceSq));
                float invalidPose=Mathf.InverseLerp(limit*limit,Mathf.Max(.01f,limit*limit*16f),distanceSq);
                // Limit a divergent joint without replacing its solved bending direction.
                float safeBend=body.LongStrand?42f:22f;
                float currentBend=Quaternion.Angle(body.RestLocalRotation,rotation);
                rotation=Quaternion.RotateTowards(body.RestLocalRotation,rotation,
                    Mathf.Lerp(currentBend,Mathf.Min(currentBend,safeBend),invalidPose));
                LimitedHairLinks++;
            }

            float norm=Quaternion.Dot(rotation,rotation);
            if(float.IsNaN(norm)||float.IsInfinity(norm)||norm<.01f)
                rotation=body.RestLocalRotation;
            if(ready)
            {
                float renderDt=Mathf.Min(dt,1f/30f);
                local=Vector3.Lerp(body.RenderedLocalPosition,local,1f-Mathf.Exp(-26f*renderDt));
                float angularResponse = body.LongStrand ? 22f : 13f;
                rotation=Quaternion.Slerp(body.RenderedLocalRotation,rotation,1f-Mathf.Exp(-angularResponse*renderDt));
                rotation=Quaternion.RotateTowards(body.RenderedLocalRotation,rotation,420f*renderDt);
            }
            bone.localPosition=body.RenderedLocalPosition=local;
            bone.localRotation=body.RenderedLocalRotation=rotation;
            // A large separation indicates a failed constraint rather than a
            // bend. Reattach the rigid body and discard its stale momentum.
            if(canRecoverRigid && !(distanceSq <= Mathf.Max(.0144f,limit*limit*25f))) RecoverHairLink(body);
        }

        private void RecoverHairLink(Body body)
        {
            Quaternion rotation=body.Bone.rotation*body.OffsetRotation;
            Vector3 position=body.Bone.position+body.Bone.rotation*body.CenterOffset;
            body.Rigid.rotation=rotation;
            Vector3 separation=body.Rigid.position-position;
            Vector3 velocity=body.Rigid.velocity;
            float distanceSq=separation.sqrMagnitude;
            if(distanceSq>1e-8f&&!float.IsInfinity(distanceSq))
            {
                Vector3 outward=separation/Mathf.Sqrt(distanceSq);
                velocity-=outward*Mathf.Max(0f,Vector3.Dot(velocity,outward));
            }
            else velocity=Vector3.zero;
            body.Rigid.position=position;
            body.Rigid.velocity=Vector3.ClampMagnitude(velocity,.75f);
            body.Rigid.angularVelocity=Vector3.ClampMagnitude(body.Rigid.angularVelocity,3f);
            body.RestTimer=0f;
            var frame=bridgeHead!=null?bridgeHead:armature;
            Quaternion inverse=Quaternion.Inverse(frame.rotation);
            body.PreviousLocalPose=body.CurrentLocalPose=inverse*(body.Bone.position-frame.position);
            body.PreviousLocalRotation=body.CurrentLocalRotation=inverse*body.Bone.rotation;
            RecoveredHairLinks++;
        }

        public bool StabilizeRenderRoll=false;
        public float WaterLevel=float.NaN;public bool DryInterior,MeasureEveryStep;
        public bool AdaptiveAirResponse=true;
        public float RetainedMoisture;
        public float WetGravity=.8f,AirGravity=6f,WetDrag=10f,AirDrag=3f,FlowStrength=.03f;
        public int WetBodies{get;private set;}public int AirBodies{get;private set;}public int SleepingBodies{get;private set;}public int LastSubsteps{get;private set;}


        Vector3 lastFramePosition,originVelocity,originAcceleration;Quaternion lastFrameRotation,simulatedFrameRotation;
        const float FixedStep=1f/120f;float simulationRemainder;bool posesReady;Vector3 sourceFramePosition;Quaternion sourceFrameRotation;
        float diagnosticTime,lastFlow=float.NaN;bool collisionState=true;Vector4 lastEnvironment=new Vector4(float.NaN,0,0,0);
        public readonly PmxHairStrands Strands;

        Transform bridgeNeck,bridgeHead;readonly HashSet<Transform> bridgeHairBones=new HashSet<Transform>();Rigidbody bridgeRigid;CapsuleCollider bridgeCollider;Vector3 bridgeStartA,bridgeStartB,bridgeTargetA,bridgeTargetB,solvedBridgeA,solvedBridgeB;
        public Collider NeckCollider{get{return bridgeCollider;}}
        public bool NeckBridgeEnabled=true;
        public bool CollisionsEnabled=true;
        public void BindBodySurface(SkinnedMeshRenderer[] skins){
            foreach(var skin in skins)foreach(var bone in skin.bones){if(bone.name=="chest")bridgeNeck=bone;if(bone.name=="head_rig")bridgeHead=bone;}
            if(bridgeNeck==null||bridgeHead==null)return;
            float scale=Mathf.Abs(armature.lossyScale.x);Vector3 a=bridgeNeck.position,b=bridgeHead.position,axis=(b-a).normalized;float length=Vector3.Distance(a,b);if(length<.005f*scale)return;var radii=new List<float>();
            foreach(var skin in skins){var mesh=skin.sharedMesh;if(mesh==null)continue;var points=mesh.vertices;var weights=mesh.boneWeights;var bones=skin.bones;for(int i=0;i<points.Length;i++){var w=weights[i];if(w.weight0<.5f)continue;var bone=bones[w.boneIndex0];if(bridgeHairBones.Contains(bone))continue;Vector3 delta=skin.transform.TransformPoint(points[i])-a;float along=Vector3.Dot(delta,axis);if(along<length*.60f||along>length*.95f)continue;float radius=Vector3.ProjectOnPlane(delta,axis).magnitude;if(radius<.08f*scale&&radius>.005f*scale)radii.Add(radius);}}
            radii.Sort();float fitted=radii.Count>12?radii[(int)(radii.Count*.5f)]:.03f*scale;float r=Mathf.Clamp(fitted,.015f*scale,.055f*scale);
            var go=new GameObject("MMS fitted neck bridge");SceneManager.MoveGameObjectToScene(go,scene);bridgeRigid=go.AddComponent<Rigidbody>();bridgeRigid.isKinematic=true;bridgeRigid.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;bridgeRigid.useGravity=false;bridgeCollider=go.AddComponent<CapsuleCollider>();bridgeCollider.direction=1;bridgeCollider.radius=r;bridgeCollider.contactOffset=.001f*scale;if(materials.Count>0)bridgeCollider.sharedMaterial=materials[0];
            foreach(var body in bodies)if(!body.Dynamic)Physics.IgnoreCollision(bridgeCollider,body.Collider,true);
            bridgeStartA=bridgeTargetA=solvedBridgeA=a;bridgeStartB=bridgeTargetB=solvedBridgeB=b;PoseBridge(a,b,false);
            foreach(var body in bodies)if(body.Dynamic){Vector3 direction;float distance;if(Physics.ComputePenetration(bridgeCollider,bridgeRigid.position,bridgeRigid.rotation,body.Collider,body.Rigid.position,body.Rigid.rotation,out direction,out distance)&&distance>0)Physics.IgnoreCollision(bridgeCollider,body.Collider,true);}
            Debug.Log("MMS_NECK_BRIDGE radiusMm="+r*1000+" lengthMm="+length*1000+" fittedVertices="+radii.Count);
        }
        void PoseBridge(Vector3 a,Vector3 b,bool move){if(bridgeCollider==null)return;bool enabled=NeckBridgeEnabled&&CollisionsEnabled;if(bridgeCollider.enabled!=enabled)bridgeCollider.enabled=enabled;Vector3 axis=b-a;float height=Mathf.Max(bridgeCollider.radius*2,axis.magnitude+bridgeCollider.radius*2);if(Mathf.Abs(bridgeCollider.height-height)>.00001f)bridgeCollider.height=height;Quaternion rotation=axis.sqrMagnitude>1e-10f?Quaternion.FromToRotation(Vector3.up,axis):Quaternion.identity;Vector3 position=(a+b)*.5f;if(move){if((position-bridgeRigid.position).sqrMagnitude>1e-10f||Quaternion.Angle(rotation,bridgeRigid.rotation)>.005f){bridgeRigid.MovePosition(position);bridgeRigid.MoveRotation(rotation);}}else{bridgeRigid.position=position;bridgeRigid.rotation=rotation;}}

        readonly List<Body> bodies=new List<Body>();readonly List<PhysicMaterial> materials=new List<PhysicMaterial>();readonly List<Transform> unboundProxies=new List<Transform>();
        readonly Transform armature;readonly Scene scene;readonly PhysicsScene physics;readonly Body[] indexed;readonly List<Body> output=new List<Body>();readonly List<Body[]> sleepIslands=new List<Body[]>();bool ready;
        public string Revision{get{return "PMX-island-inertia-r11";}}
        public int BodyContactPairs{get;private set;}
        public int DynamicCount {get{return output.Count;}}
        public NativePmxHairPhysics(MmdHairDefinition data,Transform[] bones,Transform armature)
            :this(data,bones,armature,.04f){}
        public NativePmxHairPhysics(MmdHairDefinition data,Transform[] bones,Transform armature,float protectionLength)
        {
            this.armature=armature;data=PmxUnboundHair.Expand(data,ref bones,armature,unboundProxies);Strands=new PmxHairStrands(data);
            scene=SceneManager.CreateScene("MMS authored physics "+Guid.NewGuid().ToString("N"),new CreateSceneParameters(LocalPhysicsMode.Physics3D));physics=scene.GetPhysicsScene();indexed=new Body[data.Bodies.Length];float worldScale=Mathf.Abs(armature.lossyScale.x);
            var effectiveHair=Strands.Hair;var anchors=new HashSet<int>();foreach(var j in data.Joints){if(j.Type!=0||j.RigidA<0||j.RigidB<0||j.RigidA>=data.Bodies.Length||j.RigidB>=data.Bodies.Length)continue;if(Strands.Dynamic(data,j.RigidA))anchors.Add(j.RigidB);if(Strands.Dynamic(data,j.RigidB))anchors.Add(j.RigidA);}
            for(int i=0;i<data.Bodies.Length;i++){
                var source=data.Bodies[i];if(source.Bone<0||source.Bone>=data.BoneMap.Length)continue;int map=data.BoneMap[source.Bone];if(map<0||map>=bones.Length||source.Shape<0||source.Shape>2)continue;
                if(!Strands.Dynamic(data,i)&&source.Mode!=0&&!data.Fixed[source.Bone]&&!anchors.Contains(i))continue;
                Transform bone=bones[map];var go=new GameObject("MMS body "+i);SceneManager.MoveGameObjectToScene(go,scene);go.hideFlags=HideFlags.None;
                Vector3 p=armature.TransformPoint(new Vector3(-source.Position.x,source.Position.y,-source.Position.z)*.08f);Quaternion q=armature.rotation*PmxPhysicsRotation.FromSource(source.Rotation);go.transform.SetPositionAndRotation(p,q);
                var rb=go.AddComponent<Rigidbody>();bool dynamic=source.Mode>0&&effectiveHair[source.Bone];rb.isKinematic=!dynamic;rb.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;rb.useGravity=false;rb.mass=Mathf.Max(.001f,source.Mass);rb.drag=Mathf.Clamp01(source.MoveDamping);rb.solverIterations=8;rb.solverVelocityIterations=2;rb.maxAngularVelocity=20;rb.maxDepenetrationVelocity=.5f;rb.interpolation=RigidbodyInterpolation.None;
                Vector3 size=source.Size*.08f*worldScale;Collider collider;
                if(source.Shape==0){var sphere=go.AddComponent<SphereCollider>();sphere.radius=Mathf.Max(.0005f,size.x);collider=sphere;}
                else if(source.Shape==1){var box=go.AddComponent<BoxCollider>();box.size=Vector3.Max(Vector3.one*.001f,size*2);collider=box;}
                else{var capsule=go.AddComponent<CapsuleCollider>();capsule.direction=1;capsule.radius=Mathf.Max(.0005f,size.x);capsule.height=Mathf.Max(size.y+2*size.x,2*capsule.radius);collider=capsule;}
                collider.contactOffset=.001f*worldScale;collider.enabled=dynamic||source.Mode==0||data.Fixed[source.Bone];
                var material=new PhysicMaterial("MMS author contact"){dynamicFriction=Mathf.Clamp01(source.Friction),staticFriction=Mathf.Clamp01(source.Friction),frictionCombine=PhysicMaterialCombine.Multiply,bounceCombine=PhysicMaterialCombine.Multiply,bounciness=0};materials.Add(material);collider.sharedMaterial=material;
                var body=new Body{Source=source,SparseRoot=Strands.SparseRoot(data,i)&&protectionLength<source.Size.y*.08f*.95f,Rigid=rb,Collider=collider,Bone=bone,Size=size,ChainLength=Strands.Length[i],DampingRatio=Mathf.Clamp(Mathf.Sqrt(.75f/Strands.Length[i]),1f,1.6f),AuthorAngular=-Mathf.Log(Mathf.Max(.05f,1-Mathf.Clamp01(source.RotationDamping))),Dynamic=dynamic,RestLocalPosition=bone.localPosition,RestLocalRotation=bone.localRotation,CenterOffset=Quaternion.Inverse(bone.rotation)*(p-bone.position),OffsetPosition=bone.InverseTransformPoint(p),OffsetRotation=Quaternion.Inverse(bone.rotation)*q,BonePosition=Quaternion.Inverse(q)*(bone.position-p),BoneRotation=Quaternion.Inverse(q)*bone.rotation};for(var t=bone.parent;t!=null;t=t.parent)body.Depth++;
                if(data.SourceBones!=null&&source.Bone<data.SourceBones.Length){int parent=data.SourceBones[source.Bone].Parent;if(parent>=0&&parent<data.BoneMap.Length&&data.BoneMap[parent]>=0&&data.BoneMap[parent]<bones.Length){body.Mode2Parent=bones[data.BoneMap[parent]];body.Mode2Offset=body.Mode2Parent.InverseTransformPoint(bone.position);body.Mode2ScaledOffset=Quaternion.Inverse(body.Mode2Parent.rotation)*(bone.position-body.Mode2Parent.position);}body.Depth=0;for(int ancestor=parent;ancestor>=0&&ancestor<data.SourceBones.Length&&body.Depth<data.SourceBones.Length;ancestor=data.SourceBones[ancestor].Parent)body.Depth++;}
                indexed[i]=body;bodies.Add(body);if(effectiveHair[source.Bone])bridgeHairBones.Add(bone);if(dynamic){output.Add(body);drivenBones.Add(bone);}
            }
            foreach(var body in output)body.LongStrand=body.ChainLength>.12f;
            for(int i=0;i<indexed.Length;i++)if(indexed[i]!=null&&indexed[i].Dynamic&&Strands.Parent[i]>=0){var body=indexed[i];body.RenderParent=indexed[Strands.Parent[i]];if(body.RenderParent!=null)body.RenderOffset=Quaternion.Inverse(body.RenderParent.Bone.rotation)*(body.Bone.position-body.RenderParent.Bone.position);}
            var byBone=new Dictionary<Transform,Body>();foreach(var body in bodies)byBone[body.Bone]=body;
            foreach(var body in output)if(body.Source.Mode==2&&body.Mode2Parent!=null){for(var ancestor=body.Mode2Parent;ancestor!=null;ancestor=ancestor.parent){Body proxy;if(byBone.TryGetValue(ancestor,out proxy)&&proxy!=body&&proxy.Depth<body.Depth){body.ParentProxy=proxy;body.ParentOffset=Quaternion.Inverse(proxy.Bone.rotation)*(body.Mode2Parent.position-proxy.Bone.position);body.ParentRotation=Quaternion.Inverse(proxy.Bone.rotation)*body.Mode2Parent.rotation;break;}}}
            foreach(var body in bodies)if(!body.Dynamic)for(var parent=body.Bone.parent;parent!=null;parent=parent.parent){Body proxy;if(byBone.TryGetValue(parent,out proxy)&&proxy.Dynamic){body.KinematicParent=proxy;body.KinematicOffset=Quaternion.Inverse(proxy.Bone.rotation)*(body.Rigid.position-proxy.Bone.position);body.KinematicRotation=Quaternion.Inverse(proxy.Bone.rotation)*body.Rigid.rotation;break;}}
            for(int i=0;i<indexed.Length;i++)if(indexed[i]!=null)for(int j=0;j<i;j++)if(indexed[j]!=null){var a=indexed[i];var b=indexed[j];if((!a.Dynamic&&!b.Dynamic)||!a.Collider.enabled||!b.Collider.enabled)continue;if((a.Source.NonCollisionMask&(1<<b.Source.Group))!=0||(b.Source.NonCollisionMask&(1<<a.Source.Group))!=0)Physics.IgnoreCollision(a.Collider,b.Collider,true);}
            // Preserve one additional authored row below head-attached roots.
            // Follow longitudinal joints only, so a wide lateral sheet does not
            // expand the scalp protection to its entire connected component.
            var scalpDepth=new Dictionary<Body,int>();Transform head=null;foreach(var bone in bones)if(bone.name=="head_rig"){head=bone;break;}
            foreach(var link in data.Joints){if(link.Type!=0||link.RigidA<0||link.RigidB<0||link.RigidA>=indexed.Length||link.RigidB>=indexed.Length)continue;var a=indexed[link.RigidA];var b=indexed[link.RigidB];if(a==null||b==null||head==null)continue;if(a.Dynamic&&!b.Dynamic&&(b.Bone==head||b.Bone.IsChildOf(head)))scalpDepth[a]=0;if(b.Dynamic&&!a.Dynamic&&(a.Bone==head||a.Bone.IsChildOf(head)))scalpDepth[b]=0;}
            var scalpRoots=new HashSet<Body>(scalpDepth.Keys);for(int i=0;i<indexed.Length;i++)if(indexed[i]!=null&&indexed[i].Dynamic&&Strands.Arc[i]<=Mathf.Max(0,protectionLength)&&scalpRoots.Contains(indexed[Strands.Root[i]]))scalpDepth[indexed[i]]=Strands.Arc[i]==0?0:1;
            foreach(var body in output)body.Protected=scalpDepth.ContainsKey(body)&&!body.SparseRoot;
            // Joint-connected compound head volumes belong to one anchor.
            // A zero-DOF attachment must not collide with another volume of
            // that same anchor while being forced to keep its exact pose.
            int compoundPairs=0;
            foreach(var link in data.Joints){if(link.Type!=0||link.RigidA<0||link.RigidB<0||link.RigidA>=indexed.Length||link.RigidB>=indexed.Length||(link.MoveMin.sqrMagnitude+link.MoveMax.sqrMagnitude+link.RotationMin.sqrMagnitude+link.RotationMax.sqrMagnitude)>1e-10f)continue;var a=indexed[link.RigidA];var b=indexed[link.RigidB];if(a==null||b==null)continue;for(int side=0;side<2;side++){var node=side==0?a:b;var anchor=side==0?b:a;if(!node.Dynamic||!node.Protected||anchor.Dynamic)continue;foreach(var volume in bodies)if(!volume.Dynamic&&volume.Bone==anchor.Bone&&!Physics.GetIgnoreCollision(node.Collider,volume.Collider)){Physics.IgnoreCollision(node.Collider,volume.Collider,true);compoundPairs++;}}}
            int scalpIgnores=0;
            foreach(var node in output)if(node.Protected)foreach(var obstacle in bodies)if(!obstacle.Dynamic&&obstacle.Bone!=head&&obstacle.Bone.name!="neck"&&(head==null||!obstacle.Bone.IsChildOf(head))&&!Physics.GetIgnoreCollision(node.Collider,obstacle.Collider)){Physics.IgnoreCollision(node.Collider,obstacle.Collider,true);scalpIgnores++;}
            Debug.Log("MMS_SCALP_CONTACT_PRIORITY compoundPairsIgnored="+compoundPairs+" nonCranialPairsIgnored="+scalpIgnores+" distalContacts=retained");
            // Rest a complete connected dynamic island, never freeze an
            // individual link while its neighbours are still solving contacts.
            var islands=new Dictionary<Body,List<Body>>();foreach(var body in output)islands[body]=new List<Body>{body};
            foreach(var link in data.Joints){if(link.Type!=0||link.RigidA<0||link.RigidB<0||link.RigidA>=indexed.Length||link.RigidB>=indexed.Length)continue;var a=indexed[link.RigidA];var b=indexed[link.RigidB];if(a==null||b==null||!a.Dynamic||!b.Dynamic||ReferenceEquals(islands[a],islands[b]))continue;var merged=islands[a];var other=islands[b];foreach(var body in other){merged.Add(body);islands[body]=merged;}}
            var uniqueIslands=new HashSet<List<Body>>(islands.Values);foreach(var island in uniqueIslands){float length=0;double mass=0,moment=0;foreach(var body in island){length=Mathf.Max(length,body.ChainLength*worldScale);int index=Array.IndexOf(indexed,body);float arc=Strands.Arc[index]*worldScale;mass+=body.Rigid.mass;moment+=body.Rigid.mass*arc*arc;}
                // A tiny, light tip is not a full-length pendulum when almost
                // all authored mass sits beside the anchor. Keep ordinary mass
                // distributions unchanged; reduce only concentrated-root input.
                float responseLength=length;if(island.Count>2&&moment>1e-12&&mass>0)responseLength=Mathf.Min(length,3f*Mathf.Sqrt((float)(moment/mass)));
                float relativeLength=Mathf.Clamp01(responseLength/1.2f);float coupling=Mathf.Clamp(relativeLength*relativeLength,.1f,1f);float flowCoupling=Mathf.Clamp(Mathf.Pow(Mathf.Clamp01(length/1.2f),2),.1f,1f);foreach(var body in island){body.MotionCoupling=coupling;body.FlowCoupling=flowCoupling;}sleepIslands.Add(island.ToArray());}
            // Share acceleration coupling across a joint-connected clump. Short
            // clumps follow the character more closely; adjacent links never
            // receive conflicting acceleration just because their branch differs.

            // Animated-head attachments retain the author angle box. Only
            // internal long-hair links receive compliant bending/shear.
            int preservedRoots=0,softCrossLinks=0,softBends=0,authorSlides=0;
            foreach(var source in data.Joints){
                if(source.Type!=0||source.RigidA<0||source.RigidB<0||source.RigidA>=indexed.Length||source.RigidB>=indexed.Length)continue;
                var a=indexed[source.RigidA];var b=indexed[source.RigidB];if(a==null||b==null||(!a.Dynamic&&!b.Dynamic))continue;
                bool originalInternal=Strands.Dynamic(data,source.RigidA)&&Strands.Dynamic(data,source.RigidB);
                bool rootAttachment=(!a.Dynamic||!b.Dynamic)&&!originalInternal;
                bool sparseAttachment=rootAttachment&&((a.Dynamic&&a.SparseRoot&&scalpRoots.Contains(a))||(b.Dynamic&&b.SparseRoot&&scalpRoots.Contains(b)));
                if(a.SparseRoot&&b.SparseRoot&&scalpRoots.Contains(a)&&scalpRoots.Contains(b)&&(source.RotationMax-source.RotationMin).sqrMagnitude+(source.MoveMax-source.MoveMin).sqrMagnitude<1e-10f)continue;
                bool internalLong=originalInternal&&a.LongStrand&&b.LongStrand&&a.Bone!=b.Bone;
                bool longitudinal=Strands.Parent[source.RigidA]==source.RigidB||Strands.Parent[source.RigidB]==source.RigidA||a.Bone.IsChildOf(b.Bone)||b.Bone.IsChildOf(a.Bone);

                bool scalpBoundary=longitudinal&&(scalpDepth.ContainsKey(a)!=scalpDepth.ContainsKey(b));
                bool scalpJoint=scalpDepth.ContainsKey(a)&&scalpDepth.ContainsKey(b)&&(longitudinal||(scalpDepth[a]==0&&scalpDepth[b]==0));
                bool softCross=internalLong&&!scalpJoint&&!longitudinal&&(source.RotationMax-source.RotationMin).sqrMagnitude<1e-10f;
                Vector3 authoredSpan=source.RotationMax-source.RotationMin;
                bool authoredGuide=a.Source.Mode==1&&b.Source.Mode==1&&Strands.AuthoredFlexibleRig[source.RigidA];
                bool flexibleLongitudinal=internalLong&&!scalpJoint&&longitudinal&&(Mathf.Abs(authoredSpan.x)<1e-5f||Mathf.Abs(authoredSpan.z)<1e-5f);
                if(rootAttachment)preservedRoots++;else if(softCross)softCrossLinks++;else if(flexibleLongitudinal)softBends++;
                Vector3 min=new Vector3(-source.RotationMax.x,source.RotationMin.y,-source.RotationMax.z)*Mathf.Rad2Deg,max=new Vector3(-source.RotationMin.x,source.RotationMax.y,-source.RotationMin.z)*Mathf.Rad2Deg;
                // Keep the scalp attachment fixed; allow a small bend between
                // protected rows so upper clumps do not dump all motion into tips.
                bool rootFlex=scalpJoint&&longitudinal&&a.Dynamic&&b.Dynamic&&(scalpDepth[a]>0||scalpDepth[b]>0)&&(source.RotationMax-source.RotationMin).sqrMagnitude<1e-10f&&Mathf.Max(a.ChainLength,b.ChainLength)>.35f;
                if(rootFlex){if(Mathf.Abs(max.x-min.x)<.001f){min.x=-12;max.x=12;}if(Mathf.Abs(max.z-min.z)<.001f){min.z=-12;max.z=12;}}
                Vector3 range=max-min,center=(min+max)*.5f;
                Vector3 p=armature.TransformPoint(new Vector3(-source.Position.x,source.Position.y,-source.Position.z)*.08f);if(sparseAttachment){var root=a.Dynamic?a:b;int index=Array.IndexOf(indexed,root);p+=armature.TransformDirection(Strands.Direction(data,index))*protectionLength*worldScale;}Quaternion frame=armature.rotation*PmxPhysicsRotation.FromSource(source.Rotation);
                if(((rootAttachment||scalpJoint)&&!sparseAttachment&&range.sqrMagnitude<1e-6f)||softCross)jointProbes.Add(new JointProbe{A=a,B=b,FrameA=Quaternion.Inverse(a.Rigid.rotation)*frame,FrameB=Quaternion.Inverse(b.Rigid.rotation)*frame,Min=min,Max=max,Root=rootAttachment||scalpJoint});
                // Unity exposes symmetric Y/Z swing bounds. Define the native
                // joint zero at the author's angular midpoint, rotating the body
                // temporarily about its anchor so the linear anchors stay exact.
                Vector3 bias=new Vector3(range.x>=359?0:center.x,range.y>=359?0:center.y,range.z>=359?0:center.z);Quaternion turn=frame*PmxPhysicsRotation.FromGameDegrees(bias)*Quaternion.Inverse(frame);Vector3 originalPosition=b.Rigid.position;Quaternion originalRotation=b.Rigid.rotation;
                b.Rigid.position=p+turn*(originalPosition-p);b.Rigid.rotation=turn*originalRotation;
                var joint=a.Rigid.gameObject.AddComponent<ConfigurableJoint>();joint.connectedBody=b.Rigid;
                joint.autoConfigureConnectedAnchor=false;joint.anchor=a.Rigid.transform.InverseTransformPoint(p);joint.connectedAnchor=b.Rigid.transform.InverseTransformPoint(p);joint.axis=a.Rigid.transform.InverseTransformDirection(frame*Vector3.right);joint.secondaryAxis=a.Rigid.transform.InverseTransformDirection(frame*Vector3.up);joint.xMotion=joint.yMotion=joint.zMotion=ConfigurableJointMotion.Locked;
                // Unity has one radial linear limit. For symmetric author
                // boxes use the inscribed radius, never exceed any authored axis.
                Vector3 moveMin=source.MoveMin*.08f*worldScale,moveMax=source.MoveMax*.08f*worldScale;
                if((moveMin+moveMax).sqrMagnitude<1e-10f){
                    float radius=float.MaxValue;for(int axis=0;axis<3;axis++)if(moveMax[axis]>.00001f)radius=Mathf.Min(radius,moveMax[axis]);
                    if(radius<float.MaxValue){
                        joint.xMotion=moveMax.x>.00001f?ConfigurableJointMotion.Limited:ConfigurableJointMotion.Locked;
                        joint.yMotion=moveMax.y>.00001f?ConfigurableJointMotion.Limited:ConfigurableJointMotion.Locked;
                        joint.zMotion=moveMax.z>.00001f?ConfigurableJointMotion.Limited:ConfigurableJointMotion.Locked;
                        joint.linearLimit=new SoftJointLimit{limit=radius};authorSlides++;
                        joint.xDrive=new JointDrive{positionSpring=source.SpringMove.x,maximumForce=float.MaxValue};joint.yDrive=new JointDrive{positionSpring=source.SpringMove.y,maximumForce=float.MaxValue};joint.zDrive=new JointDrive{positionSpring=source.SpringMove.z,maximumForce=float.MaxValue};
                    }
                }
                joint.angularXMotion=range.x<.001f?ConfigurableJointMotion.Locked:range.x>=359?ConfigurableJointMotion.Free:ConfigurableJointMotion.Limited;
                joint.angularYMotion=range.y<.001f?ConfigurableJointMotion.Locked:range.y>=359?ConfigurableJointMotion.Free:ConfigurableJointMotion.Limited;
                joint.angularZMotion=range.z<.001f?ConfigurableJointMotion.Locked:range.z>=359?ConfigurableJointMotion.Free:ConfigurableJointMotion.Limited;
                if(flexibleLongitudinal||sparseAttachment){
                    // Keep nonzero author limits. A zero axis below the scalp
                    // is a compliant rest angle rather than an infinite bend stiffness.
                    if(range.x<.001f)joint.angularXMotion=ConfigurableJointMotion.Limited;
                    // Keep the author's longitudinal twist stop; only bend axes relax.
                    if(range.y<.001f)joint.angularYMotion=ConfigurableJointMotion.Locked;
                    if(range.z<.001f)joint.angularZMotion=ConfigurableJointMotion.Limited;
                }
                if(softCross){
                    joint.angularXMotion=joint.angularYMotion=joint.angularZMotion=ConfigurableJointMotion.Limited;
                    float width=Vector3.Distance(a.Rigid.position,originalPosition);
                    float shear=Mathf.Clamp(width*.08f,.0005f*worldScale,.003f*worldScale);
                    joint.xMotion=joint.yMotion=joint.zMotion=ConfigurableJointMotion.Limited;
                    joint.linearLimit=new SoftJointLimit{limit=shear};
                    float reducedMass=1f/(1f/a.Rigid.mass+1f/b.Rigid.mass),shearFrequency=24f;
                    var drive=new JointDrive{positionSpring=reducedMass*shearFrequency*shearFrequency,positionDamper=2f*reducedMass*shearFrequency,maximumForce=float.MaxValue};
                    joint.xDrive=joint.yDrive=joint.zDrive=drive;
                }
                joint.lowAngularXLimit=new SoftJointLimit{limit=Mathf.Clamp(min.x-bias.x,-177,177)};joint.highAngularXLimit=new SoftJointLimit{limit=Mathf.Clamp(max.x-bias.x,-177,177)};joint.angularYLimit=new SoftJointLimit{limit=Mathf.Min(177,range.y*.5f)};joint.angularZLimit=new SoftJointLimit{limit=Mathf.Min(177,range.z*.5f)};

                // Newly compliant bend axes need a finite fold stop. Keep the
                // author's nonzero limits, and keep twist locked. The stop is a
                // relative inter-segment bound, never a fixed world-space pose.
                if(flexibleLongitudinal||sparseAttachment){
                    float fold=sparseAttachment?80f:65f;
                    if(range.x<.001f){joint.lowAngularXLimit=new SoftJointLimit{limit=-fold};joint.highAngularXLimit=new SoftJointLimit{limit=fold};}
                    if(range.z<.001f)joint.angularZLimit=new SoftJointLimit{limit=fold};
                }
                if(softCross){joint.lowAngularXLimit=new SoftJointLimit{limit=-25};joint.highAngularXLimit=new SoftJointLimit{limit=25};joint.angularYLimit=joint.angularZLimit=new SoftJointLimit{limit=25};}
                float torqueScale=.0064f*worldScale*worldScale;Vector3 ia=a.Rigid.inertiaTensor,ib=b.Rigid.inertiaTensor;float inertiaA=(ia.x+ia.y+ia.z)/3f+a.Rigid.mass*(a.Rigid.position-p).sqrMagnitude,inertiaB=(ib.x+ib.y+ib.z)/3f+b.Rigid.mass*(originalPosition-p).sqrMagnitude;float inverseInertia=(a.Dynamic?1f/Mathf.Max(1e-8f,inertiaA):0f)+(b.Dynamic?1f/Mathf.Max(1e-8f,inertiaB):0f);float inertia=1f/Mathf.Max(1e-8f,inverseInertia);bool shapePreservation=a.Dynamic&&b.Dynamic||sparseAttachment||rootFlex;float chainLength=Mathf.Max(a.ChainLength,b.ChainLength);float frequency=(sparseAttachment||rootFlex)?18f:softCross?8f:flexibleLongitudinal?((scalpBoundary&&a.Source.Mode==2&&b.Source.Mode==2)?32f:18f):Mathf.Sqrt(5f)*18f;float shapeSpring=shapePreservation?inertia*frequency*frequency:0f,shapeDamper=shapePreservation?2f*.9f*Mathf.Max(a.Dynamic?a.DampingRatio:1f,b.Dynamic?b.DampingRatio:1f)*inertia*frequency:0f;
                // PhysX's hard tiny swing cones chatter under contact. Keep
                // authored bounds, but use a critically damped boundary spring
                // on internal narrow limits rather than a zero-tolerance impact.
                if(!scalpJoint&&!softCross&&!flexibleLongitudinal){
                    float stopFrequency=rootAttachment?160f:80f;
                    var stop=new SoftJointLimitSpring{spring=inertia*stopFrequency*stopFrequency,damper=2f*inertia*stopFrequency};
                    if(range.x>.001f&&range.x<30f)joint.angularXLimitSpring=stop;
                    if((range.y>.001f&&range.y<30f)||(range.z>.001f&&range.z<30f))joint.angularYZLimitSpring=stop;
                }
                var low=joint.lowAngularXLimit;low.contactDistance=Mathf.Min(.5f,Mathf.Max(.05f,range.x*.05f));joint.lowAngularXLimit=low;
                var high=joint.highAngularXLimit;high.contactDistance=low.contactDistance;joint.highAngularXLimit=high;
                var swingY=joint.angularYLimit;swingY.contactDistance=Mathf.Min(.5f,Mathf.Max(.05f,range.y*.05f));joint.angularYLimit=swingY;
                var swingZ=joint.angularZLimit;swingZ.contactDistance=Mathf.Min(.5f,Mathf.Max(.05f,range.z*.05f));joint.angularZLimit=swingZ;
                // Restoring torque must target an angle INSIDE the authored box.
                // Driving toward zero when the model excludes zero makes the
                // spring fight its hard stop on every simulation step.
                joint.rotationDriveMode=RotationDriveMode.XYAndZ;joint.angularXDrive=new JointDrive{positionSpring=source.SpringRotation.x*torqueScale+shapeSpring,positionDamper=shapeDamper,maximumForce=float.MaxValue};joint.angularYZDrive=new JointDrive{positionSpring=Mathf.Max(source.SpringRotation.y,source.SpringRotation.z)*torqueScale+shapeSpring,positionDamper=shapeDamper,maximumForce=float.MaxValue};Vector3 restTarget=new Vector3(Mathf.Clamp(0,min.x,max.x),Mathf.Clamp(0,min.y,max.y),Mathf.Clamp(0,min.z,max.z));joint.targetRotation=PmxPhysicsRotation.FromGameDegrees(restTarget)*Quaternion.Inverse(PmxPhysicsRotation.FromGameDegrees(bias));joint.enableCollision=false;joint.enablePreprocessing=false;joint.projectionMode=JointProjectionMode.PositionAndRotation;joint.projectionDistance=.002f*worldScale;joint.projectionAngle=rootAttachment||scalpJoint?.5f:5f;
                solverJoints.Add(joint);
                if(authoredGuide&&longitudinal&&!rootAttachment&&!scalpJoint&&Mathf.Max(a.ChainLength,b.ChainLength)>.4f&&(Mathf.Abs(authoredSpan.x)>1e-5f||Mathf.Abs(authoredSpan.z)>1e-5f))proneGuides.Add(new ProneGuide{Joint=joint,Low=joint.lowAngularXLimit.limit,High=joint.highAngularXLimit.limit,Z=joint.angularZLimit.limit,XMotion=joint.angularXMotion,ZMotion=joint.angularZMotion});
                if(rootAttachment||scalpJoint){if(a.Dynamic)a.Rigid.solverIterations=16;if(b.Dynamic)b.Rigid.solverIterations=16;}
                b.Rigid.position=originalPosition;b.Rigid.rotation=originalRotation;
            }
            Debug.Log("MMS_STRAND_JOINTS authorRoots="+preservedRoots+" compliantBends="+softBends+" compliantCrossLinks="+softCrossLinks+" authorLinearLimits="+authorSlides+" scalpBodies="+scalpDepth.Count);
            foreach(var body in output){body.Depth=0;for(var parent=body.Bone.parent;parent!=null;parent=parent.parent)body.Depth++;}
            output.Sort((a,b)=>a.Depth!=b.Depth?a.Depth.CompareTo(b.Depth):a.Source.Bone.CompareTo(b.Source.Bone));
            foreach(var body in output)if(body.RenderParent!=null&&body.RenderParent.Bone!=body.Bone&&body.RenderParent.RenderChild==null)body.RenderParent.RenderChild=body;
            foreach(var body in output){body.BindBoneRotation=body.Bone.rotation;body.FrameAnchor=body.Bone.parent!=null?body.Bone.parent:armature;body.AnchorRotation=body.FrameAnchor.rotation;body.BindTangent=body.RenderChild!=null?(body.RenderChild.Bone.position-body.Bone.position).normalized:body.RenderParent!=null?body.RenderParent.BindTangent:body.Bone.rotation*Vector3.down;if(body.BindTangent.sqrMagnitude<1e-8f)body.BindTangent=Vector3.down;body.BindNormal=body.RenderParent!=null?LongHairGeometry.TransportUp(body.RenderParent.BindTangent,body.RenderParent.BindNormal,body.BindTangent):LongHairGeometry.TransportUp(body.BindTangent,body.Bone.rotation*Vector3.forward,body.BindTangent);}

            foreach(var hair in output)foreach(var body in bodies){if(body.Source.Mode!=0||!body.Collider.enabled||data.Hair[body.Source.Bone])continue;if(data.SourceBones!=null&&!PmxConverter.IsHumanoidBone(data.SourceBones[body.Source.Bone]))continue;
                if((hair.Source.NonCollisionMask&(1<<body.Source.Group))!=0||(body.Source.NonCollisionMask&(1<<hair.Source.Group))!=0)continue;
                bool joined=false;foreach(var joint in data.Joints)if(joint.Type==0&&joint.RigidA>=0&&joint.RigidB>=0&&joint.RigidA<indexed.Length&&joint.RigidB<indexed.Length&&((indexed[joint.RigidA]==hair&&indexed[joint.RigidB]==body)||(indexed[joint.RigidB]==hair&&indexed[joint.RigidA]==body))){joined=true;break;}
                if(!joined)BodyContactPairs++;
            }
            Debug.Log("MMS_PMX_MASK_FIXED bodyContactPairs="+BodyContactPairs+" dynamic="+output.Count);

        }
        float Submerged(Body body,bool wet){if(DryInterior)return 0;if(float.IsNaN(WaterLevel))return wet?1:0;Quaternion q=body.Rigid.rotation;float radius=body.Source.Shape==0?body.Size.x:body.Source.Shape==2?body.Size.x+body.Size.y*.5f*Mathf.Abs((q*Vector3.up).y):Mathf.Abs((q*Vector3.right).y)*body.Size.x+Mathf.Abs((q*Vector3.up).y)*body.Size.y+Mathf.Abs((q*Vector3.forward).y)*body.Size.z;return Mathf.SmoothStep(0,1,Mathf.Clamp01(.5f+(WaterLevel-body.Rigid.position.y)/(Mathf.Max(.005f,radius)*2)));}
        public void Simulate(float dt,bool wet)
        {
            if(dt<=0)return;
            var environment=new Vector4(WetGravity,AirGravity,WetDrag,AirDrag);if(environment!=lastEnvironment||FlowStrength!=lastFlow){lastFlow=FlowStrength;foreach(var body in output){body.Rigid.WakeUp();body.RestTimer=0;}lastEnvironment=environment;}
            bool changed=collisionState!=CollisionsEnabled;collisionState=CollisionsEnabled;
            if(changed)foreach(var body in output){body.Collider.enabled=CollisionsEnabled;body.Rigid.WakeUp();}
            foreach(var body in bodies){
                if(!ready){body.Rigid.position=body.Bone.TransformPoint(body.OffsetPosition);body.Rigid.rotation=body.Bone.rotation*body.OffsetRotation;body.Wetness=Submerged(body,wet);}
                if(!body.Dynamic){Vector3 target=body.Bone.TransformPoint(body.OffsetPosition);Quaternion rotation=body.Bone.rotation*body.OffsetRotation;body.StartPosition=ready?(gameplayStability?body.Rigid.position:body.TargetPosition):target;body.StartRotation=ready?(gameplayStability?body.Rigid.rotation:body.TargetRotation):rotation;body.TargetPosition=target;body.TargetRotation=rotation;}
            }
            // Keep scalp/fringe author limits. Only the long-hair driver
            // hinges adapt when the animated torso lies across the water.
            float submerged=0;foreach(var body in output)submerged+=body.Wetness;submerged/=Mathf.Max(1,output.Count);
            float horizontal=bridgeNeck!=null?1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.35f,.8f,Mathf.Abs(Vector3.Dot(bridgeNeck.up,Vector3.up)))):0;
            proneBlend=Mathf.MoveTowards(proneBlend,horizontal*submerged,dt*2f);
            if(Mathf.Abs(proneBlend-lastProne)>.001f){lastProne=proneBlend;foreach(var guide in proneGuides){var joint=guide.Joint;bool adapted=proneBlend>.001f;joint.angularXMotion=adapted?ConfigurableJointMotion.Limited:guide.XMotion;joint.angularZMotion=adapted?ConfigurableJointMotion.Limited:guide.ZMotion;var low=joint.lowAngularXLimit;low.limit=Mathf.Lerp(guide.Low,Mathf.Min(guide.Low,-45f),proneBlend);joint.lowAngularXLimit=low;var high=joint.highAngularXLimit;high.limit=Mathf.Lerp(guide.High,Mathf.Max(guide.High,45f),proneBlend);joint.highAngularXLimit=high;var z=joint.angularZLimit;z.limit=Mathf.Lerp(guide.Z,Mathf.Max(guide.Z,45f),proneBlend);joint.angularZLimit=z;}}
            // A scene warp must not sweep animated colliders across the old
            // world-space hair pose. Rebase the whole isolated scene coherently;
            // ordinary movement continues through the normal contact solver.
            Vector3 framePosition=bridgeHead!=null?bridgeHead.position:armature.position;Quaternion frameRotation=bridgeHead!=null?bridgeHead.rotation:armature.rotation;
            bool turned=ready&&Quaternion.Angle(lastFrameRotation,frameRotation)>.08f;
            if(ready&&(framePosition-lastFramePosition).sqrMagnitude>.75f*.75f){
                Quaternion delta=frameRotation*Quaternion.Inverse(lastFrameRotation);
                foreach(var body in bodies){body.Rigid.position=framePosition+delta*(body.Rigid.position-lastFramePosition);body.Rigid.rotation=delta*body.Rigid.rotation;if(body.Dynamic){body.Rigid.velocity=Vector3.zero;body.Rigid.angularVelocity=Vector3.zero;body.RestTimer=0;}else{body.StartPosition=body.Rigid.position;body.StartRotation=body.Rigid.rotation;}}
                if(bridgeRigid!=null){bridgeRigid.position=framePosition+delta*(bridgeRigid.position-lastFramePosition);bridgeRigid.rotation=delta*bridgeRigid.rotation;}originVelocity=originAcceleration=Vector3.zero;
                sourceFramePosition=framePosition+delta*(sourceFramePosition-lastFramePosition);sourceFrameRotation=delta*sourceFrameRotation;
                simulatedFrameRotation=delta*simulatedFrameRotation;
                bridgeTargetA=framePosition+delta*(bridgeTargetA-lastFramePosition);bridgeTargetB=framePosition+delta*(bridgeTargetB-lastFramePosition);
                solvedBridgeA=framePosition+delta*(solvedBridgeA-lastFramePosition);solvedBridgeB=framePosition+delta*(solvedBridgeB-lastFramePosition);
            }
            else if(ready){
                // Simulate velocity relative to the moving character origin.
                // Author damping removes strand motion, not travel through the
                // world. Hydrodynamic flow and acceleration are separate forces.
                Vector3 shift=framePosition-lastFramePosition;
                if(shift.sqrMagnitude>1e-12f){foreach(var body in bodies){body.Rigid.position+=shift;if(!body.Dynamic)body.StartPosition+=shift;}if(bridgeRigid!=null)bridgeRigid.position+=shift;bridgeTargetA+=shift;bridgeTargetB+=shift;solvedBridgeA+=shift;solvedBridgeB+=shift;sourceFramePosition+=shift;}
                // Retain a length/mass-appropriate share of head-turn inertia.
                // The carried fraction changes frame without injecting velocity.
                Quaternion turn=frameRotation*Quaternion.Inverse(lastFrameRotation);
                if(!gameplayStability)CarryHeadRotation(framePosition,turn);
                Vector3 previous=originVelocity;originVelocity=Vector3.Lerp(originVelocity,shift/dt,1-Mathf.Exp(-12f*dt));originAcceleration=Vector3.ClampMagnitude((originVelocity-previous)/dt,30f);
            }
            else originVelocity=originAcceleration=Vector3.zero;
            if(turned||originAcceleration.sqrMagnitude>.0001f)foreach(var body in output){body.Rigid.WakeUp();body.RestTimer=0;}
            lastFramePosition=framePosition;lastFrameRotation=frameRotation;
            if(bridgeCollider!=null){bridgeStartA=gameplayStability?solvedBridgeA:bridgeTargetA;bridgeStartB=gameplayStability?solvedBridgeB:bridgeTargetB;bridgeTargetA=bridgeNeck.position;bridgeTargetB=bridgeHead.position;}
            Transform poseFrame=bridgeHead!=null?bridgeHead:armature;
            Vector3 frameStart=ready?sourceFramePosition:poseFrame.position;Quaternion rotationStart=ready?sourceFrameRotation:poseFrame.rotation;
            sourceFramePosition=poseFrame.position;sourceFrameRotation=poseFrame.rotation;
            if(!ready){simulatedFrameRotation=sourceFrameRotation;simulationRemainder=0;posesReady=false;CaptureSimulationPose(sourceFramePosition,sourceFrameRotation);}
            float priorRemainder=simulationRemainder,total=priorRemainder+dt;
            int steps=Mathf.Clamp(Mathf.FloorToInt((total+1e-6f)/FixedStep),0,maxSubsteps);LastSubsteps=steps;float h=FixedStep;
            simulationRemainder=gameplayStability&&total-steps*h>h?Mathf.Repeat(total,h):Mathf.Clamp(total-steps*h,0,h);
            Quaternion physicsFrameStart=simulatedFrameRotation;
            // Map authored resistance into a bounded drag budget shared by all
            // models. A PMX value of 1 must not zero every externally applied
            // force in PhysX; water/air drag provides the environmental damping.
            // Character locomotion changes velocity abruptly. Bound only dry-air
            // translational impulses; the existing falling response restores the
            // vertical free-fall acceleration below. Full water behavior is retained.
            Vector3 boundedAirAcceleration=AdaptiveAirResponse?Vector3.ClampMagnitude(originAcceleration,.75f*Mathf.Max(.1f,AirGravity)):originAcceleration;
            for(int step=0;step<steps;step++){
                // Advance the kinematic anchors and the rotating inertial frame to
                // the same time. Carrying the whole turn before the first step
                // puts the hair ahead of its anchors and makes joints pull it back.
                float t=gameplayStability?(step+1f)/steps:Mathf.Clamp01(((step+1f)*h-priorRemainder)/dt);
                Quaternion stepFrame=Quaternion.Slerp(gameplayStability?physicsFrameStart:rotationStart,sourceFrameRotation,t);
                if(gameplayStability)
                {
                    CarryHeadRotation(framePosition,stepFrame*Quaternion.Inverse(simulatedFrameRotation));
                    simulatedFrameRotation=stepFrame;
                }
                if(bridgeCollider!=null){
                    solvedBridgeA=Vector3.Lerp(bridgeStartA,bridgeTargetA,t);
                    solvedBridgeB=Vector3.Lerp(bridgeStartB,bridgeTargetB,t);
                    PoseBridge(solvedBridgeA,solvedBridgeB,true);
                }
                foreach(var body in bodies)if(!body.Dynamic){var position=Vector3.Lerp(body.StartPosition,body.TargetPosition,t);var rotation=Quaternion.Slerp(body.StartRotation,body.TargetRotation,t);if(body.KinematicParent!=null){var parent=body.KinematicParent;var pq=parent.Rigid.rotation*parent.BoneRotation;var pp=parent.Rigid.position+parent.Rigid.rotation*parent.BonePosition;position=pp+pq*body.KinematicOffset;rotation=pq*body.KinematicRotation;}if((position-body.Rigid.position).sqrMagnitude>1e-10f||Quaternion.Angle(rotation,body.Rigid.rotation)>.005f){body.Rigid.MovePosition(position);body.Rigid.MoveRotation(rotation);}body.PosePosition=position+rotation*body.BonePosition;body.PoseRotation=rotation*body.BoneRotation;}
                foreach(var body in output){float target=Submerged(body,wet),blend=Mathf.MoveTowards(body.Wetness,target,h*4f);if(Mathf.Abs(blend-body.Wetness)>.001f)body.Rigid.WakeUp();body.Wetness=blend;float retained=(1-blend)*Mathf.Clamp01(RetainedMoisture);float authorAngular=body.AuthorAngular;float angular=(Mathf.Lerp(1,3,blend)+retained*.35f+authorAngular)*body.DampingRatio;if(Mathf.Abs(body.Rigid.angularDrag-angular)>.001f)body.Rigid.angularDrag=angular;if(body.Rigid.IsSleeping())continue;float fall=(1-blend)*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.5f,3f,-originVelocity.y));Vector3 flow=originVelocity*body.FlowCoupling;Vector3 sheetNormal=(body.Rigid.rotation*body.BoneRotation*Quaternion.Inverse(body.BindBoneRotation))*body.BindNormal;sheetNormal=Vector3.ProjectOnPlane(sheetNormal,Vector3.up);if(sheetNormal.sqrMagnitude>.01f){sheetNormal.Normalize();Vector3 broad=sheetNormal*Vector3.Dot(originVelocity,sheetNormal),edge=Vector3.ProjectOnPlane(originVelocity,Vector3.up)-broad;Vector3 airFlow=broad*Mathf.Sqrt(body.FlowCoupling)+edge*body.MotionCoupling+Vector3.up*flow.y;flow=Vector3.Lerp(airFlow,flow,blend);}Vector3 inertialAcceleration=Vector3.Lerp(boundedAirAcceleration,originAcceleration,blend);Vector3 acceleration=inertialAcceleration*body.MotionCoupling;flow.y=Mathf.Lerp(flow.y,originVelocity.y,fall);acceleration.y=Mathf.Lerp(acceleration.y,originAcceleration.y,fall);Vector3 relativeVelocity=body.Rigid.velocity;Vector3 velocity=relativeVelocity+flow*(1f+Mathf.Max(0,FlowStrength));if(AdaptiveAirResponse&&blend<1){Vector3 airWorld=relativeVelocity+originVelocity*(1f+Mathf.Max(0,FlowStrength));float coupling=body.FlowCoupling;if(sheetNormal.sqrMagnitude>.01f&&airWorld.sqrMagnitude>1e-8f){float normal=Vector3.Dot(airWorld,sheetNormal),vertical=airWorld.y;float edge2=Mathf.Max(0,airWorld.sqrMagnitude-normal*normal-vertical*vertical);coupling=((normal*normal+vertical*vertical)*body.FlowCoupling+edge2*body.MotionCoupling)/airWorld.sqrMagnitude;}Vector3 airDragVelocity=relativeVelocity+originVelocity*(coupling*(1f+Mathf.Max(0,FlowStrength)));airDragVelocity.y=Mathf.Lerp(airDragVelocity.y,airWorld.y,fall);velocity=Vector3.Lerp(airDragVelocity,velocity,blend);}Vector3 axis=body.Rigid.rotation*Vector3.up,along=axis*Vector3.Dot(velocity,axis);body.Rigid.AddForce(Vector3.down*Mathf.Lerp(AirGravity,WetGravity,blend)-acceleration-along*Mathf.Lerp(1.275f*(AirDrag/3f)*(1+retained*.15f),3f*(WetDrag/10f),blend)-(velocity-along)*Mathf.Lerp(AirDrag*(1+retained*.15f),WetDrag,blend),ForceMode.Acceleration);}
                physics.Simulate(h);
                CaptureSimulationPose(Vector3.Lerp(frameStart,sourceFramePosition,t),stepFrame);
            }
            InterpolatePose();diagnosticTime+=dt;if(MeasureEveryStep||diagnosticTime>=.25f){MeasureJoints();diagnosticTime=0;}
            if(StabilizeRenderRoll)foreach(var body in output){var delta=body.PoseRotation*Quaternion.Inverse(body.BindBoneRotation);body.FrameTangent=body.RenderChild!=null?(body.RenderChild.PosePosition-body.PosePosition).normalized:delta*body.BindTangent;if(body.FrameTangent.sqrMagnitude<1e-8f)body.FrameTangent=delta*body.BindTangent;body.FrameNormal=body.RenderParent!=null?LongHairGeometry.TransportUp(body.RenderParent.FrameTangent,body.RenderParent.FrameNormal,body.FrameTangent):LongHairGeometry.TransportUp((body.FrameAnchor.rotation*Quaternion.Inverse(body.AnchorRotation))*body.BindTangent,(body.FrameAnchor.rotation*Quaternion.Inverse(body.AnchorRotation))*body.BindNormal,body.FrameTangent);if(body.LongStrand&&!body.Protected){var frame=Quaternion.LookRotation(body.FrameNormal,body.FrameTangent);var bind=Quaternion.LookRotation(body.BindNormal,body.BindTangent);var stable=frame*Quaternion.Inverse(bind)*body.BindBoneRotation;var relative=body.PoseRotation*Quaternion.Inverse(stable);var axis=body.FrameTangent;float projection=Vector3.Dot(new Vector3(relative.x,relative.y,relative.z),axis),norm=Mathf.Sqrt(projection*projection+relative.w*relative.w);if(norm>1e-6f){float angle=2f*Mathf.Atan2(projection,relative.w)*Mathf.Rad2Deg;body.RollAngle+=Mathf.DeltaAngle(body.RollAngle,angle);float allowed=Mathf.Clamp(body.RollAngle,-45,45);if(Mathf.Abs(body.RollAngle)>45){var twist=new Quaternion(axis.x*projection/norm,axis.y*projection/norm,axis.z*projection/norm,relative.w/norm);body.PoseRotation=relative*Quaternion.Inverse(twist)*Quaternion.AngleAxis(allowed,axis)*stable;}}}}
            LimitedHairLinks=RecoveredHairLinks=0;WetBodies=AirBodies=SleepingBodies=0;
            foreach(var body in output){if(gameplayStability)ApplyStabilizedPose(body,dt,steps>0);else body.Bone.SetPositionAndRotation(body.PosePosition,body.PoseRotation);if(body.Wetness>.5f)WetBodies++;else AirBodies++;if(body.Rigid.velocity.sqrMagnitude<9e-6f&&body.Rigid.angularVelocity.sqrMagnitude<.0004f)body.RestTimer+=dt;else body.RestTimer=0;}
            ready=true;
            foreach(var island in sleepIslands){bool atRest=true;foreach(var body in island)if(body.RestTimer<=.7f){atRest=false;break;}if(atRest)foreach(var body in island)body.Rigid.Sleep();}
            foreach(var body in output)if(body.Rigid.IsSleeping())SleepingBodies++;
            foreach(var body in output){
                if(!gameplayStability&&!body.LongStrand&&body.Source.Mode==2&&body.Mode2Parent!=null)body.Bone.position=body.Mode2Parent.TransformPoint(body.Mode2Offset);
                // Render-only mode-2 position inheritance must not teleport the
                // simulated rigid body after contact solving each frame.
                body.PosePosition=body.Bone.position;body.PoseRotation=body.Bone.rotation;
            }
        }
        private void CarryHeadRotation(Vector3 pivot,Quaternion turn)
        {
            if(Quaternion.Angle(Quaternion.identity,turn)<=.005f)return;
            foreach(var body in output)
            {
                Quaternion carry=Quaternion.Slerp(Quaternion.identity,turn,1f-body.MotionCoupling);
                var rigid=body.Rigid;
                rigid.position=pivot+carry*(rigid.position-pivot);
                rigid.rotation=carry*rigid.rotation;
                rigid.velocity=carry*rigid.velocity;
                rigid.angularVelocity=carry*rigid.angularVelocity;
            }
        }

        private void CaptureSimulationPose(Vector3 position,Quaternion rotation){
            Quaternion inverse=Quaternion.Inverse(rotation);
            foreach(var body in output){Vector3 local=inverse*(body.Rigid.position+body.Rigid.rotation*body.BonePosition-position);Quaternion turn=inverse*body.Rigid.rotation*body.BoneRotation;body.PreviousLocalPose=posesReady?body.CurrentLocalPose:local;body.PreviousLocalRotation=posesReady?body.CurrentLocalRotation:turn;body.CurrentLocalPose=local;body.CurrentLocalRotation=turn;}
            posesReady=true;
        }
        private void InterpolatePose(){
            Transform frame=bridgeHead!=null?bridgeHead:armature;float alpha=simulationRemainder/FixedStep;
            foreach(var body in output){body.PosePosition=frame.position+frame.rotation*Vector3.Lerp(body.PreviousLocalPose,body.CurrentLocalPose,alpha);body.PoseRotation=frame.rotation*Quaternion.Slerp(body.PreviousLocalRotation,body.CurrentLocalRotation,alpha);}
        }
        public void Dispose(){foreach(var proxy in unboundProxies)if(proxy!=null){if(Application.isPlaying)UnityEngine.Object.Destroy(proxy.gameObject);else UnityEngine.Object.DestroyImmediate(proxy.gameObject);}unboundProxies.Clear();if(bridgeRigid!=null){if(Application.isPlaying)UnityEngine.Object.Destroy(bridgeRigid.gameObject);else UnityEngine.Object.DestroyImmediate(bridgeRigid.gameObject);}foreach(var b in bodies)if(b.Rigid!=null){if(Application.isPlaying)UnityEngine.Object.Destroy(b.Rigid.gameObject);else UnityEngine.Object.DestroyImmediate(b.Rigid.gameObject);}foreach(var m in materials){if(Application.isPlaying)UnityEngine.Object.Destroy(m);else UnityEngine.Object.DestroyImmediate(m);}if(scene.IsValid()&&Application.isPlaying)SceneManager.UnloadSceneAsync(scene);}
    }
}
