using System;using System.IO;using System.Linq;using System.Collections;using System.Collections.Generic;using System.Reflection;using System.Runtime.Serialization;using UnityEngine;using UnityEditor;using System.Text.RegularExpressions;
public static partial class ValidateHairRuntimeMotion
{
 static readonly Dictionary<Mesh,BoneWeight[]> OriginalWeights=new Dictionary<Mesh,BoneWeight[]>();
 static readonly List<string> StressFailures=new List<string>();
 static object NativePrototype; static Assembly asm;static Type T(string n){return asm.GetType("MikuPlayerReplacer."+n,true);}static object Get(object x,string n){return x.GetType().GetField(n,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance).GetValue(x);}static void Set(object x,string n,object v){x.GetType().GetField(n,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance).SetValue(x,v);}static object Call(object x,string n,params object[] args){return x.GetType().GetMethod(n,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance).Invoke(x,args);}
 static void ValidateMirrorResponse(object native,string model){var entries=((IEnumerable)Get(native,"output")).Cast<object>().ToArray();int pairs=0;float worst=0;foreach(var body in entries){var source=Get(body,"Source");var position=(Vector3)Get(source,"Position");if(position.x<.05f)continue;var mirror=new Vector3(-position.x,position.y,position.z);var other=entries.FirstOrDefault(b=>Vector3.Distance((Vector3)Get(Get(b,"Source"),"Position"),mirror)<.001f&&Mathf.Abs((float)Get(Get(b,"Source"),"Mass")-(float)Get(source,"Mass"))<.0001f);if(other==null)continue;pairs++;foreach(string key in new[]{"ChainLength","MotionCoupling","DampingRatio"}){float a=(float)Get(body,key),b=(float)Get(other,key),error=Mathf.Abs(a-b)/Mathf.Max(.001f,Mathf.Max(a,b));worst=Mathf.Max(worst,error);if(error>.02f)throw new Exception("Mirrored authored hair has inconsistent response: "+model+" "+Get(source,"Name")+" "+key+" "+a+" vs "+b);}}if(pairs==0)throw new Exception("Mirror fixture found no comparable author bodies");Debug.Log("MIRRORED_HAIR_RESPONSE_PASS model="+model+" pairs="+pairs+" maxRelativeError="+worst);}
 static void HeadTurnResponse(Transform model,Transform head,string name){var output=((IEnumerable)Get(NativePrototype,"output")).Cast<object>().Where(b=>(float)Get(b,"ChainLength")>.35f).ToArray();if(output.Length==0)return;Quaternion rotation=head.localRotation;Vector3 headRestPosition=head.localPosition;foreach(bool wet in new[]{false,true}){head.localRotation=rotation;for(int i=0;i<360;i++)Call(NativePrototype,"Simulate",1f/120,wet);var rest=output.Select(b=>head.InverseTransformPoint(((Transform)Get(b,"Bone")).position)).ToArray();float peak=0,tail=0;for(int frame=0;frame<480;frame++){float angle=frame<120?45*Mathf.Sin(frame*Mathf.PI*2/120):0;head.localRotation=rotation*Quaternion.Euler(0,angle,0);head.localPosition=headRestPosition+new Vector3(.015f*Mathf.Sin(angle*Mathf.Deg2Rad),.01f*Mathf.Sin(angle*Mathf.Deg2Rad*2),0);Call(NativePrototype,"Simulate",1f/120,wet);float mean=0;for(int i=0;i<output.Length;i++)mean+=Vector3.Distance(head.InverseTransformPoint(((Transform)Get(output[i],"Bone")).position),rest[i]);mean/=output.Length;peak=Mathf.Max(peak,mean);if(frame>360)tail=Mathf.Max(tail,mean);}Debug.Log("HEAD_TURN_RESPONSE model="+name+" wet="+wet+" meanPeakMm="+peak*1000+" settledErrorMm="+tail*1000);}head.localRotation=rotation;head.localPosition=headRestPosition;}
 static void FallResponse(Transform model,Transform head,string name){var output=((IEnumerable)Get(NativePrototype,"output")).Cast<object>().Where(b=>(float)Get(b,"ChainLength")>.35f&&head.InverseTransformPoint(((Transform)Get(b,"Bone")).position).magnitude>.3f).ToArray();if(output.Length==0)return;Set(NativePrototype,"DryInterior",true);for(int i=0;i<480;i++)Call(NativePrototype,"Simulate",1f/120,false);float rest=output.Average(b=>head.InverseTransformPoint(((Transform)Get(b,"Bone")).position).y),peak=rest;float velocity=0;for(int i=0;i<180;i++){velocity-=9.81f/120;model.position+=Vector3.up*(velocity/120);Call(NativePrototype,"Simulate",1f/120,false);float height=output.Average(b=>head.InverseTransformPoint(((Transform)Get(b,"Bone")).position).y);if(float.IsNaN(height))throw new Exception("Nonfinite falling hair");peak=Mathf.Max(peak,height);}float lift=(peak-rest)*1000;Debug.Log("FREE_FALL_RESPONSE model="+name+" liftMm="+lift+" speed="+(-velocity));float returnTime=-1;int held=0;for(int k=0;k<480;k++){Call(NativePrototype,"Simulate",1f/120,false);float y=output.Average(b=>head.InverseTransformPoint(((Transform)Get(b,"Bone")).position).y);if(Mathf.Abs(y-rest)<.02f)held++;else held=0;if(held>=18&&returnTime<0)returnTime=(k+1)/120f;}Debug.Log("FALL_RETURN model="+name+" seconds="+returnTime);if(Environment.GetEnvironmentVariable("MMS_FALL_REQUIRE_LIFT")=="1"&&lift<40)throw new Exception("Hair does not lift during free fall: "+name+" lift="+lift);}
 static void RunDirectionResponse(Transform model,Transform head,string name){var output=((IEnumerable)Get(NativePrototype,"output")).Cast<object>().Where(b=>(float)Get(b,"ChainLength")>.35f&&head.InverseTransformPoint(((Transform)Get(b,"Bone")).position).magnitude>.3f).ToArray();if(output.Length==0)return;foreach(var body in ((IEnumerable)Get(NativePrototype,"output")).Cast<object>().Where(b=>(float)Get(b,"ChainLength")>.35f&&(bool)Get(b,"Protected")))Debug.Log("ROOT_BODY model="+name+" source="+Get(Get(body,"Source"),"Name")+" mode="+Get(Get(body,"Source"),"Mode")+" length="+Get(body,"ChainLength"));Set(NativePrototype,"DryInterior",true);foreach(var axis in new[]{Vector3.right,Vector3.forward}){for(int i=0;i<480;i++)Call(NativePrototype,"Simulate",1f/120,false);var rest=output.Select(b=>head.InverseTransformPoint(((Transform)Get(b,"Bone")).position)).ToArray();float lift=0,lag=0;for(int i=0;i<360;i++){model.position+=axis*(4f/120);Call(NativePrototype,"Simulate",1f/120,false);if(i<240)continue;for(int k=0;k<output.Length;k++){Vector3 delta=head.InverseTransformPoint(((Transform)Get(output[k],"Bone")).position)-rest[k];lift+=delta.y;lag+=Vector3.Dot(delta,head.InverseTransformDirection(-axis));}}Debug.Log("RUN_ROOT_ANGLE model="+name+" axis="+axis+" meanDegrees="+((IEnumerable)Get(NativePrototype,"output")).Cast<object>().Where(b=>(bool)Get(b,"Protected")&&(float)Get(b,"ChainLength")>.35f).Select(b=>Quaternion.Angle(((Transform)Get(b,"Bone")).rotation,(Quaternion)Get(b,"BindBoneRotation"))).DefaultIfEmpty(0).Average());Debug.Log("RUN_DIRECTION_RESPONSE model="+name+" axis="+axis+" steadyLiftMm="+lift/(120*output.Length)*1000+" steadyLagMm="+lag/(120*output.Length)*1000);}}
 static void BulletReference(object data,Transform[] rig,Transform root,int head,string name){var def=Get(data,"MmdHair");var bodies=(IList)Get(def,"Bodies");var map=(int[])Get(def,"BoneMap");var hair=(bool[])Get(def,"Hair");var points=new List<Transform>();foreach(var body in bodies){int b=(int)Get(body,"Bone");if(b>=0&&b<map.Length&&hair[b]&&map[b]>=0&&map[b]<rig.Length&&Vector3.Distance(rig[map[b]].position,rig[head].position)>.25f&&!points.Contains(rig[map[b]]))points.Add(rig[map[b]]);}using(var solver=(IDisposable)Activator.CreateInstance(T("MmdReferencePhysics"),new object[]{def,rig,root})){for(int k=0;k<600;k++)Call(solver,"Update",1f/120,true,true,false,9.81f);var rest=points.Select(b=>rig[head].InverseTransformPoint(b.position)).ToArray();float max=0;for(int k=0;k<360;k++){root.position+=Vector3.forward*(3f/120);Call(solver,"Update",1f/120,true,true,false,9.81f);float lag=0;for(int i=0;i<points.Count;i++)lag+=Vector3.Distance(rest[i],rig[head].InverseTransformPoint(points[i].position));if(points.Count>0)max=Mathf.Max(max,lag/points.Count);}float last=0;for(int k=0;k<480;k++){Call(solver,"Update",1f/120,true,true,false,9.81f);last=0;for(int i=0;i<points.Count;i++)last+=Vector3.Distance(rest[i],rig[head].InverseTransformPoint(points[i].position));}Debug.Log("BULLET_AUTHOR_REFERENCE model="+name+" peakLagMm="+max*1000+" restErrorMm="+(points.Count>0?last/points.Count*1000:0)+" points="+points.Count);}}
 static void AirStartStopResponse(Transform model,Transform head,string name){var output=((IEnumerable)Get(NativePrototype,"output")).Cast<object>().Where(b=>(float)Get(b,"ChainLength")>.35f&&head.InverseTransformPoint(((Transform)Get(b,"Bone")).position).magnitude>.3f).ToArray();if(output.Length==0)return;Set(NativePrototype,"DryInterior",true);foreach(bool limit in new[]{false,true}){Set(NativePrototype,"AdaptiveAirResponse",limit);for(int i=0;i<600;i++)Call(NativePrototype,"Simulate",1f/120,false);var rest=output.Select(b=>head.InverseTransformPoint(((Transform)Get(b,"Bone")).position)).ToArray();float startPeak=0,stopPeak=0;for(int frame=0;frame<720;frame++){if(frame<240)model.position+=Vector3.forward*(3f/120);Call(NativePrototype,"Simulate",1f/120,false);float mean=0;for(int i=0;i<output.Length;i++)mean+=Vector3.Distance(rest[i],head.InverseTransformPoint(((Transform)Get(output[i],"Bone")).position));mean/=output.Length;if(frame<240)startPeak=Mathf.Max(startPeak,mean);else stopPeak=Mathf.Max(stopPeak,mean);}Debug.Log("AIR_START_STOP model="+name+" limited="+limit+" runPeakMm="+startPeak*1000+" stopPeakMm="+stopPeak*1000);}Set(NativePrototype,"AdaptiveAirResponse",true);}
 public static void Run(){try{
 StressFailures.Clear();
 string workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
 string auditDir=Environment.GetEnvironmentVariable("MMS_TEST_PLUGIN_DIR");if(string.IsNullOrEmpty(auditDir))auditDir=Path.Combine(workspace,"build");
 AppDomain.CurrentDomain.AssemblyResolve+=(s,a)=>{string file=new AssemblyName(a.Name).Name+".dll";foreach(string dir in new[]{auditDir,Path.Combine(workspace,"build"),"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"})if(File.Exists(Path.Combine(dir,file)))return Assembly.LoadFile(Path.Combine(dir,file));return null;};asm=Assembly.LoadFile(Path.Combine(auditDir,"MMS.Player.Audit.dll"));
 var paths=Type.GetType("BepInEx.Paths, BepInEx",true);paths.GetField("<BepInExConfigPath>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,Path.Combine(workspace,"build/runtime-motion-core.cfg"));paths.GetField("<ConfigPath>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,Path.Combine(workspace,"build"));
 var configType=Type.GetType("BepInEx.Configuration.ConfigFile, BepInEx",true);var config=Activator.CreateInstance(configType,new object[]{Path.Combine(workspace,"build/runtime-motion.cfg"),false,null});var bind=configType.GetMethods().First(m=>m.Name=="Bind"&&m.IsGenericMethodDefinition&&m.GetParameters().Length==4&&m.GetParameters()[0].ParameterType==typeof(string)&&m.GetParameters()[3].ParameterType==typeof(string));
 var restFailures=new List<string>();
 if(Environment.GetEnvironmentVariable("MMS_NATIVE_R8_FEATURES")=="1"){
  string directory=Path.Combine(workspace,"build/r8-settings-test");Directory.CreateDirectory(directory);string path=Path.Combine(directory,"fixture.pmx");File.WriteAllText(path+".mms.json","{\"lightStrength\":{\"hairRootProtection\":1.5},\"label\":\"nested settings\"}");var settings=T("ModelLocalSettings");settings.GetMethod("SaveHairProtection").Invoke(null,new object[]{path,.0123f});var row=settings.GetMethod("Read").Invoke(null,new object[]{path});float saved=(float)settings.GetMethod("HairProtection").Invoke(null,new[]{row});if(Mathf.Abs(saved-.0123f)>.000001f)throw new Exception("Root protection save roundtrip failed");var parsed=row as Dictionary<string,object>;var nested=parsed["lightStrength"] as Dictionary<string,object>;if(Convert.ToDouble(nested["hairRootProtection"])!=1.5)throw new Exception("Root protection setting overwrote same-named material");settings.GetMethod("SaveWithLighting").Invoke(null,new object[]{path,"test","fixture",new[]{"hidden"},new string[0],new Dictionary<string,float>(),new string[0],new Dictionary<string,float>()});row=settings.GetMethod("Read").Invoke(null,new object[]{path});saved=(float)settings.GetMethod("HairProtection").Invoke(null,new[]{row});if(Mathf.Abs(saved-.0123f)>.000001f)throw new Exception("Material settings erased root protection");settings.GetMethod("SaveHairProtection").Invoke(null,new object[]{path,.02f});row=settings.GetMethod("Read").Invoke(null,new object[]{path});if(row==null)throw new Exception("Root protection update produced invalid JSON");Debug.Log("NATIVE_R8_MODEL_SETTINGS_PASS roundtrip=true lightingPreserved=true");
 }
 foreach(string folder in Directory.GetDirectories("G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models","*",SearchOption.AllDirectories).Where(p=>Path.GetFileName(p).StartsWith("莱妮蝴蝶行动_by")||Path.GetFileName(p).StartsWith("希丽雅")||Path.GetFileName(p)=="Nikke-Rapi"||Path.GetFileName(p)=="YYB Miku"||Path.GetFileName(p)=="琳奈_泳装"||Path.GetFileName(p).StartsWith("春田原皮_")||Path.GetFileName(p).StartsWith("春田-静享芳醇_by")||Path.GetFileName(p).StartsWith("索普原皮拉拉链修改_")||Path.GetFileName(p).Contains("銀獅")||Path.GetFileName(p).Contains("千咲")||Path.GetFileName(p).Contains("NTE-Mint")||Path.GetFileName(p).Contains("埃吉尔")).Where(p=>string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MMS_HAIR_TARGETS"))||Environment.GetEnvironmentVariable("MMS_HAIR_TARGETS").Split('|').Any(token=>Path.GetFileName(p).Contains(token)))){
 string name=Path.GetFileName(folder);var source=T("PmxReader").GetMethod("Read").Invoke(null,new object[]{Directory.GetFiles(folder,"*.pmx",SearchOption.AllDirectories).OrderByDescending(f=>new FileInfo(f).Length).First()});var data=T("PmxConverter").GetMethod("Convert").Invoke(null,new object[]{source,name});var metadata=(IList)Get(data,"Bones");var root=new GameObject("runtime motion "+name);float worldScale;if(float.TryParse(Environment.GetEnvironmentVariable("MMS_TEST_WORLD_SCALE"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out worldScale))root.transform.localScale=Vector3.one*worldScale;var bones=new Transform[metadata.Count];int head=-1;
 for(int i=0;i<bones.Length;i++)bones[i]=new GameObject((string)Get(metadata[i],"Name")).transform;
 for(int i=0;i<bones.Length;i++){var b=metadata[i];int parent=(int)Get(b,"Parent");bones[i].SetParent(parent>=0?bones[parent]:root.transform,false);bones[i].localPosition=(Vector3)Get(b,"LocalPos");bones[i].localRotation=(Quaternion)Get(b,"LocalRot");bones[i].localScale=(Vector3)Get(b,"LocalScale");if(bones[i].name=="head_rig")head=i;}
 var plugin=FormatterServices.GetUninitializedObject(T("MikuPlayerReplacerPlugin"));
 foreach(var f in plugin.GetType().GetFields(BindingFlags.Instance|BindingFlags.NonPublic)){
  if(f.FieldType.IsGenericType){var generic=f.FieldType.GetGenericTypeDefinition();if(generic==typeof(List<>)||generic==typeof(Dictionary<,>)||generic==typeof(HashSet<>))f.SetValue(plugin,Activator.CreateInstance(f.FieldType));
  if(generic.FullName=="BepInEx.Configuration.ConfigEntry`1"){
   var kind=f.FieldType.GetGenericArguments()[0];object value=kind.IsValueType?Activator.CreateInstance(kind):"";
   if(kind==typeof(bool))value=f.Name!="_verbose";
   if(kind==typeof(float))value=1f;if(kind==typeof(int)&&f.Name=="_hairSegments")value=12;if(kind==typeof(int)&&f.Name=="_hairContactSamples")value=4;
   var defaults=new Dictionary<string,float>{{"_airGravity",6f},{"_airDamping",3f},{"_hairGravity",.8f},{"_hairDamping",10f},{"_hairStiffness",5f},{"_hairFlow",.03f},{"_hairTwistFollow",3f},{"_fringeSway",.15f},{"_hairRootHideLength",.06f},{"_skirtClearance",.01f}};float number;if(kind==typeof(float)&&defaults.TryGetValue(f.Name,out number))value=number;
   if(kind==typeof(float)&&f.Name=="_hairTwistFollow"){float actual;if(float.TryParse(Environment.GetEnvironmentVariable("MMS_TEST_TWIST"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out actual))value=actual;}
   f.SetValue(plugin,bind.MakeGenericMethod(kind).Invoke(config,new object[]{name,f.Name,value,"test"}));
  }}
 }
 var log=Activator.CreateInstance(Type.GetType("BepInEx.Logging.ManualLogSource, BepInEx",true),new object[]{"motion audit"});plugin.GetType().BaseType.GetField("<Logger>k__BackingField",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(plugin,log);
 if(Environment.GetEnvironmentVariable("MMS_MIXED_FILL_TEST")=="1")ValidateMixedSphereFill(plugin);
 if(Environment.GetEnvironmentVariable("MMS_VEHICLE_STATE")=="1")ValidateVehicleState(plugin);
 Set(plugin,"_data",data);Set(plugin,"_container",root.transform);Set(plugin,"_armature",root.transform);Set(plugin,"_headBone",bones[head]);Set(plugin,"_imported",true);
 var originalWeights=new Dictionary<object,BoneWeight[]>();foreach(var sourceMesh in (IList)Get(data,"Meshes"))originalWeights[sourceMesh]=(BoneWeight[])((BoneWeight[])Get(sourceMesh,"Weights")).Clone();
 bool nativePrototype=Environment.GetEnvironmentVariable("MMS_NATIVE_HAIR_PROTOTYPE")=="1";
 if(nativePrototype)Call(plugin,"PrepareSparseHairWeights");
 if(!nativePrototype)Call(plugin,"PrepareStandardLongHair",head);Call(plugin,"BuildImportedHairRig",(object)bones);var extra=new List<Transform>();if(!nativePrototype)Call(plugin,"BuildHairRig",extra,bones[head],head);Call(plugin,"BuildHairLinks",(object)bones);
 Call(plugin,"BuildAuthoredHairContacts",(object)bones);if(Get(plugin,"_mmdHair")==null)throw new Exception("Production contact initialization did not enable author shapes");
 Set(plugin,"_diagBones",bones);var boneIndex=new Dictionary<string,int>();for(int k=0;k<bones.Length;k++)boneIndex[bones[k].name]=k;Set(plugin,"_diagIndexByName",boneIndex);
 var renderBones=bones.Concat(extra).ToArray();var ownedMeshes=new List<Mesh>();var ownedMaterials=new List<Material>();
 foreach(var md in (IList)Get(data,"Meshes")){
  var node=new GameObject("actual shell input");node.transform.SetParent(root.transform,false);var skin=node.AddComponent<SkinnedMeshRenderer>();var mesh=new Mesh();mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;mesh.vertices=(Vector3[])Get(md,"Vertices");mesh.normals=(Vector3[])Get(md,"Normals");mesh.boneWeights=(BoneWeight[])Get(md,"Weights");if(originalWeights.ContainsKey(md))OriginalWeights[mesh]=originalWeights[md];mesh.bindposes=renderBones.Select(t=>t.worldToLocalMatrix*root.transform.localToWorldMatrix).ToArray();var slots=(int[][])Get(md,"Indices");var materialIds=(int[])Get(md,"SubMeshMaterials");mesh.subMeshCount=slots.Length;var mats=new Material[slots.Length];for(int k=0;k<slots.Length;k++){mesh.SetTriangles(slots[k],k);mats[k]=new Material(Shader.Find("Standard"));mats[k].name=(string)Get(((IList)Get(data,"Materials"))[materialIds[k]],"Name");ownedMaterials.Add(mats[k]);}skin.sharedMesh=mesh;skin.bones=renderBones;skin.sharedMaterials=mats;ownedMeshes.Add(mesh);Set(plugin,(int)Get(md,"Role")==0?"_bodyRenderer":"_headRenderer",skin);
 }
 if(name.StartsWith("春田")){
  int sourceCount=0,locked=0;foreach(var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>()){
   BoneWeight[] original;if(!OriginalWeights.TryGetValue(skin.sharedMesh,out original))continue;var current=skin.sharedMesh.boneWeights;
   for(int v=0;v<original.Length;v++){var old=original[v];int bone=old.boneIndex0;string label=renderBones[bone].name;if(old.weight0<.5f||(label!="HairA1"&&label!="HairB1"))continue;sourceCount++;var now=current[v];float skull=0;if(now.boneIndex0==head)skull+=now.weight0;if(now.boneIndex1==head)skull+=now.weight1;if(now.boneIndex2==head)skull+=now.weight2;if(now.boneIndex3==head)skull+=now.weight3;if(skull>.95f)locked++;}
  }Debug.Log("SPRINGFIELD_UPPER_HAIR_BINDING sourceVertices="+sourceCount+" skullLocked="+locked);
 }
 var chainSnapshots=new Dictionary<object,Dictionary<FieldInfo,object>>();foreach(var ch in (IList)Get(plugin,"_clothChains")){var values=new Dictionary<FieldInfo,object>();foreach(var field in ch.GetType().GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)){object value=field.GetValue(ch);if(value is Array)value=((Array)value).Clone();values[field]=value;}chainSnapshots[ch]=values;}var bonePositions=renderBones.Select(t=>t.localPosition).ToArray();var boneRotations=renderBones.Select(t=>t.localRotation).ToArray();
 if(plugin.GetType().GetMethod("PrepareHairSheets",BindingFlags.Instance|BindingFlags.NonPublic)!=null){Call(plugin,"PrepareHairSheets");var sheets=(IList)Get(plugin,"_hairSheets");Debug.Log("HAIR_SHEET_BIND model="+name+" groups="+sheets.Count);foreach(var sheet in sheets)Debug.Log("HAIR_SHEET_GROUP columns="+((Array)Get(sheet,"Strands")).Length+" rows="+Get(sheet,"Rows"));var active=Get(plugin,"_activeHairChains");var add=active.GetType().GetMethod("Add");foreach(var ch in (IList)Get(plugin,"_clothChains"))add.Invoke(active,new[]{ch});Call(plugin,"UpdateHairSheets",0f,false);active.GetType().GetMethod("Clear").Invoke(active,null);}
 var restSnapshots=new Dictionary<SkinnedMeshRenderer,Vector3[]>();foreach(var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>()){var baked=new Mesh();skin.BakeMesh(baked);restSnapshots[skin]=baked.vertices;UnityEngine.Object.DestroyImmediate(baked);}foreach(var ch in (IList)Get(plugin,"_clothChains"))if((bool)Get(ch,"Hair")&&!(bool)Get(ch,"Light"))Call(plugin,"PoseClothChain",ch,0f);float restError=0;foreach(var pair in restSnapshots){var baked=new Mesh();pair.Key.BakeMesh(baked);var vertices=baked.vertices;for(int k=0;k<vertices.Length;k++)restError=Mathf.Max(restError,Vector3.Distance(vertices[k],pair.Value[k]));UnityEngine.Object.DestroyImmediate(baked);}if(restError>.001f)throw new Exception("Rest hair posing altered authored mesh: "+name+" error="+restError);Debug.Log("HAIR_REST_SKIN_IDENTITY_PASS model="+name+" maxError="+restError);foreach(var snapshot in chainSnapshots)foreach(var value in snapshot.Value)value.Key.SetValue(snapshot.Key,value.Value);for(int k=0;k<renderBones.Length;k++){renderBones[k].localPosition=bonePositions[k];renderBones[k].localRotation=boneRotations[k];}if(plugin.GetType().GetMethod("ResetHairSheets",BindingFlags.Instance|BindingFlags.NonPublic)!=null)Call(plugin,"ResetHairSheets");
 var fitWatch=System.Diagnostics.Stopwatch.StartNew();Call(plugin,"BuildBodySlices");long fitMs=fitWatch.ElapsedMilliseconds;fitWatch.Restart();Call(plugin,"MeasureClothPadding");long shellMs=fitWatch.ElapsedMilliseconds;Call(plugin,"CaptureAuthoredHairRestContacts");Debug.Log("ACTUAL_COLLISION_BUILD_TIMING model="+name+" fitMs="+fitMs+" shellMs="+shellMs+" bones="+renderBones.Length);if(fitMs+shellMs>3000)throw new Exception("Collision fitting still stalls on repeated bone array reads");
 if(name.StartsWith("春田")){
 var bodies=(IList)Get(source,"RigidBodies");var authorBones=(IList)Get(source,"Bones");var entries=new List<string>();foreach(var j in (IList)Get(source,"Joints")){int a=(int)Get(j,"RigidA"),b=(int)Get(j,"RigidB");if(a<0||b<0)continue;int ia=(int)Get(bodies[a],"Bone"),ib=(int)Get(bodies[b],"Bone");string na=ia>=0?(string)Get(authorBones[ia],"Name"):"-",nb=ib>=0?(string)Get(authorBones[ib],"Name"):"-";if(!na.Contains("HairBand")&&!nb.Contains("HairBand"))continue;entries.Add(na+" -> "+nb+" move="+((Vector3)Get(j,"MoveMin")).ToString("F4")+".."+((Vector3)Get(j,"MoveMax")).ToString("F4")+" rot="+((Vector3)Get(j,"RotationMin")).ToString("F4")+".."+((Vector3)Get(j,"RotationMax")).ToString("F4"));}File.WriteAllLines(Path.Combine(workspace,"build/springfield-headband-joints.txt"),entries);
 }
 var chains=(IList)Get(plugin,"_clothChains");if(name=="YYB Miku"){int ties=0;foreach(var ch in chains)if(((string)Get(ch,"Name")).Contains("Tie_")){ties++;if((bool)Get(ch,"AuthoredClothCollision"))throw new Exception("Tie incorrectly routed to author garment collision");}if(ties<1)throw new Exception("YYB tie fixture not found");Call(plugin,"GatherClothColliders");foreach(var ch in chains)if(((string)Get(ch,"Name")).Contains("Tie_")){var pts=(Vector3[])Get(ch,"Points");var saved=(Vector3[])pts.Clone();Vector3 center=bones[boneIndex["chest"]].position;for(int k=1;k<pts.Length;k++)pts[k]=center;Call(plugin,"ResolveClothCollision",ch);float pushed=Vector3.Distance(pts[pts.Length-1],center);if(pushed<.01f)throw new Exception("YYB tie did not collide with fitted chest: "+pushed);Array.Copy(saved,pts,pts.Length);Debug.Log("YYB_TIE_CHEST_CONTACT_PASS push="+pushed);}Debug.Log("YYB_TIE_BODY_COLLISION_ROUTE_PASS count="+ties);}int authorGarments=0;foreach(var ch in chains)if((bool)Get(ch,"AuthoredClothCollision"))authorGarments++;Debug.Log("AUTHOR_GARMENT_ROUTING model="+name+" chains="+authorGarments);foreach(var ch in chains)if((bool)Get(ch,"Skirt")&&(bool)Get(ch,"AuthoredClothCollision"))throw new Exception("Skirt author collision rollback failed");int hats=0,light=0;foreach(var chain in chains){if((bool)Get(chain,"Light")){light++;Debug.Log("SHORT_RIG_DIAG model="+name+" chain="+Get(chain,"Name")+" articulated="+Get(chain,"ArticulatedLight")+" limit="+Get(chain,"Limit")+" maxLag="+Get(chain,"MaxLag")+" length="+((float[])Get(chain,"Length")).Sum());}foreach(var bone in (Transform[])Get(chain,"Bones"))if(bone.name.Contains("HairBand"))hats++;}
 foreach(var b in metadata)if(((string)Get(b,"Name")).Contains("Hat"))Debug.Log("HAT_METADATA "+Get(b,"Name")+" driven="+Get(b,"PhysicsDriven")+" mode="+Get(b,"AuthoredBodyMode")+" fixed="+Get(b,"AuthoredKinematic")+" motion="+Get(b,"SecondaryMotion"));
 if(name.StartsWith("春田"))foreach(var ch in (IList)Get(plugin,"_clothChains"))if((bool)Get(ch,"Hair")){var anchor=bones[head];var pts=(Vector3[])Get(ch,"Points");Debug.Log("SPRINGFIELD_HAIR_ANATOMY "+Get(ch,"Name")+" root="+anchor.InverseTransformPoint(pts[0]).ToString("F4")+" end="+anchor.InverseTransformPoint(pts[pts.Length-1]).ToString("F4"));}
 if(name.StartsWith("春田"))File.WriteAllLines(Path.Combine(workspace,"build/springfield-runtime-bones.tsv"),metadata.Cast<object>().Select(b=>Get(b,"Name")+"\tmode="+Get(b,"AuthoredBodyMode")+"\tfixed="+Get(b,"AuthoredKinematic")+"\tmotion="+Get(b,"SecondaryMotion")));Debug.Log("AUTHORED_HEAD_PARTS model="+name+" light="+light+" hatBones="+hats);
 var volumePairs=new List<Tuple<object,int,object,int,float>>();var volumePoints=new List<Tuple<object,int,Vector3>>();foreach(var ch in chains)if((bool)Get(ch,"Hair")&&!(bool)Get(ch,"Light")){var pts=(Vector3[])Get(ch,"Points");for(int i=0;i<pts.Length;i++)volumePoints.Add(Tuple.Create(ch,i,pts[i]));}
 foreach(var a in volumePoints){var neighbours=volumePoints.Where(b=>a.Item1!=b.Item1&&Mathf.Abs(a.Item3.y-b.Item3.y)<.075f*root.transform.lossyScale.x&&Vector3.Distance(a.Item3,b.Item3)<.18f*root.transform.lossyScale.x).OrderBy(b=>(a.Item3-b.Item3).sqrMagnitude).Take(5);foreach(var b in neighbours){float distance=Vector3.Distance(a.Item3,b.Item3);if(distance>.005f)volumePairs.Add(Tuple.Create(a.Item1,a.Item2,b.Item1,b.Item2,distance));}}
 if(Environment.GetEnvironmentVariable("MMS_GAME_NATIVE_INTEGRATION")=="1"){
  Set(plugin,"_useGameNativePmxHair",true);if(!(bool)Call(plugin,"CanUseGameNativeHair"))throw new Exception("Authored model not eligible for gameplay backend");Call(plugin,"BuildGameNativeHair",(object)bones);
  var native=Get(plugin,"_gameNativeHair");if(native==null)throw new Exception("Gameplay backend not created");if(Environment.GetEnvironmentVariable("MMS_TUNING_CAPABILITIES")=="1"){ValidateTuningCapabilities(plugin);ValidateTuningRows();ValidateEmissionVisibility();}var driven=((IEnumerable)Get(native,"output")).Cast<object>().Select(b=>(Transform)Get(b,"Bone")).Distinct().ToArray();
  Water(true);for(int frame=0;frame<150;frame++){root.transform.position+=Vector3.forward*.01f;root.transform.rotation=Quaternion.Euler(Mathf.Sin(frame*.02f)*40,frame*.15f,0);Call(plugin,"SimulateCloth",1f/60);var positions=driven.Select(b=>b.position).ToArray();var rotations=driven.Select(b=>b.rotation).ToArray();foreach(var chain in chains)Call(plugin,"PoseClothChain",chain,0f);Call(plugin,"ReapplyGameNativeHair");for(int i=0;i<driven.Length;i++)if(Vector3.Distance(positions[i],driven[i].position)>.00001f||Quaternion.Angle(rotations[i],driven[i].rotation)>.05f)throw new Exception("Legacy or repeated pose overwrote native hair");}
  foreach(var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>()){BoneWeight[] original;if(!OriginalWeights.TryGetValue(skin.sharedMesh,out original))continue;var current=skin.sharedMesh.boneWeights;for(int v=0;v<original.Length;v++)if(!original[v].Equals(current[v])&&((IDictionary)Get(plugin,"_sparseOriginalWeights")).Count==0)throw new Exception("Native gameplay path unexpectedly reweighted original hair");}
  if(Environment.GetEnvironmentVariable("MMS_NATIVE_R8_FEATURES")=="1"){
   var output=((IEnumerable)Get(native,"output")).Cast<object>().ToArray();var ys=output.Select(b=>((Rigidbody)Get(b,"Rigid")).position.y).OrderBy(y=>y).ToArray();
   Set(native,"WaterLevel",ys[ys.Length/2]);Set(native,"DryInterior",false);for(int i=0;i<24;i++)Call(native,"Simulate",1f/90,true);int wetCount=(int)native.GetType().GetProperty("WetBodies").GetValue(native,null),airCount=(int)native.GetType().GetProperty("AirBodies").GetValue(native,null);if(wetCount==0||airCount==0)throw new Exception("Surface physics did not split submerged and exposed bodies");
   Set(native,"DryInterior",true);for(int i=0;i<60;i++)Call(native,"Simulate",1f/90,true);if((int)native.GetType().GetProperty("WetBodies").GetValue(native,null)!=0)throw new Exception("Dry interior still uses water forces");Set(native,"DryInterior",false);Set(native,"WaterLevel",float.NaN);
   float minLength=output.Min(b=>(float)Get(b,"ChainLength")),maxLength=output.Max(b=>(float)Get(b,"ChainLength"));Debug.Log("NATIVE_R8_SURFACE_LENGTH_PASS model="+name+" wet="+wetCount+" air="+airCount+" minLength="+minLength+" maxLength="+maxLength);
   var previewMaterials=Enumerable.Range(0,((IList)Get(data,"Materials")).Count).Select(i=>new Material(Shader.Find("Standard"))).ToList();var staged=Activator.CreateInstance(T("PmxStaticPreview"),new object[]{data,previewMaterials,20});while(!(bool)Call(staged,"Step")){}var preview=(GameObject)Call(staged,"Take");preview.SetActive(true);Set(plugin,"_previewRoot",preview.transform);Set(plugin,"_previewHairData",data);Set(plugin,"_previewModelId",name);Set(plugin,"_previewModelRenderers",preview.GetComponentsInChildren<Renderer>(true));plugin.GetType().GetProperty("ShowHairProtection",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(plugin,true,null);
   int orange=((IList)Get(plugin,"_protectionMeshes")).Count;if(orange==0)throw new Exception("Protected hair preview produced no colored geometry");var originals=previewMaterials.Select(m=>m.color).ToArray();Call(plugin,"SetHairRootProtection",.02f);for(int i=0;i<previewMaterials.Count;i++)if(previewMaterials[i].color!=originals[i])throw new Exception("Preview highlight changed source materials");Call(plugin,"ClearHairProtectionPreview");UnityEngine.Object.DestroyImmediate(preview);foreach(var material in previewMaterials)UnityEngine.Object.DestroyImmediate(material);Set(plugin,"_previewRoot",null);Set(plugin,"_previewHairData",null);Set(plugin,"_previewModelId",null);
   Debug.Log("NATIVE_R8_PROTECTION_PREVIEW_PASS model="+name+" orangeMeshes="+orange+" sourceMaterialsUntouched=true");
  }
  var entry=Get(plugin,"_hairPhysics");var value=entry.GetType().GetProperty("Value");value.SetValue(entry,false,null);Call(plugin,"SimulateCloth",1f/60);foreach(var body in (IEnumerable)Get(native,"output")){var bone=(Transform)Get(body,"Bone");if(Vector3.Distance(bone.localPosition,(Vector3)Get(body,"RestLocalPosition"))>.00001f||Quaternion.Angle(bone.localRotation,(Quaternion)Get(body,"RestLocalRotation"))>.05f)throw new Exception("Disabled native hair did not restore bind pose");}
  value.SetValue(entry,true,null);Call(plugin,"SimulateCloth",1f/60);
  var collisionEntry=Get(plugin,"_hairCollision");var collisionValue=collisionEntry.GetType().GetProperty("Value");collisionValue.SetValue(collisionEntry,false,null);Call(plugin,"SimulateCloth",1f/60);foreach(var body in (IEnumerable)Get(native,"output"))if(((Collider)Get(body,"Collider")).enabled)throw new Exception("Native collision toggle ignored");collisionValue.SetValue(collisionEntry,true,null);Call(plugin,"SimulateCloth",1f/60);
  Call(plugin,"DisposeGameNativeHair");Call(plugin,"DisposeGameNativeHair");if(Get(plugin,"_gameNativeHair")!=null)throw new Exception("Gameplay backend leaked after cleanup");
  Debug.Log("GAME_NATIVE_HAIR_INTEGRATION_PASS model="+name+" bodies="+driven.Length+" originalWeights=true duplicatePose=true liveToggle=true dispose=true");
  foreach(var mesh in ownedMeshes)UnityEngine.Object.DestroyImmediate(mesh);foreach(var mat in ownedMaterials)UnityEngine.Object.DestroyImmediate(mat);UnityEngine.Object.DestroyImmediate(root);continue;
 }
 if(Environment.GetEnvironmentVariable("MMS_BULLET_REFERENCE")=="1"){BulletReference(data,bones,root.transform,head,name);foreach(var mesh in ownedMeshes)UnityEngine.Object.DestroyImmediate(mesh);foreach(var mat in ownedMaterials)UnityEngine.Object.DestroyImmediate(mat);UnityEngine.Object.DestroyImmediate(root);continue;}
 if(nativePrototype){NativePrototype=Activator.CreateInstance(T("NativePmxHairPhysics"),new object[]{Get(data,"MmdHair"),bones,root.transform});if(Environment.GetEnvironmentVariable("MMS_AIR_EARTH")=="1")Set(NativePrototype,"AirGravity",9.81f);var detailed=NativePrototype.GetType().GetField("MeasureEveryStep");if(detailed!=null)detailed.SetValue(NativePrototype,true);var bodySurface=NativePrototype.GetType().GetMethod("BindBodySurface");if(bodySurface!=null)bodySurface.Invoke(NativePrototype,new object[]{root.GetComponentsInChildren<SkinnedMeshRenderer>()});var bindSurface=NativePrototype.GetType().GetMethod("BindRenderSurface");if(bindSurface!=null){bindSurface.Invoke(NativePrototype,new object[]{root.GetComponentsInChildren<SkinnedMeshRenderer>()});if(Environment.GetEnvironmentVariable("MMS_DISABLE_SURFACE")=="1")Set(NativePrototype,"SurfaceContactsEnabled",false);}Debug.Log("NATIVE_AUTHOR_PROTOTYPE model="+name+" bodies="+NativePrototype.GetType().GetProperty("DynamicCount").GetValue(NativePrototype,null));if(Environment.GetEnvironmentVariable("MMS_RESPONSE_DIAG")=="1")ValidateMirrorResponse(NativePrototype,name);if(Environment.GetEnvironmentVariable("MMS_RESPONSE_DIAG")=="1"){foreach(var body in (IEnumerable)Get(NativePrototype,"output")){var rigid=(Rigidbody)Get(body,"Rigid");Debug.Log("RESPONSE_BODY model="+name+" source="+Get(Get(body,"Source"),"Name")+" length="+Get(body,"ChainLength")+" coupling="+Get(body,"MotionCoupling")+" dampingRatio="+Get(body,"DampingRatio")+" mass="+rigid.mass+" drag="+rigid.drag);}}}
 if(Environment.GetEnvironmentVariable("MMS_GAME_STRESS_ONLY")=="1"){if(Environment.GetEnvironmentVariable("MMS_AIR_IMPULSE")=="1")AirStartStopResponse(root.transform,bones[head],name);else if(Environment.GetEnvironmentVariable("MMS_RUN_DIRECTION")=="1")RunDirectionResponse(root.transform,bones[head],name);else if(Environment.GetEnvironmentVariable("MMS_FALL")=="1"){FallResponse(root.transform,bones[head],name);if(Environment.GetEnvironmentVariable("MMS_FALL_STRESS")=="1")GameStress(plugin,root.transform,bones[head],chains,name);}else if(Environment.GetEnvironmentVariable("MMS_HEAD_TURN")=="1")HeadTurnResponse(root.transform,bones[head],name);else if(Environment.GetEnvironmentVariable("MMS_SWIM_ANIMATION")=="1")SwimAnimation(root.transform,bones,head,name,workspace);else if(Environment.GetEnvironmentVariable("MMS_SWIM_VOLUME")=="1")SwimVolume(plugin,root.transform,bones[head],chains,name);else GameStress(plugin,root.transform,bones[head],chains,name);if(NativePrototype!=null&&Environment.GetEnvironmentVariable("MMS_NATIVE_SETTLING")=="1")NativeSettling(name);if(NativePrototype!=null){((IDisposable)NativePrototype).Dispose();NativePrototype=null;}foreach(var mesh in ownedMeshes)UnityEngine.Object.DestroyImmediate(mesh);foreach(var mat in ownedMaterials)UnityEngine.Object.DestroyImmediate(mat);UnityEngine.Object.DestroyImmediate(root);continue;}
 foreach(bool wet in new[]{false,true}){
  root.transform.rotation=wet?Quaternion.Euler(70,0,0):Quaternion.identity;
  foreach(var chain in chains){Set(chain,"HasLastRoot",false);Set(chain,"IntegrationStep",0f);}
  typeof(ValidateHairRuntimeMotion).GetMethod("Water",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{wet});
  double physicsTotal=0,physicsPeak=0,volumeCpu=0;float maxSpeed=0,mean=0,shortPoseJitter=0;string jitterBone="";int count=0;var lastShortPose=new Dictionary<Transform,Quaternion>();var lastPoints=new Dictionary<object,Vector3[]>();
  for(int frame=0;frame<1200;frame++){
   float dt=frame%3==0?1f/60:frame%3==1?1f/90:1f/144;Call(plugin,"SimulateCloth",dt);double milliseconds=Convert.ToDouble(Get(plugin,"_physicsTotalMs"));physicsTotal+=milliseconds;physicsPeak=Math.Max(physicsPeak,milliseconds);var phase=plugin.GetType().GetField("_hairVolumeCpuMs",BindingFlags.NonPublic|BindingFlags.Instance);if(phase!=null)volumeCpu+=Convert.ToDouble(phase.GetValue(plugin));
   foreach(var chain in chains){if(!(bool)Get(chain,"Hair"))continue;var points=(Vector3[])Get(chain,"Points");var prev=(Vector3[])Get(chain,"Prev");var lengths=(float[])Get(chain,"Length");for(int i=1;i<points.Length;i++){
    if(float.IsNaN(points[i].x)||float.IsInfinity(points[i].x))throw new Exception("Nonfinite hair");
    float stretch=Mathf.Abs(Vector3.Distance(points[i-1],points[i])-lengths[i-1]);if(stretch>.02f){
    plugin.GetType().GetMethod("ConstrainLengths",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{chain,3});float constrained=Vector3.Distance(points[i-1],points[i]);Call(plugin,"ResolveClothCollision",chain);float collided=Vector3.Distance(points[i-1],points[i]);Debug.Log("STRETCH_DIAG desired="+lengths[i-1]+" constrained="+constrained+" collided="+collided+" light="+Get(chain,"Light")+" limit="+Get(chain,"Limit")+" authored="+Get(chain,"HasAuthoredHairPhysics"));throw new Exception("Authored contact stretched a segment "+name+" "+Get(chain,"Name")+" point="+i+" target="+lengths[i-1]+" actual="+Vector3.Distance(points[i-1],points[i])+" "+stretch);}
    if(frame>1100&&(bool)Get(chain,"Light")){foreach(var joint in (Transform[])Get(chain,"Bones")){Quaternion previous;if(lastShortPose.TryGetValue(joint,out previous)){float angle=Quaternion.Angle(previous,joint.rotation);if(angle>shortPoseJitter){shortPoseJitter=angle;jitterBone=joint.name;if(name.StartsWith("希丽雅"))Debug.Log("ROTATION_METRIC_DIAG bone="+joint.name+" selfAngle="+Quaternion.Angle(previous,previous)+" components="+previous.ToString("F8")+" -> "+joint.rotation.ToString("F8"));}}lastShortPose[joint]=joint.rotation;}}
    if(frame>1100){Vector3[] previousActual;float speed=lastPoints.TryGetValue(chain,out previousActual)?Vector3.Distance(points[i],previousActual[i])/dt:0f;maxSpeed=Mathf.Max(maxSpeed,speed);mean+=speed;count++;}
   }lastPoints[chain]=(Vector3[])points.Clone();}
  }
  foreach(var chain in chains)if((bool)Get(chain,"Hair")){var pts=(Vector3[])Get(chain,"Points");var history=(Vector3[])Get(chain,"Prev");float speed=0;for(int i=1;i<pts.Length;i++)speed+=Vector3.Distance(pts[i],history[i])*144f;speed/=Math.Max(1,pts.Length-1);if(speed>.04f)Debug.Log("HAIR_ACTIVE_STRAND "+name+" wet="+wet+" "+Get(chain,"Name")+" light="+Get(chain,"Light")+" speed="+speed);}
  if(name.StartsWith("春田"))foreach(var shortChain in chains)if((bool)Get(shortChain,"Light"))Debug.Log("SHORT_REST_DIAG chain="+Get(shortChain,"Name")+" timer="+Get(shortChain,"ShortRestTime")+" sleep="+Get(shortChain,"ShortSleeping")+" root="+((Transform)Get(shortChain,"Root")).name+" nearbyMoving="+Call(Get(plugin,"_mmdHair"),"NearbyMoving",Get(shortChain,"Bones"),Get(shortChain,"Points"))+" ranges="+string.Join(",",((Vector3[])Get(shortChain,"ShortRestMax")).Zip((Vector3[])Get(shortChain,"ShortRestMin"),(a,b)=>(a-b).magnitude.ToString("F6")).ToArray())+" lengths="+string.Join(",",((float[])Get(shortChain,"Length")).Select(x=>x.ToString("F6")).ToArray()));
  if(name.StartsWith("希丽雅"))foreach(var ch in chains)if((bool)Get(ch,"Light"))Debug.Log("NEW_SHORT_DIAG "+name+" chain="+Get(ch,"Name")+" root="+((Transform)Get(ch,"Root")).name+" timer="+Get(ch,"ShortRestTime")+" sleeping="+Get(ch,"ShortSleeping")+" near="+Call(Get(plugin,"_mmdHair"),"NearbyMoving",Get(ch,"Bones"),Get(ch,"Points")));
  var drivenHair=new HashSet<Transform>();foreach(var chain in chains)if((bool)Get(chain,"Hair"))foreach(var bone in (Transform[])Get(chain,"Bones"))drivenHair.Add(bone);
  if(name=="Nikke-Rapi"){var obstacles=(IList)Get(Get(plugin,"_mmdHair"),"colliders");foreach(var obstacle in obstacles)if((bool)Get(obstacle,"Moving"))Debug.Log("REST_MOVING_OBSTACLE bone="+((Transform)Get(obstacle,"Bone")).name+" hair="+Get(obstacle,"Hair"));}
  float rootGap=0;foreach(var ch in chains)if((bool)Get(ch,"Hair")){var pts=(Vector3[])Get(ch,"Points");var rootBone=(Transform)Get(ch,"Root");var restLocal=(Vector3[])Get(ch,"RestLocal");rootGap=Mathf.Max(rootGap,Vector3.Distance(pts[0],rootBone.TransformPoint(restLocal[0])));}Debug.Log("HAIR_ROOT_ATTACHMENT_ERROR model="+name+" wet="+wet+" mm="+(rootGap*1000));
  var edgeRatios=new List<float>();foreach(var entry in restSnapshots){var skin=entry.Key;var baked=new Mesh();skin.BakeMesh(baked);var posed=baked.vertices;var rest=entry.Value;var weights=skin.sharedMesh.boneWeights;var rendererBones=skin.bones;var indices=skin.sharedMesh.triangles;var selected=new bool[weights.Length];for(int v=0;v<weights.Length;v++){var w=weights[v];selected[v]=(w.weight0>.2f&&drivenHair.Contains(rendererBones[w.boneIndex0]))||(w.weight1>.2f&&drivenHair.Contains(rendererBones[w.boneIndex1]))||(w.weight2>.2f&&drivenHair.Contains(rendererBones[w.boneIndex2]))||(w.weight3>.2f&&drivenHair.Contains(rendererBones[w.boneIndex3]));}for(int k=0;k<indices.Length;k+=3)for(int e=0;e<3;e++){int a=indices[k+e],b=indices[k+(e+1)%3];if(!selected[a]||!selected[b])continue;float length=Vector3.Distance(rest[a],rest[b]);if(length>.001f)edgeRatios.Add(Vector3.Distance(posed[a],posed[b])/length);}UnityEngine.Object.DestroyImmediate(baked);}edgeRatios.Sort();if(edgeRatios.Count>0)Debug.Log("RENDERED_HAIR_EDGE_STRAIN model="+name+" wet="+wet+" edges="+edgeRatios.Count+" p05="+edgeRatios[(int)(edgeRatios.Count*.05f)]+" p95="+edgeRatios[(int)(edgeRatios.Count*.95f)]+" p99="+edgeRatios[(int)(edgeRatios.Count*.99f)]+" max="+edgeRatios[edgeRatios.Count-1]);
  string strainReference=Environment.GetEnvironmentVariable("MMS_REST_REFERENCE_LOG");if(edgeRatios.Count>0&&!string.IsNullOrEmpty(strainReference)&&File.Exists(strainReference)){
   var match=Regex.Match(File.ReadAllText(strainReference),"RENDERED_HAIR_EDGE_STRAIN model="+Regex.Escape(name)+" wet="+wet+@" edges=\d+ p05=[0-9.Ee+-]+ p95=([0-9.Ee+-]+) p99=([0-9.Ee+-]+)");
   if(!match.Success)throw new Exception("Missing rendered-hair baseline: "+name);float baseline95=float.Parse(match.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture),baseline99=float.Parse(match.Groups[2].Value,System.Globalization.CultureInfo.InvariantCulture);
   if(edgeRatios[(int)(edgeRatios.Count*.95f)]>Mathf.Max(1f,baseline95)*1.05f||edgeRatios[(int)(edgeRatios.Count*.99f)]>Mathf.Max(1f,baseline99)*1.05f)restFailures.Add("Rendered hair stretch regressed: "+name+" wet="+wet);
   Debug.Log("RENDERED_HAIR_STRAIN_REGRESSION_PASS model="+name+" wet="+wet);
  }
  var transverse=volumePairs.Select(pair=>Vector3.Distance(((Vector3[])Get(pair.Item1,"Points"))[pair.Item2],((Vector3[])Get(pair.Item3,"Points"))[pair.Item4])/pair.Item5).OrderBy(value=>value).ToArray();if(transverse.Length>0)Debug.Log("HAIR_TRANSVERSE model="+name+" wet="+wet+" p05="+transverse[(int)(transverse.Length*.05f)]+" median="+transverse[transverse.Length/2]+" p95="+transverse[(int)(transverse.Length*.95f)]);
  Debug.Log("SHORT_POSE_REST_JITTER model="+name+" wet="+wet+" bone="+jitterBone+" peakDegrees="+shortPoseJitter);
  if(shortPoseJitter>.15f)throw new Exception("Short attachment pose continues to chatter: "+name+" wet="+wet+" "+jitterBone+" degrees="+shortPoseJitter);
  mean/=Math.Max(1,count);Debug.Log("RUNTIME_HAIR_MOTION model="+name+" wet="+wet+" meanSpeed="+mean+" peakSpeed="+maxSpeed+" chains="+chains.Count);
  Debug.Log("PHYSICS_MODEL_CPU model="+name+" wet="+wet+" meanMs="+(physicsTotal/1200)+" peakMs="+physicsPeak+" volumeMs="+(volumeCpu/1200));
  if(!wet&&mean>.04f){string reference=Environment.GetEnvironmentVariable("MMS_REST_REFERENCE_LOG");bool existing=false;if(!string.IsNullOrEmpty(reference)&&File.Exists(reference)){string text=File.ReadAllText(reference);var match=Regex.Match(text,"RUNTIME_HAIR_MOTION model="+Regex.Escape(name)+@" wet=False meanSpeed=([0-9.Ee+-]+)");float baseline;if(match.Success&&float.TryParse(match.Groups[1].Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out baseline)&&mean<=baseline*1.02f){existing=true;Debug.LogWarning("EXISTING_REST_MOTION model="+name+" candidate="+mean+" reference="+baseline+" absoluteTarget=.04");}}if(!existing)restFailures.Add(name+" dry speed="+mean); }
 }
 FallMotion(plugin,root.transform,bones[head],chains,name);
 DiveMotion(plugin,root.transform,bones[head],chains,name);
 if(Environment.GetEnvironmentVariable("MMS_GAME_PHYSICS_STRESS")=="1")GameStress(plugin,root.transform,bones[head],chains,name);HeadMotion(plugin,root.transform,bones[head],chains,name);if(name.StartsWith("春田")){Descent(plugin,root.transform,bones[head],chains);GeneratedRootSwing(plugin,root.transform,chains);}
 foreach(var mesh in ownedMeshes)UnityEngine.Object.DestroyImmediate(mesh);foreach(var mat in ownedMaterials)UnityEngine.Object.DestroyImmediate(mat);UnityEngine.Object.DestroyImmediate(root);
 }
 restFailures.AddRange(StressFailures);
 if(restFailures.Count>0)throw new Exception("Hair motion regression failed: "+string.Join("; ",restFailures.ToArray()));
 Debug.Log("RUNTIME_HAIR_MOTION_ALL_PASS");EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
 static void SwimVolume(object plugin,Transform model,Transform head,IList chains,string name){
 Water(true);var author=Get(plugin,"_mmdHair");var depthMethod=author.GetType().GetMethod("SurfacePenetration");var driven=new HashSet<Transform>();foreach(var chain in chains)if((bool)Get(chain,"Hair"))foreach(var bone in (Transform[])Get(chain,"Bones"))driven.Add(bone);
 var skins=model.GetComponentsInChildren<SkinnedMeshRenderer>();var vertices=new Dictionary<SkinnedMeshRenderer,int[]>();var rest=new Dictionary<SkinnedMeshRenderer,Vector3[]>();
 foreach(var skin in skins){var weights=skin.sharedMesh.boneWeights;var meshVertices=skin.sharedMesh.vertices;var ids=Enumerable.Range(0,weights.Length).Where(v=>weights[v].weight0>.2f&&driven.Contains(skin.bones[weights[v].boneIndex0])).ToArray();int stride=Math.Max(1,ids.Length/1500);vertices[skin]=ids.Where((v,i)=>i%stride==0).ToArray();rest[skin]=meshVertices.Select(v=>head.InverseTransformPoint(skin.transform.TransformPoint(v))).ToArray();}
 var poses=new[]{new Vector3(90,0,0),new Vector3(90,0,0),new Vector3(90,0,0),new Vector3(90,0,90),new Vector3(90,0,-90),new Vector3(135,0,45)};
 var directions=new[]{Vector3.forward,Vector3.right,Vector3.left,Vector3.forward,Vector3.right,new Vector3(1,-1,1).normalized};
 for(int scenario=0;scenario<poses.Length;scenario++){Quaternion start=model.rotation,target=Quaternion.Euler(poses[scenario]);float worst=0;int penetrated=0,samples=0;double cpu=0;var hotBones=new Dictionary<string,float>();
 for(int frame=0;frame<450;frame++){float dt=1f/90;model.rotation=Quaternion.Slerp(start,target,Mathf.Clamp01(frame/90f));if(frame>=90&&frame<270)model.position+=model.TransformDirection(directions[scenario])*(2f*dt);
 var timer=System.Diagnostics.Stopwatch.StartNew();if(NativePrototype!=null)Call(NativePrototype,"Simulate",dt,true);else Call(plugin,"SimulateCloth",dt);cpu+=timer.Elapsed.TotalMilliseconds;if(frame<150||frame%45!=0)continue;Call(author,"Refresh");
 foreach(var skin in skins){var baked=new Mesh();skin.BakeMesh(baked);var posed=baked.vertices;var weights=skin.sharedMesh.boneWeights;foreach(int v in vertices[skin]){var bone=skin.bones[weights[v].boneIndex0];float depth=(float)depthMethod.Invoke(author,new object[]{bone,skin.transform.TransformPoint(posed[v]),head.TransformPoint(rest[skin][v])});worst=Mathf.Max(worst,depth);if(depth>.001f){float old;hotBones.TryGetValue(bone.name,out old);hotBones[bone.name]=Mathf.Max(old,depth);}if(depth>.001f)penetrated++;samples++;}UnityEngine.Object.DestroyImmediate(baked);}
 }
 foreach(var pair in hotBones.OrderByDescending(p=>p.Value).Take(6))Debug.Log("SWIM_SURFACE_BONE model="+name+" scenario="+scenario+" bone="+pair.Key+" depthMm="+pair.Value*1000);
 Debug.Log("SWIM_SURFACE model="+name+" scenario="+scenario+" pose="+poses[scenario]+" direction="+directions[scenario]+" worstMm="+worst*1000+" inside="+penetrated+" samples="+samples+" cpuMs="+cpu/450);
 if(samples==0||worst>.005f)StressFailures.Add("Swimming hair shell penetrates "+name+" scenario="+scenario+" mm="+worst*1000);
 }
 }
 static void NativeSettling(string name){
 var bodies=((IEnumerable)Get(NativePrototype,"output")).Cast<object>().Select(b=>(Transform)Get(b,"Bone")).Distinct().ToArray();var previous=bodies.Select(b=>b.position).ToArray();
 foreach(bool wet in new[]{true,false}){double mean=0;float peak=0;int count=0;var peakBones=new float[bodies.Length];
 for(int frame=0;frame<1500;frame++){Call(NativePrototype,"Simulate",1f/90,wet);for(int k=0;k<bodies.Length;k++){float speed=Vector3.Distance(previous[k],bodies[k].position)*90;previous[k]=bodies[k].position;if(frame>=1320){mean+=speed;peak=Mathf.Max(peak,speed);peakBones[k]=Mathf.Max(peakBones[k],speed);count++;}}}
 foreach(var k in Enumerable.Range(0,bodies.Length).OrderByDescending(k=>peakBones[k]).Take(6))Debug.Log("NATIVE_SETTLING_BONE model="+name+" wet="+wet+" bone="+bodies[k].name+" peak="+peakBones[k]);
 mean/=Math.Max(1,count);Debug.Log("NATIVE_SETTLING model="+name+" wet="+wet+" meanSpeed="+mean+" peakSpeed="+peak+" bones="+bodies.Length);if(double.IsNaN(mean)||mean>.04||peak>.2f)StressFailures.Add("Native hair fails settling "+name+" wet="+wet+" mean="+mean+" peak="+peak);
 }
 }
 static void GameStress(object plugin,Transform model,Transform head,IList chains,string name)
 {
  Water(true);foreach(var ch in chains)Set(ch,"HasLastRoot",false);
  var driven=new HashSet<Transform>();foreach(var ch in chains)if((bool)Get(ch,"Hair"))foreach(var bone in (Transform[])Get(ch,"Bones"))driven.Add(bone);
  float worst99=0,rod=0,rootLimitError=0,crossBend=0;double cpu=0;
  for(int frame=0;frame<480;frame++){
   float dt=(Environment.GetEnvironmentVariable("MMS_LOW_FPS")=="1"?new[]{1f/15,1f/30,1f/60,1f/45}:new[]{1f/30,1f/60,1f/90,1f/45})[frame%4];float t=frame*dt;
   float pitch=frame<90?0:frame<105?Mathf.SmoothStep(0,110,(frame-90)/15f):frame<195?110:frame<210?Mathf.SmoothStep(110,-65,(frame-195)/15f):frame<300?-65:frame<315?Mathf.SmoothStep(-65,70,(frame-300)/15f):70;
   model.rotation=Quaternion.Euler(pitch,frame<315?Mathf.Sin(frame*.03f)*65:0,0);model.position+=model.forward*(dt*(frame<360?3f:0));head.localRotation=Quaternion.Euler(frame<315?Mathf.Sin(frame*.1f)*20:0,0,0);
   var clock=System.Diagnostics.Stopwatch.StartNew();if(NativePrototype!=null)Call(NativePrototype,"Simulate",dt,true);else Call(plugin,"SimulateCloth",dt);cpu+=clock.Elapsed.TotalMilliseconds;
   if(NativePrototype!=null){var type=NativePrototype.GetType();var rootError=type.GetProperty("RootLimitErrorDegrees");var crossAngle=type.GetProperty("CrossStrandBendDegrees");if(rootError!=null)rootLimitError=Mathf.Max(rootLimitError,(float)rootError.GetValue(NativePrototype,null));if(crossAngle!=null)crossBend=Mathf.Max(crossBend,(float)crossAngle.GetValue(NativePrototype,null));}
   float angularError=0;var author=Get(plugin,"_mmdHair");if(author!=null){var bound=author.GetType().GetMethod("ConstrainJoint");foreach(var bone in driven){var limited=(Quaternion)bound.Invoke(author,new object[]{bone,bone.rotation});angularError=Mathf.Max(angularError,Quaternion.Angle(limited,bone.rotation));}}if(frame%30==0)Debug.Log("GAME_ANGULAR_ERROR model="+name+" frame="+frame+" degrees="+angularError);
   foreach(var ch in chains)if((bool)Get(ch,"Hair")){var pts=(Vector3[])Get(ch,"Points");var len=(float[])Get(ch,"Length");for(int i=1;i<pts.Length;i++)rod=Mathf.Max(rod,Mathf.Abs(Vector3.Distance(pts[i],pts[i-1])-len[i-1]));}
   if(frame%30!=0)continue;var ratios=new List<float>();var badBones=new Dictionary<string,int>();foreach(var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>()){
    Mesh mesh=skin.sharedMesh;var rest=mesh.vertices;var weights=mesh.boneWeights;var bones=skin.bones;var chosen=new bool[rest.Length];for(int v=0;v<chosen.Length;v++){var w=weights[v];chosen[v]=(w.weight0>.2f&&driven.Contains(bones[w.boneIndex0]))||(w.weight1>.2f&&driven.Contains(bones[w.boneIndex1]))||(w.weight2>.2f&&driven.Contains(bones[w.boneIndex2]))||(w.weight3>.2f&&driven.Contains(bones[w.boneIndex3]));}
    var baked=new Mesh();skin.BakeMesh(baked);var posed=baked.vertices;var indices=mesh.triangles;for(int k=0;k<indices.Length;k+=3)for(int e=0;e<3;e++){int a=indices[k+e],b=indices[k+(e+1)%3];if(!chosen[a]||!chosen[b])continue;float l=Vector3.Distance(rest[a],rest[b]);if(l>.002f){float ratio=Vector3.Distance(posed[a],posed[b])/l;ratios.Add(ratio);if(ratio>3f&&(frame==360||frame==120||frame==210)){string key=bones[weights[a].boneIndex0].name+" / "+bones[weights[b].boneIndex0].name;int count;badBones.TryGetValue(key,out count);badBones[key]=count+1;}}}UnityEngine.Object.DestroyImmediate(baked);
   }foreach(var pair in badBones.OrderByDescending(k=>k.Value).Take(6))Debug.Log("GAME_BAD_SKIN model="+name+" frame="+frame+" bone="+pair.Key+" edges="+pair.Value);ratios.Sort();if(ratios.Count>0){float p99=ratios[(int)(ratios.Count*.99f)];worst99=Mathf.Max(worst99,p99);Debug.Log("GAME_STRESS_FRAME model="+name+" frame="+frame+" p99="+p99+" pitch="+pitch); }
  }
  Debug.Log("GAME_HAIR_STRESS model="+name+" rapidPitch=110/-65 speed=3 dt=30/45/60/90 maxP99="+worst99+" rodError="+rod+" meanCpu="+cpu/480);
  if(NativePrototype!=null&&NativePrototype.GetType().GetProperty("RootLimitErrorDegrees")!=null){Debug.Log("NATIVE_STRAND_CONSTRAINTS model="+name+" rootLimitErrorDegrees="+rootLimitError+" crossBendDegrees="+crossBend);if(rootLimitError>3f)StressFailures.Add("Author root limits exceeded "+name+" degrees="+rootLimitError);}
  if(float.IsNaN(worst99)||rod>.02f||worst99>3f)StressFailures.Add("Rapid game motion produces broken hair: "+name+" strain="+worst99);
  model.position=Vector3.zero;model.rotation=Quaternion.identity;head.localRotation=Quaternion.identity;
 }
 static void FallMotion(object plugin,Transform model,Transform head,IList chains,string name)
 {
  if(name!="Nikke-Rapi"&&!name.StartsWith("希丽雅")&&!name.StartsWith("索普"))return;
  foreach(bool wet in new[]{false,true}){
   Water(wet);model.position=Vector3.zero;model.rotation=Quaternion.Euler(55,0,0);head.localRotation=Quaternion.identity;
   foreach(var ch in chains)Set(ch,"HasLastRoot",false);
   for(int frame=0;frame<240;frame++)Call(plugin,"SimulateCloth",1f/90);
   var initial=new Dictionary<object,Vector3[]>();foreach(var ch in chains)if((bool)Get(ch,"Hair"))initial[ch]=((Vector3[])Get(ch,"Points")).Select(p=>p-model.position).ToArray();
   float rise=0,stretch=0;for(int frame=0;frame<360;frame++){
    float dt=new[]{1f/60,1f/90,1f/144}[frame%3];if(frame<180)model.position+=Vector3.down*(2f*dt);Call(plugin,"SimulateCloth",dt);
    foreach(var ch in initial.Keys){var pts=(Vector3[])Get(ch,"Points");var len=(float[])Get(ch,"Length");for(int k=1;k<pts.Length;k++){if(frame<180)rise=Mathf.Max(rise,(pts[k]-model.position).y-initial[ch][k].y);stretch=Mathf.Max(stretch,Mathf.Abs(Vector3.Distance(pts[k],pts[k-1])-len[k-1]));}
     if(!((bool)Get(ch,"Light")&&!(bool)Get(ch,"ArticulatedLight"))){var saved=(Vector3[])pts.Clone();Call(plugin,"PoseClothChain",ch,0f);for(int k=0;k<pts.Length;k++)if(Vector3.Distance(pts[k],saved[k])>1e-6f)throw new Exception("Rendering rewrites accepted hair physics: "+name+" "+Get(ch,"Name"));}
    }
   }
   Debug.Log("FALLING_HAIR_UPWARD model="+name+" wet="+wet+" rise="+rise+" maxRodError="+stretch);if(rise<.005f||stretch>.02f)throw new Exception("Hair cannot rise during a fall: "+name+" "+rise);
  }
  model.position=Vector3.zero;model.rotation=Quaternion.identity;head.localRotation=Quaternion.identity;
 }
 static void DiveMotion(object plugin,Transform model,Transform head,IList chains,string name)
 {
  if(name!="Nikke-Rapi"&&!name.StartsWith("希丽雅")&&!name.StartsWith("索普"))return;
  Water(true);model.rotation=Quaternion.identity;head.localRotation=Quaternion.identity;
  foreach(var ch in chains)Set(ch,"HasLastRoot",false);
  var previous=new Dictionary<object,Vector3[]>();float peak=0,stretch=0;
  for(int frame=0;frame<900;frame++){
   float t=frame/90f;float pitch=frame<270?Mathf.SmoothStep(0,150,frame/270f):frame<540?150:Mathf.Lerp(150,35,Mathf.SmoothStep(0,1,(frame-540)/270f));model.rotation=Quaternion.Euler(pitch,Mathf.Sin(t*.8f)*25,0);head.localRotation=Quaternion.Euler(-25*Mathf.Sin(t*.7f),0,0);
   float dt=new[]{1f/60,1f/90,1f/144,1f/45}[frame%4];model.position+=model.forward*(dt*.7f);Call(plugin,"SimulateCloth",dt);
   foreach(var chain in chains)if((bool)Get(chain,"Hair")){
    var pts=(Vector3[])Get(chain,"Points");var lengths=(float[])Get(chain,"Length");var local=pts.Select(model.InverseTransformPoint).ToArray();Vector3[] last;previous.TryGetValue(chain,out last);
    for(int k=1;k<pts.Length;k++){if(float.IsNaN(pts[k].x)||float.IsInfinity(pts[k].x))throw new Exception("Dive hair nonfinite");stretch=Mathf.Max(stretch,Mathf.Abs(Vector3.Distance(pts[k],pts[k-1])-lengths[k-1]));if(frame>180&&last!=null){float step=Vector3.Distance(local[k],last[k]);if(step>peak){peak=step;if(step>.08f)Debug.Log("DIVE_STEP_PEAK model="+name+" frame="+frame+" chain="+Get(chain,"Name")+" point="+k+" step="+step);}}}previous[chain]=local;
   }
  }
  Debug.Log("DOWNWARD_DIVE model="+name+" maxRodError="+stretch+" localStepPeak="+peak);if(stretch>.02f||peak>.12f)throw new Exception("Downward dive hair instability: "+name);
  model.position=Vector3.zero;model.rotation=Quaternion.identity;head.localRotation=Quaternion.identity;
 }
 static void HeadMotion(object plugin,Transform model,Transform head,IList chains,string name)
 {
  model.rotation=Quaternion.identity;head.localRotation=Quaternion.identity;Water(false);float ornamentSwing=0;
  for(int frame=0;frame<540;frame++)
  {
   if(frame<240){float t=frame/90f;model.position=new Vector3(Mathf.Sin(t*3)*.12f,0,t*.25f);model.rotation=Quaternion.Euler(0,Mathf.Sin(t*2)*35,0);head.localRotation=Quaternion.Euler(Mathf.Sin(t*3)*25,Mathf.Sin(t*2)*15,0);}
   Call(plugin,"SimulateCloth",1f/90);
   foreach(var chain in chains)if((bool)Get(chain,"Hair")){
    var chainBones=(Transform[])Get(chain,"Bones");var restRotation=(Quaternion[])Get(chain,"RestRotWorld");var parent=(Transform)Get(chain,"Root");Quaternion delta=parent.rotation*(Quaternion)Get(chain,"RestRootInverse");
    for(int k=0;k<chainBones.Length;k++)if(chainBones[k].name.Contains("HairBand"))ornamentSwing=Mathf.Max(ornamentSwing,Quaternion.Angle(chainBones[k].rotation,delta*restRotation[k]));
   }
  }
  float sum=0;int count=0;foreach(var chain in chains)if((bool)Get(chain,"Hair")){var pts=(Vector3[])Get(chain,"Points");var prev=(Vector3[])Get(chain,"Prev");for(int k=1;k<pts.Length;k++){sum+=Vector3.Distance(pts[k],prev[k])*90;count++;}}
  float speed=sum/Math.Max(1,count);if(speed>.08f)throw new Exception("Hair remains violently moving after a stop: "+name+" "+speed);
  if(name.StartsWith("春田")&&ornamentSwing<.05f)throw new Exception("Authored headband rig remains frozen during movement");
  Debug.Log("HAIR_MOVE_STOP_PASS model="+name+" stoppedMeanSpeed="+speed+" headbandSwing="+ornamentSwing);
  if(name=="Nikke-Rapi")SwimContacts(plugin,model,head,chains);
  if(name.StartsWith("索普")){
   int crossed=0;var collision=Get(plugin,"_mmdHair");
   foreach(var chain in chains)if((bool)Get(chain,"Hair")&&(bool)Get(chain,"Light")){
    var jointBones=(Transform[])Get(chain,"Bones");var lengths=(float[])Get(chain,"Length");var dirs=(Vector3[])Get(chain,"RestDirWorld");var rots=(Quaternion[])Get(chain,"RestRotWorld");var rest=(Vector3[])Get(chain,"RestLocal");var anchor=(Transform)Get(chain,"Root");var shell=(Vector3[])Get(chain,"Shell");Quaternion delta=anchor.rotation*(Quaternion)Get(chain,"RestRootInverse");
    for(int k=0;k<jointBones.Length;k++){
     Vector3 offset=shell!=null?jointBones[k].rotation*shell[k]:Vector3.zero;
     Vector3 end=jointBones[k].position+jointBones[k].rotation*(Quaternion.Inverse(rots[k])*dirs[k])*lengths[k]+offset;
     Vector3 baseline=anchor.TransformPoint(rest[k+1])+(shell!=null?delta*rots[k]*shell[k]:Vector3.zero);
     bool deeper=(bool)Call(collision,"DeeperSegment",jointBones[k],jointBones[k].position+offset,end,baseline);
     if(deeper){crossed++;Debug.Log("SOP_HEAD_SURFACE_CROSS "+jointBones[k].name);}
    }
   }
   if(crossed>0)throw new Exception("SOP short hair surface still enters head: "+crossed);Debug.Log("SOP_HEAD_SURFACE_PASS");
  }
 }
 static void GeneratedRootSwing(object plugin,Transform model,IList chains)
 {
  model.position=Vector3.zero;model.rotation=Quaternion.Euler(120,0,0);Water(false);
  var collision=Get(plugin,"_hairCollision");var value=collision.GetType().GetProperty("Value");bool enabled=(bool)value.GetValue(collision,null);value.SetValue(collision,false,null);
  foreach(var ch in chains)Set(ch,"HasLastRoot",false);
  for(int frame=0;frame<1200;frame++)Call(plugin,"SimulateCloth",1f/90);
  int checkedRoots=0;
  foreach(var ch in chains)if((bool)Get(ch,"Hair")&&!(bool)Get(ch,"HasAuthoredHairPhysics")&&(int)Get(ch,"SurfaceGroup")==0){var points=(Vector3[])Get(ch,"Points");float down=Vector3.Dot((points[1]-points[0]).normalized,Vector3.down);Debug.Log("ACTUAL_ROOT_PENDULUM chain="+Get(ch,"Name")+" dotDown="+down);if(down<.85f)throw new Exception("Suspended hair root still pulled toward head rest angle: "+down);checkedRoots++;}
  value.SetValue(collision,enabled,null);
  if(checkedRoots<2)throw new Exception("Two suspended hair roots missing from actual solver test");
  Debug.Log("ACTUAL_ROOT_PENDULUM_PASS roots="+checkedRoots);
 }
 static void Descent(object plugin,Transform model,Transform head,IList chains)
 {
  Water(true);model.position=Vector3.zero;model.rotation=Quaternion.identity;head.localRotation=Quaternion.identity;
  foreach(var ch in chains)Set(ch,"HasLastRoot",false);
  var initial=new Dictionary<Transform,Vector3>();float up=0,down=0,surfaceShift=0,leftHairUp=0,rightHairUp=0;Vector3[] initialSurface=null,initialRearHair=null;
  for(int frame=0;frame<540;frame++)
  {
   if(frame>=180&&frame<360)model.position+=Vector3.down*(1.5f/90);
   Call(plugin,"SimulateCloth",1f/90);
   if(frame==179){initialSurface=OrnamentSurface(model);initialRearHair=OrnamentSurface(model,new[]{"HairA1","HairB1","HairA2","HairA3","HairA4","HairA5","HairA6","HairA7","HairA8","HairB2","HairB3","HairB4","HairB5","HairB6","HairB7","HairB8"});}
   if(frame>=180&&frame<360&&frame%15==0&&initialSurface!=null){var surface=OrnamentSurface(model);for(int vertex=0;vertex<surface.Length;vertex++)surfaceShift=Mathf.Max(surfaceShift,Vector3.Distance(initialSurface[vertex],surface[vertex]));}
   if(frame>=180&&frame<360&&frame%15==0&&initialRearHair!=null){var rear=OrnamentSurface(model,new[]{"HairA1","HairB1","HairA2","HairA3","HairA4","HairA5","HairA6","HairA7","HairA8","HairB2","HairB3","HairB4","HairB5","HairB6","HairB7","HairB8"});for(int vertex=0;vertex<rear.Length;vertex++){float rise=rear[vertex].y-initialRearHair[vertex].y;if(initialRearHair[vertex].x<0)leftHairUp=Mathf.Max(leftHairUp,rise);else rightHairUp=Mathf.Max(rightHairUp,rise);}}
   foreach(var ch in chains)if((bool)Get(ch,"Hair")){
    var joints=(Transform[])Get(ch,"Bones");var pts=(Vector3[])Get(ch,"Points");var anchor=(Transform)Get(ch,"Root");
    for(int i=0;i<joints.Length;i++)if(joints[i].name.Contains("HairBand")){
     Vector3 local=anchor.InverseTransformPoint(pts[i+1]);if(frame==179)initial[joints[i]]=local;
     Vector3 start;if(frame>=180&&frame<360&&initial.TryGetValue(joints[i],out start)){float delta=(anchor.TransformVector(local-start)).y;up=Mathf.Max(up,delta);down=Mathf.Min(down,delta);}
    }
   }
  }
  Debug.Log("SPRINGFIELD_ORNAMENT_SURFACE vertices="+(initialSurface==null?0:initialSurface.Length)+" shiftMm="+surfaceShift*1000);
  Debug.Log("SPRINGFIELD_REAR_HAIR_SURFACE vertices="+(initialRearHair==null?0:initialRearHair.Length)+" leftUpMm="+leftHairUp*1000+" rightUpMm="+rightHairUp*1000);
  if(initialRearHair==null||initialRearHair.Length<30||leftHairUp<.005f||rightHairUp<.005f)throw new Exception("A suspended side hair surface remains frozen");
  Debug.Log("SPRINGFIELD_DESCENT_RESPONSE upMm="+up*1000+" downMm="+down*1000);
  if(up<.0002f)throw new Exception("Head ornaments did not trail upward during descent");
  Debug.Log("SPRINGFIELD_DESCENT_RESPONSE_PASS");
  for(int frame=0;frame<360;frame++)Call(plugin,"SimulateCloth",1f/90);
  object sleeper=null;foreach(var ch in chains)if((bool)Get(ch,"Light")&&(bool)Get(ch,"ShortSleeping")&&((Transform[])Get(ch,"Bones")).Any(b=>b.name.Contains("HairBand"))){sleeper=ch;break;}
  if(sleeper==null)throw new Exception("No head ornament settled after descent");
  var shortBones=(Transform[])Get(sleeper,"Bones");var saved=shortBones.Select(b=>b.rotation).ToArray();
  foreach(var bone in shortBones)bone.localRotation=Quaternion.identity;
  Call(plugin,"SimulateCloth",1f/90);
  for(int i=0;i<shortBones.Length;i++)if(Quaternion.Angle(saved[i],shortBones[i].rotation)>.1f)throw new Exception("Animation reset erased sleeping ornament pose");
  head.position+=Vector3.right*.01f;Call(plugin,"SimulateCloth",1f/90);
  if((bool)Get(sleeper,"ShortSleeping"))throw new Exception("Head movement failed to wake an ornament");
  Debug.Log("SHORT_ATTACHMENT_WAKE_PASS restoredAfterAnimation=true headMotion=wake");

 }
 static Vector3[] OrnamentSurface(Transform model,string[] names=null)
 {
  var result=new List<Vector3>();
  foreach(var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>()){
   var baked=new Mesh();skin.BakeMesh(baked);var vertices=baked.vertices;var weights=names!=null&&OriginalWeights.ContainsKey(skin.sharedMesh)?OriginalWeights[skin.sharedMesh]:skin.sharedMesh.boneWeights;var bones=skin.bones;
   for(int i=0;i<vertices.Length;i++){var w=weights[i];float amount=0;int[] ids={w.boneIndex0,w.boneIndex1,w.boneIndex2,w.boneIndex3};float[] values={w.weight0,w.weight1,w.weight2,w.weight3};for(int j=0;j<4;j++)if(values[j]>0&&(names==null?bones[ids[j]].name.Contains("HairBand"):names.Contains(bones[ids[j]].name)))amount+=values[j];if(amount>.25f)result.Add(model.InverseTransformPoint(skin.transform.TransformPoint(vertices[i])));}
   UnityEngine.Object.DestroyImmediate(baked);
  }
  return result.ToArray();
 }
 static void SwimContacts(object plugin,Transform model,Transform head,IList chains)
 {
  var shoulders=model.GetComponentsInChildren<Transform>().Where(t=>t.name=="shoulder_L"||t.name=="shoulder_R").ToArray();if(shoulders.Length!=2)throw new Exception("Rapi animated shoulder fixture missing");var restShoulders=shoulders.Select(t=>t.localRotation).ToArray();float maxStretch=0;
  Water(true);for(int frame=0;frame<540;frame++){float blend=Mathf.Clamp01(frame/90f);model.rotation=Quaternion.Euler(75*blend,0,0);head.localRotation=Quaternion.Euler(-35*blend,0,0);float dt=new[]{1f/60,1f/90,1f/144,1f/45}[frame%4];if(frame<300)model.position+=model.up*(.65f*dt);float amplitude=frame<240?1:Mathf.Clamp01((300-frame)/60f);for(int side=0;side<2;side++)shoulders[side].localRotation=restShoulders[side]*Quaternion.Euler(30*Mathf.Sin(frame*.07f+side)*amplitude,15*Mathf.Sin(frame*.1f)*amplitude,0);Call(plugin,"SimulateCloth",dt);foreach(var chain in chains)if((bool)Get(chain,"Hair")){var pts=(Vector3[])Get(chain,"Points");var lengths=(float[])Get(chain,"Length");for(int k=1;k<pts.Length;k++)maxStretch=Mathf.Max(maxStretch,Mathf.Abs(Vector3.Distance(pts[k-1],pts[k])-lengths[k-1]));}}
  if(maxStretch>.02f)throw new Exception("Moving shoulders stretched Rapi hair: "+maxStretch);Debug.Log("RAPI_VARIABLE_STEP_SHOULDERS_PASS maxStretch="+maxStretch);
  var collision=Get(plugin,"_mmdHair");var collisionType=collision.GetType();var candidates=collisionType.GetMethod("Candidates",BindingFlags.NonPublic|BindingFlags.Instance);var distance=collisionType.GetMethod("Distance",BindingFlags.NonPublic|BindingFlags.Static);float worst=0;
  foreach(var chain in chains)if((bool)Get(chain,"Hair")&&!(bool)Get(chain,"Light")){
   var points=(Vector3[])Get(chain,"Points");var joints=(Transform[])Get(chain,"Bones");var offsets=(Vector3[])Get(chain,"Shell");
   for(int i=1;i<points.Length;i++){int a=Math.Min(i-1,joints.Length-1),b=Math.Min(i,joints.Length-1);var shell0=offsets!=null?joints[a].rotation*offsets[a]:Vector3.zero;var shell1=offsets!=null?joints[b].rotation*offsets[b]:Vector3.zero;
    foreach(var contact in (Array)candidates.Invoke(collision,new object[]{joints[a]})){
     var body=Get(contact,"Body");var inv=(Matrix4x4)Get(body,"Inverse");float scale=(float)Get(body,"Scale");var baseline=(float[])Get(contact,"RestClearance");if(baseline==null)continue;
     for(int k=0;k<4;k++){float t=(k+1)*.25f;var point=Vector3.Lerp(points[i-1]+shell0,points[i]+shell1,t);float depth=(float)distance.Invoke(null,new object[]{body,inv.MultiplyPoint3x4(point),Vector3.zero,Vector3.zero})*scale;worst=Mathf.Max(worst,baseline[k]*scale-depth);}
    }
   }
  }
  Debug.Log("RAPI_PITCHED_SWIM_CONTACT excessPenetration="+worst);if(worst>.015f)throw new Exception("Rapi rendered hair shell still passes into body in pitched swimming: "+worst);Debug.Log("RAPI_PITCHED_SWIM_CONTACT_PASS");
  var inspect = new List<Tuple<Vector3[],Transform[],Vector3[],int,object,float[]>>();
  foreach(var chain in chains)if((bool)Get(chain,"Hair")&&!(bool)Get(chain,"Light")){
   var points=(Vector3[])Get(chain,"Points");var joints=(Transform[])Get(chain,"Bones");var offsets=(Vector3[])Get(chain,"Shell");
   for(int i=1;i<points.Length;i++)foreach(var contact in (Array)candidates.Invoke(collision,new object[]{joints[Math.Min(i-1,joints.Length-1)]})){
    var body=Get(contact,"Body");var baseline=(float[])Get(contact,"RestClearance");
    if(baseline!=null&&!(bool)Get(body,"Head")&&!(bool)Get(body,"Hair"))inspect.Add(Tuple.Create(points,joints,offsets,i,body,baseline));
   }
  }
  float sideWorst=0, bodyPenetration=0, sideStretch=0;int worstFrame=-1;
  for(int frame=0;frame<240;frame++){
   float dt=frame%2==0?1f/45f:1f/90f;
   float phase=frame*2f*Mathf.PI/120f;
   model.rotation=Quaternion.Euler(72f,0f,24f*Mathf.Sin(phase));
   model.position+=Vector3.right*(2.5f*Mathf.Sin(phase)*dt);
   for(int side=0;side<2;side++)shoulders[side].localRotation=restShoulders[side]*Quaternion.Euler(28f*Mathf.Sin(phase+side*Mathf.PI),0f,18f*Mathf.Cos(phase));
   Call(plugin,"SimulateCloth",dt);
   if(frame%4!=0)continue;
   foreach(var chain in chains)if((bool)Get(chain,"Hair")){
    var points=(Vector3[])Get(chain,"Points");var lengths=(float[])Get(chain,"Length");
    for(int i=1;i<points.Length;i++)sideStretch=Mathf.Max(sideStretch,Mathf.Abs(Vector3.Distance(points[i-1],points[i])-lengths[i-1]));
   }
   foreach(var sample in inspect){
    var points=sample.Item1;var joints=sample.Item2;var offsets=sample.Item3;int i=sample.Item4;var body=sample.Item5;
    int a=Math.Min(i-1,joints.Length-1),b=Math.Min(i,joints.Length-1);
    var start=points[i-1]+(offsets!=null?joints[a].rotation*offsets[a]:Vector3.zero);
    var end=points[i]+(offsets!=null?joints[b].rotation*offsets[b]:Vector3.zero);
    var inverse=(Matrix4x4)Get(body,"Inverse");float scale=(float)Get(body,"Scale");
    for(int k=0;k<4;k++){
     var local=inverse.MultiplyPoint3x4(Vector3.Lerp(start,end,(k+1)*.25f));
     float signedDistance=(float)distance.Invoke(null,new object[]{body,local,Vector3.zero,Vector3.zero});
     float depth=(sample.Item6[k]-signedDistance)*scale;
     bodyPenetration=Mathf.Max(bodyPenetration,(Mathf.Min(0f,sample.Item6[k])-signedDistance)*scale);
     if(depth>sideWorst){sideWorst=depth;worstFrame=frame;}
    }
   }
  }
  Debug.Log("RAPI_SIDE_SWIM_CONTACT samples="+inspect.Count+" clearanceLoss="+sideWorst+" extraBodyPenetration="+bodyPenetration+" maxStretch="+sideStretch+" worstFrame="+worstFrame);
  if(inspect.Count==0||sideWorst>.015f||sideStretch>.002f)StressFailures.Add("Rapi lateral swimming contact failed: "+sideWorst+" rod error="+sideStretch);
 }
 static void Water(bool wet){var type=T("MikuPlayerReplacerPlugin");type.GetField("_waterSurfaceY",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,wet?100f:-100f);type.GetField("_waterSurfaceFrame",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,Time.frameCount);}
}
