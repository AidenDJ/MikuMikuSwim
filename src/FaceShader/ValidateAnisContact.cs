using System;using System.IO;using System.Linq;using System.Reflection;using System.Collections;using UnityEditor;using UnityEngine;
[InitializeOnLoad]public static class ValidateAnisContact {
 static BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 static object G(object o,string n){return o.GetType().GetField(n,F).GetValue(o);}
 static void S(object o,string n,object v){o.GetType().GetField(n,F).SetValue(o,v);}
 static ValidateAnisContact(){EditorApplication.playModeStateChanged+=s=>{if(s==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool("AnisContactPending",false)){SessionState.SetBool("AnisContactPending",false);EditorApplication.delayCall+=Test;}};}
 public static void Run(){SessionState.SetBool("AnisContactPending",true);EditorApplication.isPlaying=true;}
 static void Test(){try{
 string root=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
 AppDomain.CurrentDomain.AssemblyResolve+=(s,a)=>{string f=new AssemblyName(a.Name).Name+".dll";foreach(string d in new[]{Path.Combine(root,"build"),"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"})if(File.Exists(Path.Combine(d,f)))return Assembly.LoadFile(Path.Combine(d,f));return null;};
 var asm=Assembly.LoadFile(Path.Combine(root,"build/MMS.Player.Audit.dll"));var reader=asm.GetType("MikuPlayerReplacer.PmxReader",true);var converter=asm.GetType("MikuPlayerReplacer.PmxConverter",true);
 string path=Directory.GetFiles("G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models/胜利女神：妮姬/Nikke-Anis","*.pmx")[0];var src=reader.GetMethod("Read").Invoke(null,new object[]{path});var data=converter.GetMethod("Convert").Invoke(null,new object[]{src,"Nikke-Anis"});var metadata=(IList)G(data,"Bones");
 foreach(bool contacts in new[]{true,false}){
 var node=new GameObject("anis contact fixture");node.transform.localScale=Vector3.one*1.095f;var bones=new Transform[metadata.Count];int head=-1;for(int i=0;i<bones.Length;i++)bones[i]=new GameObject((string)G(metadata[i],"Name")).transform;
 for(int i=0;i<bones.Length;i++){int p=(int)G(metadata[i],"Parent");bones[i].SetParent(p>=0?bones[p]:node.transform,false);bones[i].localPosition=(Vector3)G(metadata[i],"LocalPos");bones[i].localRotation=(Quaternion)G(metadata[i],"LocalRot");bones[i].localScale=(Vector3)G(metadata[i],"LocalScale");if(bones[i].name=="head_rig")head=i;}
 var type=asm.GetType("MikuPlayerReplacer.NativePmxHairPhysics",true);var native=Activator.CreateInstance(type,new object[]{G(data,"MmdHair"),bones,node.transform});S(native,"CollisionsEnabled",contacts);S(native,"DryInterior",true);S(native,"MeasureEveryStep",true);var simulate=type.GetMethod("Simulate");var output=((IEnumerable)G(native,"output")).Cast<object>().ToArray();var all=((IEnumerable)G(native,"bodies")).Cast<object>().ToArray();Quaternion rest=bones[head].localRotation;float peak=0,mean=0;int count=0;float penetration=0;string pair="";
 for(int frame=0;frame<1440;frame++){
  if(frame>=600&&frame<1080){float t=(frame-600)/120f;bones[head].localRotation=rest*Quaternion.Euler(Mathf.Sin(t*2)*75,Mathf.Sin(t*3)*35,0);node.transform.position+=Vector3.forward*(3f/120);}
  simulate.Invoke(native,new object[]{1f/120,false});
  if(frame>1260)foreach(var b in output){var rb=(Rigidbody)G(b,"Rigid");float v=rb.velocity.magnitude;peak=Mathf.Max(peak,v);mean+=v;count++;}
  if(contacts&&(frame==599||frame==1079||frame==1439))foreach(var a in output)foreach(var b in all){if((bool)G(b,"Dynamic"))continue;var ca=(Collider)G(a,"Collider");var cb=(Collider)G(b,"Collider");if(Physics.GetIgnoreCollision(ca,cb))continue;var ra=(Rigidbody)G(a,"Rigid");var rb=(Rigidbody)G(b,"Rigid");Vector3 direction;float distance;if(Physics.ComputePenetration(ca,ra.position,ra.rotation,cb,rb.position,rb.rotation,out direction,out distance)&&distance>penetration){penetration=distance;pair=(string)G(G(a,"Source"),"Name")+"/"+G(G(b,"Source"),"Name");}}
 }
 Debug.Log("ANIS_CONTACT_DIAG contacts="+contacts+" restingMeanSpeed="+mean/Math.Max(1,count)+" restingPeakSpeed="+peak+" maxPenetration="+penetration+" pair="+pair+" rootError="+type.GetProperty("RootLimitErrorDegrees").GetValue(native,null));
 ((IDisposable)native).Dispose();UnityEngine.Object.DestroyImmediate(node);
 }
 Debug.Log("ANIS_CONTACT_DIAG_PASS");EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
