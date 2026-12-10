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
                Vector3 unchanged=(Vector3)collisionType.GetMethod("ResolveRestSurface").Invoke(collision,new object[]{bones[1],origin,end,.3f,origin,end,Vector3.zero,Vector3.zero,0f});
                if(Vector3.Distance(unchanged,end)>1e-5f)throw new Exception("Authored resting overlap injects a collision impulse");
                var cachedRest=Activator.CreateInstance(collisionType,new object[]{definition,bones,root.transform});
                Vector3 clearEnd=origin+root.transform.TransformDirection(Vector3.up)*.3f;
                collisionType.GetMethod("CaptureRestSurface").Invoke(cachedRest,new object[]{bones[1],origin,clearEnd,Vector3.zero,Vector3.zero,0f});
                Vector3 protectedEnd=(Vector3)collisionType.GetMethod("ResolveRestSurface").Invoke(cachedRest,new object[]{bones[1],origin,end,.3f,origin,end,Vector3.zero,Vector3.zero,0f});
                if(Vector3.Distance(protectedEnd,end)<.001f)throw new Exception("Animated head pose replaced the bind contact tolerance");


                bool deeper=(bool)collisionType.GetMethod("Deeper").Invoke(collision,new object[]{bones[1],(origin+result)*.5f,origin});
                if(deeper)throw new Exception("Authored shape still contains segment midpoint");
                if(!(bool)collisionType.GetMethod("Deeper").Invoke(collision,new object[]{bones[1],root.transform.position,origin}))throw new Exception("Fringe can rotate deeper into head");
                Vector3 sweep=(Vector3)collisionType.GetMethod("SafeDisplacement").Invoke(collision,new object[]{bones[1],origin,end-origin});
                if(root.transform.InverseTransformPoint(origin+sweep).x>-.07f)throw new Exception("Safe displacement tunneled through convex body with both endpoints outside");
                Vector3 tangent=root.transform.TransformVector(Vector3.up*.03f);Vector3 slid=(Vector3)collisionType.GetMethod("SafeDisplacement").Invoke(collision,new object[]{bones[1],origin,tangent});if(Vector3.Distance(slid,tangent)>1e-6f)throw new Exception("Tangential contact was incorrectly blocked");
                Debug.Log("AUTHORED_SWEPT_CONTACT_PASS shape="+shape+" pitch="+pitch);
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
                bool filteredContact=false;
                foreach(Vector3 direction in new[]{Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back})
                {
                    Vector3 velocity=root.transform.TransformDirection(direction);
                    var filtered=(Vector3)collisionType.GetMethod("FilterVelocity").Invoke(surfaceCollision,new object[]{bones[1],velocity});
                    if(filtered.sqrMagnitude>velocity.sqrMagnitude+1e-5f)throw new Exception("Contact filter adds energy");
                    if(filtered.sqrMagnitude<velocity.sqrMagnitude-.001f)filteredContact=true;
                }
                if(!filteredContact)throw new Exception("Inward contact velocity retained");
                collisionType.GetMethod("Refresh").Invoke(surfaceCollision,null);collisionType.GetMethod("Refresh").Invoke(surfaceCollision,null);
                Vector3 released=root.transform.TransformDirection(Vector3.right);
                if(Vector3.Distance(released,(Vector3)collisionType.GetMethod("FilterVelocity").Invoke(surfaceCollision,new object[]{bones[1],released}))>1e-5f)
                    throw new Exception("Released contact still filters hair velocity");
                // Repeated gravity contact against a slightly moving body,
                // including release/history updates, must settle without snapping.
                var movingCollision=Activator.CreateInstance(collisionType,new object[]{definition,bones,root.transform});
                Vector3 fixedRoot=root.transform.TransformPoint(new Vector3(-.04f,.2f,0));
                Vector3 movingPoint=fixedRoot+root.transform.TransformDirection(Vector3.down)*.3f,velocityState=Vector3.zero;
                float peakSettledStep=0f;
                for(int frame=0;frame<900;frame++)
                {
                    bones[0].localPosition=new Vector3(Mathf.Sin(frame*.07f)*.0002f,0,0);
                    collisionType.GetMethod("Refresh").Invoke(movingCollision,null);
                    velocityState=velocityState*Mathf.Exp(-6f/60f)+root.transform.TransformDirection(Vector3.down)*(9.81f/60f);
                    Vector3 predicted=fixedRoot+(movingPoint+velocityState/60f-fixedRoot).normalized*.3f;
                    Vector3 accepted=(Vector3)resolve.Invoke(movingCollision,new object[]{bones[1],fixedRoot,predicted,.3f,rest});
                    velocityState=(Vector3)collisionType.GetMethod("FilterVelocity").Invoke(movingCollision,new object[]{bones[1],velocityState});
                    velocityState=Vector3.ProjectOnPlane(velocityState,(accepted-fixedRoot).normalized);
                    if(frame>=780)peakSettledStep=Mathf.Max(peakSettledStep,Vector3.Distance(movingPoint,accepted));
                    if(float.IsNaN(accepted.x)||Mathf.Abs(Vector3.Distance(fixedRoot,accepted)-.3f)>1e-5f)throw new Exception("Moving collision broke the strand");
                    movingPoint=accepted;
                }
                if(peakSettledStep>.005f)throw new Exception("Repeated contact chatters: "+peakSettledStep);
                Debug.Log("HAIR_MOVING_CONTACT_PASS shape="+shape+" pitch="+pitch+" frames=900 gravity=9.81 settledStep="+peakSettledStep);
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
            // A lower card has a gap, but starts beside the upper strand. Its
            // anchor must remain the high root, rather than averaging downward.
            for(int i=40;i<80;i++)seamVertices[i]+=new Vector3(0,-.04f,0);
            var islandPlan=seamGeometry.GetMethod("Build").Invoke(null,new object[]{seamMesh,Enumerable.Repeat(true,80).ToArray(),new Vector3(0,1.4f,0)});
            var islandRoots=(Vector3[])islandPlan.GetType().GetField("Roots").GetValue(islandPlan);
            if(islandRoots.Length!=1||islandRoots[0].y<1.15f)throw new Exception("Lower hair island anchored to head or moved the root");
            for(int i=40;i<80;i++)seamVertices[i]+=new Vector3(.5f,0,0);
            var separatePlan=seamGeometry.GetMethod("Build").Invoke(null,new object[]{seamMesh,Enumerable.Repeat(true,80).ToArray(),new Vector3(0,1.4f,0)});
            if(((Vector3[])separatePlan.GetType().GetField("Roots").GetValue(separatePlan)).Length!=2)throw new Exception("Unrelated strand incorrectly merged");
            Debug.Log("HAIR_LOWER_ISLAND_PASS nearby=attached distant=separate root=preserved");
            var reader=asm.GetType("MikuPlayerReplacer.PmxReader");var converter=asm.GetType("MikuPlayerReplacer.PmxConverter");
            string catalog="G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models";
            var paths=Directory.GetFiles(Directory.GetDirectories(catalog,"YYB Hatsune Miku_10th new model",SearchOption.AllDirectories).First(),"*.pmx").ToList();
            foreach(string folder in new[]{"Nikke-Rapi","琳奈_泳装","YYB Miku","拟花夜蛉ver1.2"})paths.Add(Directory.GetFiles(Directory.GetDirectories(catalog,folder,SearchOption.AllDirectories).First(),"*.pmx",SearchOption.AllDirectories).First());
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
                var geometryCheck=asm.GetType("MikuPlayerReplacer.LongHairGeometry");int fallbackVertices=0;
                foreach(var mesh in (IList)data.GetType().GetField("Meshes").GetValue(data))
                {
                    if((int)mesh.GetType().GetField("Role").GetValue(mesh)!=1)continue;
                    var mask=(bool[])geometryCheck.GetMethod("HairMask").Invoke(null,new object[]{data,mesh,null});
                    Transform head=bones.FirstOrDefault(bone=>bone.name=="head_rig");
                    var fallbackPlan=geometryCheck.GetMethod("Build").Invoke(null,new object[]{mesh,mask,head.position});
                    fallbackVertices+=(int)fallbackPlan.GetType().GetField("VertexCount").GetValue(fallbackPlan);
                }
                if((Path.GetFileName(Path.GetDirectoryName(path))=="YYB Miku"||Path.GetFileName(path).Contains("拟花"))&&fallbackVertices<1000)throw new Exception("Unsupported long hair has no actual fallback geometry");
                Debug.Log("ACTUAL_HAIR_FALLBACK_PASS "+Path.GetFileName(path)+" vertices="+fallbackVertices);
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
                        if((Path.GetFileName(path).Contains("拟花")||Path.GetFileName(Path.GetDirectoryName(path))=="YYB Miku") && roots.Length!=2)
                            throw new Exception("Reported twintail islands still have separate root chains: "+roots.Length);
                        Debug.Log("GEOMETRIC_HAIR_ROUTE "+Path.GetFileName(path)+" inferredBones="+inferred+" explicitLong="+explicitLong+" bundles="+roots.Length+" vertices="+vertices);
                        if(Path.GetFileName(path)=="model.pmx"||Path.GetFileName(path).Contains("拟花"))
                        {
                            int[] groups=(int[])plan.GetType().GetField("VertexGroup").GetValue(plan);Vector3[] positions=(Vector3[])mesh.GetType().GetField("Vertices").GetValue(mesh);
                            for(int group=0;group<roots.Length;group++)
                            {
                                int size=0;Bounds bounds=new Bounds(roots[group],Vector3.zero);
                                for(int v=0;v<groups.Length;v++)if(groups[v]==group){bounds.Encapsulate(positions[v]);size++;}
                                Debug.Log("HAIR_BUNDLE_ATTACHMENT group="+group+" root="+roots[group]+" size="+size+" bounds="+bounds);
                            }
                        }
                    }
                    if((Path.GetFileName(path).Contains("拟花")||Path.GetFileName(Path.GetDirectoryName(path))=="YYB Miku")&&!checkedLong)
                        throw new Exception("Reported model has no usable long-hair fallback");
                }
                var collision=Activator.CreateInstance(collisionType,new object[]{definition,bones,root.transform});int count=(int)collisionType.GetProperty("Count").GetValue(collision,null);
                if(count==0)throw new Exception("No authored obstacles imported: "+path);
                foreach(float pitch in new[]{90f,-90f,0f}){root.transform.rotation=Quaternion.Euler(pitch,120,30);collisionType.GetMethod("Refresh").Invoke(collision,null);}
                if(Path.GetDirectoryName(path).Contains("Rapi"))
                {
                    var attach=collisionType.GetField("attachments",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(collision) as IDictionary;
                    int fringeCount=0,sideCount=0;
                    foreach(DictionaryEntry pair in attach)
                    {
                        Transform bone=(Transform)pair.Key;
                        if(!bone.name.Contains("劉海")&&!bone.name.Contains("側長髮"))continue;
                        if(bone.name.Contains("劉海"))fringeCount++;else sideCount++;
                        var entry=pair.Value;var t=entry.GetType();var anchor=(Transform)t.GetField("Anchor").GetValue(entry);
                        Quaternion local=(Quaternion)t.GetField("RestRelative").GetValue(entry);
                        foreach(float pitch in new[]{-85f,0f,85f})
                        {
                            root.transform.rotation=Quaternion.Euler(pitch,115,20);collisionType.GetMethod("Refresh").Invoke(collision,null);
                            Quaternion reference=anchor.rotation*local;
                            Quaternion candidate=Quaternion.Euler(110,70,-90)*reference;
                            Quaternion accepted=(Quaternion)collisionType.GetMethod("ConstrainPose").Invoke(collision,new object[]{bone,candidate,Vector3.down,.04f});
                            Quaternion bounded=(Quaternion)collisionType.GetMethod("BoundSwing").Invoke(collision,new object[]{bone,accepted*Quaternion.Inverse(reference)});
                            if(Quaternion.Angle(accepted,bounded*reference)>.1f)throw new Exception("Rapi child joint violates authored limits: "+bone.name);
                        }
                    }
                    if(fringeCount<4||sideCount<10)throw new Exception("Rapi fringe or dynamic side-hair limits missing: "+fringeCount+"/"+sideCount);
                    var sourceKinds=classified;
                    var rapiBones=(IList)source.GetType().GetField("Bones").GetValue(source);
                    for(int k=0;k<rapiBones.Count;k++)
                        if(((string)rapiBones[k].GetType().GetField("Name").GetValue(rapiBones[k])).Contains("劉海")&&(sourceKinds[k]&1)==0)throw new Exception("Traditional fringe still not hair");
                    Debug.Log("RAPI_AUTHORED_LIMIT_PASS fringe="+fringeCount+" sideHair="+sideCount+" pitches=-85,0,85");
                }
                // The secondary classifier must not change when all user-facing
                // names are removed. Keep only primary humanoid retarget aliases.
                var renameBones=(IList)source.GetType().GetField("Bones").GetValue(source);
                var mapBone=converter.GetMethod("MapBone",BindingFlags.NonPublic|BindingFlags.Static,null,new[]{typeof(string)},null);
                for(int k=0;k<renameBones.Count;k++)
                {
                    var bone=renameBones[k];string name=(string)bone.GetType().GetField("Name").GetValue(bone),english=(string)bone.GetType().GetField("EnglishName").GetValue(bone);
                    if(mapBone.Invoke(null,new object[]{name})!=null||mapBone.Invoke(null,new object[]{english})!=null)continue;
                    Set(bone,"Name","secondary_"+k);Set(bone,"EnglishName","secondary_"+k);
                }
                foreach(string field in new[]{"Materials","RigidBodies"})
                    foreach(var entry in (IList)source.GetType().GetField(field).GetValue(source)){Set(entry,"Name","anonymous");Set(entry,"EnglishName","anonymous");}
                int[] anonymous=(int[])converter.GetMethod("ClassifySecondaryMotion").Invoke(null,new[]{source});
                if(!anonymous.SequenceEqual(classified))throw new Exception("PMX classification still depends on secondary names: "+path);
                Debug.Log("PMX_ANONYMOUS_STRUCTURE_PASS "+Path.GetFileName(path));
                Debug.Log("MODEL_EYE_ANCHOR "+Path.GetFileName(path)+" found="+data.GetType().GetField("HasEyeAnchor").GetValue(data)+" position="+data.GetType().GetField("EyePosition").GetValue(data));
                Debug.Log("AUTHORED_REAL_MODEL_PASS "+Path.GetFileName(path)+" obstacles="+count+" boneAttachment=preserved");UnityEngine.Object.DestroyImmediate(root);
            }
            Debug.Log("AUTHORED_COLLISION_ALL_PASS");EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    static void Set(object target,string name,object value){target.GetType().GetField(name).SetValue(target,value);}
}
