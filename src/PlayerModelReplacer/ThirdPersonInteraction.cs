using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
namespace MikuPlayerReplacer
{
    public partial class MikuPlayerReplacerPlugin
    {
        static Transform _interactionAim;
        static readonly RaycastHit[] InteractionHits=new RaycastHit[32];
        internal static Transform InteractionAim()
        {
            var camera=MainCamera.camera;var p=_instanceBox as MikuPlayerReplacerPlugin;
            if(camera==null)return null;
            if(DetachedCamera||ForceFirstPersonCinematic())return camera.transform;
            if(p==null||!p.MasterEnabled||!p._built||p._container==null||!p._container.gameObject.activeInHierarchy||(p._hasModelEyeAnchor&&p._headBone==null)||p._viewApplied!=1||p._viewBlend<.99f||CinematicActive()||p.PdaInUse()||Player.main==null||Player.main.motorMode==Player.MotorMode.Vehicle)return camera.transform;
            if(_interactionAim==null){var go=new GameObject("MMS interaction aim");go.hideFlags=HideFlags.HideAndDontSave;go.transform.SetParent(p._container,false);_interactionAim=go.transform;}
            Vector3 origin=p._hasModelEyeAnchor?p._headBone.TransformPoint(p._modelEyeHeadLocal):p._headSourceBone!=null?p._headSourceBone.position:Player.main.transform.position;
            Vector3 aim=camera.transform.position+camera.transform.forward*100f;float nearest=100f;
            int count=Physics.RaycastNonAlloc(camera.transform.position,camera.transform.forward,InteractionHits,100f,~((1<<LayerID.Trigger)|(1<<LayerID.OnlyVehicle)),QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++){var hit=InteractionHits[i];if(hit.transform==null||hit.transform.IsChildOf(Player.main.transform)||hit.distance>=nearest)continue;nearest=hit.distance;aim=hit.point;}
            Vector3 direction=aim-origin;if(direction.sqrMagnitude<.0001f)direction=camera.transform.forward;
            _interactionAim.SetPositionAndRotation(origin,Quaternion.LookRotation(direction,camera.transform.up));return _interactionAim;
        }
    }
    [HarmonyPatch(typeof(Targeting),"GetTarget",new System.Type[]{typeof(float),typeof(GameObject),typeof(float)},new ArgumentType[]{ArgumentType.Normal,ArgumentType.Out,ArgumentType.Out})]
    internal static class ThirdPersonInteractionPatch
    {
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var list=new List<CodeInstruction>(instructions);
            for(int i=0;i<list.Count;i++)
            {
                if(i+1<list.Count&&list[i].Calls(AccessTools.PropertyGetter(typeof(MainCamera),"camera"))&&list[i+1].Calls(AccessTools.PropertyGetter(typeof(Component),"transform")))
                {var replacement=new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(MikuPlayerReplacerPlugin),"InteractionAim"));replacement.labels.AddRange(list[i].labels);replacement.labels.AddRange(list[i+1].labels);yield return replacement;i++;}
                else yield return list[i];
            }
        }
    }
}
