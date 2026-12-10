using System;using System.IO;using System.Reflection;using UnityEditor;using UnityEngine;
public static class ValidateHairSurfaceIndex {
 static void Set(object o,string n,object v){o.GetType().GetField(n).SetValue(o,v);}
 public static void Run(){try{string root=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;var asm=Assembly.LoadFile(Path.Combine(root,"build/adaptive-ik/PlayerModelReplacer.dll"));var bt=asm.GetType("MikuPlayerReplacer.PmxRigidBody");var jt=asm.GetType("MikuPlayerReplacer.PmxJoint");var dt=asm.GetType("MikuPlayerReplacer.MmdHairDefinition");var ct=asm.GetType("MikuPlayerReplacer.AuthoredHairCollision");var rng=new System.Random(77013);int tested=0;
 foreach(int shape in new[]{0,1,2})foreach(float size in new[]{1f,50f}){
 var go=new GameObject("surface grid");go.transform.localScale=Vector3.one*1.151f;var head=new GameObject("head_rig").transform;head.SetParent(go.transform,false);var hair=new GameObject("hair").transform;hair.SetParent(head,false);var bodies=Array.CreateInstance(bt,2);
 for(int i=0;i<2;i++){var b=Activator.CreateInstance(bt);Set(b,"Bone",i);Set(b,"Mode",i);Set(b,"Shape",i==0?shape:0);Set(b,"Size",i==0?new Vector3(size,size*2,size):Vector3.one*.1f);Set(b,"Position",Vector3.zero);Set(b,"Rotation",new Vector3(.3f,.4f,.2f));bodies.SetValue(b,i);}
 var definition=Activator.CreateInstance(dt,new object[]{bodies,Array.CreateInstance(jt,0),new[]{0,1},new[]{false,true},new[]{false,false}});var collision=Activator.CreateInstance(ct,new object[]{definition,new[]{head,hair},go.transform});var probe=ct.GetMethod("CreateSurfaceProbe").Invoke(collision,new object[]{new[]{Vector3.one*100}});var pt=probe.GetType();
 for(int pose=0;pose<24;pose++){go.transform.SetPositionAndRotation(new Vector3(-3.2f+pose*.251f,.13f,-.249f),Quaternion.Euler(pose*17,pose*39,-pose*13));ct.GetMethod("Refresh").Invoke(collision,null);pt.GetMethod("RebuildIndex").Invoke(probe,null);
 for(int i=0;i<120;i++){var local=new Vector3((float)rng.NextDouble()-.5f,(float)rng.NextDouble()-.5f,(float)rng.NextDouble()-.5f)*size*.3f;Vector3 world=go.transform.TransformPoint(local);object[] a={0,world,Vector3.zero},b={0,world,Vector3.zero};float indexed=(float)pt.GetMethod("Penetration").Invoke(probe,a),reference=(float)pt.GetMethod("PenetrationReference").Invoke(probe,b);if(Mathf.Abs(indexed-reference)>1e-6f)throw new Exception("Grid dropped contact shape="+shape+" size="+size+" pose="+pose+" depth="+indexed+" reference="+reference);tested++;}
 }
 ((IDisposable)collision).Dispose();UnityEngine.Object.DestroyImmediate(go);
 }
 Debug.Log("HAIR_SURFACE_GRID_ALL_PASS samples="+tested);EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
