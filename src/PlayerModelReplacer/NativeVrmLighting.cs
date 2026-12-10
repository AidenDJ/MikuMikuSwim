using System;
using UnityEngine;
using UnityEngine.Rendering;
using System.Linq;

namespace MikuPlayerReplacer
{
    // Subnautica supplies biome/base irradiance through Marmoset rather than
    // Unity's ambient probe. Translate it per renderer for native shaders.
    internal sealed class NativeVrmLighting:MonoBehaviour
    {
        private Func<Vector4[]> _coefficients;
        private Func<float> _exposure;
        private Func<Texture> _specular;
        private Func<Vector4> _decode;
        private Renderer[] _renderers;private SkyApplier ambientSky;private bool bridgeGameAmbient;
        private MaterialPropertyBlock _block;
        private readonly Vector4[] _appliedAmbient = new Vector4[7], _appliedTarget = new Vector4[7];
        private Texture _appliedCube;
        private Vector4 _appliedDecode;
        private bool _lightingApplied, _appliedBridge;
        private readonly Vector4[] _packed=new Vector4[7];private readonly EnvironmentTransition transition=new EnvironmentTransition();
        private void OnDestroy(){transition.Dispose();}
        private static readonly string[] TargetNames={"_MMSTargetSHAr","_MMSTargetSHAg","_MMSTargetSHAb","_MMSTargetSHBr","_MMSTargetSHBg","_MMSTargetSHBb","_MMSTargetSHC"};
        private static readonly int[] Ids={Shader.PropertyToID("unity_SHAr"),Shader.PropertyToID("unity_SHAg"),Shader.PropertyToID("unity_SHAb"),Shader.PropertyToID("unity_SHBr"),Shader.PropertyToID("unity_SHBg"),Shader.PropertyToID("unity_SHBb"),Shader.PropertyToID("unity_SHC")};
        public void Bind(Func<Vector4[]> coefficients,Func<float> exposure)
        {_coefficients=coefficients;_exposure=exposure;ambientSky=GetComponent<SkyApplier>();_renderers=GetComponentsInChildren<Renderer>(true);_block=new MaterialPropertyBlock();_lightingApplied=false;}
        public void BindSpecular(Func<Texture> cube,Func<Vector4> decode)
        {
            _specular=cube;_decode=decode;
        }
        public void RestrictToPbr()
        {bridgeGameAmbient=true;_lightingApplied=false;_renderers=_renderers.Where(r=>r.sharedMaterials.Any(m=>m!=null&&(m.GetTag("MMS_PmxPBR",false)=="1"||m.GetTag("MMS_PmxSphere",false)=="1"))).ToArray();}
        public void Apply()
        {
            if(_coefficients==null||_renderers==null)return;
            var sh=_coefficients();if(sh==null||sh.Length<9)return;
            Pack(sh,_exposure(),_packed);if(bridgeGameAmbient&&ambientSky!=null&&ambientSky.InspectorApplySky!=null&&ambientSky.InspectorApplySky.AffectedByDayNightCycle)PackGameAmbient(Shader.GetGlobalVector("_UweTopAmbientColor"),Shader.GetGlobalVector("_UweBottomAmbientColor"),_packed);
            Texture cube=_specular!=null?_specular():null;
            Vector4 decode=cube!=null&&_decode!=null?_decode():new Vector4(1,1,0,0);
            transition.Step(_packed,cube,decode,Time.unscaledDeltaTime);cube=transition.Cube;decode=transition.Decode;
            bool bridge=transition.DiffuseChanging;
            bool changed=!_lightingApplied || bridge!=_appliedBridge || cube!=_appliedCube || (decode-_appliedDecode).sqrMagnitude>1e-8f;
            for(int i=0;!changed && i<Ids.Length;i++)
                changed=(transition.SH[i]-_appliedAmbient[i]).sqrMagnitude>1e-8f
                    || (bridge && (_packed[i]-_appliedTarget[i]).sqrMagnitude>1e-8f);
            if(!changed)return;
            Array.Copy(transition.SH,_appliedAmbient,Ids.Length);
            Array.Copy(_packed,_appliedTarget,Ids.Length);
            _appliedBridge=bridge;
            _appliedCube=cube;
            _appliedDecode=decode;
            _lightingApplied=true;
            foreach(var renderer in _renderers)if(renderer!=null)
            {
                renderer.GetPropertyBlock(_block);
                _block.SetFloat("_MMSGameLighting",1f);_block.SetFloat("_MMSAmbientBridge",transition.DiffuseChanging?1f:0f);
                for(int i=0;i<Ids.Length;i++){_block.SetVector(Ids[i],transition.SH[i]);_block.SetVector(TargetNames[i],_packed[i]);}
                if(cube!=null){_block.SetTexture("unity_SpecCube0",cube);_block.SetTexture("unity_SpecCube1",cube);_block.SetVector("unity_SpecCube0_HDR",decode);_block.SetVector("unity_SpecCube1_HDR",decode);}
#if !ANDROID_PORT
                if(renderer.lightProbeUsage!=LightProbeUsage.CustomProvided)
                    renderer.lightProbeUsage=LightProbeUsage.CustomProvided;
                if(cube!=null && renderer.reflectionProbeUsage!=ReflectionProbeUsage.Simple)
                    renderer.reflectionProbeUsage=ReflectionProbeUsage.Simple;
#endif
                renderer.SetPropertyBlock(_block);
            }
        }
        public static Vector4 SpecularDecode(Texture cube,bool rgbm,float intensity)
        {
            var texture=cube as Cubemap;
            bool floating=texture!=null&&(texture.format==TextureFormat.RGBAHalf||texture.format==TextureFormat.RGBAFloat||texture.format==TextureFormat.BC6H||texture.format==TextureFormat.RGB9e5Float);
            float power=QualitySettings.activeColorSpace==ColorSpace.Linear?2.2f:1f;
            return rgbm&&!floating?new Vector4(intensity*Mathf.Pow(6f,power),power,0,1):new Vector4(intensity,1,0,0);
        }
        internal static void PackGameAmbient(Vector4 top,Vector4 bottom,Vector4[] result){
            if(QualitySettings.activeColorSpace==ColorSpace.Gamma){Color t=new Color(top.x,top.y,top.z,1).linear,b=new Color(bottom.x,bottom.y,bottom.z,1).linear;top=new Vector4(t.r,t.g,t.b,0);bottom=new Vector4(b.r,b.g,b.b,0);}
            Array.Clear(result,0,result.Length);for(int c=0;c<3;c++)result[c]=new Vector4(0,(top[c]-bottom[c])*.5f,0,(top[c]+bottom[c])*.5f);
        }
        internal static void Pack(Vector4[] sh,float exposure,Vector4[] result)
        {
            for(int channel=0;channel<3;channel++)
            {
                result[channel]=new Vector4(sh[3][channel],sh[1][channel],sh[2][channel],sh[0][channel]-sh[6][channel])*exposure;
                result[channel+3]=new Vector4(sh[4][channel],sh[5][channel],3*sh[6][channel],sh[7][channel])*exposure;
            }
            result[6]=new Vector4(sh[8].x,sh[8].y,sh[8].z,1)*exposure;
        }
    }
}
