using System;using System.IO;using System.Reflection;using UnityEditor;using UnityEngine;
public static class ValidateHairDynamics
{
 public static void Run(){try{
 string workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
 var asm=Assembly.LoadFile(Path.Combine(workspace,"build/adaptive-ik/PlayerModelReplacer.dll"));var type=asm.GetType("MikuPlayerReplacer.HairDynamics");
 Vector3 reference=Vector3.zero;
 foreach(int fps in new[]{30,60,144}){
 var points=new Vector3[9];var rest=new Vector3[9];var lengths=new float[8];for(int i=0;i<9;i++){rest[i]=new Vector3(i*.05f,-i*.1f,0);points[i]=rest[i];if(i>0)lengths[i-1]=Vector3.Distance(rest[i],rest[i-1]);}
 var state=Activator.CreateInstance(type,new object[]{points,lengths,rest});var step=type.GetMethod("Step");
 for(int frame=0;frame<fps*8;frame++){
 float time=frame/(float)fps;Vector3 anchor=new Vector3(time<2?Mathf.Sin(time*3)*.1f:0,1,0);
 step.Invoke(state,new object[]{points,1f/fps,Matrix4x4.TRS(anchor,Quaternion.identity,Vector3.one),rest[0],9.81f,4f,1.5f,null});
 if(Vector3.Distance(points[0],anchor)>.00001f)throw new Exception("Root detaches");
 for(int i=1;i<9;i++)if(float.IsNaN(points[i].x)||Mathf.Abs(Vector3.Distance(points[i],points[i-1])-lengths[i-1])>.00001f)throw new Exception("Strand stretches or diverges");
 }
 if(fps==30)reference=points[8];else if(Vector3.Distance(reference,points[8])>.04f)throw new Exception("Frame rate changes settling");
 if(points[8].y>.3f)throw new Exception("Hair fails to hang under gravity");
 Debug.Log("HAIR_DYNAMICS_PASS fps="+fps+" tip="+points[8].ToString("F4"));
 }
 var contactPoints=new Vector3[9];var contactRest=new Vector3[9];var contactLengths=new float[8];
 for(int i=0;i<9;i++){contactRest[i]=new Vector3(i*.02f,-i*.1f,0);contactPoints[i]=contactRest[i]+Vector3.up;if(i>0)contactLengths[i-1]=Vector3.Distance(contactRest[i],contactRest[i-1]);}
 var contactState=Activator.CreateInstance(type,new object[]{contactPoints,contactLengths,contactRest});int contacts=0;
 Action floor=()=>{for(int i=1;i<9;i++)if(contactPoints[i].y<.3f){var origin=contactPoints[i-1];float dy=Mathf.Clamp(.3f-origin.y,-contactLengths[i-1],contactLengths[i-1]);contactPoints[i]=origin+new Vector3(Mathf.Sqrt(Mathf.Max(0,contactLengths[i-1]*contactLengths[i-1]-dy*dy)),dy,0);contacts++;}};
 for(int i=0;i<1200;i++){type.GetMethod("Step").Invoke(contactState,new object[]{contactPoints,1f/60,Matrix4x4.Translate(Vector3.up),contactRest[0],9.81f,4f,1.5f,floor});for(int j=1;j<9;j++)if(float.IsNaN(contactPoints[j].x)||Mathf.Abs(Vector3.Distance(contactPoints[j],contactPoints[j-1])-contactLengths[j-1])>.00001f)throw new Exception("Contact solver stretches strand");}
 if(contacts<100)throw new Exception("New solver contact not exercised");
 Debug.Log("HAIR_DYNAMICS_CONTACT_PASS frames=1200 contacts="+contacts);
 Debug.Log("HAIR_DYNAMICS_ALL_PASS");ValidateHairContactMotion.Run();
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
