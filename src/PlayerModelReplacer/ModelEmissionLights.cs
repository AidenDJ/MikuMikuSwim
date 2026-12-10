using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
namespace MikuPlayerReplacer
{
    // Local outward lights represent authored/selected emission. Overall fill never
    // enters this component, and no scene material or global shader is changed.
    internal sealed class ModelEmissionLights:MonoBehaviour
    {
        public Func<bool> SceneLightEnabled;
        private sealed class Source {public Material Material;public Transform Anchor;public Vector3 Position,Normal;public Color Sample;public float Area;public bool UserGlow;}
        private readonly List<Source> _sources=new List<Source>();
        private readonly List<Light> _lights=new List<Light>();
        private readonly Dictionary<Material,Color> _materialColors=new Dictionary<Material,Color>();
        private readonly Dictionary<Material,Color> _glowColors=new Dictionary<Material,Color>();
        private readonly List<KeyValuePair<Source,Color>> _active=new List<KeyValuePair<Source,Color>>();
        private readonly List<KeyValuePair<Source,Color>> _selected=new List<KeyValuePair<Source,Color>>();
        private readonly HashSet<Material> _represented=new HashSet<Material>();
        private Func<Material,Color> _color,_glowColor;private int _generation;private float _next;
        public async Task BindAsync(Renderer[] renderers,Func<Material,Color> color,Action guard,Func<Material,Color> materialGlow=null)
        {
            _color=color;_glowColor=materialGlow;int generation=++_generation;
            var samples=new Dictionary<Texture,Color[]>();
            var slice=System.Diagnostics.Stopwatch.StartNew();
            foreach(var renderer in renderers)
            {
                guard();if(renderer==null||renderer.name=="Miku_CinematicArms"||renderer.name=="Miku_NeckInterior")continue;
                var skin=renderer as SkinnedMeshRenderer;var filter=renderer.GetComponent<MeshFilter>();var mesh=skin!=null?skin.sharedMesh:filter!=null?filter.sharedMesh:null;
                if(mesh==null||!mesh.isReadable)continue;
                var vertices=mesh.vertices;var normals=mesh.normals;var uv=mesh.uv;var weights=skin!=null?mesh.boneWeights:null;
                var bind=skin!=null?mesh.bindposes:null;var bones=skin!=null?skin.bones:null;var materials=renderer.sharedMaterials;
                int count=Math.Min(mesh.subMeshCount,materials.Length);var indices=new int[count][];var maps=new Color[count][];var glowMaps=new Color[count][];var glowIndices=new int[count][];
                for(int slot=0;slot<count;slot++)
                {
                    var material=materials[slot];if(material==null||material.name.StartsWith("Miku_FlatFace_",StringComparison.Ordinal)||material.name.StartsWith("Miku_AuthoredHidden_",StringComparison.Ordinal))continue;
                    Texture map=material.HasProperty("_EmissionMap")?material.GetTexture("_EmissionMap"):null;
                    if(material.HasProperty("_EmissionColor")&&material.GetColor("_EmissionColor").maxColorComponent<=0&&(map==Texture2D.whiteTexture||map==Texture2D.blackTexture))map=null;
                    if(map==null)map=material.mainTexture;
                    Color[] pixels=null;if(map!=null&&!samples.TryGetValue(map,out pixels)){pixels=Sample(map);samples[map]=pixels;}
                    var albedo=material.mainTexture;Color[] painted=null;if(albedo!=null&&!samples.TryGetValue(albedo,out painted)){painted=Sample(albedo);samples[albedo]=painted;}
                    maps[slot]=VisibleSamples(material,pixels,painted);indices[slot]=mesh.GetTriangles(slot);if(materialGlow!=null&&material.HasProperty("_MMSMaterialGlow")){glowMaps[slot]=VisibleSamples(material,painted,painted);glowIndices[slot]=indices[slot];}
                    if(slice.ElapsedMilliseconds>=3){await new VRMShaders.RuntimeOnlyAwaitCaller().NextFrame();slice.Restart();}
                    guard();if(generation!=_generation)return;
                }
                Matrix4x4 space=renderer.transform.localToWorldMatrix;
                var patches=await MmsWorker.Run(()=>EmissionSurface.Measure(vertices,normals,uv,weights,indices,maps,space));
                var paintedPatches=await MmsWorker.Run(()=>EmissionSurface.Measure(vertices,normals,uv,weights,glowIndices,glowMaps,space));
                guard();if(generation!=_generation)return;
                int authoredCount=patches.Count;patches.AddRange(paintedPatches);int patchIndex=0;
                foreach(var patch in patches)
                {
                    Transform anchor=renderer.transform;Vector3 pos=patch.Position,normal=patch.Normal;int bone=patch.Bone;
                    if(bone>=0&&bones!=null&&bone<bones.Length&&bone<bind.Length&&bones[bone]!=null){anchor=bones[bone];pos=bind[bone].MultiplyPoint3x4(pos);normal=bind[bone].MultiplyVector(normal).normalized;}
                    _sources.Add(new Source{Material=materials[patch.Slot],Anchor=anchor,Position=pos,Normal=normal,Sample=patch.Color,Area=patch.Area,UserGlow=patchIndex++>=authoredCount});
                }
            }
        }
        private void EnsureLights(int count)
        {
            while(_lights.Count<count){var node=new GameObject("MMS_EmissionLight_"+_lights.Count);node.transform.SetParent(transform,false);var light=node.AddComponent<Light>();light.type=LightType.Spot;light.spotAngle=100f;light.renderMode=LightRenderMode.ForcePixel;light.shadowStrength=1f;light.shadowBias=.002f;light.shadowNormalBias=.01f;light.shadowNearPlane=.01f;light.shadowResolution=UnityEngine.Rendering.LightShadowResolution.Low;light.cullingMask=~(1<<PdaModelTab.PreviewLayer);light.enabled=false;_lights.Add(light);}
        }
        private static Color[] VisibleSamples(Material material,Color[] radiance,Color[] albedo)
        {
            bool cutout=material.IsKeywordEnabled("_ALPHATEST_ON")||material.GetTag("RenderType",false)=="TransparentCutout"||(material.HasProperty("_AlphaMode")&&material.GetFloat("_AlphaMode")==1);
            bool blend=!cutout&&(material.IsKeywordEnabled("_ALPHABLEND_ON")||material.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON")||material.renderQueue>=3000);
            float opacity=material.HasProperty("_Color")?Mathf.Clamp01(material.color.a):1f,cutoff=material.HasProperty("_Cutoff")?material.GetFloat("_Cutoff"):.5f;
            int count=radiance!=null?radiance.Length:albedo!=null?albedo.Length:4096;var pixels=new Color[count];
            for(int i=0;i<count;i++){Color c=radiance!=null?radiance[i]:Color.white;float a=(albedo!=null?albedo[i].a:1f)*opacity,coverage=cutout?(a>=cutoff?1f:0f):blend?a:1f;pixels[i]=new Color(c.r*coverage,c.g*coverage,c.b*coverage,coverage);}
            return pixels;
        }
        private static Color[] Sample(Texture map)
        {
            var previous=RenderTexture.active;var target=RenderTexture.GetTemporary(64,64,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);var sample=new Texture2D(64,64,TextureFormat.RGBA32,false,true);bool srgb=MmsGraphics.SRGBWrite;
            try{MmsGraphics.SRGBWrite=false;Graphics.Blit(map,target);RenderTexture.active=target;sample.ReadPixels(new Rect(0,0,64,64),0,0);sample.Apply(false,false);return sample.GetPixels();}
            finally{MmsGraphics.SRGBWrite=srgb;RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);Destroy(sample);}
        }
        private void LateUpdate()
        {
            if(SceneLightEnabled!=null&&!SceneLightEnabled())
            {foreach(var light in _lights)if(light!=null)light.enabled=false;return;}
            if(_color==null)return;
            // Lights follow their selected bone every animation frame; only the
            // source ranking and energy refresh are limited to 10 Hz.
            if(Time.unscaledTime<_next)return;_next=Time.unscaledTime+.1f;
            var active=_active;active.Clear();_materialColors.Clear();_glowColors.Clear();
            foreach(var source in _sources)if(source.Material!=null&&source.Anchor!=null){Color radiance;var cache=source.UserGlow?_glowColors:_materialColors;if(!cache.TryGetValue(source.Material,out radiance)){radiance=source.UserGlow?(_glowColor!=null?_glowColor(source.Material):Color.black):_color(source.Material);cache[source.Material]=radiance;}var value=radiance*source.Sample;if(value.maxColorComponent>.0001f)active.Add(new KeyValuePair<Source,Color>(source,value));}
            active.Sort((a,b)=>(b.Value.maxColorComponent*b.Key.Area).CompareTo(a.Value.maxColorComponent*a.Key.Area));
            // Reserve a source for every emitting material before assigning extra
            // patches. One large surface must never consume all lighting slots.
            _selected.Clear();_represented.Clear();
            foreach(var entry in active)if(_represented.Add(entry.Key.Material))_selected.Add(entry);
            int budget=Math.Max(4,_selected.Count);
            foreach(var entry in active){if(_selected.Count>=budget)break;if(!_selected.Exists(v=>ReferenceEquals(v.Key,entry.Key)))_selected.Add(entry);}
            EnsureLights(_selected.Count);
            for(int i=0;i<_lights.Count;i++)
            {
                var light=_lights[i];light.enabled=i<_selected.Count;if(!light.enabled)continue;var chosen=_selected[i];float peak=chosen.Value.maxColorComponent;
                light.shadows=i<4?LightShadows.Soft:LightShadows.None;
                // Equal radiance over more emitting surface produces more total
                // light. Range follows surface area without changing attenuation
                // whenever a part's strength slider is adjusted.
                light.color=chosen.Value/peak;light.intensity=EmissionSurface.Intensity(peak,chosen.Key.Area);light.range=EmissionSurface.Range(chosen.Key.Area);
                light.transform.SetParent(chosen.Key.Anchor,false);Vector3 normal=chosen.Key.Normal.normalized;light.transform.localRotation=Quaternion.LookRotation(normal,Mathf.Abs(normal.y)>.95f?Vector3.forward:Vector3.up);light.transform.localPosition=chosen.Key.Position+chosen.Key.Normal*(.015f/Mathf.Max(.001f,Mathf.Abs(chosen.Key.Anchor.lossyScale.x)));
            }
        }
        private void OnDestroy(){_generation++;foreach(var light in _lights)if(light!=null)Destroy(light.gameObject);_sources.Clear();}
    }
}
