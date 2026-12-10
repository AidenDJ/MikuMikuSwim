using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
public static class ValidatePmxRotation {
 public static void Run(){try{
 var workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
 var type=Assembly.LoadFile(Path.Combine(workspace,"build/adaptive-ik/PlayerModelReplacer.dll")).GetType("MikuPlayerReplacer.PmxPhysicsRotation");
 var compose=type.GetMethod("FromGameDegrees");var extract=type.GetMethod("ContinuousAngles");var random=new System.Random(1547);float worst=0;int count=0;
 for(int i=0;i<12000;i++){
 var angle=new Vector3((float)random.NextDouble()*720-360,(float)random.NextDouble()*720-360,(float)random.NextDouble()*720-360);
 if(i<400)angle.y=(i%2==0?90:-90)+(i%5-2)*.0001f;
 var q=(Quaternion)compose.Invoke(null,new object[]{angle});var decoded=(Vector3)extract.Invoke(null,new object[]{q,angle});var restored=(Quaternion)compose.Invoke(null,new object[]{decoded});
 float error=Quaternion.Angle(q,restored);worst=Mathf.Max(worst,error);if(error>.2f)throw new Exception("PMX XYZ roundtrip "+angle+" => "+decoded+" error="+error);count++;
 }
 Debug.Log("PMX_XYZ_ROUNDTRIP_PASS samples="+count+" maxDegrees="+worst);EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
