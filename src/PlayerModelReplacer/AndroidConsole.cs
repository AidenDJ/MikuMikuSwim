#if ANDROID_PORT
using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MikuPlayerReplacer
{
    /// <summary>
    /// The console for the mobile build. The PC console is IMGUI, which does not
    /// work here for two reasons: the APK runs the Input System package with the
    /// legacy backend disabled, so IMGUI never receives an event and nothing is
    /// clickable; and its sizes are fixed pixels written for a 1080p desktop, so
    /// on a 2400x1080 phone the window and its 15 px text are unreadably small.
    ///
    /// This is the same set of actions drawn with uGUI behind a CanvasScaler and
    /// hit-tested against the Input System pointer, the same way the first-run
    /// notice handles its clicks. The PC build never compiles this file.
    /// </summary>
    internal static class AndroidConsole
    {
        private static ConsoleHost _host;
        private static bool _open;

        internal static bool IsOpen
        {
            get { return _open; }
        }

        internal static void EnsureHost()
        {
            if (_host != null)
            {
                return;
            }
            try
            {
                GameObject go = new GameObject("MMS_AndroidConsole");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _host = go.AddComponent<ConsoleHost>();
            }
            catch (Exception e)
            {
                _host = null;
                LogWarning("Could not create the console: " + e.Message);
            }
        }

        internal static void Toggle()
        {
            if (_open)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        internal static void Open()
        {
            EnsureHost();
            if (_host == null || _open)
            {
                return;
            }
            _open = true;
            _host.Show();
            LogInfo("Console opened.");
        }

        internal static void Close()
        {
            if (!_open)
            {
                return;
            }
            _open = false;
            LogInfo("Console closed.");
            if (_host != null)
            {
                _host.Hide();
            }
        }

        private static void LogInfo(string message)
        {
            BepInEx.Logging.Logger.CreateLogSource("MMS").LogInfo(message);
        }

        private static void LogWarning(string message)
        {
            BepInEx.Logging.Logger.CreateLogSource("MMS").LogWarning(message);
        }
    }

    /// <summary>
    /// Builds the panel once and keeps it in the scene. Touches are read through
    /// <see cref="AndroidInput"/> and hit-tested against the control rectangles;
    /// nothing goes through the game's EventSystem, which is scoped to its own
    /// input group and would not deliver clicks to this canvas.
    /// </summary>
    internal sealed class ConsoleHost : MonoBehaviour
    {
        private static readonly Color Accent = new Color(0.35f, 0.85f, 0.87f);
        private static readonly Color BodyColor = new Color(0.85f, 0.92f, 0.94f);
        private static readonly Color DimColor = new Color(0.60f, 0.70f, 0.72f);
        private static readonly Color PanelColor = new Color(0.035f, 0.085f, 0.11f, 0.98f);
        private static readonly Color RowColor = new Color(0.07f, 0.16f, 0.20f, 1f);
        private static readonly Color ButtonColor = new Color(0.075f, 0.30f, 0.34f, 1f);
        private static readonly Color ButtonAltColor = new Color(0.12f, 0.22f, 0.26f, 1f);

        // Sizes are in CanvasScaler reference units (1920x1080, match 0.5). On a
        // 2400x1080 phone that is ~1.12 px per unit, i.e. one unit is smaller
        // than a dp, so every label here is deliberately 2x the desktop IMGUI
        // sizes (15-17) to stay readable at arm's length. All of these numbers
        // are in PrewarmUiFont's size list - a dynamic font rasterises per size
        // and an unlisted one would stall the first open.
        private const int TitleSize = 40;
        private const int BodySize = 32;
        private const int StatusSize = 28;
        private const int ButtonSize = 32;
        private const int HintSize = 26;

        private const float PanelWidth = 1080f;
        private const float PanelHeight = 780f;

        private GameObject _root;
        private Canvas _canvas;
        private bool _scaleLogged;
        private TextMeshProUGUI _status;
        private TextMeshProUGUI _model;
        private TextMeshProUGUI _masterLabel;
        private Image _masterCheck;
        private Image _muteCheck;
        private Image _autoBg;
        private Image _chineseBg;
        private Image _englishBg;

        private RectTransform _masterRow;
        private RectTransform _muteRow;
        private RectTransform _autoButton;
        private RectTransform _chineseButton;
        private RectTransform _englishButton;
        private RectTransform _openPageButton;
        private RectTransform _rebuildButton;
        private RectTransform _closeButton;

        internal void Show()
        {
            if (_root == null)
            {
                Build();
            }
            if (_root == null)
            {
                return;
            }
            _root.SetActive(true);
            EnsureConsoleFont();
            Refresh();
            if (!_scaleLogged && _canvas != null)
            {
                _scaleLogged = true;
                LogInfo("Console shown: screen " + Screen.width + "x" + Screen.height
                    + ", scale " + _canvas.scaleFactor.ToString("F2")
                    + ", panel " + (PanelWidth * _canvas.scaleFactor).ToString("F0")
                    + "x" + (PanelHeight * _canvas.scaleFactor).ToString("F0") + " px.");
                LogTextCoverage();
            }
        }

        /// <summary>
        /// One line that says whether the labels can actually be drawn. A missing
        /// glyph is silent at runtime - the label keeps its rect, the panel keeps
        /// its size, and only the text is gone - so a box count over the real
        /// strings is the only way to tell that apart from a layout bug without a
        /// screenshot. Measured on the HONOR 30 Lite: 13 labels, 0 missing, with
        /// the font chosen by coverage; the PC-sized IMGUI window before it was
        /// the only thing wrong with the old one.
        /// </summary>
        private void LogTextCoverage()
        {
            try
            {
                TextMeshProUGUI[] labels =
                    _root.GetComponentsInChildren<TextMeshProUGUI>(true);
                int chars = 0;
                int missing = 0;
                string fontName = "none";
                // Which characters are missing, so a font problem can be fixed
                // from the log alone instead of by reading the screen.
                StringBuilder absent = new StringBuilder();
                for (int i = 0; i < labels.Length; i++)
                {
                    TextMeshProUGUI t = labels[i];
                    string value = t.text;
                    if (string.IsNullOrEmpty(value))
                    {
                        continue;
                    }
                    if (t.font == null)
                    {
                        missing += value.Length;
                        continue;
                    }
                    fontName = t.font.name;
                    for (int k = 0; k < value.Length; k++)
                    {
                        char c = value[k];
                        if (c == ' ' || c == '\n')
                        {
                            continue;
                        }
                        chars++;
                        if (!t.font.HasCharacter(c, true, false))
                        {
                            missing++;
                            if (absent.Length < 96
                                && absent.ToString().IndexOf(c) < 0)
                            {
                                absent.Append(c);
                            }
                        }
                    }
                }
                LogInfo("Console text: " + labels.Length + " label(s), " + chars
                    + " char(s), " + missing + " missing glyph(s), font " + fontName + "."
                    + (absent.Length > 0 ? " Missing: " + Codes(absent.ToString()) : ""));
            }
            catch (Exception e)
            {
                LogWarning("Console text check failed: " + e.Message);
            }
        }

        // U+XXXX list, so the log stays readable whatever the encoding of the
        // surrounding log line is.
        private static string Codes(string chars)
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < chars.Length; i++)
            {
                if (i > 0)
                {
                    text.Append(' ');
                }
                text.Append("U+");
                text.Append(((int)chars[i]).ToString("X4"));
            }
            return text.ToString();
        }

        internal void Hide()
        {
            if (_root != null)
            {
                _root.SetActive(false);
            }
        }

        private void Update()
        {
            if (!AndroidConsole.IsOpen || _root == null || !_root.activeSelf)
            {
                return;
            }
            Vector2 point;
            bool pressed;
            if (!AndroidInput.TryPointer(out point, out pressed) || !pressed)
            {
                return;
            }
            try
            {
                HandlePress(point);
            }
            catch (Exception e)
            {
                LogWarning("Console input error: " + e.Message);
            }
        }

        private void HandlePress(Vector2 point)
        {
            MikuPlayerReplacerPlugin plugin = MikuPlayerReplacerPlugin.InstanceBox;
            if (ReferenceEquals(plugin, null))
            {
                return;
            }
            // One line per tap: the only way to tell a missed tap from an action
            // that ran but changed nothing.
            LogInfo("Console tap at " + point.x.ToString("F0") + ","
                + point.y.ToString("F0") + ".");
            if (Hit(_closeButton, point))
            {
                AndroidConsole.Close();
                return;
            }
            if (Hit(_masterRow, point))
            {
                plugin.SetMasterEnabled(!plugin.MasterEnabled);
                Refresh();
                return;
            }
            if (Hit(_muteRow, point))
            {
                bool mute = plugin.MutePlayerSounds != null
                    && plugin.MutePlayerSounds.Value;
                if (plugin.MutePlayerSounds != null)
                {
                    plugin.MutePlayerSounds.Value = !mute;
                    MikuPlayerReplacerPlugin.MutePlayerSoundsActive = !mute;
                    plugin.MarkConfigDirty();
                    plugin.SaveConfigIfDirty();
                }
                Refresh();
                return;
            }
            if (Hit(_autoButton, point))
            {
                SetLanguage(UiLanguageMode.Auto);
                return;
            }
            if (Hit(_chineseButton, point))
            {
                SetLanguage(UiLanguageMode.Chinese);
                return;
            }
            if (Hit(_englishButton, point))
            {
                SetLanguage(UiLanguageMode.English);
                return;
            }
            if (Hit(_openPageButton, point))
            {
                AndroidConsole.Close();
                plugin.OpenModelTab();
                return;
            }
            if (Hit(_rebuildButton, point))
            {
                plugin.RebuildModel();
                Refresh();
            }
        }

        private void SetLanguage(UiLanguageMode mode)
        {
            MikuPlayerReplacerPlugin plugin = MikuPlayerReplacerPlugin.InstanceBox;
            if (UiText.Mode == mode)
            {
                return;
            }
            UiText.SetMode(mode);
            if (!ReferenceEquals(plugin, null))
            {
                plugin.MarkConfigDirty();
                plugin.SaveConfigIfDirty();
            }
            Refresh();
        }

        private void Refresh()
        {
            MikuPlayerReplacerPlugin plugin = MikuPlayerReplacerPlugin.InstanceBox;
            if (ReferenceEquals(plugin, null))
            {
                return;
            }
            bool on = plugin.MasterEnabled;
            _masterLabel.text = UiText.T("启用模型替换（关闭后恢复游戏原角色）",
                "Enable model replacement (off = vanilla character)");
            _masterCheck.color = on
                ? new Color(Accent.r, Accent.g, Accent.b, 1f)
                : new Color(Accent.r, Accent.g, Accent.b, 0f);
            _status.text = on
                ? UiText.T("状态：已开启", "Status: on")
                : UiText.T("状态：已关闭，原版角色已恢复",
                    "Status: off, vanilla character restored");
            string model = plugin.ActiveModelId;
            _model.text = UiText.T("当前模型：", "Current model: ")
                + (string.IsNullOrEmpty(model)
                    ? UiText.T("未选择（Models 文件夹为空）",
                        "none (Models folder is empty)")
                    : model);

            bool muted = plugin.MutePlayerSounds != null && plugin.MutePlayerSounds.Value;
            _muteCheck.color = muted
                ? new Color(Accent.r, Accent.g, Accent.b, 1f)
                : new Color(Accent.r, Accent.g, Accent.b, 0f);

            Color active = ButtonColor;
            Color idle = ButtonAltColor;
            _autoBg.color = UiText.Mode == UiLanguageMode.Auto ? active : idle;
            _chineseBg.color = UiText.Mode == UiLanguageMode.Chinese ? active : idle;
            _englishBg.color = UiText.Mode == UiLanguageMode.English ? active : idle;
        }

        // ---- construction ----------------------------------------------------

        private void Build()
        {
            try
            {
                // The canvas root needs a RectTransform: a Canvas on a plain
                // Transform has no rect to lay children out in, and the whole
                // window stays invisible however correct the labels are.
                GameObject canvasGo = MmsObjects.NewRectObject("MMS_ConsoleCanvas");
                MmsObjects.AsRect(canvasGo.transform).SetParent(transform, false);
                Canvas canvas = canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 30000;
                CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;
                _root = canvasGo;
                _canvas = canvas;

                RectTransform dim = NewRect("Dim", canvas.transform);
                Stretch(dim);
                Image dimImage = dim.gameObject.AddComponent<Image>();
                dimImage.sprite = PdaUiAssets.White;
                dimImage.color = new Color(0f, 0f, 0f, 0.45f);

                RectTransform panel = NewRect("Panel", canvas.transform);
                panel.anchorMin = new Vector2(0.5f, 0.5f);
                panel.anchorMax = new Vector2(0.5f, 0.5f);
                panel.pivot = new Vector2(0.5f, 0.5f);
                panel.anchoredPosition = Vector2.zero;
                panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);
                Image panelImage = panel.gameObject.AddComponent<Image>();
                panelImage.sprite = PdaUiAssets.White;
                panelImage.color = PanelColor;
                Outline outline = panel.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(Accent.r, Accent.g, Accent.b, 0.55f);
                outline.effectDistance = new Vector2(1.5f, -1.5f);

                RectTransform bar = NewRect("Accent", panel);
                bar.anchorMin = new Vector2(0f, 1f);
                bar.anchorMax = new Vector2(1f, 1f);
                bar.pivot = new Vector2(0.5f, 1f);
                bar.anchoredPosition = Vector2.zero;
                bar.sizeDelta = new Vector2(0f, 4f);
                Image barImage = bar.gameObject.AddComponent<Image>();
                barImage.sprite = PdaUiAssets.White;
                barImage.color = Accent;
                barImage.raycastTarget = false;

                NewText("Title", panel,
                    UiText.T("MMS 控制台  MikuMikuSwim", "MMS Console  MikuMikuSwim"),
                    TitleSize, Color.white, TextAlignmentOptions.MidlineLeft, true,
                    30f, 14f, 930f, 64f);
                _closeButton = BuildButton(panel, "×", 980f, 14f, 80f, 64f,
                    new Color(0.20f, 0.09f, 0.10f), new Color(1f, 0.80f, 0.80f), TitleSize);

                float y = 92f;

                _masterRow = NewRow(panel, y, 1020f, 104f);
                _masterLabel = NewText("Master", _masterRow, "", BodySize, BodyColor,
                    TextAlignmentOptions.MidlineLeft, false, 24f, 0f, 880f, 104f);
                BuildCheckBox(_masterRow, 930f, 24f, out _masterCheck);
                y += 116f;

                _status = NewText("Status", panel, "", StatusSize, DimColor,
                    TextAlignmentOptions.MidlineLeft, false, 30f, y, 1020f, 42f);
                y += 46f;
                _model = NewText("Model", panel, "", StatusSize, DimColor,
                    TextAlignmentOptions.MidlineLeft, false, 30f, y, 1020f, 76f);
                y += 84f;

                NewText("LangTitle", panel, UiText.T("界面语言", "Interface language"),
                    ButtonSize, Accent, TextAlignmentOptions.MidlineLeft, true, 30f, y, 1020f, 44f);
                y += 48f;
                RectTransform auto = BuildButton(panel, UiText.T("自动", "Auto"),
                    30f, y, 260f, 92f, ButtonAltColor, Color.white, ButtonSize);
                _autoButton = auto;
                _autoBg = auto.GetComponent<Image>();
                RectTransform chinese = BuildButton(panel, "中文",
                    310f, y, 260f, 92f, ButtonAltColor, Color.white, ButtonSize);
                _chineseButton = chinese;
                _chineseBg = chinese.GetComponent<Image>();
                RectTransform english = BuildButton(panel, "English",
                    590f, y, 260f, 92f, ButtonAltColor, Color.white, ButtonSize);
                _englishButton = english;
                _englishBg = english.GetComponent<Image>();
                y += 104f;

                _muteRow = NewRow(panel, y, 1020f, 104f);
                NewText("Mute", _muteRow,
                    UiText.T("屏蔽主角音效（受伤痛呼、跳跃喘气、水下换气）",
                        "Mute player voice (hurt, jump, breath)"),
                    BodySize, BodyColor, TextAlignmentOptions.MidlineLeft, false, 24f, 0f, 880f, 104f);
                BuildCheckBox(_muteRow, 930f, 24f, out _muteCheck);
                y += 116f;

                RectTransform openPage = BuildButton(panel,
                    UiText.T("打开模型页", "Open model page"),
                    30f, y, 340f, 92f, ButtonColor, Color.white, ButtonSize);
                _openPageButton = openPage;
                RectTransform rebuild = BuildButton(panel,
                    UiText.T("重建当前模型", "Rebuild current model"),
                    390f, y, 340f, 92f, ButtonAltColor, Color.white, ButtonSize);
                _rebuildButton = rebuild;
                y += 104f;

                NewText("Hint", panel,
                    UiText.T("暂停菜单里的“MMS 控制台”可再次打开本窗口；三指长按 0.8 秒切换视角。",
                        "Reopen this from \"MMS Console\" in the pause menu; hold three fingers 0.8 s to cycle the view."),
                    HintSize, DimColor, TextAlignmentOptions.MidlineLeft, false, 30f, y, 1020f, 42f);

                _root.SetActive(false);
                LogInfo("Console built (uGUI, " + Screen.width + "x" + Screen.height + ").");
            }
            catch (Exception e)
            {
                _root = null;
                LogWarning("Could not build the console: " + e.Message);
            }
        }

        // ---- helpers ---------------------------------------------------------

        private static RectTransform NewRect(string name, Transform parent)
        {
            GameObject go = MmsObjects.NewRectObject(name);
            RectTransform rt = MmsObjects.AsRect(go.transform);
            rt.SetParent(parent, false);
            rt.localScale = Vector3.one;
            return rt;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void PlaceTopLeft(RectTransform rt, float x, float y,
                                         float width, float height)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(width, height);
        }

        private static RectTransform NewRow(Transform parent, float y, float width,
                                           float height)
        {
            RectTransform row = NewRect("Row", parent);
            PlaceTopLeft(row, 30f, y, width, height);
            Image image = row.gameObject.AddComponent<Image>();
            image.sprite = PdaUiAssets.White;
            image.color = RowColor;
            return row;
        }

        private static TextMeshProUGUI NewText(string name, Transform parent,
                                               string value, int size, Color color,
                                               TextAlignmentOptions anchor,
                                               bool bold, float x, float y,
                                               float width, float height)
        {
            RectTransform rt = NewRect(name, parent);
            PlaceTopLeft(rt, x, y, width, height);
            TextMeshProUGUI text = rt.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = TmpFont();
            text.fontSize = size;
            text.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            text.color = color;
            text.text = value;
            text.alignment = anchor;
            text.enableWordWrapping = true;
            text.overflowMode = TextOverflowModes.Overflow;
            text.richText = false;
            text.raycastTarget = false;
            return text;
        }

        // The phone build is TMP-only: every piece of game text, including the
        // localised Chinese, is drawn with TextMeshPro. The console uses the
        // same font asset rather than a legacy uGUI Text with a dynamic OS font
        // - on device that pair generated and measured fine but drew nothing.
        private static TMP_FontAsset _tmpFont;
        private static bool _tmpFontLogged;

        private static TMP_FontAsset TmpFont()
        {
            if (_tmpFont != null)
            {
                return _tmpFont;
            }
            try
            {
                TMP_FontAsset best = null;
                int bestMissing = int.MaxValue;
                string bestName = "none";
                TMP_FontAsset[] assets = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                LogInfo("Console font: " + (assets != null ? assets.Length : 0)
                    + " TMP font asset(s) loaded.");
                for (int i = 0; assets != null && i < assets.Length && i < 24; i++)
                {
                    TMP_FontAsset asset = assets[i];
                    if (asset == null)
                    {
                        continue;
                    }
                    int missing = 0;
                    // Every third character of the glyph sample: enough to tell a
                    // CJK-capable font from a Latin one without walking the whole
                    // string on the device.
                    for (int k = 0; k < MikuPlayerReplacerPlugin.UiGlyphSample.Length; k += 3)
                    {
                        if (!asset.HasCharacter(MikuPlayerReplacerPlugin.UiGlyphSample[k], true, false))
                        {
                            missing++;
                        }
                    }
                    if (missing < bestMissing)
                    {
                        bestMissing = missing;
                        best = asset;
                        bestName = asset.name;
                    }
                }
                TMP_FontAsset fallback = TMP_Settings.defaultFontAsset;
                int fallbackMissing = -1;
                if (fallback != null)
                {
                    fallbackMissing = 0;
                    for (int k = 0; k < MikuPlayerReplacerPlugin.UiGlyphSample.Length; k += 3)
                    {
                        if (!fallback.HasCharacter(MikuPlayerReplacerPlugin.UiGlyphSample[k], true, false))
                        {
                            fallbackMissing++;
                        }
                    }
                    // The default asset carries the game's localisation fallback
                    // chain, so it wins whenever it covers as much.
                    if (fallbackMissing <= bestMissing)
                    {
                        best = fallback;
                        bestMissing = fallbackMissing;
                        bestName = fallback.name;
                    }
                }
                if (best == null)
                {
                    // TMP Settings are not loaded yet this early in the session;
                    // leave the cache empty so the next call retries.
                    LogOnce("Console font: TMP not ready yet.");
                    return null;
                }
                _tmpFont = best;
                if (!_tmpFontLogged)
                {
                    _tmpFontLogged = true;
                    LogInfo("Console font: TMP '" + bestName + "' (missing sample "
                        + (bestMissing == int.MaxValue ? -1 : bestMissing) + ").");
                }
            }
            catch (Exception e)
            {
                LogWarning("Console font lookup failed: " + e.Message);
            }
            return _tmpFont;
        }

        /// <summary>
        /// Labels are built before TMP Settings finish loading, so the font is
        /// handed out whenever the console is shown rather than only in Build.
        /// </summary>
        private void EnsureConsoleFont()
        {
            TMP_FontAsset font = TmpFont();
            if (font == null || _root == null)
            {
                return;
            }
            TextMeshProUGUI[] labels =
                _root.GetComponentsInChildren<TextMeshProUGUI>(true);
            int assigned = 0;
            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i].font == null)
                {
                    labels[i].font = font;
                    labels[i].fontSharedMaterial = font.material;
                    assigned++;
                }
            }
            if (assigned > 0)
            {
                LogInfo("Console font assigned to " + assigned + " label(s).");
            }
            // Generate the meshes now instead of waiting for the next canvas
            // pass, so the text is there on the frame the console opens.
            for (int i = 0; i < labels.Length; i++)
            {
                try
                {
                    labels[i].ForceMeshUpdate(true, true);
                }
                catch (Exception e)
                {
                    LogWarning("Console mesh '" + labels[i].gameObject.name
                        + "' failed: " + e.Message);
                }
            }
        }

        private static bool _fontNotReadyLogged;

        private static void LogOnce(string message)
        {
            if (_fontNotReadyLogged)
            {
                return;
            }
            _fontNotReadyLogged = true;
            BepInEx.Logging.Logger.CreateLogSource("MMS").LogInfo(message);
        }

        private void BuildCheckBox(Transform parent, float x, float y,
                                   out Image check)
        {
            RectTransform box = NewRect("Box", parent);
            PlaceTopLeft(box, x, y, 44f, 44f);
            Image boxImage = box.gameObject.AddComponent<Image>();
            boxImage.sprite = PdaUiAssets.White;
            boxImage.color = new Color(0.05f, 0.13f, 0.16f, 1f);
            Outline boxOutline = box.gameObject.AddComponent<Outline>();
            boxOutline.effectColor = new Color(Accent.r, Accent.g, Accent.b, 0.8f);
            boxOutline.effectDistance = new Vector2(1.5f, -1.5f);

            RectTransform fill = NewRect("Check", box);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = new Vector2(9f, 9f);
            fill.offsetMax = new Vector2(-9f, -9f);
            Image fillImage = fill.gameObject.AddComponent<Image>();
            fillImage.sprite = PdaUiAssets.White;
            fillImage.color = new Color(Accent.r, Accent.g, Accent.b, 0f);
            fillImage.raycastTarget = false;
            check = fillImage;
        }

        private RectTransform BuildButton(Transform parent, string label,
                                          float x, float y, float width,
                                          float height, Color baseColor,
                                          Color textColor, int size)
        {
            RectTransform rt = NewRect("Button", parent);
            PlaceTopLeft(rt, x, y, width, height);
            Image image = rt.gameObject.AddComponent<Image>();
            image.sprite = PdaUiAssets.White;
            image.color = baseColor;
            Outline outline = rt.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(Accent.r, Accent.g, Accent.b, 0.45f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            TextMeshProUGUI text = NewText("Label", rt, label, size, textColor,
                TextAlignmentOptions.Center, true, 0f, 0f, width, height);
            text.raycastTarget = false;
            return rt;
        }

        private static bool Hit(RectTransform rt, Vector2 screenPoint)
        {
            return rt != null && rt.gameObject.activeInHierarchy &&
                RectTransformUtility.RectangleContainsScreenPoint(rt, screenPoint, null);
        }

        private static void LogInfo(string message)
        {
            BepInEx.Logging.Logger.CreateLogSource("MMS").LogInfo(message);
        }

        private static void LogWarning(string message)
        {
            BepInEx.Logging.Logger.CreateLogSource("MMS").LogWarning(message);
        }
    }
}
#endif
