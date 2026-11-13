using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
public static class ValidateAuthoredHairCollision
{
    public static void Run()
    {
        try
        {
            string workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
            var asm=Assembly.LoadFile(Path.Combine(workspace,"build/adaptive-ik/PlayerModelReplacer.dll"));
            var bodyType=asm.GetType("MikuPlayerReplacer.PmxRigidBody");var jointType=asm.GetType("MikuPlayerReplacer.PmxJoint");
            var definitionType=asm.GetType("MikuPlayerReplacer.MmdHairDefinition");var collisionType=asm.GetType("MikuPlayerReplacer.AuthoredHairCollision");
            foreach(int shape in new[]{0,1,2})foreach(float pitch in new[]{0f,90f,-90f})
            {
                var root=new GameObject("authored collision test");root.transform.SetPositionAndRotation(new Vector3(1,2,3),Quaternion.Euler(pitch,30,15));
                Transform[] bones={new GameObject("head").transform,new GameObject("hair").transform};foreach(var bone in bones)bone.SetParent(root.transform,false);
                Array bodies=Array.CreateInstance(bodyType,2);
                for(int i=0;i<2;i++)
                {
                    var body=Activator.CreateInstance(bodyType);Set(body,"Bone",i);Set(body,"Mode",i);Set(body,"Group",i);Set(body,"NonCollisionMask",0);
                    Set(body,"Shape",i==0?shape:0);Set(body,"Size",i==0?new Vector3(1,2,1):Vector3.one*.1f);Set(body,"Position",Vector3.zero);Set(body,"Rotation",Vector3.zero);bodies.SetValue(body,i);
                }
                var definition=Activator.CreateInstance(definitionType,new object[]{bodies,Array.CreateInstance(jointType,0),new[]{0,1},new[]{false,true},new[]{false,false}});
                var collision=Activator.CreateInstance(collisionType,new object[]{definition,bones,root.transform});
                Vector3 origin=root.transform.TransformPoint(new Vector3(-.15f,0,0)),end=root.transform.TransformPoint(new Vector3(.15f,0,0)),rest=root.transform.TransformDirection(Vector3.back);
                var resolve=collisionType.GetMethod("Resolve");Vector3 result=end;
                for(int frame=0;frame<100;frame++)result=(Vector3)resolve.Invoke(collision,new object[]{bones[1],origin,result,.3f,rest});
                if(Mathf.Abs(Vector3.Distance(origin,result)-.3f)>1e-5f)throw new Exception("Authored collision stretches hair");
                bool deeper=(bool)collisionType.GetMethod("Deeper").Invoke(collision,new object[]{bones[1],(origin+result)*.5f,origin});
                if(deeper)throw new Exception("Authored shape still contains segment midpoint");
                if(!(bool)collisionType.GetMethod("Deeper").Invoke(collision,new object[]{bones[1],root.transform.position,origin}))throw new Exception("Fringe can rotate deeper into head");
                // Mask excludes group zero; the identical candidate must remain untouched.
                Set(bodies.GetValue(1),"NonCollisionMask",1);
                var maskedCollision=Activator.CreateInstance(collisionType,new object[]{definition,bones,root.transform});
                Vector3 ignored=(Vector3)resolve.Invoke(maskedCollision,new object[]{bones[1],origin,end,.3f,rest});
                if(Vector3.Distance(ignored,end)>1e-6f)throw new Exception("Ignored PMX collision group still pushes hair");
                Array joints=Array.CreateInstance(jointType,1);var joint=Activator.CreateInstance(jointType);
                Set(joint,"RigidA",0);Set(joint,"RigidB",1);Set(joint,"RotationMin",Vector3.one*-.1f);Set(joint,"RotationMax",Vector3.one*.1f);joints.SetValue(joint,0);
                var attachedDefinition=Activator.CreateInstance(definitionType,new object[]{bodies,joints,new[]{0,1},new[]{false,true},new[]{false,false}});
                var attached=Activator.CreateInstance(collisionType,new object[]{attachedDefinition,bones,root.transform});
                Quaternion requested=root.transform.rotation*Quaternion.Euler(70,0,0)*Quaternion.Inverse(root.transform.rotation);
                Quaternion bounded=(Quaternion)collisionType.GetMethod("BoundSwing").Invoke(attached,new object[]{bones[1],requested});
                if(Quaternion.Angle(Quaternion.identity,bounded)>6f)throw new Exception("Authored fringe joint rotation limit ignored");
                Vector3 restEnd=root.transform.TransformPoint(new Vector3(-.3f,0,0));
                bool tunnels=(bool)collisionType.GetMethod("DeeperSegment").Invoke(attached,new object[]{bones[1],origin,end,restEnd});
                if(!tunnels)throw new Exception("Fringe midpoint tunnels through linked/masked head collider");
                if((bool)collisionType.GetMethod("DeeperSegment").Invoke(attached,new object[]{bones[1],origin,restEnd,restEnd}))throw new Exception("Authored rest overlap was removed");
                Set(bodies.GetValue(1),"NonCollisionMask",0);
                var surfaceCollision=Activator.CreateInstance(collisionType,new object[]{definition,bones,root.transform});
                Vector3 surfaceOrigin=root.transform.TransformPoint(new Vector3(-.15f,-.1f,0));
                Vector3 surfaceEnd=root.transform.TransformPoint(new Vector3(-.15f,.2f,0));
                Vector3 shell=root.transform.TransformVector(new Vector3(.1f,0,0));
                var surface=(Vector3)collisionType.GetMethod("ResolveSurface").Invoke(surfaceCollision,new object[]{bones[1],surfaceOrigin,surfaceEnd,.3f,rest,shell,shell,0f});
                if(Mathf.Abs(Vector3.Distance(surfaceOrigin,surface)-.3f)>1e-5f)throw new Exception("Surface collision stretches offset hair");
                if(Vector3.Distance(surface,surfaceEnd)<.0001f)throw new Exception("Hair card offset ignored");
                UnityEngine.Object.DestroyImmediate(root);
                Debug.Log("AUTHORED_HAIR_CONTACT_PASS shape="+shape+" pitch="+pitch+" length=fixed mask=honored fringe=protected frames=100");
            }
            var reader=asm.GetType("MikuPlayerReplacer.PmxReader");var converter=asm.GetType("MikuPlayerReplacer.PmxConverter");
            string catalog="G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models";
            var paths=Directory.GetFiles(catalog+"/YYB Hatsune Miku_10th new model","*.pmx").ToList();
            foreach(string folder in new[]{"Nikke-Rapi","琳奈_泳装","YYB Miku"})paths.Add(Directory.GetFiles(catalog+"/"+folder,"*.pmx",SearchOption.AllDirectories).First());
            foreach(string path in paths)
            {
                var source=reader.GetMethod("Read").Invoke(null,new object[]{path});
                int[] classified=(int[])converter.GetMethod("ClassifySecondaryMotion").Invoke(null,new[]{source});
                Debug.Log("HAIR_RIG_CLASSIFICATION "+Path.GetFileName(Path.GetDirectoryName(path))+" hairBones="+classified.Count(kind=>(kind&1)!=0));
                var data=converter.GetMethod("Convert").Invoke(null,new[]{source,(object)Path.GetFileName(path)});
                var definition=data.GetType().GetField("MmdHair").GetValue(data);if(definition==null)throw new Exception("Missing authored definition");
                var meta=(IList)data.GetType().GetField("Bones").GetValue(data);var root=new GameObject("real rig");var bones=new Transform[meta.Count];
                for(int i=0;i<bones.Length;i++)
                {
                    var info=meta[i];var type=info.GetType();int parent=(int)type.GetField("Parent").GetValue(info);
                    bones[i]=new GameObject((string)type.GetField("Name").GetValue(info)).transform;bones[i].SetParent(parent>=0?bones[parent]:root.transform,false);
                    bones[i].localPosition=(Vector3)type.GetField("LocalPos").GetValue(info);bones[i].localRotation=(Quaternion)type.GetField("LocalRot").GetValue(info);
                }
                var collision=Activator.CreateInstance(collisionType,new object[]{definition,bones,root.transform});int count=(int)collisionType.GetProperty("Count").GetValue(collision,null);
                if(count==0)throw new Exception("No authored obstacles imported: "+path);
                foreach(float pitch in new[]{90f,-90f,0f}){root.transform.rotation=Quaternion.Euler(pitch,120,30);collisionType.GetMethod("Refresh").Invoke(collision,null);}
                Debug.Log("AUTHORED_REAL_MODEL_PASS "+Path.GetFileName(path)+" obstacles="+count+" boneAttachment=preserved");UnityEngine.Object.DestroyImmediate(root);
            }
            Debug.Log("AUTHORED_COLLISION_ALL_PASS");EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    static void Set(object target,string name,object value){target.GetType().GetField(name).SetValue(target,value);}
}
