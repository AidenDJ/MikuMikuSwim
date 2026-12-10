using System;using System.IO;using System.Reflection;using UnityEngine;using UnityEditor;
public static class ValidateHairRootFrames{
 public static void Run(){try{
 string root=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
 var asm=Assembly.LoadFile(Path.Combine(root,"build/adaptive-ik/PlayerModelReplacer.dll"));var geometry=asm.GetType("MikuPlayerReplacer.LongHairGeometry");var transport=geometry.GetMethod("TransportUp");var coordinate=geometry.GetMethod("ChainCoordinate");
 Vector3 previous=Vector3.zero;float worst=0;
 for(int pitch=-120;pitch<=120;pitch++){
 var rotation=Quaternion.AngleAxis(pitch,Vector3.right);var up=(Vector3)transport.Invoke(null,new object[]{rotation*Vector3.down,rotation*Vector3.forward,Vector3.down});if(Mathf.Abs(Vector3.Dot(up,Vector3.down))>.0001f||Mathf.Abs(up.magnitude-1)>.0001f)throw new Exception("Invalid frame");if(previous!=Vector3.zero)worst=Mathf.Max(worst,Vector3.Angle(previous,up));previous=up;
 }
 if(worst>2)throw new Exception("Root frame flips at pitch: "+worst);Debug.Log("HAIR_ROOT_PITCH_PASS maxStep="+worst);
 var joints=new[]{Vector3.zero,new Vector3(0,-.1f,0),new Vector3(.02f,-.3f,0)};foreach(float y in new[]{-.01f,-.05f,-.1f,-.2f}){float value=(float)coordinate.Invoke(null,new object[]{new Vector3(0,y,0),joints});if(value<=0||value>2)throw new Exception("Upper hair not assigned to a moving joint interval");Debug.Log("HAIR_ROOT_COORD y="+y+" coordinate="+value);}
 Debug.Log("HAIR_ROOT_FRAMES_ALL_PASS");ValidateUniversalHairGeometry.Run();
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
