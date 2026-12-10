using System;using System.IO;using System.Reflection;using UnityEngine;using UnityEditor;
public static class ValidateHairMediumDynamics {
 static MethodInfo follow;
 static Vector3 Advance(Vector3 v,Vector3 axis,Vector3 flow,float p,float t,float dt){float ep=Mathf.Exp(-p*dt),et=Mathf.Exp(-t*dt);Vector3 along=axis*Vector3.Dot(v,axis);return along*ep+(v-along)*et+(Vector3)follow.Invoke(null,new object[]{flow,axis,ep,et});}
 static void Near(Vector3 a,Vector3 b,string label){float e=Vector3.Distance(a,b);if(float.IsNaN(e)||e>.0001f)throw new Exception(label+" error="+e);}
 public static void Check(){string root=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;AppDomain.CurrentDomain.AssemblyResolve+=(s,a)=>{foreach(string dir in new[]{Path.Combine(root,"build"),"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"}){string f=Path.Combine(dir,new AssemblyName(a.Name).Name+".dll");if(File.Exists(f))return Assembly.LoadFile(f);}return null;};var asm=Assembly.LoadFile(Path.Combine(root,"build/MMS.Player.Audit.dll"));follow=asm.GetType("MikuPlayerReplacer.HairMediumDynamics",true).GetMethod("FollowFlow");
 Vector3 axis=new Vector3(1,2,3).normalized,flow=new Vector3(.2f,-.3f,.5f),start=new Vector3(2,-1,3),relative=start-flow,along=axis*Vector3.Dot(relative,axis);Vector3 expected=flow+along*Mathf.Exp(-6)+(relative-along)*Mathf.Exp(-20);
 foreach(int hz in new[]{45,60,90,144}){Vector3 v=start;for(int i=0;i<hz*2;i++)v=Advance(v,axis,flow,3,10,1f/hz);Near(v,expected,"anisotropic velocity "+hz);}
 Near(Advance(start,axis,flow,0,0,.5f),start,"zero drag");Near(Advance(flow,axis,flow,3,10,.5f),flow,"flow equilibrium");
 Vector3 moving=start;float energy=moving.sqrMagnitude;for(int i=0;i<300;i++){moving=Advance(moving,axis,Vector3.zero,3,10,1f/90);if(moving.sqrMagnitude>energy+1e-6f)throw new Exception("drag injects energy");energy=moving.sqrMagnitude;}
 foreach(float dt in new[]{1f/45,1f/60,1f/90,1f/144})Near(Advance(start*dt,axis,flow*dt,3,10,dt)/dt,Advance(start,axis,flow,3,10,dt),"displacement-history units");
 Debug.Log("HAIR_MEDIUM_ALL_PASS anisotropic flow, 45/60/90/144Hz velocity invariance, equilibrium, passive energy, displacement history");}
 public static void Run(){try{Check();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
 public static void Runtime(){try{Check();ValidateHairRuntimeMotion.Run();}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
