#if ANDROID_PORT
using System;
using System.IO;
using BepInEx;
using UnityEngine;

namespace MikuPlayerReplacer
{
    // Touch has no F5, so the camera view gets a gesture: THREE fingers held
    // down for 0.8 s. Two fingers used to cycle the view, which was wrong for
    // this game - the phone build is played with two thumbs, so every ordinary
    // press of the move stick and the look area started the countdown and the
    // view flipped mid-swim. Three fingers are not part of play, and the hold
    // (rather than a tap) keeps the view from flipping when a third finger
    // brushes the screen during a normal two-thumb sequence.
    //
    // The console has no gesture any more: it lives in the pause menu now (see
    // AndroidPauseMenu.cs), where it is discoverable and cannot collide with
    // the game's controls.
    public sealed partial class MikuPlayerReplacerPlugin
    {
        private const float TouchHoldSeconds = 0.8f;

        private bool _touchGestureActive;
        private bool _touchGestureFired;
        private float _touchGestureSince;

        // The gesture asks for the finger count every frame, and reading it walks
        // the Input System touch controls. Read it once per frame and keep it.
        private int _fingers;
        private int _fingersFrame = -1;
        private bool _loggedMultiTouch;

        private int Fingers()
        {
            int frame = Time.frameCount;
            if (frame != _fingersFrame)
            {
                _fingersFrame = frame;
                _fingers = AndroidInput.TouchCount();
                // One line the first time two or more fingers are seen: with it a
                // log tells apart "the gesture never fired" from "multitouch never
                // reached the Input System", which is otherwise indistinguishable
                // from a phone where the gesture simply did nothing.
                if (!_loggedMultiTouch && _fingers >= 2)
                {
                    _loggedMultiTouch = true;
                    Logger.LogInfo("Multitouch visible to the Input System ("
                        + _fingers + " fingers).");
                }
            }
            return _fingers;
        }

        private void HandleTouchShortcut()
        {
            int fingers = Fingers();
            if (fingers >= 3)
            {
                if (!_touchGestureActive)
                {
                    _touchGestureActive = true;
                    _touchGestureFired = false;
                    _touchGestureSince = Time.unscaledTime;
                }
                else if (!_touchGestureFired
                    && Time.unscaledTime - _touchGestureSince >= TouchHoldSeconds)
                {
                    // Fire while the fingers are still down, and remember it, so
                    // the lift that ends the hold cannot count as a second one.
                    _touchGestureFired = true;
                    CycleCameraView();
                }
            }
            else if (_touchGestureActive)
            {
                // Short three-finger taps do nothing: an accidental third
                // contact should not change the view at all.
                _touchGestureActive = false;
                _touchGestureFired = false;
            }
        }

        // ---- test hooks -------------------------------------------------------
        // adb cannot find a uGUI button and this build has no keyboard, so two
        // files next to the plugin DLL drive the parts a test run needs:
        //   debug.open-console  the console opens by itself
        //   debug.asset-gc      one Resources.UnloadUnusedAssets right now
        //                       (the call behind the game's
        //                       "PerformGarbageAndAssetCollection" log line)
        //   debug.pda-preview   the PDA model page opens by itself
        //   debug.preview-probe the next few preview frames are read back and
        //                       logged as pixel statistics
        // Each fires once per appearance, so deleting and recreating the file
        // repeats it. With none of the files present nothing happens.
        private string _debugDir;
        private bool _debugConsoleSeen;
        private bool _debugGcSeen;
        private bool _debugPdaSeen;
        private bool _debugProbeSeen;
        private float _debugNextPoll;

        private void HandleDebugFiles()
        {
            if (_debugDir == null)
            {
                try
                {
                    string dir = Path.Combine(Paths.PluginPath, "PlayerModelReplacer");
                    if (Directory.Exists(dir))
                    {
                        _debugDir = dir;
                    }
                }
                catch (Exception)
                {
                }
                if (_debugDir == null)
                {
                    return;
                }
            }
            float now = Time.unscaledTime;
            if (now < _debugNextPoll)
            {
                return;
            }
            _debugNextPoll = now + 1f;

            if (!DebugFileExists("debug.open-console"))
            {
                _debugConsoleSeen = false;
            }
            else if (!_debugConsoleSeen && _built)
            {
                _debugConsoleSeen = true;
                Logger.LogInfo("Debug console: opening without the pause menu.");
                AndroidConsole.Open();
            }

            if (!DebugFileExists("debug.asset-gc"))
            {
                _debugGcSeen = false;
            }
            else if (!_debugGcSeen)
            {
                _debugGcSeen = true;
                Logger.LogInfo("Debug: Resources.UnloadUnusedAssets with the model "
                    + (_built ? "worn." : "torn down."));
                Resources.UnloadUnusedAssets();
            }

            if (!DebugFileExists("debug.pda-preview"))
            {
                _debugPdaSeen = false;
            }
            else if (!_debugPdaSeen && _built)
            {
                _debugPdaSeen = true;
                Logger.LogInfo("Debug: opening the PDA model page.");
                MikuPlayerReplacerPlugin plugin = MikuPlayerReplacerPlugin.InstanceBox;
                if (plugin != null)
                {
                    plugin.OpenModelTab();
                }
            }

            if (!DebugFileExists("debug.preview-probe"))
            {
                _debugProbeSeen = false;
            }
            else if (!_debugProbeSeen)
            {
                _debugProbeSeen = true;
                Logger.LogInfo("Debug: reading the next preview frames back.");
                PdaModelTab.PreviewProbeCount = 12;
            }
        }

        private bool DebugFileExists(string name)
        {
            try
            {
                return File.Exists(Path.Combine(_debugDir, name));
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
#endif
