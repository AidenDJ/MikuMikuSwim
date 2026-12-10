using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEditor;

public static class ValidateCarriedWaterRewrite
{
    const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    static object Call(object o, string n, params object[] a) => o.GetType().GetMethod(n, Instance).Invoke(o, a);
    static object Read(object o, string n) => o.GetType().GetField(n, Instance).GetValue(o);
    static object Prop(object o, string n) => o.GetType().GetProperty(n, Instance).GetValue(o, null);
    static void Require(bool state, string message) { if (!state) throw new Exception(message); }

    public static void Run()
    {
        try
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
            AppDomain.CurrentDomain.AssemblyResolve += (s, a) =>
            {
                string file = new AssemblyName(a.Name).Name + ".dll";
                foreach (string directory in new[] { Path.Combine(root, "build/carried-water-audit"), "G:/Subnautica/BepInEx/core", "G:/Subnautica/Subnautica_Data/Managed" })
                {
                    string path = Path.Combine(directory, file);
                    if (File.Exists(path)) return Assembly.LoadFile(path);
                }
                return null;
            };
            var asm = Assembly.LoadFile(Path.Combine(root, "build/carried-water-audit/MMS.Player.Audit.dll"));
            var bodyType = asm.GetType("MikuPlayerReplacer.CarriedWater", true);
            var groundType = asm.GetType("MikuPlayerReplacer.CarriedWaterGround", true);
            var actor = new GameObject("Dry cabin fixture");
            var skin = actor.AddComponent<SkinnedMeshRenderer>();
            var bone = new GameObject("Sampled bone").transform;
            bone.SetParent(actor.transform, false);
            var mesh = new Mesh();
            mesh.vertices = new[] { new Vector3(-.35f, 0, 0), new Vector3(.35f, 0, 0), new Vector3(-.35f, 1, 0), new Vector3(.35f, 1, 0) };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
            mesh.bindposes = new[] { Matrix4x4.identity };
            mesh.boneWeights = new[] { new BoneWeight { weight0 = 1 }, new BoneWeight { weight0 = 1 }, new BoneWeight { weight0 = 1 }, new BoneWeight { weight0 = 1 } };
            skin.sharedMesh = mesh;
            skin.bones = new[] { bone };
            skin.localBounds = new Bounds(Vector3.up * .5f, Vector3.one);
            var originalMaterial = new Material(Shader.Find("Standard"));
            skin.sharedMaterial = originalMaterial;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = Vector3.down * .1f;
            floor.transform.localScale = new Vector3(5, .2f, 5);
            var checker = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            checker.filterMode = FilterMode.Point;
            for (int y = 0; y < checker.height; y++)
            for (int x = 0; x < checker.width; x++)
                checker.SetPixel(x, y, ((x / 2 + y / 2) % 2 == 0) ? Color.white : new Color(.13f, .23f, .38f));
            checker.Apply();
            var floorMaterial = new Material(Shader.Find("Standard"));
            floorMaterial.mainTexture = checker;
            floorMaterial.mainTextureScale = new Vector2(9, 9);
            floor.GetComponent<Renderer>().sharedMaterial = floorMaterial;
            Physics.SyncTransforms();

            object body = Activator.CreateInstance(bodyType, actor.transform, new[] { skin });
            object ground = Activator.CreateInstance(groundType, new object[] { actor.transform });
            var prep = (IEnumerator)Call(body, "Prepare", (object)new[] { skin });
            int steps = 0;
            while (prep.MoveNext()) Require(++steps < 30, "Preparation stalled");
            var probes = (IList)Read(body, "probes");
            Require(probes.Count == 2, "Triangle sampling failed");
            Require(skin.sharedMesh == mesh && skin.sharedMaterial == originalMaterial && skin.bones[0] == bone, "Model data was modified");

            Require(!(bool)Call(body, "Step", .05f, 2f, false, true, null, ground), "Submerged body rendered");
            float soaked = (float)Prop(body, "CarriedVolume");
            Require(soaked > 1e-5f, "Immersion did not acquire water");
            actor.transform.position = new Vector3(1, .55f, 0);
            Physics.SyncTransforms();
            Require((bool)Call(body, "Step", 1f/30, 2f, true, false, null, ground), "Soaked body did not render in cabin");
            var attached = Read(body, "attached");
            Require(((Mesh)Read(attached, "mesh")).vertexCount > 0, "Attached runoff has no geometry");
            var probe = probes[0];
            Vector3 previousAnchor = (Vector3)Read(probe, "Previous");
            bone.localPosition += Vector3.right * .08f;
            Call(body, "Step", 1f/30, 2f, true, false, null, ground);
            Require(((Vector3)Read(probe, "Previous")).x > previousAnchor.x + .03f, "Water anchor failed to follow skinned surface");

            float volume = Mathf.PI * Mathf.Pow(.007f, 3) / 6f;
            Require((bool)Call(body, "Launch", new Vector3(.7f, .14f, .2f), Vector3.down * 5, volume, false), "Impact fixture did not launch");
            int airBefore = (int)Prop(body, "AirborneCount");
            Call(body, "SimulateFlight", 1f/30, -2f, true, ground);
            Require((int)Prop(body, "AirborneCount") > airBefore, "High-energy impact produced no secondary spray");
            Require((int)Prop(ground, "Count") == 1, "Ground impact did not create a tile");
            var patch = ((IList)Read(ground, "patches"))[0];
            float deposited = (float)Read(patch, "Volume");
            Require(deposited > volume * .65f && deposited < volume * .95f, "Ground volume did not reserve the actual splash share");
            Require((bool)Call(ground, "Step", .033f, 30f, 60f, true, null), "Puddle was not visible");
            var poolMesh = (Mesh)Read(Read(ground, "mesh"), "mesh");

            var camera = new GameObject("Cabin verification camera").AddComponent<Camera>();
            camera.transform.position = new Vector3(.7f, .14f, .08f);
            camera.transform.LookAt(new Vector3(.7f, 0, .2f));
            camera.targetTexture = new RenderTexture(320, 240, 24);
            camera.renderingPath = RenderingPath.Forward;
            var light = new GameObject("Cabin light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(55, -30, 0);
            var readback = new Texture2D(320, 240, TextureFormat.RGB24, false);
            Func<Color32[]> capture = () => {
                camera.Render();
                RenderTexture.active = camera.targetTexture;
                readback.ReadPixels(new Rect(0, 0, 320, 240), 0, 0);
                readback.Apply();
                RenderTexture.active = null;
                return readback.GetPixels32();
            };
            var wet = capture();
            File.WriteAllBytes(Path.Combine(root, "build/carried-water-cabin-fixture.png"), readback.EncodeToPNG());
            ((MeshRenderer)Read(Read(ground, "mesh"), "renderer")).enabled = false;
            var dry = capture();
            int different = 0;
            for (int i = 0; i < wet.Length; i++)
                if (Math.Abs(wet[i].r - dry[i].r) + Math.Abs(wet[i].g - dry[i].g) + Math.Abs(wet[i].b - dry[i].b) > 6) different++;
            Require(different > 4, "Puddle pass did not visibly affect the rendered floor");

            actor.transform.position = Vector3.down;
            Require(!(bool)Call(body, "Step", .033f, 1f, false, true, null, ground), "Submerged body did not stop rendering");
            actor.transform.position = new Vector3(1, 1.2f, 0);
            Call(body, "Step", .034f, 1f, false, false, null, ground);
            actor.transform.position = new Vector3(1, .5f, 0);
            Call(body, "Step", .034f, 1f, false, false, null, ground);
            int seaSpray = 0;
            foreach (object flight in (Array)Read(body, "flights"))
                if ((bool)Read(flight, "Secondary") && (float)Read(flight, "Volume") > 0) seaSpray++;
            Require(seaSpray > 0, "Fast crossing did not eject a waterline splash");

            Vector3 start = poolMesh.bounds.center;
            ((IDisposable)body).Dispose();
            floor.transform.position += Vector3.right * .2f;
            Call(ground, "Step", .1f, 30f, 60f, true, null);
            Require(poolMesh.bounds.center.x > start.x + .19f, "Pool detached from moving floor");
            for (int i = 0; i < 400; i++) Call(ground, "Step", .1f, 30f, 60f, true, null);
            Require((float)Read(patch, "Volume") == 0 && (float)Read(patch, "Stain") > 0, "Missing drying stain");
            Call(ground, "Step", 100f, 30f, 60f, true, null);
            Require((int)Prop(ground, "Count") == 0, "Expired tile did not release resources");
            ((IDisposable)ground).Dispose();
            Debug.Log("CARRIED_WATER_REWRITE_PASS volume=" + soaked + " deposited=" + deposited + " renderedPixels=" + different + " waterlineSpray=" + seaSpray);
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }
}
