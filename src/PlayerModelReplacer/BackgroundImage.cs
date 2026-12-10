using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
namespace MikuPlayerReplacer
{
    internal static class BackgroundImage
    {
        public static bool IsAsyncDecodable(string path) => TexturePrefetch.IsAsyncDecodable(path);

        private static readonly System.Threading.SemaphoreSlim DecodeGate=new System.Threading.SemaphoreSlim(1);
        public static async Task<TextureDecoder.Pixels> Read(string path,bool normal=false,bool flip=false)
        {
            await DecodeGate.WaitAsync().ConfigureAwait(false);
            try{return await Task.Run(()=>Decode(path,normal,flip)).ConfigureAwait(false);}
            finally{DecodeGate.Release();}
        }
        private static TextureDecoder.Pixels Decode(string path,bool normal,bool flip)
        {
            var bytes=File.ReadAllBytes(path);NativeMemoryBudget.Require(CompactVrmTextureDeserializer.EstimateDecodeBytes(bytes));
            TextureDecoder.Pixels output;
            string ext=Path.GetExtension(path).ToLowerInvariant();
            // Sphere maps often carry PNG/JPEG bytes under .sph/.spa names.
            bool standardImage=bytes.Length>8&&((bytes[0]==137&&bytes[1]==80&&bytes[2]==78&&bytes[3]==71)||(bytes[0]==255&&bytes[1]==216));
            if(standardImage)
            {
                using(var stream=new MemoryStream(bytes,false))using(var bmp=new Bitmap(stream))
                {
                    int width=bmp.Width,height=bmp.Height;
                    var colors=new Color32[checked(width*height)];
                    var locked=bmp.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                    try{var row=new byte[width*4];for(int y=0;y<height;y++){Marshal.Copy(IntPtr.Add(locked.Scan0,y*locked.Stride),row,0,row.Length);int dest=(height-1-y)*width;for(int x=0;x<width;x++){int k=x*4;colors[dest+x]=new Color32(row[k+2],row[k+1],row[k],row[k+3]);}}}
                    finally{bmp.UnlockBits(locked);}
                    output=new TextureDecoder.Pixels{Width=width,Height=height,Colors=colors};
                }
            }
            else output=TextureDecoder.DecodePixels(bytes);
            if(output==null)throw new InvalidDataException("Unsupported image: "+path);
            if(normal)for(int i=0;i<output.Colors.Length;i++){var c=output.Colors[i];c.a=255;if(flip)c.g=(byte)(255-c.g);output.Colors[i]=c;}
            return output;
        }
        public static async Task WarmMaterial(MaterialData material,Dictionary<string,Texture2D> textures,Action guard)
        {
            var p=material.Pbr;if(p==null)return;
            var maps=new[]{p.Normal,p.MetallicMap,p.RoughnessMap,p.SmoothnessMap,p.Occlusion,p.Emission,p.Height,p.Packed};
            foreach(var path in maps)
            {
                if(string.IsNullOrEmpty(path))continue;
                bool normal=path==p.Normal,linear=path!=p.Emission,flip=normal&&p.FlipNormalY;
                string key="pbr-map|"+linear+"|"+normal+"|"+(normal?p.FlipNormalY:false)+"|"+path;
                if(textures.ContainsKey(key))continue;
                var raw=await Read(path,normal,flip);guard();
                var tex=new Texture2D(raw.Width,raw.Height,TextureFormat.RGBA32,true,linear);
                try{tex.SetPixels32(raw.Colors);tex.Apply(true,true);tex.name=Path.GetFileName(path);tex.wrapMode=TextureWrapMode.Repeat;tex.anisoLevel=4;textures[key]=tex;}
                catch{UnityEngine.Object.Destroy(tex);throw;}
                raw=null;
                await new VRMShaders.RuntimeOnlyAwaitCaller().NextFrame();guard();
            }
        }
    }
}
