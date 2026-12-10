using System;using System.Linq;using UnityEngine;using UnityEngine.Rendering;
namespace MikuPlayerReplacer{
 internal sealed class PbrShadowProbe:MonoBehaviour{
 Action<string> log;float due;string model;
 public void Begin(string id,Action<string> output){model=id;log=output;due=Time.unscaledTime+2f;}
 void Update(){if(log==null||Time.unscaledTime<due)return;
 log("PBR shadow state model="+model+" quality="+QualitySettings.shadows+" distance="+QualitySettings.shadowDistance+" cascades="+QualitySettings.shadowCascades+" camera="+(Camera.main!=null?Camera.main.actualRenderingPath.ToString():"none"));
 foreach(var r in GetComponentsInChildren<Renderer>(true)){
 var materials=r.sharedMaterials;if(!materials.Any(m=>m!=null&&(m.shader.name=="MMS/NativePBR"||m.GetTag("MMS_NativeVRM",false)=="1")))continue;
 log("PBR shadow renderer="+r.name+" enabled="+r.enabled+" layer="+r.gameObject.layer+" cast="+r.shadowCastingMode+" receive="+MmsGraphics.ReceiveShadows(r));
 foreach(var m in materials.Where(m=>m!=null))log("PBR shadow material="+m.name+" shader="+m.shader.name+" queue="+m.renderQueue+" emission="+(m.HasProperty("_EmissionColor")?m.GetColor("_EmissionColor").ToString():"none")+" alpha="+(m.HasProperty("_Color")?m.color.a.ToString("F3"):"none")+" src="+(m.HasProperty("_SrcBlend")?m.GetFloat("_SrcBlend").ToString():"none")+" dst="+(m.HasProperty("_DstBlend")?m.GetFloat("_DstBlend").ToString():"none")+" zwrite="+(m.HasProperty("_ZWrite")?m.GetFloat("_ZWrite").ToString():"none")+" keywords="+string.Join(",",m.shaderKeywords)+" texture="+(m.mainTexture!=null?m.mainTexture.name:"none"));
 }
 foreach(var l in UnityEngine.Object.FindObjectsOfType<Light>())if(l.enabled&&l.gameObject.activeInHierarchy)log("PBR shadow light="+l.name+" type="+l.type+" shadows="+l.shadows+" strength="+l.shadowStrength+" intensity="+l.intensity+" mask="+l.cullingMask);
 log=null;Destroy(this);}
 }
}
