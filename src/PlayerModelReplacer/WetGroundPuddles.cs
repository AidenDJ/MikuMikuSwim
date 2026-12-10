using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace MikuPlayerReplacer {
 // Sparse, mass-conserving surface-height tiles. Rendered boundaries come from
 // actual impact cells, not from circular decals or a merged bounding radius.
 internal sealed class WetGroundPuddles:IDisposable {
  public static float PuddleSeconds=180,StainSeconds=300;const int N=48,ActiveLimit=32,Gutter=2,MapSize=N+2*Gutter;internal const float Size=.32f;const float Cell=Size/N,Area=Cell*Cell,Evaporation=.0000002f;const float RetainDistanceSquared=80f*80f;
  const float ProjectionDepthScale=.22f, ReceiverDepth=.06f, FoundationBelow=.14f, FoundationAbove=.045f;
  sealed class Patch {
   public Texture2D ContactMap; public Color32[] ContactPixels; public Collider Receiver; public float Span; public bool Floor; public Transform Surface,Transform,Draw;public GameObject Object;public MeshRenderer Renderer;public int X,Y,Drops;public float Height,Volume,Radius,Footprint,Age,MaxDepth,MaxWet;public Vector3 ParentScale;public Vector2 ImpactFlow;public float StainCredit;public int OcclusionVotes,OcclusionPoint,CameraVersion;public float Fade=1;public bool Drawn;public bool InView=true,Occluded;public float ViewDistance;public bool Active;public float SleepDt,Distance;public float MapPublishedAt,MapDuration;public bool ImpactDirty;public bool Uploaded;public bool Dirty=true;public int RenderMinX=N,RenderMinY=N,RenderMaxX=-1,RenderMaxY=-1;public int MinX=N,MinY=N,MaxX=-1,MaxY=-1;
   public readonly float[] Depth=new float[N*N],Delta=new float[N*N],Wet=new float[N*N];public readonly Color32[] Pixels=new Color32[N*N],PublishedPixels=new Color32[N*N];public Patch East,North;public readonly Patch[] Neighbours=new Patch[9];public bool ContactDirty;
  }
  readonly Material receiver, baseReceiver;
  readonly Mesh receiverVolume, foundationVolume;
  readonly Plane[] viewPlanes=new Plane[6];int frustumCursor,cameraVersion,visibilityCursor;Vector3 lastCamera;readonly Dictionary<Transform,Vector3> frameScales=new Dictionary<Transform,Vector3>();public float VisibilityMs,PrepareMs,TransportMs,UploadMs,DisplayMs;static long Tick(){return System.Diagnostics.Stopwatch.GetTimestamp();}static float Millis(long start){return (float)((Tick()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency);}readonly List<Patch> patches=new List<Patch>();readonly List<Patch> working=new List<Patch>(ActiveLimit);readonly RaycastHit[] hits=new RaycastHit[64];readonly Transform actor;readonly WaterEnvironment environment;readonly MaterialPropertyBlock lighting=new MaterialPropertyBlock();float credit,pendingDt;int impactCursor;int uploadCursor=-1,simulateCursor=-1;

  public int SimulatedCount{get{return working.Count;}}public int ActiveCount{get;private set;}public bool HasVisibleWater{get{return Visible&&ActiveCount>0;}}public bool Visible=true;public int Count{get{return patches.Count;}}public int Impacts{get;private set;}public int BudgetRejected{get;private set;}
  public float TotalVolume{get{float sum=0;foreach(var p in patches)sum+=p.Volume;return sum;}}
  public WetGroundPuddles(Transform source){
   receiver=new Material(WaterEffectShaders.Puddle);
   receiver.SetFloat("_ContactSurface",1);
   receiver.SetFloat("_ReceiverDepthProjection",1);
   receiver.SetInt("_WaterDepthTest",(int)CompareFunction.Always);
   receiver.SetInt("_WaterCull",(int)CullMode.Front);
   receiver.SetTexture("_FlowNormal",WaterEffectShaders.Normal);
   if(receiver.HasProperty("_WaterStencilTest"))
   {
    baseReceiver=new Material(receiver);
    baseReceiver.SetInt("_WaterStencilTest",(int)CompareFunction.Always);
   }
   receiverVolume=BuildReceiverVolume(ReceiverDepth,ReceiverDepth);
   foundationVolume=BuildReceiverVolume(FoundationBelow,FoundationAbove);
   WaterSceneCopy.Acquire(1);actor=source;environment=new WaterEnvironment(source);
  }
  static Mesh BuildReceiverVolume(float below,float above)
  {
   // Enclose the full depth accepted by the shader so oblique rays cannot miss
   // the proxy at a tile edge. Draw only the exit face, including from inside.
   float low=-(below+.005f)/ProjectionDepthScale,high=(above+.005f)/ProjectionDepthScale;
   var mesh=new Mesh{name="Water receiver volume"};
   mesh.vertices=new[]{new Vector3(-1,-1,low),new Vector3(1,-1,low),new Vector3(1,1,low),new Vector3(-1,1,low),
     new Vector3(-1,-1,high),new Vector3(1,-1,high),new Vector3(1,1,high),new Vector3(-1,1,high)};
   mesh.triangles=new[]{0,2,1,0,3,2,4,5,6,4,6,7,
     0,1,5,0,5,4,1,2,6,1,6,5,2,3,7,2,7,6,3,0,4,3,4,7};
   mesh.RecalculateBounds();
   return mesh;
  }
  public Transform ActorModel { get; set; }
  static bool IsTerrain(Collider collider)
   => collider.GetType().Name=="TerrainCollider" || collider.gameObject.layer==LayerID.TerrainCollider
      || collider.GetComponentInParent<TerrainColliderMarker>()!=null;
  bool AcceptsWater(Collider collider)
  {
   // A CharacterController is a movement hull, with no surface to render onto.
   // The Lab controller is a sibling of the visible model, outside the actor hierarchy.
   if(!collider || collider is CharacterController)return false;
   Transform surface=collider.transform;
   if((actor && surface.IsChildOf(actor)) || (ActorModel && surface.IsChildOf(ActorModel)))return false;
   var player=Player.main;
   return !player || !surface.IsChildOf(player.transform);
  }
  public bool TraceFloor(Vector3 origin,float range,float diameter,float waterline=float.NegativeInfinity)
  {
   if(!FindFloor(origin,range,out var hit)||hit.point.y<waterline)return false;
   Deposit(hit,diameter,Vector3.down);
   return true;
  }

  bool FindFloor(Vector3 origin,float range,out RaycastHit floor)
  {
   int count=Physics.RaycastNonAlloc(origin,Vector3.down,hits,range,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
   int closest=-1;
   float distance=range;
   for(int i=0;i<count;i++)
   {
    var hit=hits[i];
    if(hit.distance>=distance || !AcceptsWater(hit.collider))continue;
    closest=i;
    distance=hit.distance;
   }
   floor=closest>=0?hits[closest]:default(RaycastHit);
   return closest>=0 && floor.normal.y>=.55f && !IsTerrain(floor.collider);
  }

  public bool TraceFootprint(ModelSole sole,float wetness,float waterline=float.NegativeInfinity)
  {
   if(!FindFloor(sole.Lowest+Vector3.up*.16f,.235f,out var hit))return false;
   Vector3 visible=FoundationSurface.VisiblePoint(hit);
   float clearance=sole.Lowest.y-visible.y;
   if(visible.y<waterline||clearance>.056f||clearance<-.08f)return false;
   if(wetness<=0)return true;
   var patch=PatchAt(hit,hit.point);
   var polygon=sole.World;
   var local=new Vector2[polygon.Length];
   Vector2 min=new Vector2(float.PositiveInfinity,float.PositiveInfinity),max=-min;
   for(int i=0;i<local.Length;i++)
   {
    Vector3 point=patch.Transform.InverseTransformPoint(polygon[i]);
    local[i]=new Vector2((point.x+1)*.5f*N,(point.y+1)*.5f*N);
    min=Vector2.Min(min,local[i]);max=Vector2.Max(max,local[i]);
   }
   for(int y=Mathf.FloorToInt(min.y);y<=Mathf.FloorToInt(max.y);y++)
   for(int x=Mathf.FloorToInt(min.x);x<=Mathf.FloorToInt(max.x);x++)
   {
    bool inside=false;
    float px=x+.5f,py=y+.5f;
    for(int i=0,j=local.Length-1;i<local.Length;j=i++)
    {
     Vector2 a=local[i],b=local[j];
     if((a.y>py)!=(b.y>py)&&px<(b.x-a.x)*(py-a.y)/(b.y-a.y)+a.x)inside=!inside;
    }
    if(inside)WetCell(patch,x,y,wetness);
   }
   return true;
  }

  public bool Trace(Vector3 from,Vector3 to,float diameter){
   return TraceImpact(from,to,diameter,(to-from).normalized);
  }
  public bool TraceImpact(Vector3 from,Vector3 to,float diameter,Vector3 velocity){
   Vector3 delta=to-from;if(delta.sqrMagnitude<1e-8f)return false;
   int count=Physics.RaycastNonAlloc(from,delta.normalized,hits,delta.magnitude+.003f,~0,QueryTriggerInteraction.Ignore);int best=-1;float distance=float.MaxValue;
   for(int i=0;i<count;i++)if(AcceptsWater(hits[i].collider)&&hits[i].distance<distance){best=i;distance=hits[i].distance;}
   if(best<0&&delta.y<0){Vector3 raised=from+Vector3.up*.06f,d=to-raised;count=Physics.RaycastNonAlloc(raised,d.normalized,hits,d.magnitude+.003f,~0,QueryTriggerInteraction.Ignore);for(int i=0;i<count;i++)if(AcceptsWater(hits[i].collider)&&hits[i].distance<distance){best=i;distance=hits[i].distance;}}
   if(best<0)return false;var hit=hits[best];
   if(IsTerrain(hit.collider))return true;
   if(hit.rigidbody!=null)velocity-=hit.rigidbody.GetPointVelocity(hit.point);
   Deposit(hit,diameter,velocity);return true;
  }
  Patch Find(Transform surface,int x,int y,float height,Vector3 normal=default(Vector3)){foreach(var p in patches)if(p.Surface==surface&&p.X==x&&p.Y==y&&Mathf.Abs(p.Height-height)<.02f&&(normal.sqrMagnitude<.1f||Vector3.Dot(p.Transform.forward,normal)>.98f))return p;return null;}
  static Quaternion Basis(Transform floor,Vector3 normal){Vector3 up=Vector3.ProjectOnPlane(floor.forward,normal);if(up.sqrMagnitude<.01f)up=Vector3.ProjectOnPlane(floor.right,normal);return Quaternion.LookRotation(normal,up.normalized);}
  Patch Create(Transform floor,int x,int y,float height,Quaternion rotation){

   bool flat=(rotation*Vector3.forward).y>.94f;float span=flat?.64f:Size;
   Vector3 centre=floor.position+rotation*new Vector3((x+.5f)*span,(y+.5f)*span,height);
   bool recessed=flat&&floor.name=="BaseFoundationPlatform";
   var go=new GameObject("MMS_ImpactWaterField");go.transform.SetPositionAndRotation(centre,rotation);go.transform.SetParent(floor,true);var draw=new GameObject("Occupied water bounds");draw.transform.SetParent(go.transform,false);draw.AddComponent<MeshFilter>().sharedMesh=recessed?foundationVolume:receiverVolume;
   var renderer=draw.AddComponent<MeshRenderer>();renderer.sharedMaterial=baseReceiver&&(floor.GetComponentInParent<BaseCell>()||floor.GetComponentInParent<Base>())?baseReceiver:receiver;renderer.probeAnchor=floor;renderer.enabled=false;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
   var p=new Patch{Span=span,Floor=flat,Surface=floor,Transform=go.transform,Draw=draw.transform,Object=go,Renderer=renderer,X=x,Y=y,Height=height};Scale(p);
   p.ContactPixels=new Color32[MapSize*MapSize];
   p.ContactMap=new Texture2D(MapSize,MapSize,TextureFormat.RGBA32,false,true){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
   var props=new MaterialPropertyBlock();
   props.SetTexture("_WaterMap",p.ContactMap);
   float mapScale=N/(float)MapSize,mapOffset=Gutter/(float)MapSize;
   props.SetVector("_WaterMapRect",new Vector4(mapScale,mapScale,mapOffset,mapOffset));
   // The vanilla foundation uses one box above the recessed, visible deck.
   if(recessed)
    props.SetVector("_ReceiverDepthLimits",new Vector4(FoundationBelow,FoundationAbove,0,0));
   renderer.SetPropertyBlock(props);
   for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
    if(dx==0&&dy==0)continue;
    var neighbour=Find(floor,x+dx,y+dy,height,rotation*Vector3.forward);
    int index=4+dy*3+dx;p.Neighbours[index]=neighbour;
    if(neighbour!=null)neighbour.Neighbours[8-index]=p;
   }
   patches.Add(p);return p;
  }
  void Scale(Patch p){Vector3 scale;if(!frameScales.TryGetValue(p.Surface,out scale)){scale=p.Surface.lossyScale;frameScales[p.Surface]=scale;}if(p.ParentScale==scale)return;p.ParentScale=scale;float sx=p.Surface.TransformVector(p.Transform.localRotation*Vector3.right).magnitude,sy=p.Surface.TransformVector(p.Transform.localRotation*Vector3.up).magnitude,sz=p.Surface.TransformVector(p.Transform.localRotation*Vector3.forward).magnitude;p.Transform.localScale=new Vector3(p.Span*.5f/Mathf.Max(.001f,sx),p.Span*.5f/Mathf.Max(.001f,sy),ProjectionDepthScale/Mathf.Max(.001f,sz));}
  Patch PatchAt(RaycastHit hit,Vector3 point){
   var floor=hit.collider.transform;var rotation=Basis(floor,hit.normal);Vector3 plane=Quaternion.Inverse(rotation)*(point-floor.position);float span=hit.normal.y>.94f?.64f:Size;int x=Mathf.FloorToInt(plane.x/span),y=Mathf.FloorToInt(plane.y/span);
   Patch patch=Find(floor,x,y,plane.z,hit.normal)??Create(floor,x,y,plane.z,rotation);
   patch.Receiver=hit.collider;
   return patch;
  }
  void Deposit(RaycastHit hit,float diameter,Vector3 incoming){
   Patch p=PatchAt(hit,hit.point);
   Vector3 local=p.Transform.InverseTransformPoint(hit.point);float fx=(local.x+1)*.5f*N-.5f,fy=(local.y+1)*.5f*N-.5f;float volume=MmsMath.PI*diameter*diameter*diameter/6f;
   if(hit.normal.y<.5f) WallImpact(p,fx,fy,diameter,volume,incoming,hit.normal);
   else Splat(p,fx,fy,volume);
   p.Age=0;p.Drops++;p.Volume+=volume;p.Dirty=p.ImpactDirty=true;Impacts++;
  }
  void WallImpact(Patch p,float x,float y,float diameter,float volume,Vector3 velocity,Vector3 normal)
  {
   float normalSpeed=Mathf.Max(0,-Vector3.Dot(velocity,normal));
   Vector2 tangent=new Vector2(Vector3.Dot(velocity,p.Transform.right),Vector3.Dot(velocity,p.Transform.up));
   float shear=tangent.magnitude;
   Vector2 heading=shear>.001f?tangent/shear:Vector2.right;
   Vector2 side=new Vector2(-heading.y,heading.x);
   float weber=998f*normalSpeed*normalSpeed*diameter/.072f;
   // Inertial-capillary spreading is limited by viscous dissipation.
   float reynolds=normalSpeed*diameter/1.0e-6f;
   float spread=Mathf.Min(Mathf.Pow(1+weber,.25f),Mathf.Pow(1+reynolds,.2f));
   float radius=.5f*diameter*spread/Cell;
   float skew=Mathf.Clamp(shear/(.5f+normalSpeed),0,2.5f);
   float reach=radius*(1+skew);
   float satellite=Mathf.Lerp(.35f,.8f,weber/(weber+60f));
   Splat(p,x,y,volume*(1-satellite));
   // A different phase per strike avoids a repeated radial stencil. The outer
   // area is sampled uniformly in area; tangential momentum shifts it downstream.
   int count=Mathf.Clamp(Mathf.CeilToInt(reach*3),4,24);
   float phase=Mathf.Repeat(x*.397f+y*.617f+p.Drops*.618034f,1)*2*MmsMath.PI;
   for(int i=0;i<count;i++)
   {
    float angle=phase+i*2.399963f;
    float fraction=Mathf.Sqrt((i+.5f)/count);
    Vector2 offset=heading*(fraction*Mathf.Cos(angle)*reach+radius*skew*.85f)
       +side*(fraction*Mathf.Sin(angle)*radius);
    Splat(p,x+offset.x,y+offset.y,volume*satellite/count);
   }
   p.ImpactFlow=Vector2.Lerp(p.ImpactFlow,Vector2.ClampMagnitude(tangent*.018f,.12f),volume/Mathf.Max(1e-12f,p.Volume+volume));
  }
  // Route splats across cells instead of clamping them to a rectangular projector edge.
  Patch CellPatch(Patch p,ref int x,ref int y){int dx=Mathf.FloorToInt(x/(float)N),dy=Mathf.FloorToInt(y/(float)N);if(dx==0&&dy==0)return p;x-=dx*N;y-=dy*N;var neighbor=Find(p.Surface,p.X+dx,p.Y+dy,p.Height,p.Transform.forward);if(neighbor!=null)return neighbor;neighbor=Create(p.Surface,p.X+dx,p.Y+dy,p.Height,p.Transform.rotation);neighbor.Receiver=p.Receiver;return neighbor;}
  void WetCell(Patch p,int x,int y,float wet){p=CellPatch(p,ref x,ref y);if(p==null)return;p.Wet[y*N+x]=Mathf.Max(p.Wet[y*N+x],wet);Touch(p,x,y);}
  static void Touch(Patch p,int x,int y){p.MinX=Mathf.Min(p.MinX,x);p.MaxX=Mathf.Max(p.MaxX,x);p.MinY=Mathf.Min(p.MinY,y);p.MaxY=Mathf.Max(p.MaxY,y);p.Dirty=p.ImpactDirty=true;p.Age=0;}
  void Splat(Patch p,float fx,float fy,float volume){int ix=Mathf.FloorToInt(fx),iy=Mathf.FloorToInt(fy);float tx=fx-ix,ty=fy-iy;Add(p,ix,iy,volume*(1-tx)*(1-ty));Add(p,ix+1,iy,volume*tx*(1-ty));Add(p,ix,iy+1,volume*(1-tx)*ty);Add(p,ix+1,iy+1,volume*tx*ty);}
  void Add(Patch p,int x,int y,float volume){if(volume<=0)return;p=CellPatch(p,ref x,ref y);if(p==null)return;int i=y*N+x;p.Depth[i]+=volume*(N*N)/(p.Span*p.Span);p.Wet[i]=Mathf.Max(p.Wet[i],Mathf.Clamp01(p.Depth[i]/.000012f));Touch(p,x,y);}
  void Expand(Patch p,int dx,int dy){if(Find(p.Surface,p.X+dx,p.Y+dy,p.Height,p.Transform.forward)!=null)return;
   Vector3 centre=p.Transform.position+p.Transform.right*(dx*p.Span)+p.Transform.up*(dy*p.Span),normal=p.Transform.forward;int n=Physics.RaycastNonAlloc(centre+normal*.15f,-normal,hits,.3f,~0,QueryTriggerInteraction.Ignore);bool supported=false;for(int i=0;i<n;i++)if(AcceptsWater(hits[i].collider)&&hits[i].collider.transform==p.Surface){supported=true;break;}if(supported){var child=Create(p.Surface,p.X+dx,p.Y+dy,p.Height,p.Transform.rotation);if(child!=null){child.Receiver=p.Receiver;child.Age=p.Age;}}
  }
  void SelectActive(){
   working.Clear();Vector3 centre=Player.main!=null?Player.main.transform.position:actor!=null?actor.position:Vector3.zero;
   foreach(var p in patches){p.Active=false;float distance=p.Distance=(p.Transform.position-centre).sqrMagnitude;if(distance>144)continue;int at=working.Count;for(int i=0;i<working.Count;i++)if(distance<working[i].Distance){at=i;break;}if(at>=ActiveLimit)continue;working.Insert(at,p);if(working.Count>ActiveLimit)working.RemoveAt(ActiveLimit);}
   foreach(var p in working)p.Active=true;
  }
  void Simulate(float dt){
   SelectActive();
   int before=patches.Count;for(int k=0;k<before;k++){var p=patches[k];if(!p.Active)continue;bool west=false,east=false,south=false,north=false;for(int i=0;i<N;i++){west|=p.Depth[i*N]>.000002f;east|=p.Depth[i*N+N-1]>.000002f;south|=p.Depth[i]>.000002f;north|=p.Depth[(N-1)*N+i]>.000002f;}if(west)Expand(p,-1,0);if(east)Expand(p,1,0);if(south)Expand(p,0,-1);if(north)Expand(p,0,1);}
   foreach(var p in working){Array.Clear(p.Delta,0,p.Delta.Length);p.East=Find(p.Surface,p.X+1,p.Y,p.Height,p.Transform.forward);p.North=Find(p.Surface,p.X,p.Y+1,p.Height,p.Transform.forward);}
   pendingDt=dt;simulateCursor=0;
  }
  void SimulatePatch(Patch p,float dt){if(p.Surface==null)return;if(p.SleepDt>0){Upload(p,p.SleepDt);p.SleepDt=0;}
   float Cell=p.Span/N;float flowDt=dt,diffusion=.000004f*flowDt/(Cell*Cell);
   float sx=Vector3.Dot(Vector3.down,p.Transform.right)*flowDt/Cell;
   float sy=Vector3.Dot(Vector3.down,p.Transform.up)*flowDt/Cell;
   Vector2 impulse=p.ImpactFlow*(Mathf.Exp(-p.Age/1.4f)*flowDt/Cell);
    int loX=Mathf.Max(0,p.MinX-1),hiX=Mathf.Min(N-1,p.MaxX+1),loY=Mathf.Max(0,p.MinY-1),hiY=Mathf.Min(N-1,p.MaxY+1);if(p.MaxDepth>1e-7f||p.Dirty)for(int y=loY;y<=hiY;y++)for(int x=loX;x<=hiX;x++){int i=y*N+x;if(x<N-1)Transfer(p,i,p,i+1,diffusion,sx,impulse.x);if(y<N-1)Transfer(p,i,p,i+N,diffusion,sy,impulse.y);}
    for(int i=0;i<N;i++){if(p.East!=null&&p.East.Active)Transfer(p,i*N+N-1,p.East,i*N,diffusion,sx,impulse.x);if(p.North!=null&&p.North.Active)Transfer(p,(N-1)*N+i,p.North,i,diffusion,sy,impulse.y);}
  }
  void Upload(Patch p,float dt){if(p.Surface==null)return;if(p.Uploaded&&!p.Dirty&&p.MaxDepth<1e-7f){p.StainCredit+=dt;if(p.StainCredit<1)return;dt=p.StainCredit;p.StainCredit=0;}float stainDecay=Mathf.Exp(-dt/240f);
   p.Volume=p.MaxDepth=p.MaxWet=0;int minX=N,minY=N,maxX=-1,maxY=-1;int scanMinX=Mathf.Max(0,p.MinX),scanMaxX=Mathf.Min(N-1,p.MaxX),scanMinY=Mathf.Max(0,p.MinY),scanMaxY=Mathf.Min(N-1,p.MaxY);for(int y=scanMinY;y<=scanMaxY;y++)for(int x=scanMinX;x<=scanMaxX;x++){int i=y*N+x;
     float h=Mathf.Max(0,p.Depth[i]+p.Delta[i]);h=Mathf.Max(0,h-Evaporation*dt)*Mathf.Clamp01(1-dt/Mathf.Max(.001f,PuddleSeconds-Mathf.Max(0,p.Age-dt)));p.Depth[i]=h;
     p.Wet[i]=Mathf.Max(Mathf.Clamp01(h/.000022f),p.Wet[i]-dt/Mathf.Max(1,StainSeconds));p.Volume+=h*(p.Span*p.Span/(N*N));p.MaxDepth=Mathf.Max(p.MaxDepth,h);p.MaxWet=Mathf.Max(p.MaxWet,p.Wet[i]);
     float liquid=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.000002f,.000035f,h));float mask=Mathf.Max(p.Wet[i],Mathf.Clamp01(h/.000003f));p.Pixels[i]=new Color32((byte)(Mathf.Clamp01(h/.0005f)*255),(byte)(p.Wet[i]*255),(byte)(liquid*255),(byte)(mask*255));if(h>0||p.Wet[i]>.002f){minX=Mathf.Min(minX,x);maxX=Mathf.Max(maxX,x);minY=Mathf.Min(minY,y);maxY=Mathf.Max(maxY,y);}
    }Array.Clear(p.Delta,0,p.Delta.Length);Publish(p);p.Uploaded=true;p.Dirty=p.ImpactDirty=false;p.Renderer.GetPropertyBlock(lighting);environment.Apply(p.Renderer,lighting);p.Renderer.SetPropertyBlock(lighting);
    p.MinX=minX;p.MaxX=maxX;p.MinY=minY;p.MaxY=maxY;
p.Radius=Mathf.Sqrt(p.Volume/(MmsMath.PI*.00006f));p.Footprint=Mathf.Max(p.Footprint,p.Radius);
  }

  // The normal shader samples one texel either side of a bilinear fetch.
  // Two neighbour texels keep both coverage and refraction continuous.
  void Publish(Patch p){
   bool changed=!p.Uploaded,edgeChanged=false;
   for(int y=p.MinY;y<=p.MaxY;y++)for(int x=p.MinX;x<=p.MaxX;x++){
    int i=y*N+x;var pixel=p.Pixels[i];
    var old=p.PublishedPixels[i];if(pixel.a==old.a && pixel.b==old.b && pixel.r==old.r && pixel.g==old.g)continue;
    changed=true;
    if(x<Gutter||x>=N-Gutter||y<Gutter||y>=N-Gutter)edgeChanged=true;
    p.PublishedPixels[i]=pixel;
   }
   if(!changed)return;
   for(int y=0;y<N;y++)Array.Copy(p.PublishedPixels,y*N,p.ContactPixels,(y+Gutter)*MapSize+Gutter,N);
   SyncGutter(p);
   if(!edgeChanged)return;
   for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
    if(dx==0&&dy==0)continue;
    var neighbour=p.Neighbours[4+dy*3+dx];
    if(neighbour!=null && neighbour.Uploaded)SyncGutter(neighbour);
   }
  }
  void SyncGutter(Patch p){
   for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
    if(dx==0&&dy==0)continue;
    var neighbour=p.Neighbours[4+dy*3+dx];
    int x0=dx<0?-Gutter:dx>0?N:0,x1=dx>0?N+Gutter-1:dx<0?-1:N-1;
    int y0=dy<0?-Gutter:dy>0?N:0,y1=dy>0?N+Gutter-1:dy<0?-1:N-1;
    for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
     p.ContactPixels[(y+Gutter)*MapSize+x+Gutter]=neighbour==null?default(Color32):neighbour.PublishedPixels[(y-dy*N)*N+x-dx*N];
   }
   p.ContactDirty=true;
  }

  void RefreshImpacts(){int work=0;for(int scan=0;scan<patches.Count&&work<2;scan++){var p=patches[(impactCursor++&int.MaxValue)%patches.Count];if(!p.ImpactDirty||p.Surface==null)continue;work++;p.MaxWet=p.MaxDepth=0;for(int y=p.MinY;y<=p.MaxY;y++)for(int x=p.MinX;x<=p.MaxX;x++){int i=y*N+x;float h=p.Depth[i],wet=p.Wet[i];p.MaxWet=Mathf.Max(p.MaxWet,wet);p.MaxDepth=Mathf.Max(p.MaxDepth,h);p.Pixels[i]=new Color32((byte)(Mathf.Clamp01(h/.0005f)*255),(byte)(wet*255),(byte)(Mathf.SmoothStep(0,1,Mathf.InverseLerp(.000002f,.000035f,h))*255),(byte)(Mathf.Max(wet,Mathf.Clamp01(h/.000003f))*255));}Publish(p);p.Uploaded=true;p.ImpactDirty=false; // Do not consume pending transfers or advance drying during a visual refresh.
   // New impacts may lie outside an old crop. A full tile bounds only the projector;
   // transparent map cells still prevent empty parts from rendering.
  }}
  static void Transfer(Patch a,int i,Patch b,int j,float diffusion,float gravity,float impulse){float ha=a.Depth[i],hb=b.Depth[j];
   if(ha<=0 && hb<=0)return;
   float film=Mathf.Max(0,(gravity>=0?ha:hb)-.000014f);
   float slope=gravity*Mathf.Min(.18f,9.81f*film*film/.000003f)+impulse;
   float flux=(ha-hb)*diffusion*(1+Mathf.Min(8,(ha+hb)*1000))+(slope>=0?ha:hb)*slope;flux=Mathf.Clamp(flux,-hb*.24f,ha*.24f);a.Delta[i]-=flux;b.Delta[j]+=flux;if(Mathf.Abs(flux)>1e-12f){a.Dirty=b.Dirty=true;}if(flux>1e-12f){b.MinX=Mathf.Min(b.MinX,j%N);b.MaxX=Mathf.Max(b.MaxX,j%N);b.MinY=Mathf.Min(b.MinY,j/N);b.MaxY=Mathf.Max(b.MaxY,j/N);}else if(flux< -1e-12f){a.MinX=Mathf.Min(a.MinX,i%N);a.MaxX=Mathf.Max(a.MaxX,i%N);a.MinY=Mathf.Min(a.MinY,i/N);a.MaxY=Mathf.Max(a.MaxY,i/N);}}
  public void HideRenderers(){foreach(var p in patches)if(p.Drawn){if(p.Renderer)p.Renderer.enabled=false;p.Drawn=false;}ActiveCount=0;if(ActorModel)WaterSceneCopy.PuddlesVisible=false;}
  public void Step(float dt){if(dt<=0||patches.Count==0){if(ActorModel&&patches.Count==0)WaterSceneCopy.PuddlesVisible=false;return;}frameScales.Clear();long mark=Tick();Shader.SetGlobalFloat("_MMSPoolSeconds",PuddleSeconds);Shader.SetGlobalFloat("_MMSStainSeconds",StainSeconds);VisibilityMs=0;mark=Tick();Vector3 anchor=Player.main?Player.main.transform.position:actor?actor.position:Vector3.zero;bool idle=uploadCursor<0&&simulateCursor<0;for(int k=patches.Count-1;k>=0;k--)if(idle&&(!patches[k].Surface || !patches[k].Renderer || (patches[k].Receiver && !AcceptsWater(patches[k].Receiver)) || (patches[k].Transform.position-anchor).sqrMagnitude>RetainDistanceSquared)){Release(patches[k]);patches.RemoveAt(k);}credit+=dt;bool simulated=credit>=.2f&&uploadCursor<0&&simulateCursor<0;if(simulated){float elapsed=credit;credit=0;Simulate(elapsed);}
   PrepareMs=Millis(mark);mark=Tick();int simulationWork=0;while(simulateCursor>=0&&simulateCursor<working.Count&&simulationWork++<2)SimulatePatch(working[simulateCursor++],pendingDt);if(simulateCursor>=working.Count){simulateCursor=-1;uploadCursor=0;}
   TransportMs=Millis(mark);mark=Tick();int work=0;while(uploadCursor>=0&&uploadCursor<working.Count&&work++<2)Upload(working[uploadCursor++],pendingDt);if(uploadCursor>=working.Count)uploadCursor=-1;
   RefreshImpacts();UploadMs=Millis(mark);mark=Tick();ActiveCount=0;for(int k=patches.Count-1;k>=0;k--){var p=patches[k];p.Age+=dt;if(!p.Active)p.SleepDt+=dt;if(p.Surface==null||p.Age>=PuddleSeconds+StainSeconds||(p.Uploaded&&!p.Dirty&&p.MaxWet<.004f&&p.Volume<1e-14f&&p.Age>.5f)){Release(p);patches.RemoveAt(k);continue;}if(p.ContactDirty){p.ContactMap.SetPixels32(p.ContactPixels);p.ContactMap.Apply(false,false);p.ContactDirty=false;}
   if(simulated)Scale(p);bool show=Visible&&p.Uploaded&&p.MaxWet>.004f;if(p.Drawn!=show){p.Renderer.enabled=show;p.Drawn=show;}if(p.Drawn)ActiveCount++;if(!p.Active)continue;}DisplayMs=Millis(mark);if(ActorModel)WaterSceneCopy.PuddlesVisible=HasVisibleWater;
  }
  public float DepthAt(Vector3 point){foreach(var p in patches){Vector3 local=p.Transform.InverseTransformPoint(point);if(Mathf.Abs(local.x)>1||Mathf.Abs(local.y)>1||Mathf.Abs(local.z)>1)continue;int x=Mathf.Clamp((int)((local.x+1)*.5f*N),0,N-1),y=Mathf.Clamp((int)((local.y+1)*.5f*N),0,N-1);return p.Depth[y*N+x];}return 0;}
  void Release(Patch p){if(p.Renderer)p.Renderer.enabled=false;for(int i=0;i<9;i++){var neighbour=p.Neighbours[i];if(neighbour!=null){neighbour.Neighbours[8-i]=null;if(neighbour.Renderer&&neighbour.ContactMap)SyncGutter(neighbour);}}p.Surface=null;WaterEffectsLifetime.Release(p.ContactMap);if(p.Object!=null)WaterEffectsLifetime.Release(p.Object);}
  public void Dispose(){WaterEffectsLifetime.Release(receiver);WaterEffectsLifetime.Release(baseReceiver);WaterEffectsLifetime.Release(receiverVolume);WaterEffectsLifetime.Release(foundationVolume);WaterSceneCopy.Release();environment.Dispose();foreach(var p in patches)Release(p);patches.Clear();}
 }
}
