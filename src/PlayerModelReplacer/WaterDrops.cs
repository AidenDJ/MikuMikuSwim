using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.Rendering;

namespace MikuPlayerReplacer
{
    // Shared by the game and the standalone Water Lab.
 internal sealed class BodyWaterDrops:IDisposable
 {
  private const int AttachedDropCapacity=288;
  private readonly ResidualWaterTrails residualTrails=new ResidualWaterTrails();
  private int DropLimit=>LabAttachedMode?AttachedDropCapacity:drops.Length;
  public readonly SkinnedMeshRenderer Source;
  struct Sample {public Transform Bone;public SurfaceDrainage Graph;public SurfaceDrainage.Track Route,OutletRoute;public int Vertex,Face;public Vector3 Local,LocalNormal;public float Wet,Contact,ExitAge,SurfaceWet;public Vector3 Previous,Velocity,Acceleration,ImmersedVelocity,ExitVelocity;public bool Tracked,Hair,ExitLoaded;public float Reservoir,Area,Capacity,WaterVolume,MobileVolume;}
  struct Drop {public SurfaceDrainage Graph;public SurfaceDrainage.Track Route;public bool Released;public int Sample;public Vector3 Position,Velocity,Trace,BodyTrace;public float Age,Attached,Size,StepCredit;public bool Active;}
  sealed class Stream {public SurfaceDrainage FeedGraph;public SurfaceDrainage.Track Feed;public Vector3 LastFeed;public bool HasFeed;public LineRenderer Line;public WaterStreamTube Tube;public int Sample,Slot;public bool Sheet;public float Age,Duration;public Vector3 Velocity;public float GroundCredit,EmitCredit;public int Count;public readonly Vector3[] Parcels=new Vector3[7],Speeds=new Vector3[7];public readonly float[] Volumes=new float[7];}
  public int AttachedDrops{get;private set;}public int SlidingDrops{get;private set;}public int WetContactCount => 0;bool labAreaConfigured,labMeshConfigured;bool bulkWindow;float remainingVolume,availableVolume,dischargeVolume;public float HairWetness{get{float volume=0,capacity=0;foreach(var s in samples)if(s.Hair){volume+=s.WaterVolume;capacity+=s.Capacity;}return Mathf.Clamp01((capacity>0?volume/capacity:ReservoirWetness)*8);}}public float WaterVolume{get{return remainingVolume;}}public float AbsorbedVolume{get;private set;}public float EmittedVolume{get;private set;}public float EvaporatedVolume{get;private set;}Sample[] samples;readonly Drop[] drops=new Drop[1024];readonly ParticleSystem.Particle[] particles=new ParticleSystem.Particle[1024];readonly Stream[] streams=new Stream[16];
  ParticleSystemRenderer dropRenderer;readonly MaterialPropertyBlock dropLighting=new MaterialPropertyBlock();Mesh dropMesh;GameObject root;ParticleSystem system;Material material,streamMaterial;WetSurfaceFilm film;WetGroundPuddles puddles;LocalWaterFluid fluid;float fluidCredit;readonly List<SurfaceDrainage> graphs=new List<SurfaceDrainage>();int groundCursor;readonly List<SurfaceFlowStamp> localMoisture=new List<SurfaceFlowStamp>();readonly List<SurfaceFlowStamp> surfaceStamps=new List<SurfaceFlowStamp>();readonly System.Random random=new System.Random();Vector3 previous,lastRootVelocity;float credit,streamCredit,drainTime;int cursor,streamCursor;bool wasDryInterior;bool sceneCopyOwned;SurfaceWaterRibbons surfaceRibbons;WaterStreamBatch streamBatch;WaterEnvironment streamEnvironment;float surfaceMoisture,routeCredit;public float ReservoirWetness{get;private set;}public float SurfaceMoisture{get{return surfaceMoisture;}}
  public string FloorPhases{get{return puddles.VisibilityMs.ToString("F2")+"/"+puddles.PrepareMs.ToString("F2")+"/"+puddles.TransportMs.ToString("F2")+"/"+puddles.UploadMs.ToString("F2")+"/"+puddles.DisplayMs.ToString("F2");}}public float FluidBuildCpuMs{get{return fluid.BuildCpuMs;}}public int FluidParticles{get{return fluid!=null?fluid.Count:0;}}public int FluidTriangles{get{return fluid!=null?fluid.Triangles:0;}}public int ActiveGroundPuddles{get{return puddles.ActiveCount;}}public int RejectedGroundImpacts{get{return puddles.BudgetRejected;}}public float DropCpuMs{get;private set;}public float FilmCpuMs{get;private set;}public float CpuMs{get;private set;}public float PeakCpuMs{get;private set;}public float FloorCpuMs{get;private set;}public int SurfaceOutlets{get;private set;}public int GroundPuddles{get{return puddles.Count;}}public int GroundImpacts{get{return puddles.Impacts;}}
  float submergedFloorCredit;public bool GameSubmerged,RenderAnimatedOcean;public bool LabWetCoatEnabled=true,LabShowAttached=true,LabShowFree=true;public float LabDropScale=2.2f;public bool LabAttachedMode;public bool ShowSurface=false,ShowJets=true,ShowDrops=true,ShowPuddles=true;
  public int SampleCount{get{return samples.Length;}}public int ActiveCount{get;private set;}public int TotalEmitted{get;private set;}public int ActiveStreams{get;private set;}public int SurfaceStreams{get;private set;}public int TotalStreams{get;private set;}public float Wetness{get;private set;}public int SurfaceFlowCount{get{return LabAttachedMode?surfaceRibbons.Count:(ShowSurface?surfaceStamps.Count:0);}}
  public int WetDrawCalls{get{return film.DrawCalls;}}public int FilmSurfaces{get{return film.SurfaceCount;}}public string FilmState{get{return film.VisibleSurfaces+"/"+film.SurfaceCount+" flows="+film.RenderedFlows+" ibl="+film.ReflectedSurfaces;}}
  public BodyWaterDrops(SkinnedMeshRenderer source):this(source,new[]{source}){}
  public BodyWaterDrops(SkinnedMeshRenderer source,SkinnedMeshRenderer[] skins):this(source,skins,false){}
  public BodyWaterDrops(SkinnedMeshRenderer source,SkinnedMeshRenderer[] skins,bool deferPreparation)
   :this(source,skins,deferPreparation,null){}
  readonly bool ownsGround;
  public BodyWaterDrops(SkinnedMeshRenderer source,SkinnedMeshRenderer[] skins,bool deferPreparation,WetGroundPuddles ground){
   Source=source;previous=source.transform.position;preparingSkins=skins;samples=new Sample[0];geometryPreparation=PrepareGeometry();if(!deferPreparation)while(!geometryPrepared){if(!geometryPreparation.MoveNext())geometryPrepared=true;}
   // Validate bundled shaders before allocating renderers; never use a stripped
   // game shader or silently fall back to Unity's magenta error material.
   material=new Material(WaterEffectShaders.Drop){name="MMS_ClearWaterDrops"};material.SetColor("_Color",new Color(1,1,1,.95f));
   streamMaterial=new Material(material){name="MMS_RefractingRivulets"};streamMaterial.SetFloat("_Rivulet",1);
   film=new WetSurfaceFilm(skins);Transform waterOwner=source.transform;if(source.rootBone!=null)for(var t=source.transform;t!=null;t=t.parent)if(source.rootBone.IsChildOf(t)){waterOwner=t;break;}ownsGround=ground==null;puddles=ground??new WetGroundPuddles(waterOwner);
   root=new GameObject("MMS_ExitWaterEffects");root.layer=source.gameObject.layer;root.hideFlags=HideFlags.DontSave;
   system=root.AddComponent<ParticleSystem>();var main=system.main;main.playOnAwake=false;main.loop=true;main.startSize3D=true;main.maxParticles=1024;main.simulationSpace=ParticleSystemSimulationSpace.World;main.simulationSpeed=0;
   var emission=system.emission;emission.enabled=false;var shape=system.shape;shape.enabled=false;var renderer=system.GetComponent<ParticleSystemRenderer>();renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.renderMode=ParticleSystemRenderMode.Billboard;renderer.maxParticleSize=.024f;renderer.minParticleSize=.0007f;renderer.sharedMaterial=material;
   dropRenderer=system.GetComponent<ParticleSystemRenderer>();streamEnvironment=new WaterEnvironment(source.transform);streamBatch=new WaterStreamBatch(root.transform,streamMaterial,root.layer,streamEnvironment,streams.Length);for(int i=0;i<streams.Length;i++){var go=new GameObject("MMS_ThinRivulet");go.layer=root.layer;go.transform.SetParent(root.transform,false);var line=go.AddComponent<LineRenderer>();line.sharedMaterial=streamMaterial;line.useWorldSpace=true;line.positionCount=8;line.widthMultiplier=.005f;line.numCapVertices=2;line.shadowCastingMode=ShadowCastingMode.Off;line.receiveShadows=false;line.startColor=new Color(1,1,1,.95f);line.endColor=new Color(1,1,1,0);line.enabled=false;line.forceRenderingOff=true;streams[i]=new Stream{Line=line,Tube=new WaterStreamTube(root.transform,streamMaterial,root.layer,streamEnvironment,streamBatch,i),Slot=i,Sample=-1};}
   fluid=new LocalWaterFluid(root.transform,streamMaterial,root.layer,streamEnvironment);surfaceRibbons=new SurfaceWaterRibbons(root.transform,streamMaterial,root.layer,streamEnvironment);int mask=1;foreach(var skin in skins)mask|=1<<skin.gameObject.layer;WaterSceneCopy.Acquire(mask);sceneCopyOwned=true;system.Play();
  }
  readonly SkinnedMeshRenderer[] preparingSkins;System.Collections.IEnumerator geometryPreparation;bool geometryPrepared;
  public bool PrepareNext(){if(!geometryPrepared){if(!geometryPreparation.MoveNext())geometryPrepared=true;return false;}foreach(var graph in graphs)if(!graph.Ready)return false;return film.PrepareNext();}
  System.Collections.IEnumerator PrepareGeometry(){
var points=new List<Sample>();int allocation=Mathf.Clamp(64/Mathf.Max(1,preparingSkins.Length),6,48);
   foreach(var skin in preparingSkins){if(!skin)continue;var mesh=skin.sharedMesh;if(mesh==null||!mesh.isReadable)continue;var vertices=mesh.vertices;var normals=mesh.normals;var weights=mesh.boneWeights;var binds=mesh.bindposes;var bones=skin.bones;var graph=new SurfaceDrainage(skin);graphs.Add(graph);var triangles=mesh.triangles;var faces=graph.SeedFaces(allocation);float area=0;Vector3 scale=skin.transform.lossyScale;for(int t=0;t+2<triangles.Length;t+=3)area+=Vector3.Cross(Vector3.Scale(vertices[triangles[t+1]]-vertices[triangles[t]],scale),Vector3.Scale(vertices[triangles[t+2]]-vertices[triangles[t]],scale)).magnitude*.5f;float sampleArea=area/Mathf.Max(1,faces.Length);
    for(int i=0;i<faces.Length&&points.Count<64;i++){int face=faces[i],v=triangles[face*3];if(v>=weights.Length)continue;var w=weights[v];int b=w.boneIndex0;float weight=w.weight0;if(w.weight1>weight){b=w.boneIndex1;weight=w.weight1;}if(w.weight2>weight){b=w.boneIndex2;weight=w.weight2;}if(w.weight3>weight)b=w.boneIndex3;Vector3 p=(vertices[v]+vertices[triangles[face*3+1]]+vertices[triangles[face*3+2]])/3;bool valid=b>=0&&b<bones.Length&&b<binds.Length&&bones[b]!=null;points.Add(new Sample{Area=sampleArea,Capacity=sampleArea*.00034f,Graph=graph,Vertex=v,Face=face,Bone=valid?bones[b]:skin.transform,Local=valid?binds[b].MultiplyPoint3x4(p):p,ExitAge=100});}

    samples=points.ToArray();yield return null;
   }
   samples=points.ToArray();

  }
  static void SetWaterPlane(Material m,float water,bool dry){m.SetFloat("_WaterClip",1);m.SetFloat("_WaterY",float.IsNaN(water)?-100000:water);m.SetFloat("_DryInterior",dry||float.IsNaN(water)?1:0);}
  float Rand(float a,float b){return a+(b-a)*(float)random.NextDouble();}
  float DropSize(){float pick=(float)random.NextDouble();return pick<.8f?Rand(.0015f,.0035f):pick<.99f?Rand(.0035f,.006f):Rand(.006f,.009f);}
  public void InvalidateVisibility(){film.InvalidateVisibility();}
  public void SetHairSource(SkinnedMeshRenderer hair){film.HairSource=hair;}
  public void RefreshCameraVisibility(){film.RefreshCameraVisibility();}
  public void SetReceiverExclusion(Transform actor){puddles.ActorModel=actor;}
  public bool TraceFootprint(ModelSole sole,float wetness,float waterline)=>ShowPuddles&&puddles.TraceFootprint(sole,wetness,waterline);

  int bodyContactCursor;
  int FindFreeDrop(int limit)
  {
   for(int scan=0;scan<limit;scan++)
   {
    int candidate=(emitCursor++ & int.MaxValue)%limit;
    if(!drops[candidate].Active)return candidate;
   }
   return -1;
  }

  bool AttachToBody(ref Drop drop,Vector3 from,Vector3 to,float water,bool interior)
  {
   float fraction=1.00001f;
   SurfaceDrainage receiver=null;
   int face=-1;
   Vector3 barycentric=Vector3.zero;
   foreach(var graph in graphs)
   {
    int skip=graph==drop.Graph&&drop.Route!=null?drop.Route.Face:-1;
    if(!graph.TraceContact(from,to,skip,ref fraction,out int hitFace,out var hitBarycentric))continue;
    receiver=graph;face=hitFace;barycentric=hitBarycentric;
   }
   if(receiver==null||(!interior&&!float.IsNaN(water)&&Vector3.Lerp(from,to,fraction).y<water-.025f))return false;
   drop.Graph=receiver;
   drop.Route=receiver.StartAt(face,barycentric,drop.Size*.5f,Rand(0,6.283185f),drop.Velocity*.45f);
   drop.Released=false;
   drop.Position=drop.Route.Position+drop.Route.Normal*(DropDisplaySize(drop).y*.30f);
   drop.BodyTrace=drop.Trace=drop.Position;
   drop.Attached=0;
   drop.Age=drop.StepCredit=0;
   return true;
  }

  bool CatchParcel(Stream stream,int index,Vector3 from,float water,bool interior)
  {
   var drop=new Drop{Active=true,Released=true,Sample=stream.Sample,Graph=stream.FeedGraph,Route=stream.Feed,
    Size=Diameter(stream.Volumes[index]),Velocity=stream.Speeds[index]};
   if(!AttachToBody(ref drop,from,stream.Parcels[index],water,interior))return false;
   int slot=FindFreeDrop(DropLimit);
   if(slot<0)return false;
   drops[slot]=drop;
   stream.Count--;
   for(int i=index;i<stream.Count;i++)
   {
    stream.Parcels[i]=stream.Parcels[i+1];stream.Speeds[i]=stream.Speeds[i+1];stream.Volumes[i]=stream.Volumes[i+1];
   }
   return true;
  }
  public void BindHair(Func<Transform,bool> owns){for(int i=0;i<samples.Length;i++){samples[i].Hair=owns!=null&&owns(samples[i].Bone);samples[i].Capacity=samples[i].Area*(samples[i].Hair?.00068f:.00034f);}}
  void Fill(int i,float amount){float next=Mathf.Max(samples[i].WaterVolume,samples[i].Capacity*Mathf.Clamp01(amount));float gain=next-samples[i].WaterVolume;samples[i].WaterVolume=next;remainingVolume+=gain;AbsorbedVolume+=gain;samples[i].Reservoir=next/Mathf.Max(1e-10f,samples[i].Capacity);}
  static float Volume(float diameter){return MmsMath.PI/6*diameter*diameter*diameter;}
  static float Diameter(float volume){return Mathf.Pow(Mathf.Max(0,volume)*6/MmsMath.PI,1f/3);}
  bool Spend(int source,float volume,bool bulk=false){float reserve=!bulk&&bulkWindow?Mathf.Min(LocalWaterFluid.BurstVolume,availableVolume*.4f):0;if(volume<=0||availableVolume<volume||dischargeVolume-reserve<volume)return false;float left=volume;float take=Mathf.Min(left,samples[source].MobileVolume);samples[source].WaterVolume-=take;samples[source].MobileVolume-=take;left-=take;float needed=left,pool=Mathf.Max(1e-12f,availableVolume-take);for(int i=0;i<samples.Length&&left>1e-12f;i++)if(i!=source&&samples[i].Contact==0){take=Mathf.Min(left,Mathf.Min(samples[i].MobileVolume,needed*samples[i].MobileVolume/pool));samples[i].WaterVolume-=take;samples[i].MobileVolume-=take;left-=take;}float actual=volume-left;remainingVolume=Mathf.Max(0,remainingVolume-actual);availableVolume=Mathf.Max(0,availableVolume-actual);dischargeVolume=Mathf.Max(0,dischargeVolume-actual);EmittedVolume+=actual;return true;}
  public void Soak(float wet){for(int i=0;i<samples.Length;i++){samples[i].Wet=Mathf.Max(samples[i].Wet,Mathf.Clamp01(wet));Fill(i,wet);samples[i].SurfaceWet=Mathf.Max(samples[i].SurfaceWet,wet);samples[i].ExitAge=(1-Mathf.Clamp01(wet))*18;}ReservoirWetness=Mathf.Max(ReservoirWetness,wet);Wetness=Mathf.Max(Wetness,wet);surfaceMoisture=Mathf.Max(surfaceMoisture,wet);}
  public void Step(float dt,float water,bool dryInterior,Camera camera){long start=System.Diagnostics.Stopwatch.GetTimestamp();try{StepCore(dt,water,dryInterior,camera);}finally{float elapsed=(float)((System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency);CpuMs=Mathf.Lerp(CpuMs,elapsed,.05f);PeakCpuMs=Mathf.Max(elapsed,PeakCpuMs*.995f);}}
  int emitCursor;float filmCredit,dormantFloorTime; bool dryRigHidden;
  Bounds WaterContactBounds(float water)
  {
   Bounds bounds=Source.bounds;
   if(water<bounds.min.y-3f||water>bounds.max.y+3f)return bounds;
   foreach(var skin in preparingSkins)
    if(skin&&skin!=Source&&skin.gameObject.activeInHierarchy)bounds.Encapsulate(skin.bounds);
   return bounds;
  }
  void StepFloor(float dt){long start=System.Diagnostics.Stopwatch.GetTimestamp();puddles.Step(dt);FloorCpuMs=Mathf.Lerp(FloorCpuMs,(float)((System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency),.05f);}
  void StepCore(float dt,float water,bool dryInterior,Camera camera){
   if(Source==null||system==null||dt<=0)return;ShowSurface=LabAttachedMode;film.LocalWetOnly=LabAttachedMode;film.BaseWet=0;if(LabAttachedMode&&!labAreaConfigured){float area=0;foreach(var sample in samples)area+=sample.Area;float scale=Mathf.Min(1,2.5f/Mathf.Max(.001f,area));for(int q=0;q<samples.Length;q++){float oldCapacity=samples[q].Capacity,oldVolume=samples[q].WaterVolume;samples[q].Area*=scale;samples[q].Capacity=samples[q].Area*(samples[q].Hair?.00008f:.00005f);samples[q].WaterVolume*=samples[q].Capacity/Mathf.Max(1e-12f,oldCapacity);remainingVolume+=samples[q].WaterVolume-oldVolume;AbsorbedVolume+=samples[q].WaterVolume-oldVolume;}labAreaConfigured=true;}if(LabAttachedMode){surfaceRibbons.SurfaceScale=.52f;surfaceRibbons.OffsetCorrection=-.0012f;}if(LabAttachedMode&&!labMeshConfigured){var renderer=system.GetComponent<ParticleSystemRenderer>();renderer.renderMode=ParticleSystemRenderMode.Mesh;dropMesh=CreateDropMesh();renderer.mesh=dropMesh;material.SetFloat("_Rivulet",2);material.SetFloat("_LabClear",1);streamMaterial.SetFloat("_LabClear",1);labMeshConfigured=true;}float elapsedDt=dt;dt=Mathf.Min(dt,.05f);Bounds contactBounds=!dryInterior&&!float.IsNaN(water)&&!GameSubmerged?WaterContactBounds(water):default(Bounds);bool collisions=dryInterior||float.IsNaN(water)||(!GameSubmerged&&contactBounds.max.y>water+.02f);fluid.CollisionEnabled=collisions;Vector3 current=Source.transform.position;bool teleport=(current-previous).sqrMagnitude>64;Vector3 velocity=teleport?Vector3.zero:Vector3.ClampMagnitude((current-previous)/dt,5);previous=current;lastRootVelocity=velocity;
   if(LabAttachedMode && !GameSubmerged && (dryInterior||float.IsNaN(water)||water<=-999f||contactBounds.min.y>water+.03f)
      && Wetness<=.0001f && ReservoirWetness<=.0001f && AttachedDrops==0
      && ActiveCount==0 && ActiveStreams==0 && fluid.Count==0 && !residualTrails.HasMarks){
     if(!dryRigHidden){localMoisture.Clear();surfaceMoisture=0;for(int i=0;i<samples.Length;i++)samples[i].SurfaceWet=0;film.Visible=false;film.Step(0,water,dryInterior,drainTime);surfaceRibbons.Begin();surfaceRibbons.End(false);dryRigHidden=true;}
     if(puddles.Count>0){dormantFloorTime+=elapsedDt;if(dormantFloorTime>=.20f){puddles.Visible=ShowPuddles;StepFloor(dormantFloorTime);dormantFloorTime=0;}}
     WaterSceneCopy.Active=puddles.HasVisibleWater;return;
   }
   dryRigHidden=false;if(dormantFloorTime>0){StepFloor(dormantFloorTime);dormantFloorTime=0;}
   if(LabAttachedMode&&!dryInterior&&(GameSubmerged||(!float.IsNaN(water)&&contactBounds.max.y<water-.025f))){if(residualTrails.HasMarks)residualTrails.Clear();surfaceRibbons.Begin();surfaceRibbons.End(false);for(int i=0;i<samples.Length;i++){samples[i].Contact+=elapsedDt;samples[i].Wet=samples[i].SurfaceWet=1;samples[i].Reservoir=1;samples[i].ExitAge=0;samples[i].ExitLoaded=false;samples[i].Tracked=false;samples[i].ImmersedVelocity=velocity;Fill(i,1);}for(int i=0;i<DropLimit;i++)drops[i].Active=false;foreach(var stream in streams){stream.Sample=-1;stream.Line.enabled=false;}system.SetParticles(particles,0);dropRenderer.enabled=false;streamBatch.Commit(false);fluid.Clear();ActiveCount=AttachedDrops=SlidingDrops=ActiveStreams=SurfaceStreams=0;Wetness=ReservoirWetness=surfaceMoisture=1;credit=streamCredit=dischargeVolume=0;film.Visible=false;film.Step(0,water,false,drainTime);submergedFloorCredit+=elapsedDt;puddles.Visible=!GameSubmerged&&ShowPuddles;if(GameSubmerged)puddles.HideRenderers();if(submergedFloorCredit>=.25f){StepFloor(submergedFloorCredit);submergedFloorCredit=0;}WaterSceneCopy.Active=puddles.HasVisibleWater;return;}
   if(submergedFloorCredit>0){StepFloor(submergedFloorCredit);submergedFloorCredit=0;}
   if(teleport){fluid.Clear();for(int i=0;i<DropLimit;i++)drops[i].Active=false;foreach(var s in streams){s.Sample=-1;s.Line.enabled=false;}credit=streamCredit=0;/* Hatches can move the actor: retain body moisture, clear airborne trails only. */}
   // Long-lived cabin stains must not keep evaluating the dry actor's skin.
   if(dryInterior&&(!LabAttachedMode||localMoisture.Count==0&&!residualTrails.HasMarks)&&Wetness<=0&&ReservoirWetness<.02f&&ActiveCount==0&&ActiveStreams==0&&fluid.Count==0){puddles.Visible=ShowPuddles;StepFloor(elapsedDt);surfaceMoisture=Mathf.Max(0,surfaceMoisture-dt/100f);surfaceRibbons.Begin();surfaceRibbons.End(false);surfaceStamps.Clear();film.SetFlows(LabAttachedMode?null:surfaceStamps);if(LabAttachedMode)film.SetMoisture(localMoisture);film.RunoffBurst=0;film.Visible=ShowSurface&&(!LabAttachedMode||LabWetCoatEnabled);film.Step(LabAttachedMode?Mathf.Max(surfaceMoisture,Wetness):0,water,true,drainTime);WaterSceneCopy.Active=puddles.HasVisibleWater||film.VisibleSurfaces>0;return;}
   foreach(var graph in graphs)graph.Refresh();puddles.Visible=ShowPuddles;StepFloor(elapsedDt);SurfaceOutlets=0;
   routeCredit+=dt;float routeDt=routeCredit>=1f/30?routeCredit:0;if(routeDt>0)routeCredit=0;float exposed=0,wetTotal=0,reserveTotal=0,burst=0,shake=0,drainVolume=0;availableVolume=0;bulkWindow=false;
   for(int i=0;i<samples.Length;i++){
    if(samples[i].Bone==null)continue;Vector3 p=samples[i].Bone.TransformPoint(samples[i].Local);
    var measured=samples[i].Tracked&&!teleport?Vector3.ClampMagnitude((p-samples[i].Previous)/dt,8):velocity;samples[i].Acceleration=teleport?Vector3.zero:Vector3.ClampMagnitude((measured-samples[i].Velocity)/dt,35);samples[i].Velocity=Vector3.Lerp(samples[i].Velocity,measured,1-Mathf.Exp(-24*dt));samples[i].Previous=p;samples[i].Tracked=true;
    if(samples[i].Route==null&&samples[i].Graph.Ready)samples[i].Route=samples[i].Graph.StartFace(samples[i].Face);
    bool submerged=!dryInterior&&!float.IsNaN(water)&&p.y<water-.012f;
    if(submerged){samples[i].ImmersedVelocity=samples[i].Velocity;samples[i].Contact+=elapsedDt;if(samples[i].Contact>=.06f){samples[i].Wet=1;samples[i].SurfaceWet=1;Fill(i,1);samples[i].ExitLoaded=false;}samples[i].ExitAge=0;if(samples[i].Route!=null)samples[i].Graph.ResetFace(samples[i].Route,samples[i].Face);samples[i].OutletRoute=null;}
    else {if(!samples[i].ExitLoaded&&(samples[i].Contact>0||(dryInterior&&!wasDryInterior&&samples[i].Reservoir>.35f&&samples[i].ExitAge<.5f))){samples[i].ExitLoaded=true;samples[i].ExitAge=0;samples[i].ExitVelocity=samples[i].ImmersedVelocity;float entrained=(LabAttachedMode?0:samples[i].Area)*(.00051f+.00068f*Mathf.Clamp01(samples[i].ExitVelocity.magnitude/2));samples[i].WaterVolume+=entrained;remainingVolume+=entrained;AbsorbedVolume+=entrained;}samples[i].Contact=0;samples[i].SurfaceWet=Mathf.Max(Mathf.Clamp01(samples[i].Reservoir*3),samples[i].SurfaceWet-elapsedDt/(samples[i].Hair?32f:20f));samples[i].ExitAge+=elapsedDt;float evaporation=Mathf.Min(samples[i].WaterVolume,samples[i].Area*.0000002f*elapsedDt);samples[i].WaterVolume-=evaporation;remainingVolume=Mathf.Max(0,remainingVolume-evaporation);EvaporatedVolume+=evaporation;float retained=samples[i].Capacity*.03f/(1+samples[i].Acceleration.magnitude*.08f+(samples[i].Velocity-velocity).magnitude*.3f);float free=samples[i].MobileVolume=Mathf.Max(0,samples[i].WaterVolume-retained);availableVolume+=free;drainVolume+=free*(samples[i].Hair?.8f:1.2f)*(1+Mathf.Min(3,samples[i].Acceleration.magnitude*.04f+(samples[i].Velocity-velocity).magnitude*.3f))*elapsedDt;samples[i].Wet=Mathf.Max(0,samples[i].Wet-dt/18f);exposed+=samples[i].Wet;shake+=samples[i].Reservoir*(Mathf.Clamp((samples[i].Velocity-velocity).magnitude-.35f,0,3)+Mathf.Clamp(samples[i].Acceleration.magnitude-4,0,25)*.12f);if(samples[i].ExitAge<1.6f&&samples[i].WaterVolume>samples[i].Capacity*.08f)bulkWindow=true;burst+=Mathf.Sqrt(Mathf.Clamp01(samples[i].Reservoir))*Mathf.Clamp01(1-samples[i].ExitAge/1.6f);}
    if(!LabAttachedMode&&samples[i].Contact==0&&samples[i].Route!=null&&samples[i].Reservoir>.02f&&routeDt>0){
     var graph=samples[i].Graph;graph.Advance(samples[i].Route,routeDt,.5f);
     if(samples[i].OutletRoute!=null)graph.Advance(samples[i].OutletRoute,routeDt,.5f);
     if(samples[i].Route.Outlet&&samples[i].Route.Time>(.55f+(i%7)*.12f)&&samples[i].Reservoir>.08f){var reuse=samples[i].OutletRoute;samples[i].OutletRoute=samples[i].Route;samples[i].Route=reuse??graph.StartFace(samples[i].Face);graph.ResetFace(samples[i].Route,samples[i].Face);}
     if(samples[i].Route.Outlet||samples[i].OutletRoute!=null)SurfaceOutlets++;
    }
    samples[i].Reservoir=samples[i].WaterVolume/Mathf.Max(1e-10f,samples[i].Capacity);samples[i].Wet=Mathf.Clamp01(samples[i].Reservoir*8);wetTotal+=samples[i].Wet;reserveTotal+=samples[i].Reservoir;
   }
   if(LabAttachedMode){localMoisture.Clear();for(int q=0;q<Mathf.Min(32,samples.Length);q++){int j=q*samples.Length/Mathf.Min(32,samples.Length);var sample=samples[j];if(sample.Route==null||sample.SurfaceWet<.002f)continue;var graph=sample.Graph;localMoisture.Add(new SurfaceFlowStamp{Source=graph.Source,RestA=graph.RestVertex(sample.Vertex),RestB=graph.RestVertex(sample.Vertex),RestNormal=graph.RestVertexNormal(sample.Vertex),Width=Mathf.Clamp(Mathf.Sqrt(sample.Area)*3,.035f,.24f),Amount=sample.SurfaceWet});}}
   dischargeVolume=Mathf.Min(availableVolume,dischargeVolume+drainVolume*Mathf.Clamp01(1-dischargeVolume/Mathf.Max(1e-12f,availableVolume)));ReservoirWetness=reserveTotal/Mathf.Max(1,samples.Length);Wetness=wetTotal/Mathf.Max(1,samples.Length);float fraction=exposed/Mathf.Max(1,samples.Length),fresh=burst/Mathf.Max(1,samples.Length);if(LabAttachedMode)fresh=0;wasDryInterior=dryInterior;drainTime+=dt;
   surfaceMoisture=Mathf.Lerp(surfaceMoisture,Mathf.Clamp01(ReservoirWetness*8),1-Mathf.Exp(-dt/2));surfaceRibbons.Begin();surfaceStamps.Clear();for(int i=0;!LabAttachedMode&&i<samples.Length&&surfaceStamps.Count<256;i++){var route=samples[i].Route;if(route==null||route.Outlet||samples[i].Contact>0||samples[i].Reservoir<.02f)continue;var graph=samples[i].Graph;surfaceRibbons.Offer(i,route.Position,route.Normal,camera,samples[i].Reservoir);var head=graph.PacketHead(route,routeCredit,false);var tail=graph.TrailPoint(route,6);var restHead=graph.PacketHead(route,routeCredit,true);var restTail=graph.TrailRest(route,6);float length=Vector3.Distance(head,tail);float tailLimit=Mathf.Lerp(.012f,.045f,fresh)*Mathf.Clamp01(route.RelativeVelocity.magnitude/.18f);float shorten=length>Mathf.Max(.001f,tailLimit)?tailLimit/length:1;tail=Vector3.Lerp(head,tail,shorten);restTail=Vector3.Lerp(restHead,restTail,shorten);surfaceStamps.Add(new SurfaceFlowStamp{Source=graph.Source,A=tail,B=head,Normal=route.Normal,RestA=restTail,RestB=restHead,RestNormal=graph.TrailRestNormal(route,7),Width=Mathf.Lerp(.0018f,.014f,fresh)*Mathf.Lerp(.5f,1,Mathf.Clamp01(samples[i].Reservoir)),Amount=Mathf.Clamp01(samples[i].Reservoir*(1+fresh))});}
   for(int slot=0;slot<surfaceRibbons.Count;slot++){int i=surfaceRibbons.Selected(slot);surfaceRibbons.Write(slot,samples[i].Graph,samples[i].Route,samples[i].Reservoir,fresh);}if(!LabAttachedMode)surfaceRibbons.End(false);film.RunoffBurst=fresh;film.ViewCamera=camera;film.Visible=ShowSurface&&(!LabAttachedMode||LabWetCoatEnabled);film.SetFlows(LabAttachedMode?null:surfaceStamps);if(LabAttachedMode)film.SetMoisture(localMoisture);if(!LabAttachedMode)film.Step(0,water,dryInterior,drainTime);
   SetWaterPlane(material,water,dryInterior);SetWaterPlane(streamMaterial,water,dryInterior);
   // Dense initial drainage decays to sparse dripping. Partially submerged
   // surfaces never emit; entering a dry interior exposes all wet regions.
   credit=Mathf.Min(48,Mathf.Max(0,dischargeVolume-(bulkWindow?Mathf.Min(LocalWaterFluid.BurstVolume,availableVolume*.4f):0))/Volume(.004f));
   while(credit>=1&&samples.Length>0){int limit=DropLimit;
    int k=FindFreeDrop(limit);
    if(k<0)break;credit-=1;int index=ExposedSample(ref cursor,camera,water,dryInterior,!LabAttachedMode);if(index<0)break;Vector3 p=RunoffPoint(index);float diameter=LabAttachedMode?Rand(.0012f,.0045f):DropSize();
    var graph=samples[index].Graph;
    var route=LabAttachedMode&&samples[index].Route!=null?graph.StartRunoff(samples[index].Route,diameter*.5f,Rand(0,6.283185f),random):null;
    if(route!=null){p=route.Position+route.Normal*diameter*.35f;if(!dryInterior&&!float.IsNaN(water)&&p.y<water-.012f)continue;}
    {if(!Spend(index,Volume(diameter)))break;drops[k]=new Drop{Graph=graph,Route=route,Active=true,StepCredit=Rand(0,1f/30),Sample=index,Position=p,Trace=p,BodyTrace=p,Velocity=Vector3.ClampMagnitude(EmissionVelocity(index),6)*.8f+new Vector3(Rand(-.03f,.03f),-.03f,Rand(-.03f,.03f)),Attached=Rand(.02f,.18f)/Mathf.Max(1,samples[index].Velocity.magnitude),Size=diameter};TotalEmitted++;}}
   streamCredit=Mathf.Min(2,streamCredit+dt*(50*Mathf.Clamp01(dischargeVolume/.0001f)));
   while(streamCredit>=1&&samples.Length>0){streamCredit-=1;SurfaceDrainage.Track feed=null;SurfaceDrainage feedGraph=null;int index=-1;if(LabAttachedMode){for(int pick=0;pick<DropLimit;pick++){var d=drops[(streamCursor++&int.MaxValue)%DropLimit];if(!d.Active||!d.Released||d.Route==null||d.Size<.003f||d.Age-d.Attached>.25f)continue;bool used=false;foreach(var active in streams)if(active.Sample>=0&&active.Feed==d.Route)used=true;if(used)continue;index=d.Sample;feed=d.Route;feedGraph=d.Graph;break;}}else index=ExposedSample(ref streamCursor,camera,water,dryInterior,!bulkWindow);if(index<0)break;foreach(var s in streams)if(s.Sample<0){s.Feed=feed;s.FeedGraph=feedGraph;s.HasFeed=false;s.Sheet=false;s.Sample=index;s.Age=0;s.Count=0;s.EmitCredit=1;s.GroundCredit=0;s.Duration=LabAttachedMode?Rand(.15f,.5f):s.Sheet?Rand(.9f,1.7f):Rand(.65f,1.25f);s.Velocity=new Vector3(Rand(-.11f,.11f),0,Rand(-.11f,.11f));s.Line.enabled=true;TotalStreams++;break;}}
   fluidCredit=Mathf.Min(.2f,fluidCredit+dt);
   if(!LabAttachedMode&&bulkWindow&&fluidCredit>=.08f){fluidCredit=0;int chosen=ExposedSample(ref streamCursor,camera,water,dryInterior,false);if(chosen>=0&&samples[chosen].ExitAge<1.6f&&dischargeVolume>=LocalWaterFluid.BurstVolume&&availableVolume>=LocalWaterFluid.BurstVolume&&!LabAttachedMode&&fluid.Emit(RunoffPoint(chosen),Vector3.ClampMagnitude(EmissionVelocity(chosen),7),samples[chosen].Route!=null?samples[chosen].Route.Normal:Vector3.up))Spend(chosen,LocalWaterFluid.BurstVolume,true);}
   if(!LabAttachedMode || fluid.Count>0)fluid.Step(dt,water,dryInterior,puddles,ShowJets);
   ActiveStreams=0;SurfaceStreams=0;
   int parcelContacts=CpuMs<1.8f?4:2;
   foreach(var s in streams){if(s.Sample<0)continue;s.Age+=dt;int index=s.Sample;if(s.Age>s.Duration+(s.Sheet?.45f:.2f)||samples[index].Bone==null||samples[index].Contact>0){s.Sample=-1;s.Line.enabled=false;continue;}
    for(int j=0;j<s.Count;j++){Vector3 previous=s.Parcels[j];s.Speeds[j]+=Vector3.down*(9.81f*dt);s.Speeds[j]*=Mathf.Exp(-dt*.35f);s.Parcels[j]+=s.Speeds[j]*dt;
     if(LabAttachedMode&&collisions&&parcelContacts>0&&j>0&&s.Speeds[j].y<-.1f){parcelContacts--;if(CatchParcel(s,j,previous,water,dryInterior)){j--;continue;}}
     if(collisions&&j==s.Count-1&&puddles.TraceImpact(previous,s.Parcels[j],Diameter(s.Volumes[j]),s.Speeds[j])){s.Count=j;break;}}
    Vector3 p=LabAttachedMode&&s.Feed!=null?(s.FeedGraph??samples[index].Graph).TrailPoint(s.Feed,7):RunoffPoint(index);Vector3 feedVelocity=EmissionVelocity(index);if(LabAttachedMode&&s.Feed!=null){feedVelocity=(s.HasFeed?Vector3.ClampMagnitude((p-s.LastFeed)/dt,7):s.Feed.AnchorVelocity)+s.Feed.RelativeVelocity;s.LastFeed=p;s.HasFeed=true;}s.EmitCredit+=dt;
    float parcelVolume=MmsMath.PI*Mathf.Pow((LabAttachedMode?.0008f:.0024f)*(1+fresh*1.8f),2)*Mathf.Max(.003f,EmissionVelocity(index).magnitude*.025f);
    if(s.Age<s.Duration&&s.EmitCredit>=(s.Sheet?.05f:.025f)&&Spend(index,parcelVolume)){s.EmitCredit=0;for(int j=Mathf.Min(6,s.Count);j>0;j--){s.Parcels[j]=s.Parcels[j-1];s.Speeds[j]=s.Speeds[j-1];s.Volumes[j]=s.Volumes[j-1];}s.Parcels[0]=p;s.Volumes[0]=parcelVolume;s.Speeds[0]=Vector3.ClampMagnitude(feedVelocity+s.Velocity,7);s.Count=Mathf.Min(7,s.Count+1);}
    s.Line.enabled=s.Count>=2&&(camera==null||(p-camera.transform.position).sqrMagnitude>.04f);if(!s.Line.enabled)continue;
    s.Line.widthMultiplier=s.Sheet?(.012f+fresh*.014f)*Mathf.Clamp01(s.Age/.08f)*Mathf.Clamp01((s.Duration+.45f-s.Age)/.25f):(LabAttachedMode?.0038f:.0048f)*(1+fresh*1.8f)*Mathf.Max(.15f,Mathf.Sin(MmsMath.PI*Mathf.Clamp01(s.Age/(s.Duration+.2f))));
    s.Line.SetPosition(0,s.Age<s.Duration?p:s.Parcels[0]);for(int k=1;k<8;k++){Vector3 point=s.Parcels[Mathf.Min(s.Count-1,k-1)];if(!RenderAnimatedOcean&&!dryInterior&&!float.IsNaN(water))point.y=Mathf.Max(point.y,water+.001f);s.Line.SetPosition(k,point);}ActiveStreams++;}
   Vector3 batchAnchor=Source.transform.position;foreach(var candidate in streams)if(candidate.Line.enabled){batchAnchor=candidate.Line.GetPosition(0);break;}streamBatch.Begin(batchAnchor);foreach(var stream in streams){stream.Tube.Update(stream.Line,stream.Age,stream.Sheet,stream.Sample>=0?samples[stream.Sample].Graph.Normal(samples[stream.Sample].Vertex):Vector3.forward);}streamBatch.Commit(ShowJets);
   dropRenderer.enabled=ShowDrops;
   long dropStart=System.Diagnostics.Stopwatch.GetTimestamp();bool hasEye=camera!=null;Vector3 eye=hasEye?camera.transform.position:Vector3.zero;int n=0;AttachedDrops=SlidingDrops=0;
   int bodyChecks=CpuMs<1.8f?8:4;
   int dropLimit=DropLimit;
   int firstDrop=(bodyContactCursor++&int.MaxValue)%dropLimit;
   for(int scan=0;scan<dropLimit;scan++){int i=(firstDrop+scan)%dropLimit;if(!drops[i].Active)continue;var d=drops[i];d.Age+=dt;if(LabAttachedMode&&d.Route!=null&&!d.Released){AttachedDrops++;var graph=d.Graph??samples[d.Sample].Graph;d.StepCredit+=dt;float interval=CpuMs>1.8f?.05f:1f/30;bool advance=d.StepCredit>=interval;if(advance){graph.Advance(d.Route,d.StepCredit,.5f);d.StepCredit=0;}if(d.Route.RelativeVelocity.sqrMagnitude>.0004f){SlidingDrops++;if(LabShowAttached && !d.Route.Outlet && d.Route.Steps>0)surfaceRibbons.Offer(i,d.Route.Position,d.Route.Normal,camera,d.Size);}d.Position=(advance?d.Route.Position:d.Route.Position+d.Route.Velocity*d.StepCredit)+d.Route.Normal*(DropDisplaySize(d).y*.30f);d.Velocity=d.Route.Velocity;if(d.Route.Outlet||Vector3.Dot(Vector3.down*9.81f-d.Route.Acceleration,d.Route.Normal)>.0000108f/Mathf.Max(1e-8f,d.Size*d.Size*.25f)){residualTrails.Record(graph,d.Route,d.Size,drainTime);d.Released=true;d.Attached=d.Age;d.BodyTrace=d.Trace=d.Position;}}
    else if(d.Age<d.Attached&&samples[d.Sample].Bone!=null){d.Position=RunoffPoint(d.Sample);d.Velocity=EmissionVelocity(d.Sample);}else{d.Velocity+=Vector3.down*(9.81f*dt);d.Velocity*=Mathf.Exp(-dt*Mathf.Clamp(.002f/Mathf.Max(.003f,d.Size),.1f,.65f));d.Position+=d.Velocity*dt;}
    if(LabAttachedMode&&collisions&&bodyChecks>0&&d.Released&&d.Age-d.Attached>.025f&&(d.BodyTrace-d.Position).sqrMagnitude>.000064f)
    {
     bodyChecks--;
     Vector3 from=d.BodyTrace;
     d.BodyTrace=d.Position;
     AttachToBody(ref d,from,d.Position,water,dryInterior);
    }
    if(d.Age>(LabAttachedMode&&!d.Released?18f:1.1f+(d.Released?d.Attached:0))||(!dryInterior&&!float.IsNaN(water)&&d.Position.y<water-(RenderAnimatedOcean?.06f:0))){drops[i].Active=false;continue;}drops[i]=d;
    if(LabAttachedMode&&((!d.Released&&!LabShowAttached)||(d.Released&&!LabShowFree)))continue;if(hasEye&&(d.Position-eye).sqrMagnitude<.0064f)continue;particles[n++]=new ParticleSystem.Particle{position=d.Position,startSize3D=DropDisplaySize(d),rotation3D=DropDisplayRotation(d),startColor=new Color(1,1,1,LabAttachedMode&&!d.Released?1:Mathf.Clamp01((1.1f-(d.Age-(d.Released?d.Attached:0)))*5)),startLifetime=2,remainingLifetime=1};}
   if(collisions){int rays=0;for(int scan=0;scan<dropLimit&&rays<8;scan++){int index=(groundCursor++&int.MaxValue)%dropLimit;if(!drops[index].Active||drops[index].Age<drops[index].Attached||(LabAttachedMode&&!drops[index].Released&&drops[index].Route!=null))continue;rays++;var drop=drops[index];if(puddles.TraceImpact(drop.Trace,drop.Position,drop.Size,drop.Velocity))drops[index].Active=false;else{drop.Trace=drop.Position;drops[index]=drop;}}}

   DropCpuMs=(float)((System.Diagnostics.Stopwatch.GetTimestamp()-dropStart)*1000.0/System.Diagnostics.Stopwatch.Frequency);long filmStart=System.Diagnostics.Stopwatch.GetTimestamp();
   if(LabAttachedMode){
    for(int slot=0;slot<surfaceRibbons.Count;slot++){
     var d=drops[surfaceRibbons.Selected(slot)];
     if(d.Active && !d.Released)surfaceRibbons.Write(slot,d.Graph??samples[d.Sample].Graph,d.Route,Mathf.Clamp01(d.Size/.0045f),.5f);
     else surfaceRibbons.ClearSlot(slot);
    }
    surfaceRibbons.End(LabShowAttached);film.SetMoisture(localMoisture);filmCredit+=dt;if(filmCredit>=.05f || film.VisibleSurfaces==0 && film.Visible){film.SetFlows(residualTrails.Update(drainTime));film.Step(1,water,dryInterior,drainTime);filmCredit=0;}}
   FilmCpuMs=(float)((System.Diagnostics.Stopwatch.GetTimestamp()-filmStart)*1000.0/System.Diagnostics.Stopwatch.Frequency);ActiveCount=n;system.SetParticles(particles,n);if(n>0){dropRenderer.GetPropertyBlock(dropLighting);streamEnvironment.Apply(dropRenderer,dropLighting);dropRenderer.SetPropertyBlock(dropLighting);}WaterSceneCopy.Active=film.VisibleSurfaces>0||n>0||ActiveStreams>0||fluid.Count>0||puddles.HasVisibleWater;
  }
  static Mesh CreateDropMesh(){const int rows=6,columns=10;var vertices=new Vector3[(rows+1)*(columns+1)];var normals=new Vector3[vertices.Length];var uv=new Vector2[vertices.Length];var indices=new List<int>();for(int r=0;r<=rows;r++)for(int c=0;c<=columns;c++){float y=r/(float)rows*MmsMath.PI,x=c/(float)columns*MmsMath.PI*2;int i=r*(columns+1)+c;normals[i]=new Vector3(Mathf.Sin(y)*Mathf.Cos(x),Mathf.Cos(y),Mathf.Sin(y)*Mathf.Sin(x));vertices[i]=normals[i]*.5f;uv[i]=new Vector2(c/(float)columns,r/(float)rows);if(r<rows&&c<columns){int next=i+columns+1;indices.Add(i);indices.Add(i+1);indices.Add(next);indices.Add(i+1);indices.Add(next+1);indices.Add(next);}}var mesh=new Mesh{name="MMS_LowCostDrop77"};mesh.vertices=vertices;mesh.normals=normals;mesh.uv=uv;mesh.triangles=indices.ToArray();mesh.RecalculateBounds();return mesh;}

  Vector3 DropDisplaySize(Drop d){float size=d.Size*(LabAttachedMode?Mathf.Clamp(LabDropScale,1,2.4f):1);if(LabAttachedMode&&!d.Released){float length=d.Size>.0028f&&d.Route!=null?1+Mathf.Clamp(d.Route.RelativeVelocity.magnitude*6,0,2.5f):1;float cross=1/Mathf.Sqrt(length);return new Vector3(size*cross,size*.65f*cross,size*length);}float elongation = d.Age<d.Attached ? 1 : Mathf.Lerp(1,1.7f,Mathf.Clamp01(d.Velocity.magnitude/4));
   float crossSection = size/Mathf.Sqrt(elongation);
   return new Vector3(crossSection,size*elongation,crossSection);}
  Vector3 DropDisplayRotation(Drop d){if(!LabAttachedMode)return Vector3.zero;
   if(d.Released||d.Route==null)
    return d.Velocity.sqrMagnitude>1e-6f?Quaternion.FromToRotation(Vector3.up,d.Velocity.normalized).eulerAngles:Vector3.zero;
   Vector3 normal=d.Route.Normal,tangent=Vector3.ProjectOnPlane(d.Route.RelativeVelocity,normal);if(tangent.sqrMagnitude<1e-8f)tangent=Vector3.Cross(normal,Mathf.Abs(normal.y)<.9f?Vector3.up:Vector3.right);return Quaternion.LookRotation(tangent.normalized,normal).eulerAngles;}
  Vector3 EmissionVelocity(int i){var sample=samples[i];var route=sample.OutletRoute??sample.Route;return Vector3.Lerp(sample.Velocity,sample.ExitVelocity,Mathf.Exp(-sample.ExitAge*3))+(route!=null?Vector3.ClampMagnitude(route.RelativeVelocity,.6f):Vector3.zero)-sample.Acceleration*.015f;}
  Vector3 RunoffPoint(int i){var sample=samples[i];var route=sample.Acceleration.magnitude>6&&sample.Route!=null?sample.Route:sample.OutletRoute??sample.Route;return route!=null?sample.Graph.PacketHead(route,routeCredit,false)+route.Normal*.002f:sample.Bone.TransformPoint(sample.Local);}
  int ExposedSample(ref int next,Camera camera,float water,bool interior,bool detached=false){for(int k=0;k<samples.Length;k++){int i=((next++&int.MaxValue)+random.Next(samples.Length))%samples.Length;if(samples[i].Reservoir<.02f||samples[i].Contact>0||samples[i].Bone==null)continue;if(detached&&((samples[i].Route==null||!samples[i].Route.Outlet)&&samples[i].OutletRoute==null)&&(samples[i].Velocity-lastRootVelocity).magnitude<1.2f&&samples[i].Acceleration.magnitude<6)continue;if(random.NextDouble()>Mathf.Lerp(.2f,1,Mathf.Clamp01((samples[i].Velocity-lastRootVelocity).magnitude/2)))continue;var p=RunoffPoint(i);if(!interior&&!float.IsNaN(water)&&p.y<=water+.005f)continue;if(camera!=null&&(p-camera.transform.position).sqrMagnitude<.04f)continue;return i;}return -1;}
  public void Dispose(){if(dropMesh!=null)WaterEffectsLifetime.Release(dropMesh);if(fluid!=null)fluid.Dispose();if(sceneCopyOwned){WaterSceneCopy.Release();sceneCopyOwned=false;}foreach(var stream in streams)if(stream!=null&&stream.Tube!=null)stream.Tube.Dispose();if(root!=null)WaterEffectsLifetime.Release(root);if(material!=null)WaterEffectsLifetime.Release(material);if(streamMaterial!=null)WaterEffectsLifetime.Release(streamMaterial);if(streamBatch!=null)streamBatch.Dispose();if(surfaceRibbons!=null)surfaceRibbons.Dispose();if(streamEnvironment!=null)streamEnvironment.Dispose();if(film!=null)film.Dispose();if(ownsGround&&puddles!=null)puddles.Dispose();root=null;system=null;}
 }
}
