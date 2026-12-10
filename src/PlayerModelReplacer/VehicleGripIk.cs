using System.Reflection;using UnityEngine;
namespace MikuPlayerReplacer
{
 public sealed partial class MikuPlayerReplacerPlugin
 {
  private static readonly FieldInfo VehicleLeftTarget=typeof(ArmsController).GetField("leftWorldTarget",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
  private static readonly FieldInfo VehicleRightTarget=typeof(ArmsController).GetField("rightWorldTarget",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
  private bool _vehicleHandActive;
  private int _vehicleHandFrame=-1;
  private readonly Transform[] _vehicleGripTargets=new Transform[2];
  private readonly float[] _vehicleGripSeen=new float[2];
  private void ClearVehicleHandState(){foreach(var state in _adaptiveHands)if(state!=null){state.Weight=0;state.HasTwistReference=false;state.PoleValid=state.ElbowPoleValid=false;}for(int i=0;i<2;i++)_vehicleGripTargets[i]=null;_vehicleHandActive=false;_vehicleHandFrame=-1;}
  private static Vector3 ResolveGripElbowPole(int side, Vector3 candidate, Vector3 direction, Quaternion torso, bool seamothGrip)
  {
   if (!seamothGrip) return ConstrainBodyElbowPole(side, candidate, direction, torso);
   // The fixed controls sit ahead of the pilot. Let the elbows hang below the grip line.
   Vector3 outward = side == 0 ? Vector3.left : Vector3.right;
   Vector3 down = Vector3.ProjectOnPlane(torso * Vector3.down, direction);
   Vector3 sideward = Vector3.ProjectOnPlane(torso * outward, direction);
   Vector3 pole = down + sideward * .18f;
   return pole.sqrMagnitude > 1e-8f ? pole.normalized : AnatomicalElbowPole(side, direction, torso);
  }
  private void UpdateVehicleHandIk()
  {
   Player player=Player.main;ArmsController arms=player!=null?player.armsController:null;
   bool vehicle=player!=null&&player.motorMode==Player.MotorMode.Vehicle&&arms!=null&&!PdaInUse()&&!CinematicActive();
   if(!vehicle){if(_vehicleHandActive)ClearVehicleHandState();return;}
   if(!_vehicleHandActive){ClearVehicleHandState();_vehicleHandActive=true;}
   float step=_vehicleHandFrame==Time.frameCount?0f:Time.deltaTime;_vehicleHandFrame=Time.frameCount;
   _adaptiveTorsoFrame=_container!=null?_container.rotation:Quaternion.identity;
   _adaptiveCarryActive=false;
   bool seamothGrip=player.GetVehicle() is SeaMoth;
   for(int side=0;side<2;side++){
    var state=_adaptiveHands[side];if(state==null||state.Hand==null)continue;
    var field=side==0?VehicleLeftTarget:VehicleRightTarget;var target=field!=null?field.GetValue(arms) as Transform:null;if(target!=null){if(_vehicleGripTargets[side]!=target&&(_vehicleGripTargets[side]==null||Vector3.Distance(_vehicleGripTargets[side].position,target.position)>.2f)){state.PoleValid=state.ElbowPoleValid=false;state.HasTwistReference=false;state.Weight=0;}_vehicleGripTargets[side]=target;_vehicleGripSeen[side]=Time.unscaledTime;}else if(Time.unscaledTime-_vehicleGripSeen[side]<.1f)target=_vehicleGripTargets[side];if(target==null){state.Weight=Mathf.MoveTowards(state.Weight,0,step/.15f);if(state.Weight>0)SolveAdaptiveHand(side,state,false,arms,null,true,state.Weight,1f);continue;}
    state.Weight=Mathf.MoveTowards(state.Weight,1f,step/.15f);SolveAdaptiveHand(side,state,true,arms,null,true,state.Weight,state.Weight,target,step,seamothGrip);_vehicleHandActive=true;
   }
  }
 }
}
