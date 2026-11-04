using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace MikuPlayerReplacer
{
    /// <summary>
    /// Guards for third-party mods whose exceptions land inside the game's own
    /// player / equipment event chain.
    ///
    /// Subnautica restores worn gear one item at a time through
    /// Equipment.AddItem -> SendEquipmentEvent -> NotifyEquip -> onEquip. Every
    /// subscriber on that chain runs inside the restore loop, so a single
    /// NullReferenceException in a foreign handler aborts the loop and the
    /// remaining gear is simply never restored; the same broken chain is why
    /// nothing can be equipped afterwards. MMS never needs those handlers, so the
    /// cheapest compatibility fix is to stop the known ones from throwing.
    ///
    /// Everything here is reflection only: MMS does not reference either mod, so
    /// the guards are installed when the types are found and stay dormant when
    /// they are not.
    /// </summary>
    internal static class CompatShims
    {
        private const BindingFlags AnyStatic =
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        private static ManualLogSource _log;
        private static Harmony _harmony;
        private static ConfigEntry<bool> _enabled;
        private static bool _hooked;
        private static bool _reported;
        private static readonly HashSet<string> _installed = new HashSet<string>();
        private static readonly HashSet<string> _suppressed = new HashSet<string>();
        private static readonly Dictionary<Type, FieldInfo> _fieldCache =
            new Dictionary<Type, FieldInfo>();
        private static readonly Dictionary<MethodBase, Func<object, bool>> _checks =
            new Dictionary<MethodBase, Func<object, bool>>();

        internal static int InstalledCount
        {
            get { return _installed.Count; }
        }

        /// <summary>Called from the plugin's Awake, after its own patches.</summary>
        internal static void Install(ManualLogSource log, ConfigFile config, Harmony harmony,
            Action markConfigDirty)
        {
            if (log == null || config == null || harmony == null)
            {
                return;
            }

            _log = log;
            _harmony = harmony;
            _enabled = config.Bind(
                "Compatibility", "ForeignModGuards", true,
                "Keep known third-party mods (SuitLib, The Prototype) from throwing inside the "
                + "game's equipment / suit event chain. Those exceptions abort the save-restore "
                + "loop, which is what makes worn gear disappear on load and blocks equipping "
                + "anything afterwards. MMS only suppresses the exception; it never changes what "
                + "the other mod does. Turn off to see the original exceptions in the log.");

            // The plugin turns SaveOnConfigSet off, so a freshly bound entry is
            // written only when something else marks the file dirty.
            if (markConfigDirty != null)
            {
                markConfigDirty();
            }

            if (!_enabled.Value)
            {
                _log.LogInfo("Compatibility guards disabled by config.");
                return;
            }

            // Plugins load in file order, so a dependency of the other mod may be
            // patched already while its own assembly is still loading. Retry on
            // every assembly load.
            if (!_hooked)
            {
                _hooked = true;
                AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
            }
            TryInstallAll();

            if (!_reported)
            {
                _reported = true;
                if (_installed.Count == 0)
                {
                    _log.LogInfo("Compatibility guards armed; no known conflicting mod loaded yet.");
                }
                else
                {
                    _log.LogInfo("Compatibility guards installed for: "
                        + string.Join(", ", new List<string>(_installed).ToArray()));
                }
            }
        }

        private static void OnAssemblyLoad(object sender, AssemblyLoadEventArgs e)
        {
            TryInstallAll();
        }

        // ------------------------------------------------------------------
        // installation
        // ------------------------------------------------------------------

        private static void TryInstallAll()
        {
            if (_harmony == null || _enabled == null || !_enabled.Value)
            {
                return;
            }

            // Prototype: the gloves manager runs on every quick-slot / equip event.
            Type gloves = FindType("PrototypeSubMod.PrecursorWearables.PropulsionGlovesManager");
            if (gloves != null)
            {
                PatchGuard(gloves, "UpdateToolActive", GuardPropulsionGloves);
                PatchGuard(gloves, "Update", GuardPropulsionGloves);
            }

            // Prototype: the suit manager writes emission channels on the same event.
            Type suit = FindType("PrototypeSubMod.PrecursorWearables.PrecursorSuitManager");
            if (suit != null)
            {
                PatchFinalizer(suit, "OnEquippedSuitChanged");
                PatchFinalizer(suit, "Update");
            }

            // Prototype: uGUI_PDA.Initialize runs from PDA.get_ui() inside
            // Player.Awake. Its Initialize postfix adds the transmission tab with
            // Dictionary.Add, which throws "an item with the same key has already
            // been added" whenever the PDA has been initialized once already - and
            // that exception escapes straight through Player.Awake, skipping the
            // rest of the player's initialisation.
            Type protoPda = FindType("PrototypeSubMod.Patches.uGUI_PDA_Patches");
            if (protoPda != null)
            {
                PatchFinalizer(protoPda, "Initialize_Postfix");
                PatchFinalizer(protoPda, "Start_Postfix");
                PatchFinalizer(protoPda, "OpenTab_Prefix");
            }

            // SuitLib (a hard dependency of The Prototype): prefix + postfix on the
            // player's own startup and equipment events.
            Type suitLibPlayer = FindType("SuitLib.Patches.Player_Patches");
            if (suitLibPlayer != null)
            {
                PatchFinalizer(suitLibPlayer, "Start");
                PatchFinalizer(suitLibPlayer, "EquipmentChanged_Patch");
                PatchFinalizer(suitLibPlayer, "HasReinforcedSuit_Patch");
                PatchFinalizer(suitLibPlayer, "HasReinforcedGloves_Patch");
            }
        }

        private static void PatchGuard(Type type, string method, Func<object, bool> ready)
        {
            if (!CanPatch(type, method))
            {
                return;
            }

            try
            {
                MethodInfo target = AccessTools.Method(type, method);
                MethodInfo prefix = AccessTools.Method(typeof(CompatShims), "ForeignPrefix");
                MethodInfo finalizer = AccessTools.Method(typeof(CompatShims), "ForeignFinalizer");
                if (target == null || prefix == null || finalizer == null)
                {
                    return;
                }

                _checks[target] = ready;
                _harmony.Patch(target,
                    prefix: new HarmonyMethod(prefix),
                    finalizer: new HarmonyMethod(finalizer));
                MarkInstalled(type, method);
            }
            catch (Exception e)
            {
                _log.LogWarning("Compatibility guard for " + type.Name + "." + method
                    + " could not be installed: " + e.Message);
            }
        }

        private static void PatchFinalizer(Type type, string method)
        {
            if (!CanPatch(type, method))
            {
                return;
            }

            try
            {
                MethodInfo target = AccessTools.Method(type, method);
                MethodInfo finalizer = AccessTools.Method(typeof(CompatShims), "ForeignFinalizer");
                if (target == null || finalizer == null)
                {
                    return;
                }

                _harmony.Patch(target, finalizer: new HarmonyMethod(finalizer));
                MarkInstalled(type, method);
            }
            catch (Exception e)
            {
                _log.LogWarning("Compatibility guard for " + type.Name + "." + method
                    + " could not be installed: " + e.Message);
            }
        }

        private static bool CanPatch(Type type, string method)
        {
            string key = type.FullName + "." + method;
            if (_installed.Contains(key))
            {
                return false;
            }
            MethodInfo m = AccessTools.Method(type, method);
            if (m == null)
            {
                return false;
            }
            if (m.IsAbstract || m.ContainsGenericParameters)
            {
                _installed.Add(key);
                return false;
            }
            return true;
        }

        private static void MarkInstalled(Type type, string method)
        {
            string key = type.FullName + "." + method;
            if (_installed.Add(key))
            {
                _log.LogInfo("Compatibility guard: " + key);
            }
        }

        private static Type FindType(string name)
        {
            Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < all.Length; i++)
            {
                Type t = null;
                try
                {
                    t = all[i].GetType(name, false);
                }
                catch (Exception)
                {
                }
                if (t != null)
                {
                    return t;
                }
            }
            return null;
        }

        // ------------------------------------------------------------------
        // guards
        // ------------------------------------------------------------------

        /// <summary>Skips a foreign method while its own fields are still null.</summary>
        private static bool ForeignPrefix(object __instance, MethodBase __originalMethod)
        {
            Func<object, bool> check;
            if (!_enabled.Value || __originalMethod == null
                || !_checks.TryGetValue(__originalMethod, out check) || check == null)
            {
                return true;
            }
            try
            {
                return check(__instance);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Swallows a foreign exception so it cannot abort the caller.</summary>
        private static Exception ForeignFinalizer(Exception __exception, MethodBase __originalMethod)
        {
            if (__exception == null)
            {
                return null;
            }

            string key = Describe(__originalMethod);
            if (_suppressed.Add(key))
            {
                _log.LogWarning("Compatibility guard suppressed " + key + ": "
                    + __exception.GetType().Name + ": " + __exception.Message
                    + " (reported once)");
            }
            return null;
        }

        private static string Describe(MethodBase method)
        {
            if (method == null)
            {
                return "an unknown method";
            }
            return method.DeclaringType != null
                ? method.DeclaringType.FullName + "." + method.Name
                : method.Name;
        }

        private static bool GuardPropulsionGloves(object instance)
        {
            if (instance == null)
            {
                return false;
            }
            // suitManager is assigned in the manager's own Start coroutine; the
            // save-restore window sits before it. Both are plain private fields.
            if (FieldIsNull(instance, "suitManager"))
            {
                return false;
            }
            if (Player.main == null || Player.main.armsController == null)
            {
                return false;
            }
            return true;
        }

        private static bool FieldIsNull(object instance, string fieldName)
        {
            if (instance == null)
            {
                return true;
            }

            Type type = instance.GetType();
            FieldInfo field;
            if (!_fieldCache.TryGetValue(type, out field))
            {
                field = AccessTools.Field(type, fieldName);
                _fieldCache[type] = field;
            }
            if (field == null)
            {
                return false;
            }
            return field.GetValue(instance) == null;
        }

        // ------------------------------------------------------------------
        // diagnostics
        // ------------------------------------------------------------------

        /// <summary>
        /// HarmonyX cannot compile a patch when the game path contains non-ASCII
        /// characters: MonoMod throws "String conversion error: Illegal byte
        /// sequence encounted in the input" while building the patched method, so
        /// every patch of every mod fails silently. Worth saying out loud, because
        /// the symptom looks like a broken mod rather than a broken path.
        /// </summary>
        internal static void ReportPathRisk(ManualLogSource log, bool patchesFailed)
        {
            string root = null;
            try
            {
                root = Paths.GameRootPath;
            }
            catch (Exception)
            {
            }
            if (string.IsNullOrEmpty(root))
            {
                return;
            }

            bool ascii = true;
            for (int i = 0; i < root.Length; i++)
            {
                if (root[i] > 127)
                {
                    ascii = false;
                    break;
                }
            }
            if (ascii)
            {
                return;
            }

            if (patchesFailed)
            {
                log.LogError("The game path contains non-ASCII characters (" + root
                    + "). Harmony cannot compile patches on such a path - MonoMod throws "
                    + "\"String conversion error: Illegal byte sequence encounted in the input\" "
                    + "and every patch of every mod fails, so MMS does nothing at all. "
                    + "Move the game to a path that is plain ASCII, or run it through a "
                    + "directory junction with an ASCII name.");
            }
            else
            {
                log.LogInfo("Game path contains non-ASCII characters (" + root
                    + "). Patches installed, but keep an ASCII-only path: HarmonyX is known "
                    + "to fail on non-ASCII paths.");
            }
        }
    }
}
