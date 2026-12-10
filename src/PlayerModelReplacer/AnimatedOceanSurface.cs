using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace MikuPlayerReplacer
{
    internal sealed class AnimatedOceanSurface : IDisposable
    {
        private const int Resolution = 16;
        private const float Span = 6f;
        private const float CentimetersPerMeter = 100f;
        private sealed class Snapshot
        {
            public readonly Color[] Pixels = new Color[Resolution * Resolution];
            public Vector2 Origin;
            public float Time;
            public int Frame = -1;
        }

        private sealed class Readback
        {
            public RenderTexture Target;
            public bool Pending;
            public WaterSurface Surface;
            public Vector2 Origin;
            public float Time;
            public int Frame;
            public Action<AsyncGPUReadbackRequest> Complete;
        }

        private Snapshot _latest = new Snapshot(), _previous = new Snapshot();
        private readonly Readback[] _readbacks = new Readback[3];
        private WaterSurface _surface;
        private bool _disposed;
        private int _requestedFrame = -1;
        private float _retryAt;
        private Vector2 _viewXZ;
        public Vector4 RenderWaterline { get; private set; }
        public Texture RenderDisplacement { get; private set; }

        public AnimatedOceanSurface()
        {
            for (int i = 0; i < _readbacks.Length; i++)
            {
                var readback = new Readback();
                readback.Complete = request => Complete(readback, request);
                _readbacks[i] = readback;
            }
        }

        public bool TryHeight(Vector3 position, Vector3 viewPosition, out float height)
        {
            height = 0;
            RenderWaterline = Vector4.zero;
            RenderDisplacement = null;
            if (_disposed) return false;
            var surface = WaterSurface.Get();
            if (surface != _surface)
            {
                _surface = surface;
                _latest.Frame = _previous.Frame = _requestedFrame = -1;
                _retryAt = 0;
            }
            if (!surface || surface.IsLoadingDisplacementTextures()) return false;
            float level = surface.transform.position.y + surface.waterOffset;
            if (Mathf.Abs(position.y - level) >= 4f) return false;
            float now = Time.realtimeSinceStartup;
            var point = new Vector2(position.x, position.z);
            var view = new Vector2(viewPosition.x, viewPosition.z);
            if (WaveStrength(point, view) <= 0) return false;
            var source = surface.GetDisplacementTexture() as RenderTexture;
            // Custom/WaterSurface uses worldXZ * 100 / patchLength, and adds RGB * 0.01.
            float length = surface.GetPatchLength() / CentimetersPerMeter;
            if (!source || !source.IsCreated() || length <= 0) return false;
            RenderWaterline = new Vector4(1f / length, level, 0, 0);
            RenderDisplacement = source;
            _viewXZ = view;
            int frame = Time.frameCount;
            if (_requestedFrame != frame && now >= _retryAt && SystemInfo.supportsAsyncGPUReadback)
                Request(surface, source, length, point, now, frame);
            return TryCachedHeight(position, out height);
        }

        public bool TryCachedHeight(Vector3 position, out float height)
        {
            height = 0;
            if (_disposed || RenderWaterline.x <= 0) return false;
            var point = new Vector2(position.x, position.z);
            float age = Time.realtimeSinceStartup - _latest.Time;
            if (_latest.Frame < 0 || age > .12f || !SampleCurrent(point, age, out var displacement)) return false;
            // Undo the horizontal shift applied before the vertex is rendered.
            Vector2 origin = point;
            for (int i = 0; i < 2; i++)
            {
                float factor = WaveStrength(origin, _viewXZ) / CentimetersPerMeter;
                Vector2 correctedPoint = point - new Vector2(displacement.r, displacement.b) * factor;
                if (!SampleCurrent(correctedPoint, age, out var corrected)) break;
                origin = correctedPoint;
                displacement = corrected;
            }
            height = RenderWaterline.y + displacement.g * (WaveStrength(origin, _viewXZ) / CentimetersPerMeter);
            return !float.IsNaN(height) && !float.IsInfinity(height);
        }

        private static float WaveStrength(Vector2 position, Vector2 camera)
            => Mathf.Clamp01((200f - Vector2.Distance(position, camera)) / 192f);

        private void Request(WaterSurface surface, RenderTexture source, float length, Vector2 point, float now, int frame)
        {
            foreach (var readback in _readbacks)
            {
                if (readback.Pending) continue;
                if (!readback.Target)
                    readback.Target = new RenderTexture(Resolution, Resolution, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
                readback.Origin = point - Vector2.one * (Span * .5f);
                Vector2 offset = readback.Origin / length;
                offset.x = Mathf.Repeat(offset.x, 1f);
                offset.y = Mathf.Repeat(offset.y, 1f);
                var active = RenderTexture.active;
                Graphics.Blit(source, readback.Target, Vector2.one * (Span / length), offset);
                RenderTexture.active = active;
                readback.Surface = surface;
                readback.Time = now;
                readback.Frame = frame;
                readback.Pending = true;
                _requestedFrame = frame;
                AsyncGPUReadback.Request(readback.Target, 0, TextureFormat.RGBAFloat, readback.Complete);
                return;
            }
        }

        private void Complete(Readback readback, AsyncGPUReadbackRequest request)
        {
            readback.Pending = false;
            if (_disposed) { ReleaseTarget(readback); return; }
            if (readback.Surface != _surface || readback.Frame <= _latest.Frame) return;
            if (request.hasError)
            {
                _retryAt = Time.realtimeSinceStartup + .25f;
                return;
            }
            var recycled = _previous;
            _previous = _latest;
            _latest = recycled;
            request.GetData<Color>().CopyTo(_latest.Pixels);
            _latest.Origin = readback.Origin;
            _latest.Time = readback.Time;
            _latest.Frame = readback.Frame;
        }

        private bool SampleCurrent(Vector2 point, float age, out Color value)
        {
            if (!Sample(_latest, point, out value)) return false;
            float interval = _latest.Time - _previous.Time;
            if (_previous.Frame >= 0 && interval >= .001f && interval < .08f &&
                Sample(_previous, point, out var earlier))
                value += (value - earlier) * ExtrapolationFactor(age, interval);
            return true;
        }

        private static float ExtrapolationFactor(float age, float interval)
            => Mathf.Min(2f, Mathf.Clamp(age, 0, .05f) / interval);

        private static bool Sample(Snapshot snapshot, Vector2 point, out Color value)
        {
            Vector2 cell = (point - snapshot.Origin) * (Resolution / Span) - Vector2.one * .5f;
            int x = Mathf.FloorToInt(cell.x), y = Mathf.FloorToInt(cell.y);
            value = default(Color);
            if (x < 0 || y < 0 || x >= Resolution - 1 || y >= Resolution - 1) return false;
            int index = y * Resolution + x;
            var pixels = snapshot.Pixels;
            value = Color.Lerp(Color.Lerp(pixels[index], pixels[index + 1], cell.x - x),
                Color.Lerp(pixels[index + Resolution], pixels[index + Resolution + 1], cell.x - x), cell.y - y);
            return true;
        }

        public void Dispose()
        {
            _disposed = true;
            foreach (var readback in _readbacks)
                if (!readback.Pending) ReleaseTarget(readback);
        }

        private static void ReleaseTarget(Readback readback)
        {
            if (readback.Target) UnityEngine.Object.Destroy(readback.Target);
            readback.Target = null;
        }
    }
}
