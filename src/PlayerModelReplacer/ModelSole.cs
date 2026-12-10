using System.Collections.Generic;
using UnityEngine;

namespace MikuPlayerReplacer
{
    internal sealed class ModelSole
    {
        private readonly Transform ankle;
        private readonly Vector3[] shape;
        public readonly Vector3[] World;
        public Vector3 Center { get; private set; }
        public Vector3 Lowest { get; private set; }

        private ModelSole(Transform ankle, Vector3[] shape)
        {
            this.ankle = ankle;
            this.shape = shape;
            World = new Vector3[shape.Length];
        }

        public static ModelSole Build(SkinnedMeshRenderer source, Transform ankle)
        {
            if (!source || !ankle || !source.sharedMesh || !source.sharedMesh.isReadable) return null;
            var mesh = source.sharedMesh;
            var bones = source.bones;
            int ankleIndex = System.Array.IndexOf(bones, ankle);
            var binds = mesh.bindposes;
            if (ankleIndex < 0 || ankleIndex >= binds.Length) return null;
            bool[] foot = new bool[bones.Length];
            for (int i = 0; i < bones.Length; i++) foot[i] = bones[i] && bones[i].IsChildOf(ankle);
            var vertices = mesh.vertices;
            var weights = mesh.boneWeights;
            var candidates = new List<Vector3>();
            float min = float.PositiveInfinity;
            for (int i = 0; i < weights.Length; i++)
            {
                var w = weights[i];
                if (Weight(foot,w.boneIndex0,w.weight0)+Weight(foot,w.boneIndex1,w.weight1)+
                    Weight(foot,w.boneIndex2,w.weight2)+Weight(foot,w.boneIndex3,w.weight3)<.48f) continue;
                candidates.Add(vertices[i]);
                min = Mathf.Min(min, vertices[i].y);
            }
            float cutoff = min + .045f / Mathf.Max(.01f, Mathf.Abs(source.transform.lossyScale.y));
            candidates.RemoveAll(p => p.y > cutoff);
            candidates.Sort((a,b) => { int x=a.x.CompareTo(b.x); return x != 0 ? x : a.z.CompareTo(b.z); });
            if (candidates.Count < 3) return null;
            var hull = new List<Vector3>();
            foreach (var p in candidates) AddHullPoint(hull,p,0);
            int lower = hull.Count;
            for (int i = candidates.Count - 2; i >= 0; i--) AddHullPoint(hull,candidates[i],lower-1);
            hull.RemoveAt(hull.Count-1);
            if (hull.Count < 3) return null;
            var matrix = binds[ankleIndex];
            return new ModelSole(ankle,hull.ConvertAll(p => matrix.MultiplyPoint3x4(p)).ToArray());
        }

        private static float Weight(bool[] foot,int bone,float weight) =>
            weight>0 && bone>=0 && bone<foot.Length && foot[bone] ? weight : 0;

        private static void AddHullPoint(List<Vector3> hull, Vector3 p, int start)
        {
            while (hull.Count >= start+2)
            {
                Vector3 a=hull[hull.Count-2], b=hull[hull.Count-1];
                if ((b.x-a.x)*(p.z-a.z)-(b.z-a.z)*(p.x-a.x) > 0) break;
                hull.RemoveAt(hull.Count-1);
            }
            hull.Add(p);
        }

        public void UpdatePose()
        {
            Center = Vector3.zero;
            Lowest = new Vector3(0,float.PositiveInfinity,0);
            for (int i=0;i<shape.Length;i++)
            {
                var point = World[i] = ankle.TransformPoint(shape[i]);
                Center += point;
                if (point.y<Lowest.y) Lowest=point;
            }
            Center/=shape.Length;
        }
    }
}
