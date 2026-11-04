#if ANDROID_PORT
using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MikuPlayerReplacer
{
    /// <summary>
    /// Input for the Android build. The APK runs the Input System package with
    /// the legacy UnityEngine.Input backend disabled: Input.touchCount stays 0
    /// and the mouse APIs throw, so every touch and pointer read goes through
    /// the Input System here. The legacy calls remain as a fallback for a build
    /// that does have the old backend, which is also what the PC build uses.
    /// </summary>
    internal static class AndroidInput
    {
        private static bool _touchErrorLogged;
        private static bool _pointerErrorLogged;
        private static bool _touchesErrorLogged;

        /// <summary>Number of fingers currently on the screen.</summary>
        internal static int TouchCount()
        {
            try
            {
                Touchscreen screen = Touchscreen.current;
                if (screen == null)
                {
                    return Input.touchCount;
                }
                // A resting device has no primary touch pressed; stop after one
                // control read instead of walking all ten touches every frame.
                UnityEngine.InputSystem.Controls.TouchControl primary =
                    screen.primaryTouch;
                if (primary == null || primary.press == null || !primary.press.isPressed)
                {
                    return 0;
                }
                var touches = screen.touches;
                int count = touches.Count;
                int active = 0;
                for (int i = 0; i < count; i++)
                {
                    UnityEngine.InputSystem.Controls.TouchControl touch = touches[i];
                    if (touch != null && touch.press != null && touch.press.isPressed)
                    {
                        active++;
                    }
                }
                return active;
            }
            catch (Exception e)
            {
                if (!_touchErrorLogged)
                {
                    _touchErrorLogged = true;
                    LogWarning("Touch input unavailable: " + e.Message);
                }
                return 0;
            }
        }

        /// <summary>
        /// Positions of every finger currently down, in screen pixels, up to the
        /// buffer length. Returns the count. The PDA preview needs the second
        /// finger too: pinching is what zooms on a phone, and there is no wheel.
        /// </summary>
        internal static int Touches(Vector2[] buffer)
        {
            if (buffer == null || buffer.Length == 0)
            {
                return 0;
            }
            try
            {
                Touchscreen screen = Touchscreen.current;
                if (screen == null)
                {
                    return 0;
                }
                // Resting device: one control read instead of ten.
                UnityEngine.InputSystem.Controls.TouchControl primary =
                    screen.primaryTouch;
                if (primary == null || primary.press == null || !primary.press.isPressed)
                {
                    return 0;
                }
                var touches = screen.touches;
                int count = touches.Count;
                int found = 0;
                for (int i = 0; i < count && found < buffer.Length; i++)
                {
                    UnityEngine.InputSystem.Controls.TouchControl touch = touches[i];
                    if (touch == null || touch.press == null || !touch.press.isPressed)
                    {
                        continue;
                    }
                    buffer[found++] = touch.position.ReadValue();
                }
                return found;
            }
            catch (Exception e)
            {
                if (!_touchesErrorLogged)
                {
                    _touchesErrorLogged = true;
                    LogWarning("Multi-touch unavailable: " + e.Message);
                }
                return 0;
            }
        }

        /// <summary>
        /// Current pointer position in screen pixels plus whether it went down
        /// this frame. On a touch device the pointer is the primary touch.
        /// Returns false when no pointer can be read at all.
        /// </summary>
        internal static bool TryPointer(out Vector2 position, out bool pressed)
        {
            position = Vector2.zero;
            pressed = false;
            try
            {
                Pointer pointer = Pointer.current;
                if (pointer != null && pointer.position != null)
                {
                    position = pointer.position.ReadValue();
                    pressed = pointer.press != null && pointer.press.wasPressedThisFrame;
                    return true;
                }
                position = Input.mousePosition;
                pressed = Input.GetMouseButtonDown(0);
                return true;
            }
            catch (Exception e)
            {
                if (!_pointerErrorLogged)
                {
                    _pointerErrorLogged = true;
                    LogWarning("Pointer input unavailable: " + e.Message);
                }
                return false;
            }
        }

        private static void LogWarning(string message)
        {
            BepInEx.Logging.Logger.CreateLogSource("MMS").LogWarning(message);
        }
    }
}
#endif
