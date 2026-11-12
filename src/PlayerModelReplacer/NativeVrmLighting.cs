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
        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;
        private readonly Vector4[] _packed=new Vector4[7];
        private static readonly int[] Ids={Shader.PropertyToID("unity_SHAr"),Shader.PropertyToID("unity_SHAg"),Shader.PropertyToID("unity_SHAb"),Shader.PropertyToID("unity_SHBr"),Shader.PropertyToID("unity_SHBg"),Shader.PropertyToID("unity_SHBb"),Shader.PropertyToID("unity_SHC")};
        public void Bind(Func<Vector4[]> coefficients,Func<float> exposure)
        {_coefficients=coefficients;_exposure=exposure;_renderers=GetComponentsInChildren<Renderer>(true);_block=new MaterialPropertyBlock();}
        public void BindSpecular(Func<Texture> cube,Func<Vector4> decode)
        {
            _specular=cube;_decode=decode;
        }
        public void RestrictToPbr()
        {_renderers=_renderers.Where(r=>r.sharedMaterials.Any(m=>m!=null&&m.GetTag("MMS_PmxPBR",false)=="1")).ToArray();}
        public void Apply()
        {
            if(_coefficients==null||_renderers==null)return;
            var sh=_coefficients();if(sh==null||sh.Length<9)return;
            Pack(sh,_exposure(),_packed);
            Texture cube=_specular!=null?_specular():null;
            Vector4 decode=cube!=null&&_decode!=null?_decode():new Vector4(1,1,0,0);
            foreach(var renderer in _renderers)if(renderer!=null)
            {
                renderer.GetPropertyBlock(_block);
                for(int i=0;i<Ids.Length;i++)_block.SetVector(Ids[i],_packed[i]);
                if(cube!=null){_block.SetTexture("unity_SpecCube0",cube);_block.SetTexture("unity_SpecCube1",cube);_block.SetVector("unity_SpecCube0_HDR",decode);_block.SetVector("unity_SpecCube1_HDR",decode);}
                renderer.lightProbeUsage=LightProbeUsage.CustomProvided;
                if(cube!=null)renderer.reflectionProbeUsage=ReflectionProbeUsage.Simple;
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
