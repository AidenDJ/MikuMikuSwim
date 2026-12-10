using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace MikuPlayerReplacer
{
 public sealed partial class MikuPlayerReplacerPlugin
 {
    private static FreecamController freeCamera;
    internal static bool FreecamActive => freeCamera != null && freeCamera.GetActive();

    private static bool _freecamKeepsPlayerMotor;
    internal static bool SuppressActorInput => _freecamKeepsPlayerMotor && FreecamActive;
    private Transform _freecamView, _freecamViewParent, _freecamAim;
    internal static Transform FreecamActorAim
    {
        get
        {
            var plugin = _instanceBox as MikuPlayerReplacerPlugin;
            return FreecamActive && !ReferenceEquals(plugin, null) ? plugin._freecamAim : null;
        }
    }
    private Vector3 _freecamLocalPosition;
    private Quaternion _freecamLocalRotation;
    private static float _freecamActorPitch;
    internal static float FreecamActorPitch => _freecamActorPitch;

    internal static void PrepareFreeCamera(FreecamController controller, bool ghostMode)
    {
        if (controller.GetActive()) return;
        freeCamera = controller;
        var plugin = _instanceBox as MikuPlayerReplacerPlugin;
        _freecamKeepsPlayerMotor = !ghostMode && !ReferenceEquals(plugin, null) && plugin.MasterEnabled;
        if (ReferenceEquals(plugin, null)) return;

        var camera = Camera.main;
        var cameraTransform = controller.transform;
        var control = MainCameraControl.main;
        _freecamActorPitch = control ? control.GetCameraPitch() : -Mathf.DeltaAngle(0, cameraTransform.eulerAngles.x);
        var spectatorPosition = cameraTransform.position;
        var spectatorRotation = cameraTransform.rotation;
        int appliedView = plugin._viewApplied;
        float viewBlend = plugin._viewBlend;
        ReleasePlayerCamera();
        plugin._viewApplied = appliedView;
        plugin._viewBlend = viewBlend;
        plugin._freecamView = cameraTransform;
        plugin._freecamViewParent = cameraTransform.parent;
        plugin._freecamLocalPosition = cameraTransform.localPosition;
        plugin._freecamLocalRotation = cameraTransform.localRotation;
                var aim = new GameObject("MMS player aim during freecam") { hideFlags = HideFlags.HideAndDontSave };
        plugin._freecamAim = aim.transform;
        aim.transform.SetParent(Player.main != null ? Player.main.transform : plugin._freecamViewParent, false);
        var actorView = camera != null ? camera.transform : cameraTransform;
        aim.transform.SetPositionAndRotation(actorView.position, actorView.rotation);
        cameraTransform.SetPositionAndRotation(spectatorPosition, spectatorRotation);
    }

    internal static void CompleteFreeCameraToggle(FreecamController controller)
    {
        if (controller.GetActive()) return;
        freeCamera = null;
        _freecamKeepsPlayerMotor = false;
        var plugin = _instanceBox as MikuPlayerReplacerPlugin;
        if (ReferenceEquals(plugin, null)) return;
        var view = plugin._freecamView;
        if (view != null && view.parent == plugin._freecamViewParent)
        {
            view.localPosition = plugin._freecamLocalPosition;
            view.localRotation = plugin._freecamLocalRotation;
        }
        if (plugin._freecamAim != null) Destroy(plugin._freecamAim.gameObject);
        plugin._freecamAim = null;
        plugin._freecamView = plugin._freecamViewParent = null;
        plugin._camMoved = false;
    }

    internal static void EnterFreecamPlayerLock(Player player, Transform parent, bool useAnimation)
    {
        if (!_freecamKeepsPlayerMotor) player.EnterLockedMode(parent, useAnimation);
    }

    internal static bool ExitFreecamPlayerLock(Player player, bool restorePosition, bool force)
        => _freecamKeepsPlayerMotor || player.ExitLockedMode(restorePosition, force);

    private bool TryGetPlayerViewPose(out Vector3 position, out Quaternion rotation)
    {
        if (FreecamActive)
        {
            var aim = _freecamAim;
            position = aim ? aim.position : Vector3.zero;
            rotation = aim ? aim.rotation : Quaternion.identity;
            return aim != null;
        }
        var camera = Camera.main;
        position = camera != null ? camera.transform.position : Vector3.zero;
        rotation = camera != null ? camera.transform.rotation : Quaternion.identity;
        return camera != null;
    }
 }

 [HarmonyPatch(typeof(MainCameraControl), nameof(MainCameraControl.GetCameraPitch))]
 internal static class FreecamActorPitchPatch
 {
    [HarmonyPrefix] private static bool Prefix(ref float __result)
    {
        if (!MikuPlayerReplacerPlugin.SuppressActorInput) return true;
        __result = MikuPlayerReplacerPlugin.FreecamActorPitch;
        return false;
    }
 }

 [HarmonyPatch(typeof(PlayerMotor), "Update")]
 internal static class FreecamActorMotorPatch
 {
    [HarmonyPrefix]
    private static bool Prefix(ref Vector3 ___movementInputDirection, ref bool ___jumpPressed, ref bool ___sprintPressed)
    {
        if (!MikuPlayerReplacerPlugin.SuppressActorInput) return true;
        ___movementInputDirection = Vector3.zero;
        ___jumpPressed = ___sprintPressed = false;
        return false;
    }
 }

 [HarmonyPatch(typeof(FreecamController), "FreecamToggle")]
 internal static class MmsFreeCameraPatch
 {
    [HarmonyPrefix] private static void Prefix(FreecamController __instance, bool ___ghostMode)
        => MikuPlayerReplacerPlugin.PrepareFreeCamera(__instance, ___ghostMode);
    [HarmonyTranspiler] private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var enter = AccessTools.Method(typeof(Player), nameof(Player.EnterLockedMode), new[]{typeof(Transform), typeof(bool)});
        var exit = AccessTools.Method(typeof(Player), nameof(Player.ExitLockedMode), new[]{typeof(bool), typeof(bool)});
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(enter))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(MikuPlayerReplacerPlugin), nameof(MikuPlayerReplacerPlugin.EnterFreecamPlayerLock));
            }
            else if (instruction.Calls(exit))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(MikuPlayerReplacerPlugin), nameof(MikuPlayerReplacerPlugin.ExitFreecamPlayerLock));
            }
            yield return instruction;
        }
    }
    [HarmonyPostfix] private static void Postfix(FreecamController __instance, ref float ___t)
    {
        if (__instance.GetActive()) ___t = Time.realtimeSinceStartup;
        MikuPlayerReplacerPlugin.CompleteFreeCameraToggle(__instance);
    }
 }

 [HarmonyPatch(typeof(SNCameraRoot), "GetAimingTransform")]
 internal static class FreecamActorAimPatch
 {
    [HarmonyPrefix] private static bool Prefix(ref Transform __result)
    {
        var aim = MikuPlayerReplacerPlugin.FreecamActorAim;
        if (aim == null) return true;
        __result = aim;
        return false;
    }
 }

 [HarmonyPatch(typeof(ArmsController), "GetRelativeVelocity")]
 internal static class FreecamArmAimPatch
 {
    private static Transform GetActorAim(SNCameraRoot root)
        => MikuPlayerReplacerPlugin.FreecamActorAim ??
            (MikuPlayerReplacerPlugin.DroneViewActive && Player.main != null ? Player.main.transform : root.GetAimingTransform());

    [HarmonyTranspiler] private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var aim = AccessTools.Method(typeof(SNCameraRoot), "GetAimingTransform");
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(aim))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(FreecamArmAimPatch), nameof(GetActorAim));
            }
            yield return instruction;
        }
    }
 }

 internal sealed class CameraObstructionState {
  float distance=-1,hold,candidate=-1,stable;
  public float Step(float target,float maximum,float dt){target=Mathf.Clamp(target,.02f,Mathf.Max(.02f,maximum));if(distance<0){distance=target;return distance;}dt=Mathf.Clamp(dt,0,.05f);bool obstructed=target<maximum-.025f;if(candidate<0||Mathf.Abs(target-candidate)>.02f){candidate=target;stable=0;}else stable+=dt;if(obstructed&&stable<.25f)hold=.30f;if(target<distance-.015f){distance=target;hold=.30f;}else{if(!obstructed||stable>=.25f)hold=Mathf.Max(0,hold-dt);if(target<distance)distance=target;else if(hold<=0)distance=Mathf.Lerp(distance,target,1-Mathf.Exp(-dt/ .18f));}return Mathf.Min(distance,target);}
 }
}
