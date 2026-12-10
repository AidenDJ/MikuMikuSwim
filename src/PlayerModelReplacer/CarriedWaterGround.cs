using System;
using System.Collections.Generic;
using UnityEngine;

namespace MikuPlayerReplacer
{
    // A contact line grows from each impact and remains pinned as the water evaporates.
    internal sealed class CarriedWaterGround : IDisposable
    {
        const float ContactDepth = .00022f;
        float redrawTime;
        bool drawn;
        Vector3 lastCamera;
        readonly Dictionary<Transform, Matrix4x4> poses = new Dictionary<Transform, Matrix4x4>();
        public int VisibleCount { get; private set; }
        public int Merges { get; private set; }
        sealed class Patch
        {
            public Collider Support;
            public Vector3 Centre, Normal, Along;
            public Transform Surface;
            public float Volume, Radius, Stain;
            public RunoffMesh.PoolOutline Outline;
        }

        readonly List<Patch> patches = new List<Patch>();
        readonly RunoffMesh mesh;
        public int Count => patches.Count;
        public float TotalVolume { get { float sum=0; foreach(var p in patches) sum+=p.Volume; return sum; } }
        public float DepthAt(Vector3 world)
        {
            foreach(var p in patches){
                if(!p.Support || p.Volume<=0 || p.Radius<=0) continue;
                Vector3 delta=world-p.Surface.TransformPoint(p.Centre);
                Vector3 normal=p.Surface.TransformDirection(p.Normal);
                if(Mathf.Abs(Vector3.Dot(delta,normal))<.003f && delta.sqrMagnitude<p.Radius*p.Radius)
                    return p.Volume/(MmsMath.PI*p.Radius*p.Radius);
            }
            return 0;
        }
        public void Hide() { mesh.Begin();mesh.End();VisibleCount=0;drawn=false;redrawTime=0; }
        public CarriedWaterGround(Transform source)
        {
            mesh = new RunoffMesh("MMS impact pools", 128, 0);
        }

        public void Deposit(RaycastHit hit, float volume, Vector3 incoming)
        {
            if (volume <= 0 || !hit.collider) return;
            var support = hit.collider.transform;
            var localPoint = support.InverseTransformPoint(hit.point);
            var localNormal = support.InverseTransformDirection(hit.normal);
            var matrix = support.localToWorldMatrix;
            float freshRadius = Mathf.Sqrt(volume / (MmsMath.PI * ContactDepth));
            Patch nearest = null;
            float best = float.MaxValue;
            foreach (var p in patches)
            {
                if (p.Support != hit.collider || Vector3.Dot(p.Normal, localNormal) < .97f) continue;
                var delta = matrix.MultiplyVector(localPoint - p.Centre);
                float distance = delta.sqrMagnitude;
                if (Mathf.Abs(Vector3.Dot(delta, hit.normal)) > .0025f || distance > (p.Radius + freshRadius) * (p.Radius + freshRadius) || distance >= best) continue;
                nearest = p;
                best = distance;
            }
            bool isolated = nearest == null;
            if (isolated)
            {
                Vector3 tangent = Vector3.ProjectOnPlane(incoming, hit.normal);
                var axis = tangent.sqrMagnitude > .0001f ? tangent.normalized :
                    Vector3.Cross(hit.normal, Mathf.Abs(hit.normal.y) < .9f ? Vector3.up : Vector3.right).normalized;
                nearest = new Patch { Support = hit.collider, Surface = support, Centre = localPoint,
                    Along = support.InverseTransformDirection(axis), Normal = support.InverseTransformDirection(hit.normal),
                    Outline = new RunoffMesh.PoolOutline(1 + .3f * Mathf.Clamp01(tangent.magnitude), Vector3.Dot(hit.point, new Vector3(41,23,19))),
                    Radius = freshRadius * .55f };
                patches.Add(nearest);
            }
            else nearest.Centre = Vector3.Lerp(nearest.Centre, localPoint,
                volume / Mathf.Max(1e-12f, nearest.Volume + volume));
            nearest.Volume += volume;
            nearest.Stain = 1;
            if (isolated) return;
            float mergedRadius = Mathf.Sqrt(nearest.Volume / (MmsMath.PI * ContactDepth));
            // A new strike can bridge two existing liquid footprints.
            for (int i = patches.Count - 1; i >= 0; i--)
            {
                var other = patches[i];
                if (other == nearest || other.Support != hit.collider || other.Volume <= 0 ||
                    Vector3.Dot(other.Normal, nearest.Normal) < .98f) continue;
                var separation = matrix.MultiplyVector(other.Centre - nearest.Centre);
                float reach = mergedRadius + other.Radius;
                if (separation.sqrMagnitude > reach * reach || Mathf.Abs(Vector3.Dot(separation, hit.normal)) > .0025f) continue;
                float total = nearest.Volume + other.Volume;
                nearest.Centre = Vector3.Lerp(nearest.Centre, other.Centre, other.Volume / total);
                nearest.Volume = total;
                mergedRadius = Mathf.Sqrt(total / (MmsMath.PI * ContactDepth));
                nearest.Radius = Mathf.Sqrt(nearest.Radius * nearest.Radius + other.Radius * other.Radius);
                patches.RemoveAt(i);
                Merges++;
            }
        }

        public bool Step(float dt, float liquidSeconds, float stainSeconds, bool visible, Camera camera)
        {
            redrawTime -= dt;
            Vector3 eye = camera ? camera.transform.position : Vector3.zero;
            bool update = redrawTime <= 0 || drawn != visible || (eye-lastCamera).sqrMagnitude > .01f;
            if (!update && visible)
                foreach (var pair in poses)
                    if (!pair.Key || pair.Value != pair.Key.localToWorldMatrix) { update = true; break; }
            if (update) {
                VisibleCount = 0;
                mesh.Begin();
                poses.Clear();
                lastCamera=eye;
                drawn=visible;
                redrawTime=.12f;
            }
            float spreading = 1 - Mathf.Exp(-8 * dt);
            float evaporation = ContactDepth * dt / Mathf.Max(1,liquidSeconds);
            float stainLoss = dt / Mathf.Max(1,stainSeconds);
            for (int i = patches.Count - 1; i >= 0; i--)
            {
                var p = patches[i];
                if (!p.Support) { patches.RemoveAt(i); continue; }
                float target = Mathf.Sqrt(p.Volume / (MmsMath.PI * ContactDepth));
                p.Radius += Mathf.Max(0, target - p.Radius) * spreading;
                float area = MmsMath.PI * p.Radius * p.Radius;
                p.Volume = Mathf.Max(0, p.Volume - area * evaporation);
                if (p.Volume == 0) p.Stain -= stainLoss;
                if (p.Stain <= 0) { patches.RemoveAt(i); continue; }
                if (!update || !visible) continue;
                var t = p.Surface;
                Matrix4x4 pose;
                if (!poses.TryGetValue(t,out pose)) poses[t]=pose=t.localToWorldMatrix;
                var centre = pose.MultiplyPoint3x4(p.Centre);
                if (camera && (eye - centre).sqrMagnitude > 225) continue;
                var normal = t.TransformDirection(p.Normal);
                var frame = Quaternion.LookRotation(t.TransformDirection(p.Along), normal);
                float depth = p.Volume / Mathf.Max(1e-10f, area);
                VisibleCount++;
                mesh.AddPool(centre + normal * .00045f, frame, p.Radius, p.Outline, depth, p.Stain);
            }
            if (update) return mesh.End();
            return VisibleCount > 0;
        }

        public void Dispose() { mesh.Dispose(); }
    }
}
