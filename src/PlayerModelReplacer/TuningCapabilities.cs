using System.Linq;using UnityEngine;
namespace MikuPlayerReplacer {
 internal enum TuningFeature {Any,Hair,LegacyHair,LegacyContact,Physics,Cloth,Skirt,Clothes,Accessories,PmxRoots,PmxVisibility,AuthoredEmission}
 public sealed partial class MikuPlayerReplacerPlugin {
  internal bool CanPartGlow(string name){
   Material material=null;var data=_previewHairData??_data;
   if(_previewRoot!=null&&_previewMaterials!=null&&_previewMaterialNames!=null){int i=_previewMaterialNames.IndexOf(name);if(i>=0&&i<_previewMaterials.Count)material=_previewMaterials[i];}
   else if(_data!=null&&(_previewRoot==null||PartModelId==_currentModelId)){int i=_data.Materials.FindIndex(m=>m.Name==name);if(i>=0&&i<_materials.Count)material=_materials[i];}
   if(material==null&&data!=null){var definition=data.Materials.Find(m=>m.Name==name);if(definition!=null)material=definition.NativeMaterial;}
   return material==null||(!material.name.StartsWith("Miku_FlatFace_",System.StringComparison.Ordinal)&&!material.name.StartsWith("Miku_AuthoredHidden_",System.StringComparison.Ordinal)&&(material.HasProperty("_MMSMaterialGlow")||material.HasProperty("_EmissionColor")||material.HasProperty("_GlowStrength")));
  }
  internal bool HasTuningFeature(TuningFeature feature){
   if(feature==TuningFeature.Any)return true;
   if(feature==TuningFeature.PmxVisibility){var d=_previewHairData??_data;return d!=null&&d.NativeVrm==null&&d.Bones.Any(b=>b.SecondaryMotion==1);}
   if(feature==TuningFeature.PmxRoots){var d=_previewHairData??_data;return d!=null&&d.NativeVrm==null&&d.MmdHair!=null;}
   if(feature==TuningFeature.AuthoredEmission)return _data!=null&&_data.Materials.Any(m=>(m.Pbr!=null&&!string.IsNullOrEmpty(m.Pbr.Emission))||(m.NativeMaterial!=null&&m.NativeMaterial.HasProperty("_EmissionColor")&&m.NativeMaterial.GetColor("_EmissionColor").maxColorComponent>0));
   if(_data==null||_data.NativeVrm!=null)return false;
   switch(feature){
    case TuningFeature.Hair:return _gameNativeHair!=null||_clothChains.Any(c=>c.Hair);
    case TuningFeature.LegacyHair:return _clothChains.Any(c=>c.Hair&&!OwnsGameHairChain(c));
    case TuningFeature.Physics:return _gameNativeHair!=null||_clothChains.Count>0;
    case TuningFeature.LegacyContact:return _clothChains.Any(c=>(c.Hair||c.Cloth)&&!OwnsGameHairChain(c));
    case TuningFeature.Cloth:return _clothChains.Any(c=>c.Cloth&&!OwnsGameHairChain(c));
    case TuningFeature.Skirt:return _clothChains.Any(c=>c.Skirt&&!OwnsGameHairChain(c));
    case TuningFeature.Clothes:return _clothChains.Any(c=>c.Clothes&&!OwnsGameHairChain(c));
    case TuningFeature.Accessories:return _clothChains.Any(c=>c.Accessory&&!OwnsGameHairChain(c))||_softBones.Any(b=>_gameNativeHair==null||!_gameNativeHair.Owns(b.Bone));
    default:return false;
   }
  }
 }
}
