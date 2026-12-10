using System;
using UnityEngine;
namespace MikuPlayerReplacer {
 public sealed partial class MikuPlayerReplacerPlugin {
  private NativePmxHairPhysics _gameNativeHair;
  private bool _useGameNativePmxHair;
  private readonly System.Collections.Generic.HashSet<ClothChain> _gameNativeChains=new System.Collections.Generic.HashSet<ClothChain>();
  private float _nextNativeHairLog;
  private bool _legacyNeedsAuthoredHair=true;
  private bool CanUseGameNativeHair(){
#if ANDROID_PORT
   // The authored PMX joint backend needs ConfigurableJoint.xMotion / angularXMotion
   // and PhysicMaterial; IL2CPP strips those members from this game build, so the
   // joint simulation cannot be configured at all. Keep the managed chains instead.
   return false;
#else
   if(!_imported||_data==null||_data.NativeVrm!=null||_data.MmdHair==null)return false;
   var definition=_data.MmdHair;if(definition.Bodies==null||definition.Joints==null||definition.Joints.Length==0)return false;
   foreach(var body in definition.Bodies)if(body.Mode>0&&body.Bone>=0&&body.Bone<definition.Hair.Length&&definition.Hair[body.Bone])return true;
   return false;
#endif
  }
  private void DisposeGameNativeHair(){_legacyNeedsAuthoredHair=true;_gameNativeChains.Clear();if(_gameNativeHair!=null){_gameNativeHair.Dispose();_gameNativeHair=null;}}
  private void BuildGameNativeHair(Transform[] bones){
   DisposeGameNativeHair();if(!_useGameNativePmxHair||!CanUseGameNativeHair())return;
#if !ANDROID_PORT
   try{
    _gameNativeHair=new NativePmxHairPhysics(_data.MmdHair,bones,_armature,HairProtectionFor(_currentModelId));
    if(_gameNativeHair.DynamicCount==0){DisposeGameNativeHair();return;}
    _gameNativeHair.ConfigureGameplayStability();
    _gameNativeHair.BindBodySurface(_container.GetComponentsInChildren<SkinnedMeshRenderer>(true));
    foreach(var chain in _clothChains)if(chain.Bones!=null&&chain.Bones.Length>0){bool any=false,all=true;foreach(var bone in chain.Bones){bool owned=_gameNativeHair.Owns(bone);any|=owned;all&=owned;}if(any&&(chain.Hair||all))_gameNativeChains.Add(chain);}
    _legacyNeedsAuthoredHair=_clothChains.Exists(chain=>!_gameNativeChains.Contains(chain)&&(chain.Hair||chain.AuthoredClothCollision));
    _hairRigLinks.RemoveAll(link=>OwnsGameHairChain(link.A.Chain)||OwnsGameHairChain(link.B.Chain));
    Logger.LogInfo("Game PMX hair backend="+_gameNativeHair.Revision+" bodies="+_gameNativeHair.DynamicCount+" originalSkinWeights=true isolatedPhysicsScene=true");
   }catch(Exception error){DisposeGameNativeHair();Logger.LogError("Native PMX hair initialization failed; using imported fallback chains: "+error);}
#endif
  }
  private bool OwnsGameHairChain(ClothChain chain){return _gameNativeHair!=null&&chain!=null&&_gameNativeChains.Contains(chain);}
  private void ReapplyGameNativeHair(){
   if(_gameNativeHair==null)return;
#if !ANDROID_PORT
   if(_hairPhysics!=null&&!_hairPhysics.Value)_gameNativeHair.Suspend();else _gameNativeHair.ApplyPose();
#endif
  }
  private void SimulateCloth(float dt){
   SimulateLegacyCloth(dt);if(_gameNativeHair==null||dt<=0)return;
#if !ANDROID_PORT
   if(_hairPhysics!=null&&!_hairPhysics.Value){_gameNativeHair.Suspend();return;}
   long started=System.Diagnostics.Stopwatch.GetTimestamp();
   float water=WaterSurfaceY();bool surface=(_surfacePhysics==null||_surfacePhysics.Value)&&!float.IsNaN(water),dry=surface&&PlayerInDryAir();
   _gameNativeHair.WaterLevel=surface?water:float.NaN;_gameNativeHair.DryInterior=dry;
   _gameNativeHair.WetGravity=Mathf.Max(0,_hairGravity.Value);_gameNativeHair.AirGravity=Mathf.Max(0,_airGravity.Value);_gameNativeHair.WetDrag=Mathf.Max(0,_hairDamping.Value);_gameNativeHair.AirDrag=Mathf.Max(0,_airDamping.Value);
   _gameNativeHair.FlowStrength=Mathf.Max(0,_hairFlow.Value);
   _gameNativeHair.CollisionsEnabled=_hairCollision==null||_hairCollision.Value;
   _gameNativeHair.Simulate(Mathf.Clamp(dt,.001f,1f/15f),!dry);
   foreach(var chain in _gameNativeChains){
    chain.IntegrationStep=dt;
    Array.Copy(chain.Points,chain.Prev,chain.Points.Length);
    for(int i=0;i<chain.Bones.Length;i++)chain.Points[i]=chain.Bones[i].position;
    if(chain.Bones.Length>0){int last=chain.Bones.Length-1;chain.Points[last+1]=chain.Bones[last].position+chain.Bones[last].rotation*chain.RestDirLocal[last]*chain.Length[last];}
   }
   double elapsed=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;_physicsTotalMs+=elapsed;_hairSolveMs+=elapsed;
   if(_verbose.Value&&Time.unscaledTime>=_nextNativeHairLog){_nextNativeHairLog=Time.unscaledTime+2;Logger.LogInfo("Native hair physics: model="+_currentModelId+" nativeMs="+elapsed.ToString("F2")+" totalMs="+_physicsTotalMs.ToString("F2")+" wet="+_gameNativeHair.WetBodies+" air="+_gameNativeHair.AirBodies+" sleep="+_gameNativeHair.SleepingBodies+"/"+_gameNativeHair.DynamicCount+" prone="+_gameNativeHair.ProneBlend.ToString("F2")+" guideJoints="+_gameNativeHair.ProneGuideCount+" limitedLinks="+_gameNativeHair.LimitedHairLinks+" recoveredLinks="+_gameNativeHair.RecoveredHairLinks+" substeps="+_gameNativeHair.LastSubsteps+" waterY="+water.ToString("F3")+" dryInterior="+dry+" adaptiveAir="+_gameNativeHair.AdaptiveAirResponse);}
#endif
  }
 }
}
