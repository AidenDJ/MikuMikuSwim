using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MikuPlayerReplacer
{
    // Shared draw buffer for convex liquid surfaces. Dimensions are radii in metres.
    internal sealed class RunoffMesh : IDisposable
    {
        static Material glass, coating;
        static int clients;
        internal static Material Glass => coating;
        readonly GameObject obj;
        readonly Mesh mesh;
        readonly MeshRenderer renderer;
        readonly List<Vector3> points, normals;
        readonly List<Color32> colors;
        readonly List<int> indices;
        int usedIndices;
        const int Sides = 8, Rings = 5;
        static readonly Vector3[] shape = UnitShape();

        static Vector3[] UnitShape()
        {
            var unit = new Vector3[Sides * Rings];
            for (int r = 0; r < Rings; r++)
            for (int i = 0; i < Sides; i++)
            {
                float a = i * MmsMath.PI * 2 / Sides, b = r * MmsMath.PI / (Rings-1);
                unit[r * Sides+i] = new Vector3(Mathf.Cos(a)*Mathf.Sin(b), Mathf.Cos(b), Mathf.Sin(a)*Mathf.Sin(b));
            }
            return unit;
        }

        public RunoffMesh(string name, int capacity, int layer)
        {
            AcquireGlass();
            obj = new GameObject(name) { layer = layer, hideFlags = HideFlags.DontSave };
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = glass;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.enabled = false;
            points = new List<Vector3>(capacity * shape.Length);
            normals = new List<Vector3>(points.Capacity);
            colors = new List<Color32>(points.Capacity);
            indices = new List<int>(capacity * Sides * (Rings-1) * 6);
        }

        internal static Material AcquireGlass()
        {
            if (!glass)
            {
                using (var stream = typeof(RunoffMesh).Assembly.GetManifestResourceStream("MMS.Runoff"))
                {
                    var bundle = AssetBundle.LoadFromStream(stream);
                    if (!bundle) throw new InvalidOperationException("Missing runoff shader bundle");
                    try { glass = new Material(bundle.LoadAsset<Shader>("Assets/RunoffGlass.shader")); }
                    finally { bundle.Unload(false); }
                    coating=new Material(glass){renderQueue=3015};
                }
            }
            clients++;
            return glass;
        }

        public void Begin() { points.Clear(); normals.Clear(); colors.Clear(); usedIndices = 0; }
        public void Add(Vector3 centre, Quaternion rotation, Vector3 radius, float opacity)
        {
            int start = points.Count;
            Color32 color = new Color(Mathf.Clamp01(radius.y*100), 0, 0, Mathf.Clamp01(opacity));
            foreach (var p in shape)
            {
                points.Add(centre + rotation * Vector3.Scale(p,radius));
                normals.Add(rotation * new Vector3(p.x/radius.x,p.y/radius.y,p.z/radius.z).normalized);
                colors.Add(color);
            }
            // Each batch contains one topology. Keep the largest index buffer and
            // submit the prefix for this frame, including after shrinking to zero.
            usedIndices += Sides * (Rings - 1) * 6;
            if (usedIndices <= indices.Count) return;
            for (int r=0; r<Rings-1; r++)
            for (int i=0; i<Sides; i++)
            {
                int a=start+r*Sides+i, b=start+r*Sides+(i+1)%Sides;
                indices.Add(a); indices.Add(b); indices.Add(a+Sides);
                indices.Add(b); indices.Add(b+Sides); indices.Add(a+Sides);
            }
        }
        internal sealed class PoolOutline
        {
            public const int Sides = 12;
            public readonly Vector3[] Edge = new Vector3[Sides], Direction = new Vector3[Sides];
            public PoolOutline(float aspect, float phase)
            {
                for (int i = 0; i < Sides; i++)
                {
                    float angle = 2 * MmsMath.PI * i / Sides;
                    var radial = new Vector3(Mathf.Cos(angle) / aspect, 0, Mathf.Sin(angle) * aspect);
                    float rim = 1 + .10f * Mathf.Sin(3 * angle + phase) + .065f * Mathf.Cos(5 * angle - phase);
                    Edge[i] = radial * rim;
                    Direction[i] = radial.normalized;
                }
            }
        }

        public void AddPool(Vector3 centre, Quaternion frame, float radius, PoolOutline outline, float depth, float stain)
        {
            const int sides = PoolOutline.Sides;
            int first = points.Count;
            usedIndices += sides * 9;
            bool extendIndices = usedIndices > indices.Count;
            float wet = Mathf.Clamp01(depth / .00028f);
            float height = Mathf.Min(radius * .16f, depth * 1.7f);
            Vector3 up = frame * Vector3.up;
            float opacity = stain * Mathf.Lerp(.30f,.94f,wet);
            Color32 core = new Color(Mathf.Clamp01(depth*170),0,0,opacity);
            Color32 edge = new Color(Mathf.Clamp01(depth*170),0,0,opacity*.36f);
            points.Add(centre + up*height); normals.Add(up); colors.Add(core);
            for(int i=0;i<sides;i++){
                Vector3 offset=frame*(outline.Edge[i]*radius);
                Vector3 direction=frame*outline.Direction[i];
                points.Add(centre+offset*.82f+up*(height*.3276f));
                normals.Add((up+direction*(.04f*wet)).normalized); colors.Add(core);
                points.Add(centre+offset);
                normals.Add((up+direction*(.55f*wet)).normalized); colors.Add(edge);
                if(!extendIndices)continue;
                int a=first+1+2*i,b=first+1+2*((i+1)%sides);
                indices.Add(first);indices.Add(b);indices.Add(a);
                indices.Add(a);indices.Add(b+1);indices.Add(a+1);
                indices.Add(a);indices.Add(b);indices.Add(b+1);
            }
        }

        public bool End()
        {
            renderer.enabled = points.Count > 0;
            if (!renderer.enabled) return false;
            if (points.Count > 65535 && mesh.indexFormat != IndexFormat.UInt32) mesh.indexFormat = IndexFormat.UInt32;
            mesh.Clear();
            mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0, usedIndices, 0, true);
            return true;
        }
        public void Dispose()
        {
            UnityEngine.Object.Destroy(obj); UnityEngine.Object.Destroy(mesh);
            ReleaseGlass();
        }
        internal static void ReleaseGlass()
        {
            if (--clients == 0) { var shader=glass.shader; UnityEngine.Object.Destroy(coating); UnityEngine.Object.Destroy(glass); UnityEngine.Object.Destroy(shader); glass=null; }
        }
    }
}
