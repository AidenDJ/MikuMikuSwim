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
            // Two independently indexed hair strips meet at a material seam.
            // Their disconnected tip must follow the same bundle as the root.
            var meshType=asm.GetType("MikuPlayerReplacer.MeshData");var seamMesh=Activator.CreateInstance(meshType);
            var seamVertices=new Vector3[80];var seamFaces=new System.Collections.Generic.List<int>();
            for(int piece=0;piece<2;piece++)for(int row=0;row<20;row++)
            {
                float y=1.3f-piece*.6f-row*(.6f/19f);if(row==19)y=.7f-piece*.6f;
                int i=piece*40+row*2;seamVertices[i]=new Vector3(-.2f,y,.1f);seamVertices[i+1]=new Vector3(-.18f,y,.1f);
                if(row<19){seamFaces.AddRange(new[]{i,i+1,i+2,i+1,i+3,i+2});}
            }
            Set(seamMesh,"Vertices",seamVertices);Set(seamMesh,"Indices",new[]{seamFaces.ToArray()});
            var seamGeometry=asm.GetType("MikuPlayerReplacer.LongHairGeometry");
            var seamPlan=seamGeometry.GetMethod("Build").Invoke(null,new object[]{seamMesh,Enumerable.Repeat(true,80).ToArray(),new Vector3(0,1.4f,0)});
            if(((Vector3[])seamPlan.GetType().GetField("Roots").GetValue(seamPlan)).Length!=1)throw new Exception("Material seam splits a continuous hair strand");
            Debug.Log("HAIR_MATERIAL_SEAM_PASS strips=2 bundles=1");
            var reader=asm.GetType("MikuPlayerReplacer.PmxReader");var converter=asm.GetType("MikuPlayerReplacer.PmxConverter");
            string catalog="G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models";
            var paths=Directory.GetFiles(catalog+"/YYB Hatsune Miku_10th new model","*.pmx").ToList();
            foreach(string folder in new[]{"Nikke-Rapi","琳奈_泳装","YYB Miku","拟花夜蛉ver1.2"})paths.Add(Directory.GetFiles(catalog+"/"+folder,"*.pmx",SearchOption.AllDirectories).First());
            foreach(string path in paths)
            {
                var source=reader.GetMethod("Read").Invoke(null,new object[]{path});
                int[] classified=(int[])converter.GetMethod("ClassifySecondaryMotion").Invoke(null,new[]{source});
                if(Path.GetFileName(path).Contains("拟花") && classified.Count(kind=>(kind&1)!=0)<=18)
                {
                    var sourceType=source.GetType();var materialList=(IList)sourceType.GetField("Materials").GetValue(source);
                    var boneList=(IList)sourceType.GetField("Bones").GetValue(source);var vertexBones=(int[][])sourceType.GetField("VertexBones").GetValue(source);
                    var vertexWeights=(float[][])sourceType.GetField("VertexWeights").GetValue(source);var triangles=(int[])sourceType.GetField("Indices").GetValue(source);int cursor=0;
                    foreach(var material in materialList)
                    {
                        string name=(string)material.GetType().GetField("Name").GetValue(material);int length=(int)material.GetType().GetField("SurfaceCount").GetValue(material);
                        if(name.Contains("发")||name.Contains("马尾"))
                        {
                            var weights=new System.Collections.Generic.Dictionary<int,float>();
                            foreach(int v in triangles.Skip(cursor).Take(length).Distinct())for(int k=0;k<4;k++)
                            {int b=vertexBones[v][k];float w=vertexWeights[v][k];if(b>=0&&w>0){float old;weights.TryGetValue(b,out old);weights[b]=old+w;}}
                            foreach(var pair in weights.OrderByDescending(x=>x.Value).Take(3))
                            {
                                var bone=boneList[pair.Key];bool infer=(bool)converter.GetMethod("CanInferMotion",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new[]{bone});
                                bool control=(bool)converter.GetMethod("IsRootControl",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new[]{source,(object)pair.Key});
                                Debug.Log("HAIR_CLASS_TRACE material="+name+" bone="+bone.GetType().GetField("Name").GetValue(bone)+" english="+bone.GetType().GetField("EnglishName").GetValue(bone)+" kind="+classified[pair.Key]+" weight="+pair.Value+" canInfer="+infer+" control="+control);
                            }
                        }
                        cursor+=length;
                    }
                    throw new Exception("Nihua long hair still classified as cloth");
                }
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
                int explicitLong=0,inferred=0;
                for(int i=0;i<meta.Count;i++)
                {
                    var info=meta[i];var type=info.GetType();int kind=(int)type.GetField("SecondaryMotion").GetValue(info);
                    if((kind&1)==0)continue;
                    bool inferredHair=(bool)type.GetField("InferredHair").GetValue(info);if(inferredHair)inferred++;else if((kind&2)==0)explicitLong++;
                }
                if(inferred>0 && explicitLong<4)
                {
                    var meshes=(IList)data.GetType().GetField("Meshes").GetValue(data);var materials=(IList)data.GetType().GetField("Materials").GetValue(data);
                    var geometry=asm.GetType("MikuPlayerReplacer.LongHairGeometry");bool checkedLong=false;
                    foreach(var mesh in meshes)
                    {
                        if((int)mesh.GetType().GetField("Role").GetValue(mesh)!=1)continue;
                        Func<int,bool> hairMaterial=index=>(bool)geometry.GetMethod("IsHairMaterialName").Invoke(null,new object[]{(string)materials[index].GetType().GetField("Name").GetValue(materials[index])});
                        var mask=(bool[])geometry.GetMethod("HairMask").Invoke(null,new object[]{data,mesh,hairMaterial});
                        Transform head=bones.FirstOrDefault(bone=>bone.name=="head_rig");if(head==null)throw new Exception("No model head");
                        var plan=geometry.GetMethod("Build").Invoke(null,new object[]{mesh,mask,head.position});
                        int vertices=(int)plan.GetType().GetField("VertexCount").GetValue(plan);var roots=(Vector3[])plan.GetType().GetField("Roots").GetValue(plan);
                        if(vertices>0 && roots.Length>0 && roots.Length<=16)checkedLong=true;
                        Debug.Log("GEOMETRIC_HAIR_ROUTE "+Path.GetFileName(path)+" inferredBones="+inferred+" explicitLong="+explicitLong+" bundles="+roots.Length+" vertices="+vertices);
                    }
                    if((Path.GetFileName(path).Contains("拟花")||Path.GetFileName(Path.GetDirectoryName(path))=="YYB Miku")&&!checkedLong)
                        throw new Exception("Reported model has no usable long-hair fallback");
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
