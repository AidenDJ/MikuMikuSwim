using System;using UnityEngine;using UnityEngine.Rendering;
namespace MikuPlayerReplacer {
 internal sealed class EnvironmentTransition:IDisposable {
  readonly Vector4[] current=new Vector4[7];bool initialized;Texture target,from;Vector4 currentDecode,fromDecode;RenderTexture blended,snapshot;float progress=1,blendCredit;int frame=-1;
  public bool DiffuseChanging{get;private set;}public Vector4[] SH{get{return current;}}public Texture Cube{get{return progress<1&&blended!=null?blended:target;}}public Vector4 Decode{get{return currentDecode;}}
  public void Step(Vector4[] values,Texture cube,Vector4 decode,float dt){
   if(Application.isPlaying&&frame==Time.frameCount)return;frame=Time.frameCount;dt=Mathf.Clamp(dt,0,.1f);float alpha=1-Mathf.Exp(-dt/ .45f);
   if(!initialized){Array.Copy(values,current,7);target=cube;currentDecode=decode;initialized=true;return;}
   DiffuseChanging=false;for(int i=0;i<7;i++){current[i]=Vector4.Lerp(current[i],values[i],alpha);DiffuseChanging|=(current[i]-values[i]).sqrMagnitude>1e-5f;}
   if(cube!=target){from=Cube;fromDecode=currentDecode;if(from==blended&&blended!=null){EnsureTargets();Graphics.CopyTexture(blended,snapshot);from=snapshot;}target=cube;progress=0;blendCredit=1;}
   currentDecode=Vector4.Lerp(currentDecode,decode,alpha);
   if(progress<1){progress=Mathf.Min(1,progress+dt/.65f);blendCredit+=dt;if(from!=null&&target!=null&&from.dimension==TextureDimension.Cube&&target.dimension==TextureDimension.Cube){EnsureTargets();if(blendCredit>=.04f){blendCredit=0;if(!ReflectionProbe.BlendCubemap(from,target,Mathf.SmoothStep(0,1,progress),blended))progress=1;}}else progress=1;}
  }
  void EnsureTargets(){if(blended!=null)return;blended=Create("MMS blended environment");snapshot=Create("MMS interrupted environment");}
  static RenderTexture Create(string name){var rt=new RenderTexture(64,64,0,RenderTextureFormat.ARGBHalf){name=name,dimension=TextureDimension.Cube,useMipMap=true,autoGenerateMips=false};rt.Create();return rt;}
  public void Dispose(){if(blended!=null){blended.Release();WaterEffectsLifetime.Release(blended);}if(snapshot!=null){snapshot.Release();WaterEffectsLifetime.Release(snapshot);}blended=snapshot=null;}
 }
}
