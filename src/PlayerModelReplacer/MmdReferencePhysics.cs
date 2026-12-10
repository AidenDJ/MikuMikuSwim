// Native ABI declarations follow UMT (MIT), copyright CandidumGames.
// Full upstream and Bullet license texts ship in Licenses/MmdBullet.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;
namespace MikuPlayerReplacer
{
    internal sealed class MmdReferencePhysics:IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] internal struct NativeBody
        {
            public int Index,Bone; public byte Group;public short Mask;public byte Shape;
            public Vector3 Size,Position,Rotation;public float Mass,Drag,AngularDrag,Bounce,Friction;public byte Mode;
            public Matrix4x4 Offset; public byte NoBone;public Matrix4x4 InverseOffset;public Vector3 BonePosition;
            public Matrix4x4 World;public int Level;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct NativeJoint
        {
            public byte Type; public int A,B;public Matrix4x4 FrameA,FrameB;
            public Vector3 Min,Max,AngularMin,AngularMax,Spring,AngularSpring;
        }
        [StructLayout(LayoutKind.Sequential)] struct Config
        {
            public Vector3 GroundNormal;public float Ground,Scale,Margin,SpringDamping,AngularDamping;public int Reinforce;
        }
        const string Library="UMTNativePlugin";const float Step=1f/120f;const float MetersPerUnit=.08f;
        [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr LoadLibraryW(string file);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr MMDBulletPhysicsCreate(float[] gravity,int iterations,int maxSteps,float step);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern void MMDBulletPhysicsDestroy(IntPtr context);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern void MMDBulletPhysicsSetConfig(IntPtr context,ref Config config);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern void MMDBulletPhysicsBuildRigidBodies(IntPtr context,[In]NativeBody[] bodies,int count);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern void MMDBulletPhysicsBuildJoints(IntPtr context,[In]NativeJoint[] joints,int count);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern void MMDBulletPhysicsSetRigidBodyTransforms(IntPtr context,UIntPtr count,[In]Matrix4x4[] matrices,[In]int[] indices,[MarshalAs(UnmanagedType.I1)]bool clear);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern void MMDBulletPhysicsGetRigidBodyMotionTransforms(IntPtr context,UIntPtr count,[In]int[] indices,[Out]Matrix4x4[] matrices);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern void MMDBulletPhysicsStepSimulation(IntPtr context,float time);
        static IntPtr libraryHandle;
        readonly Transform armature;readonly Transform[] bones;readonly NativeBody[] definitions;
        readonly NativeJoint[] joints;readonly Matrix4x4[] poses,targets,previous,scratch,oldPoses;
        readonly int[] indices,anchors,aligned,ordered;readonly HashSet<Transform> driven=new HashSet<Transform>();
        readonly List<Transform> proxies=new List<Transform>();
        readonly float scale;IntPtr context;float accumulator;bool initialized,wasEnabled,wet=true,contacts=true;
        Vector3 lastRoot;public float MaxJointError {get;private set;}public float MaxSpeed {get;private set;}
        public int BodyCount {get{return definitions.Length;}}
        static Vector3 Convert(Vector3 v){return new Vector3(-v.x,v.y,-v.z)*.08f;}
        static Quaternion Rotation(Vector3 v){return PmxPhysicsRotation.FromSource(v);}
        static Matrix4x4 BoneMatrix(Transform t){return Matrix4x4.TRS(t.position/MetersPerUnit,t.rotation,Vector3.one);}
        public MmdReferencePhysics(MmdHairDefinition data,Transform[] rig,Transform root)
        {
            if(Marshal.SizeOf(typeof(NativeBody))!=288 || Marshal.SizeOf(typeof(NativeJoint))!=212 || Marshal.SizeOf(typeof(Config))!=36)
                throw new InvalidOperationException("MMD native ABI layout mismatch");
            if(libraryHandle==IntPtr.Zero)
            {
                string path=Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location),"Native","UMTNativePlugin.dll");
                libraryHandle=LoadLibraryW(path);if(libraryHandle==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),"Cannot load "+path);
            }
            data=PmxUnboundHair.Expand(data,ref rig,root,proxies);
            armature=root;scale=Mathf.Abs(root.lossyScale.x);int count=data.Bodies.Length;
            definitions=new NativeBody[count];bones=new Transform[count];poses=new Matrix4x4[count];targets=new Matrix4x4[count];previous=new Matrix4x4[count];scratch=new Matrix4x4[count];oldPoses=new Matrix4x4[count];indices=new int[count];
            var anchorList=new List<int>();var alignedList=new List<int>();var dynamicList=new List<int>();
            for(int i=0;i<count;i++)
            {
                indices[i]=i;var source=data.Bodies[i];int original=source.Bone;
                int mapped=original>=0&&original<data.BoneMap.Length?data.BoneMap[original]:-1;
                Transform bone=mapped>=0&&mapped<rig.Length?rig[mapped]:root;bones[i]=bone;
                bool dynamic=original>=0&&original<data.Hair.Length&&data.Hair[original]&&source.Mode>0;
                Matrix4x4 world=Matrix4x4.TRS(root.TransformPoint(Convert(source.Position))/MetersPerUnit,root.rotation*Rotation(source.Rotation),Vector3.one);
                Matrix4x4 offset=BoneMatrix(bone).inverse*world;
                definitions[i]=new NativeBody{Index=i,Bone=mapped,Group=(byte)Mathf.Clamp(source.Group,0,15),Mask=unchecked((short)~source.NonCollisionMask),Shape=(byte)source.Shape,
                    Size=source.Size*scale,Position=world.GetColumn(3),Rotation=source.Rotation,Mass=Mathf.Max(.0001f,source.Mass),Drag=Mathf.Clamp01(source.MoveDamping),AngularDrag=Mathf.Clamp01(source.RotationDamping),
                    Bounce=source.Bounce,Friction=source.Friction,Mode=(byte)(dynamic?source.Mode:0),Offset=offset,InverseOffset=offset.inverse,NoBone=(byte)(mapped<0?1:0),BonePosition=bone.position,World=world,Level=0};
                poses[i]=targets[i]=previous[i]=world;
                if(dynamic){dynamicList.Add(i);driven.Add(bone);if(source.Mode==2)alignedList.Add(i);}else anchorList.Add(i);
            }
            var jointList=new List<NativeJoint>();
            foreach(var joint in data.Joints)
            {
                int a=joint.RigidA,b=joint.RigidB;
                if(joint.Type<0||joint.Type>1||a<0||b<0||a>=count||b>=count||a==b)continue;
                if(definitions[a].Mode==0 && definitions[b].Mode==0)continue;
                Matrix4x4 world=Matrix4x4.TRS(root.TransformPoint(Convert(joint.Position))/MetersPerUnit,root.rotation*Rotation(joint.Rotation),Vector3.one);
                jointList.Add(new NativeJoint{Type=(byte)joint.Type,A=a,B=b,FrameA=poses[a].inverse*world,FrameB=poses[b].inverse*world,
                    Min=new Vector3(-joint.MoveMax.x,joint.MoveMin.y,-joint.MoveMax.z)*scale,Max=new Vector3(-joint.MoveMin.x,joint.MoveMax.y,-joint.MoveMin.z)*scale,
                    AngularMin=new Vector3(-joint.RotationMax.x,joint.RotationMin.y,-joint.RotationMax.z),AngularMax=new Vector3(-joint.RotationMin.x,joint.RotationMax.y,-joint.RotationMin.z),
                    Spring=joint.SpringMove,AngularSpring=joint.SpringRotation*(scale*scale)});
            }
            joints=jointList.ToArray();anchors=anchorList.ToArray();aligned=alignedList.ToArray();
            dynamicList.Sort((a,b)=>Depth(bones[a]).CompareTo(Depth(bones[b])));ordered=dynamicList.ToArray();
            try{BuildContext();}catch{Dispose();throw;}
        }
        static int Depth(Transform t){int n=0;for(var p=t.parent;p!=null;p=p.parent)n++;return n;}
        void BuildContext()
        {
            if(context!=IntPtr.Zero){MMDBulletPhysicsDestroy(context);context=IntPtr.Zero;}
            context=MMDBulletPhysicsCreate(new[]{0f,wet?-29.375f:-98f,0f},8,8,Step);
            if(context==IntPtr.Zero)throw new InvalidOperationException("Bullet context allocation failed");
            var config=new Config{GroundNormal=Vector3.up,Ground=-1000000,Scale=scale,Margin=.04f*scale,SpringDamping=1f,AngularDamping=1f,Reinforce=0};
            MMDBulletPhysicsSetConfig(context,ref config);
            var bodies=(NativeBody[])definitions.Clone();
            for(int i=0;i<bodies.Length;i++)
            {
                if(!contacts)bodies[i].Mask=0;
                if(wet&&bodies[i].Mode>0){bodies[i].Drag=1f-(1f-bodies[i].Drag)*.5f;bodies[i].AngularDrag=1f-(1f-bodies[i].AngularDrag)*.7f;}
            }
            MMDBulletPhysicsBuildRigidBodies(context,bodies,bodies.Length);
            MMDBulletPhysicsBuildJoints(context,joints,joints.Length);
            PushAll(poses,true);
        }
        void PushAll(Matrix4x4[] values,bool clear){MMDBulletPhysicsSetRigidBodyTransforms(context,(UIntPtr)indices.Length,values,indices,clear);}
        void Push(int[] selected,Matrix4x4[] values,bool clear)
        {
            if(selected.Length==0)return;
            for(int i=0;i<selected.Length;i++)scratch[i]=values[selected[i]];
            MMDBulletPhysicsSetRigidBodyTransforms(context,(UIntPtr)selected.Length,scratch,selected,clear);
        }
        public bool Drives(Transform[] chain){foreach(var bone in chain)if(driven.Contains(bone))return true;return false;}
        public void Update(float dt,bool enabled,bool collision,bool cinematic,float gravity)
        {
            if(context==IntPtr.Zero)return;
            bool newWet=gravity<7f;
            if(newWet!=wet||collision!=contacts){wet=newWet;contacts=collision;BuildContext();}
            for(int i=0;i<bones.Length;i++)targets[i]=BoneMatrix(bones[i])*definitions[i].Offset;
            if(!initialized||!wasEnabled||!enabled||Vector3.Distance(lastRoot,armature.position)>1f)
            {Array.Copy(targets,poses,poses.Length);Array.Copy(targets,previous,poses.Length);PushAll(poses,true);accumulator=0;}
            initialized=true;wasEnabled=enabled;lastRoot=armature.position;
            if(!enabled)return;
            accumulator+=Mathf.Clamp(dt,0,.05f);int steps=Mathf.Min(6,(int)(accumulator/Step));
            for(int step=0;step<steps;step++)
            {
                for(int i=0;i<anchors.Length;i++)
                {
                    int index=anchors[i];var a=previous[index];var b=targets[index];
                    scratch[i]=Matrix4x4.TRS(Vector3.Lerp(a.GetColumn(3),b.GetColumn(3),(step+1f)/steps),Quaternion.Slerp(a.rotation,b.rotation,(step+1f)/steps),Vector3.one);
                }
                if(anchors.Length>0)MMDBulletPhysicsSetRigidBodyTransforms(context,(UIntPtr)anchors.Length,scratch,anchors,false);
                Array.Copy(poses,oldPoses,poses.Length);
                MMDBulletPhysicsStepSimulation(context,Step);
                MMDBulletPhysicsGetRigidBodyMotionTransforms(context,(UIntPtr)indices.Length,indices,poses);
                MaxSpeed=0;foreach(int i in ordered)MaxSpeed=Mathf.Max(MaxSpeed,Vector3.Distance(oldPoses[i].GetColumn(3),poses[i].GetColumn(3))*MetersPerUnit/Step);
                accumulator-=Step;
            }
            MaxJointError=0;
            foreach(var joint in joints)
            {
                Matrix4x4 a=poses[joint.A]*joint.FrameA,b=poses[joint.B]*joint.FrameB;
                Vector3 d=a.inverse.MultiplyPoint3x4(b.GetColumn(3));
                Vector3 clamped=new Vector3(Mathf.Clamp(d.x,joint.Min.x,joint.Max.x),Mathf.Clamp(d.y,joint.Min.y,joint.Max.y),Mathf.Clamp(d.z,joint.Min.z,joint.Max.z));
                MaxJointError=Mathf.Max(MaxJointError,Vector3.Distance(d,clamped)*MetersPerUnit);
            }
            foreach(int i in ordered)
            {
                Matrix4x4 bone=poses[i]*definitions[i].InverseOffset;
                if(definitions[i].Mode==1)bones[i].position=(Vector3)bone.GetColumn(3)*MetersPerUnit;
                bones[i].rotation=bone.rotation;
            }
            foreach(int i in aligned){var m=poses[i];var position=(BoneMatrix(bones[i])*definitions[i].Offset).GetColumn(3);m.SetColumn(3,position);m.m33=1;poses[i]=m;}
            Push(aligned,poses,false);
            if(steps>0)for(int i=0;i<anchors.Length;i++){int k=anchors[i];previous[k]=targets[k];}
        }
        public void Dispose(){if(context!=IntPtr.Zero){MMDBulletPhysicsDestroy(context);context=IntPtr.Zero;}foreach(var proxy in proxies)if(proxy!=null)UnityEngine.Object.Destroy(proxy.gameObject);proxies.Clear();}
    }
}
