using UnityEngine;
using UnityEngine.Rendering;
namespace MikuPlayerReplacer {
 // Water renderers are created after the model's SkyApplier renderer list.
 // Bind the same biome/base IBL explicitly, without adding emissive light.
 internal sealed class WaterEnvironment:System.IDisposable {
  readonly EnvironmentTransition transition=new EnvironmentTransition();
  readonly SkyApplier sky;readonly Vector4[] packed=new Vector4[7];
  static readonly string[] SH={"unity_SHAr","unity_SHAg","unity_SHAb","unity_SHBr","unity_SHBg","unity_SHBb","unity_SHC"};
  public WaterEnvironment(Transform source){for(var node=source;node!=null;node=node.parent){sky=node.GetComponent<SkyApplier>();if(sky!=null)break;}}
  public bool HasReflection{get{return sky!=null&&sky.InspectorApplySky!=null&&sky.InspectorApplySky.SpecularCube!=null;}}
  public void Apply(Renderer renderer,MaterialPropertyBlock block){
   if(sky==null||sky.InspectorApplySky==null)return;var environment=sky.InspectorApplySky;
   if(environment.SH!=null&&environment.SH.cBuffer!=null&&environment.SH.cBuffer.Length>=9){NativeVrmLighting.Pack(environment.SH.cBuffer,environment.MasterIntensity*environment.DiffIntensity,packed);renderer.lightProbeUsage=LightProbeUsage.CustomProvided;}
   var cube=environment.SpecularCube;var targetDecode=cube!=null?NativeVrmLighting.SpecularDecode(cube,environment.HDRSpec,environment.MasterIntensity*environment.SpecIntensity):new Vector4(1,1,0,0);transition.Step(packed,cube,targetDecode,Time.unscaledDeltaTime);for(int i=0;i<7;i++)block.SetVector(SH[i],transition.SH[i]);cube=transition.Cube;if(cube!=null){block.SetTexture("unity_SpecCube0",cube);block.SetTexture("unity_SpecCube1",cube);var decode=transition.Decode;block.SetVector("unity_SpecCube0_HDR",decode);block.SetVector("unity_SpecCube1_HDR",decode);renderer.reflectionProbeUsage=ReflectionProbeUsage.Simple;}
  }
  public void Dispose(){transition.Dispose();}
 }
}
