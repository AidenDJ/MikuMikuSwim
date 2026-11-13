using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace MikuPlayerReplacer
{
    // Stream buffer views independently so a texture-heavy GLB never needs
    // several full-file copies in memory. Output is still a native VRM GLB.
    internal static class NativeVrmPreprocessor
    {
        public static string Prepare(string path,string cache,int limit,Func<bool> current,int normalLimit=0,long normalBudget=768L*1024*1024)
        {
            if(normalLimit<=0)normalLimit=limit;
            if(Environment.OSVersion.Platform!=PlatformID.Win32NT)return path;
            Directory.CreateDirectory(cache);
            var file=new FileInfo(path);
            // Key the cache by the resulting quality, not the changing free-
            // memory bucket. Equivalent budgets must reuse the same image work.
            if(current!=null&&!current())throw new OperationCanceledException();
            using(var header=new BinaryReader(File.OpenRead(path)))
            {
                if(header.ReadUInt32()!=0x46546c67||header.ReadUInt32()!=2)throw new InvalidDataException("Invalid VRM GLB");
                header.ReadUInt32();int count=header.ReadInt32();if(header.ReadUInt32()!=0x4e4f534a)throw new InvalidDataException("VRM JSON chunk missing");
                var metadata=(Dictionary<string,object>)VrmReader.Json.Parse(Encoding.UTF8.GetString(header.ReadBytes(count)));
                int normals=NormalImageViews(metadata).Count;
                if(normals==0)normalLimit=limit;
                while(normalLimit>256&&(long)normalLimit*normalLimit*normals*16/3>normalBudget)normalLimit=Math.Max(256,normalLimit/2);
            }
            string key;
            using(var hash=System.Security.Cryptography.SHA256.Create())
                key=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(path+"|"+file.Length+"|"+file.LastWriteTimeUtc.Ticks+"|"+limit+"|"+normalLimit+"|v4"))).Replace("-","");
            string output=Path.Combine(cache,key+".vrm");if(File.Exists(output))return output;
            string bin=output+".bin.tmp",temp=output+".tmp";
            try
            {
                using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                using(var reader=new BinaryReader(input))
                {
                    if(reader.ReadUInt32()!=0x46546c67||reader.ReadUInt32()!=2)throw new InvalidDataException("Invalid VRM GLB");
                    reader.ReadUInt32();int jsonSize=reader.ReadInt32();if(reader.ReadUInt32()!=0x4e4f534a)throw new InvalidDataException("VRM JSON chunk missing");
                    var root=(Dictionary<string,object>)VrmReader.Json.Parse(Encoding.UTF8.GetString(reader.ReadBytes(jsonSize)));
                    int binSize=reader.ReadInt32();if(reader.ReadUInt32()!=0x004e4942)throw new InvalidDataException("VRM BIN chunk missing");long binStart=input.Position;
                    var buffers=(List<object>)root["buffers"];
                    if(buffers.Count!=1)return path;
                    var views=(List<object>)root["bufferViews"];var imageViews=new HashSet<int>();
                    var normalViews=NormalImageViews(root);
                    while(normalLimit>256&&(long)normalLimit*normalLimit*normalViews.Count*16/3>normalBudget)normalLimit=Math.Max(256,normalLimit/2);
                    var replacements=CompactMorphs(root,views,reader,binStart,current);
                    object imageList;if(root.TryGetValue("images",out imageList))foreach(Dictionary<string,object> image in (List<object>)imageList)
                    {
                        if(image.ContainsKey("uri"))return path;
                        object view;if(image.TryGetValue("bufferView",out view))imageViews.Add(Convert.ToInt32(view));
                    }
                    var scratch=new byte[65536];
                    using(var binary=new FileStream(bin,FileMode.Create,FileAccess.Write,FileShare.None))
                    {
                        for(int i=0;i<views.Count;i++)
                        {
                            if(current!=null&&!current())throw new OperationCanceledException();
                            var view=(Dictionary<string,object>)views[i];object oldOffset;
                            long offset=view.TryGetValue("byteOffset",out oldOffset)?Convert.ToInt64(oldOffset):0;
                            int size=Convert.ToInt32(view["byteLength"]);
                            if(offset<0||size<0||offset+size>binSize)throw new InvalidDataException("VRM buffer view outside BIN");
                            while(binary.Position%4!=0)binary.WriteByte(0);
                            view["byteOffset"]=binary.Position;input.Position=binStart+offset;
                            byte[] replacement;
                            if(replacements.TryGetValue(i,out replacement))
                            {binary.Write(replacement,0,replacement.Length);view["byteLength"]=replacement.Length;}
                            else if(imageViews.Contains(i))
                            {
                                byte[] data=reader.ReadBytes(size);if(data.Length!=size)throw new EndOfStreamException();
                                using(var stream=new MemoryStream(data,false))
                                using(var image=Image.FromStream(stream,false,false))
                                {
                                    int imageLimit=normalViews.Contains(i)?normalLimit:limit;
                                    if(image.Width>imageLimit||image.Height>imageLimit)
                                    {
                                        double scale=(double)imageLimit/Math.Max(image.Width,image.Height);
                                        using(var resized=new Bitmap(Math.Max(1,(int)Math.Round(image.Width*scale)),Math.Max(1,(int)Math.Round(image.Height*scale)),PixelFormat.Format32bppArgb))
                                        {
                                            using(var graphics=Graphics.FromImage(resized))
                                            {
                                                graphics.CompositingMode=CompositingMode.SourceCopy;
                                                graphics.InterpolationMode=InterpolationMode.HighQualityBilinear;
                                                graphics.PixelOffsetMode=PixelOffsetMode.HighQuality;
                                                using(var attributes=new ImageAttributes())
                                                {attributes.SetWrapMode(WrapMode.TileFlipXY);graphics.DrawImage(image,new Rectangle(0,0,resized.Width,resized.Height),0,0,image.Width,image.Height,GraphicsUnit.Pixel,attributes);}
                                            }
                                            using(var encoded=new MemoryStream())
                                            {resized.Save(encoded,ImageFormat.Png);data=encoded.ToArray();}
                                        }
                                        if(imageList!=null)foreach(Dictionary<string,object> item in (List<object>)imageList)
                                            if(item.ContainsKey("bufferView")&&Convert.ToInt32(item["bufferView"])==i)item["mimeType"]="image/png";
                                    }
                                }
                                binary.Write(data,0,data.Length);view["byteLength"]=data.Length;
                            }
                            else
                            {
                                int remaining=size;while(remaining>0){int count=input.Read(scratch,0,Math.Min(scratch.Length,remaining));if(count==0)throw new EndOfStreamException();binary.Write(scratch,0,count);remaining-=count;}
                            }
                        }
                        ((Dictionary<string,object>)buffers[0])["byteLength"]=binary.Position;
                        while(binary.Position%4!=0)binary.WriteByte(0);
                    }
                    var text=new StringBuilder();WriteJson(text,root);byte[] json=Encoding.UTF8.GetBytes(text.ToString());int padded=(json.Length+3)&~3;
                    using(var result=new BinaryWriter(new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None)))
                    {
                        int length=checked((int)new FileInfo(bin).Length);
                        result.Write(0x46546c67u);result.Write(2u);result.Write(checked((uint)(28+padded+length)));
                        result.Write(padded);result.Write(0x4e4f534au);result.Write(json);for(int i=json.Length;i<padded;i++)result.Write((byte)32);
                        result.Write(length);result.Write(0x004e4942u);
                        using(var source=File.OpenRead(bin))source.CopyTo(result.BaseStream);
                    }
                }
                File.Move(temp,output);return output;
            }
            finally{if(File.Exists(bin))File.Delete(bin);if(File.Exists(temp))File.Delete(temp);}
        }
        private static HashSet<int> NormalImageViews(Dictionary<string,object> root)
        {
            var result=new HashSet<int>();object rawMaterials,rawTextures,rawImages;
            if(!root.TryGetValue("materials",out rawMaterials)||!root.TryGetValue("textures",out rawTextures)||!root.TryGetValue("images",out rawImages))return result;
            var textures=(List<object>)rawTextures;var images=(List<object>)rawImages;
            Action<int> add=index=>
            {
                if(index<0||index>=textures.Count)return;object source,view;
                if(!((Dictionary<string,object>)textures[index]).TryGetValue("source",out source))return;
                int image=Convert.ToInt32(source);if(image<0||image>=images.Count)return;
                if(((Dictionary<string,object>)images[image]).TryGetValue("bufferView",out view))result.Add(Convert.ToInt32(view));
            };
            foreach(Dictionary<string,object> material in (List<object>)rawMaterials)
            {object normal,index;if(material.TryGetValue("normalTexture",out normal)&&normal is Dictionary<string,object>&&((Dictionary<string,object>)normal).TryGetValue("index",out index))add(Convert.ToInt32(index));}
            object extensions,vrm,properties;
            if(root.TryGetValue("extensions",out extensions)&&((Dictionary<string,object>)extensions).TryGetValue("VRM",out vrm)&&((Dictionary<string,object>)vrm).TryGetValue("materialProperties",out properties))
                foreach(Dictionary<string,object> material in (List<object>)properties)
                {object slots,index;if(material.TryGetValue("textureProperties",out slots)&&((Dictionary<string,object>)slots).TryGetValue("_BumpMap",out index))add(Convert.ToInt32(index));}
            return result;
        }
        private static Dictionary<int,byte[]> CompactMorphs(Dictionary<string,object> root,List<object> views,BinaryReader reader,long binStart,Func<bool> current)
        {
            var result=new Dictionary<int,byte[]>();object rawAccessors,rawMeshes;
            if(!root.TryGetValue("accessors",out rawAccessors)||!root.TryGetValue("meshes",out rawMeshes))return result;
            var accessors=(List<object>)rawAccessors;var morphs=new HashSet<int>();var uses=new Dictionary<int,int>();
            foreach(Dictionary<string,object> accessor in accessors)if(accessor.ContainsKey("bufferView"))
            {int view=Convert.ToInt32(accessor["bufferView"]);int count;uses.TryGetValue(view,out count);uses[view]=count+1;}
            foreach(Dictionary<string,object> mesh in (List<object>)rawMeshes)
                foreach(Dictionary<string,object> primitive in (List<object>)mesh["primitives"])
                {object targets;if(primitive.TryGetValue("targets",out targets))foreach(Dictionary<string,object> target in (List<object>)targets)foreach(var value in target.Values)morphs.Add(Convert.ToInt32(value));}
            foreach(int index in morphs)
            {
                if(current!=null&&!current())throw new OperationCanceledException();
                var accessor=(Dictionary<string,object>)accessors[index];
                if(!accessor.ContainsKey("bufferView")||accessor.ContainsKey("sparse")||Convert.ToInt32(accessor["componentType"])!=5126||(string)accessor["type"]!="VEC3")continue;
                int viewIndex=Convert.ToInt32(accessor["bufferView"]);var view=(Dictionary<string,object>)views[viewIndex];
                if(uses[viewIndex]!=1||view.ContainsKey("byteStride")||(accessor.ContainsKey("byteOffset")&&Convert.ToInt32(accessor["byteOffset"])!=0))continue;
                int count=Convert.ToInt32(accessor["count"]);if(count<=0||Convert.ToInt64(view["byteLength"])!=(long)count*12)continue;
                long offset=view.ContainsKey("byteOffset")?Convert.ToInt64(view["byteOffset"]):0;
                reader.BaseStream.Position=binStart+offset;byte[] data=reader.ReadBytes(checked(count*12));if(data.Length!=count*12)throw new EndOfStreamException();
                int changed=0;for(int i=0;i<count;i++)if(Nonzero(data,i*12))changed++;
                int stride=count<=65536?2:4;if((long)changed*(12+stride)>data.Length/2)continue;
                accessor.Remove("bufferView");accessor.Remove("byteOffset");
                if(changed==0){result[viewIndex]=new byte[4];continue;}
                byte[] values=new byte[changed*12],indices=new byte[changed*stride];int at=0;
                for(int i=0;i<count;i++)if(Nonzero(data,i*12))
                {Buffer.BlockCopy(data,i*12,values,at*12,12);for(int b=0;b<stride;b++)indices[at*stride+b]=(byte)(i>>(8*b));at++;}
                int indicesView=views.Count;views.Add(new Dictionary<string,object>{{"buffer",0},{"byteLength",indices.Length}});
                result[indicesView]=indices;result[viewIndex]=values;
                accessor["sparse"]=new Dictionary<string,object>{{"count",changed},
                    {"indices",new Dictionary<string,object>{{"bufferView",indicesView},{"componentType",stride==2?5123:5125}}},
                    {"values",new Dictionary<string,object>{{"bufferView",viewIndex}}}};
            }
            return result;
        }
        private static bool Nonzero(byte[] values,int offset)
        {return (BitConverter.ToInt32(values,offset)&0x7fffffff)!=0||(BitConverter.ToInt32(values,offset+4)&0x7fffffff)!=0||(BitConverter.ToInt32(values,offset+8)&0x7fffffff)!=0;}
        private static void WriteJson(StringBuilder b,object value)
        {
            if(value==null){b.Append("null");return;}
            var text=value as string;
            if(text!=null){b.Append('"');foreach(char c in text){switch(c){case '"':b.Append("\\\"");break;case '\\':b.Append("\\\\");break;default:if(c<32)b.Append("\\u"+((int)c).ToString("x4"));else b.Append(c);break;}}b.Append('"');return;}
            var map=value as Dictionary<string,object>;if(map!=null){b.Append('{');bool comma=false;foreach(var pair in map){if(comma)b.Append(',');comma=true;WriteJson(b,pair.Key);b.Append(':');WriteJson(b,pair.Value);}b.Append('}');return;}
            var list=value as List<object>;if(list!=null){b.Append('[');for(int i=0;i<list.Count;i++){if(i!=0)b.Append(',');WriteJson(b,list[i]);}b.Append(']');return;}
            if(value is bool){b.Append((bool)value?"true":"false");return;}
            if(value is double)b.Append(((double)value).ToString("R",CultureInfo.InvariantCulture));
            else b.Append(Convert.ToString(value,CultureInfo.InvariantCulture));
        }
    }
}
