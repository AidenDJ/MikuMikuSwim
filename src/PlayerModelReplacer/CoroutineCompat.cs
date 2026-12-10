using System.Collections;
using UnityEngine;

namespace MikuPlayerReplacer
{
    public sealed partial class MikuPlayerReplacerPlugin
    {
        /// <summary>
        /// Starts a managed coroutine on the plugin. Under IL2CPP the engine's
        /// MonoBehaviour only exposes <c>StartCoroutine(string)</c>, so BepInEx's
        /// <c>StartCoroutine(IEnumerator)</c> wrapper is called explicitly instead
        /// of relying on extension-method lookup.
        /// </summary>
        private Coroutine RunCoroutine(IEnumerator routine)
        {
#if ANDROID_PORT
            return BepInEx.Unity.IL2CPP.Utils.MonoBehaviourExtensions.StartCoroutine(this, routine);
#else
            return StartCoroutine(routine);
#endif
        }
    }
}
