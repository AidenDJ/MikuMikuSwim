using UnityEngine;
#if ANDROID_PORT
using Il2CppInterop.Runtime;
#endif

namespace MikuPlayerReplacer
{
    /// <summary>
    /// GameObject construction that adds a RectTransform at creation time.
    /// IL2CPP interop takes an Il2CppSystem.Type array instead of System.Type,
    /// so the call cannot be shared verbatim between the two builds.
    /// </summary>
    internal static class MmsObjects
    {
        internal static GameObject NewRectObject(string name)
        {
#if ANDROID_PORT
            return new GameObject(name,
                new Il2CppSystem.Type[] { Il2CppType.Of<RectTransform>() });
#else
            return new GameObject(name, typeof(RectTransform));
#endif
        }

        /// <summary>
        /// Transform to RectTransform. A plain "(RectTransform)t" only works on
        /// Mono, where Transform.GetType() is the real component class. Under
        /// Il2CppInterop every component comes back as the wrapper named in the
        /// API signature, so a RectTransform-backed transform is still a
        /// UnityEngine.Transform object and the managed cast throws
        /// InvalidCastException. TryCast asks il2cpp for the native class.
        /// </summary>
        internal static RectTransform AsRect(Transform t)
        {
#if ANDROID_PORT
            return t == null ? null : t.TryCast<RectTransform>();
#else
            return t as RectTransform;
#endif
        }
    }
}
