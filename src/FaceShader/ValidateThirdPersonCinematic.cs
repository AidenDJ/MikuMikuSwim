using System;using System.IO;using System.Linq;using System.Reflection;using System.Reflection.Emit;using System.Runtime.Serialization;using UnityEditor;using UnityEngine;
public static class ValidateThirdPersonCinematic {
 static BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 static void Set(object o,string n,object v){o.GetType().GetField(n,F).SetValue(o,v);}
 static object Get(object o,string n){return o.GetType().GetField(n,F).GetValue(o);}
 static void Check(bool ok,string m){if(!ok)throw new Exception(m);}
 public static void Run(){try{
 string root=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
 AppDomain.CurrentDomain.AssemblyResolve+=(s,a)=>{string f=new AssemblyName(a.Name).Name+".dll";foreach(string d in new[]{Path.Combine(root,"build"),"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"})if(File.Exists(Path.Combine(d,f)))return Assembly.LoadFile(Path.Combine(d,f));return null;};
 var asm=Assembly.LoadFile(Path.Combine(root,"build/MMS.Player.Audit.dll"));var game=Assembly.LoadFile(Path.Combine(root,"build/MMS.Game.Audit.dll"));
 var playerType=game.GetType("Player",true);var actor=new GameObject("inactive cinematic player");actor.SetActive(false);var player=actor.AddComponent(playerType);playerType.GetField("main",BindingFlags.Static|BindingFlags.Public).SetValue(null,player);Set(player,"_cinematicModeActive",true);
 var camera=new GameObject("cinematic camera").AddComponent<Camera>();camera.tag="MainCamera";camera.nearClipPlane=.1f;
 var head=new GameObject("animated model head").transform;head.position=Vector3.up*1.6f;
 var type=asm.GetType("MikuPlayerReplacer.MikuPlayerReplacerPlugin",true);var plugin=FormatterServices.GetUninitializedObject(type);
 var paths=Type.GetType("BepInEx.Paths, BepInEx",true);paths.GetField("<BepInExConfigPath>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,Path.Combine(root,"build/runtime-motion-core.cfg"));paths.GetField("<ConfigPath>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,Path.Combine(root,"build"));
 var cfgType=Type.GetType("BepInEx.Configuration.ConfigFile, BepInEx",true);var cfg=Activator.CreateInstance(cfgType,new object[]{Path.Combine(root,"build/cinematic-third-test.cfg"),false,null});var bind=cfgType.GetMethods().First(m=>m.Name=="Bind"&&m.IsGenericMethodDefinition&&m.GetParameters().Length==4&&m.GetParameters()[0].ParameterType==typeof(string)&&m.GetParameters()[3].ParameterType==typeof(string));
 foreach(var pair in new[]{new[]{"_thirdPersonDistance","3"},new[]{"_thirdPersonHeight","0.45"},new[]{"_thirdPersonSide","0.45"}})Set(plugin,pair[0],bind.MakeGenericMethod(typeof(float)).Invoke(cfg,new object[]{"Test",pair[0],float.Parse(pair[1],System.Globalization.CultureInfo.InvariantCulture),"test"}));
 foreach(var pair in new[]{new[]{"_thirdPersonDistance","3"},new[]{"_thirdPersonHeight","0.45"},new[]{"_thirdPersonSide","0.45"}}){var setting=Get(plugin,pair[0]);setting.GetType().GetProperty("Value").SetValue(setting,float.Parse(pair[1],System.Globalization.CultureInfo.InvariantCulture),null);}
 Set(plugin,"_camHits",new RaycastHit[64]);Set(plugin,"_headBone",head);Set(plugin,"_viewMode",1);Set(plugin,"_viewApplied",1);Set(plugin,"_viewBlend",1f);Set(plugin,"_camBaseLocalRot",Quaternion.identity);
 var update=type.GetMethod("UpdateViewCamera",F);
 for(int i=0;i<90;i++){
 head.position=new Vector3(i*.01f,1.6f,0);camera.transform.SetPositionAndRotation(head.position,Quaternion.Euler(10,i*.1f,0));
 update.Invoke(plugin,new object[]{false});Vector3 expected=camera.transform.position;
 Check((int)Get(plugin,"_viewApplied")==1&&(float)Get(plugin,"_viewBlend")>.99f,"Cinematic reset third person");
 Check(Vector3.Distance(camera.transform.position,head.position)>2.5f,"Third-person offset lost");
 update.Invoke(plugin,new object[]{false});Check(Vector3.Distance(expected,camera.transform.position)<.0001f,"Repeated pre-cull accumulates offset");
 }


 Set(plugin,"_viewMode",1);Set(plugin,"_viewApplied",1);Set(plugin,"_viewBlend",1f);Set(plugin,"_camMoved",false);
 foreach(string key in new[]{"_thirdPersonDistance","_thirdPersonHeight","_thirdPersonSide"}){var setting=Get(plugin,key);setting.GetType().GetProperty("Value").SetValue(setting,key=="_thirdPersonDistance"?.2f:0f,null);}
 camera.transform.SetPositionAndRotation(head.position,Quaternion.identity);update.Invoke(plugin,new object[]{false});Check(Mathf.Abs(Vector3.Distance(camera.transform.position,head.position)-1f)<.005f,"Cinematic minimum distance not applied");
 var hatch=GameObject.CreatePrimitive(PrimitiveType.Cube);
 hatch.transform.position=head.position+Vector3.back*.41f;
 hatch.transform.localScale=new Vector3(.52f,1.2f,.16f);Physics.SyncTransforms();
 update.Invoke(plugin,new object[]{false});
 Check(Mathf.Abs(Vector3.Distance(camera.transform.position,head.position)-.35f)<.005f&&Mathf.Abs(camera.transform.position.x-head.position.x)<.005f,"Original obstruction distance was not used");
 UnityEngine.Object.DestroyImmediate(hatch);
 Debug.Log("CINEMATIC_LEGACY_OBSTRUCTION_PASS");
 Set(player,"_cinematicModeActive",false);Set(plugin,"_camMoved",false);
 camera.transform.SetPositionAndRotation(head.position,Quaternion.identity);update.Invoke(plugin,new object[]{false});Check(Mathf.Abs(Vector3.Distance(camera.transform.position,head.position)-1f)<.005f,"0.1.4 normal distance limit not applied");
 Set(plugin,"_viewMode",2);update.Invoke(plugin,new object[]{false});
 Check((int)Get(plugin,"_viewApplied")==1,"0.1.4 rear-to-front transition was bypassed");
 Set(plugin,"_viewMode",1);Set(plugin,"_viewBlend",1f);
 Debug.Log("LEGACY_VIEW_TRANSITION_PASS");
 Set(player,"_cinematicModeActive",true);
 Debug.Log("CLOSE_THIRD_PERSON_PASS normalDistance=1m cinematicDistance=1m");

 var instance=type.GetField("_instanceBox",BindingFlags.Static|BindingFlags.NonPublic);var savedInstance=instance.GetValue(null);instance.SetValue(null,plugin);Set(plugin,"_built",true);var consent=asm.GetType("MikuPlayerReplacer.ConsentGate").GetField("_accepted",BindingFlags.Static|BindingFlags.NonPublic);var savedConsent=consent.GetValue(null);consent.SetValue(null,bind.MakeGenericMethod(typeof(bool)).Invoke(cfg,new object[]{"Test","CinematicTestAccepted",true,"test"}));
 var subObject=new GameObject("inactive Cyclops");subObject.SetActive(false);var sub=subObject.AddComponent(game.GetType("SubRoot"));Set(sub,"isCyclops",true);Set(player,"_currentSub",sub);Set(player,"mode",Enum.Parse(playerType.GetNestedType("Mode"),"LockedPiloting"));Set(plugin,"_viewMode",1);var clamp=type.GetMethod("ClampCyclopsPilotYaw",BindingFlags.Static|BindingFlags.NonPublic);Check((float)clamp.Invoke(null,new object[]{200f,-60f,60f})==170f,"Third-person Cyclops yaw did not expand");Set(plugin,"_viewMode",0);Check((float)clamp.Invoke(null,new object[]{200f,-60f,60f})==60f,"First-person yaw changed");Set(plugin,"_viewMode",1);
 var remoteObject=new GameObject("inactive external camera controller");remoteObject.SetActive(false);var remote=remoteObject.AddComponent(game.GetType("CyclopsExternalCams"));Set(remote,"active",true);var prepare=type.GetMethod("PrepareExternalCyclopsView",BindingFlags.Static|BindingFlags.NonPublic);prepare.Invoke(null,new object[]{remote,true});camera.transform.SetPositionAndRotation(new Vector3(12,30,50),Quaternion.Euler(12,34,0));var remotePosition=camera.transform.position;var remoteRotation=camera.transform.rotation;update.Invoke(plugin,new object[]{false});Check(Vector3.Distance(camera.transform.position,remotePosition)<.0001f&&Quaternion.Angle(camera.transform.rotation,remoteRotation)<.001f,"External camera overridden by model view");type.GetMethod("UpdateVrCamera",F).Invoke(plugin,new object[]{camera});Check(Vector3.Distance(camera.transform.position,remotePosition)<.0001f,"VR anchor overrode external camera");prepare.Invoke(null,new object[]{remote,false});instance.SetValue(null,savedInstance);consent.SetValue(null,savedConsent);Set(player,"_currentSub",null);UnityEngine.Object.DestroyImmediate(remoteObject);UnityEngine.Object.DestroyImmediate(subObject);Debug.Log("CYCLOPS_CAMERA_PASS thirdPersonYaw=170 firstPersonYaw=60 externalTransformPreserved=true VRRemotePreserved=true");
 var headSkin=new GameObject("head visibility").AddComponent<SkinnedMeshRenderer>();Set(plugin,"_headRenderer",headSkin);
 foreach(string key in new[]{"_hideHead","_verbose"})Set(plugin,key,bind.MakeGenericMethod(typeof(bool)).Invoke(cfg,new object[]{"Test",key,key=="_hideHead","test"}));
 Set(plugin,"_headHideDistance",bind.MakeGenericMethod(typeof(float)).Invoke(cfg,new object[]{"Test","HideDistance",.25f,"test"}));
 camera.transform.position=head.position+Vector3.forward*.68f;
 foreach(int view in new[]{1,2}){Set(plugin,"_viewMode",view);foreach(bool vehicle in new[]{false,true}){
 Set(player,"motorMode",Enum.Parse(playerType.GetNestedType("MotorMode"),vehicle?"Vehicle":"Walk"));
 headSkin.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;type.GetMethod("UpdateFirstPersonVisibility",F).Invoke(plugin,null);
 Check(headSkin.enabled&&headSkin.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.On,"Third person cinematic hid a clear head shot");}}
 camera.transform.position=head.position+Vector3.forward*.04f;
 type.GetMethod("UpdateFirstPersonVisibility",F).Invoke(plugin,null);
 Check(headSkin.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.On,"Cinematic hid head in the near test");
 camera.transform.position=head.position+Vector3.forward*.68f;
 type.GetMethod("UpdateFirstPersonVisibility",F).Invoke(plugin,null);
 Check(headSkin.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.On,"Cinematic head remained hidden after clearance");
 Debug.Log("CINEMATIC_HEAD_PRESERVED_PASS");
 UnityEngine.Object.DestroyImmediate(headSkin.gameObject);
 Set(plugin,"_viewMode",0);
 Set(plugin,"_hasModelEyeAnchor",true);
 var eyeLocal=new Vector3(.04f,.07f,.10f);
 Set(plugin,"_modelEyeHeadLocal",eyeLocal);
 var scriptRotation=Quaternion.Euler(18f,35f,12f);
 var scriptPosition=head.position+Vector3.back*.09f;
 camera.transform.SetPositionAndRotation(scriptPosition,scriptRotation);
 for(int i=0;i<3;i++){
  head.rotation=Quaternion.Euler(0f,5f*i,0f);
  update.Invoke(plugin,new object[]{false});
  var expectedEye=head.TransformPoint(eyeLocal)-scriptRotation*Vector3.forward*.02f;
  Check((int)Get(plugin,"_viewApplied")==0,"First person not restored");
  Check(Vector3.Distance(camera.transform.position,expectedEye)<.0001f,"0.1.6 cinematic camera did not follow the model eye");
  Check(Quaternion.Angle(camera.transform.rotation,scriptRotation)<.01f,"First-person eye anchor changed the scripted rotation");
 }
 Set(player,"_cinematicModeActive",false);
 update.Invoke(plugin,new object[]{false});
 Check(Vector3.Distance(camera.transform.position,scriptPosition)<.0001f,"Exiting the cinematic did not restore the game camera");
 Set(player,"_cinematicModeActive",true);
 var externalShot=head.position+Vector3.back*2f;
 camera.transform.SetPositionAndRotation(externalShot,scriptRotation);
 update.Invoke(plugin,new object[]{false});
 Check(Vector3.Distance(camera.transform.position,externalShot)<.0001f,"External cinematic shot was moved to the model eye");
 Set(plugin,"_hasModelEyeAnchor",false);
 camera.transform.SetPositionAndRotation(scriptPosition,scriptRotation);
 update.Invoke(plugin,new object[]{false});
 Check(Vector3.Distance(camera.transform.position,scriptPosition)<.0001f,"Model without eye data changed the cinematic camera");
 Debug.Log("FIRST_PERSON_CINEMATIC_016_PASS");
 CheckFreecamInput(asm,game,type,plugin,actor.transform,camera);
 playerType.GetField("main",BindingFlags.Static|BindingFlags.Public).SetValue(null,null);
 UnityEngine.Object.DestroyImmediate(actor);UnityEngine.Object.DestroyImmediate(camera.gameObject);UnityEngine.Object.DestroyImmediate(head.gameObject);
 Debug.Log("THIRD_PERSON_CINEMATIC_PASS frames=90 scriptedCamera=true animatedPivot=true repeatedCull=true firstPersonRestore=true closeCameraHead=true vehicleCinematicHead=true");EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}

 static void CheckFreecamInput(Assembly mod,Assembly game,Type type,object plugin,Transform actor,Camera camera){
  const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
  var harmonyType=Type.GetType("HarmonyLib.Harmony, 0Harmony",true);
  var harmony=Activator.CreateInstance(harmonyType,new object[]{"mms.freecam.isolation.fixture"});
  var patch=harmonyType.GetMethod("PatchAll",new[]{typeof(Type)});
  foreach(string name in new[]{"MmsFreeCameraPatch","FreecamActorMotorPatch","FreecamActorButtonsPatch","FreecamActorPitchPatch"})
   patch.Invoke(harmony,new object[]{mod.GetType("MikuPlayerReplacer."+name,true)});
  var freecamObject=new GameObject("Inactive freecam test");freecamObject.SetActive(false);
  var freecam=freecamObject.AddComponent(game.GetType("FreecamController",true));
  Set(freecam,"mode",true);
  type.GetField("freeCamera",Static).SetValue(null,freecam);
  type.GetField("_freecamKeepsPlayerMotor",Static).SetValue(null,true);
  var aim=new GameObject("Independent actor view").transform;aim.SetParent(actor,false);aim.localPosition=Vector3.up;
  Set(plugin,"_freecamAim",aim);
  var input=game.GetType("GameInput",true);
  input.GetField("clearInputFrame",Static).SetValue(null,Time.frameCount-1);
  input.GetField("input",Static).SetValue(null,CreateSpectatorTestInput(game.GetType("IGameInput",true),input.GetNestedType("Button")));
  input.GetMethod("UpdateMove",Static).Invoke(null,null);
  var buttons=input.GetNestedType("Button");
  Check(!(bool)input.GetMethod("GetButtonHeld").Invoke(null,new[]{Enum.Parse(buttons,"RightHand")}),"Player still saw spectator buttons");
  var motor=actor.gameObject.AddComponent(game.GetType("GroundMotor",true));
  var motorType=game.GetType("PlayerMotor",true);
  motorType.GetField("movementInputDirection",F).SetValue(motor,Vector3.left);
  motorType.GetField("jumpPressed",F).SetValue(motor,true);
  motorType.GetMethod("Update",F).Invoke(motor,null);
  Check((Vector3)motorType.GetField("movementInputDirection",F).GetValue(motor)==Vector3.zero&&
   !(bool)motorType.GetField("jumpPressed",F).GetValue(motor),"Actor motor still receives camera input");
  Set(freecam,"tr",camera.transform);
  var dummy=new GameObject("Camera input active");
  Set(freecam,"inputDummy",dummy);
  Set(freecam,"t",Time.realtimeSinceStartup-.18f);
  var utils=Assembly.Load("Assembly-CSharp-firstpass").GetType("UWE.Utils",true);
  var cursor=utils.GetProperty("lockCursor",Static);
  cursor.SetValue(null,true);
  if(!(bool)cursor.GetValue(null)){
   var harmonyMethod=harmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod",true);
   var lockPrefix=Activator.CreateInstance(harmonyMethod,new object[]{typeof(ValidateThirdPersonCinematic).GetMethod("LockTestCursor",Static)});
   var patchMethod=harmonyType.GetMethods().First(m=>m.Name=="Patch"&&m.GetParameters().Length>=5);
   var patchArgs=new object[patchMethod.GetParameters().Length];patchArgs[0]=cursor.GetGetMethod();patchArgs[1]=lockPrefix;
   patchMethod.Invoke(harmony,patchArgs);
  }
  var beforePosition=camera.transform.position;
  var beforeRotation=camera.transform.rotation;
  freecam.GetType().GetMethod("Update",F).Invoke(freecam,null);
  Check((beforePosition-camera.transform.position).sqrMagnitude>.000001f&&Quaternion.Angle(beforeRotation,camera.transform.rotation)>1f,
   "Stock Freecam.Update did not move and rotate");
  UnityEngine.Object.DestroyImmediate(dummy);
  var pose=new object[]{Vector3.zero,Quaternion.identity};
  Check((bool)type.GetMethod("TryGetPlayerViewPose",F).Invoke(plugin,pose)&&
   (Vector3)pose[0]==aim.position&&Quaternion.Angle((Quaternion)pose[1],aim.rotation)<.001f,"First person model follows detached camera");
  Set(freecam,"mode",false);
  Check((bool)input.GetMethod("GetButtonHeld").Invoke(null,new[]{Enum.Parse(buttons,"RightHand")}),"Actor tool input not restored");
  UnityEngine.Object.DestroyImmediate(aim.gameObject);UnityEngine.Object.DestroyImmediate(freecamObject);
  Debug.Log("FREECAM_ACTOR_INPUT_PASS cameraMoves=true firstPersonAnchor=true restoresInput=true");
 }

 static object CreateSpectatorTestInput(Type contract,Type buttons){
  var assembly=AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName("MMS.SpectatorTestInput"),AssemblyBuilderAccess.Run);
  var fake=assembly.DefineDynamicModule("Input").DefineType("FixtureInput",TypeAttributes.Public);
  fake.AddInterfaceImplementation(contract);
  foreach(var method in contract.GetMethods()){
   var result=method.ReturnType;
   var body=fake.DefineMethod(method.Name,MethodAttributes.Public|MethodAttributes.Virtual|MethodAttributes.Final,
    result,method.GetParameters().Select(p=>p.ParameterType).ToArray());
   var il=body.GetILGenerator();
   if(method.Name=="GetVector2"){
    var look=il.DefineLabel();var create=il.DefineLabel();
    il.Emit(OpCodes.Ldarg_1);il.Emit(OpCodes.Ldc_I4,Convert.ToInt32(Enum.Parse(buttons,"Move")));il.Emit(OpCodes.Bne_Un_S,look);
    il.Emit(OpCodes.Ldc_R4,0f);il.Emit(OpCodes.Ldc_R4,1f);il.Emit(OpCodes.Br_S,create);
    il.MarkLabel(look);il.Emit(OpCodes.Ldc_R4,8f);il.Emit(OpCodes.Ldc_R4,3f);il.MarkLabel(create);
    il.Emit(OpCodes.Newobj,typeof(Vector2).GetConstructor(new[]{typeof(float),typeof(float)}));
   }else if(method.Name=="GetButtonState"){
    il.Emit(OpCodes.Ldarg_1);il.Emit(OpCodes.Ldc_I4,Convert.ToInt32(Enum.Parse(buttons,"RightHand")));il.Emit(OpCodes.Ceq);
    il.Emit(OpCodes.Ldc_I4_4);il.Emit(OpCodes.Mul);
   }else if(result!=typeof(void)){
    if(result.IsValueType){var empty=il.DeclareLocal(result);il.Emit(OpCodes.Ldloca_S,empty);il.Emit(OpCodes.Initobj,result);il.Emit(OpCodes.Ldloc,empty);}
    else il.Emit(OpCodes.Ldnull);
   }
   il.Emit(OpCodes.Ret);fake.DefineMethodOverride(body,method);
  }
  return Activator.CreateInstance(fake.CreateType());
 }
 static bool LockTestCursor(ref bool __result){__result=true;return false;}
}
