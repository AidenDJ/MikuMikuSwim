using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace MikuPlayerReplacer
{
    public sealed partial class MikuPlayerReplacerPlugin
    {
        private static MapRoomCamera _controlledDrone;
        private static PlayerCinematicController _vehicleDockCinematic;
        private static VehicleDockingBay _approachingDock;
        private static Vehicle _approachingVehicle;

        internal static bool DroneViewActive => _controlledDrone != null;
        internal static bool DetachedCamera => FreecamActive || DroneViewActive || ExternalCyclopsView;

        internal static bool ForceFirstPersonCinematic()
        {
            if (_vehicleDockCinematic != null && _vehicleDockCinematic.cinematicModeActive) return true;
            var pod = EscapePod.main;
            if (pod != null && pod.introCinematic != null && pod.IsPlayingIntroCinematic()) return true;
            var player = Player.main;
            var vehicle = player != null ? player.GetVehicle() : null;
            if (_approachingDock != null && _approachingDock.isActiveAndEnabled &&
                vehicle != null && vehicle == _approachingVehicle) return true;
            return (vehicle is SeaMoth || vehicle is Exosuit) &&
                (!vehicle.playerFullyEntered || CinematicActive() || vehicle is Exosuit exosuit && exosuit.cinematicMode);
        }

        internal static void ReleasePlayerCamera()
        {
            var plugin = _instanceBox as MikuPlayerReplacerPlugin;
            if (ReferenceEquals(plugin, null) || !plugin.MasterEnabled) return;
            if (plugin._vrViewAnchor != null)
            {
                plugin._vrViewAnchor.Detach();
                plugin._vrViewAnchor = null;
            }
            if (Camera.main != null) plugin.ReleaseCinematicView(Camera.main);
        }

        internal static void BeginDroneView(MapRoomCamera drone)
        {
            ReleasePlayerCamera();
            _controlledDrone = drone;
        }

        internal static void EndDroneView(MapRoomCamera drone)
        {
            if (_controlledDrone == drone) _controlledDrone = null;
        }

        internal static void UpdateDockApproach(VehicleDockingBay bay, Vehicle vehicle)
        {
            var player = Player.main;
            if ((vehicle is SeaMoth || vehicle is Exosuit) && player != null && player.GetVehicle() == vehicle)
            {
                if (_approachingDock != bay || _approachingVehicle != vehicle) ReleasePlayerCamera();
                _approachingDock = bay;
                _approachingVehicle = vehicle;
            }
            else if (_approachingDock == bay)
            {
                _approachingDock = null;
                _approachingVehicle = null;
            }
        }

        internal static void StartVehicleDockCinematic(PlayerCinematicController cinematic, Player player)
        {
            if (player != null && player == Player.main)
            {
                ReleasePlayerCamera();
                _vehicleDockCinematic = cinematic;
            }
            cinematic.StartCinematicMode(player);
        }
    }

    [HarmonyPatch(typeof(MapRoomCamera), nameof(MapRoomCamera.ControlCamera))]
    internal static class MapRoomCameraTakeoverPatch
    {
        private static void Prefix(MapRoomCamera __instance) => MikuPlayerReplacerPlugin.BeginDroneView(__instance);
    }

    [HarmonyPatch(typeof(MapRoomCamera), nameof(MapRoomCamera.ExitLockedMode))]
    internal static class MapRoomCameraReleasePatch
    {
        private static void Postfix(MapRoomCamera __instance) => MikuPlayerReplacerPlugin.EndDroneView(__instance);
    }

    [HarmonyPatch(typeof(VehicleDockingBay), "LateUpdate")]
    internal static class VehicleDockCameraPatch
    {
        private static void Prefix(VehicleDockingBay __instance, Vehicle ___interpolatingVehicle)
            => MikuPlayerReplacerPlugin.UpdateDockApproach(__instance, ___interpolatingVehicle);

        private static void Postfix(VehicleDockingBay __instance, Vehicle ___interpolatingVehicle)
        {
            if (___interpolatingVehicle == null) MikuPlayerReplacerPlugin.UpdateDockApproach(__instance, null);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source)
        {
            var original = AccessTools.Method(typeof(PlayerCinematicController), nameof(PlayerCinematicController.StartCinematicMode));
            var replacement = AccessTools.Method(typeof(MikuPlayerReplacerPlugin), nameof(MikuPlayerReplacerPlugin.StartVehicleDockCinematic));
            var instructions = new List<CodeInstruction>(source);
            int sites = 0;
            foreach (var instruction in instructions)
            {
                if (!instruction.Calls(original)) continue;
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
                sites++;
            }
            if (sites != 2) throw new System.InvalidOperationException("Expected both vehicle docking cinematic calls, found " + sites);
            return instructions;
        }
    }
}
