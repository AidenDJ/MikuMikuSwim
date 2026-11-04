using System;
using UnityEngine;
using UnityEngine.Events;
#if ANDROID_PORT
using Il2CppInterop.Runtime;
#endif

namespace MikuPlayerReplacer
{
    /// <summary>
    /// IL2CPP interop emits UnityEngine delegate types (UnityAction,
    /// Camera.CameraCallback, ...) as classes, so a method group cannot be
    /// passed to an event or AddListener directly. These helpers produce the
    /// exact delegate type on both builds.
    /// </summary>
    internal static class MmsDelegates
    {
        public static UnityAction Act(Action action)
        {
#if ANDROID_PORT
            return DelegateSupport.ConvertDelegate<UnityAction>(action);
#else
            return () => action();
#endif
        }

        public static UnityAction<T> Act<T>(Action<T> action)
        {
#if ANDROID_PORT
            return DelegateSupport.ConvertDelegate<UnityAction<T>>(action);
#else
            return value => action(value);
#endif
        }

        public static Camera.CameraCallback CameraCallback(Action<Camera> action)
        {
#if ANDROID_PORT
            return DelegateSupport.ConvertDelegate<Camera.CameraCallback>(action);
#else
            return camera => action(camera);
#endif
        }
    }
}
