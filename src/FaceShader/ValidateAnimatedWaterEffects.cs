using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Runtime.Serialization;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

[InitializeOnLoad]
public static class ValidateAnimatedWaterEffects
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public static void Run()
    {
        try
        {
            string root = Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
            AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
            {
                string file = new AssemblyName(args.Name).Name + ".dll";
                foreach (var dir in new[] { Path.Combine(root, "build"), "G:/Subnautica/BepInEx/core", "G:/Subnautica/Subnautica_Data/Managed" })
                {
                    string path = Path.Combine(dir, file);
                    if (File.Exists(path)) return Assembly.LoadFile(path);
                }
                return null;
            };
            var mod = Assembly.LoadFile(Path.Combine(root, "build/MMS.Player.Audit.dll"));
            var game = Assembly.LoadFile(Path.Combine(root, "build/MMS.Game.Audit.dll"));
            CheckWave(mod, game);
            CheckRefraction();



            CheckImportedModelDecalCoverage(mod);
            CheckDecalSwimLifecycle(mod);
            CheckWetOverlayVisibility(mod);
            CheckDecalWaterline(mod);
            CheckModelContact(mod);
            CheckPuddleTileSeams(mod);
            CheckFloor(mod, game);
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }

    static ValidateAnimatedWaterEffects()
    {
        EditorApplication.playModeStateChanged += state => {
            if (state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool("MMS.FoundationSurfaceTest",false)) return;
            SessionState.SetBool("MMS.FoundationSurfaceTest",false);
            try
            {
                string root=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
                var mod=Assembly.LoadFile(Path.Combine(root,"build/MMS.Player.Audit.dll"));
                CheckFoundationMeshHeight(mod);
                EditorApplication.Exit(0);
            }
            catch(Exception error) { Debug.LogException(error);EditorApplication.Exit(1); }
        };
    }

    public static void RunFoundationPlay()
    {
        SessionState.SetBool("MMS.FoundationSurfaceTest",true);
        EditorApplication.isPlaying=true;
    }

    private static void CheckFoundationMeshHeight(Assembly mod)
    {
        var node=new GameObject("Visible tops of one deck collider");
        var filter=node.AddComponent<MeshFilter>();
        var mesh=new Mesh { vertices=new[]{new Vector3(-1,0,-1),new Vector3(-1,0,1),new Vector3(0,0,-1),new Vector3(0,0,1),
            new Vector3(0,-.116f,-1),new Vector3(0,-.116f,1),new Vector3(1,-.116f,-1),new Vector3(1,-.116f,1)},
            triangles=new[]{0,1,2,2,1,3,4,5,6,6,5,7} };
        mesh.UploadMeshData(true);
        filter.sharedMesh=mesh;
        var query=mod.GetType("MikuPlayerReplacer.FoundationSurface").GetMethod("TryPoint",BindingFlags.Static|BindingFlags.NonPublic);
        object[] high={filter,Vector3.left*.5f,Vector3.zero},low={filter,Vector3.right*.5f,Vector3.zero};
        if(!(bool)query.Invoke(null,high)||!(bool)query.Invoke(null,low)||Mathf.Abs(((Vector3)high[2]).y-((Vector3)low[2]).y-.116f)>.002f)
            throw new Exception("Could not resolve two visual heights inside a non-readable deck mesh");
        UnityEngine.Object.DestroyImmediate(node);
        Debug.Log("VISIBLE_DECK_HEIGHT_PASS difference=.116m");
    }

    private static void CheckWetOverlayVisibility(Assembly mod)
    {
        var node = new GameObject("Wet hair visibility");
        var source = node.AddComponent<SkinnedMeshRenderer>();
        var mesh = new Mesh
        {
            vertices = new[] { Vector3.left, Vector3.right, Vector3.forward },
            triangles = new[] { 0, 2, 1 }
        };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh.subMeshCount=2;
        mesh.SetTriangles(new[]{0,2,1},1);
        var skinMaterial=new Material(Shader.Find("Standard")){name="Face skin"};
        var eyeMaterial=new Material(Shader.Find("Standard")){name="Miku_PBR_Eyes+"};
        source.sharedMaterials=new[]{skinMaterial,eyeMaterial};
        source.sharedMesh = mesh;
        var type = mod.GetType("MikuPlayerReplacer.WetSurfaceFilm", true);
        using (var film = (IDisposable)Activator.CreateInstance(type, new object[] { new[] { source } }))
        {
            type.GetField("HairSource").SetValue(film, source);
            var prepare = type.GetMethod("PrepareNext");
            for (int i = 0; i < 8 && !(bool)prepare.Invoke(film, null); i++) { }
            var overlay = node.transform.Find("MMS_WaterFilm").GetComponent<SkinnedMeshRenderer>();
            if(overlay.sharedMesh.subMeshCount!=1||overlay.sharedMesh.GetIndexCount(0)!=3)
                throw new Exception("Wet surface included the model's eye material");
            var refresh = type.GetMethod("RefreshCameraVisibility");
            source.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            refresh.Invoke(film, null);
            if (!overlay.forceRenderingOff) throw new Exception("Wet hair still draws when the source casts only shadows");
            source.shadowCastingMode = ShadowCastingMode.On;
            refresh.Invoke(film, null);
            if (overlay.forceRenderingOff) throw new Exception("Wet hair did not return to an external view");
            Debug.Log("FIRST_PERSON_WET_HAIR_PASS");
            Debug.Log("WET_EYE_MATERIAL_EXCLUSION_PASS");
        }
        UnityEngine.Object.DestroyImmediate(skinMaterial);
        UnityEngine.Object.DestroyImmediate(eyeMaterial);
    }

    private static void CheckDecalWaterline(Assembly mod)
    {
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.transform.position = new Vector3(12, 0, 12);
        var filter = quad.GetComponent<MeshFilter>();
        var mesh = UnityEngine.Object.Instantiate(filter.sharedMesh);
        filter.sharedMesh = mesh;
        mesh.SetUVs(2, new System.Collections.Generic.List<Vector3>(mesh.vertices));
        mesh.SetUVs(3, new System.Collections.Generic.List<Vector3>(mesh.normals));
        var shaders = mod.GetType("MikuPlayerReplacer.WaterEffectShaders", true);
        var shader = (Shader)shaders.GetProperty("Film", BindingFlags.Public | BindingFlags.Static).GetValue(null);
        var material = new Material(shader);
        quad.GetComponent<Renderer>().sharedMaterial = material;
        material.EnableKeyword("MMS_WET_DECALS");
        material.SetFloat("_Wet", 1);
        material.SetFloat("_LocalWetOnly", 1);
        material.SetFloat("_BaseWet", 1);
        material.SetTexture("_FlowNormal", (Texture)shaders.GetProperty("Normal", BindingFlags.Public | BindingFlags.Static).GetValue(null));
        var camera = new GameObject("Decal animated shoreline camera").AddComponent<Camera>();
        camera.transform.position = quad.transform.position + Vector3.back;
        camera.orthographic = true;
        camera.orthographicSize = .2f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        var target = new RenderTexture(128, 128, 24);
        camera.targetTexture = target;
        var image = new Texture2D(128, 128, TextureFormat.RGB24, false);
        var wave = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
        wave.SetPixel(0, 0, new Color(0, 10, 0, 1));
        wave.Apply();
        var previousWave = Shader.GetGlobalTexture("_MMSOceanDisplacement");
        var previousLine = Shader.GetGlobalVector("_MMSOceanWaterline");
        var previousDebug = Shader.GetGlobalFloat("_MMSWaterDebug");
        try
        {
            Shader.SetGlobalTexture("_MMSOceanDisplacement", wave);
            Shader.SetGlobalVector("_MMSOceanWaterline", new Vector4(.05f, -.04f, 0, 0));
            Shader.SetGlobalFloat("_MMSWaterDebug", 1);
            Action capture = () => {
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 128, 128), 0, 0);
                image.Apply();
                RenderTexture.active = null;
            };
            capture();
            var markers = image.GetPixels32();
            Shader.SetGlobalVector("_MMSOceanWaterline", new Vector4(.05f, 5f, 0, 0));
            material.SetFloat("_WaterY", 5);
            capture();
            if (image.GetPixels32().Any(p=>p.g-p.r>8))
                throw new Exception("Decals still render below the animated waterline");
            Shader.SetGlobalVector("_MMSOceanWaterline", new Vector4(.05f, -.04f, 0, 0));
            var interBeadPixels = new System.Collections.Generic.List<int>();
            for (int section = 0; section < 4; section++)
            {
                int marked = 0;
                for (int y = 94; y < 124; y++) for (int x = section * 32; x < (section + 1) * 32; x++)
                {
                    int i = y * 128 + x;
                    int marker = markers[i].g - markers[i].r;
                    if (marker > 15) marked++;
                    if (marker <= 1) interBeadPixels.Add(i);
                }
                if (marked < 5 || marked > 650)
                    throw new Exception("Decals are missing or cover a solid band in section " + section + ", beads=" + marked);
            }
            material.SetFloat("_DrainTime", .47f);
            capture();
            var moved = image.GetPixels32();
            int animated = 0;
            for (int i = 94 * 128; i < 124 * 128; i++)
                if (Math.Abs((markers[i].g - markers[i].r) - (moved[i].g - moved[i].r)) > 12) animated++;
            if (animated < 40) throw new Exception("Wet decals did not move across the surface: " + animated);
            Shader.SetGlobalFloat("_MMSWaterDebug", 0);
            camera.backgroundColor = Color.gray;
            capture();
            var wet = image.GetPixels32();
            material.SetFloat("_Wet", 0);
            capture();
            var dry = image.GetPixels32();
            int filmPixels = 0;
            foreach (int i in interBeadPixels)
                if (Mathf.Abs(wet[i].g - dry[i].g) > 8) filmPixels++;
            if (filmPixels < interBeadPixels.Count * .8f)
                throw new Exception("Wet film is missing between beads");
            Debug.Log("WET_DECAL_DYNAMIC_WATERLINE_PASS animatedPixels=" + animated + " baseFilmPixels=" + filmPixels);
            Shader.SetGlobalFloat("_MMSWaterDebug", 1);
            camera.backgroundColor = Color.black;
            camera.transform.position = quad.transform.position + Vector3.forward;
            camera.transform.LookAt(quad.transform.position);
            material.SetFloat("_Wet", 1);
            material.SetFloat("_DryInterior", 1);
            material.SetInt("_SourceCull", (int)CullMode.Off);
            capture();
            int backFaceBeads = image.GetPixels32().Count(p => p.g - p.r > 15);
            if (backFaceBeads < 100) throw new Exception("Two-sided model surface lost its water on the reverse side: " + backFaceBeads);
            Debug.Log("TWO_SIDED_WET_DECAL_PASS markedPixels=" + backFaceBeads);
        }
        finally
        {
            Shader.SetGlobalTexture("_MMSOceanDisplacement", previousWave);
            Shader.SetGlobalVector("_MMSOceanWaterline", previousLine);
            Shader.SetGlobalFloat("_MMSWaterDebug", previousDebug);
            camera.targetTexture = null;
            foreach (var asset in new UnityEngine.Object[] { camera.gameObject, quad, target, mesh, material, image, wave })
                UnityEngine.Object.DestroyImmediate(asset);
        }
    }

    private static void CheckWave(Assembly mod, Assembly game)
    {
        if (!SystemInfo.supportsAsyncGPUReadback) throw new Exception("Test requires GPU readback");
        var surfaceType = game.GetType("WaterSurface", true);
        var node = new GameObject("Test ocean");
        node.SetActive(false);
        node.transform.position = new Vector3(0, 2f, 0);
        var ocean = node.AddComponent(surfaceType);
        surfaceType.GetField("waterOffset").SetValue(ocean, .2f);
        surfaceType.GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, ocean);
        var waves = new RenderTexture(256, 256, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
            { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        var map = surfaceType.GetNestedType("StaticDisplacementTexture", BindingFlags.NonPublic).GetField("displacementTexture");
        map.SetValue(null, waves);
        float patchMeters = (float)surfaceType.GetMethod("GetPatchLength").Invoke(ocean, null) / 100f;
        var ramp = new Texture2D(256, 256, TextureFormat.RGBAFloat, false, true);
        var pixels = new Color[256 * 256];
        for (int y = 0; y < 256; y++)
        for (int x = 0; x < 256; x++)
            pixels[y * 256 + x] = new Color(40, 200 * ((x + .5f) / 256f - .5f) +
                80 * ((y + .5f) / 256f - .5f), -20, 1);
        ramp.SetPixels(pixels);
        ramp.Apply();
        var type = mod.GetType("MikuPlayerReplacer.AnimatedOceanSurface", true);
        var height = type.GetMethod("TryHeight");
        var point = new Vector3(-.75f * patchMeters, 2.2f, .4f * patchMeters);
        foreach (float multiplier in new[] { 1f, -1f })
        {
            if (multiplier < 0)
            {
                for (int i = 0; i < pixels.Length; i++) pixels[i].g = -pixels[i].g;
                ramp.SetPixels(pixels);
                ramp.Apply();
            }
            Graphics.Blit(ramp, waves);
            using (var sampler = (IDisposable)Activator.CreateInstance(type, true))
            {
                var query = new object[] { point, point, 0f };
                if ((bool)height.Invoke(sampler, query)) throw new Exception("Water reported a sample before readback");
                AsyncGPUReadback.WaitAllRequests();
                if (!(bool)height.Invoke(sampler, query)) throw new Exception("Water readback did not yield a sample");
                float result = (float)query[2];
                float expected = 2.2f - (.58f + .64f / patchMeters) * multiplier;
                if (Mathf.Abs(result - expected) > .015f)
                    throw new Exception("Incorrect signed wave height " + result);
                Debug.Log("ANIMATED_WATER_HEIGHT_PASS height=" + result);

                query[1] = point + Vector3.right * 104f;
                if (!(bool)height.Invoke(sampler, query)) throw new Exception("Missing wave sample at fade distance");
                expected = 2.2f - (.58f + .32f / patchMeters) * .5f * multiplier;
                if (Mathf.Abs((float)query[2] - expected) > .015f) throw new Exception("Water height did not fade with camera distance");
                query[1] = point + Vector3.right * 200f;
                if ((bool)height.Invoke(sampler, query)) throw new Exception("Waves beyond their native range");
                Debug.Log("ANIMATED_WATER_NATIVE_UNITS_PASS patchMeters=" + patchMeters + " fade=true wrappedCoordinates=true");
            }
        }
        map.SetValue(null, null);
        var predict = type.GetMethod("ExtrapolationFactor", BindingFlags.Static | BindingFlags.NonPublic);
        float correction = (float)predict.Invoke(null, new object[] { .030f, .016f });
        if (Mathf.Abs(correction - 1.875f) > .001f) throw new Exception("No delayed-wave correction");
        Debug.Log("WAVE_DELAY_COMPENSATION_PASS");
    }

    private static void CheckImportedModelDecalCoverage(Assembly mod)
    {
        string path = Directory.GetFiles("G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models",
            "GirlsFrontline LeneSSR0101.pmx", SearchOption.AllDirectories).First();
        object Field(object obj, string name) => obj.GetType().GetField(name).GetValue(obj);
        var pmx = mod.GetType("MikuPlayerReplacer.PmxReader").GetMethod("Read").Invoke(null, new object[] { path });
        var model = mod.GetType("MikuPlayerReplacer.PmxConverter").GetMethod("Convert").Invoke(null, new[] { pmx, "Whole model wetness test" });
        var metadata = (IList)Field(model, "Bones");
        var materials = (IList)Field(model, "Materials");
        var actor = new GameObject("Lene whole model wetness");
        var bones = new Transform[metadata.Count];
        for (int i = 0; i < bones.Length; i++) bones[i] = new GameObject("Coat bone " + i).transform;
        for (int i = 0; i < bones.Length; i++)
        {
            int parent = (int)Field(metadata[i], "Parent");
            bones[i].SetParent(parent < 0 ? actor.transform : bones[parent], false);
            bones[i].localPosition = (Vector3)Field(metadata[i], "LocalPos");
            bones[i].localRotation = (Quaternion)Field(metadata[i], "LocalRot");
            bones[i].localScale = (Vector3)Field(metadata[i], "LocalScale");
        }
        CheckActualModelDecalCoverage(mod, model, actor, bones);
        UnityEngine.Object.DestroyImmediate(actor);
    }

    private static void CheckDecalSwimLifecycle(Assembly mod)
    {
        var type = mod.GetType("MikuPlayerReplacer.MikuPlayerReplacerPlugin");
        var plugin = FormatterServices.GetUninitializedObject(type);
        var observe = type.GetMethod("ObserveDecalWater", Members);
        var wetness = type.GetField("_surfaceWetness", Members);
        var deposit = type.GetField("_mediumDepositUntil", Members);
        observe.Invoke(plugin, new object[] { true, 1f, .3f });
        if ((float)wetness.GetValue(plugin) != 1f || (float)deposit.GetValue(plugin) != 0f)
            throw new Exception("Native swimming did not refresh full-body wetness");
        observe.Invoke(plugin, new object[] { false, 2f, .1f });
        if ((float)deposit.GetValue(plugin) != 7f || (float)wetness.GetValue(plugin) <= .9f)
            throw new Exception("Leaving water did not retain wetness and start the floor deposit window");
        observe.Invoke(plugin, new object[] { false, 23f, 21f });
        if ((float)wetness.GetValue(plugin) != 0f || (float)deposit.GetValue(plugin) != 7f)
            throw new Exception("Decals did not dry or the floor deposit was retriggered");
        Debug.Log("NATIVE_DECAL_SWIM_LIFECYCLE_PASS");
    }

    private static void CheckActualModelDecalCoverage(Assembly mod, object model, GameObject actor, Transform[] bones)
    {
        object Field(object obj, string name) => obj.GetType().GetField(name).GetValue(obj);
        var renderers = new System.Collections.Generic.List<SkinnedMeshRenderer>();
        var meshAssets = new System.Collections.Generic.List<Mesh>();
        var workspace = Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
        var sourceBundle = AssetBundle.LoadFromFile(Path.Combine(workspace, "build/native-vrm-project/Output/mms-vrm-shaders"));
        var sourceShader = sourceBundle.LoadAllAssets<Shader>().First(shader => shader.name == "MMS/NativePBR");
        var materials = ((IList)Field(model, "Materials")).Cast<object>().Select(source => {
            var material = new Material(sourceShader) { name = (string)Field(source, "Name"), color = new Color(.28f,.28f,.28f) };
            material.SetInt("_Cull", (int)Field(source, "Cull"));
            return material;
        }).ToArray();
        foreach (object data in (IList)Field(model, "Meshes"))
        {
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
            mesh.vertices = (Vector3[])Field(data, "Vertices");
            mesh.normals = (Vector3[])Field(data, "Normals");
            mesh.uv = (Vector2[])Field(data, "Uvs");
            mesh.boneWeights = (BoneWeight[])Field(data, "Weights");
            mesh.bindposes = Array.ConvertAll(bones, bone => bone.worldToLocalMatrix);
            var indices = (int[][])Field(data, "Indices");
            mesh.subMeshCount = indices.Length;
            for (int i = 0; i < indices.Length; i++) mesh.SetTriangles(indices[i], i, false);
            mesh.RecalculateBounds();
            meshAssets.Add(mesh);
            var node = new GameObject("Model surface");
            node.transform.SetParent(actor.transform, false);
            var skin = node.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = mesh;
            skin.bones = bones;
            skin.rootBone = actor.transform;
            skin.localBounds = mesh.bounds;
            skin.sharedMaterials = ((int[])Field(data, "SubMeshMaterials")).Select(index => materials[index]).ToArray();
            renderers.Add(skin);
        }
        var camera = new GameObject("Full model decal camera").AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.orthographic = true;
        camera.orthographicSize = .83f;
        camera.renderingPath = RenderingPath.Forward;
        camera.targetTexture = new RenderTexture(512,512,24);
        var light = new GameObject("Full model key light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(25, 0, 0);
        var image = new Texture2D(512,512,TextureFormat.RGB24,false);
        var previousDebug = Shader.GetGlobalFloat("_MMSWaterDebug");
        var filmType = mod.GetType("MikuPlayerReplacer.WetSurfaceFilm");
        try
        {
            using (var film = (IDisposable)Activator.CreateInstance(filmType, new object[] { renderers.ToArray() }))
            {
                filmType.GetField("LocalWetOnly").SetValue(film,true);
                filmType.GetField("BaseWet").SetValue(film,1f);
                filmType.GetMethod("EnableSurfaceDecals").Invoke(film,null);
                for (int i = 0; i < 500 && !(bool)filmType.GetMethod("PrepareNext").Invoke(film,null); i++) { }
                foreach (var skin in renderers)
                {
                    var overlay = skin.transform.Find("MMS_WaterFilm").GetComponent<SkinnedMeshRenderer>();
                    if (overlay.sharedMaterials.Any(slot => !slot.IsKeywordEnabled("MMS_WET_DECALS")))
                        throw new Exception("A model overlay material lost its decal variant");
                }

                var step = filmType.GetMethod("Step");
                step.Invoke(film,new object[] { 1f,5f,true,.19f });
                Shader.SetGlobalFloat("_MMSWaterDebug", 1);
                foreach (float side in new[] { -1f, 1f })
                {
                    var aim = Vector3.up * .76f;
                    camera.transform.position = aim + Vector3.forward * side * 3f;
                    camera.transform.LookAt(aim);
                    camera.Render();
                    RenderTexture.active = camera.targetTexture;
                    image.ReadPixels(new Rect(0,0,512,512),0,0);
                    image.Apply();
                    RenderTexture.active = null;
                    var pixels = image.GetPixels32();
                    int[] regions = new int[9];
                    for (int y = 25; y < 480; y++) for (int x = 105; x < 407; x++)
                    {
                        var pixel = pixels[y*512+x];
                        if (pixel.g - pixel.r > 10) regions[Math.Min(2,(y-25)/152)*3+Math.Min(2,(x-105)/101)]++;
                    }
                    if (regions[3] < 15 || regions[4] < 15 || regions[5] < 15 || regions[7] < 50 || regions[1] < 50)
                        throw new Exception("Real model has missing decal regions at side " + side + ": " + string.Join(",",regions));
                    Debug.Log("LENE_FULL_MODEL_DECAL_PASS side=" + side + " marked=" + string.Join(",",regions));
                }
            }
        }
        finally
        {
            Shader.SetGlobalFloat("_MMSWaterDebug", previousDebug);
            var target = camera.targetTexture;
            camera.targetTexture = null;
            foreach(var asset in new UnityEngine.Object[] { camera.gameObject, light.gameObject, target, image })
                UnityEngine.Object.DestroyImmediate(asset);
            foreach (var material in materials) UnityEngine.Object.DestroyImmediate(material);
            foreach (var mesh in meshAssets) UnityEngine.Object.DestroyImmediate(mesh);
            sourceBundle.Unload(true);
        }
    }

    private static void CheckModelContact(Assembly mod)
    {
        var actor = new GameObject("Sloped lower model mesh");
        var skin = actor.AddComponent<SkinnedMeshRenderer>();
        var mesh = new Mesh();
        mesh.vertices = new[] { new Vector3(-.2f, .2f, -.2f), new Vector3(.2f, .2f, -.2f),
            new Vector3(-.2f, 0, .2f), new Vector3(.2f, 0, .2f) };
        mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh.boneWeights = Array.ConvertAll(mesh.vertices, unused => new BoneWeight { boneIndex0 = 0, weight0 = 1 });
        mesh.bindposes = new[] { Matrix4x4.identity };
        skin.bones = new[] { actor.transform };
        skin.sharedMesh = mesh;
        skin.localBounds = mesh.bounds;
        var graphType = mod.GetType("MikuPlayerReplacer.SurfaceDrainage", true);
        var graph = Activator.CreateInstance(graphType, new object[] { skin });
        var ready = graphType.GetProperty("Ready");
        if (!System.Threading.SpinWait.SpinUntil(() => (bool)ready.GetValue(graph), 3000)) throw new Exception("Surface index timed out");
        var ray = new object[] { new Vector3(-.05f, 1, 0), new Vector3(-.05f, -.1f, 0), -1, 1f, 0, Vector3.zero };
        if (!(bool)graphType.GetMethod("TraceContact").Invoke(graph, ray)) throw new Exception("Falling water went through the lower mesh");
        var track = graphType.GetMethod("StartAt").Invoke(graph, new object[] { ray[4], ray[5], .002f, 0f, Vector3.down });
        var position = track.GetType().GetField("Position");
        var initial = (Vector3)position.GetValue(track);
        graphType.GetMethod("Advance").Invoke(graph, new object[] { track, .033f, .5f });
        var current = (Vector3)position.GetValue(track);
        if (current.z <= initial.z || current.y >= initial.y) throw new Exception("Caught water did not continue downhill");
        for (int frame = 0; frame < 12; frame++)
            graphType.GetMethod("Advance").Invoke(graph, new object[] { track, .033f, .5f });
        var traceType = mod.GetType("MikuPlayerReplacer.ResidualWaterTrails", true);
        var trails = Activator.CreateInstance(traceType, true);
        traceType.GetMethod("Record").Invoke(trails, new object[] { graph, track, .004f, 1f });
        var update = traceType.GetMethod("Update");
        var marks = (IList)update.Invoke(trails, new object[] { 1f });
        if (marks.Count == 0) throw new Exception("Released water left no wet mark");
        var amount = marks[0].GetType().GetField("Amount");
        float fresh = (float)amount.GetValue(marks[0]);
        update.Invoke(trails, new object[] { 2f });
        float faded = (float)amount.GetValue(marks[0]);
        update.Invoke(trails, new object[] { 4f });
        if (faded <= 0 || faded >= fresh || marks.Count != 0)
            throw new Exception("Released water mark did not fade and expire");
        Debug.Log("WATER_RELEASE_TRAIL_PASS gradualFade=true");
        var start = graphType.GetMethod("StartFace").Invoke(graph, new object[] { 0 });
        traceType.GetMethod("Record").Invoke(trails, new object[] { graph, start, .004f, 5f });
        if (((IList)update.Invoke(trails, new object[] { 5f })).Count != 1)
            throw new Exception("A drop releasing in place did not leave a wet spot");
        Debug.Log("WATER_RELEASE_SPOT_PASS");
        var runoff = graphType.GetMethod("StartRunoff");
        var random = new System.Random(210);
        var a = runoff.Invoke(graph, new object[] { start, .002f, 0f, random });
        var b = runoff.Invoke(graph, new object[] { start, .002f, 0f, random });
        if (((Vector3)position.GetValue(a) - (Vector3)position.GetValue(b)).sqrMagnitude < .0001f)
            throw new Exception("Water still emits from identical locations");
        Debug.Log("WATER_MODEL_REATTACH_PASS downhill=true variedEmissions=true");
    }

    private static void CheckPuddleTileSeams(Assembly mod)
    {
        var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
        deck.transform.position = new Vector3(10, 0, 10);
        deck.transform.localScale = new Vector3(2, .1f, 2);
        var camera = new GameObject("Oblique puddle seam camera").AddComponent<Camera>();
        camera.renderingPath = RenderingPath.Forward;
        camera.nearClipPlane = .025f;
        camera.transform.position = deck.transform.position + new Vector3(-.75f, .6f, -.9f);
        camera.transform.LookAt(deck.transform.position);
        camera.targetTexture = new RenderTexture(512, 512, 24);
        var image = new Texture2D(512, 512, TextureFormat.RGB24, false);
        var type = mod.GetType("MikuPlayerReplacer.WetGroundPuddles", true);
        var previousDebug = Shader.GetGlobalFloat("_MMSWaterDebug");
        try
        {
            Shader.SetGlobalFloat("_MMSWaterDebug", 1);
            using (var effect = (IDisposable)Activator.CreateInstance(type, new object[] { (Transform)null }))
            {
                var create = type.GetMethod("Create", Members);
                var publish = type.GetMethod("Publish", Members);
                var step = type.GetMethod("Step");
                for (int y = -1; y <= 0; y++) for (int x = -1; x <= 0; x++)
                {
                    var rotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
                    var patch = create.Invoke(effect, new object[] { deck.transform, x, y, 0f, rotation });
                    var patchType = patch.GetType();
                    var pixels = (Color32[])patchType.GetField("Pixels").GetValue(patch);
                    for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(127, 255, 255, 255);
                    patchType.GetField("MinX").SetValue(patch, 0);
                    patchType.GetField("MinY").SetValue(patch, 0);
                    patchType.GetField("MaxX").SetValue(patch, 47);
                    patchType.GetField("MaxY").SetValue(patch, 47);
                    publish.Invoke(effect, new[] { patch });
                    patchType.GetField("Uploaded").SetValue(patch, true);
                    patchType.GetField("MaxWet").SetValue(patch, 1f);
                }
                step.Invoke(effect, new object[] { .016f });
                foreach (float level in new[] { -.038f, .038f })
                {
                    // Separate the visible top from the collision plane without moving the projectors.
                    var finish = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    finish.transform.position = deck.transform.position + Vector3.up * (level - .01f);
                    finish.transform.localScale = new Vector3(2, .02f, 2);
                    deck.GetComponent<Renderer>().enabled = false;
                    camera.Render();
                    RenderTexture.active = camera.targetTexture;
                    image.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
                    image.Apply();
                    RenderTexture.active = null;
                    UnityEngine.Object.DestroyImmediate(finish);
                    int missing = 0;
                    for (int y = -16; y <= 16; y++) for (int x = -16; x <= 16; x++)
                    {
                        var pixel = camera.WorldToScreenPoint(deck.transform.position + new Vector3(x * .005f, level, y * .005f));
                        var color = image.GetPixel(Mathf.FloorToInt(pixel.x), Mathf.FloorToInt(pixel.y));
                        if (color.b - color.g < .4f || color.r - color.g < .3f) missing++;
                    }
                    if (missing > 0) throw new Exception("Puddle tile seam at height " + level + ", clipped samples=" + missing);
                    Debug.Log("PUDDLE_TILE_SEAMS_PASS receiverOffset=" + level);
                }
            }
        }
        finally
        {
            Shader.SetGlobalFloat("_MMSWaterDebug", previousDebug);
            var target = camera.targetTexture;
            camera.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(camera.gameObject);
            UnityEngine.Object.DestroyImmediate(image);
            UnityEngine.Object.DestroyImmediate(deck);
        }
    }

    private static void CheckFloor(Assembly mod, Assembly game)
    {
        var actor = new GameObject("Wet floor actor");
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name="BaseFoundationPlatform";
        floor.transform.position = new Vector3(0, -.05f, 0);
        floor.transform.localScale = new Vector3(3, .1f, 3);
        floor.AddComponent(game.GetType("BaseCell",true));
        Physics.SyncTransforms();
        var type = mod.GetType("MikuPlayerReplacer.WetGroundPuddles", true);
        using (var effect = (IDisposable)Activator.CreateInstance(type, Members, null, new object[] { actor.transform }, null))
        {
            var trace = type.GetMethod("TraceFootprint");
            var step = type.GetMethod("Step");
            var soleType=mod.GetType("MikuPlayerReplacer.ModelSole");
            var shoe=new GameObject("Wide shoe sole with high ankle").transform;
            shoe.position=Vector3.up*.33f;
            var skin=shoe.gameObject.AddComponent<SkinnedMeshRenderer>();
            var shoeMesh=new Mesh
            {
                vertices=new[]{new Vector3(-.085f,0,-.066f),new Vector3(.073f,0,-.066f),new Vector3(.096f,0,.133f),new Vector3(-.11f,0,.144f)},
                boneWeights=Enumerable.Repeat(new BoneWeight{weight0=1},4).ToArray(),
                bindposes=new[]{Matrix4x4.Translate(Vector3.down*.33f)}
            };
            skin.sharedMesh=shoeMesh;
            skin.bones=new[]{shoe};
            var sole=soleType.GetMethod("Build").Invoke(null,new object[]{skin,shoe});
            var pose=soleType.GetMethod("UpdatePose");
            shoe.position+=Vector3.up*.40f;pose.Invoke(sole,null);
            if ((bool)trace.Invoke(effect, new object[] { sole,.8f,-1f }))
                throw new Exception("Airborne foot detected as landing");
            shoe.position=Vector3.up*.33f;pose.Invoke(sole,null);
            if ((bool)trace.Invoke(effect, new object[] { sole,.8f,.1f }))
                throw new Exception("Foot wet a submerged floor");
            if (!(bool)trace.Invoke(effect, new object[] { sole,.8f,-1f }))
                throw new Exception("Foot did not contact floor");
            UnityEngine.Object.DestroyImmediate(shoe.gameObject);
            UnityEngine.Object.DestroyImmediate(shoeMesh);
            int wet = 0;
            foreach (var patch in (IList)type.GetField("patches", Members).GetValue(effect))
            {
            var receiver = (Renderer)patch.GetType().GetField("Renderer").GetValue(patch);
            if (receiver.sharedMaterial.GetInt("_WaterStencilTest") != (int)CompareFunction.Always)
                throw new Exception("Base patch inherits the generic stencil rejection");
            foreach (float cell in (float[])patch.GetType().GetField("Wet").GetValue(patch))
                if (cell > .3f) wet++;
            }
            float depth = (float)type.GetProperty("TotalVolume").GetValue(effect);
            for (int i = 0; i < 12; i++) step.Invoke(effect, new object[] { .016f });
            if (wet < 140 || depth != 0 || !(bool)type.GetProperty("HasVisibleWater").GetValue(effect))
                throw new Exception("Wet footprint did not render as a stain, cells=" + wet);
            CheckDeckVisibility(type,effect,floor);
            Debug.Log("MODEL_SHOE_FOOTPRINT_PASS ankle=.33 visibleCells=" + wet);
        }
        using (var effect = (IDisposable)Activator.CreateInstance(type, Members, null, new object[] { actor.transform }, null))
        {
            var pluginType = mod.GetType("MikuPlayerReplacer.MikuPlayerReplacerPlugin");
            var plugin = FormatterServices.GetUninitializedObject(pluginType);
            var playerObject = new GameObject("Medium quality player");
            playerObject.SetActive(false);
            playerObject.transform.position = Vector3.up * .65f;
            var player = playerObject.AddComponent(game.GetType("Player"));
            pluginType.GetField("_container", Members).SetValue(plugin, actor.transform);
            pluginType.GetField("_mediumPuddles", Members).SetValue(plugin, effect);
            pluginType.GetField("_mediumWaterRandom", Members).SetValue(plugin, new System.Random(42));
            pluginType.GetField("_effectWaterline", Members).SetValue(plugin, 5f);
            var deposit = pluginType.GetMethod("DepositMediumWater", Members);
            if (!(bool)deposit.Invoke(plugin, new object[] { player })) throw new Exception("Puddle burst missed the floor");
            int count = (int)type.GetProperty("Count").GetValue(effect);
            int impacts = (int)type.GetProperty("Impacts").GetValue(effect);
            if (count < 4 || impacts != 25) throw new Exception("Puddle burst did not cover the floor area");
            Debug.Log("MEDIUM_WATER_BURST_PASS impacts=" + impacts + " tiles=" + count);
            var step=type.GetMethod("Step");
            actor.transform.position=Vector3.right*79;
            step.Invoke(effect,new object[]{.016f});
            if ((int)type.GetProperty("Count").GetValue(effect)!=count)
                throw new Exception("Puddles inside 80 metres were removed");
            actor.transform.position=Vector3.right*81;
            step.Invoke(effect,new object[]{.016f});
            if ((int)type.GetProperty("Count").GetValue(effect)!=0)
                throw new Exception("Puddles outside 80 metres were retained");
            actor.transform.position=Vector3.zero;
            floor.AddComponent(game.GetType("TerrainColliderMarker",true));
            if ((bool)type.GetMethod("TraceFloor").Invoke(effect,new object[]{Vector3.up,2f,.009f,-1f}) ||
                (int)type.GetProperty("Count").GetValue(effect)!=0)
                throw new Exception("Terrain received a puddle");
            Debug.Log("WATER_TERRAIN_AND_RANGE_PASS retain=79m release=81m");
        }
    }

    private static void CheckDeckVisibility(Type type,object effect,GameObject floor)
    {
        floor.GetComponent<Renderer>().enabled=false;
        var finish=GameObject.CreatePrimitive(PrimitiveType.Cube);
        finish.transform.position=Vector3.down*.1285f;
        finish.transform.localScale=new Vector3(3,.025f,3);
        UnityEngine.Object.DestroyImmediate(finish.GetComponent<Collider>());
        var camera=new GameObject("Deck near and far").AddComponent<Camera>();
        camera.renderingPath=RenderingPath.Forward;
        camera.targetTexture=new RenderTexture(256,256,24);
        var light=new GameObject("Deck fixture light").AddComponent<Light>();
        light.type=LightType.Directional;
        light.transform.rotation=Quaternion.Euler(50,0,0);
        var image=new Texture2D(256,256,TextureFormat.RGB24,false);
        var visible=type.GetField("Visible");
        var step=type.GetMethod("Step");
        const string stencilAsset="Assets/MmsDeckStencilFixture.shader";
        File.WriteAllText(stencilAsset,
            "Shader \"Hidden/MMS/DeckStencilFixture\" { SubShader { Pass {" +
            "ColorMask 0 ZWrite Off ZTest Always Cull Off Stencil { Ref 1 Comp Always Pass Replace }" +
            "\nCGPROGRAM\n#pragma vertex vert\n#pragma fragment frag\n#include \"UnityCG.cginc\"\n" +
            "float4 vert(float4 p:POSITION):SV_POSITION{return UnityObjectToClipPos(p);}" +
            "float4 frag():SV_Target{return 0;}\nENDCG\n} } }");
        AssetDatabase.ImportAsset(stencilAsset,ImportAssetOptions.ForceSynchronousImport);
        var writer=new Material(AssetDatabase.LoadAssetAtPath<Shader>(stencilAsset));
        var stamp=new CommandBuffer { name="Mark base deck stencil" };
        stamp.DrawMesh(finish.GetComponent<MeshFilter>().sharedMesh,finish.transform.localToWorldMatrix,writer);
        camera.AddCommandBuffer(CameraEvent.BeforeForwardAlpha, stamp);
        Func<bool,Color32[]> capture=show=>{
            visible.SetValue(effect,show);
            step.Invoke(effect,new object[]{.016f});
            camera.Render();
            RenderTexture.active=camera.targetTexture;
            image.ReadPixels(new Rect(0,0,256,256),0,0);
            image.Apply();
            RenderTexture.active=null;
            return image.GetPixels32();
        };
        foreach(float distance in new[]{.45f,1.7f})
        {
            camera.transform.position=new Vector3(0,distance*.8f,-distance);
            camera.transform.LookAt(Vector3.forward*.04f-Vector3.up*.116f);
            var dry=capture(false);var wet=capture(true);
            int changed=0;
            for(int i=0;i<wet.Length;i++)if(Math.Abs(wet[i].r-dry[i].r)>4)changed++;
            if(changed<12)throw new Exception("Deck water disappears at distance "+distance+", pixels="+changed);
            Debug.Log("FOUNDATION_RECESS_WATER_PASS recess=.116m distance="+distance+" pixels="+changed);
        }
        var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
        var actorMesh=UnityEngine.Object.Instantiate(cube.GetComponent<MeshFilter>().sharedMesh);
        UnityEngine.Object.DestroyImmediate(cube);
        var dryActor=new GameObject("Dry animated actor over recessed water");
        dryActor.transform.position=new Vector3(0,-.094f,.024f);
        dryActor.transform.localScale=new Vector3(.105f,.025f,.12f);
        actorMesh.bindposes=new[]{Matrix4x4.identity};
        actorMesh.boneWeights=Enumerable.Repeat(new BoneWeight{weight0=1},actorMesh.vertexCount).ToArray();
        var actorSkin=dryActor.AddComponent<SkinnedMeshRenderer>();
        actorSkin.sharedMesh=actorMesh;actorSkin.bones=new[]{dryActor.transform};actorSkin.rootBone=dryActor.transform;
        actorSkin.localBounds=actorMesh.bounds;
        var actorMaterial=new Material(Shader.Find("Standard"));actorSkin.sharedMaterial=actorMaterial;
        var copy=type.Assembly.GetType("MikuPlayerReplacer.WaterSceneCopy");
        var register=copy.GetMethod("SetPuddleActor");
        var mask=copy.GetField("PuddlesVisible");
        camera.transform.position=new Vector3(0,.55f,-.42f);
        camera.transform.LookAt(new Vector3(0,-.116f,.04f));
        var debug=Shader.GetGlobalFloat("_MMSWaterDebug");
        Shader.SetGlobalFloat("_MMSWaterDebug",1);
        register.Invoke(null,new object[]{new[]{actorSkin}});
        var unmasked=capture(true);mask.SetValue(null,true);var masked=capture(true);
        bool Purple(Color32 p)=>p.r>p.g+22&&p.b>p.g+22;
        int excluded=unmasked.Zip(masked,(a,b)=>Purple(a)&&!Purple(b)).Count(change=>change);
        int remains=masked.Count(Purple);
        if(excluded<15||remains<15)throw new Exception("Actor-only puddle mask did not protect the dry model: pixels="+excluded+" deck="+remains);
        Debug.Log("PUDDLE_DRY_ACTOR_EXCLUSION_PASS removed="+excluded+" ground="+remains);
        register.Invoke(null,new object[]{null});
        Shader.SetGlobalFloat("_MMSWaterDebug",debug);
        foreach(var asset in new UnityEngine.Object[]{dryActor,actorMaterial,actorMesh})UnityEngine.Object.DestroyImmediate(asset);
        camera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha,stamp);
        stamp.Release();
        UnityEngine.Object.DestroyImmediate(writer);
        AssetDatabase.DeleteAsset(stencilAsset);
        UnityEngine.Object.DestroyImmediate(camera.targetTexture);
        UnityEngine.Object.DestroyImmediate(camera.gameObject);
        UnityEngine.Object.DestroyImmediate(light.gameObject);
        UnityEngine.Object.DestroyImmediate(image);
        UnityEngine.Object.DestroyImmediate(finish);
        floor.GetComponent<Renderer>().enabled=true;
    }

    private static void CheckRefraction()
    {
        var bundle = AssetBundle.LoadFromFile("Output/mms-water-effects");
        var shader = bundle.LoadAsset<Shader>("Assets/WaterDrop.shader");
        if (!shader.isSupported) throw new Exception("Drop shader unsupported");
        var material = new Material(shader);
        material.SetFloat("_LabClear", 1);
        var template = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        var mesh = UnityEngine.Object.Instantiate(template.GetComponent<MeshFilter>().sharedMesh);
        UnityEngine.Object.DestroyImmediate(template);
        var colors = new Color[mesh.vertexCount];
        for (int i = 0; i < colors.Length; i++) colors[i] = Color.white;
        mesh.colors = colors;
        var water = new GameObject("Refracting liquid");
        water.AddComponent<MeshFilter>().sharedMesh = mesh;
        water.AddComponent<MeshRenderer>().sharedMaterial = material;
        var pattern = new Texture2D(256, 256, TextureFormat.RGB24, false);
        var pixels = new Color32[256 * 256];
        for (int y = 0; y < 256; y++)
        for (int x = 0; x < 256; x++)
            pixels[y * 256 + x] = (x / 8 + y / 8) % 2 == 0 ? Color.white : Color.black;
        pattern.SetPixels32(pixels);
        pattern.Apply();
        Shader.SetGlobalTexture("_MMS_WaterScene", pattern);
        Shader.SetGlobalVector("_MMS_WaterScene_TexelSize", new Vector4(1f / 256, 1f / 256, 256, 256));
        var camera = new GameObject("Water optics camera").AddComponent<Camera>();
        camera.transform.position = Vector3.back * 3;
        camera.orthographic = true;
        camera.orthographicSize = 1.4f;
        camera.renderingPath = RenderingPath.Forward;
        camera.targetTexture = new RenderTexture(256, 256, 24);
        var image = new Texture2D(256, 256, TextureFormat.RGB24, false);
        Func<float, Color32[]> read = strength =>
        {
            material.SetFloat("_Refraction", strength);
            camera.Render();
            RenderTexture.active = camera.targetTexture;
            image.ReadPixels(new Rect(0, 0, 256, 256), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            return image.GetPixels32();
        };
        foreach (int kind in new[] { 2, 1 })
        {
            material.SetFloat("_Rivulet", kind);
            water.transform.localScale = kind == 2 ? new Vector3(.18f, .26f, .18f) : new Vector3(.09f, .95f, .09f);
            var straight = read(0);
            var bent = read(1);
            int changed = 0;
            for (int i = 0; i < straight.Length; i++)
                if (Math.Abs(straight[i].r - bent[i].r) > 12) changed++;
            if (changed < 40) throw new Exception("Missing refraction for water geometry " + kind + " pixels=" + changed);
            Debug.Log("REALTIME_WATER_REFRACTION_PASS kind=" + kind + " pixels=" + changed);
        }
        material.SetFloat("_WaterClip", 1);
        material.SetFloat("_WaterY", -.75f);
        var liveWave = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
        Shader.SetGlobalTexture("_MMSOceanDisplacement", liveWave);
        Shader.SetGlobalVector("_MMSOceanWaterline", new Vector4(.05f, 0, 0, 0));
        liveWave.SetPixel(0, 0, new Color(0, -100, 0, 1));
        liveWave.Apply();
        var below = read(1);
        liveWave.SetPixel(0, 0, new Color(0, 100, 0, 1));
        liveWave.Apply();
        var above = read(1);
        int clipped = 0;
        for (int i = 0; i < below.Length; i++)
            if (Math.Abs(below[i].r - above[i].r) > 12) clipped++;
        if (clipped < 100) throw new Exception("Water rendering did not follow the changed GPU wave");
        Debug.Log("LIVE_WATER_CLIP_PASS pixels=" + clipped);
        Shader.SetGlobalVector("_MMSOceanWaterline", Vector4.zero);
        Shader.SetGlobalTexture("_MMS_WaterScene", null);
        bundle.Unload(true);
    }
}
