using System;using System.IO;using System.Reflection;using UnityEngine;using UnityEditor;
public static class ValidateHairVelocityEnergy
{
 public static void Run(){try{
  string workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;var asm=Assembly.LoadFile(Path.Combine(workspace,"build/adaptive-ik/PlayerModelReplacer.dll"));var project=asm.GetType("MikuPlayerReplacer.HairVelocityConstraint",true).GetMethod("Project");
  Vector3[] corner={Vector3.zero,new Vector3(0,-.1f,0),new Vector3(.1f,-.1f,0)};Vector3[] velocity={Vector3.zero,Vector3.right,Vector3.zero};project.Invoke(null,new object[]{corner,velocity,2});if(Energy(velocity)>.50001)throw new Exception("Shoulder bend gained kinetic energy");
  var damp=asm.GetType("MikuPlayerReplacer.HairVelocityConstraint",true).GetMethod("DampBends");
  var random=new System.Random(1994);double worst=0;for(int trial=0;trial<400;trial++){var points=new Vector3[12];var v=new Vector3[12];v[0]=new Vector3(.03f,-.02f,.05f);for(int i=1;i<points.Length;i++){points[i]=points[i-1]+new Vector3((float)random.NextDouble()-.5f,-.1f,(float)random.NextDouble()-.5f);v[i]=v[0]+new Vector3((float)random.NextDouble()-.5f,(float)random.NextDouble()-.5f,(float)random.NextDouble()-.5f);}double before=Energy(v);project.Invoke(null,new object[]{points,v,3});damp.Invoke(null,new object[]{points,v,.12f});double after=Energy(v);worst=Math.Max(worst,after-before);if(after>before+before*1e-5+1e-8)throw new Exception("Constraint injects energy on a curved chain: "+before+" -> "+after);}
  Debug.Log("HAIR_VELOCITY_ENERGY_PASS cases=401 maxEnergyIncrease="+worst);EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
 static double Energy(Vector3[] v){double e=0;for(int i=1;i<v.Length;i++)e+=(v[i]-v[0]).sqrMagnitude;return e;}
}
