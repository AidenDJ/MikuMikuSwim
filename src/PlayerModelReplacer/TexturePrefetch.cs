using System;
using System.IO;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using static UnityEngine.Object;
namespace MikuPlayerReplacer
{
    internal static class TexturePrefetch
    {
        private sealed class PrefetchJob
        {
            public string Path;
            public string ModelId;
            public UnityWebRequest Request;
            public Task<TextureDecoder.Pixels> RawTask;
        }
        private static PrefetchJob _rawPrefetch;
        private static readonly List<PrefetchJob> _prefetchJobs = new List<PrefetchJob>();
        private static readonly Dictionary<string, Texture2D> _prefetchedTextures =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> _prefetchOrder = new List<string>();
        private static readonly HashSet<string> _prefetchRequested =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static bool IsPending(string path){return _prefetchRequested.Contains(path);}
        public static void Clear()
        {
            foreach(var job in _prefetchJobs)if(job.Request!=null){job.Request.Abort();job.Request.Dispose();}
            _rawPrefetch=null;_prefetchJobs.Clear();_prefetchRequested.Clear();
            foreach(var texture in _prefetchedTextures.Values)if(texture!=null)Destroy(texture);
            _prefetchedTextures.Clear();_prefetchOrder.Clear();
        }
        public static bool IsAsyncDecodable(string path)
        {
            string ext = Path.GetExtension(path);
            return string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase) || IsMmdImage(path);
        }

        public static bool IsMmdImage(string path)
        {string ext=Path.GetExtension(path).ToLowerInvariant();return ext==".bmp"||ext==".tga"||ext==".dds"||ext==".sph"||ext==".spa";}

        public static void StartTexturePrefetch(string path, string modelId)
        {
            if (string.IsNullOrEmpty(path) ||
                _prefetchRequested.Contains(path) ||
                _prefetchedTextures.ContainsKey(path))
            {
                return;
            }
            _prefetchRequested.Add(path);
            PrefetchJob job = new PrefetchJob();
            job.Path = path;
            job.ModelId = modelId ?? "";
            _prefetchJobs.Add(job);
        }

        public static void PumpTexturePrefetches()
        {
            if (_prefetchJobs.Count == 0)
            {
                return;
            }
            int active=0;foreach(var item in _prefetchJobs)if(item.Request!=null)active++;
            for (int i = 0; i < _prefetchJobs.Count; i++)
            {
                PrefetchJob job = _prefetchJobs[i];
                Texture2D tex=null;
                if(BackgroundImage.IsAsyncDecodable(job.Path))
                {
                    if(job.RawTask==null)
                    {
                        if(_rawPrefetch!=null)continue;
                        _rawPrefetch=job;
                        job.RawTask=BackgroundImage.Read(job.Path);
                        job.RawTask.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
                        continue;
                    }
                    if(!job.RawTask.IsCompleted)continue;
                    try{var raw=job.RawTask.GetAwaiter().GetResult();if(raw!=null)tex=raw.Upload();}
                    catch(Exception){}
                    if(_rawPrefetch==job)_rawPrefetch=null;
                }
                else
                {
                    var request=job.Request;
                    if(request==null)
                    {
                        if(active>=2)continue;
                        try{request=UnityWebRequestTexture.GetTexture(new Uri(job.Path).AbsoluteUri,false);request.SendWebRequest();job.Request=request;active++;continue;}
                        catch(Exception){if(request!=null)request.Dispose();request=null;}
                    }
                    if(request!=null && !request.isDone)continue;
                    try{if(request!=null && !request.isNetworkError && !request.isHttpError && string.IsNullOrEmpty(request.error))tex=DownloadHandlerTexture.GetContent(request);}
                    catch(Exception){}
                    if(request!=null){request.Dispose();active--;}
                }
                _prefetchJobs.RemoveAt(i--);_prefetchRequested.Remove(job.Path);
                if (tex == null)
                {
                    continue;
                }
                Texture2D old;
                if (_prefetchedTextures.TryGetValue(job.Path, out old) && old != null)
                {
                    Destroy(old);
                }
                _prefetchedTextures[job.Path] = tex;
                _prefetchOrder.Add(job.Path);
                TrimPrefetchCache();
                // Let the material builder consume this upload before another
                // oversized 4K image can evict it in the same frame.
                break;
            }
        }

        // The cache only exists to bridge the gap between "requested" and "model
        // built"; a switched-away model can leave a few unused textures behind.
        // Bound the VRAM instead of holding every previewed model forever.
        public static void TrimPrefetchCache()
        {
            long bytes=0;
            foreach(var texture in _prefetchedTextures.Values)
                if(texture!=null)bytes+=UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(texture);
            // A readable 4K image alone can exceed 128 MiB (GPU + CPU + mips).
            // Keep one oversized image until its material consumes it; otherwise
            // it is evicted the instant it arrives and decoded again synchronously.
            while (_prefetchOrder.Count > 1 && (_prefetchOrder.Count > 48 || bytes>128L*1024*1024))
            {
                string path = _prefetchOrder[0];
                _prefetchOrder.RemoveAt(0);
                Texture2D tex;
                if (_prefetchedTextures.TryGetValue(path, out tex))
                {
                    _prefetchedTextures.Remove(path);
                    if (tex != null)
                    {
                        bytes-=UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(tex);
                        Destroy(tex);
                    }
                }
            }
        }

        public static Texture2D TakePrefetchedTexture(string path)
        {
            Texture2D tex;
            if (string.IsNullOrEmpty(path) || !_prefetchedTextures.TryGetValue(path, out tex))
            {
                return null;
            }
            _prefetchedTextures.Remove(path);
            _prefetchOrder.Remove(path);
            if (tex == null)
            {
                return null;
            }
            return tex;
        }

        public static int PendingTextureCount(string modelId)
        {
            int count = 0;
            string id = modelId ?? "";
            for (int i = 0; i < _prefetchJobs.Count; i++)
            {
                if (string.Equals(_prefetchJobs[i].ModelId ?? "", id,
                        StringComparison.OrdinalIgnoreCase))
                {
                    count++;
                }
            }
            return count;
        }

    }
}
