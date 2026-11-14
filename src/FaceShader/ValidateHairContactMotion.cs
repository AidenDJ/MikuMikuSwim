using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
public static class ValidateHairContactMotion
{
    public static void Run()
    {
        try
        {
            string workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
            var asm=Assembly.LoadFile(Path.Combine(workspace,"build/adaptive-ik/PlayerModelReplacer.dll"));
            var bodyType=asm.GetType("MikuPlayerReplacer.PmxRigidBody");var jointType=asm.GetType("MikuPlayerReplacer.PmxJoint");
            var definitionType=asm.GetType("MikuPlayerReplacer.MmdHairDefinition");var collisionType=asm.GetType("MikuPlayerReplacer.AuthoredHairCollision");
            var root=new GameObject("moving wall test");
            var wall=new GameObject("torso").transform;wall.SetParent(root.transform,false);
            var hair=new GameObject("secondary").transform;hair.SetParent(root.transform,false);
            Array bodies=Array.CreateInstance(bodyType,2);
            for(int i=0;i<2;i++)
            {
                var body=Activator.CreateInstance(bodyType);Set(body,"Bone",i);Set(body,"Mode",i);Set(body,"Group",i);Set(body,"NonCollisionMask",0);
                Set(body,"Shape",i==0?1:0);Set(body,"Size",i==0?new Vector3(1,5,5):Vector3.one*.1f);Set(body,"Position",Vector3.zero);Set(body,"Rotation",Vector3.zero);
                Set(body,"Friction",.5f);bodies.SetValue(body,i);
            }
            var definition=Activator.CreateInstance(definitionType,new object[]{bodies,Array.CreateInstance(jointType,0),new[]{0,1},new[]{false,true},new[]{false,false}});
            var collision=Activator.CreateInstance(collisionType,new object[]{definition,new[]{wall,hair},root.transform});
            var resolve=collisionType.GetMethod("Resolve");var filter=collisionType.GetMethod("FilterContactVelocity");var refresh=collisionType.GetMethod("Refresh");
            Vector3 origin=new Vector3(.2f,0,-.15f),point=new Vector3(.07f,0,.15f);float length=Vector3.Distance(origin,point);
            point=(Vector3)resolve.Invoke(collision,new object[]{hair,origin,point,length,Vector3.forward});
            Vector3 separating=(Vector3)filter.Invoke(collision,new object[]{hair,new Vector3(.003f,0,.01f),new Vector3(-.02f,0,.01f)});
            if(Mathf.Abs(separating.x-.003f)>.000001f||separating.z<-.000001f||separating.z>.01f)throw new Exception("Friction alters separating normal motion");
            Debug.Log("CONTACT_TANGENTIAL_FRICTION_PASS");
            wall.position+=Vector3.right*.002f;refresh.Invoke(collision,null);
            point=(Vector3)resolve.Invoke(collision,new object[]{hair,origin,point,length,Vector3.forward});
            Vector3 carried=(Vector3)filter.Invoke(collision,new object[]{hair,Vector3.zero,Vector3.zero});
            if(carried.x<.0019f)throw new Exception("Moving collider pushes positions but leaves contact velocity behind: "+carried.ToString("F6"));
            Debug.Log("MOVING_BODY_CONTACT_CARRY_PASS displacement="+carried.ToString("F6"));
            Vector3 transported=(Vector3)collisionType.GetMethod("FilterContactRelativeVelocity").Invoke(collision,new object[]{hair,Vector3.zero,Vector3.zero,false});
            if(transported.sqrMagnitude>1e-10f)throw new Exception("Cinematic root transport receives body motion twice");
            Debug.Log("CONTACT_ROOT_TRANSPORT_NO_DOUBLE_CARRY_PASS");
            // Retreat must not glue a resting strand to the body.
            wall.position-=Vector3.right*.004f;refresh.Invoke(collision,null);
            resolve.Invoke(collision,new object[]{hair,origin,point,length,Vector3.forward});
            Vector3 released=(Vector3)filter.Invoke(collision,new object[]{hair,Vector3.zero,Vector3.zero});
            if(released.sqrMagnitude>1e-10f)throw new Exception("Retreating body pulls hair after contact release");
            Debug.Log("MOVING_BODY_CONTACT_RELEASE_PASS");
            // Continuous multi-segment sliding, with animated torso motion and
            // history updates rather than repeatedly resolving one static point.
            wall.position=Vector3.zero;refresh.Invoke(collision,null);
            var slidingBones=new Transform[8];
            for(int i=0;i<slidingBones.Length;i++){slidingBones[i]=new GameObject("sliding strand "+i).transform;slidingBones[i].SetParent(root.transform,false);}
            var points=new Vector3[9];var velocity=new Vector3[9];var before=new Vector3[9];
            Vector3 chainRoot=new Vector3(.04f,.55f,0);
            for(int i=0;i<points.Length;i++)points[i]=chainRoot+Vector3.down*(i*.1f);
            float largestSettledStep=0f;int contactFrames=0;
            for(int frame=0;frame<1200;frame++)
            {
                wall.position=new Vector3(Mathf.Sin(frame*.025f)*.02f,Mathf.Sin(frame*.019f)*.01f,Mathf.Sin(frame*.013f)*.015f);
                refresh.Invoke(collision,null);points.CopyTo(before,0);points[0]=chainRoot+new Vector3(Mathf.Sin(frame*.017f)*.015f,0,Mathf.Sin(frame*.021f)*.025f);
                for(int i=1;i<points.Length;i++)
                {
                    velocity[i]=velocity[i]*.94f+Vector3.down*(9.81f/3600f);
                    Vector3 predicted=points[i]+velocity[i];
                    predicted=points[i-1]+(predicted-points[i-1]).normalized*.1f;
                    Vector3 accepted=(Vector3)resolve.Invoke(collision,new object[]{slidingBones[i-1],points[i-1],predicted,.1f,Vector3.back});
                    if(Vector3.Distance(accepted,predicted)>.00001f)contactFrames++;
                    velocity[i]=(Vector3)filter.Invoke(collision,new object[]{slidingBones[i-1],velocity[i],velocity[i]});
                    velocity[i]=Vector3.ProjectOnPlane(velocity[i],(accepted-points[i-1]).normalized);
                    points[i]=accepted;
                    if(frame>600)largestSettledStep=Mathf.Max(largestSettledStep,Vector3.Distance(before[i],accepted));
                    if(float.IsNaN(accepted.x)||Mathf.Abs(Vector3.Distance(points[i-1],accepted)-.1f)>.00001f)throw new Exception("Sliding chain loses fixed length");
                }
            }
            if(contactFrames<100)throw new Exception("Sliding test did not exercise persistent contact");
            if(largestSettledStep<.00001f)throw new Exception("Sliding test settled into an unmoving configuration");
            if(largestSettledStep>.02f)throw new Exception("Contact still snaps along a moving torso: "+largestSettledStep);
            Debug.Log("CHAIN_SLIDING_CONTACT_PASS frames=1200 contacts="+contactFrames+" settledStep="+largestSettledStep);
            var fastResolve=(Func<Transform,Vector3,Vector3,float,Vector3,Vector3>)Delegate.CreateDelegate(typeof(Func<Transform,Vector3,Vector3,float,Vector3,Vector3>),collision,resolve);
            for(int i=0;i<1000;i++)fastResolve(hair,origin,point,length,Vector3.forward);
            int gcBefore=GC.CollectionCount(0);var timer=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<20000;i++)fastResolve(hair,origin,point,length,Vector3.forward);
            timer.Stop();int collections=GC.CollectionCount(0)-gcBefore;
            if(collections!=0)throw new Exception("Collision hot path allocates garbage");
            Debug.Log("CONTACT_CPU_PROBE calls=20000 msPerCall="+(timer.Elapsed.TotalMilliseconds/20000d).ToString("F6")+" gen0Collections="+collections);
            UnityEngine.Object.DestroyImmediate(root);
            Debug.Log("HAIR_CONTACT_MOTION_ALL_PASS");ValidateAuthoredHairCollision.Run();
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    static void Set(object target,string name,object value){target.GetType().GetField(name).SetValue(target,value);}
}
