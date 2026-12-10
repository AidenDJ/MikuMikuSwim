using System;using System.Collections.Generic;using System.Reflection.Emit;using HarmonyLib;using UnityEngine;
namespace MikuPlayerReplacer {
 public sealed partial class MikuPlayerReplacerPlugin {
  static CyclopsExternalCams externalCyclopsCamera;
  internal static bool ExternalCyclopsView{get{return externalCyclopsCamera!=null&&externalCyclopsCamera.GetActive();}}
  internal static bool IsCyclopsPilot(Player player)
      => player != null && player.currentSub != null && player.currentSub.isCyclops &&
          (player.GetMode() == Player.Mode.Piloting || player.GetMode() == Player.Mode.LockedPiloting);

  private static readonly float[] CyclopsCameraAngles = { 0f, -35f, 35f, -65f, 65f };
  private CameraObstructionState _cyclopsObstruction;
  private int _cyclopsCameraMode, _cyclopsCameraSide, _cyclopsCameraFrame = -1;
  private float _cyclopsCameraAngle;
  private SubRoot _cyclopsCameraSub;

  private Vector3 ConstrainCyclopsCameraOffset(SubRoot sub, int viewMode, Vector3 pivot, Vector3 desired)
  {
      float length = desired.magnitude;
      if (length < .01f) return desired;
      bool reset = _cyclopsObstruction == null || _cyclopsCameraMode != viewMode || _cyclopsCameraSub != sub;
      if (reset)
      {
          _cyclopsCameraMode = viewMode;
          _cyclopsCameraSub = sub;
          _cyclopsCameraSide = 0;
          _cyclopsObstruction = new CameraObstructionState();
      }

      Vector3 axis = sub.transform.up;
      Vector3 direction = desired / length;
      float clearance = ProbeCyclopsCamera(pivot, direction, axis, length);
      float comfortable = Mathf.Min(1.15f, length);
      int preferredSide = 0;
      if (clearance < length - .06f || _cyclopsCameraSide != 0)
      {
          // Compare a small fan instead of a single ray at the trim of a panel.
          // Keep the prior side until another path offers meaningful improvement.
          float best = Mathf.Min(clearance, comfortable);
          float current = best;
          for (int i = 1; i < CyclopsCameraAngles.Length; i++)
          {
              Vector3 alternate = Quaternion.AngleAxis(CyclopsCameraAngles[i], axis) * direction;
              float available = CyclopsCameraClearance(pivot, alternate, length);
              float candidate = Mathf.Min(available, comfortable) - (i > 2 ? .16f : .06f);
              if (i == _cyclopsCameraSide) current = candidate;
              if (candidate > best) { best = candidate; preferredSide = i; }
          }
          float hysteresis = clearance >= length - .06f ? .05f : .16f;
          if (best - current <= hysteresis) preferredSide = _cyclopsCameraSide;
      }

      _cyclopsCameraSide = preferredSide;
      float dt = _cyclopsCameraFrame == Time.frameCount ? 0f : Mathf.Min(.05f, Time.unscaledDeltaTime);
      _cyclopsCameraFrame = Time.frameCount;
      float angle = CyclopsCameraAngles[preferredSide];
      _cyclopsCameraAngle = reset ? angle : Mathf.MoveTowards(_cyclopsCameraAngle, angle, 180f * dt);
      if (Mathf.Abs(_cyclopsCameraAngle) > .01f)
      {
          direction = Quaternion.AngleAxis(_cyclopsCameraAngle, axis) * direction;
          clearance = ProbeCyclopsCamera(pivot, direction, axis, length);
      }
      return direction * _cyclopsObstruction.Step(clearance, length, dt);
  }

  private float ProbeCyclopsCamera(Vector3 pivot, Vector3 direction, Vector3 axis, float length)
  {
      float clearance = CyclopsCameraClearance(pivot, direction, length);
      float margin = Mathf.Min(clearance, 1.2f);
      float left = CyclopsCameraClearance(pivot, Quaternion.AngleAxis(-3f, axis) * direction, margin);
      float right = CyclopsCameraClearance(pivot, Quaternion.AngleAxis(3f, axis) * direction, margin);
      float edge = Mathf.Min(left, right);
      return edge < margin ? edge : clearance;
  }

  private float CyclopsCameraClearance(Vector3 pivot, Vector3 direction, float length)
  {
      int count = Physics.SphereCastNonAlloc(pivot, .10f, direction, _camHits, length, ~0, QueryTriggerInteraction.Ignore);
      float nearest = length;
      for (int i = 0; i < count; i++)
      {
          var hit = _camHits[i];
          if (hit.collider != null && !IsPlayerCollider(hit.collider) && hit.distance < nearest)
              nearest = Mathf.Max(.02f, hit.distance - .035f);
      }
      return nearest;
  }

  internal static float ClampCyclopsPilotYaw(float value,float low,float high){var p=_instanceBox as MikuPlayerReplacerPlugin;var player=Player.main;bool expand=!ReferenceEquals(p,null)&&p.MasterEnabled&&p._built&&p._viewMode!=0&&IsCyclopsPilot(player)&&!ExternalCyclopsView;return Mathf.Clamp(value,expand?-170:low,expand?170:high);}
  internal static void PrepareExternalCyclopsView(CyclopsExternalCams camera,bool active){var p=_instanceBox as MikuPlayerReplacerPlugin;if(active){externalCyclopsCamera=camera;if(!ReferenceEquals(p,null)){if(p._vrViewAnchor!=null){p._vrViewAnchor.Detach();p._vrViewAnchor=null;}if(Camera.main!=null)p.ReleaseCinematicView(Camera.main);}}else if(externalCyclopsCamera==camera)externalCyclopsCamera=null;}
 }
 [HarmonyPatch(typeof(MainCameraControl),"OnUpdate")]
 internal static class CyclopsThirdPersonLookPatch {
  [HarmonyTranspiler]static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source){var list=new List<CodeInstruction>(source);var clamp=AccessTools.Method(typeof(Mathf),"Clamp",new[]{typeof(float),typeof(float),typeof(float)});var yaw=AccessTools.Field(typeof(MainCameraControl),"camRotationX");int count=0;for(int i=0;i+1<list.Count;i++)if(list[i].Calls(clamp)&&list[i+1].opcode==OpCodes.Stfld&&Equals(list[i+1].operand,yaw)){list[i].operand=AccessTools.Method(typeof(MikuPlayerReplacerPlugin),"ClampCyclopsPilotYaw");count++;}if(count!=1)throw new InvalidOperationException("Cyclops yaw clamp pattern changed: "+count);return list;}
 }
 [HarmonyPatch(typeof(CyclopsExternalCams),"SetActive")]
 internal static class CyclopsRemoteViewPatch {[HarmonyPrefix]static void Prefix(CyclopsExternalCams __instance,bool __0){MikuPlayerReplacerPlugin.PrepareExternalCyclopsView(__instance,__0);}}

}
