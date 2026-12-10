using System.Collections.Generic;using UnityEngine;using UnityEngine.Rendering;using UnityEngine.XR;
namespace MikuPlayerReplacer {
 // Capture the opaque scene in the camera that actually draws the water. A
 // shared named GrabPass can retain another camera's image in layered views.
 internal static class WaterSceneCopy {
  sealed class Capture {public CommandBuffer Copy,Actor,Release;public int Width,Height;public bool AddedDepth;}
  static readonly Dictionary<Camera,Capture> captures=new Dictionary<Camera,Capture>();static readonly int Texture=Shader.PropertyToID("_MMS_WaterScene");static readonly int TexelSize=Shader.PropertyToID("_MMS_WaterScene_TexelSize");static int users,mask;public static bool Active=true;
  static readonly int ActorDepth=Shader.PropertyToID("_MMSPuddleActorDepth");
  static readonly int HasActor=Shader.PropertyToID("_MMSPuddleHasActor");
  static readonly Dictionary<Material,Material> actorMaterials=new Dictionary<Material,Material>();
  static SkinnedMeshRenderer[] actors;
  static readonly List<Material> slots=new List<Material>();
  public static bool PuddlesVisible;
  public static void SetPuddleActor(SkinnedMeshRenderer[] renderers)
  {
   foreach(var material in actorMaterials.Values)WaterEffectsLifetime.Release(material);
   actorMaterials.Clear();actors=renderers;PuddlesVisible=false;
  }
  public static int CameraCount{get{return captures.Count;}}
  public static void Acquire(int layerMask){mask|=layerMask;Active=true;if(users++==0)Camera.onPreCull+=Prepare;}
  public static void Release(){if(users>0)users--;if(users!=0)return;Camera.onPreCull-=Prepare;foreach(var p in captures)Dispose(p.Key,p.Value);captures.Clear();mask=0;}
  static void Dispose(Camera camera,Capture c){if(camera!=null){camera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha,c.Copy);camera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha,c.Actor);camera.RemoveCommandBuffer(CameraEvent.AfterEverything,c.Release);if(c.AddedDepth)camera.depthTextureMode&=~DepthTextureMode.Depth;}c.Copy.Release();c.Actor.Release();c.Release.Release();}
  static void Prepare(Camera camera){if(camera==null||camera.cameraType!=CameraType.Game||(camera.cullingMask&mask)==0)return;if(!Active){Capture old;if(captures.TryGetValue(camera,out old)){Dispose(camera,old);captures.Remove(camera);}return;}Capture existing;if(captures.TryGetValue(camera,out existing)){if(existing.Width==camera.pixelWidth&&existing.Height==camera.pixelHeight){RecordActor(camera,existing);return;}Dispose(camera,existing);captures.Remove(camera);}
   bool addedDepth=(camera.depthTextureMode&DepthTextureMode.Depth)==0;camera.depthTextureMode|=DepthTextureMode.Depth;var descriptor=camera.targetTexture!=null?camera.targetTexture.descriptor:new RenderTextureDescriptor(Mathf.Max(1,camera.pixelWidth),Mathf.Max(1,camera.pixelHeight),camera.allowHDR?RenderTextureFormat.DefaultHDR:RenderTextureFormat.ARGB32,0);if(camera.stereoEnabled&&XRSettings.enabled)descriptor=XRSettings.eyeTextureDesc;if(!camera.stereoEnabled){descriptor.width=Mathf.Max(32,descriptor.width/2);descriptor.height=Mathf.Max(32,descriptor.height/2);}descriptor.depthBufferBits=0;descriptor.msaaSamples=1;
   var copy=new CommandBuffer{name="MMS water: own camera opaque scene"};copy.GetTemporaryRT(Texture,descriptor,FilterMode.Bilinear);copy.Blit(BuiltinRenderTextureType.CurrentActive,Texture);copy.SetGlobalTexture(Texture,new RenderTargetIdentifier(Texture));copy.SetGlobalVector(TexelSize,new Vector4(1f/descriptor.width,1f/descriptor.height,descriptor.width,descriptor.height));var release=new CommandBuffer{name="MMS water: release camera scene"};release.ReleaseTemporaryRT(Texture);var actor=new CommandBuffer{name="MMS water: character depth"};camera.AddCommandBuffer(CameraEvent.BeforeForwardAlpha,copy);camera.AddCommandBuffer(CameraEvent.BeforeForwardAlpha,actor);camera.AddCommandBuffer(CameraEvent.AfterEverything,release);var capture=new Capture{Copy=copy,Actor=actor,Release=release,Width=camera.pixelWidth,Height=camera.pixelHeight,AddedDepth=addedDepth};captures.Add(camera,capture);RecordActor(camera,capture);
  }
  static void RecordActor(Camera camera,Capture capture)
  {
   var commands=capture.Actor;commands.Clear();
   var release=capture.Release;release.Clear();release.ReleaseTemporaryRT(Texture);
   bool active=PuddlesVisible&&actors!=null;
   commands.SetGlobalFloat(HasActor,active?1:0);
   if(!active)return;
   commands.GetTemporaryRT(ActorDepth,Mathf.Max(1,camera.pixelWidth),Mathf.Max(1,camera.pixelHeight),24,FilterMode.Point,RenderTextureFormat.RFloat,RenderTextureReadWrite.Linear);
   commands.SetRenderTarget(new RenderTargetIdentifier(ActorDepth));
   commands.ClearRenderTarget(true,true,Color.clear);
   foreach(var skin in actors)
   {
    if(!skin||!skin.enabled||skin.forceRenderingOff||!skin.gameObject.activeInHierarchy||skin.shadowCastingMode==ShadowCastingMode.ShadowsOnly||!skin.sharedMesh)continue;
    if((camera.cullingMask&(1<<skin.gameObject.layer))==0)continue;
    skin.GetSharedMaterials(slots);
    int count=Mathf.Min(slots.Count,skin.sharedMesh.subMeshCount);
    for(int i=0;i<count;i++)if(slots[i])commands.DrawRenderer(skin,ActorMaterial(slots[i]),i,0);
   }
   commands.SetGlobalTexture(ActorDepth,new RenderTargetIdentifier(ActorDepth));
   commands.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
   release.SetGlobalFloat(HasActor,0);
   release.ReleaseTemporaryRT(ActorDepth);
  }

  static Material ActorMaterial(Material source)
  {
   if(actorMaterials.TryGetValue(source,out var material))return material;
   material=new Material(WaterEffectShaders.ActorDepth);
   bool alpha=source.IsKeywordEnabled("_ALPHATEST_ON")||source.renderQueue>=2450;
   if(alpha)
   {
    material.SetTexture("_ActorAlpha",source.mainTexture??Texture2D.whiteTexture);
    material.SetTextureScale("_ActorAlpha",source.mainTextureScale);
    material.SetTextureOffset("_ActorAlpha",source.mainTextureOffset);
    material.SetFloat("_ActorOpacity",source.HasProperty("_Color")?source.GetColor("_Color").a:1);
    material.SetFloat("_ActorCutoff",source.IsKeywordEnabled("_ALPHATEST_ON")&&source.HasProperty("_Cutoff")?Mathf.Max(.01f,source.GetFloat("_Cutoff")):.06f);
   }
   if(source.HasProperty("_Cull"))material.SetInt("_ActorCull",source.GetInt("_Cull"));
   actorMaterials.Add(source,material);
   return material;
  }
 }
}
