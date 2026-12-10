using System;using System.IO;using System.Reflection;using System.Collections.Generic;using UnityEngine;using UnityEngine.Rendering;
namespace MikuPlayerReplacer
{
 internal static class WaterEffectsLifetime {public static void Release(UnityEngine.Object obj){if(obj==null)return;if(Application.isPlaying)UnityEngine.Object.Destroy(obj);else UnityEngine.Object.DestroyImmediate(obj);}}
 internal static class WaterEffectShaders
 {
  static Shader drop,film,puddle,actorDepth;static Texture2D normal;public static Texture2D RainDrops,RainDrips,RainMask,RainWet,RainWet2;
  public static Texture2D Normal { get { Load();return normal; } }
  public static Shader Drop { get { Load();return drop; } }
  public static Shader Puddle {get{Load();return puddle;}}
  public static Shader ActorDepth { get { Load();return actorDepth; } }
  public static Shader Film { get { Load();return film; } }
  public static bool Ready{get{return drop!=null&&film!=null&&puddle!=null&&actorDepth!=null&&normal!=null;}}public static Exception PreloadError;static bool loading;
  public static System.Collections.IEnumerator PreloadAsync(){if(Ready)yield break;if(loading){while(loading)yield return null;yield break;}loading=true;PreloadError=null;var read=System.Threading.Tasks.Task.Run(()=>{using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("MMS.WaterEffects")){if(stream==null)throw new InvalidOperationException("Embedded water shaders missing");using(var buffer=new MemoryStream()){stream.CopyTo(buffer);return buffer.ToArray();}}});while(!read.IsCompleted)yield return null;if(read.IsFaulted){PreloadError=read.Exception;loading=false;yield break;}AssetBundleCreateRequest request=null;try{request=AssetBundle.LoadFromMemoryAsync(read.Result);}catch(Exception e){PreloadError=e;}if(request==null){loading=false;yield break;}yield return request;var bundle=request.assetBundle;if(bundle==null){PreloadError=new InvalidOperationException("Cannot asynchronously load water effects");loading=false;yield break;}var assets=bundle.LoadAllAssetsAsync();yield return assets;try{drop=bundle.LoadAsset<Shader>("Assets/WaterDrop.shader");film=bundle.LoadAsset<Shader>("Assets/WetFilm.shader");puddle=bundle.LoadAsset<Shader>("Assets/WetPuddle.shader");actorDepth=bundle.LoadAsset<Shader>("Assets/PuddleActorDepth.shader");normal=bundle.LoadAsset<Texture2D>("Assets/WaterFlowNormal.asset");RainDrops=bundle.LoadAsset<Texture2D>("Assets/MMS_rain_drops.asset");RainDrips=bundle.LoadAsset<Texture2D>("Assets/MMS_rain_drips.asset");RainMask=bundle.LoadAsset<Texture2D>("Assets/MMS_rain_drips_mask.asset");RainWet=bundle.LoadAsset<Texture2D>("Assets/MMS_Leak.asset");RainWet2=bundle.LoadAsset<Texture2D>("Assets/MMS_clouds.asset");if(!Ready)throw new InvalidOperationException("Water preload assets incomplete");drop.hideFlags=film.hideFlags=puddle.hideFlags=actorDepth.hideFlags=HideFlags.DontUnloadUnusedAsset;}catch(Exception e){PreloadError=e;}bundle.Unload(false);loading=false;}
  static void Load(){if(Ready)return;
   using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("MMS.WaterEffects")){
    if(stream==null)throw new InvalidOperationException("Embedded water shaders missing");byte[] bytes=new byte[checked((int)stream.Length)];int n=0;while(n<bytes.Length){int read=stream.Read(bytes,n,bytes.Length-n);if(read==0)throw new EndOfStreamException();n+=read;}
    var bundle=AssetBundle.LoadFromMemory(bytes);if(bundle==null)throw new InvalidOperationException("Cannot load water shader bundle");
    try{drop=bundle.LoadAsset<Shader>("Assets/WaterDrop.shader");film=bundle.LoadAsset<Shader>("Assets/WetFilm.shader");puddle=bundle.LoadAsset<Shader>("Assets/WetPuddle.shader");actorDepth=bundle.LoadAsset<Shader>("Assets/PuddleActorDepth.shader");normal=bundle.LoadAsset<Texture2D>("Assets/WaterFlowNormal.asset");RainDrops=bundle.LoadAsset<Texture2D>("Assets/MMS_rain_drops.asset");RainDrips=bundle.LoadAsset<Texture2D>("Assets/MMS_rain_drips.asset");RainMask=bundle.LoadAsset<Texture2D>("Assets/MMS_rain_drips_mask.asset");RainWet=bundle.LoadAsset<Texture2D>("Assets/MMS_Leak.asset");RainWet2=bundle.LoadAsset<Texture2D>("Assets/MMS_clouds.asset");if(drop==null||film==null||normal==null||puddle==null||actorDepth==null||!puddle.isSupported||!drop.isSupported||!film.isSupported)throw new InvalidOperationException("Unsupported water shaders");drop.hideFlags=film.hideFlags=HideFlags.DontUnloadUnusedAsset;}finally{bundle.Unload(false);}
   }
  }
 }
 internal struct SurfaceFlowStamp {public SkinnedMeshRenderer Source;public Vector3 A,B,Normal,RestA,RestB,RestNormal;public float Width,Amount,Retention;public bool Moving;}
 internal sealed class WetSurfaceFilm:IDisposable
 {
  sealed class Surface { public SkinnedMeshRenderer Source,Overlay;public int[] Groups;public uint[] Counts;public Mesh Mesh;public Material[] Materials;public WaterEnvironment Environment; }
  readonly List<Surface> surfaces=new List<Surface>();readonly SkinnedMeshRenderer[] sources;int pending;int vertexBudget=500000;
  public float BaseWet;public bool LocalWetOnly;public float RunoffBurst;public Camera ViewCamera;readonly SurfaceFlowStamp[] selected=new SurfaceFlowStamp[16];readonly float[] scores=new float[16];
  public SkinnedMeshRenderer HairSource;
  List<SurfaceFlowStamp> moisture,moving;readonly Vector4[] moistureP=new Vector4[32],moistureN=new Vector4[32],movingA=new Vector4[16],movingB=new Vector4[16],movingN=new Vector4[16];
  public void SetMoisture(List<SurfaceFlowStamp> value){moisture=value;}
  public void SetMoving(List<SurfaceFlowStamp> value){moving=value;}
  readonly Dictionary<SkinnedMeshRenderer,List<SurfaceFlowStamp>> groupedFlows=new Dictionary<SkinnedMeshRenderer,List<SurfaceFlowStamp>>();
  List<SurfaceFlowStamp> flows;readonly Vector4[] flowA=new Vector4[16],flowB=new Vector4[16],flowN=new Vector4[16];
  public bool Visible=true;public int DrawCalls{get;private set;}public int VisibleSurfaces{get;private set;}public int RenderedFlows{get;private set;}public int ReflectedSurfaces{get;private set;}
  public void RefreshCameraVisibility()
  {
   foreach(var surface in surfaces)
    if(surface.Overlay)surface.Overlay.forceRenderingOff=!SourceColorVisible(surface.Source);
  }
  private static bool SourceColorVisible(SkinnedMeshRenderer source)
   => source&&source.enabled&&!source.forceRenderingOff&&source.gameObject.activeInHierarchy
    &&source.shadowCastingMode!=ShadowCastingMode.ShadowsOnly;
  public void SetFlows(List<SurfaceFlowStamp> value){flows=value;}
  Material material;Texture2D normal;MaterialPropertyBlock block=new MaterialPropertyBlock();
  bool surfaceDecals;
  static readonly int Wet=Shader.PropertyToID("_Wet"),Water=Shader.PropertyToID("_WaterY"),Interior=Shader.PropertyToID("_DryInterior"),Drain=Shader.PropertyToID("_DrainTime");
  public int SurfaceCount {get{return surfaces.Count;}}
  public WetSurfaceFilm(SkinnedMeshRenderer[] source){sources=source;material=new Material(WaterEffectShaders.Film){name="MMS_FlowingWaterFilm"};normal=FlowTexture();material.SetTexture("_FlowNormal",normal);material.SetTexture("_RainDrops",WaterEffectShaders.RainDrops);material.SetTexture("_RainDrips",WaterEffectShaders.RainDrips);material.SetTexture("_RainMask",WaterEffectShaders.RainMask);material.SetTexture("_RainWet",WaterEffectShaders.RainWet);material.SetTexture("_RainWet2",WaterEffectShaders.RainWet2);}
  public void EnableSurfaceDecals()
  {
   surfaceDecals=true;
  }
  static bool IsEyeMaterial(string name)
  {
   name=name.ToLowerInvariant();
   return name.Contains("eye")||name.Contains("iris")||name.Contains("pupil")
    ||name.Contains("lash")||name.Contains("瞳")||name.Contains("眼")||name.Contains("まつげ");
  }
  static Texture2D FlowTexture(){return WaterEffectShaders.Normal;}
  Mesh preparingMesh;List<Material> preparingMaterials;System.Collections.IEnumerator preparing;public bool Prepared{get;private set;}
  public bool PrepareNext(){if(Prepared)return true;if(preparing==null)preparing=PrepareSurfaces();if(!preparing.MoveNext()){Prepared=true;preparing=null;}return Prepared;}
  System.Collections.IEnumerator PrepareSurfaces(){
   while(pending<sources.Length){var source=sources[pending++];if(source!=null&&source.sharedMesh!=null&&source.sharedMesh.isReadable&&(surfaceDecals||source.sharedMesh.vertexCount<=vertexBudget)){
    var mesh=preparingMesh=UnityEngine.Object.Instantiate(source.sharedMesh);mesh.name="MMS_WaterFilmSurface";mesh.SetUVs(2,new List<Vector3>(mesh.vertices));mesh.SetUVs(3,new List<Vector3>(mesh.normals));var original=source.sharedMaterials;var slotGroups=new int[mesh.subMeshCount];var slotCounts=new uint[mesh.subMeshCount];var groups=new Dictionary<string,int>();var indices=new List<List<int>>();var materials=preparingMaterials=new List<Material>();
    for(int slot=0;slot<mesh.subMeshCount;slot++){var src=slot<original.Length?original[slot]:null;if(src&&IsEyeMaterial(src.name)){slotGroups[slot]=-1;slotCounts[slot]=source.sharedMesh.GetIndexCount(slot);continue;}float smooth=src!=null&&src.HasProperty("_Glossiness")?src.GetFloat("_Glossiness"):src!=null&&src.HasProperty("_Smoothness")?src.GetFloat("_Smoothness"):.35f;Texture map=src!=null&&src.IsKeywordEnabled("_METALLICGLOSSMAP")?src.GetTexture("_MetallicGlossMap"):null;bool alpha=src!=null&&(src.IsKeywordEnabled("_ALPHATEST_ON")||src.renderQueue>=2450||src.GetTag("RenderType",false)=="TransparentCutout"||src.GetTag("RenderType",false)=="Transparent");Texture alphaMap=alpha?src.mainTexture:null;float cutoff=alpha&&src.HasProperty("_Cutoff")?src.GetFloat("_Cutoff"):.05f;float opacity=alpha&&src.HasProperty("_Color")?src.GetColor("_Color").a:1;Vector2 alphaScale=alpha?src.mainTextureScale:Vector2.one,alphaOffset=alpha?src.mainTextureOffset:Vector2.zero;
    int cull=surfaceDecals&&src!=null&&src.HasProperty("_Cull")?src.GetInt("_Cull"):(int)CullMode.Back; string key=cull+":"+(src!=null&&src.mainTexture!=null?src.mainTexture.GetInstanceID():0)+":"+(src!=null&&src.HasProperty("_Color")?src.GetColor("_Color").ToString():"white")+":"+(map!=null?map.GetInstanceID():0)+":"+Mathf.RoundToInt(smooth*8)+":"+(alphaMap!=null?alphaMap.GetInstanceID():0)+":"+cutoff+":"+opacity+":"+alphaScale+":"+alphaOffset;int group;if(!groups.TryGetValue(key,out group)){group=indices.Count;groups.Add(key,group);indices.Add(new List<int>());var wetMaterial=new Material(material);if(surfaceDecals){wetMaterial.EnableKeyword("MMS_WET_DECALS");wetMaterial.SetInt("_SourceCull",cull);}wetMaterial.SetFloat("_MMSSurfaceHair",source==HairSource||src!=null&&LongHairGeometry.IsHairMaterialName(src.name)?1:0);wetMaterial.SetFloat("_Smoothness",smooth);if(src!=null){if(src.mainTexture!=null){wetMaterial.SetTexture("_SourceColorMap",src.mainTexture);wetMaterial.SetTextureScale("_SourceColorMap",src.mainTextureScale);wetMaterial.SetTextureOffset("_SourceColorMap",src.mainTextureOffset);}if(src.HasProperty("_Color"))wetMaterial.SetColor("_SourceTint",src.GetColor("_Color"));}wetMaterial.SetFloat("_SourceCutoff",cutoff);wetMaterial.SetFloat("_SourceOpacity",opacity);wetMaterial.SetFloat("_HasSourceAlpha",alpha?1:0);if(alphaMap!=null){wetMaterial.SetTexture("_SourceAlpha",alphaMap);wetMaterial.SetTextureScale("_SourceAlpha",alphaScale);wetMaterial.SetTextureOffset("_SourceAlpha",alphaOffset);}wetMaterial.SetFloat("_HasSmoothMap",map!=null?1:0);if(map!=null){wetMaterial.SetTexture("_SmoothMap",map);wetMaterial.SetTextureScale("_SmoothMap",src.GetTextureScale("_MetallicGlossMap"));wetMaterial.SetTextureOffset("_SmoothMap",src.GetTextureOffset("_MetallicGlossMap"));}materials.Add(wetMaterial);}slotGroups[slot]=group;slotCounts[slot]=source.sharedMesh.GetIndexCount(slot);indices[group].AddRange(mesh.GetTriangles(slot));if(slot%4==3)yield return null;}
    if(indices.Count==0){WaterEffectsLifetime.Release(mesh);preparingMesh=null;preparingMaterials=null;continue;} mesh.subMeshCount=indices.Count;for(int slot=0;slot<indices.Count;slot++)mesh.SetTriangles(indices[slot],slot,false);vertexBudget-=mesh.vertexCount;
    var go=new GameObject("MMS_WaterFilm");go.layer=source.gameObject.layer;go.transform.SetParent(source.transform,false);var skin=go.AddComponent<SkinnedMeshRenderer>();skin.enabled=false;skin.sharedMesh=mesh;skin.sharedMaterials=materials.ToArray();skin.bones=source.bones;skin.quality=source.quality;skin.rootBone=source.rootBone;skin.localBounds=source.localBounds;skin.updateWhenOffscreen=false;skin.shadowCastingMode=ShadowCastingMode.Off;skin.receiveShadows=true;surfaces.Add(new Surface{Groups=slotGroups,Counts=slotCounts,Source=source,Overlay=skin,Mesh=mesh,Materials=materials.ToArray(),Environment=new WaterEnvironment(source.transform)});preparingMesh=null;preparingMaterials=null;
   }yield return null;}

  }
  public void Step(float wet,float water,bool interior,float drainTime){
   // Prepare one renderer per frame during immersion, rather than rebuilding at exit.
   if(wet>.01f)PrepareNext();
   foreach(var group in groupedFlows.Values)group.Clear();
   if(Visible && flows!=null)foreach(var f in flows){
    if(!f.Source)continue;
    List<SurfaceFlowStamp> group;
    if(!groupedFlows.TryGetValue(f.Source,out group))groupedFlows.Add(f.Source,group=new List<SurfaceFlowStamp>());
    group.Add(f);
   }
   Vector3 eye=ViewCamera!=null?ViewCamera.transform.position:Vector3.zero;
   DrawCalls=VisibleSurfaces=RenderedFlows=ReflectedSurfaces=0;
   foreach(var surface in surfaces){if(surface.Source==null||surface.Overlay==null)continue;SyncVisibility(surface);bool sourceVisible=SourceColorVisible(surface.Source);surface.Overlay.forceRenderingOff=!sourceVisible;bool visible=Visible&&wet>.005f&&sourceVisible
     &&(interior||surfaceDecals||float.IsNaN(water)||surface.Source.bounds.max.y>water);
    surface.Overlay.enabled=visible;if(!visible)continue;VisibleSurfaces++;DrawCalls+=surface.Materials.Length;
    surface.Source.GetPropertyBlock(block);
    block.SetFloat("_BaseWet",BaseWet);block.SetFloat("_LocalWetOnly",LocalWetOnly?1:0);block.SetFloat("_RunoffBurst",RunoffBurst);block.SetFloat(Wet,wet);block.SetFloat(Water,float.IsNaN(water)?-100000:water);block.SetFloat(Interior,interior?1:0);block.SetFloat(Drain,drainTime);
    float worldScale=Mathf.Max(.001f,surface.Source.transform.lossyScale.magnitude/1.73205f);
    int count=0;List<SurfaceFlowStamp> groupFlows;if(groupedFlows.TryGetValue(surface.Source,out groupFlows))foreach(var flow in groupFlows){
     float score=flow.Amount;
     if(ViewCamera!=null){Vector3 toView=eye-(flow.A+flow.B)*.5f;float facing=flow.Normal.sqrMagnitude>.1f?Mathf.Max(0,Vector3.Dot(flow.Normal,toView.normalized)):1;score*=(.05f+facing)/(.2f+toView.sqrMagnitude);}
     int at=count;for(int i=0;i<count;i++)if(score>scores[i]){at=i;break;}if(at>=16)continue;for(int j=Mathf.Min(count,15);j>at;j--){scores[j]=scores[j-1];selected[j]=selected[j-1];}scores[at]=score;selected[at]=flow;count=Mathf.Min(16,count+1);
    }
    count=Mathf.Min(count,16);for(int i=0;i<count;i++){var flow=selected[i];flowA[i]=new Vector4(flow.RestA.x,flow.RestA.y,flow.RestA.z,flow.Width/worldScale);flowB[i]=new Vector4(flow.RestB.x,flow.RestB.y,flow.RestB.z,Mathf.Clamp01(flow.Amount));flowN[i]=new Vector4(flow.RestNormal.x,flow.RestNormal.y,flow.RestNormal.z,0);}
    int mc=0;if(moisture!=null)foreach(var f in moisture){if(f.Source!=surface.Source||mc>=32)continue;moistureP[mc]=new Vector4(f.RestA.x,f.RestA.y,f.RestA.z,f.Width/worldScale);moistureN[mc++]=new Vector4(f.RestNormal.x,f.RestNormal.y,f.RestNormal.z,f.Amount);}block.SetInt("_MoistureCount",mc);if(mc>0){block.SetVectorArray("_MoistureP",moistureP);block.SetVectorArray("_MoistureN",moistureN);}
    int rc=0;if(moving!=null)foreach(var f in moving){if(f.Source!=surface.Source)continue;float priority=f.Width;if(ViewCamera!=null){Vector3 toView=eye-f.B;priority*=Mathf.Max(.01f,Vector3.Dot(f.Normal,toView.normalized))/(.2f+toView.sqrMagnitude);}int at=rc;for(int i=0;i<rc;i++)if(priority>scores[i]){at=i;break;}if(at>=16)continue;for(int i=Mathf.Min(rc,15);i>at;i--){scores[i]=scores[i-1];selected[i]=selected[i-1];}scores[at]=priority;selected[at]=f;rc=Mathf.Min(16,rc+1);}for(int i=0;i<rc;i++){var f=selected[i];movingA[i]=new Vector4(f.RestA.x,f.RestA.y,f.RestA.z,f.Width/worldScale);movingB[i]=new Vector4(f.RestB.x,f.RestB.y,f.RestB.z,f.Amount);movingN[i]=new Vector4(f.RestNormal.x,f.RestNormal.y,f.RestNormal.z,0);}block.SetInt("_MovingCount",rc);if(rc>0){block.SetVectorArray("_MovingA",movingA);block.SetVectorArray("_MovingB",movingB);block.SetVectorArray("_MovingN",movingN);}
    surface.Environment.Apply(surface.Overlay,block);RenderedFlows+=count;if(surface.Environment.HasReflection)ReflectedSurfaces++;
    block.SetInt("_FlowCount",count);if(count>0){block.SetVectorArray("_FlowA",flowA);block.SetVectorArray("_FlowB",flowB);block.SetVectorArray("_FlowN",flowN);}surface.Overlay.SetPropertyBlock(block);
    // Preserve facial morphs without baking or rewriting any skinned vertices.
    if(Time.frameCount%4==0)for(int i=0;i<surface.Mesh.blendShapeCount;i++)surface.Overlay.SetBlendShapeWeight(i,surface.Source.GetBlendShapeWeight(i));
   }
   visibilityDirty=false;
  }
  bool visibilityDirty;
  public void InvalidateVisibility(){visibilityDirty=true;}
  void SyncVisibility(Surface s){var source=s.Source.sharedMesh;if(source==null||source.subMeshCount!=s.Groups.Length)return;bool changed=visibilityDirty;for(int i=0;i<s.Counts.Length;i++)changed|=source.GetIndexCount(i)!=s.Counts[i];if(!changed)return;var lists=new List<int>[s.Materials.Length];for(int i=0;i<lists.Length;i++)lists[i]=new List<int>();for(int i=0;i<s.Groups.Length;i++){s.Counts[i]=source.GetIndexCount(i);if(s.Groups[i]>=0)lists[s.Groups[i]].AddRange(source.GetTriangles(i));}for(int i=0;i<lists.Length;i++)s.Mesh.SetTriangles(lists[i],i,false);}
  public void Dispose(){if(preparingMesh!=null)WaterEffectsLifetime.Release(preparingMesh);if(preparingMaterials!=null)foreach(var m in preparingMaterials)WaterEffectsLifetime.Release(m);foreach(var s in surfaces){s.Environment.Dispose();if(s.Overlay!=null)WaterEffectsLifetime.Release(s.Overlay.gameObject);if(s.Mesh!=null)WaterEffectsLifetime.Release(s.Mesh);foreach(var m in s.Materials)if(m!=null)WaterEffectsLifetime.Release(m);}surfaces.Clear();if(material!=null)WaterEffectsLifetime.Release(material);}
 }
}
