using System;
using System.Collections.Generic;
using UnityEngine;

namespace MikuPlayerReplacer
{
    internal sealed class WaterSurfaceContacts
    {
        private struct Face
        {
            public int Index;
            public Bounds Bounds;
        }

        private struct Node
        {
            public Bounds Bounds;
            public int Start, Count, Left, Right;
        }

        private sealed class Group
        {
            public int Bone;
            public Matrix4x4 WorldToLocal;
            public float Padding;
            public int Epoch = -1;
            public Face[] Faces;
            public readonly List<Node> Nodes = new List<Node>();
        }

        private readonly Group[] _groups;
        private readonly SurfaceDrainage _surface;
        private readonly Transform[] _bones;
        private readonly int[] _indices;
        private Bounds _worldBounds;
        private int _worldEpoch = -1;

        public WaterSurfaceContacts(SurfaceDrainage surface, Vector3[] points, BoneWeight[] weights,
            Matrix4x4[] binds, Transform[] bones, int[] indices)
        {
            _surface = surface;
            _bones = bones;
            _indices = indices;
            var groups = new List<Face>[bones.Length + 1];
            for (int face = 0; face < indices.Length / 3; face++)
            {
                int offset = face * 3;
                int a = indices[offset], b = indices[offset + 1], c = indices[offset + 2];
                BoneWeight primary = a < weights.Length ? weights[a] : default(BoneWeight);
                int bone = primary.weight0 > 0 && primary.boneIndex0 < binds.Length && primary.boneIndex0 < bones.Length
                    ? primary.boneIndex0 : bones.Length;
                Matrix4x4 bind = bone < bones.Length ? binds[bone] : Matrix4x4.identity;
                var bounds = new Bounds(bind.MultiplyPoint3x4(points[a]), Vector3.zero);
                bounds.Encapsulate(bind.MultiplyPoint3x4(points[b]));
                bounds.Encapsulate(bind.MultiplyPoint3x4(points[c]));
                if (groups[bone] == null) groups[bone] = new List<Face>();
                groups[bone].Add(new Face { Index = face, Bounds = bounds });
            }
            var ready = new List<Group>();
            for (int bone = 0; bone < groups.Length; bone++)
            {
                if (groups[bone] == null) continue;
                var group = new Group { Bone = bone, Faces = groups[bone].ToArray() };
                Build(group, 0, group.Faces.Length);
                ready.Add(group);
            }
            _groups = ready.ToArray();
        }

        private static int Build(Group group, int start, int count)
        {
            var bounds = group.Faces[start].Bounds;
            for (int i = start + 1; i < start + count; i++) bounds.Encapsulate(group.Faces[i].Bounds);
            var node = new Node { Bounds = bounds, Start = start, Count = count };
            int index = group.Nodes.Count;
            group.Nodes.Add(node);
            if (count <= 12) return index;
            Vector3 size = bounds.size;
            int axis = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
            Array.Sort(group.Faces, start, count, Comparer<Face>.Create((a, b) => a.Bounds.center[axis].CompareTo(b.Bounds.center[axis])));
            int leftCount = count / 2;
            node.Left = Build(group, start, leftCount);
            node.Right = Build(group, start + leftCount, count - leftCount);
            node.Count = 0;
            group.Nodes[index] = node;
            return index;
        }

        public bool Trace(Vector3 from, Vector3 to, int epoch, int skipFace, ref float fraction,
            out int face, out Vector3 barycentric)
        {
            face = -1;
            barycentric = Vector3.zero;
            if (!_surface.Source || !_surface.Source.gameObject.activeInHierarchy) return false;
            if (_worldEpoch != epoch)
            {
                _worldBounds = _surface.Source.bounds;
                _worldBounds.Expand(.02f);
                _worldEpoch = epoch;
            }
            if (!Overlaps(_worldBounds, from, to)) return false;
            Vector3 delta = to - from;
            foreach (var group in _groups)
            {
                if (group.Epoch != epoch)
                {
                    Transform bone = group.Bone < _bones.Length ? _bones[group.Bone] : null;
                    group.WorldToLocal = (bone ? bone : _surface.Source.transform).worldToLocalMatrix;
                    group.Padding = .035f * group.WorldToLocal.MultiplyVector(Vector3.one).magnitude / 1.73205f;
                    group.Epoch = epoch;
                }
                var start = group.WorldToLocal.MultiplyPoint3x4(from);
                var ray = group.WorldToLocal.MultiplyVector(delta);
                TraceNode(group, 0, start, ray, group.Padding, from, delta, skipFace, ref fraction, ref face, ref barycentric);
            }
            return face >= 0;
        }

        private void TraceNode(Group group, int index, Vector3 start, Vector3 ray, float padding,
            Vector3 from, Vector3 delta, int skipFace, ref float fraction, ref int face, ref Vector3 barycentric)
        {
            var node = group.Nodes[index];
            var bounds = node.Bounds;
            bounds.Expand(padding * 2);
            if (!Overlaps(bounds, start, start + ray * fraction)) return;
            if (node.Count == 0)
            {
                TraceNode(group, node.Left, start, ray, padding, from, delta, skipFace, ref fraction, ref face, ref barycentric);
                TraceNode(group, node.Right, start, ray, padding, from, delta, skipFace, ref fraction, ref face, ref barycentric);
                return;
            }
            for (int i = node.Start; i < node.Start + node.Count; i++)
            {
                int candidate = group.Faces[i].Index;
                if (candidate == skipFace) continue;
                int offset = candidate * 3;
                Vector3 a = _surface.Point(_indices[offset]);
                Vector3 edge1 = _surface.Point(_indices[offset + 1]) - a;
                Vector3 edge2 = _surface.Point(_indices[offset + 2]) - a;
                Vector3 p = Vector3.Cross(delta, edge2);
                float determinant = Vector3.Dot(edge1, p);
                if (determinant <= 1e-10f) continue;
                Vector3 relative = from - a;
                float u = Vector3.Dot(relative, p) / determinant;
                if (u < 0 || u > 1) continue;
                Vector3 q = Vector3.Cross(relative, edge1);
                float v = Vector3.Dot(delta, q) / determinant;
                if (v < 0 || u + v > 1) continue;
                float t = Vector3.Dot(edge2, q) / determinant;
                if (t < .001f || t >= fraction) continue;
                fraction = t;
                face = candidate;
                barycentric = new Vector3(1 - u - v, u, v);
            }
        }

        private static bool Overlaps(Bounds bounds, Vector3 a, Vector3 b)
        {
            Vector3 min = Vector3.Min(a, b), max = Vector3.Max(a, b);
            Vector3 lo = bounds.min, hi = bounds.max;
            return min.x <= hi.x && max.x >= lo.x && min.y <= hi.y && max.y >= lo.y && min.z <= hi.z && max.z >= lo.z;
        }
    }
}
