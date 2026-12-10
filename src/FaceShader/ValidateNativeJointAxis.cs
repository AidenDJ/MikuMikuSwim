using System;
using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;
public static class ValidateNativeJointAxis {
 public static void Run(){try{
 int cases=0;
 foreach(bool ownerIsParent in new[]{true,false})foreach(float worldAngle in new[]{0f,73f})foreach(float requested in new[]{45f,-45f}){
 var scene=SceneManager.CreateScene("native joint sign "+cases,new CreateSceneParameters(LocalPhysicsMode.Physics3D));var physics=scene.GetPhysicsScene();
 var a=new GameObject("anchor");var b=new GameObject("child");SceneManager.MoveGameObjectToScene(a,scene);SceneManager.MoveGameObjectToScene(b,scene);
 Quaternion frame=Quaternion.Euler(21,worldAngle,17);a.transform.rotation=b.transform.rotation=frame;
 var fixedBody=a.AddComponent<Rigidbody>();fixedBody.isKinematic=true;var body=b.AddComponent<Rigidbody>();body.useGravity=false;body.solverIterations=16;
 var owner=ownerIsParent?fixedBody:body;var other=ownerIsParent?body:fixedBody;
 var joint=owner.gameObject.AddComponent<ConfigurableJoint>();joint.connectedBody=other;joint.autoConfigureConnectedAnchor=false;joint.anchor=joint.connectedAnchor=Vector3.zero;joint.axis=Vector3.right;joint.secondaryAxis=Vector3.up;
 joint.xMotion=joint.yMotion=joint.zMotion=ConfigurableJointMotion.Locked;joint.angularXMotion=ConfigurableJointMotion.Limited;joint.angularYMotion=joint.angularZMotion=ConfigurableJointMotion.Locked;
 joint.lowAngularXLimit=new SoftJointLimit{limit=-20};joint.highAngularXLimit=new SoftJointLimit{limit=0};joint.projectionMode=JointProjectionMode.PositionAndRotation;joint.projectionAngle=1;
 body.rotation=frame*Quaternion.AngleAxis(requested,Vector3.right);for(int step=0;step<120;step++)physics.Simulate(1f/120);
 float actual=Mathf.DeltaAngle(0,(Quaternion.Inverse(frame)*body.rotation).eulerAngles.x);
 float low=ownerIsParent?-20:0,high=ownerIsParent?0:20;
 Debug.Log("NATIVE_JOINT_SIGN ownerParent="+ownerIsParent+" frame="+worldAngle+" request="+requested+" result="+actual);
 if(actual<low-.6f||actual>high+.6f)throw new Exception("Joint sign incorrect "+actual);
 if(requested>high&&Mathf.Abs(actual-high)>1f||requested<low&&Mathf.Abs(actual-low)>1f)throw new Exception("Joint unexpectedly stuck "+actual);
 UnityEngine.Object.Destroy(a);UnityEngine.Object.Destroy(b);SceneManager.UnloadSceneAsync(scene);cases++;
 }
 foreach(bool ownerIsParent in new[]{true,false}){
 var scene=SceneManager.CreateScene("native drive "+ownerIsParent,new CreateSceneParameters(LocalPhysicsMode.Physics3D));var physics=scene.GetPhysicsScene();var a=new GameObject("drive anchor");var b=new GameObject("drive child");SceneManager.MoveGameObjectToScene(a,scene);SceneManager.MoveGameObjectToScene(b,scene);var anchor=a.AddComponent<Rigidbody>();anchor.isKinematic=true;var child=b.AddComponent<Rigidbody>();child.useGravity=false;child.inertiaTensor=Vector3.one*.01f;child.inertiaTensorRotation=Quaternion.identity;
 var joint=(ownerIsParent?anchor:child).gameObject.AddComponent<ConfigurableJoint>();joint.connectedBody=ownerIsParent?child:anchor;joint.autoConfigureConnectedAnchor=false;joint.xMotion=joint.yMotion=joint.zMotion=ConfigurableJointMotion.Locked;joint.angularYMotion=joint.angularZMotion=ConfigurableJointMotion.Locked;joint.angularXMotion=ConfigurableJointMotion.Free;joint.axis=Vector3.right;joint.secondaryAxis=Vector3.up;joint.rotationDriveMode=RotationDriveMode.XYAndZ;joint.angularXDrive=new JointDrive{positionSpring=1,positionDamper=.2f,maximumForce=100};joint.targetRotation=Quaternion.AngleAxis(10,Vector3.right);
 for(int step=0;step<600;step++)physics.Simulate(1f/120);float angle=Mathf.DeltaAngle(0,child.rotation.eulerAngles.x);float expected=ownerIsParent?10:-10;Debug.Log("NATIVE_JOINT_DRIVE ownerParent="+ownerIsParent+" actual="+angle+" expected="+expected);if(Mathf.Abs(angle-expected)>.5f)throw new Exception("Drive sign invalid");UnityEngine.Object.Destroy(a);UnityEngine.Object.Destroy(b);SceneManager.UnloadSceneAsync(scene);cases++;
 }
 Debug.Log("NATIVE_JOINT_AXIS_ALL_PASS cases="+cases);EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
