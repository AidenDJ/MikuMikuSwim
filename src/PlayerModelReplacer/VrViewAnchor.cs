using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.XR;
#if !ANDROID_PORT
using Valve.VR;
#endif
namespace MikuPlayerReplacer {
 // Offset the tracking space; never replace the headset's local rotation or pose.
 internal sealed class VrTrackingAnchor {
  public Camera Camera;public Transform Offset,OriginalParent;private Vector3 _reference,_lastTracking;private bool _hasReference;
  public void Attach(Camera camera){if(Camera==camera&&Offset!=null&&camera.transform.parent==Offset)return;Detach();Camera=camera;OriginalParent=camera.transform.parent;Offset=new GameObject("MMS_VRTrackingOffset").transform;Offset.gameObject.hideFlags=HideFlags.DontSave;Offset.SetParent(OriginalParent,false);camera.transform.SetParent(Offset,false);_hasReference=false;}
  public void Apply(Vector3 eye,Vector3 tracking,Quaternion trackingFrame){if(Camera==null||Offset==null)return;if(!_hasReference){_reference=tracking;_lastTracking=tracking;_hasReference=true;}else if((tracking-_lastTracking).sqrMagnitude>.25f)_reference+=tracking-_lastTracking;_lastTracking=tracking;Vector3 desired=eye+trackingFrame*(tracking-_reference);Offset.position+=desired-Camera.transform.position;}
  public void Recenter(){_hasReference=false;}
  // MainCameraControl derives the vanilla viewModel position from the camera.
  // Render-only eye correction must not feed back into that source skeleton.
  public void BeginGameFrame(){if(Offset!=null)Offset.localPosition=Vector3.zero;}
  public void Detach(){if(Camera!=null&&Offset!=null&&Camera.transform.parent==Offset)Camera.transform.SetParent(OriginalParent,false);if(Offset!=null)UnityEngine.Object.Destroy(Offset.gameObject);Camera=null;Offset=null;OriginalParent=null;_hasReference=false;}
 }
 public sealed partial class MikuPlayerReplacerPlugin {
  private VrTrackingAnchor _vrViewAnchor;private bool _vrOptionsOwned,_vrSavedCinematics,_vrSavedSkipIntro;private Transform _vrRetainedHead;private Vector3 _vrRetainedEye;private bool _vrRetainedHasEye;
  private void InstallVrPatches(HarmonyLib.Harmony harmony){
#if !ANDROID_PORT
   TryPatch(harmony,typeof(VrGameCameraInputPatch),"MainCameraControl.OnUpdate VR tracking restore");
   TryPatch(harmony,typeof(VrFullCinematicPatch),"GameOptions.GetVrAnimationMode full VR cinematics");
#endif
  }
  internal static void RestoreVrTrackingForGame(){var p=_instanceBox as MikuPlayerReplacerPlugin;if(!ReferenceEquals(p,null)&&p._vrViewAnchor!=null)p._vrViewAnchor.BeginGameFrame();}
  internal static bool VrIsActive {get{try{return XRSettings.enabled||(Camera.main!=null&&Camera.main.stereoEnabled);}catch{return false;}}}
  // VR has no F5. A click of the movement stick (left stick on Xbox/Oculus/Index,
  // right stick click is accepted too) cycles first -> shoulder -> second person.
  private ConfigEntry<bool> _vrStickClickSwitchesView;
  private float _nextVrViewSwitch,_nextVrDeviceRefresh;
  private readonly List<InputDevice> _vrSwitchDevices=new List<InputDevice>();
  private bool _vrStickWasDown;
  // SteamVR/OpenVR legacy controller state: bit 32 is the thumbstick/touchpad
  // click on Vive wands and Index controllers. Unity's XR InputDevices often
  // stay empty under SteamVR, so this is the primary path on PC VR.
  private static bool OpenVrStickDown(){
#if ANDROID_PORT
   return false;
#else
   try{
    var system=OpenVR.System;if(system==null)return false;
    uint index=system.GetTrackedDeviceIndexForControllerRole(ETrackedControllerRole.LeftHand);
    if(index==uint.MaxValue)index=system.GetTrackedDeviceIndexForControllerRole(ETrackedControllerRole.RightHand);
    if(index==uint.MaxValue)return false;
    VRControllerState_t state=default(VRControllerState_t);
    if(!system.GetControllerState(index,ref state))return false;
    return (state.ulButtonPressed&(1UL<<(int)EVRButtonId.k_EButton_Axis0))!=0UL;
   }catch{return false;}
#endif
  }
  private void CheckVrViewSwitch(){
   if(!MasterEnabled)return;
   if(_vrStickClickSwitchesView==null)_vrStickClickSwitchesView=Config.Bind("VR","StickClickSwitchesView",true,
    "In VR, clicking the movement stick cycles the camera view (first / shoulder / second person).");
   if(!_vrStickClickSwitchesView.Value||!VrIsActive)return;
   if(Time.unscaledTime<_nextVrViewSwitch)return;
   bool stickDown=Input.GetKey(KeyCode.JoystickButton8)||Input.GetKey(KeyCode.JoystickButton9)||OpenVrStickDown();
   bool pressed=stickDown&&!_vrStickWasDown;_vrStickWasDown=stickDown;
#if !ANDROID_PORT
   if(!pressed&&Time.unscaledTime>=_nextVrDeviceRefresh){
    _nextVrDeviceRefresh=Time.unscaledTime+2f;
    _vrSwitchDevices.Clear();
    InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.Controller,_vrSwitchDevices);
   }
   if(!pressed)foreach(var device in _vrSwitchDevices)if(device.TryGetFeatureValue(CommonUsages.primary2DAxisClick,out bool down)&&down){pressed=true;break;}
#endif
   if(!pressed)return;
   _nextVrViewSwitch=Time.unscaledTime+.35f;
   CycleCameraView();
  }
  internal static bool FullVrCinematicsRequested{get{var p=_instanceBox as MikuPlayerReplacerPlugin;return !ReferenceEquals(p,null)&&p.MasterEnabled&&VrIsActive;}}
  private void UpdateVrCinematicOptions(){if(MasterEnabled&&VrIsActive){if(!_vrOptionsOwned){_vrSavedCinematics=VROptions.enableCinematics;_vrSavedSkipIntro=VROptions.skipIntro;_vrOptionsOwned=true;}VROptions.enableCinematics=true;VROptions.skipIntro=false;}else if(_vrOptionsOwned){VROptions.enableCinematics=_vrSavedCinematics;VROptions.skipIntro=_vrSavedSkipIntro;_vrOptionsOwned=false;}}
  private void StopVrView(){if(_vrViewAnchor!=null){_vrViewAnchor.Detach();_vrViewAnchor=null;}if(_vrOptionsOwned){VROptions.enableCinematics=_vrSavedCinematics;VROptions.skipIntro=_vrSavedSkipIntro;_vrOptionsOwned=false;}}
  private bool UpdateVrCamera(Camera camera){if(DetachedCamera||ForceFirstPersonCinematic()){if(_vrViewAnchor!=null){_vrViewAnchor.Detach();_vrViewAnchor=null;}return true;}UpdateVrCinematicOptions();if(!MasterEnabled||!VrIsActive){if(_vrViewAnchor!=null){_vrViewAnchor.Detach();_vrViewAnchor=null;}return false;}if(camera==null)return true;
   Transform head=_built?_headBone:_vrRetainedHead;Vector3 local=_built?_modelEyeHeadLocal:_vrRetainedEye;bool hasEye=_built?_hasModelEyeAnchor:_vrRetainedHasEye;if(head==null)return true;
   if(_vrViewAnchor==null){ReleaseCinematicView(camera);_vrViewAnchor=new VrTrackingAnchor();}_vrViewAnchor.Attach(camera);
   #if ANDROID_PORT
   Vector3 tracking=Vector3.zero;
   #else
   Vector3 tracking=InputTracking.GetLocalPosition(XRNode.CenterEye);if(tracking.sqrMagnitude<1e-10f){var alternate=InputTracking.GetLocalPosition(XRNode.Head);if(alternate.sqrMagnitude>1e-10f)tracking=alternate;}
   #endif
   Quaternion frame=_vrViewAnchor.OriginalParent!=null?_vrViewAnchor.OriginalParent.rotation:Quaternion.identity;Vector3 eye=hasEye?head.TransformPoint(local):head.position;
   // VR third person: keep the headset pose but pull the eye back along its
   // gaze, so the player sees the model from outside without losing tracking.
   if(_viewMode!=0){
    float distance=Mathf.Max(1f,_thirdPersonDistance!=null?_thirdPersonDistance.Value:3f);
    float height=_thirdPersonHeight!=null?_thirdPersonHeight.Value:0.45f;
    float side=_thirdPersonSide!=null?_thirdPersonSide.Value:0.45f;
    eye=head.position-camera.transform.forward*distance+Vector3.up*height+camera.transform.right*side;
    _viewApplied=_viewMode;_viewBlend=1f;
   }else{_viewApplied=0;_viewBlend=0;}
   _vrViewAnchor.Apply(eye-camera.transform.forward*.02f,tracking,frame);return true;
  }
 }
 [HarmonyLib.HarmonyPatch(typeof(MainCameraControl),"OnUpdate")]
 internal static class VrGameCameraInputPatch {
  [HarmonyLib.HarmonyPrefix]
  private static void Prefix(){MikuPlayerReplacerPlugin.RestoreVrTrackingForGame();}
 }
 // GameOptions' VR animation mode means simplified/skipped animation, not
 // headset availability. VROptions alone does not change this game's gate.
 [HarmonyLib.HarmonyPatch(typeof(GameOptions),"GetVrAnimationMode")]
 internal static class VrFullCinematicPatch {
  internal static bool AnimationMode(bool original,bool fullCinematics){return original&&!fullCinematics;}
  [HarmonyLib.HarmonyPostfix]
  private static void Postfix(ref bool __result){__result=AnimationMode(__result,MikuPlayerReplacerPlugin.FullVrCinematicsRequested);}
 }
}
