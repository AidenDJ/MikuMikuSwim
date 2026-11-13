using System;
using System.Threading.Tasks;
using UnityEngine;
using VRMShaders;

namespace MikuPlayerReplacer
{
    internal sealed class CompactVrmTextureDeserializer:ITextureDeserializer
    {
        public async Task<Texture2D> LoadTextureAsync(DeserializingTextureInfo info,IAwaitCaller caller)
        {
            Texture2D texture=null;
            try
            {
                NativeMemoryBudget.Require(EstimateDecodeBytes(info.ImageData));
                bool linear=info.ColorSpace==VRMShaders.ColorSpace.Linear;
                texture=new Texture2D(2,2,TextureFormat.RGBA32,info.UseMipmap,linear);
                // The native importer only samples these on the GPU, including
                // normal and packed PBR conversion. Do not retain decoded CPU data.
                if(info.ImageData!=null&&!texture.LoadImage(info.ImageData,true))throw new InvalidOperationException("VRM image could not decode");
                int max=info.IsNormalMap?NativeVrmLoader.NormalTextureLimit(NativeMemoryBudget.AvailableCommit()):NativeVrmLoader.TextureLimit(NativeMemoryBudget.AvailableCommit());
                if(texture.width>max||texture.height>max)
                {
                    float scale=(float)max/Mathf.Max(texture.width,texture.height);
                    var resized=Resize(texture,Mathf.Max(1,Mathf.RoundToInt(texture.width*scale)),Mathf.Max(1,Mathf.RoundToInt(texture.height*scale)),info);
                    Destroy(texture);texture=resized;
                }
                if(texture.isReadable)texture.Apply(info.UseMipmap,true);
                texture.wrapModeU=info.WrapModeU;texture.wrapModeV=info.WrapModeV;texture.filterMode=info.FilterMode;
                if(info.IsNormalMap)texture.anisoLevel=8;
                await caller.NextFrame();return texture;
            }
            catch{Destroy(texture);throw;}
        }
        private static Texture2D Resize(Texture2D source,int width,int height,DeserializingTextureInfo info)
        {
            bool linear=info.ColorSpace==VRMShaders.ColorSpace.Linear;
            var active=RenderTexture.active;bool srgb=GL.sRGBWrite;
            var rt=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32,linear?RenderTextureReadWrite.Linear:RenderTextureReadWrite.sRGB);
            Texture2D output=null;
            try
            {
                GL.sRGBWrite=!linear&&QualitySettings.activeColorSpace==UnityEngine.ColorSpace.Linear;
                Graphics.Blit(source,rt);RenderTexture.active=rt;
                output=new Texture2D(width,height,TextureFormat.RGBA32,info.UseMipmap,linear);
                output.ReadPixels(new Rect(0,0,width,height),0,0);output.Apply(info.UseMipmap,true);return output;
            }
            catch{Destroy(output);throw;}
            finally{RenderTexture.active=active;GL.sRGBWrite=srgb;RenderTexture.ReleaseTemporary(rt);}
        }
        private static void Destroy(UnityEngine.Object value)
        {if(value!=null){if(Application.isPlaying)UnityEngine.Object.Destroy(value);else UnityEngine.Object.DestroyImmediate(value);}}
        private static int BigEndian(byte[] b,int p){return (b[p]<<24)|(b[p+1]<<16)|(b[p+2]<<8)|b[p+3];}
        internal static long EstimateDecodeBytes(byte[] bytes)
        {
            int w=0,h=0;
            if(bytes!=null&&bytes.Length>=24&&bytes[0]==137&&bytes[1]==80&&bytes[2]==78&&bytes[3]==71)
            {w=BigEndian(bytes,16);h=BigEndian(bytes,20);}
            else if(bytes!=null&&bytes.Length>4&&bytes[0]==255&&bytes[1]==216)
            {
                int p=2;
                while(p+4<bytes.Length)
                {
                    if(bytes[p++]!=255)break;while(p<bytes.Length&&bytes[p]==255)p++;
                    if(p>=bytes.Length)break;int marker=bytes[p++];
                    if(marker==217||marker==218)break;
                    if(marker==1||(marker>=208&&marker<=215))continue;
                    if(p+2>bytes.Length)break;int size=(bytes[p]<<8)|bytes[p+1];
                    if(size<2||p+size>bytes.Length)break;
                    if((marker>=192&&marker<=195)||(marker>=197&&marker<=199)||(marker>=201&&marker<=203)||(marker>=205&&marker<=207))
                    {if(size>=7){h=(bytes[p+3]<<8)|bytes[p+4];w=(bytes[p+5]<<8)|bytes[p+6];}break;}
                    p+=size;
                }
            }
            if(w<=0||h<=0||w>32768||h>32768)return 64L*1024*1024;
            return Math.Max(8L*1024*1024,(long)w*h*12); // Decode, upload and mip staging.
        }
    }
}
