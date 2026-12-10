using UnityEngine;
namespace MikuPlayerReplacer
{
 internal static class CuffConstraint
 {
  public static void Solve(Vector3[] points,float[] lengths,int end,Vector3 target)
  {
   if(end<1||end>=points.Length)return;Vector3 root=points[0];float reach=0;for(int i=0;i<end;i++)reach+=lengths[i];
   target=root+Vector3.ClampMagnitude(target-root,Mathf.Max(0,reach-.00001f));
   for(int pass=0;pass<8;pass++){
    points[end]=target;
    for(int i=end-1;i>=0;i--){Vector3 axis=points[i]-points[i+1];if(axis.sqrMagnitude>1e-12f)points[i]=points[i+1]+axis.normalized*lengths[i];}
    points[0]=root;
    for(int i=1;i<=end;i++){Vector3 axis=points[i]-points[i-1];if(axis.sqrMagnitude>1e-12f)points[i]=points[i-1]+axis.normalized*lengths[i-1];}
   }
   for(int i=end+1;i<points.Length;i++){Vector3 axis=points[i]-points[i-1];if(axis.sqrMagnitude>1e-12f)points[i]=points[i-1]+axis.normalized*lengths[i-1];}
  }
 }
 public sealed partial class MikuPlayerReplacerPlugin
 {
  private void ConfigureCuffAnchors(Transform[] bones)
  {
   foreach(string side in new[]{"L","R"}){
    Transform elbow=null,hand=null;foreach(var bone in bones){if(bone.name=="elbow_"+side)elbow=bone;if(bone.name=="hand_"+side)hand=bone;}
    if(elbow==null||hand==null)continue;Vector3 axis=hand.position-elbow.position;float squared=axis.sqrMagnitude;if(squared<1e-6f)continue;
    foreach(var chain in _clothChains){if(chain.Hair||chain.Root==null||(chain.Root!=elbow&&!chain.Root.IsChildOf(elbow))||chain.Root==hand||chain.Root.IsChildOf(hand))continue;
     if(Vector3.Dot(chain.Points[0]-elbow.position,axis)/squared>.45f)continue;
     int nearest=-1;float error=.35f;
     for(int i=1;i<chain.Points.Length;i++){Vector3 delta=chain.Points[i]-elbow.position;float t=Vector3.Dot(delta,axis)/squared;float off=(delta-axis*t).sqrMagnitude;if(off>squared*.75f)continue;float e=Mathf.Abs(t-1);if(e<error){error=e;nearest=i;}}
     if(nearest<1)continue;chain.CuffPoint=nearest;chain.CuffHand=hand;chain.CuffForearm=elbow;chain.CuffOffset=elbow.InverseTransformVector(chain.Points[nearest]-hand.position);
    }
   }
  }
 }
}
