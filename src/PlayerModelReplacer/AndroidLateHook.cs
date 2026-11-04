#if ANDROID_PORT
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace MikuPlayerReplacer
{
    /// <summary>
    /// One frame slot for the second retarget pass on Android.
    ///
    /// The PC build takes the slot from
    /// <see cref="LateRetargetHost"/>'s LateUpdate, ordered after everything else
    /// with [DefaultExecutionOrder], or from Camera.onPreCull for the builds where
    /// the attribute cannot be applied. Neither works here: the mobile build
    /// renders through URP (GraphicsSettings.m_CustomRenderPipeline points at a
    /// UniversalRenderPipelineAsset), and a Scriptable Render Pipeline never fires
    /// the Camera.onPreCull/onPreRender/onPostRender events - the callbacks simply
    /// stay at zero for a whole session.
    ///
    /// RenderPipelineManager.DoRenderLoop_Internal is native's entry into the
    /// render loop for an SRP: it runs once per frame, on the main thread, after
    /// every LateUpdate (FinalIK's arm aiming included) and before the cameras are
    /// culled. A prefix there is the SRP equivalent of onPreCull.
    /// </summary>
    internal static class AndroidLateTick
    {
        private static int _frame = -1;
        private static string _driver;

        internal static void Run(string driver)
        {
            int frame = Time.frameCount;
            if (frame == _frame)
            {
                return;
            }
            _frame = frame;
            if (_driver != driver)
            {
                _driver = driver;
                BepInEx.Logging.Logger.CreateLogSource("MMS").LogInfo(
                    "Late pass now driven by " + driver + " (frame " + frame
                    + ", thread " + System.Threading.Thread.CurrentThread.ManagedThreadId + ").");
            }
            bool probe = PerformanceProbe.Enabled;
            if (probe)
            {
                PerformanceProbe.BeginFrame();
            }
            try
            {
                MikuPlayerReplacerPlugin.PumpLate();
            }
            catch (System.Exception e)
            {
                BepInEx.Logging.Logger.CreateLogSource("MMS").LogError("Late pass failed: " + e);
            }
            if (probe)
            {
                PerformanceProbe.MarkLate();
            }
            try
            {
                MikuPlayerReplacerPlugin.ProtectFirstPersonCamera(Camera.main);
            }
            catch (System.Exception e)
            {
                BepInEx.Logging.Logger.CreateLogSource("MMS").LogError(
                    "First-person camera protection failed: " + e);
            }
            if (probe)
            {
                PerformanceProbe.EndFrame();
            }
        }

        [HarmonyPatch(typeof(RenderPipelineManager), "DoRenderLoop_Internal")]
        internal static class RenderLoopPatch
        {
            [HarmonyPrefix]
            private static void Prefix()
            {
                Run("render loop");
            }
        }
    }

    /// <summary>
    /// Frame cost of the mod on the phone, for the "Debug / PerformanceLog"
    /// switch. Reports the whole late pass, the first-person camera pass, frame
    /// rate and GC activity every five seconds. Off by default: the timers are
    /// cheap but the log lines are not meant for normal play.
    /// </summary>
    internal static class PerformanceProbe
    {
        private static readonly System.Diagnostics.Stopwatch Watch =
            new System.Diagnostics.Stopwatch();
        private static readonly System.Diagnostics.Stopwatch SectionWatch =
            new System.Diagnostics.Stopwatch();
        private static float _pumpSum;
        private static float _pumpWorst;
        private static float _lateSum;
        private static float _lateWorst;
        private static float _protectSum;
        private static float _frameSum;
        private static int _frames;
        private static float _nextReport;
        private static int _lastGc;

        internal static bool Enabled
        {
            get { return MikuPlayerReplacerPlugin.PerformanceLogEnabled; }
        }

        // ---- per-section split ------------------------------------------------
        // The two totals (pump, late) do not say which step inside them is
        // expensive. These slots split the same interval further so a single log
        // line names the offender. Slot numbers are the constants below.
        internal const int Tick = 0;
        internal const int FirstPass = 1;
        internal const int Shell = 2;
        internal const int Head = 3;
        internal const int Held = 4;
        internal const int Cloth = 5;
        internal const int View = 6;
        internal const int Tail = 7;
        internal const int Coll = 8;
        internal const int Pose = 9;
        internal const int Delta = 10;
        internal const int Write = 11;
        internal const int Gap = 12;
        private const int SlotCount = 13;
        private static readonly string[] SlotNames =
            { "tick", "first", "shell", "head", "held", "cloth", "view", "tail",
              "coll", "pose", "delta", "write", "gap" };
        private static readonly float[] SlotSum = new float[SlotCount];
        private static readonly float[] SlotWorst = new float[SlotCount];

        // Volume counters: the section timers say how long a phase takes, these
        // say how many collision samples and collider tests produced it, i.e.
        // the cost of one unit of work. Without that pair of numbers an
        // optimisation is guesswork: a phase can be slow because it runs too
        // many samples or because one sample is expensive.
        private static int _workSamples;
        private static int _workTests;

        internal static void AddWork(int tests)
        {
            if (!Enabled)
            {
                return;
            }
            _workSamples++;
            _workTests += tests;
        }

        /// <summary>Timestamp for measuring a sub-phase that is entered several times a frame.</summary>
        internal static long Stamp()
        {
            return Enabled ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
        }

        internal static float Since(long stamp)
        {
            if (stamp == 0L)
            {
                return 0f;
            }
            return (float)((System.Diagnostics.Stopwatch.GetTimestamp() - stamp)
                * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        }

        internal static void Add(int slot, float ms)
        {
            if (!Enabled || slot < 0 || slot >= SlotCount)
            {
                return;
            }
            SlotSum[slot] += ms;
            if (ms > SlotWorst[slot])
            {
                SlotWorst[slot] = ms;
            }
        }

        internal static void Split(int slot)
        {
            if (!Enabled)
            {
                return;
            }
            float ms = (float)SectionWatch.Elapsed.TotalMilliseconds;
            if (slot >= 0 && slot < SlotCount)
            {
                SlotSum[slot] += ms;
                if (ms > SlotWorst[slot])
                {
                    SlotWorst[slot] = ms;
                }
            }
            SectionWatch.Reset();
            SectionWatch.Start();
        }

        internal static void BeginFrame()
        {
            Watch.Reset();
            Watch.Start();
            SectionWatch.Reset();
            SectionWatch.Start();
        }

        /// <summary>
        /// Start of the first pass: the plugin's Tick plus FrameLate, both driven
        /// from Player.LateUpdate. That work happens outside the late slot, so
        /// without its own timer it would be invisible in the report.
        /// </summary>
        internal static void BeginPump()
        {
            Watch.Reset();
            Watch.Start();
            SectionWatch.Reset();
            SectionWatch.Start();
        }

        internal static void MarkPump()
        {
            float pump = (float)Watch.Elapsed.TotalMilliseconds;
            _pumpSum += pump;
            if (pump > _pumpWorst)
            {
                _pumpWorst = pump;
            }
            Watch.Reset();
            Watch.Start();
        }

        internal static void MarkLate()
        {
            float late = (float)Watch.Elapsed.TotalMilliseconds;
            _lateSum += late;
            if (late > _lateWorst)
            {
                _lateWorst = late;
            }
            Watch.Reset();
            Watch.Start();
        }

        internal static void EndFrame()
        {
            Watch.Stop();
            _protectSum += (float)Watch.Elapsed.TotalMilliseconds;
            _frameSum += Time.unscaledDeltaTime * 1000f;
            _frames++;
            if (Time.unscaledTime < _nextReport)
            {
                return;
            }
            _nextReport = Time.unscaledTime + 5f;
            if (_frames == 0)
            {
                return;
            }
            long heap = System.GC.GetTotalMemory(false);
            int gc = System.GC.CollectionCount(0);
            // The sections are split twice per frame (once per pass); the sums are
            // per-frame totals across both passes, so divide by frames, not marks.
            System.Text.StringBuilder sections = new System.Text.StringBuilder();
            for (int i = 0; i < SlotCount; i++)
            {
                if (SlotSum[i] <= 0f)
                {
                    continue;
                }
                sections.Append(' ').Append(SlotNames[i]).Append('=')
                    .Append((SlotSum[i] / _frames).ToString("F1"))
                    .Append('(').Append(SlotWorst[i].ToString("F1")).Append(')');
                SlotSum[i] = 0f;
                SlotWorst[i] = 0f;
            }
            BepInEx.Logging.Logger.CreateLogSource("MMS").LogInfo(
                "PERF fps=" + (1000f / Mathf.Max(0.0001f, _frameSum / _frames)).ToString("F1")
                + " frame=" + (_frameSum / _frames).ToString("F1") + "ms"
                + " pump=" + (_pumpSum / _frames).ToString("F1") + "ms"
                + "(max " + _pumpWorst.ToString("F1") + ")"
                + " late=" + (_lateSum / _frames).ToString("F1") + "ms"
                + "(max " + _lateWorst.ToString("F1") + ")"
                + " cam=" + (_protectSum / _frames).ToString("F2") + "ms"
                + " gc0=+" + (gc - _lastGc)
                + " heap=" + (heap / (1024 * 1024)) + "MB"
                + " smp=" + (_workSamples / _frames) + "/" + (_workTests / _frames) + "t"
                + sections);
            _pumpSum = 0f;
            _pumpWorst = 0f;
            _lateSum = 0f;
            _lateWorst = 0f;
            _protectSum = 0f;
            _frameSum = 0f;
            _workSamples = 0;
            _workTests = 0;
            _frames = 0;
            _lastGc = gc;
        }
    }
}
#endif
