#if ANDROID_PORT
using System;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MikuPlayerReplacer
{
    /// <summary>
    /// The console's home on the phone build: one extra row in the pause menu,
    /// right next to Save. A gesture has to be learned and on a touchscreen it
    /// also has to dodge the game's own two-thumb controls; the pause menu is
    /// already the place every player looks for "settings for this mod", and it
    /// is reachable without leaving the game.
    ///
    /// The row is a copy of the menu's own Save button, so it inherits the
    /// game's font, colours and layout instead of hand-drawn uGUI that would
    /// look foreign on this screen.
    /// </summary>
    internal static class AndroidPauseMenu
    {
        private const string ButtonName = "MMS_ConsoleButton";

        private static Button _button;
        private static bool _loggedFailure;

        internal static void Install(IngameMenu menu)
        {
            if (menu == null)
            {
                return;
            }
            // The menu is rebuilt with each scene, so a destroyed button means
            // this is a new instance and the row has to go in again.
            if (_button != null)
            {
                return;
            }
            try
            {
                Button template = menu.saveButton;
                if (template == null)
                {
                    LogOnce("Pause menu: no save button to copy; console row not added.");
                    return;
                }
                Transform parent = template.transform.parent;
                if (parent == null)
                {
                    LogOnce("Pause menu: save button has no parent; console row not added.");
                    return;
                }

                GameObject clone = UnityEngine.Object.Instantiate(template.gameObject,
                    parent, false);
                clone.name = ButtonName;
                clone.SetActive(true);

                // The caption is rewritten below; any binding component on the
                // copy would localise it straight back on the next update.
                MonoBehaviour[] behaviours =
                    clone.GetComponentsInChildren<MonoBehaviour>(true);
                for (int i = 0; i < behaviours.Length; i++)
                {
                    MonoBehaviour behaviour = behaviours[i];
                    if (behaviour == null)
                    {
                        continue;
                    }
                    string type = behaviour.GetType().Name;
                    if (type.IndexOf("Binding", StringComparison.Ordinal) >= 0
                        || type.IndexOf("Localiz", StringComparison.Ordinal) >= 0)
                    {
                        UnityEngine.Object.Destroy(behaviour);
                    }
                }

                Button button = clone.GetComponent<Button>();
                if (button == null)
                {
                    LogOnce("Pause menu: the copied row has no Button; console row not added.");
                    return;
                }
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(MmsDelegates.Act(OnClicked));

                TMP_Text caption = clone.GetComponentInChildren<TMP_Text>(true);
                if (caption != null)
                {
                    caption.text = UiText.T("MMS 控制台", "MMS Console");
                }

                _button = button;
                Log("Pause menu: console row added under '" + Path(parent)
                    + "' (template '" + template.gameObject.name
                    + "' active=" + template.gameObject.activeSelf
                    + ", caption " + (caption != null ? "yes" : "no") + ").");
            }
            catch (Exception e)
            {
                LogOnce("Pause menu: could not add the console row: " + e.Message);
            }
        }

        private static void OnClicked()
        {
            // Closing the menu first keeps a tap from reaching the pause UI
            // behind the console, and hands the screen back to the game.
            try
            {
                IngameMenu menu = IngameMenu.main;
                if (menu != null)
                {
                    menu.Close();
                }
            }
            catch (Exception e)
            {
                Log("Pause menu: could not close the menu: " + e.Message);
            }
            AndroidConsole.Open();
        }

        private static string Path(Transform transform)
        {
            try
            {
                string path = transform.name;
                Transform parent = transform.parent;
                int guard = 0;
                while (parent != null && guard < 8)
                {
                    path = parent.name + "/" + path;
                    parent = parent.parent;
                    guard++;
                }
                return path;
            }
            catch (Exception)
            {
                return "?";
            }
        }

        private static void Log(string message)
        {
            BepInEx.Logging.Logger.CreateLogSource("MMS").LogInfo(message);
        }

        private static void LogOnce(string message)
        {
            if (_loggedFailure)
            {
                return;
            }
            _loggedFailure = true;
            BepInEx.Logging.Logger.CreateLogSource("MMS").LogWarning(message);
        }
    }

    /// <summary>
    /// The pause menu builds its rows from serialized fields in Awake, so this
    /// runs after the original and the Save button is already wired.
    /// </summary>
    [HarmonyPatch(typeof(IngameMenu), "Awake")]
    internal static class InGameMenuAwakePatch
    {
        [HarmonyPostfix]
        private static void Postfix(IngameMenu __instance)
        {
            AndroidPauseMenu.Install(__instance);
        }
    }
}
#endif
