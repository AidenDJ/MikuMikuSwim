using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace MikuPlayerReplacer
{
    /// <summary>
    /// Minimal reader for VRM 0.x models (.vrm = glTF 2.0 binary container).
    ///
    /// MMS' whole import pipeline is built on PmxData: a flat vertex buffer, one
    /// bone list with a parent index, materials with a texture path, and the
    /// secondary-motion heuristics that later decide hair / skirt / accessory
    /// chains. Rather than teach every downstream stage a second format, a VRM is
    /// converted into the same PmxData here:
    ///
    ///  - bones: every glTF node, with the VRM humanoid roles renamed to the same
    ///    internal names the PMX importer produces (hips, spine_1, chest, head_rig,
    ///    shoulder_L, hand_L, thigh_R ...), so the retarget map just works;
    ///  - vertices: positions / normals / UVs / JOINTS_0 / WEIGHTS_0 / indices from
    ///    the skinned primitives;
    ///  - textures: images embedded in the GLB are written next to the model (in
    ///    "_vrm_textures") and referenced by relative path, which is what the
    ///    existing texture indexer expects;
    ///  - axes: glTF is right-handed Y-up with the model facing -Z; the whole model
    ///    is rotated 180 degrees around Y into Unity's left-handed Y-up +Z space,
    ///    which keeps triangle winding and lets quaternions convert as
    ///    (x, y, z, w) -> (-x, y, -z, w).
    ///
    /// Only what a player model needs is read: no animation, no morph targets, no
    /// MToon parameters beyond base colour (the game shader is used anyway).
    /// </summary>
    internal static class VrmReader
    {
        private const uint GlbMagic = 0x46546C67u;
        private const uint ChunkJson = 0x4E4F534Au;
        private const uint ChunkBin = 0x004E4942u;

        internal static bool LooksLikeVrm(string path)
        {
            return path != null
                && path.EndsWith(".vrm", StringComparison.OrdinalIgnoreCase);
        }

        internal static PmxData Read(string path, float yawDegrees, bool mirrorSides)
        {
            byte[] file = File.ReadAllBytes(path);
            if (file.Length < 20 || BitConverter.ToUInt32(file, 0) != GlbMagic)
            {
                throw new InvalidDataException("Not a GLB/VRM file: " + path);
            }
            if (BitConverter.ToUInt32(file, 4) != 2u)
            {
                throw new InvalidDataException("Unsupported GLB version: " + BitConverter.ToUInt32(file, 4));
            }

            int jsonLength = BitConverter.ToInt32(file, 12);
            uint jsonType = BitConverter.ToUInt32(file, 16);
            if (jsonType != ChunkJson || jsonLength <= 0 || 20 + jsonLength > file.Length)
            {
                throw new InvalidDataException("Bad GLB JSON chunk");
            }
            string json = Encoding.UTF8.GetString(file, 20, jsonLength);

            int binOffset = 20 + jsonLength;
            int binLength = 0;
            if (binOffset + 8 <= file.Length && BitConverter.ToUInt32(file, binOffset + 4) == ChunkBin)
            {
                binLength = BitConverter.ToInt32(file, binOffset);
                binOffset += 8;
            }

            object root = Json.Parse(json);
            Dictionary<string, object> gltf = root as Dictionary<string, object>;
            if (gltf == null)
            {
                throw new InvalidDataException("Bad GLB JSON root");
            }

            Gltf g = new Gltf(gltf, file, binOffset, binLength);

            // The VRM extension carries the humanoid map. If it is missing this is
            // a plain glTF; the node names are then used as-is and the retarget
            // finds whatever it recognises.
            Dictionary<int, string> roleByNode = ReadHumanoid(g, mirrorSides, yawDegrees);

            PmxData data = new PmxData();
            data.AlreadyUnitySpace = true;
            data.Name = g.SceneName();
            data.Comment = "VRM imported by MMS";

            Vector3[] worldPos;
            Quaternion[] worldRot;
            float[] worldScale;
            BuildBones(g, roleByNode, data, out worldPos, out worldRot, out worldScale);
            ReadSprings(g, roleByNode, data, worldScale);
            BuildMeshes(g, path, data, worldPos, worldRot, worldScale);
            RotateModel(data, yawDegrees);

            // VRM is authored in metres, PMX in MMD units (1 unit = 8 cm) and the
            // converter multiplies by PmxConverter.UnitScale. Rescale here so the
            // imported rig is already the right size; MeasureScaleFit only corrects
            // 0.85x..1.5x and would leave a metre-based rig 12.5x too small.
            float toPmx = 1f; // AlreadyUnitySpace: data is already in metres.
            for (int i = 0; i < data.Positions.Length; i++)
            {
                data.Positions[i] = data.Positions[i] * toPmx;
            }
            for (int i = 0; i < data.Bones.Count; i++)
            {
                data.Bones[i].Position = data.Bones[i].Position * toPmx;
            }
            if (data.BoneWorldPos != null)
            {
                for (int i = 0; i < data.BoneWorldPos.Length; i++)
                {
                    data.BoneWorldPos[i] = data.BoneWorldPos[i] * toPmx;
                }
            }
            return data;
        }

        // ------------------------------------------------------------------
        // humanoid
        // ------------------------------------------------------------------

        private static float SpringFloat(Dictionary<string,object> obj,string key,float fallback)
        { object value; return obj!=null&&obj.TryGetValue(key,out value)&&value is double?(float)(double)value:fallback; }
        private static Vector3 SpringVector(Dictionary<string,object> obj)
        { return new Vector3(SpringFloat(obj,"x",0),SpringFloat(obj,"y",0),SpringFloat(obj,"z",0)); }
        private static void ReadSprings(Gltf g,Dictionary<int,string> humanoid,PmxData data,float[] worldScale)
        {
            var vrm=g.Extension("VRM");
            var secondary=Gltf.Obj(vrm,"secondaryAnimation");
            if(secondary==null)return;
            data.VrmSpringDefined=true;
            object value;
            var groups=secondary.TryGetValue("boneGroups",out value)?value as List<object>:null;
            var colliderGroups=secondary.TryGetValue("colliderGroups",out value)?value as List<object>:null;
            if(groups==null)return;
            foreach(object item in groups)
            {
                var group=item as Dictionary<string,object>;if(group==null)continue;
                var setting=new NativeSpring { Drag=Mathf.Clamp01(SpringFloat(group,"dragForce",.4f)),
                    Stiffness=Math.Max(0,SpringFloat(group,"stiffiness",1)),Gravity=Math.Max(0,SpringFloat(group,"gravityPower",0)),
                    Radius=Math.Max(0,SpringFloat(group,"hitRadius",0)),GravityDirection=ToUnity(SpringVector(Gltf.Obj(group,"gravityDir"))) };
                var references=group.TryGetValue("colliderGroups",out value)?value as List<object>:null;
                if(references!=null && colliderGroups!=null)foreach(object reference in references)
                {
                    int index=(int)(double)reference;if(index<0||index>=colliderGroups.Count)continue;
                    var cg=colliderGroups[index] as Dictionary<string,object>;int node=Gltf.Int(cg,"node",-1);
                    if(node<0||node>=data.Bones.Count)continue;
                    var colliders=cg.TryGetValue("colliders",out value)?value as List<object>:null;if(colliders==null)continue;
                    foreach(object collider in colliders)
                    {
                        var c=collider as Dictionary<string,object>;if(c==null)continue;
                        setting.Colliders.Add(new NativeSpringCollider { BoneName=data.Bones[node].Name,
                            Offset=ToUnity(SpringVector(Gltf.Obj(c,"offset")))*worldScale[node],
                            Radius=Math.Max(0,SpringFloat(c,"radius",0))*Math.Abs(worldScale[node]) });
                    }
                }
                var roots=group.TryGetValue("bones",out value)?value as List<object>:null;if(roots==null)continue;
                foreach(object root in roots)
                {
                    var pending=new Stack<int>();var seen=new HashSet<int>();pending.Push((int)(double)root);
                    while(pending.Count>0)
                    {
                        int node=pending.Pop();if(node<0||node>=data.Bones.Count||!seen.Add(node)||humanoid.ContainsKey(node))continue;
                        data.Springs[node]=setting;
                        foreach(int child in g.NodeChildren(node))pending.Push(child);
                    }
                }
            }
        }
        private static Dictionary<int, string> ReadHumanoid(Gltf g, bool mirrorSides, float yawDegrees)
        {
            Dictionary<int, string> map = new Dictionary<int, string>();
            Dictionary<string, object> vrm = g.Extension("VRM");
            if (vrm == null)
            {
                return map;
            }

            Dictionary<string, object> humanoid = Gltf.Obj(vrm, "humanoid");
            object bonesObject;
            if (humanoid == null || !humanoid.TryGetValue("humanBones", out bonesObject))
            {
                return map;
            }

            // VRM 0.x stores humanBones as an array of { bone, node }.
            List<object> list = bonesObject as List<object>;
            if (list == null)
            {
                return map;
            }

            for (int i = 0; i < list.Count; i++)
            {
                Dictionary<string, object> entry = list[i] as Dictionary<string, object>;
                if (entry == null)
                {
                    continue;
                }
                string bone = Gltf.Str(entry, "bone");
                int node = Gltf.Int(entry, "node", -1);
                string name;
                if (bone == null || node < 0 || !HumanoidNames.TryGetValue(bone, out name))
                {
                    continue;
                }
                map[node] = mirrorSides ? MirrorSide(name) : name;
            }
            return map;
        }

        /// <summary>VRM 0.x models are authored facing -Z, so the 180 degree turn
        /// into Unity space also moves their left/right sides. The humanoid labels
        /// in the file go with the -Z facing, so they are mirrored here to keep the
        /// game's left arm driving the model's left arm.</summary>
        private static string MirrorSide(string name)
        {
            if (name == "toe_L_rig") return "toe_R";
            if (name == "toe_R") return "toe_L_rig";
            if (name.StartsWith("hand_L_", StringComparison.Ordinal))
            {
                return "hand_R_" + name.Substring("hand_L_".Length);
            }
            if (name.StartsWith("hand_R_", StringComparison.Ordinal))
            {
                string rest = name.Substring("hand_R_".Length);
                if (rest.EndsWith("_tip_rig", StringComparison.Ordinal))
                {
                    rest = rest.Substring(0, rest.Length - "_rig".Length);
                }
                return "hand_L_" + rest;
            }
            if (name.EndsWith("_L", StringComparison.Ordinal))
            {
                return name.Substring(0, name.Length - 2) + "_R";
            }
            if (name.EndsWith("_R", StringComparison.Ordinal))
            {
                return name.Substring(0, name.Length - 2) + "_L";
            }
            return name;
        }

        /// <summary>VRM humanoid role -> the internal bone names the PMX importer emits.</summary>
        internal static readonly Dictionary<string, string> HumanoidNames =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "hips", "hips" },
                { "spine", "spine_1" },
                { "chest", "chest" },
                { "upperChest", "chest" },
                { "neck", "neck" },
                { "head", "head_rig" },

                { "leftShoulder", "clav_L" },
                { "leftUpperArm", "shoulder_L" },
                { "leftLowerArm", "elbow_L" },
                { "leftHand", "hand_L" },
                { "rightShoulder", "clav_R" },
                { "rightUpperArm", "shoulder_R" },
                { "rightLowerArm", "elbow_R" },
                { "rightHand", "hand_R" },

                { "leftUpperLeg", "thigh_L" },
                { "leftLowerLeg", "calf_L" },
                { "leftFoot", "ankle_L" },
                { "leftToes", "toe_L_rig" },
                { "rightUpperLeg", "thigh_R" },
                { "rightLowerLeg", "calf_R" },
                { "rightFoot", "ankle_R" },
                { "rightToes", "toe_R" },

                { "leftThumbProximal", "hand_L_thumb_base" },
                { "leftThumbIntermediate", "hand_L_thumb_mid" },
                { "leftThumbDistal", "hand_L_thumb_tip" },
                { "leftIndexProximal", "hand_L_point_base" },
                { "leftIndexIntermediate", "hand_L_point_mid" },
                { "leftIndexDistal", "hand_L_point_tip" },
                { "leftMiddleProximal", "hand_L_midl_base" },
                { "leftMiddleIntermediate", "hand_L_midl_mid" },
                { "leftMiddleDistal", "hand_L_midl_tip" },
                { "leftRingProximal", "hand_L_ring_base" },
                { "leftRingIntermediate", "hand_L_ring_mid" },
                { "leftRingDistal", "hand_L_ring_tip" },
                { "leftLittleProximal", "hand_L_pinky_base" },
                { "leftLittleIntermediate", "hand_L_pinky_mid" },
                { "leftLittleDistal", "hand_L_pinky_tip" },

                { "rightThumbProximal", "hand_R_thumb_base" },
                { "rightThumbIntermediate", "hand_R_thumb_mid" },
                { "rightThumbDistal", "hand_R_thumb_tip_rig" },
                { "rightIndexProximal", "hand_R_point_base" },
                { "rightIndexIntermediate", "hand_R_point_mid" },
                { "rightIndexDistal", "hand_R_point_tip_rig" },
                { "rightMiddleProximal", "hand_R_midl_base" },
                { "rightMiddleIntermediate", "hand_R_midl_mid" },
                { "rightMiddleDistal", "hand_R_midl_tip_rig" },
                { "rightRingProximal", "hand_R_ring_base" },
                { "rightRingIntermediate", "hand_R_ring_mid" },
                { "rightRingDistal", "hand_R_ring_tip_rig" },
                { "rightLittleProximal", "hand_R_pinky_base" },
                { "rightLittleIntermediate", "hand_R_pinky_mid" },
                { "rightLittleDistal", "hand_R_pinky_tip_rig" },
            };

        // ------------------------------------------------------------------
        // axes
        // ------------------------------------------------------------------

        /// <summary>glTF (right-handed, -Z forward) to Unity (left-handed, +Z forward):
        /// a 180 degree rotation around Y. Winding is preserved.</summary>
        private static Vector3 ToUnity(Vector3 v)
        {
            return new Vector3(-v.x, v.y, -v.z);
        }

        private static Quaternion ToUnity(Quaternion q)
        {
            return new Quaternion(-q.x, q.y, -q.z, q.w);
        }

        /// <summary>Quaternion multiply without Unity's operators, so the reader
        /// also runs in an offline probe outside the player.</summary>
        private static Quaternion Mul(Quaternion a, Quaternion b)
        {
            return new Quaternion(
                a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
                a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
                a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
                a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);
        }

        /// <summary>Rotate a vector by a unit quaternion, managed only.</summary>
        private static Vector3 Rot(Quaternion q, Vector3 v)
        {
            float x2 = q.x + q.x, y2 = q.y + q.y, z2 = q.z + q.z;
            float xx = q.x * x2, xy = q.x * y2, xz = q.x * z2;
            float yy = q.y * y2, yz = q.y * z2, zz = q.z * z2;
            float wx = q.w * x2, wy = q.w * y2, wz = q.w * z2;
            return new Vector3(
                (1f - (yy + zz)) * v.x + (xy - wz) * v.y + (xz + wy) * v.z,
                (xy + wz) * v.x + (1f - (xx + zz)) * v.y + (yz - wx) * v.z,
                (xz - wy) * v.x + (yz + wx) * v.y + (1f - (xx + yy)) * v.z);
        }
        /// <summary>Unit-quaternion inverse without the Unity internal call, so the
        /// reader also runs in an offline probe outside the player.</summary>
        private static Quaternion Inv(Quaternion q)
        {
            float n = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
            if (n < 1e-8f)
            {
                return Quaternion.identity;
            }
            float k = 1f / n;
            return new Quaternion(-q.x * k, -q.y * k, -q.z * k, q.w * k);
        }

        // ------------------------------------------------------------------
        // bones
        // ------------------------------------------------------------------

        /// <summary>Rotates the finished model about Y. Doing it here, rigidly, on the
        /// positions and bind rotations is what actually turns the model on screen:
        /// the retarget rewrites bone world rotations every frame, so a container-only
        /// yaw is overwritten.</summary>
        private static void RotateModel(PmxData data, float yawDegrees)
        {
            if (Mathf.Abs(yawDegrees) < 0.01f)
            {
                return;
            }
            float half = yawDegrees * MmsMath.Deg2Rad * 0.5f;
            Quaternion r = new Quaternion(0f, Mathf.Sin(half), 0f, Mathf.Cos(half));
            Quaternion inv = Inv(r);
            // Bind rotations are conjugated below, so their local collider
            // vectors must use that same basis. Shared group settings rotate once.
            var springs = new HashSet<NativeSpring>(data.Springs.Values);
            foreach (NativeSpring spring in springs)
            {
                spring.GravityDirection = Rot(r, spring.GravityDirection);
                foreach (NativeSpringCollider collider in spring.Colliders)
                    collider.Offset = Rot(r, collider.Offset);
            }
            for (int i = 0; i < data.Positions.Length; i++)
            {
                data.Positions[i] = Rot(r, data.Positions[i]);
            }
            for (int i = 0; i < data.Normals.Length; i++)
            {
                data.Normals[i] = Rot(r, data.Normals[i]);
            }
            for (int i = 0; i < data.Bones.Count; i++)
            {
                data.Bones[i].Position = Rot(r, data.Bones[i].Position);
                if (data.BoneWorldPos != null && i < data.BoneWorldPos.Length)
                {
                    data.BoneWorldPos[i] = Rot(r, data.BoneWorldPos[i]);
                }
                if (data.BoneWorldRot != null && i < data.BoneWorldRot.Length)
                {
                    data.BoneWorldRot[i] = Mul(Mul(r, data.BoneWorldRot[i]), inv);
                }
            }
        }

        private static void BuildBones(Gltf g, Dictionary<int, string> roleByNode, PmxData data,
            out Vector3[] outPos, out Quaternion[] outRot, out float[] outScale)
        {
            int count = g.NodeCount;
            int[] parent = new int[count];
            for (int i = 0; i < count; i++)
            {
                parent[i] = -1;
            }
            for (int i = 0; i < count; i++)
            {
                List<int> children = g.NodeChildren(i);
                for (int k = 0; k < children.Count; k++)
                {
                    parent[children[k]] = i;
                }
            }

            Vector3[] worldPos = new Vector3[count];
            Quaternion[] worldRot = new Quaternion[count];
            float[] worldScale = new float[count];
            bool[] has = new bool[count];

            // Resolve parents first (nodes are usually written parent-before-child,
            // but a model is allowed to order them any way).
            for (int pass = 0; pass < 8; pass++)
            {
                bool progressed = false;
                for (int i = 0; i < count; i++)
                {
                    if (has[i])
                    {
                        continue;
                    }
                    int p = parent[i];
                    if (p >= 0 && !has[p])
                    {
                        continue;
                    }

                    Vector3 localPos = g.NodeTranslation(i);
                    Quaternion localRot = g.NodeRotation(i);
                    Vector3 ls = g.NodeScale(i);
                    float localScale = (ls.x + ls.y + ls.z) / 3f;
                    if (p >= 0)
                    {
                        worldPos[i] = worldPos[p] + Rot(worldRot[p], localPos * worldScale[p]);
                        worldRot[i] = Mul(worldRot[p], localRot);
                        worldScale[i] = worldScale[p] * localScale;
                    }
                    else
                    {
                        worldPos[i] = localPos;
                        worldRot[i] = localRot;
                        worldScale[i] = localScale;
                    }
                    has[i] = true;
                    progressed = true;
                }
                if (!progressed)
                {
                    break;
                }
            }

            data.BoneWorldPos = worldPos;
            data.BoneWorldRot = worldRot;
            data.BoneLocalPos = new Vector3[count];
            outPos = worldPos;
            outRot = worldRot;
            outScale = worldScale;

            HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                if (!has[i])
                {
                    worldPos[i] = Vector3.zero;
                    worldRot[i] = Quaternion.identity;
                    worldScale[i] = 1f;
                }

                int p = parent[i];
                PmxBone bone = new PmxBone();
                string name;
                if (!roleByNode.TryGetValue(i, out name))
                {
                    name = g.NodeName(i);
                    if (string.IsNullOrEmpty(name))
                    {
                        name = "vrm_node_" + i;
                    }
                }
                if (!used.Add(name))
                {
                    name = name + "_" + i;
                    used.Add(name);
                }
                bone.Name = name;
                bone.EnglishName = name;
                bone.Parent = p;
                bone.Position = worldPos[i];
                data.Bones.Add(bone);

                if (p >= 0)
                {
                    data.BoneLocalPos[i] = Rot(Inv(worldRot[p]), worldPos[i] - worldPos[p]);
                }
                else
                {
                    data.BoneLocalPos[i] = worldPos[i];
                }
            }
        }

        // ------------------------------------------------------------------
        // meshes, materials, textures
        // ------------------------------------------------------------------

        private sealed class Primitive
        {
            public int Position = -1;
            public int Normal = -1;
            public int Uv = -1;
            public int Joints = -1;
            public int Weights = -1;
            public int Indices = -1;
            public int Material = -1;
        }

        /// <summary>Hair cards are drawn from both sides in every anime pipeline; when
        /// the file does not say so the back faces render as dark holes.</summary>
        private static bool IsHairMaterialName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }
            string lower = name.ToLowerInvariant();
            return lower.Contains("hair") || lower.Contains("\u9aea") || lower.Contains("\u53d1");
        }
        private static void BuildMeshes(Gltf g, string modelPath, PmxData data,
            Vector3[] worldPos, Quaternion[] worldRot, float[] worldScale)
        {
            List<Vector3> positions = new List<Vector3>(1 << 16);
            List<Vector3> normals = new List<Vector3>(1 << 16);
            List<Vector2> uvs = new List<Vector2>(1 << 16);
            List<int[]> boneIndex = new List<int[]>(1 << 16);
            List<float[]> boneWeight = new List<float[]>(1 << 16);
            List<int> indices = new List<int>(1 << 17);
            List<TextureRef> textures = new List<TextureRef>();

            string textureFolder = Path.Combine(Path.GetDirectoryName(modelPath) ?? "", "_vrm_textures");
            bool textureFolderReady = false;

            int nodeCount = g.NodeCount;
            for (int node = 0; node < nodeCount; node++)
            {
                int meshIndex = g.NodeMesh(node);
                if (meshIndex < 0)
                {
                    continue;
                }

                int skinIndex = g.NodeSkin(node);
                int[] jointNodes = g.SkinJoints(skinIndex);
                Vector3 nodePos = worldPos[node];
                Quaternion nodeRot = worldRot[node];
                float nodeScale = worldScale[node];

                int primitiveCount = g.MeshPrimitiveCount(meshIndex);
                for (int p = 0; p < primitiveCount; p++)
                {
                    Primitive prim = g.Primitive(meshIndex, p);
                    // MToon draws an inverted-hull outline pass with its own material
                    // ("Hair OutlineMask" etc.). Importing it as a normal surface puts
                    // a dark shell over the hair, which reads as dark patches.
                    if (g.MaterialIsOutline(prim.Material))
                    {
                        continue;
                    }
                    if (prim.Position < 0)
                    {
                        continue;
                    }

                    int vertexCount = g.AccessorCount(prim.Position);
                    int firstVertex = positions.Count;

                    float[] pos = g.ReadFloats(prim.Position, 3);
                    float[] nrm = prim.Normal >= 0 ? g.ReadFloats(prim.Normal, 3) : null;
                    float[] uv = prim.Uv >= 0 ? g.ReadFloats(prim.Uv, 2) : null;
                    int[] jnt = prim.Joints >= 0 ? g.ReadInts(prim.Joints, 4) : null;
                    float[] wgt = prim.Weights >= 0 ? g.ReadFloats(prim.Weights, 4) : null;

                    for (int v = 0; v < vertexCount; v++)
                    {
                        Vector3 pv = new Vector3(pos[v * 3], pos[v * 3 + 1], pos[v * 3 + 2]);
                        positions.Add(nodePos + Rot(nodeRot, pv * nodeScale));

                        if (nrm != null)
                        {
                            Vector3 nv = new Vector3(nrm[v * 3], nrm[v * 3 + 1], nrm[v * 3 + 2]);
                            normals.Add(Rot(nodeRot, nv));
                        }
                        else
                        {
                            normals.Add(Vector3.up);
                        }

                        uvs.Add(uv != null
                            ? new Vector2(uv[v * 2], uv[v * 2 + 1])
                            : Vector2.zero);

                        int[] bones = new int[4];
                        float[] weights = new float[4];
                        if (jnt != null && wgt != null)
                        {
                            float sum = 0f;
                            for (int k = 0; k < 4; k++)
                            {
                                int local = jnt[v * 4 + k];
                                float w = wgt[v * 4 + k];
                                if (w <= 0f)
                                {
                                    continue;
                                }
                                int mapped = local >= 0 && local < jointNodes.Length
                                    ? jointNodes[local]
                                    : -1;
                                bones[k] = mapped;
                                weights[k] = w;
                                if (mapped >= 0)
                                {
                                    sum += w;
                                }
                                else
                                {
                                    weights[k] = 0f;
                                }
                            }
                            if (sum > 1e-5f && Mathf.Abs(sum - 1f) > 1e-3f)
                            {
                                for (int k = 0; k < 4; k++)
                                {
                                    weights[k] /= sum;
                                }
                            }
                            if (sum <= 1e-5f)
                            {
                                bones[0] = jointNodes.Length > 0 ? jointNodes[0] : 0;
                                weights[0] = 1f;
                            }
                        }
                        else
                        {
                            bones[0] = jointNodes.Length > 0 ? jointNodes[0] : 0;
                            weights[0] = 1f;
                        }

                        boneIndex.Add(bones);
                        boneWeight.Add(weights);
                    }

                    int indexStart = indices.Count;
                    if (prim.Indices >= 0)
                    {
                        int[] src = g.ReadInts(prim.Indices, 1);
                        for (int i = 0; i < src.Length; i++)
                        {
                            indices.Add(firstVertex + src[i]);
                        }
                    }
                    else
                    {
                        for (int i = 0; i < vertexCount; i++)
                        {
                            indices.Add(firstVertex + i);
                        }
                    }

                    PmxMaterial material = new PmxMaterial();
                    material.Name = g.MaterialName(prim.Material, p);
                    material.EnglishName = material.Name;
                    material.Diffuse = g.MaterialColor(prim.Material);
                    material.Alpha = g.MaterialAlpha(prim.Material);
                    material.NoCull = g.MaterialDoubleSided(prim.Material) || IsHairMaterialName(material.Name);
                    material.SurfaceCount = indices.Count - indexStart;

                    string textureName = g.MaterialTexture(prim.Material, textures);
                    if (!string.IsNullOrEmpty(textureName))
                    {
                        if (!textureFolderReady)
                        {
                            textureFolderReady = true;
                            try
                            {
                                Directory.CreateDirectory(textureFolder);
                            }
                            catch (Exception)
                            {
                            }
                        }
                        string file = Path.Combine(textureFolder, textureName);
                        if (!File.Exists(file))
                        {
                            byte[] bytes = g.TextureBytes(prim.Material);
                            if (bytes != null && bytes.Length > 0)
                            {
                                try
                                {
                                    File.WriteAllBytes(file, bytes);
                                }
                                catch (Exception)
                                {
                                }
                            }
                        }
                        if (File.Exists(file))
                        {
                            material.Texture = "_vrm_textures/" + textureName;
                            if (!data.Textures.Contains(material.Texture))
                            {
                                data.Textures.Add(material.Texture);
                            }
                        }
                    }

                    data.Materials.Add(material);
                }
            }

            data.Positions = positions.ToArray();
            data.Normals = normals.ToArray();
            data.Uvs = uvs.ToArray();
            data.VertexBones = boneIndex.ToArray();
            data.VertexWeights = boneWeight.ToArray();
            data.Indices = indices.ToArray();

            if (data.Positions.Length == 0)
            {
                throw new InvalidDataException("VRM has no skinned geometry");
            }
        }

        private sealed class TextureRef
        {
            public string Name;
        }

        // ------------------------------------------------------------------
        // glTF access
        // ------------------------------------------------------------------

        private sealed class Gltf
        {
            private readonly Dictionary<string, object> _root;
            private readonly byte[] _file;
            private readonly int _binOffset;
            private readonly int _binLength;
            private readonly List<object> _nodes;
            private readonly List<object> _meshes;
            private readonly List<object> _accessors;
            private readonly List<object> _bufferViews;
            private readonly List<object> _materials;
            private readonly List<object> _textures;
            private readonly List<object> _images;
            private readonly List<object> _skins;

            internal Gltf(Dictionary<string, object> root, byte[] file, int binOffset, int binLength)
            {
                _root = root;
                _file = file;
                _binOffset = binOffset;
                _binLength = binLength;
                _nodes = List(root, "nodes");
                _meshes = List(root, "meshes");
                _accessors = List(root, "accessors");
                _bufferViews = List(root, "bufferViews");
                _materials = List(root, "materials");
                _textures = List(root, "textures");
                _images = List(root, "images");
                _skins = List(root, "skins");
            }

            internal static List<object> List(Dictionary<string, object> obj, string key)
            {
                object value;
                if (obj != null && obj.TryGetValue(key, out value))
                {
                    List<object> list = value as List<object>;
                    if (list != null)
                    {
                        return list;
                    }
                }
                return new List<object>();
            }

            internal static Dictionary<string, object> Obj(Dictionary<string, object> obj, string key)
            {
                object value;
                if (obj != null && obj.TryGetValue(key, out value))
                {
                    return value as Dictionary<string, object>;
                }
                return null;
            }

            internal static string Str(Dictionary<string, object> obj, string key)
            {
                object value;
                if (obj != null && obj.TryGetValue(key, out value))
                {
                    return value as string;
                }
                return null;
            }

            internal static int Int(Dictionary<string, object> obj, string key, int fallback)
            {
                object value;
                if (obj != null && obj.TryGetValue(key, out value) && value is double)
                {
                    return (int)(double)value;
                }
                return fallback;
            }

            internal static double Num(Dictionary<string, object> obj, string key, double fallback)
            {
                object value;
                if (obj != null && obj.TryGetValue(key, out value) && value is double)
                {
                    return (double)value;
                }
                return fallback;
            }

            internal Dictionary<string, object> Extension(string name)
            {
                return Obj(Obj(_root, "extensions"), name);
            }

            internal string SceneName()
            {
                string title = null;
                Dictionary<string, object> vrm = Extension("VRM");
                Dictionary<string, object> meta = Obj(vrm, "meta");
                if (meta != null)
                {
                    title = Str(meta, "title");
                }
                return string.IsNullOrEmpty(title) ? "VRM" : title;
            }

            internal int NodeCount { get { return _nodes.Count; } }

            internal Dictionary<string, object> Node(int index)
            {
                return index >= 0 && index < _nodes.Count ? _nodes[index] as Dictionary<string, object> : null;
            }

            internal string NodeName(int index)
            {
                return Str(Node(index), "name");
            }

            internal int NodeMesh(int index)
            {
                return Int(Node(index), "mesh", -1);
            }

            internal int NodeSkin(int index)
            {
                return Int(Node(index), "skin", -1);
            }

            internal List<int> NodeChildren(int index)
            {
                List<int> result = new List<int>();
                object value;
                Dictionary<string, object> node = Node(index);
                if (node == null || !node.TryGetValue("children", out value))
                {
                    return result;
                }
                List<object> list = value as List<object>;
                if (list == null)
                {
                    return result;
                }
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] is double)
                    {
                        result.Add((int)(double)list[i]);
                    }
                }
                return result;
            }

            internal Vector3 NodeTranslation(int index)
            {
                Dictionary<string, object> node = Node(index);
                object value;
                if (node != null && node.TryGetValue("translation", out value))
                {
                    List<object> v = value as List<object>;
                    if (v != null && v.Count >= 3)
                    {
                        return new Vector3((float)(double)v[0], (float)(double)v[1], (float)(double)v[2]);
                    }
                }
                return Vector3.zero;
            }

            internal Quaternion NodeRotation(int index)
            {
                Dictionary<string, object> node = Node(index);
                object value;
                if (node != null && node.TryGetValue("rotation", out value))
                {
                    List<object> v = value as List<object>;
                    if (v != null && v.Count >= 4)
                    {
                        return new Quaternion((float)(double)v[0], (float)(double)v[1],
                            (float)(double)v[2], (float)(double)v[3]);
                    }
                }
                return Quaternion.identity;
            }

            internal Vector3 NodeScale(int index)
            {
                Dictionary<string, object> node = Node(index);
                object value;
                if (node != null && node.TryGetValue("scale", out value))
                {
                    List<object> v = value as List<object>;
                    if (v != null && v.Count >= 3)
                    {
                        return new Vector3((float)(double)v[0], (float)(double)v[1], (float)(double)v[2]);
                    }
                }
                return Vector3.one;
            }


            internal int[] SkinJoints(int skinIndex)
            {
                if (skinIndex < 0 || skinIndex >= _skins.Count)
                {
                    return new int[0];
                }
                Dictionary<string, object> skin = _skins[skinIndex] as Dictionary<string, object>;
                List<object> joints = List(skin, "joints");
                int[] result = new int[joints.Count];
                for (int i = 0; i < joints.Count; i++)
                {
                    result[i] = joints[i] is double ? (int)(double)joints[i] : -1;
                }
                return result;
            }

            internal int MeshPrimitiveCount(int meshIndex)
            {
                Dictionary<string, object> mesh = meshIndex >= 0 && meshIndex < _meshes.Count
                    ? _meshes[meshIndex] as Dictionary<string, object> : null;
                return List(mesh, "primitives").Count;
            }

            internal Primitive Primitive(int meshIndex, int primitiveIndex)
            {
                Primitive result = new Primitive();
                Dictionary<string, object> mesh = meshIndex >= 0 && meshIndex < _meshes.Count
                    ? _meshes[meshIndex] as Dictionary<string, object> : null;
                List<object> primitives = List(mesh, "primitives");
                Dictionary<string, object> prim = primitiveIndex >= 0 && primitiveIndex < primitives.Count
                    ? primitives[primitiveIndex] as Dictionary<string, object> : null;
                if (prim == null)
                {
                    return result;
                }

                Dictionary<string, object> attributes = Obj(prim, "attributes");
                result.Position = Int(attributes, "POSITION", -1);
                result.Normal = Int(attributes, "NORMAL", -1);
                result.Uv = Int(attributes, "TEXCOORD_0", -1);
                result.Joints = Int(attributes, "JOINTS_0", -1);
                result.Weights = Int(attributes, "WEIGHTS_0", -1);
                result.Indices = Int(prim, "indices", -1);
                result.Material = Int(prim, "material", -1);
                return result;
            }

            internal int AccessorCount(int accessorIndex)
            {
                Dictionary<string, object> accessor = accessorIndex >= 0 && accessorIndex < _accessors.Count
                    ? _accessors[accessorIndex] as Dictionary<string, object> : null;
                return Int(accessor, "count", 0);
            }

            private int AccessorStride(Dictionary<string, object> accessor, int components, int componentSize)
            {
                int bufferViewIndex = Int(accessor, "bufferView", -1);
                if (bufferViewIndex < 0 || bufferViewIndex >= _bufferViews.Count)
                {
                    return components * componentSize;
                }
                Dictionary<string, object> view = _bufferViews[bufferViewIndex] as Dictionary<string, object>;
                int stride = Int(view, "byteStride", 0);
                return stride > 0 ? stride : components * componentSize;
            }

            private int AccessorBase(Dictionary<string, object> accessor)
            {
                int bufferViewIndex = Int(accessor, "bufferView", -1);
                int offset = Int(accessor, "byteOffset", 0);
                if (bufferViewIndex < 0 || bufferViewIndex >= _bufferViews.Count)
                {
                    return -1;
                }
                Dictionary<string, object> view = _bufferViews[bufferViewIndex] as Dictionary<string, object>;
                return _binOffset + Int(view, "byteOffset", 0) + offset;
            }

            internal float[] ReadFloats(int accessorIndex, int components)
            {
                Dictionary<string, object> accessor = accessorIndex >= 0 && accessorIndex < _accessors.Count
                    ? _accessors[accessorIndex] as Dictionary<string, object> : null;
                if (accessor == null)
                {
                    return new float[0];
                }
                int count = Int(accessor, "count", 0);
                int componentType = Int(accessor, "componentType", 5126);
                bool normalized = accessor.ContainsKey("normalized") && accessor["normalized"] is bool
                    && (bool)accessor["normalized"];
                int componentSize = ComponentSize(componentType);
                int stride = AccessorStride(accessor, components, componentSize);
                int baseOffset = AccessorBase(accessor);
                float[] result = new float[count * components];
                if (baseOffset < 0)
                {
                    return result;
                }
                for (int i = 0; i < count; i++)
                {
                    int row = baseOffset + i * stride;
                    for (int c = 0; c < components; c++)
                    {
                        result[i * components + c] =
                            ReadComponent(row + c * componentSize, componentType, normalized);
                    }
                }
                return result;
            }

            internal int[] ReadInts(int accessorIndex, int components)
            {
                Dictionary<string, object> accessor = accessorIndex >= 0 && accessorIndex < _accessors.Count
                    ? _accessors[accessorIndex] as Dictionary<string, object> : null;
                if (accessor == null)
                {
                    return new int[0];
                }
                int count = Int(accessor, "count", 0);
                int componentType = Int(accessor, "componentType", 5125);
                int componentSize = ComponentSize(componentType);
                int stride = AccessorStride(accessor, components, componentSize);
                int baseOffset = AccessorBase(accessor);
                int[] result = new int[count * components];
                if (baseOffset < 0)
                {
                    return result;
                }
                for (int i = 0; i < count; i++)
                {
                    int row = baseOffset + i * stride;
                    for (int c = 0; c < components; c++)
                    {
                        result[i * components + c] = (int)ReadComponent(row + c * componentSize, componentType, false);
                    }
                }
                return result;
            }

            private static int ComponentSize(int componentType)
            {
                switch (componentType)
                {
                    case 5120:
                    case 5121:
                        return 1;
                    case 5122:
                    case 5123:
                        return 2;
                    default:
                        return 4;
                }
            }

            private float ReadComponent(int offset, int componentType, bool normalized)
            {
                if (offset < 0 || offset + 4 > _file.Length)
                {
                    return 0f;
                }
                switch (componentType)
                {
                    case 5126:
                        return BitConverter.ToSingle(_file, offset);
                    case 5125:
                        return BitConverter.ToUInt32(_file, offset);
                    case 5123:
                        return normalized
                            ? BitConverter.ToUInt16(_file, offset) / 65535f
                            : BitConverter.ToUInt16(_file, offset);
                    case 5121:
                        return normalized
                            ? _file[offset] / 255f
                            : _file[offset];
                    case 5122:
                        return normalized
                            ? Mathf.Max(BitConverter.ToInt16(_file, offset) / 32767f, -1f)
                            : BitConverter.ToInt16(_file, offset);
                    case 5120:
                        return normalized
                            ? Mathf.Max((sbyte)_file[offset] / 127f, -1f)
                            : (sbyte)_file[offset];
                    default:
                        return 0f;
                }
            }

            internal string MaterialName(int materialIndex, int primitiveIndex)
            {
                Dictionary<string, object> material = Material(materialIndex);
                string name = Str(material, "name");
                if (string.IsNullOrEmpty(name))
                {
                    name = "vrm_material_" + materialIndex;
                }
                return name;
            }

            internal Vector4 MaterialColor(int materialIndex)
            {
                Dictionary<string, object> material = Material(materialIndex);
                Dictionary<string, object> pbr = Obj(material, "pbrMetallicRoughness");
                object value;
                if (pbr != null && pbr.TryGetValue("baseColorFactor", out value))
                {
                    List<object> c = value as List<object>;
                    if (c != null && c.Count >= 4)
                    {
                        return new Vector4((float)(double)c[0], (float)(double)c[1],
                            (float)(double)c[2], (float)(double)c[3]);
                    }
                }
                return Vector4.one;
            }

            internal float MaterialAlpha(int materialIndex)
            {
                Vector4 color = MaterialColor(materialIndex);
                return color.w;
            }

            /// <summary>MToon outline pass material ("Hair OutlineMask"): an inverted
            /// hull that must not be imported as a visible surface.</summary>
            internal bool MaterialIsOutline(int materialIndex)
            {
                string name = MaterialName(materialIndex, 0);
                return !string.IsNullOrEmpty(name)
                    && name.IndexOf("outline", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            internal bool MaterialDoubleSided(int materialIndex)
            {
                Dictionary<string, object> material = Material(materialIndex);
                object value;
                return material != null && material.TryGetValue("doubleSided", out value)
                    && value is bool && (bool)value;
            }

            internal string MaterialTextureName(int materialIndex)
            {
                int texture = MaterialTextureIndex(materialIndex);
                if (texture < 0)
                {
                    return null;
                }
                Dictionary<string, object> t = texture < _textures.Count
                    ? _textures[texture] as Dictionary<string, object> : null;
                int image = Int(t, "source", -1);
                if (image < 0)
                {
                    return null;
                }
                Dictionary<string, object> img = image < _images.Count
                    ? _images[image] as Dictionary<string, object> : null;
                string mime = Str(img, "mimeType");
                string extension = string.IsNullOrEmpty(mime) || mime.Contains("jpeg") ? "jpg" : "png";
                return "vrm_" + image + "." + extension;
            }

            internal string MaterialTexture(int materialIndex, List<TextureRef> unused)
            {
                return MaterialTextureName(materialIndex);
            }

            internal byte[] TextureBytes(int materialIndex)
            {
                int texture = MaterialTextureIndex(materialIndex);
                if (texture < 0)
                {
                    return null;
                }
                Dictionary<string, object> t = texture < _textures.Count
                    ? _textures[texture] as Dictionary<string, object> : null;
                int image = Int(t, "source", -1);
                if (image < 0 || image >= _images.Count)
                {
                    return null;
                }
                Dictionary<string, object> img = _images[image] as Dictionary<string, object>;
                int view = Int(img, "bufferView", -1);
                if (view < 0 || view >= _bufferViews.Count)
                {
                    return null;
                }
                Dictionary<string, object> bufferView = _bufferViews[view] as Dictionary<string, object>;
                int offset = _binOffset + Int(bufferView, "byteOffset", 0);
                int length = Int(bufferView, "byteLength", 0);
                if (offset < 0 || length <= 0 || offset + length > _file.Length)
                {
                    return null;
                }
                byte[] bytes = new byte[length];
                Buffer.BlockCopy(_file, offset, bytes, 0, length);
                return bytes;
            }

            private int MaterialTextureIndex(int materialIndex)
            {
                Dictionary<string, object> material = Material(materialIndex);
                Dictionary<string, object> pbr = Obj(material, "pbrMetallicRoughness");
                Dictionary<string, object> baseColor = Obj(pbr, "baseColorTexture");
                return Int(baseColor, "index", -1);
            }

            private Dictionary<string, object> Material(int materialIndex)
            {
                return materialIndex >= 0 && materialIndex < _materials.Count
                    ? _materials[materialIndex] as Dictionary<string, object> : null;
            }
        }

        // ------------------------------------------------------------------
        // minimal JSON
        // ------------------------------------------------------------------

        internal sealed class Json
        {
            private readonly string _text;
            private int _at;

            private Json(string text)
            {
                _text = text;
            }

            internal static object Parse(string text)
            {
                Json parser = new Json(text);
                parser.Skip();
                return parser.Value();
            }

            private void Skip()
            {
                while (_at < _text.Length)
                {
                    char c = _text[_at];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                    {
                        _at++;
                        continue;
                    }
                    break;
                }
            }

            private object Value()
            {
                Skip();
                if (_at >= _text.Length)
                {
                    return null;
                }
                char c = _text[_at];
                if (c == '{')
                {
                    return Object();
                }
                if (c == '[')
                {
                    return Array();
                }
                if (c == '"')
                {
                    return String();
                }
                if (c == 't' && Match("true"))
                {
                    return true;
                }
                if (c == 'f' && Match("false"))
                {
                    return false;
                }
                if (c == 'n' && Match("null"))
                {
                    return null;
                }
                return Number();
            }

            private bool Match(string word)
            {
                if (_at + word.Length <= _text.Length
                    && string.CompareOrdinal(_text, _at, word, 0, word.Length) == 0)
                {
                    _at += word.Length;
                    return true;
                }
                return false;
            }

            private Dictionary<string, object> Object()
            {
                Dictionary<string, object> result =
                    new Dictionary<string, object>(StringComparer.Ordinal);
                _at++; // {
                Skip();
                if (_at < _text.Length && _text[_at] == '}')
                {
                    _at++;
                    return result;
                }
                while (_at < _text.Length)
                {
                    Skip();
                    string key = String();
                    Skip();
                    if (_at < _text.Length && _text[_at] == ':')
                    {
                        _at++;
                    }
                    object value = Value();
                    if (key != null)
                    {
                        result[key] = value;
                    }
                    Skip();
                    if (_at < _text.Length && _text[_at] == ',')
                    {
                        _at++;
                        continue;
                    }
                    if (_at < _text.Length && _text[_at] == '}')
                    {
                        _at++;
                    }
                    break;
                }
                return result;
            }

            private List<object> Array()
            {
                List<object> result = new List<object>();
                _at++; // [
                Skip();
                if (_at < _text.Length && _text[_at] == ']')
                {
                    _at++;
                    return result;
                }
                while (_at < _text.Length)
                {
                    result.Add(Value());
                    Skip();
                    if (_at < _text.Length && _text[_at] == ',')
                    {
                        _at++;
                        continue;
                    }
                    if (_at < _text.Length && _text[_at] == ']')
                    {
                        _at++;
                    }
                    break;
                }
                return result;
            }

            private string String()
            {
                Skip();
                if (_at >= _text.Length || _text[_at] != '"')
                {
                    return null;
                }
                _at++;
                StringBuilder sb = new StringBuilder(32);
                while (_at < _text.Length)
                {
                    char c = _text[_at++];
                    if (c == '"')
                    {
                        break;
                    }
                    if (c != '\\')
                    {
                        sb.Append(c);
                        continue;
                    }
                    if (_at >= _text.Length)
                    {
                        break;
                    }
                    char e = _text[_at++];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case '/': sb.Append('/'); break;
                        case '\\': sb.Append('\\'); break;
                        case '"': sb.Append('"'); break;
                        case 'u':
                            if (_at + 4 <= _text.Length)
                            {
                                int code;
                                if (int.TryParse(_text.Substring(_at, 4),
                                        System.Globalization.NumberStyles.HexNumber,
                                        System.Globalization.CultureInfo.InvariantCulture, out code))
                                {
                                    sb.Append((char)code);
                                }
                                _at += 4;
                            }
                            break;
                        default: sb.Append(e); break;
                    }
                }
                return sb.ToString();
            }

            private double Number()
            {
                int start = _at;
                while (_at < _text.Length)
                {
                    char c = _text[_at];
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E')
                    {
                        _at++;
                        continue;
                    }
                    break;
                }
                double value;
                if (double.TryParse(_text.Substring(start, _at - start),
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out value))
                {
                    return value;
                }
                return 0d;
            }
        }
    }
}
