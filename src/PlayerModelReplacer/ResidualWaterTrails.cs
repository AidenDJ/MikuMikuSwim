using System.Collections.Generic;
using UnityEngine;

namespace MikuPlayerReplacer
{
    internal sealed class ResidualWaterTrails
    {
        private const int Capacity = 36;
        private const float Lifetime = 2.4f;
        private struct Mark { public SurfaceFlowStamp Stamp; public float Expires; }
        private readonly List<Mark> _marks = new List<Mark>(Capacity);
        private readonly List<SurfaceFlowStamp> _visible = new List<SurfaceFlowStamp>(Capacity);
        public bool HasMarks => _marks.Count > 0;

        public void Record(SurfaceDrainage graph, SurfaceDrainage.Track track, float waterSize, float now)
        {
            if (!graph.Source) return;
            // Join short rest-space segments so the trace follows the same skin
            // when the drop has already left it.
            int start = Mathf.Max(0, 7 - track.Steps);
            bool hadTrail = false;
            for (int a = start; a < 7; a += 3)
            {
                int b = Mathf.Min(7, a + 3);
                Vector3 restA = graph.TrailRest(track, a), restB = graph.TrailRest(track, b);
                if ((restA - restB).sqrMagnitude < 1e-10f) continue;
                Add(graph, track, a, b, restA, restB, waterSize, now);
                hadTrail = true;
            }
            if (hadTrail) return;
            Vector3 releasePoint = graph.TrailRest(track, 7);
            Add(graph, track, 7, 7, releasePoint, releasePoint, waterSize, now);
        }

        private void Add(SurfaceDrainage graph, SurfaceDrainage.Track track, int start, int end,
            Vector3 restA, Vector3 restB, float waterSize, float now)
        {
            if (_marks.Count == Capacity) _marks.RemoveAt(0);
            _marks.Add(new Mark
            {
                Expires = now + Lifetime,
                Stamp = new SurfaceFlowStamp
                {
                    Source = graph.Source,
                    A = graph.TrailPoint(track, start),
                    B = graph.TrailPoint(track, end),
                    RestA = restA,
                    RestB = restB,
                    RestNormal = graph.TrailRestNormal(track, end),
                    Width = Mathf.Clamp(waterSize * .68f, .0011f, .0032f),
                    Amount = .32f,
                }
            });
        }

        public List<SurfaceFlowStamp> Update(float now)
        {
            _visible.Clear();
            int expired = 0;
            while (expired < _marks.Count && _marks[expired].Expires <= now) expired++;
            if (expired > 0) _marks.RemoveRange(0, expired);
            foreach (var mark in _marks)
            {
                var stamp = mark.Stamp;
                float remaining = Mathf.Clamp01((mark.Expires - now) / Lifetime);
                stamp.Amount *= remaining * remaining;
                _visible.Add(stamp);
            }
            return _visible;
        }

        public void Clear()
        {
            _marks.Clear();
            _visible.Clear();
        }
    }
}
