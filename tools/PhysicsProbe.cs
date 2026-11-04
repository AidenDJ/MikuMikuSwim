using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

// Offline diagnostic: runs the production PMX reader, secondary-motion
// classifier and long-hair grouping against one model. Data-only containers;
// no game process, scene or asset is touched.
namespace MikuPlayerReplacer
{
    internal sealed class BoneData
    {
        public string Name; public int Parent; public Vector3 LocalPos;
        public int SecondaryMotion = -1;
        public Quaternion LocalRot; public bool InheritsRotation, IkControl, PhysicsDriven;
        public int InheritParent = -1; public float InheritRatio; public Vector3 Tail;
        public Vector3 GraphTail; public bool HasGraphTail;
    }
    internal sealed class MaterialData { public string Name, Texture; public int Cull; public Color Diffuse = Color.white; public float Alpha = 1f; }
    internal sealed class MeshData
    {
        public const int RoleBody = 0, RoleHead = 1;
        public string Name; public int Role; public Vector3[] Vertices, Normals;
        public Vector2[] Uvs; public BoneWeight[] Weights;
        public int[] SubMeshMaterials; public int[][] Indices;
    }
    internal sealed class ModelData
    {
        public bool PreserveYybHairLayout;
        public bool HasNativeHairPhysics;
        public readonly List<BoneData> Bones = new List<BoneData>();
        public readonly List<MaterialData> Materials = new List<MaterialData>();
        public readonly List<MeshData> Meshes = new List<MeshData>();
    }

    internal static class PhysicsProbe
    {
        private static string Kind(int k)
        {
            if (k == 0) return "-";
            var sb = new StringBuilder();
            if ((k & PmxConverter.MotionHair) != 0) sb.Append("hair");
            if ((k & PmxConverter.MotionLightHair) != 0) sb.Append("+light");
            if ((k & PmxConverter.MotionSkirt) != 0) sb.Append("skirt");
            if ((k & PmxConverter.MotionClothes) != 0) sb.Append("clothes");
            if ((k & PmxConverter.MotionAccessory) != 0) sb.Append("acc");
            return sb.ToString();
        }

        public static void Main(string[] args)
        {
            try { Run(args); }
            catch (Exception error)
            {
                for (Exception e = error; e != null; e = e.InnerException)
                    Console.WriteLine("PROBE FAILED: " + e.GetType().FullName + " / " + e.Message);
                Environment.ExitCode = 1;
            }
        }

        private static void Run(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            string path = args[0].StartsWith("@") ? File.ReadAllText(args[0].Substring(1)).Trim() : args[0];
            bool onlyPhysics = args.Length > 1 && args[1] == "--physics";
            bool dumpBones = Array.IndexOf(args, "--bones") > 0;
            PmxData src = PmxReader.Read(path);
            Console.WriteLine("MODEL " + Path.GetFileName(path));
            Console.WriteLine("physics available=" + src.PhysicsMetadataAvailable
                + " error=" + (src.PhysicsMetadataError ?? "-")
                + " bodies=" + src.RigidBodies.Count + " joints=" + src.Joints.Count);

            // Rigid-body / joint graph on bones.
            int n = src.Bones.Count;
            var bodyOf = new List<PmxRigidBody>[n];
            var jointsOf = new List<int>[n];
            for (int b = 0; b < src.RigidBodies.Count; b++)
            {
                PmxRigidBody body = src.RigidBodies[b];
                if (body.Bone < 0 || body.Bone >= n) continue;
                if (bodyOf[body.Bone] == null) bodyOf[body.Bone] = new List<PmxRigidBody>();
                bodyOf[body.Bone].Add(body);
            }
            for (int j = 0; j < src.Joints.Count; j++)
            {
                PmxJoint joint = src.Joints[j];
                int ba = BodyBone(src, joint.RigidA), bb = BodyBone(src, joint.RigidB);
                if (ba < 0 || bb < 0 || ba == bb) continue;
                if (jointsOf[ba] == null) jointsOf[ba] = new List<int>();
                if (jointsOf[bb] == null) jointsOf[bb] = new List<int>();
                jointsOf[ba].Add(bb); jointsOf[bb].Add(ba);
            }

            int[] kind = PmxConverter.ClassifySecondaryMotion(src);
            Console.WriteLine("BONES n=" + n);
            for (int i = 0; i < n; i++)
            {
                PmxBone bone = src.Bones[i];
                string bodyText = "-";
                if (bodyOf[i] != null)
                {
                    PmxRigidBody b = bodyOf[i][0];
                    bodyText = "mode" + b.Mode + (b.HasJoint ? "+j" : "")
                        + " shape" + b.Shape + " size=" + b.Size.ToString("F2")
                        + " pos=" + ToGame(b.Position).ToString("F2")
                        + " bonePos=" + ToGame(bone.Position).ToString("F2");
                }
                string jointText = "";
                if (jointsOf[i] != null)
                {
                    var sb = new StringBuilder(" joints=" + jointsOf[i].Count + " [");
                    for (int k = 0; k < jointsOf[i].Count && k < 4; k++)
                    {
                        if (k > 0) sb.Append(',');
                        int other = jointsOf[i][k];
                        sb.Append(other >= 0 && other < n ? src.Bones[other].Name : other.ToString());
                    }
                    sb.Append(']');
                    jointText = sb.ToString();
                }
                string tailText = " tail=" + ToGame(bone.Tail).magnitude.ToString("F3");
                bool light = (kind[i] & PmxConverter.MotionLightHair) != 0;
                Console.WriteLine(i + "\t" + bone.Parent + "\t" + bone.Name + "\t"
                    + Kind(kind[i]) + (light ? "" : "") + "\t" + bodyText + jointText + tailText);
            }

            int hairTotal = 0, hairNoBody = 0, hairStaticBody = 0;
            for (int i = 0; i < n; i++)
            {
                if ((kind[i] & PmxConverter.MotionHair) == 0) continue;
                hairTotal++;
                PmxRigidBody b = bodyOf[i] == null ? null : bodyOf[i][0];
                if (b == null) { hairNoBody++; }
                else if (b.Mode == 0) hairStaticBody++;
            }
            Console.WriteLine("HAIR total=" + hairTotal + " withoutBody=" + hairNoBody
                + " bodyMode0=" + hairStaticBody);

            ModelData model = PmxConverter.Convert(src, "probe");
            if (onlyPhysics) return;
            MeshData headMesh = null;
            for (int i = 0; i < model.Meshes.Count; i++)
                if (model.Meshes[i].Role == MeshData.RoleHead) { headMesh = model.Meshes[i]; break; }
            if (headMesh == null) { Console.WriteLine("HEAD MESH none"); return; }
            int headIndex = -1;
            for (int i = 0; i < model.Bones.Count; i++)
                if (model.Bones[i].Name == "head_rig") { headIndex = i; break; }
            Console.WriteLine("CONVERT meshes=" + model.Meshes.Count + " bones=" + model.Bones.Count
                + " headBone=" + headIndex + " nativeHairPhysics=" + model.HasNativeHairPhysics);
            if (dumpBones)
            {
                float[] bw = new float[model.Bones.Count];
                foreach (MeshData mesh in model.Meshes)
                {
                    for (int v = 0; v < mesh.Weights.Length; v++)
                    {
                        BoneWeight w = mesh.Weights[v];
                        AddWeight(bw, w.boneIndex0, w.weight0);
                        AddWeight(bw, w.boneIndex1, w.weight1);
                        AddWeight(bw, w.boneIndex2, w.weight2);
                        AddWeight(bw, w.boneIndex3, w.weight3);
                    }
                }
                for (int i = 0; i < model.Bones.Count; i++)
                {
                    BoneData b = model.Bones[i];
                    string parent = b.Parent >= 0 && b.Parent < model.Bones.Count
                        ? model.Bones[b.Parent].Name : "-";
                    Console.WriteLine("CB " + i + "	" + b.Parent + "	" + parent + "	" + b.Name
                        + "	kind=" + Kind(b.SecondaryMotion)
                        + "	inhibit=" + (b.InheritsRotation ? (b.InheritParent + "x" + b.InheritRatio.ToString("F2")) : "-")
                        + "	ik=" + (b.IkControl ? "y" : "-")
                        + (b.PhysicsDriven ? "	phys" : "")
                        + "	w=" + bw[i].ToString("F0"));
                }
            }
            ReportStrands(src, kind, model.HasNativeHairPhysics);

            // The plugin calls LongHairGeometry with the head mesh, a hair mask
            // (hair materials + >=65% hair-bone weight) and the head position.
            Vector3 headPos = Vector3.zero;
            if (headIndex >= 0)
            {
                Vector3 p = Vector3.zero;
                for (int i = 0; i < model.Bones.Count; i++)
                {
                    p += model.Bones[i].LocalPos;
                    if (i == headIndex) break;
                }
                headPos = p;
            }
            bool[] hair = LongHairGeometry.HairMask(model, headMesh,
                idx => LongHairGeometry.IsHairMaterialName(model.Materials[idx].Name));
            LongHairPlan plan = LongHairGeometry.Build(headMesh, hair, headPos);
            Console.WriteLine("LONGHAIR bundles=" + plan.Roots.Length + " vertices=" + plan.VertexCount);
            for (int i = 0; i < plan.Roots.Length; i++)
                Console.WriteLine("  bundle " + i + " root=" + plan.Roots[i].ToString("F3"));
            // Which native hair bones would the plan take over (and therefore drop
            // from the imported rig)?
            int[] touched = new int[model.Bones.Count];
            for (int v = 0; v < plan.VertexGroup.Length; v++)
            {
                if (plan.VertexGroup[v] < 0) continue;
                BoneWeight w = headMesh.Weights[v];
                Touch(touched, model, w.boneIndex0, w.weight0);
                Touch(touched, model, w.boneIndex1, w.weight1);
                Touch(touched, model, w.boneIndex2, w.weight2);
                Touch(touched, model, w.boneIndex3, w.weight3);
            }
            for (int i = 0; i < model.Bones.Count; i++)
                if (touched[i] > 0)
                    Console.WriteLine("  takeover " + model.Bones[i].Name + " verts=" + touched[i]);
        }

        // Mirrors BuildImportedHairRig: maximal same-kind child runs become one
        // strand, then AddImportedHairChain filters it. Reported before the game
        // ever runs so the hair that would not move is visible in the probe.
        private static void ReportStrands(PmxData src, int[] kind, bool nativeHair)
        {
            int n = src.Bones.Count;
            bool[] physicsDriven = new bool[n];
            for (int b = 0; b < src.RigidBodies.Count; b++)
            {
                PmxRigidBody body = src.RigidBodies[b];
                if (body.Mode != 0 && body.Bone >= 0 && body.Bone < n) physicsDriven[body.Bone] = true;
            }
            Vector3[] graphTails = new Vector3[n];
            bool[] hasGraphTail = PmxConverter.BuildGraphTails(src, graphTails);
            bool[] chain = new bool[n];
            for (int i = 0; i < n; i++)
                chain[i] = !src.Bones[i].Ik
                    && (kind[i] != 0 || (physicsDriven[i] && hasGraphTail[i])) && !nativeHair;
            if (nativeHair)
                for (int i = 0; i < n; i++)
                    chain[i] = !src.Bones[i].Ik
                        && (kind[i] != 0 || (physicsDriven[i] && hasGraphTail[i]));
            var children = new List<int>[n];
            for (int i = 0; i < n; i++)
            {
                if (!chain[i]) continue;
                int p = src.Bones[i].Parent;
                if (p >= 0 && p < n && chain[p]
                    && (kind[p] & ~PmxConverter.MotionLightHair) == (kind[i] & ~PmxConverter.MotionLightHair))
                {
                    if (children[p] == null) children[p] = new List<int>();
                    children[p].Add(i);
                }
            }
            int Count(List<int> kids)
            {
                int c = 0;
                if (kids != null) foreach (int k in kids) if (chain[k]) c++;
                return c;
            }
            Vector3 Head = Vector3.zero;
            for (int i = 0; i < n; i++)
                if (src.Bones[i].Name == "頭" || src.Bones[i].Name == "头")
                    Head = ToGame(src.Bones[i].Position);
            int made = 0;
            for (int i = 0; i < n; i++)
            {
                if (!chain[i]) continue;
                int parent = src.Bones[i].Parent;
                if (parent >= 0 && parent < n && chain[parent]
                    && (kind[parent] & ~PmxConverter.MotionLightHair) == (kind[i] & ~PmxConverter.MotionLightHair)
                    && Count(children[parent]) < 2) continue;
                var strand = new List<int>();
                int cur = i;
                while (cur >= 0)
                {
                    strand.Add(cur);
                    List<int> kids = children[cur];
                    if (Count(kids) != 1) break;
                    int next = -1;
                    foreach (int k in kids) if (chain[k]) { next = k; break; }
                    cur = next;
                }
                // Coincident tip removal, as AddImportedHairChain does.
                for (int k = strand.Count - 1; k > 0; k--)
                    if ((ToGame(src.Bones[strand[k]].Position) - ToGame(src.Bones[strand[k - 1]].Position)).sqrMagnitude < 0.000004f)
                        strand.RemoveAt(k);
                float total = 0f, reach = 0f;
                for (int k = 0; k < strand.Count; k++)
                {
                    if (k > 0) total += Vector3.Distance(ToGame(src.Bones[strand[k - 1]].Position), ToGame(src.Bones[strand[k]].Position));
                    reach = Mathf.Max(reach, Vector3.Distance(ToGame(src.Bones[strand[k]].Position), Head));
                }
                if (strand.Count >= 2)
                {
                    int k0 = kind[strand[0]];
                    bool hair = (k0 & PmxConverter.MotionHair) != 0;
                    bool light = (k0 & PmxConverter.MotionLightHair) != 0;
                    bool skirt = (k0 & PmxConverter.MotionSkirt) != 0;
                    float minTotal = hair ? (light ? 0.03f : 0.12f) : 0.02f;
                    bool driven = false;
                    foreach (int b in strand) if (physicsDriven[b]) { driven = true; break; }
                    bool pass = driven || (total >= minTotal && (!(hair && !light) || total >= 0.30f));
                    bool hugs = !driven && hair && !light && reach <= 0.24f;
                    if (hugs) pass = false;
                    Console.WriteLine("STRAND " + src.Bones[strand[0]].Name + " segs=" + strand.Count
                        + " kind=" + Kind(k0) + " total=" + total.ToString("F3")
                        + " reach=" + reach.ToString("F3") + (driven ? " physics" : "") + " -> " + (pass ? "SIMULATED" : "REJECTED"));
                    if (pass) made++;
                }
                else if (physicsDriven[strand[0]])
                {
                    // One MMD body per panel: the segment comes from the joint
                    // graph (lattice rigs) or the PMX tail (hand-made panels), so
                    // the strand is valid when that direction has length.
                    int b0 = strand[0];
                    Vector3 offset = hasGraphTail[b0] ? graphTails[b0] : src.Bones[b0].Tail;
                    float tailLen = ToGame(offset).magnitude;
                    bool pass = tailLen >= 0.002f;
                    Console.WriteLine("STRAND " + src.Bones[b0].Name + " segs=1"
                        + " kind=" + Kind(kind[b0]) + " tail=" + tailLen.ToString("F3")
                        + (hasGraphTail[b0] ? " graph" : "") + " physics -> "
                        + (pass ? "SIMULATED" : "REJECTED (flat)"));
                    if (pass) made++;
                }
                else
                {
                    Console.WriteLine("STRAND " + src.Bones[strand[0]].Name + " segs=" + strand.Count
                        + " kind=" + Kind(kind[strand[0]]) + " -> REJECTED (short)");
                }
            }
            Console.WriteLine("STRANDS simulated=" + made);
        }

        private static void AddWeight(float[] totals, int index, float weight)
        {
            if (index >= 0 && index < totals.Length && weight > 0f) totals[index] += weight;
        }

        private static Vector3 ToGame(Vector3 p)
        {
            return new Vector3(-p.x * PmxConverter.UnitScale, p.y * PmxConverter.UnitScale, -p.z * PmxConverter.UnitScale);
        }

        private static void Touch(int[] touched, ModelData model, int index, float weight)
        {
            if (weight <= 0.0001f || index < 0 || index >= model.Bones.Count) return;
            if (!PmxConverter.IsSecondaryHair(model.Bones[index])) return;
            touched[index]++;
        }

        private static int BodyBone(PmxData src, int rigidIndex)
        {
            if (rigidIndex < 0 || rigidIndex >= src.RigidBodies.Count) return -1;
            return src.RigidBodies[rigidIndex].Bone;
        }
    }
}
