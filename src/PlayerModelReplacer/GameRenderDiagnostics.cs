#if !ANDROID_PORT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Profiling;

namespace MikuPlayerReplacer
{
    public sealed partial class MikuPlayerReplacerPlugin
    {
        private GameRenderDiagnostics _renderDiagnostics;

        internal void MeasureGameRendering()
        {
            if (_renderDiagnostics == null) _renderDiagnostics = gameObject.AddComponent<GameRenderDiagnostics>();
            _renderDiagnostics.Measure(message => Logger.LogInfo(message), () => MasterEnabled);
        }

        internal string GameRenderMeasurement => _renderDiagnostics?.Measurement;
    }

    internal sealed class GameRenderDiagnostics : MonoBehaviour
    {
        private const string PatchId = "com.miku.subnautica.playerreplacer.render-diagnostics";
        private static GameRenderDiagnostics _active;
        private static readonly string[] EngineMarkers = {
            "PlayerLoop", "Camera.Render", "Gfx.WaitForRenderThread", "Gfx.WaitForPresentOnGfxThread",
            "Gfx.PresentFrame", "WaitForTargetFPS", "Physics.Simulate", "Animator.Update",
            "GC.Collect", "MeshSkinning.Update"
        };
        private readonly float[] _frames = new float[4096];
        private readonly FrameTiming[] _timings = new FrameTiming[4];
        private readonly List<Marker> _markers = new List<Marker>();
        private readonly Dictionary<MethodBase, Stage> _stages = new Dictionary<MethodBase, Stage>();
        private Harmony _harmony;
        private Func<bool> _modelEnabled;
        private Action<string> _log;
        private bool _sampling, _modelWasEnabled, _engineTimingAvailable;
        private double _cpuSum, _gpuSum;
        private ulong _lastTiming;
        private int _framesUsed, _timingCount, _width, _height, _cap, _vsync;
        private long _threadStart;
        private float _beginAfter, _start, _frameSum;
        private string _path;
        public string Measurement { get; private set; }

        private sealed class Stage
        {
            public string Name;
            public long Ticks;
            public int Calls;
        }

        private sealed class Marker
        {
            public string Name;
            public Recorder Recorder;
            public bool WasEnabled;
            public double Milliseconds;
            public int Samples;
        }

        public void Measure(Action<string> log, Func<bool> modelEnabled)
        {
            Cleanup();
            _log = log;
            _modelEnabled = modelEnabled;
            _beginAfter = 0;
            Measurement = UiText.T("关闭 F2 后采样 8 秒", "Close F2 to capture 8 seconds");
            enabled = true;
        }

        private void Update()
        {
            if (_log == null) return;
            if (MmsConsole.IsOpen || Player.main == null || !Application.isFocused)
            {
                if (_sampling) Cancel();
                _beginAfter = 0;
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (!_sampling)
            {
                if (_beginAfter == 0) _beginAfter = now + 1f;
                if (now < _beginAfter) return;
                StartSample(now);
                return;
            }
            if (Screen.width != _width || Screen.height != _height || _modelEnabled() != _modelWasEnabled ||
                QualitySettings.vSyncCount != _vsync || Application.targetFrameRate != _cap)
            {
                Cancel();
                return;
            }
            float dt = Time.unscaledDeltaTime;
            if (dt > 0 && _framesUsed < _frames.Length)
            {
                _frames[_framesUsed++] = dt * 1000;
                _frameSum += dt;
            }
            foreach (var marker in _markers)
            {
                int count = marker.Recorder.sampleBlockCount;
                if (count == 0) continue;
                marker.Samples += count;
                marker.Milliseconds += marker.Recorder.elapsedNanoseconds / 1e6;
            }
            if (_engineTimingAvailable) SampleEngineTiming();
            if (now - _start >= 8f || _framesUsed == _frames.Length) Finish(now);
        }

        private void StartSample(float now)
        {
            _framesUsed = _timingCount = 0;
            _lastTiming = 0;
            _cpuSum = _gpuSum = _frameSum = 0;
            _modelWasEnabled = _modelEnabled();
            _width = Screen.width;
            _height = Screen.height;
            _vsync = QualitySettings.vSyncCount;
            _cap = Application.targetFrameRate;
            var camera = Camera.main;
            _path = camera ? camera.actualRenderingPath.ToString() : "Unavailable";

            foreach (string name in EngineMarkers)
            {
                var recorder = Recorder.Get(name);
                if (!recorder.isValid) continue;
                _markers.Add(new Marker { Name = name, Recorder = recorder, WasEnabled = recorder.enabled });
                recorder.enabled = true;
            }
            _harmony = new Harmony(PatchId);
            Hook(typeof(Player), "Update");
            Hook(typeof(Player), "FixedUpdate");
            Hook(typeof(LargeWorldEntityUpdater), "Update");
            Hook(typeof(LargeWorldStreamer), "UpdateBatchStreaming");
            Hook(typeof(LargeWorldStreamer), "UpdateCellStreaming");
            Hook(typeof(Creature), "ScheduledUpdate");
            Hook(typeof(CullingCamera), "OnPreRender");
            Hook(typeof(WaterSurfaceOnCamera), "OnPreRender");
            Hook(typeof(WaterSurface), "Update");
            Hook(typeof(SkyApplierUpdater), "Update");
            Hook(typeof(UwePostProcessingManager), "Update");
            Hook(typeof(UnityEngine.PostProcessing.PostProcessingBehaviour), "OnRenderImage");
            Hook(typeof(MikuPlayerReplacerPlugin), "FrameLate");
            Hook(typeof(MikuPlayerReplacerPlugin), "FrameLateLate");

            _active = this;
            _sampling = true;
            _engineTimingAvailable = FrameTimingManager.GetCpuTimerFrequency() > 0 &&
                                     FrameTimingManager.GetGpuTimerFrequency() > 0;
            _threadStart = MainThreadCpuTime();
            _start = Time.realtimeSinceStartup;
        }

        private void Hook(Type type, string name)
        {
            var method = AccessTools.Method(type, name);
            if (method == null) return;
            try
            {
                _harmony.Patch(method, new HarmonyMethod(typeof(GameRenderDiagnostics), nameof(BeginStage)),
                    new HarmonyMethod(typeof(GameRenderDiagnostics), nameof(EndStage)));
                _stages.Add(method, new Stage { Name = type.Name + "." + name });
            }
            catch (Exception ex) { _log($"Render diagnostics skipped {type.Name}.{name}: {ex.GetType().Name}"); }
        }

        private static void BeginStage(out long __state)
        { __state = _active != null ? Stopwatch.GetTimestamp() : 0; }

        private static void EndStage(MethodBase __originalMethod, long __state)
        {
            var active = _active;
            if (active == null || __state == 0 || !active._stages.TryGetValue(__originalMethod, out var stage)) return;
            stage.Ticks += Stopwatch.GetTimestamp() - __state;
            stage.Calls++;
        }

        private void SampleEngineTiming()
        {
            uint count = FrameTimingManager.GetLatestTimings((uint)_timings.Length, _timings);
            ulong newest = _lastTiming;
            for (int i = 0; i < count; i++)
            {
                var timing = _timings[i];
                if (timing.cpuTimePresentCalled <= _lastTiming || timing.gpuFrameTime <= 0 || timing.cpuFrameTime <= 0) continue;
                newest = Math.Max(newest, timing.cpuTimePresentCalled);
                _cpuSum += timing.cpuFrameTime;
                _gpuSum += timing.gpuFrameTime;
                _timingCount++;
            }
            _lastTiming = newest;
            FrameTimingManager.CaptureFrameTimings();
        }

        private void Finish(float now)
        {
            long threadEnd = MainThreadCpuTime();
            if (_framesUsed == 0) { Cancel(); return; }
            Array.Sort(_frames, 0, _framesUsed);
            float fps = _framesUsed / _frameSum;
            float p95 = _frames[Mathf.CeilToInt(_framesUsed * .95f) - 1];
            string timing = _timingCount > 0 ? $"CPU {_cpuSum / _timingCount:F2} ms, GPU {_gpuSum / _timingCount:F2} ms" : "CPU/GPU frame timing unavailable";
            string thread = _threadStart >= 0 && threadEnd >= _threadStart
                ? $"main thread CPU={(threadEnd - _threadStart) / 10000.0 / _framesUsed:F2} ms/frame ({(threadEnd - _threadStart) / 100000.0 / (now - _start):F0}% of one core)"
                : "main thread CPU unavailable";
            _log($"Render diagnostics: {fps:F1} FPS, P95 {p95:F2} ms, {_width}x{_height}, {_path}, model={_modelWasEnabled}, " +
                 $"vsync={_vsync}, cap={_cap}, frames={_framesUsed}, {thread}, {timing}.");
            foreach (var marker in _markers)
                if (marker.Samples > 0) _log($"Render marker {marker.Name}: {marker.Milliseconds / _framesUsed:F3} ms/frame, {marker.Samples} calls.");
            foreach (var stage in _stages.Values)
                if (stage.Calls > 0) _log($"Render stage {stage.Name}: {stage.Ticks * 1000.0 / Stopwatch.Frequency / _framesUsed:F3} ms/frame, {stage.Calls} calls.");
            Measurement = $"{fps:F1} FPS · P95 {p95:F1} ms · {_width}×{_height}";
            Cleanup();
            enabled = false;
        }

        private void Cancel()
        {
            Measurement = UiText.T("采样中断，请在同一场景重新测量", "Sample interrupted. Retry in the same scene.");
            Cleanup();
            enabled = false;
        }

        private void Cleanup()
        {
            _sampling = false;
            if (_active == this) _active = null;
            foreach (var marker in _markers) marker.Recorder.enabled = marker.WasEnabled;
            _markers.Clear();
            if (_harmony != null)
            {
                _harmony.UnpatchSelf();
                _harmony = null;
            }
            _stages.Clear();
        }

        private void OnDisable() => Cleanup();

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")]
        private static extern bool GetThreadTimes(IntPtr thread, out long creation, out long exit, out long kernel, out long user);
        private static long MainThreadCpuTime()
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor) return -1;
            return GetThreadTimes(GetCurrentThread(), out _, out _, out long kernel, out long user) ? kernel + user : -1;
        }
    }
}
#endif
