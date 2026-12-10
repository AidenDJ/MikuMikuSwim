using System;using System.IO;using System.Reflection;using System.Runtime.Serialization;using UnityEditor;using UnityEngine;
public static class ValidateVrFeedback {
 static Assembly asm;static BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 static object Call(object o,string name,params object[] args){return o.GetType().GetMethod(name,flags).Invoke(o,args);}
 static void Check(bool value,string message){if(!value)throw new Exception(message);}
 public static void Run(){try{
  string root=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
  AppDomain.CurrentDomain.AssemblyResolve+=(s,a)=>{string file=new AssemblyName(a.Name).Name+".dll";foreach(string dir in new[]{Path.Combine(root,"build"),"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"})if(File.Exists(Path.Combine(dir,file)))return Assembly.LoadFile(Path.Combine(dir,file));return null;};
  asm=Assembly.LoadFile(Path.Combine(root,"build/MMS.Player.Audit.dll"));Test();Debug.Log("VR_FEEDBACK_ALL_PASS");EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
 static void Test(){
  var origin=new GameObject("game camera origin").transform;var model=new GameObject("vanilla viewModel").transform;var camera=new GameObject("tracked camera").AddComponent<Camera>();camera.transform.SetParent(origin,false);camera.transform.localPosition=new Vector3(0,1.6f,0);
  var type=asm.GetType("MikuPlayerReplacer.VrTrackingAnchor",true);var rig=Activator.CreateInstance(type,true);var pluginType=asm.GetType("MikuPlayerReplacer.MikuPlayerReplacerPlugin",true);var instance=pluginType.GetField("_instanceBox",BindingFlags.Static|BindingFlags.NonPublic);object previous=instance.GetValue(null);var plugin=FormatterServices.GetUninitializedObject(pluginType);pluginType.GetField("_vrViewAnchor",flags).SetValue(plugin,rig);instance.SetValue(null,plugin);
  try{
   Call(rig,"Attach",camera);var prefix=asm.GetType("MikuPlayerReplacer.VrGameCameraInputPatch",true).GetMethod("Prefix",BindingFlags.Static|BindingFlags.NonPublic);Vector3 neutral=new Vector3(0,1.6f,0);float error=0;
   for(int frame=0;frame<900;frame++){
    origin.position=new Vector3(frame*.01f,Mathf.Sin(frame*.01f)*3,0);origin.rotation=Quaternion.Euler(0,frame*.1f,0);
    Vector3 tracking=neutral+new Vector3(Mathf.Sin(frame*.02f)*.1f,Mathf.Cos(frame*.02f)*.03f,0);camera.transform.localPosition=tracking;Quaternion rotation=Quaternion.Euler(frame%45,frame%90,5);camera.transform.localRotation=rotation;
    prefix.Invoke(null,null);Vector3 raw=camera.transform.position;
    // Match vanilla MainCameraControl: the animated viewModel is placed at
    // forwardReference.position, then the retargeted model supplies its eyes.
    model.position=raw;Vector3 eye=model.position+Vector3.up*.2f;
    Call(rig,"Apply",eye,tracking,origin.rotation);Vector3 reference=frame==0?tracking:neutral+Vector3.up*.03f;Vector3 expected=eye+origin.rotation*(tracking-reference);
    for(int pass=0;pass<3;pass++)Call(rig,"Apply",eye,tracking,origin.rotation);
    error=Mathf.Max(error,Vector3.Distance(camera.transform.position,expected));Check(Quaternion.Angle(camera.transform.localRotation,rotation)<.001f,"Tracking rotation was replaced");Check(error<.0001f,"Camera drift feeds back into vanilla viewModel");
   }
   Call(rig,"Recenter");Call(rig,"BeginGameFrame");Vector3 eyeNow=origin.position+Vector3.up;Call(rig,"Apply",eyeNow,neutral,origin.rotation);Check(Vector3.Distance(camera.transform.position,eyeNow)<.0001f,"Recenter failed");
   Call(rig,"Detach");Check(camera.transform.parent==origin,"Original camera parent not restored");Check(Vector3.Distance(camera.transform.localPosition,neutral+new Vector3(Mathf.Sin(899*.02f)*.1f,Mathf.Cos(899*.02f)*.03f,0))<.0001f,"Headset local pose lost on detach");
   Debug.Log("VR_FEEDBACK_REPLAY_PASS frames=900 repeatedCull=3 parentMotion=true trackedTranslationRotation=retained recenterDetach=pass maxError="+error);
  }finally{instance.SetValue(null,previous);Call(rig,"Detach");UnityEngine.Object.DestroyImmediate(origin.gameObject);UnityEngine.Object.DestroyImmediate(model.gameObject);}
 }
}
