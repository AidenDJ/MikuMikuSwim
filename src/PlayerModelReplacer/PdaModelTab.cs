using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MikuPlayerReplacer
{
    // ------------------------------------------------------------------
    // Shared reflection into the game's PDA. Every field is optional: if a
    // lookup fails the page simply does not install and the rest of the
    // game is untouched.
    // ------------------------------------------------------------------
    internal static class PdaReflection
    {
        internal static readonly FieldInfo RegularTabs =
            AccessTools.Field(typeof(uGUI_PDA), "regularTabs");
        internal static readonly FieldInfo Tabs =
            AccessTools.Field(typeof(uGUI_PDA), "tabs");
        internal static readonly FieldInfo CurrentTabs =
            AccessTools.Field(typeof(uGUI_PDA), "currentTabs");
        internal static readonly FieldInfo ToolbarTooltips =
            AccessTools.Field(typeof(uGUI_PDA), "toolbarTooltips");

        internal static List<PDATab> GetRegularTabs()
        {
#if ANDROID_PORT
            // The interop assembly exposes the native field as a property, so the
            // managed reflection path is unnecessary (and would return null).
            try
            {
                Il2CppSystem.Collections.Generic.List<PDATab> native = uGUI_PDA.regularTabs;
                if (native == null)
                {
                    return null;
                }
                List<PDATab> copy = new List<PDATab>(native.Count);
                for (int i = 0; i < native.Count; i++)
                {
                    copy.Add(native[i]);
                }
                return copy;
            }
            catch (Exception)
            {
                return null;
            }
#else
            try
            {
                return RegularTabs != null ? RegularTabs.GetValue(null) as List<PDATab> : null;
            }
            catch (Exception)
            {
                return null;
            }
#endif
        }

        /// <summary>The live native tab table; used by Attach to register the page.</summary>
        internal static Dictionary<PDATab, uGUI_PDATab> GetTabs(uGUI_PDA pda)
        {
#if ANDROID_PORT
            // Callers on Android use uGUI_PDA.tabs directly (the native table must
            // be mutated, not a copy). Enumerating it needs the generated
            // enumerator, so no copy is produced here.
            return null;
#else
            try
            {
                return Tabs != null ? Tabs.GetValue(pda) as Dictionary<PDATab, uGUI_PDATab> : null;
            }
            catch (Exception)
            {
                return null;
            }
#endif
        }

        internal static List<PDATab> GetCurrentTabs(uGUI_PDA pda)
        {
#if ANDROID_PORT
            try
            {
                Il2CppSystem.Collections.Generic.List<PDATab> native = pda.currentTabs;
                if (native == null)
                {
                    return null;
                }
                List<PDATab> copy = new List<PDATab>(native.Count);
                for (int i = 0; i < native.Count; i++)
                {
                    copy.Add(native[i]);
                }
                return copy;
            }
            catch (Exception)
            {
                return null;
            }
#else
            try
            {
                return CurrentTabs != null ? CurrentTabs.GetValue(pda) as List<PDATab> : null;
            }
            catch (Exception)
            {
                return null;
            }
#endif
        }

        internal static List<string> GetToolbarTooltips(uGUI_PDA pda)
        {
#if ANDROID_PORT
            try
            {
                Il2CppSystem.Collections.Generic.List<string> native = pda.toolbarTooltips;
                if (native == null)
                {
                    return null;
                }
                List<string> copy = new List<string>(native.Count);
                for (int i = 0; i < native.Count; i++)
                {
                    copy.Add(native[i]);
                }
                return copy;
            }
            catch (Exception)
            {
                return null;
            }
#else
            try
            {
                return ToolbarTooltips != null
                    ? ToolbarTooltips.GetValue(pda) as List<string>
                    : null;
            }
            catch (Exception)
            {
                return null;
            }
#endif
        }

        /// <summary>Replaces the game's tab list, converting on IL2CPP builds.</summary>
        internal static void SetTabs(uGUI_PDA pda, List<PDATab> tabs)
        {
#if ANDROID_PORT
            Il2CppSystem.Collections.Generic.List<PDATab> native =
                new Il2CppSystem.Collections.Generic.List<PDATab>();
            for (int i = 0; i < tabs.Count; i++)
            {
                native.Add(tabs[i]);
            }
            pda.SetTabs(native);
#else
            pda.SetTabs(tabs);
#endif
        }
    }

    // ------------------------------------------------------------------
    // Runtime sprites. The white square backs every uGUI graphic (they are
    // tinted per element); the tab icon is drawn once by hand because the
    // game's tab atlas has no "Tab8" entry.
    // ------------------------------------------------------------------
    internal static class PdaUiAssets
    {
        private static Sprite _white;
        private static Sprite _tabIcon;
        private static Texture2D _whiteTex;
        private static Texture2D _iconTex;

        internal static Sprite White
        {
            get
            {
                if (_white == null)
                {
                    _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                    _whiteTex.hideFlags = HideFlags.HideAndDontSave;
                    _whiteTex.SetPixel(0, 0, Color.white);
                    _whiteTex.Apply();
                    _white = Sprite.Create(_whiteTex, new Rect(0f, 0f, 1f, 1f),
                        new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                    _white.hideFlags = HideFlags.HideAndDontSave;
                }
                return _white;
            }
        }

        internal static Sprite TabIcon
        {
            get
            {
                if (_tabIcon == null || _iconTex == null || _tabIcon.texture == null)
                {
                    BuildTabIcon();
                }
                return _tabIcon;
            }
        }

        /// <summary>File shipped next to the DLL; the PDA tab shows it as the logo.</summary>
        internal const string LogoFileName = "MMS_logo.png";
        internal const string PdaIconFileName = "MMS_pda_icon.png";

        private static void BuildTabIcon()
        {
            const int Size = 64;
            _tabIcon = null;
            _iconTex = null;
            try
            {
                if (!LoadPdaIcon() && !BuildLogoIcon(Size))
                {
                    BuildSilhouetteIcon(Size);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[MMS] Could not load " + LogoFileName
                    + ", using the built-in icon: " + e.Message);
                if (_iconTex != null)
                {
                    UnityEngine.Object.Destroy(_iconTex);
                    _iconTex = null;
                }
                BuildSilhouetteIcon(Size);
            }
            _tabIcon = Sprite.Create(_iconTex, new Rect(0f, 0f, _iconTex.width, _iconTex.height),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            _tabIcon.hideFlags = HideFlags.HideAndDontSave;
        }

        private static bool LoadPdaIcon()
        {
            string dir = Path.GetDirectoryName(typeof(MikuPlayerReplacerPlugin).Assembly.Location);
            string path = Path.Combine(dir ?? "", PdaIconFileName);
            if (!File.Exists(path)) return false;
            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!texture.LoadImage(File.ReadAllBytes(path), true))
            {
                UnityEngine.Object.Destroy(texture);
                return false;
            }
            texture.hideFlags = HideFlags.HideAndDontSave;
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            _iconTex = texture;
            return true;
        }

        /// <summary>
        /// Loads MMS_logo.png from the plugin folder, trims the transparent
        /// margin and letterboxes the artwork into a square icon so the
        /// toolbar's packed mesh (which stretches the sprite to the button
        /// rect) cannot distort it. Returns false when the file is missing.
        /// </summary>
        private static bool BuildLogoIcon(int size)
        {
            string dir = Path.GetDirectoryName(
                typeof(MikuPlayerReplacerPlugin).Assembly.Location);
            string path = string.IsNullOrEmpty(dir)
                ? LogoFileName : Path.Combine(dir, LogoFileName);
            if (!File.Exists(path))
            {
                return false;
            }

            Texture2D src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            src.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                if (!src.LoadImage(File.ReadAllBytes(path)))
                {
                    return false;
                }
                Color32[] px = src.GetPixels32();
                int w = src.width;
                int h = src.height;
                int minX = w;
                int minY = h;
                int maxX = -1;
                int maxY = -1;
                for (int y = 0; y < h; y++)
                {
                    int row = y * w;
                    for (int x = 0; x < w; x++)
                    {
                        // Ignore the faint halo some PNG exporters leave around
                        // the artwork; only real pixels define the crop.
                        if (px[row + x].a <= 16)
                        {
                            continue;
                        }
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
                if (maxX < minX || maxY < minY)
                {
                    return false;
                }

                int cw = maxX - minX + 1;
                int ch = maxY - minY + 1;
                const float pad = 3f;
                float avail = size - pad * 2f;
                float scale = Mathf.Min(avail / cw, avail / ch);
                float dw = cw * scale;
                float dh = ch * scale;
                float dx = (size - dw) * 0.5f;
                float dy = (size - dh) * 0.5f;

                Color32[] dst = new Color32[size * size];
                for (int i = 0; i < dst.Length; i++)
                {
                    dst[i] = new Color32(255, 255, 255, 0);
                }
                for (int y = 0; y < size; y++)
                {
                    float fy0 = (y - dy) / dh;
                    float fy1 = (y + 1 - dy) / dh;
                    if (fy0 < 0f || fy1 > 1f)
                    {
                        continue;
                    }
                    int sy0 = minY + Mathf.FloorToInt(fy0 * ch);
                    int sy1 = Mathf.Min(sy0 + Mathf.Max(1,
                        Mathf.RoundToInt((fy1 - fy0) * ch)), minY + ch);
                    for (int x = 0; x < size; x++)
                    {
                        float fx0 = (x - dx) / dw;
                        float fx1 = (x + 1 - dx) / dw;
                        if (fx0 < 0f || fx1 > 1f)
                        {
                            continue;
                        }
                        int sx0 = minX + Mathf.FloorToInt(fx0 * cw);
                        int sx1 = Mathf.Min(sx0 + Mathf.Max(1,
                            Mathf.RoundToInt((fx1 - fx0) * cw)), minX + cw);
                        // Box filter with alpha-weighted colour: averaging the
                        // raw RGB would drag the transparent black margin into
                        // the edges and leave a dark fringe.
                        float sr = 0f, sg = 0f, sb = 0f, sa = 0f;
                        int n = 0;
                        for (int yy = sy0; yy < sy1; yy++)
                        {
                            int row = yy * w;
                            for (int xx = sx0; xx < sx1; xx++)
                            {
                                Color32 c = px[row + xx];
                                float a = c.a;
                                if (a <= 0f)
                                {
                                    continue;
                                }
                                sr += c.r * a;
                                sg += c.g * a;
                                sb += c.b * a;
                                sa += a;
                                n++;
                            }
                        }
                        if (n == 0 || sa <= 0f)
                        {
                            continue;
                        }
                        dst[y * size + x] = new Color32(
                            (byte)Mathf.Clamp(Mathf.RoundToInt(sr / sa), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(sg / sa), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(sb / sa), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(sa / n), 0, 255));
                    }
                }

                _iconTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                _iconTex.hideFlags = HideFlags.HideAndDontSave;
                _iconTex.filterMode = FilterMode.Bilinear;
                _iconTex.wrapMode = TextureWrapMode.Clamp;
                _iconTex.SetPixels32(dst);
                _iconTex.Apply();
                return true;
            }
            finally
            {
                UnityEngine.Object.Destroy(src);
            }
        }

        private static void BuildSilhouetteIcon(int Size)
        {
            _iconTex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            _iconTex.hideFlags = HideFlags.HideAndDontSave;
            _iconTex.filterMode = FilterMode.Bilinear;
            _iconTex.wrapMode = TextureWrapMode.Clamp;

            Color clear = new Color(1f, 1f, 1f, 0f);
            Color solid = Color.white;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float px = x + 0.5f;
                    float py = y + 0.5f;
                    bool on = false;

                    // Head.
                    float dx = px - 32f;
                    float dy = py - 43f;
                    if (dx * dx + dy * dy <= 9.5f * 9.5f)
                    {
                        on = true;
                    }

                    // Neck.
                    if (!on && px >= 28f && px <= 36f && py >= 30f && py <= 35f)
                    {
                        on = true;
                    }

                    // Shoulders and torso: wide at the top, tapering down.
                    if (!on && py >= 8f && py <= 32f)
                    {
                        float half = 21f - (32f - py) * 0.42f;
                        if (Mathf.Abs(px - 32f) <= half)
                        {
                            on = true;
                        }
                    }

                    _iconTex.SetPixel(x, y, on ? solid : clear);
                }
            }
            _iconTex.Apply();
        }
    }

    // ------------------------------------------------------------------
    // The model page itself.
    // ------------------------------------------------------------------
    internal sealed partial class PdaModelTab : uGUI_PDATab
    {
        // Vanilla Subnautica uses 0..7 for its own pages, so 8 is the first free
        // value. It is only a starting point: another mod may claim it, and two
        // mods sharing one value means whichever registers second overwrites the
        // other's page in uGUI_PDA.tabs. Attach bumps this to the next free value
        // before registering, and the toolbar icon/tooltip patches below derive
        // the sprite name from whatever value ends up in use.
        internal static PDATab Tab = (PDATab)8;

        /// <summary>SpriteManager name for this tab. The game asks for
        /// "Tab" + PDATab.ToString(), and Nautilus lets other mods give an enum
        /// value a name: with The Prototype installed, 8 is registered as
        /// "ProtoTransmissionEntry", so the game looks up
        /// "TabProtoTransmissionEntry" instead of "Tab8". Match it exactly.</summary>
        internal static string SpriteName
        {
            get { return "Tab" + Tab.ToString(); }
        }
#if ANDROID_PORT
        // The URP renderer that draws the game filters geometry by layer, and on
        // this device the PDA preview came back as an empty texture while the
        // same camera's clear colour filled it - the model was being dropped
        // before it reached the frame. Layer 31 is not one the renderer lets
        // through, so the doll is drawn on the Default layer instead, which the
        // whole world is drawn on and therefore certainly passes. That layer is
        // also seen by the player's camera, so the preview copy stands far below
        // the map on a stage of its own (PreviewStage) where no view can reach
        // it; the worn model keeps its own layer and is never moved.
        internal const int PreviewLayer = 0;
        internal static readonly Vector3 PreviewStage = new Vector3(0f, -10000f, 0f);
#else
        internal const int PreviewLayer = 31;
#endif

        // The SetTabs patch only injects the extra toolbar entry while this is
        // true. It stays false until both the SetTabs and Initialize patches
        // have been applied, and flips back off if attaching the page fails, so
        // the game can never end up with a tab in currentTabs that has no page.
        internal static bool Enabled;

        private static readonly Color PanelColor = new Color(0.03f, 0.12f, 0.15f, 0.55f);
        private static readonly Color SunkenColor = new Color(0f, 0.04f, 0.05f, 0.6f);
        private static readonly Color TextColor = new Color(0.87f, 0.97f, 0.99f, 1f);
        private static readonly Color DimColor = new Color(0.62f, 0.79f, 0.82f, 1f);
        private static readonly Color AccentColor = new Color(0.24f, 0.78f, 0.85f, 0.95f);
        private static readonly Color RowColor = new Color(0.08f, 0.25f, 0.29f, 0.65f);
        private static readonly Color RowActiveColor = new Color(0.16f, 0.55f, 0.62f, 0.9f);

        private uGUI_PDA _pdaUi;
        private CanvasGroup _group;
        private RectTransform _root;
        private Font _font;

        private RectTransform _modelContent;
        private RectTransform _materialContent;
        private RectTransform _tuneContent;
        private RawImage _previewImage;
        private int _previewUiProbeLeft = 2;
        private Text _statusText;
        private Toggle _tgHairPhysics;
        private Toggle _tgSkirtPhysics;
        private Toggle _tgClothesPhysics;
        private Toggle _tgAccessoryPhysics;
        private Toggle _tgSurfacePhysics;
        private Toggle _tgCollision;
        private Toggle _tgLimbCollision;
        private Toggle _tgShowHair;
        private Toggle _tgMutePlayer;
        private Toggle _tgEmissionSceneLight;
#if ANDROID_PORT
        private Button _viewModeButton;
        private Text _viewModeText;
#endif
        private Slider _slFringe,_slHairRootHide,_slHairProtection;
        private Text _valHairProtection;private Toggle _tgHairProtection;
        private Text _valHairRootHide;
        private Slider _slStiffness;
        private Slider _slGravity;
        private Slider _slDamping;
        private Slider _slFlow;
        private Slider _slTwist;
        private Slider _slSkirtStiffness;
        private Slider _slSkirtLeash;
        private Slider _slSkirtClearance;
        private Slider _slAirGravity;
        private Slider _slAirDamping;
        private Slider _slGlow,_slAuthoredEmission,_slEmissionFill;
        private Text _valEmissionFill;
        private Text _valAuthoredEmission;
        private Slider _slHeadLook;
        private Slider _slIdleDelay;
        private Slider _slPoseTransition;
        private Text _valFringe;
        private Text _valStiffness;
        private Text _valGravity;
        private Text _valDamping;
        private Text _valFlow;
        private Text _valTwist;
        private Text _valSkirtStiffness;
        private Text _valSkirtLeash;
        private Text _valSkirtClearance;
        private Text _valAirGravity;
        private Text _valAirDamping;
        private Text _valGlow;
        private Text _valHeadLook;
        private Text _valIdleDelay;
        private Text _valPoseTransition;
        private sealed class MaterialRowView
        {
            internal GameObject Root;
            internal string Material;
            internal Text Label;
            internal Toggle Hide, Glow,Light;
            internal Image HideCheck, GlowCheck,LightCheck;
            internal Slider Strength,LightStrength;internal Text StrengthValue,LightStrengthValue;
        }
        private readonly List<MaterialRowView> _materialRows = new List<MaterialRowView>();
        private string _modelBrowsePath="",_modelBrowseKey;
        private readonly List<Button> _modelButtons = new List<Button>();
        private readonly List<Text> _modelLabels = new List<Text>();
        private readonly List<LayoutElement> _modelRowLayouts = new List<LayoutElement>();
        private string _materialListKey;
        private float _nextPreviewRender;

        private readonly List<MaterialPart> _parts = new List<MaterialPart>();
        private int _lastGeneration = -1;
        private int _lastPreviewGeneration = -1;
        private int _lastAutoPreviewGen = -1;
        private string _lastModelId;
        private bool _open;
        // Language the page was built in; a change means the labels have to be
        // generated again, since each one is baked into its Text component.
        private bool _uiEnglish;

        private Camera _camera;
        private RenderTexture _rt;
        private float _rtAspect = -1f;
        private Light _light;
#if ANDROID_PORT
        // The pipeline draws the preview camera itself (see the engine branch in
        // TickPreview); these track the one frame it is enabled for and the
        // finger gesture over the preview.
        private bool _previewFramePending;
        private Canvas _uiCanvas;
        private readonly Vector2[] _touchPoints = new Vector2[4];
        private bool _gestureLive;
        private int _gestureFingers;
        private Vector2 _gestureLast;
        private float _gesturePinch;
        private float _gestureStarted;
        private Vector2 _gestureOrigin;
        private float _tapTime = -1f;
        private float _nextGestureLog;
        internal static int PreviewProbeCount;
        private bool _previewRectLogged;
#endif

        // The preview is a static T-pose, so it only needs to be re-rendered
        // when something actually changed: the model, the camera orbit/zoom/pan,
        // or the material visibility. Pending selections retain a static frame.
        private bool _previewDirty = true;
        private bool _hasPreviewFrame;
#if ANDROID_PORT
        // Draws keep going until this moment after every open and every model
        // switch. The first frames can land in the texture before the model's
        // hierarchy is active or before its textures are attached, and the page
        // then sat on that frame (empty, or a magenta error material) until the
        // player happened to rotate the model. Seconds, not frames: the fix is
        // what the pipeline does once the assets are ready, not a count-down.
        private const float PreviewWarmupSeconds = 2f;
        private float _previewWarmupUntil;
#endif
        private int _lastRenderPreviewGen = -1;
        private float _lastRenderYaw;
        private float _lastRenderPitch;
        private float _lastRenderZoom;
        private float _lastRenderPanX;
        private float _lastRenderPanY;

        // Turntable angles for the preview camera. They orbit the camera, not the
        // model: the mesh in the preview is the one worn in the world, so nothing
        // here may rotate it.
        private float _orbitYaw;
        private float _orbitPitch;
        // Wheel zoom factor (1 = framed) and the pan offset in screen pixels.
        private float _zoom = 1f;
        private float _panX;
        private float _panY;

        internal void OnPreviewDrag(Vector2 delta)
        {
            // Inverted on purpose: dragging the image to the right has to spin the
            // model to the right, which means orbiting the camera the other way.
            _orbitYaw = Mathf.Repeat(_orbitYaw + delta.x * 0.45f + 180f, 360f) - 180f;
            _orbitPitch = Mathf.Clamp(_orbitPitch - delta.y * 0.3f, -70f, 70f);
        }

        internal void OnPreviewPan(Vector2 delta)
        {
            // Right drag moves the framed point; the model follows the cursor.
            _panX += delta.x;
            _panY += delta.y;
            float limit = 3000f;
            _panX = Mathf.Clamp(_panX, -limit, limit);
            _panY = Mathf.Clamp(_panY, -limit, limit);
        }

        internal void OnPreviewScroll(float scroll)
        {
            // Wheel up (positive) zooms in, i.e. shortens the camera distance.
            _zoom = Mathf.Clamp(_zoom * Mathf.Pow(0.9f, scroll), 0.3f, 3f);
        }

        private void ResetPreviewView()
        {
            _orbitYaw = 0f;
            _orbitPitch = 0f;
            _zoom = 1f;
            _panX = 0f;
            _panY = 0f;
        }

        private static MikuPlayerReplacerPlugin Plugin
        {
            get { return MikuPlayerReplacerPlugin.InstanceBox; }
        }

        // ---- installation -------------------------------------------------

        /// <summary>
        /// Called from the Initialize postfix. Creates a page under the same parent
        /// as the regular tabs and registers it in the private tab table. Returns
        /// false when the game's layout could not be found.
        /// </summary>
        internal static bool Attach(uGUI_PDA pdaUi)
        {
            if (pdaUi == null || pdaUi.tabLog == null)
            {
                return false;
            }
#if ANDROID_PORT
            // The native table has to be mutated in place, so use it directly.
            Il2CppSystem.Collections.Generic.Dictionary<PDATab, uGUI_PDATab> tabs = pdaUi.tabs;
            List<PDATab> known = new List<PDATab>();
            if (tabs != null)
            {
                foreach (Il2CppSystem.Collections.Generic.KeyValuePair<PDATab, uGUI_PDATab> pair in tabs)
                {
                    known.Add(pair.Key);
                }
            }
#else
            Dictionary<PDATab, uGUI_PDATab> tabs = PdaReflection.GetTabs(pdaUi);
            List<PDATab> known = tabs != null ? new List<PDATab>(tabs.Keys) : new List<PDATab>();
#endif
            if (tabs == null)
            {
                return false;
            }
            // Another mod may already own the value we were going to use. Take the
            // next free one instead of silently opening its page under our label;
            // if the page already registered there is ours, this is the second
            // Initialize on the same instance and there is nothing left to do.
            uGUI_PDATab occupant;
            if (tabs.TryGetValue(Tab, out occupant))
            {
                if (occupant is PdaModelTab)
                {
                    return true;
                }
                EnsureFreeTab(known);
                if (tabs.ContainsKey(Tab))
                {
                    return false;
                }
            }

            Transform parent = pdaUi.tabLog.transform.parent;
            if (parent == null)
            {
                return false;
            }

            GameObject go = MmsObjects.NewRectObject("PdaModelTab");
            go.layer = pdaUi.tabLog.gameObject.layer;
            RectTransform rt = MmsObjects.AsRect(go.transform);
            rt.SetParent(parent, false);
            RectTransform source = MmsObjects.AsRect(pdaUi.tabLog.transform);
            if (source != null)
            {
                rt.anchorMin = source.anchorMin;
                rt.anchorMax = source.anchorMax;
                rt.pivot = source.pivot;
                rt.anchoredPosition = source.anchoredPosition;
                rt.sizeDelta = source.sizeDelta;
                rt.localScale = source.localScale;
                rt.localRotation = source.localRotation;
            }
            rt.SetAsLastSibling();

            CanvasGroup group = go.AddComponent<CanvasGroup>();
            PdaModelTab tab = go.AddComponent<PdaModelTab>();
            tab.Register(pdaUi);
            tab.Setup(pdaUi, group);
            tab.Close();
            tabs[Tab] = tab;
            Enabled = true;

            // Initialize already rebuilt the toolbar before this page existed, so
            // the very first PDA open would otherwise show no model tab. Rebuild
            // it once here; every later OnClosePDA goes through the patched
            // SetTabs and picks the tab up automatically.
            try
            {
                List<PDATab> regular = PdaReflection.GetRegularTabs();
                if (regular != null && !regular.Contains(Tab))
                {
                    List<PDATab> withModel = new List<PDATab>(regular);
                    withModel.Add(Tab);
                    PdaReflection.SetTabs(pdaUi, withModel);
                }
            }
            catch (Exception)
            {
            }

            // The preview renders after every pose script (LateRetargetHost uses
            // 32000 and FinalIK sits on its own components).
            PdaPreviewHost host = go.AddComponent<PdaPreviewHost>();
            host.Tab = tab;
            return true;
        }

        /// <summary>Moves Tab to the first value no other mod registered, keeping
        /// 8 as the floor. Called before the page is registered.</summary>
        private static void EnsureFreeTab(List<PDATab> known)
        {
            if (known == null || !known.Contains(Tab))
            {
                return;
            }

            int value = 8;
            for (int i = 0; i < known.Count; i++)
            {
                int current = (int)known[i];
                if (current >= value)
                {
                    value = current + 1;
                }
            }
            Tab = (PDATab)value;
        }

        /// <summary>Used when Attach throws: rebuild the toolbar without the model
        /// tab so uGUI_PDA's own indexing stays consistent.</summary>
        internal static void Fallback(uGUI_PDA pdaUi)
        {
            try
            {
                List<PDATab> regular = PdaReflection.GetRegularTabs();
                if (pdaUi == null || regular == null)
                {
                    return;
                }
                PdaReflection.SetTabs(pdaUi, new List<PDATab>(regular));
            }
            catch (Exception)
            {
            }
        }

        // ---- lifecycle ----------------------------------------------------

        internal void Setup(uGUI_PDA pdaUi, CanvasGroup group)
        {
            _pdaUi = pdaUi;
            _group = group;
            _font = MikuPlayerReplacerPlugin.UiFont;
#if ANDROID_PORT
            if (_font == null)
            {
                // The dynamic OS font may be unavailable; the game's own localized
                // font already carries CJK glyphs.
                try
                {
                    Text gameText = pdaUi.GetComponentInChildren<Text>(true);
                    if (gameText != null)
                    {
                        _font = gameText.font;
                    }
                }
                catch (Exception)
                {
                }
            }
#endif
            if (_font == null)
            {
                try
                {
                    _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                }
                catch (Exception)
                {
                    _font = null;
                }
            }
            _root = MmsObjects.AsRect(transform);
#if ANDROID_PORT
            try
            {
                _uiCanvas = _root.GetComponentInParent<Canvas>();
            }
            catch (Exception)
            {
                _uiCanvas = null;
            }
#endif
            ApplyPageRect();
            BuildUi();
            Show(false);
        }

        /// <summary>
        /// The regular pages are laid out over the whole PDA screen and the tab
        /// strip is drawn on top of them. Copying that rect as-is - which Attach
        /// does - put this page under the toolbar and hid the tab icons. Stretch
        /// over the parent instead and keep the top edge below the toolbar's
        /// bottom. Runs again on every open: the toolbar is laid out by the game
        /// after Attach, so the first measurement can be stale.
        /// </summary>
        private void ApplyPageRect()
        {
            if (_root == null)
            {
                return;
            }
            RectTransform parentRt = MmsObjects.AsRect(_root.parent);
            if (parentRt == null)
            {
                return;
            }

            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            // Bottom gap clears the PDA's quick-slot row, which is drawn over the
            // lower edge of every page.
            _root.offsetMin = new Vector2(24f, 64f);

            float top = 24f;
            RectTransform toolbarRt = null;
            try
            {
                if (_pdaUi != null && _pdaUi.toolbar != null)
                {
                    // The toolbar's own rect field is private; its transform is the
                    // same object.
                    toolbarRt = MmsObjects.AsRect(_pdaUi.toolbar.transform);
                }
            }
            catch (Exception)
            {
                toolbarRt = null;
            }
            if (toolbarRt != null && parentRt.rect.height > 1f)
            {
                Vector3[] corners = new Vector3[4];
                toolbarRt.GetWorldCorners(corners);
                float toolbarBottom = parentRt.InverseTransformPoint(corners[0]).y;
                float gap = parentRt.rect.yMax - toolbarBottom;
#if ANDROID_PORT
                // The phone canvas is a world-space one: GetWorldCorners and
                // InverseTransformPoint come back as zeros or wild numbers there,
                // so the corner gap above is useless. The toolbar is an ordinary
                // child of the page's own parent, though, so its rect, pivot and
                // anchored position - all of which read correctly - give its
                // bottom edge in parent units directly. Assuming the toolbar sat
                // at the parent's top edge was what left the page overlapping it.
                Rect barRect = toolbarRt.rect;
                float barHeight = barRect.height;
                float anchorY = parentRt.rect.height
                    * (toolbarRt.anchorMin.y - parentRt.pivot.y);
                float barBottom = anchorY + toolbarRt.anchoredPosition.y
                    - toolbarRt.pivot.y * barHeight;
                float barInset = parentRt.rect.yMax - barBottom;
                if (barInset > 0f && barInset < parentRt.rect.height * 0.5f)
                {
                    top = barInset + 12f;
                }
                else if (barHeight > 1f)
                {
                    top = barHeight + 40f;
                }
                top = Mathf.Clamp(top, 12f, parentRt.rect.height * 0.35f);
                LogInfo("PDA page fit: parent "
                    + parentRt.rect.width.ToString("F0") + "x"
                    + parentRt.rect.height.ToString("F0") + ", toolbar bar "
                    + barHeight.ToString("F0") + " at pos "
                    + Fmt(toolbarRt.anchoredPosition, "F0")
                    + " pivot " + Fmt(toolbarRt.pivot, "F2")
                    + " anchors " + Fmt(toolbarRt.anchorMin, "F2")
                    + "-" + Fmt(toolbarRt.anchorMax, "F2")
                    + ", bar bottom " + barBottom.ToString("F0")
                    + ", top inset " + top.ToString("F0") + ".");
#else
                if (gap > 0f && gap < parentRt.rect.height * 0.5f)
                {
                    top = gap + 12f;
                }
#endif
            }
            _root.offsetMax = new Vector2(-24f, -top);
        }

#if ANDROID_PORT
        private bool _metricsLogged;

        private static void LogInfo(string message)
        {
            BepInEx.Logging.Logger.CreateLogSource("MMS").LogInfo(message);
        }

        private static void LogWarning(string message)
        {
            BepInEx.Logging.Logger.CreateLogSource("MMS").LogWarning(message);
        }

        /// <summary>
        /// One measurement of the page against the game's own PDA controls. The
        /// page was laid out with PC-sized rows, and a row that is legible with a
        /// mouse can be under a fingertip on the phone; this line says by how much
        /// before any size is changed, instead of guessing.
        /// </summary>
        private void LogPdaMetrics()
        {
            if (_metricsLogged)
            {
                return;
            }
            _metricsLogged = true;
            try
            {
                string page = _root != null
                    ? _root.rect.width.ToString("F0") + "x" + _root.rect.height.ToString("F0")
                    : "?";
                Canvas canvas = _uiCanvas;
                string scale = "?";
                string reference = "?";
                if (canvas != null)
                {
                    scale = canvas.scaleFactor.ToString("F2");
                    CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
                    if (scaler != null)
                    {
                        reference = scaler.referenceResolution.x.ToString("F0") + "x"
                            + scaler.referenceResolution.y.ToString("F0");
                    }
                }
                string toolbar = "none";
                try
                {
                    if (_pdaUi != null && _pdaUi.toolbar != null)
                    {
                        Transform bar = _pdaUi.toolbar.transform;
                        System.Text.StringBuilder sb = new System.Text.StringBuilder();
                        for (int i = 0; i < bar.childCount && i < 4; i++)
                        {
                            RectTransform rt = MmsObjects.AsRect(bar.GetChild(i));
                            if (rt == null)
                            {
                                continue;
                            }
                            sb.Append(' ').Append(rt.name).Append('=')
                                .Append(rt.rect.width.ToString("F0")).Append('x')
                                .Append(rt.rect.height.ToString("F0"));
                        }
                        if (sb.Length > 0)
                        {
                            toolbar = sb.ToString();
                        }
                    }
                }
                catch (Exception)
                {
                }
                // Where the preview sits on the phone screen, so a test can put a
                // finger on it without a screenshot. The canvas is not a plain
                // overlay, so this goes through the camera uGUI itself would use.
                string preview = "none";
                try
                {
                    if (_previewImage != null)
                    {
                        Vector3[] box = new Vector3[4];
                        _previewImage.rectTransform.GetWorldCorners(box);
                        Camera uiCamera = UiEventCamera();
                        Vector2 min = ScreenPointOf(uiCamera, box[0]);
                        Vector2 max = ScreenPointOf(uiCamera, box[2]);
                        preview = "(" + min.x.ToString("F0") + "," + min.y.ToString("F0")
                            + ")-(" + max.x.ToString("F0") + "," + max.y.ToString("F0")
                            // Raw world corners and the rect's own size: a frame
                            // that maps to (0,0) either has no size yet or is not
                            // where the event camera is looking.
                            + ") world " + box[0].ToString("F2") + "/"
                            + box[2].ToString("F2") + " scale "
                            + _previewImage.rectTransform.lossyScale.ToString("F2");
                    }
                }
                catch (Exception)
                {
                }
                // Which canvas this page landed in, and what uGUI projects with:
                // a wrong camera here maps the frame to (0,0) and makes every hit
                // test answer "outside", which looks exactly like a page nobody
                // can touch.
                string canvasInfo = "none";
                try
                {
                    if (_uiCanvas != null)
                    {
                        Camera eventCam = UiEventCamera();
                        canvasInfo = _uiCanvas.renderMode.ToString()
                            + " worldCamera=" + (_uiCanvas.worldCamera != null
                                ? _uiCanvas.worldCamera.name : "none")
                            + " eventCamera=" + (eventCam != null ? eventCam.name : "none")
                            + " mainCamera=" + (Camera.main != null ? "yes" : "none");
                    }
                }
                catch (Exception)
                {
                }
                LogInfo("PDA metrics: screen " + Screen.width + "x" + Screen.height
                    + ", canvas scale " + scale + ", reference " + reference
                    + ", page " + page + ", preview " + preview
                    + ", toolbar " + toolbar + ".");
                LogInfo("PDA canvas: " + canvasInfo + ".");
                try
                {
                    // The layer table and the player camera's mask: the preview
                    // has to live on a layer the render pipeline accepts and the
                    // world camera does not draw.
                    System.Text.StringBuilder layers = new System.Text.StringBuilder();
                    for (int i = 0; i < 32; i++)
                    {
                        layers.Append(' ').Append(i).Append('=')
                            .Append(LayerMask.LayerToName(i) ?? "-");
                    }
                    Camera mainCam = Camera.main;
                    LogInfo("PDA layers:" + layers + "; player camera mask 0x"
                        + (mainCam != null ? mainCam.cullingMask.ToString("X8") : "?")
                        + ", preview layer " + PreviewLayer + ".");
                }
                catch (Exception e)
                {
                    LogWarning("PDA layer dump failed: " + e.Message);
                }
            }
            catch (Exception e)
            {
                LogWarning("PDA metrics failed: " + e.Message);
            }
        }
#endif

        public override void Open()
        {
            _open = true;
            if (UiText.English != _uiEnglish)
            {
                // Changed from the console while the PDA was closed.
                RebuildUi();
            }
            ApplyPageRect();
            Show(true);
            EnsureRig();
            _previewDirty = true;
#if ANDROID_PORT
            _previewRectLogged = false;
#endif
            MikuPlayerReplacerPlugin p = Plugin;
            _lastGeneration = !ReferenceEquals(p, null) ? p.BuildGeneration : -1;
            _lastModelId = !ReferenceEquals(p, null) ? p.ActiveModelId : null;
            if (!ReferenceEquals(p, null) && !p.PreviewBuilt && !p.ApplyingModel && p.ModelCount > 0)
            {
                // First open: preload the model that is currently worn so the page
                // always starts with something on screen.
                int active = p.ActiveModelIndex;
                if (active >= 0)
                {
                    p.PreviewModelAt(active);
                }
            }
            _lastPreviewGeneration = !ReferenceEquals(p, null) ? p.PreviewGeneration : -1;
            BuildModelList();
            BuildMaterialList();
            UpdateStatus();
#if ANDROID_PORT
            LogPdaMetrics();
            _previewWarmupUntil = Time.unscaledTime + PreviewWarmupSeconds;
#endif
        }

        public override void Close()
        {
            _open = false;
            Show(false);
#if ANDROID_PORT
            ReleasePreviewFrame();
#endif
        }

        public override void OnClosePDA()
        {
            ReleaseController();
            _open = false;
            Show(false);
#if ANDROID_PORT
            ReleasePreviewFrame();
#endif
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.SaveConfigIfDirty();
            }
        }

        public override void OnWarmUp()
        {
            // WarmUp is called once while the PDA is closed. Building the page is
            // cheap; the preview only runs while the page is actually visible.
        }

        private bool IsShowing
        {
            get
            {
                if (!_open || _pdaUi == null)
                {
                    return false;
                }
                Player player = Player.main;
                if (player == null)
                {
                    return false;
                }
                PDA pda = player.GetPDA();
                if (pda == null || !pda.isInUse)
                {
                    return false;
                }
                return _pdaUi.currentTabType == Tab;
            }
        }

        internal void HostLateUpdate()
        {
#if ANDROID_PORT
            // The pipeline drew the preview camera after last frame's LateUpdate;
            // put the renderers back and turn the camera off before this frame's
            // render, and read what actually landed in the texture.
            if (_previewFramePending)
            {
                ReleasePreviewFrame();
                ProbePreviewTexture();
            }
#endif
            if (!IsShowing)
            {
                ReleaseController();return;
            }
            if (UiText.English != _uiEnglish)
            {
                // Changed from the console with this page still open.
                RebuildUi();
                return;
            }
            MikuPlayerReplacerPlugin p = Plugin;
            if (ReferenceEquals(p, null))
            {
                return;
            }

#if ANDROID_PORT
            // The camera view can change from the two-finger hold while the
            // page is open; keep the button label in step.
            RefreshViewButton();
#endif

            if (p.BuildGeneration != _lastGeneration || p.ActiveModelId != _lastModelId ||
                p.PreviewGeneration != _lastPreviewGeneration)
            {
                _lastGeneration = p.BuildGeneration;
                _lastModelId = p.ActiveModelId;
                _lastPreviewGeneration = p.PreviewGeneration;
                RefreshTunableValues();
                BuildModelList();
                BuildMaterialList();
            }

            // Applying a model tears the preview down and leaves the page empty until
            // the worn model finishes building. Put a preview of the (now current)
            // model back as soon as that happens; it reuses the worn assets, so it is
            // cheap. Only once per build, so a model that cannot be previewed does not
            // retry every frame.
            if (!p.ApplyingModel && !p.PreviewBuilt && !p.PreviewPending && !p.PreviewRequested && p.IsModelBuilt && p.ModelCount > 0 &&
                p.BuildGeneration != _lastAutoPreviewGen)
            {
                _lastAutoPreviewGen = p.BuildGeneration;
                int active = p.ActiveModelIndex;
                if (active >= 0)
                {
                    p.PreviewModelAt(active);
                }
            }

            UpdateStatus();
            UpdateController();

            bool canRender = PdaPreviewPolicy.Show(p.PreviewBuilt,_hasPreviewFrame);
            if (_previewImage != null && _previewImage.enabled != canRender)
            {
                _previewImage.enabled = canRender;
            }
            if (!canRender)
            {
                return;
            }
            // A model was just clicked and is still parsing/decoding. The copy on
            // screen is the previous preview; leave its last frame alone (the view
            // was reset under it) until the clicked model's T-pose is ready.
            if (!PdaPreviewPolicy.Render(p.PreviewBuilt,p.PreviewPending))
            {
                return;
            }
            EnsureRig();
            if (_camera == null)
            {
                return;
            }
#if ANDROID_PORT
            LogPreviewRectOnce();
            // Fingers over the preview: one drags to orbit, two pinch to zoom and
            // slide to pan. It runs here rather than through uGUI's drag handlers
            // because an injected managed component cannot implement uGUI's
            // interfaces on IL2CPP - that is why the preview did not move at all
            // on the phone.
            HandlePreviewTouch();
#endif

            // Keep the render texture at the frame's aspect. The rect is only
            // laid out once the page has been shown, so this can happen on the
            // first update after opening (or after a UI scale change).
            float aspect = PreviewAspect;
            if (_rt == null || Mathf.Abs(aspect - _rtAspect) > 0.02f)
            {
                CreateRenderTexture();
            }

            // The standalone preview is a static T-pose, so it only needs to be
            // drawn when the model, the camera or a visibility toggle changed.
            // Pending selections never render the worn character.
            bool standalone = p.PreviewBuilt;
#if ANDROID_PORT
            // Every probe reads back one frame, so every probe frame has to draw.
            if (PreviewProbeCount > 0)
            {
                _previewDirty = true;
            }
            // The first frames of a freshly built preview can be drawn before the
            // model's hierarchy is active, and the pipeline still clears the
            // texture for them: the page then sat on an empty (probe: magenta)
            // frame until the player happened to rotate the model. Draw a few
            // more frames after every build and after every open so the texture
            // is left on a real one.
            if (p.PreviewGeneration != _lastRenderPreviewGen)
            {
                _previewWarmupUntil = Time.unscaledTime + PreviewWarmupSeconds;
            }
            if (Time.unscaledTime < _previewWarmupUntil)
            {
                _previewDirty = true;
            }
#endif
            bool needsRender = _previewDirty || !standalone ||
                p.PreviewGeneration != _lastRenderPreviewGen ||
                _orbitYaw != _lastRenderYaw || _orbitPitch != _lastRenderPitch ||
                _zoom != _lastRenderZoom || _panX != _lastRenderPanX ||
                _panY != _lastRenderPanY;
            if (!needsRender)
            {
                return;
            }
            // Coalesce input into one draw. Keep the pending state until it is
            // drawn, so the final mouse/slider movement cannot be dropped.
            if (Time.unscaledTime < _nextPreviewRender) return;
            _nextPreviewRender = Mathf.Max(_nextPreviewRender + 1f / 45f,
                Time.unscaledTime + 0.001f);
            _previewDirty = false;
            _lastRenderPreviewGen = p.PreviewGeneration;
            _hasPreviewFrame = true;
            _lastRenderYaw = _orbitYaw;
            _lastRenderPitch = _orbitPitch;
            _lastRenderZoom = _zoom;
            _lastRenderPanX = _panX;
            _lastRenderPanY = _panY;

            if (_light != null)
            {
                _light.transform.rotation =
                    Quaternion.Euler(35f, _camera.transform.eulerAngles.y + 25f, 0f);
            }
            if (_previewUiProbeLeft > 0)
            {
                // One-shot: says whether the white rectangle is the image holding a
                // real render texture or the image falling back to a null texture.
                _previewUiProbeLeft--;
                Texture tex = _previewImage != null ? _previewImage.texture : null;
                p.LogInfo(string.Format(
                    "Preview UI probe: image={0} enabled={1} tex={2} rtActive={3} camOn={4} imgColor={5}",
                    _previewImage != null,
                    _previewImage != null && _previewImage.enabled,
                    tex != null ? tex.name + "/" + tex.GetType().Name : "null",
                    RenderTexture.active != null ? RenderTexture.active.name : "null",
                    _camera != null && _camera.enabled,
                    _previewImage != null ? _previewImage.color : Color.clear));
            }
#if ANDROID_PORT
            // URP draws nothing for Camera.Render(), so hand the frame to the
            // pipeline: the rig is set up here, the camera is enabled for this
            // frame only and the engine renders it after LateUpdate. The next
            // HostLateUpdate turns it off again and puts the renderers back.
            p.PreviewEngineDriven = true;
            try
            {
                p.TickPreview(_camera, _light, _orbitYaw, _orbitPitch, _zoom, _panX, _panY);
            }
            finally
            {
                p.PreviewEngineDriven = false;
            }
            if (_camera.enabled)
            {
                _previewFramePending = true;
            }
#else
            p.TickPreview(_camera, _light, _orbitYaw, _orbitPitch, _zoom, _panX, _panY);
#endif
        }

#if ANDROID_PORT
        /// <summary>
        /// Turns the preview camera off and restores the renderers the engine
        /// frame left on the preview layer. Safe to call when nothing is pending.
        /// </summary>
        private void ReleasePreviewFrame()
        {
            if (!_previewFramePending)
            {
                return;
            }
            _previewFramePending = false;
            if (_camera != null)
            {
                _camera.enabled = false;
            }
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.EndPreviewFrame();
            }
        }

        /// <summary>
        /// Turns the fingers over the preview into camera moves. A phone has one
        /// pointer and no wheel, so the PC gesture (left drag orbits, wheel zooms,
        /// right drag pans) cannot be reproduced; the touch equivalent is one
        /// finger to orbit, two to pinch-zoom and slide-pan, and a double tap to
        /// frame the model again.
        /// </summary>
        private void HandlePreviewTouch()
        {
            int fingers = AndroidInput.Touches(_touchPoints);
            if (fingers == 0)
            {
                EndGesture();
                return;
            }
            if (!_gestureLive)
            {
                // A gesture belongs to the preview only if it starts over it;
                // touches on the lists next to it must stay with the lists.
                if (!InPreview(_touchPoints[0]))
                {
                    return;
                }
                _gestureLive = true;
                _gestureFingers = fingers;
                _gestureLast = _touchPoints[0];
                _gestureOrigin = _touchPoints[0];
                _gestureStarted = Time.unscaledTime;
                if (fingers >= 2)
                {
                    _gesturePinch = ScreenspaceDistance(_touchPoints[0], _touchPoints[1]);
                    // Pan is measured on the midpoint; starting from the first
                    // finger would jump by half the pinch spread on frame one.
                    _gestureLast = (_touchPoints[0] + _touchPoints[1]) * 0.5f;
                }
                else
                {
                    _gesturePinch = 0f;
                }
                return;
            }
            if (fingers >= 2 && _gestureFingers < 2)
            {
                // A second finger joined an orbit: continue as a pinch instead of
                // orbiting with the first finger while the other one is ignored.
                _gestureFingers = 2;
                _gesturePinch = ScreenspaceDistance(_touchPoints[0], _touchPoints[1]);
                _gestureLast = (_touchPoints[0] + _touchPoints[1]) * 0.5f;
                return;
            }
            if (_gestureFingers >= 2)
            {
                if (fingers < 2)
                {
                    // A pinch that loses a finger must not turn into an orbit
                    // with a jump; the rest of the gesture is ignored.
                    EndGesture();
                    return;
                }
                float pinch = ScreenspaceDistance(_touchPoints[0], _touchPoints[1]);
                if (_gesturePinch > 1f && pinch > 1f)
                {
                    // Fingers apart = closer look. OnPreviewScroll takes wheel
                    // notches, so pass the log ratio instead of a fixed step.
                    OnPreviewScroll(Mathf.Log(_gesturePinch / pinch) / Mathf.Log(0.9f));
                }
                _gesturePinch = pinch;
                Vector2 centroid = (_touchPoints[0] + _touchPoints[1]) * 0.5f;
                OnPreviewPan(centroid - _gestureLast);
                _gestureLast = centroid;
                NoteGesture("pinch", fingers);
                return;
            }
            Vector2 delta = _touchPoints[0] - _gestureLast;
            if (delta.x != 0f || delta.y != 0f)
            {
                OnPreviewDrag(delta);
                _gestureLast = _touchPoints[0];
                NoteGesture("orbit", fingers);
            }
        }

        /// <summary>
        /// One throttled line per gesture while the preview probe is armed: the
        /// only way to tell a gesture that never reached the page from one that
        /// did and produced no visible change.
        /// </summary>
        private void NoteGesture(string kind, int fingers)
        {
            if (PreviewProbeCount <= 0 || Time.unscaledTime < _nextGestureLog)
            {
                return;
            }
            _nextGestureLog = Time.unscaledTime + 0.5f;
            LogInfo("Preview gesture: " + kind + " fingers=" + fingers
                + " yaw=" + _orbitYaw.ToString("F1")
                + " pitch=" + _orbitPitch.ToString("F1")
                + " zoom=" + _zoom.ToString("F2")
                + " pan=" + _panX.ToString("F0") + "," + _panY.ToString("F0") + ".");
        }

        /// <summary>
        /// The preview's place on the phone screen, measured once the page has
        /// been laid out. The metrics line runs while the page is being opened,
        /// before the canvas has laid the frame out, so its numbers were all
        /// zero and a test could not find the frame.
        /// </summary>
        private void LogPreviewRectOnce()
        {
            if (_previewRectLogged || _previewImage == null)
            {
                return;
            }
            try
            {
                Rect rect = _previewImage.rectTransform.rect;
                if (rect.width < 1f || rect.height < 1f)
                {
                    return;
                }
                Vector3[] box = new Vector3[4];
                _previewImage.rectTransform.GetWorldCorners(box);
                Camera uiCamera = UiEventCamera();
                Vector2 min = ScreenPointOf(uiCamera, box[0]);
                Vector2 max = ScreenPointOf(uiCamera, box[2]);
                _previewRectLogged = true;
                LogInfo("PDA preview rect: screen (" + min.x.ToString("F0") + ","
                    + min.y.ToString("F0") + ")-(" + max.x.ToString("F0") + ","
                    + max.y.ToString("F0") + ") size " + rect.width.ToString("F0")
                    + "x" + rect.height.ToString("F0") + " world "
                    + box[0].ToString("F2") + " / " + box[2].ToString("F2") + ".");
            }
            catch (Exception e)
            {
                LogWarning("PDA UI probe failed: " + e.Message);
            }
        }

        /// <summary>
        /// World point to screen pixels. Goes through the camera directly: the
        /// RectTransformUtility overload answered (0,0) for this world-space
        /// canvas, which is also why the automated swipe had no target.
        /// </summary>
        /// <summary>Vector formatting for the log. The interop Vector2 only
        /// carries a ToString(format, provider) overload.</summary>
        private static string Fmt(Vector2 v, string format)
        {
            return "(" + v.x.ToString(format) + "," + v.y.ToString(format) + ")";
        }

        private static Vector2 ScreenPointOf(Camera cam, Vector3 world)
        {
            if (cam != null)
            {
                Vector3 p = cam.WorldToScreenPoint(world);
                return new Vector2(p.x, p.y);
            }
            return new Vector2(world.x, world.y);
        }

        /// <summary>Ends the current gesture and notices a double tap, which
        /// re-frames the model: the phone equivalent of a "reset view" button.</summary>
        private void EndGesture()
        {
            if (!_gestureLive)
            {
                return;
            }
            _gestureLive = false;
            bool tap = _gestureFingers == 1
                && Time.unscaledTime - _gestureStarted < 0.3f
                && ScreenspaceDistance(_touchPoints[0], _gestureOrigin) < 24f;
            // _touchPoints holds the last positions seen with a finger down; the
            // finger that just lifted is still there, so the distance above is
            // the movement of the whole touch.
            if (!tap)
            {
                _tapTime = -1f;
                return;
            }
            if (_tapTime >= 0f && Time.unscaledTime - _tapTime < 0.4f)
            {
                _tapTime = -1f;
                ResetPreviewView();
                _previewDirty = true;
                NoteGesture("reset", 1);
            }
            else
            {
                _tapTime = Time.unscaledTime;
            }
        }

        /// <summary>
        /// Reads the preview texture back and reports how much of it is opaque.
        /// The pixels are data, not a picture: a preview that renders nothing and
        /// one that renders a model off-frame look identical in a log otherwise.
        /// Runs only when the page asks for it (debug file), because the readback
        /// stalls the GPU for a frame.
        /// </summary>
        private void ProbePreviewTexture()
        {
            if (PreviewProbeCount <= 0 || _rt == null || !_rt.IsCreated())
            {
                return;
            }
            PreviewProbeCount--;
            RenderTexture previous = RenderTexture.active;
            Texture2D read = null;
            try
            {
                int w = _rt.width;
                int h = _rt.height;
                RenderTexture.active = _rt;
                read = new Texture2D(w, h, TextureFormat.RGBA32, false);
                read.ReadPixels(new Rect(0f, 0f, w, h), 0, 0);
                read.Apply();
                int stepX = Mathf.Max(1, w / 48);
                int stepY = Mathf.Max(1, h / 27);
                int lit = 0;
                int samples = 0;
                float maxAlpha = 0f;
                float sumR = 0f;
                float sumG = 0f;
                float sumB = 0f;
                for (int y = 0; y < h; y += stepY)
                {
                    for (int x = 0; x < w; x += stepX)
                    {
                        Color c = read.GetPixel(x, y);
                        samples++;
                        if (c.a > maxAlpha)
                        {
                            maxAlpha = c.a;
                        }
                        if (c.a > 0.05f)
                        {
                            lit++;
                            sumR += c.r;
                            sumG += c.g;
                            sumB += c.b;
                        }
                    }
                }
                Color corner = read.GetPixel(2, h - 3);
                LogInfo("Preview texture: " + w + "x" + h
                    + ", corner (" + corner.r.ToString("F2") + ","
                    + corner.g.ToString("F2") + "," + corner.b.ToString("F2") + ","
                    + corner.a.ToString("F2") + ")"
                    + ", lit " + lit + "/" + samples + " sample(s)"
                    + (lit > 0
                        ? " (" + (lit * 100 / Mathf.Max(1, samples)) + "%), mean ("
                            + (sumR / lit).ToString("F2") + ","
                            + (sumG / lit).ToString("F2") + ","
                            + (sumB / lit).ToString("F2") + ")"
                        : "")
                    + ", max alpha " + maxAlpha.ToString("F2")
                    + ", camera at "
                    + (_camera != null ? _camera.transform.position.ToString("F2") : "?")
                    + ", preview built " + (Plugin != null && Plugin.PreviewBuilt) + ".");
            }
            catch (Exception e)
            {
                LogWarning("Preview texture probe failed: " + e.Message);
            }
            finally
            {
                RenderTexture.active = previous;
                if (read != null)
                {
                    Destroy(read);
                }
            }
        }

        /// <summary>Plain scalar distance: the interop Vector2 has no static
        /// Distance, and a marshalled call per frame is wasted work anyway.</summary>
        private static float ScreenspaceDistance(Vector2 a, Vector2 b)
        {
            float dx = a.x - b.x;
            float dy = a.y - b.y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private bool InPreview(Vector2 screenPoint)
        {
            if (_previewImage == null || !_previewImage.gameObject.activeInHierarchy)
            {
                return false;
            }
            return RectTransformUtility.RectangleContainsScreenPoint(
                _previewImage.rectTransform, screenPoint, UiEventCamera());
        }

        /// <summary>
        /// The camera uGUI itself uses to turn a screen point into a point on
        /// this page's canvas. The page lives in the game's PDA canvas, which is
        /// not a plain overlay one; passing the wrong camera here makes every
        /// hit test answer "outside" and is how the preview ended up with no
        /// gestures at all on the phone.
        /// </summary>
        private Camera UiEventCamera()
        {
            Canvas canvas = _uiCanvas;
            if (canvas == null)
            {
                return null;
            }
            try
            {
                GraphicRaycaster raycaster = canvas.GetComponent<GraphicRaycaster>();
                if (raycaster != null)
                {
                    return raycaster.eventCamera;
                }
            }
            catch (Exception)
            {
            }
            try
            {
                if (canvas.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    return null;
                }
                return canvas.worldCamera != null ? canvas.worldCamera : Camera.main;
            }
            catch (Exception)
            {
                return null;
            }
        }
#endif

        private void UpdateStatus()
        {
            if (_statusText == null)
            {
                return;
            }
            MikuPlayerReplacerPlugin p = Plugin;
            string message;
            if (!ReferenceEquals(p, null) && !p.MasterEnabled)
            {
                message = UiText.T("MMS 已关闭（按 F2 打开控制台开启）",
                    "MMS is off (open the console with F2 to enable it)");
            }
            else if (!ReferenceEquals(p,null) && p.PreviewRequested && !p.PreviewPending && !p.PreviewBuilt)
            {
                message = UiText.T("预览未就绪，请重新选择模型", "Preview unavailable; select a model to retry");
            }
            else if (ReferenceEquals(p, null) || p.PreviewPending || !p.PreviewBuilt)
            {
                message = UiText.T("正在加载模型…", "Loading model...");
            }
            else
            {
                message = "";
            }
            if (_statusText.text != message)
            {
                _statusText.text = message;
            }
            _statusText.enabled = message.Length > 0;
        }

        private void Show(bool on)
        {
            if (_group != null)
            {
                _group.alpha = on ? 1f : 0f;
                _group.interactable = on;
                _group.blocksRaycasts = on;
            }
        }

        // ---- preview rig ---------------------------------------------------

        private void EnsureRig()
        {
            if (_camera != null)
            {
                return;
            }
            GameObject camGo = new GameObject("MikuPdaPreviewCamera");
            camGo.hideFlags = HideFlags.HideAndDontSave;
            _camera = camGo.AddComponent<Camera>();
            _camera.enabled = false;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            // Transparent clear: the rendered doll floats on the PDA page instead of
            // sitting on a solid rectangle.
            _camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _camera.fieldOfView = 30f;
            _camera.nearClipPlane = 0.05f;
            _camera.farClipPlane = 60f;
            _camera.useOcclusionCulling = false;
            _camera.allowHDR = false;
            _camera.allowMSAA = false;
            _camera.cullingMask = 1 << PreviewLayer;
            _camera.stereoTargetEye = StereoTargetEyeMask.None;

            CreateRenderTexture();

            GameObject lightGo = new GameObject("MikuPdaPreviewLight");
            lightGo.hideFlags = HideFlags.HideAndDontSave;
            _light = lightGo.AddComponent<Light>();
            _light.color = new Color(1f, 0.97f, 0.94f, 1f);
            _light.shadows = LightShadows.None;
            _light.cullingMask = 1 << PreviewLayer;
#if ANDROID_PORT
            // The preview is drawn on the Default layer, which the sun already
            // lights everywhere; a directional key light on that layer would
            // brighten the whole sea from the stage. A bright point light beside
            // the preview camera reaches the doll and nothing else.
            _light.type = LightType.Point;
            _light.range = 15f;
            _light.intensity = 1.5f;
#else
            _light.type = LightType.Directional;
            _light.intensity = 1.1f;
#endif
            _light.enabled = false;
        }

        private float PreviewAspect
        {
            get
            {
                if (_previewImage != null)
                {
                    Rect rect = _previewImage.rectTransform.rect;
                    if (rect.width > 1f && rect.height > 1f)
                    {
                        return Mathf.Clamp(rect.width / rect.height, 0.4f, 4f);
                    }
                }
                return 16f / 9f;
            }
        }

        /// <summary>
        /// The image fills the whole preview frame, so the render texture (and
        /// with it the camera projection) is built at the frame's own aspect
        /// instead of a square. Height is fixed; the width follows the frame.
        /// </summary>
        private void CreateRenderTexture()
        {
            _hasPreviewFrame = false;
            float aspect = PreviewAspect;
            int height = _previewImage != null
                ? Mathf.Clamp(Mathf.CeilToInt(_previewImage.rectTransform.rect.height), 320, 640)
                : 512;
            int width = Mathf.Clamp(Mathf.RoundToInt(height * aspect), 320, 2048);
            RenderTexture rt = new RenderTexture(width, height, 24,
                RenderTextureFormat.ARGB32);
            rt.name = "MikuPdaPreview";
            rt.antiAliasing = 1;
            rt.Create();

            if (_camera != null)
            {
                _camera.targetTexture = null;
                _camera.targetTexture = rt;
                _camera.aspect = (float)width / height;
            }
            if (_previewImage != null)
            {
                _previewImage.texture = rt;
            }
            if (_rt != null)
            {
                _rt.Release();
                Destroy(_rt);
            }
            _rt = rt;
            _rtAspect = aspect;
            _previewDirty = true;
        }

        private void OnDestroy()
        {
            ReleaseController();
            if (_camera != null)
            {
                _camera.targetTexture = null;
                Destroy(_camera.gameObject);
                _camera = null;
            }
            if (_rt != null)
            {
                _rt.Release();
                Destroy(_rt);
                _rt = null;
            }
            if (_light != null)
            {
                Destroy(_light.gameObject);
                _light = null;
            }
        }

        // ---- page construction ---------------------------------------------

        private void BuildUi()
        {
            if (_root == null)
            {
                return;
            }

            // Left column: the model list.
            RectTransform left = NewRect("ModelColumn", _root);
            left.anchorMin = new Vector2(0f, 0f);
            left.anchorMax = new Vector2(0f, 1f);
            left.pivot = new Vector2(0f, 0.5f);
            left.offsetMin = new Vector2(0f, 0f);
            // Model names are long and the row text is bigger on a phone, so the
            // list column takes the extra width there.
            left.offsetMax = new Vector2(ListColumnWidth, 0f);
            NewImage(left, PanelColor);

            NewHeader(left, UiText.T("模型列表", "Models"), 0f);
            ScrollRect modelScroll = NewScroll(left, "ModelScroll", out _modelContent);
            RectTransform modelRt = MmsObjects.AsRect(modelScroll.transform);
            float buttonH = TouchRow(30f);
            Stretch(modelRt, 0f, Mathf.Max(40f, 8f + buttonH), 0f, 40f);

            // Clicking a model only preloads it into the T-pose preview; this
            // button is what actually puts it on the character.
            Button apply = NewButton(left, UiText.T("应用模型", "Apply model"),
                AccentColor, TouchFont(16));
            RectTransform applyRt = MmsObjects.AsRect(apply.transform);
            applyRt.anchorMin = new Vector2(0f, 0f);
            applyRt.anchorMax = new Vector2(1f, 0f);
            applyRt.pivot = new Vector2(0.5f, 0f);
            applyRt.offsetMin = new Vector2(ListColumnWidth * 0.5f + 2f, 4f);
            applyRt.offsetMax = new Vector2(-4f, 4f + buttonH);
            apply.onClick.AddListener(MmsDelegates.Act(OnApplyClicked));

            Button refresh = NewButton(left, UiText.T("刷新列表", "Refresh list"),
                RowColor, TouchFont(16));
            RectTransform refreshRt = MmsObjects.AsRect(refresh.transform);
            refreshRt.anchorMin = new Vector2(0f, 0f);
            refreshRt.anchorMax = new Vector2(1f, 0f);
            refreshRt.pivot = new Vector2(0.5f, 0f);
            refreshRt.offsetMin = new Vector2(4f, 4f);
            refreshRt.offsetMax = new Vector2(-(ListColumnWidth * 0.5f + 2f), 4f + buttonH);
            refresh.onClick.AddListener(MmsDelegates.Act(OnRefreshClicked));

            // Right column.
            RectTransform right = NewRect("RightColumn", _root);
            right.anchorMin = new Vector2(0f, 0f);
            right.anchorMax = new Vector2(1f, 1f);
            right.offsetMin = new Vector2(ListColumnWidth + 12f, 0f);
            right.offsetMax = new Vector2(0f, 0f);

            RectTransform previewArea = NewRect("PreviewArea", right);
            previewArea.anchorMin = new Vector2(0f, 0.42f);
            previewArea.anchorMax = new Vector2(1f, 1f);
            previewArea.offsetMin = Vector2.zero;
            previewArea.offsetMax = Vector2.zero;
#if ANDROID_PORT
            // There is no wheel and no right button on a phone, so the hint has to
            // name the gestures the page actually listens for.
            NewHeader(previewArea,
                UiText.T("预览（单指旋转 · 双指缩放/平移 · 双击复位）",
                    "Preview (drag: rotate, pinch: zoom/pan, double-tap: reset)"), 0f);
#else
            NewHeader(previewArea,
                UiText.T("预览（拖动旋转 · 滚轮缩放 · 右键平移）",
                    "Preview (drag: rotate, wheel: zoom, right-drag: pan)"), 0f);
#endif

            RectTransform frame = NewRect("Frame", previewArea);
            Stretch(frame, 0f, 0f, 0f, 34f);
            // Light translucent panel: the preview itself is rendered with a
            // transparent background, so the page behind it shows through instead
            // of a solid rectangle.
            Image frameImage = NewImage(frame, new Color(0f, 0.05f, 0.06f, 0.35f));

            RectTransform rawGo = NewRect("Preview", frame);
            Stretch(rawGo, 4f, 4f, 4f, 4f);
            _previewImage = rawGo.gameObject.AddComponent<RawImage>();
            _previewImage.raycastTarget = false;
            _previewImage.enabled = false;
            // The render texture is built to the frame's own aspect (see
            // CreateRenderTexture), so the image can simply fill the frame
            // instead of being forced into a square.

            _statusText = NewText(frame, UiText.T("正在加载模型…", "Loading model..."),
                18, DimColor, TextAnchor.MiddleCenter);
            Stretch(_statusText.rectTransform, 8f, 8f, 8f, 8f);

            // Drag surface on top of the preview: dragging orbits the preview camera
            // around the character. The image is fully transparent but still catches
            // the pointer, so the page never has to touch the world model's transform.
            RectTransform drag = NewRect("PreviewDrag", frame);
            Stretch(drag, 4f, 4f, 4f, 4f);
            Image dragImage = drag.gameObject.AddComponent<Image>();
            dragImage.color = new Color(0f, 0f, 0f, 0f);
            dragImage.raycastTarget = true;
            PreviewDragHandler dragHandler = drag.gameObject.AddComponent<PreviewDragHandler>();
            dragHandler.Owner = this;

            RectTransform bottom = NewRect("Bottom", right);
            bottom.anchorMin = new Vector2(0f, 0f);
            bottom.anchorMax = new Vector2(1f, 0.42f);
            bottom.offsetMin = Vector2.zero;
            bottom.offsetMax = new Vector2(0f, -8f);

            RectTransform parts = NewRect("Parts", bottom);
            parts.anchorMin = new Vector2(0f, 0f);
            parts.anchorMax = new Vector2(0.5f, 1f);
            parts.offsetMin = new Vector2(0f, 0f);
            parts.offsetMax = new Vector2(-6f, 0f);
            NewImage(parts, PanelColor);

            NewHeader(parts, UiText.T("部位隐藏（按材质）", "Parts (hide by material)"), 0f);
            Button showAll = NewButton(parts, UiText.T("全部显示", "Show all"),
                RowColor, TouchFont(15));
            RectTransform showAllRt = MmsObjects.AsRect(showAll.transform);
            showAllRt.anchorMin = new Vector2(1f, 1f);
            showAllRt.anchorMax = new Vector2(1f, 1f);
            showAllRt.pivot = new Vector2(1f, 1f);
            showAllRt.anchoredPosition = new Vector2(-4f, -2f);
#if ANDROID_PORT
            showAllRt.sizeDelta = new Vector2(UiText.English ? 132f : 100f,
                TouchRow(26f));
#else
            showAllRt.sizeDelta = new Vector2(84f, 26f);
#endif
            showAll.onClick.AddListener(MmsDelegates.Act(OnShowAllClicked));

            ScrollRect matScroll = NewScroll(parts, "PartScroll", out _materialContent);
            Stretch(MmsObjects.AsRect(matScroll.transform), 4f, 4f, 4f,
                TouchRow(26f) + 10f);

            RectTransform tune = NewRect("Tune", bottom);
            tune.anchorMin = new Vector2(0.5f, 0f);
            tune.anchorMax = new Vector2(1f, 1f);
            tune.offsetMin = new Vector2(6f, 0f);
            tune.offsetMax = new Vector2(0f, 0f);
            NewImage(tune, PanelColor);
            NewHeader(tune, UiText.T("调整（拖动立即生效）",
                "Tuning (applies instantly)"), 0f);

            ScrollRect tuneScroll = NewScroll(tune, "TuneScroll", out _tuneContent);
            Stretch(MmsObjects.AsRect(tuneScroll.transform), 4f, 4f, 4f, 36f);

            BuildTunables();
            _uiEnglish = UiText.English;
        }

        /// <summary>
        /// Throws the page away and builds it again, so the labels come out in the
        /// current language. Only called when the language actually changed: the
        /// preview camera and its render texture are kept, the new image is simply
        /// given the same texture back.
        /// </summary>
        private void RebuildUi()
        {
            if (_root != null)
            {
                for (int i = _root.childCount - 1; i >= 0; i--)
                {
                    Destroy(_root.GetChild(i).gameObject);
                }
            }
            _statusText = null;
            _previewImage = null;
            _modelContent = null;
            _materialContent = null;
            _tuneContent = null;
            PdaModelRows.Reset(_modelButtons,_modelLabels,_modelRowLayouts);
            _modelBrowseKey=null;
            _materialRows.Clear();
            _materialListKey = null;
            BuildUi();
            if (_rt != null && _previewImage != null)
            {
                _previewImage.texture = _rt;
            }
            _previewDirty = true;
        }

        /// <summary>One collapsible group in the tuning list. The rows stay direct
        /// children of the scroll content (so the existing layout group keeps
        /// working); collapsing simply deactivates them.</summary>
        private Dictionary<GameObject,TuningFeature> _tuningFeatures=new Dictionary<GameObject,TuningFeature>();
        private List<TuneSection> _tuningSections=new List<TuneSection>();
        private bool TunableAvailable(GameObject row){TuningFeature feature;return _tuningFeatures==null||!_tuningFeatures.TryGetValue(row,out feature)||(!ReferenceEquals(Plugin,null)&&Plugin.HasTuningFeature(feature));}
        private static GameObject TuningRowRoot(GameObject row){return row!=null&&row.GetComponent<Slider>()!=null&&row.transform.parent!=null&&row.transform.parent.name=="SliderRow"?row.transform.parent.gameObject:row;}
        private void TuningRule(GameObject row,TuningFeature feature){row=TuningRowRoot(row);if(row!=null)_tuningFeatures[row]=feature;}
        private sealed class TuneSection
        {
            internal Text State;
            internal GameObject Header;
            internal Func<GameObject,bool> Available;
            internal readonly List<GameObject> Rows = new List<GameObject>();
            internal bool Expanded;
        }

        private TuneSection NewSection(Transform parent, string title, bool expanded)
        {
            RectTransform header = NewRect("Section", parent);
            LayoutElement le = header.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = TouchRow(30f);
            le.minHeight = TouchRow(30f);

            Image image = header.gameObject.AddComponent<Image>();
            image.sprite = PdaUiAssets.White;
            image.color = RowColor;
            image.raycastTarget = true;
            Button button = header.gameObject.AddComponent<Button>();
            button.targetGraphic = image;

            Text titleText = NewText(header, title, TouchFont(17), TextColor,
                TextAnchor.MiddleLeft);
            Stretch(titleText.rectTransform, 10f, 0f, 76f, 0f);
            Text state = NewText(header, SectionStateLabel(expanded), TouchFont(14),
                DimColor, TextAnchor.MiddleRight);
            Stretch(state.rectTransform, 10f, 0f, 10f, 0f);

            TuneSection section = new TuneSection();
            section.State = state;
            section.Header=header.gameObject;section.Available=TunableAvailable;if(_tuningSections==null)_tuningSections=new List<TuneSection>();_tuningSections.Add(section);
            section.Expanded = expanded;
            button.onClick.AddListener(MmsDelegates.Act(() => SetSectionExpanded(section, !section.Expanded)));
            return section;
        }

        private static string SectionStateLabel(bool expanded)
        {
            return expanded
                ? UiText.T("收起", "Collapse")
                : UiText.T("展开", "Expand");
        }

        private static void AddRow(TuneSection section, GameObject row)
        {
            row=TuningRowRoot(row);
            if (row == null)
            {
                return;
            }
            section.Rows.Add(row);
            row.SetActive(section.Expanded);
        }

        private static void SetSectionExpanded(TuneSection section, bool expanded)
        {
            section.Expanded = expanded;
            if(section.Header!=null)section.Header.SetActive(section.Rows.Exists(row=>row!=null&&(section.Available==null||section.Available(row))));
            if (section.State != null)
            {
                section.State.text = SectionStateLabel(expanded);
            }
            for (int i = 0; i < section.Rows.Count; i++)
            {
                if (section.Rows[i] != null)
                {
                    section.Rows[i].SetActive(expanded&&(section.Available==null||section.Available(section.Rows[i])));
                }
            }
            if (section.Rows.Count > 0 && section.Rows[0] != null)
            {
                LayoutRebuilder.MarkLayoutForRebuild(
                    MmsObjects.AsRect(section.Rows[0].transform.parent));
            }
        }

        private void BuildTunables()
        {
            if(_tuningFeatures==null)_tuningFeatures=new Dictionary<GameObject,TuningFeature>();else _tuningFeatures.Clear();if(_tuningSections==null)_tuningSections=new List<TuneSection>();else _tuningSections.Clear();
            MikuPlayerReplacerPlugin p = Plugin;
            if (ReferenceEquals(p, null) || _tuneContent == null)
            {
                return;
            }

            // Every group starts collapsed: there are enough knobs now that the
            // panel was an endless wall of rows.
            TuneSection hair = NewSection(_tuneContent, UiText.T("头发", "Hair"), false);
            _tgHairPhysics = NewToggle(_tuneContent,
                UiText.T("头发物理", "Hair physics"),
                p.HairPhysics.Value, OnHairPhysicsChanged);
            AddRow(hair, _tgHairPhysics.gameObject);
            _tgShowHair = NewToggle(_tuneContent,
                UiText.T("第一人称显示长发", "Long hair in first person"),
                p.ShowHair.Value, OnShowHairChanged);
            AddRow(hair, _tgShowHair.gameObject);
            _slHairRootHide=NewSliderRow(_tuneContent,UiText.T("PMX 发根隐藏", "PMX root hide (mm)"),0f,5000f,p.HairRootHideLength.Value*10000f,out _valHairRootHide,OnHairRootHideChanged);
            _valHairRootHide.fontSize=12;
            _slHairRootHide.wholeNumbers=true;_valHairRootHide.text=(p.HairRootHideLength.Value*1000f).ToString("0.0")+" mm";
            AddRow(hair,_slHairRootHide.gameObject);
            _slHairProtection=NewSliderRow(_tuneContent,UiText.T("PMX 发根保护长度","PMX root protection"),0f,2000f,p.HairRootProtectionLength*10000f,out _valHairProtection,value=>{p.SetHairRootProtection(value/10000f);_valHairProtection.text=(p.HairRootProtectionLength*1000f).ToString("0.0")+" mm";});_slHairProtection.wholeNumbers=true;_valHairProtection.fontSize=12;_valHairProtection.text=(p.HairRootProtectionLength*1000f).ToString("0.0")+" mm";AddRow(hair,_slHairProtection.gameObject);
            _tgHairProtection=NewToggle(_tuneContent,UiText.T("预览标出保护段（橙色）","Highlight protected roots (orange)"),p.ShowHairProtection,value=>p.ShowHairProtection=value);AddRow(hair,_tgHairProtection.gameObject);
            var applyProtection=NewButton(_tuneContent,UiText.T("应用发根保护设置","Apply root protection"),RowColor,16);applyProtection.onClick.AddListener(MmsDelegates.Act(()=>p.ApplyHairRootProtection()));AddRow(hair,applyProtection.gameObject);
            Text contactsValue;
            var contacts=NewSliderRow(_tuneContent,UiText.T("头发碰撞精度（低值更快）","Hair contact samples (lower = faster)"),2f,4f,p.HairContactSamples.Value,out contactsValue,value=>{p.HairContactSamples.Value=Mathf.RoundToInt(value);p.MarkConfigDirty();});
            contacts.wholeNumbers=true;AddRow(hair,contacts.gameObject);
            Text precisionValue;
            var precision=NewSliderRow(_tuneContent,UiText.T("自动头发分段（重新应用生效）","Auto hair segments (reapply)"),4f,16f,p.HairSegments.Value,out precisionValue,value=>{p.HairSegments.Value=Mathf.RoundToInt(value);p.MarkConfigDirty();});
            precision.wholeNumbers=true;AddRow(hair,precision.gameObject);
            _slFringe = NewSliderRow(_tuneContent,
                UiText.T("刘海摆动", "Fringe sway"), 0f, 2f,
                p.FringeSway.Value, out _valFringe, OnFringeChanged);
            AddRow(hair, _slFringe.gameObject);
            _slStiffness = NewSliderRow(_tuneContent,
                UiText.T("头发刚度", "Hair stiffness"), 0f, 20f,
                p.HairStiffness.Value, out _valStiffness, OnStiffnessChanged);
            AddRow(hair, _slStiffness.gameObject);
            _slGravity = NewSliderRow(_tuneContent,
                UiText.T("水下重力", "Underwater gravity"), 0f, 20f,
                p.HairGravity.Value, out _valGravity, OnGravityChanged);
            AddRow(hair, _slGravity.gameObject);
            _slDamping = NewSliderRow(_tuneContent,
                UiText.T("水的阻力", "Water drag"), 0f, 20f,
                p.HairDamping.Value, out _valDamping, OnDampingChanged);
            AddRow(hair, _slDamping.gameObject);
            _slFlow = NewSliderRow(_tuneContent,
                UiText.T("附加水流强度", "Extra movement flow"), 0f, 1f,
                p.HairFlow.Value, out _valFlow, OnFlowChanged);
            AddRow(hair, _slFlow.gameObject);
            _slTwist = NewSliderRow(_tuneContent,
                UiText.T("扭转跟随", "Twist follow"), 0.3f, 20f,
                p.HairTwistFollow.Value, out _valTwist, OnTwistChanged);
            AddRow(hair, _slTwist.gameObject);

            TuneSection collisions=NewSection(_tuneContent,UiText.T("碰撞","Collisions"),false);
            _tgCollision = NewToggle(_tuneContent,
                UiText.T("头发碰撞", "Hair collision"),
                p.HairCollision.Value, OnHairCollisionChanged);
            AddRow(collisions, _tgCollision.gameObject);
            _tgLimbCollision = NewToggle(_tuneContent,
                UiText.T("四肢碰撞", "Limb collision"),
                p.LimbCollision.Value, OnLimbCollisionChanged);
            AddRow(collisions, _tgLimbCollision.gameObject);

            TuneSection cloth = NewSection(_tuneContent,
                UiText.T("裙子与衣服", "Skirt & clothing"), false);
            _tgSkirtPhysics = NewToggle(_tuneContent,
                UiText.T("裙子物理", "Skirt physics"),
                p.SkirtPhysics.Value, OnSkirtPhysicsChanged);
            AddRow(cloth, _tgSkirtPhysics.gameObject);
            _tgClothesPhysics = NewToggle(_tuneContent,
                UiText.T("衣服物理", "Clothing physics"),
                p.ClothesPhysics.Value, OnClothesPhysicsChanged);
            AddRow(cloth, _tgClothesPhysics.gameObject);
            _slSkirtStiffness = NewSliderRow(_tuneContent,
                UiText.T("裙子硬度", "Skirt stiffness"), 0.1f, 3f,
                p.SkirtStiffness.Value, out _valSkirtStiffness, OnSkirtStiffnessChanged);
            AddRow(cloth, _slSkirtStiffness.gameObject);
            _slSkirtLeash = NewSliderRow(_tuneContent,
                UiText.T("裙摆活动范围", "Sway range"), 0f, 3f,
                p.SkirtLeash.Value, out _valSkirtLeash, OnSkirtLeashChanged);
            AddRow(cloth, _slSkirtLeash.gameObject);
            _slSkirtClearance = NewSliderRow(_tuneContent,
                UiText.T("裙子与腿间隙", "Skirt-leg gap"), 0f, 0.08f,
                p.SkirtClearance.Value, out _valSkirtClearance, OnSkirtClearanceChanged);
            AddRow(cloth, _slSkirtClearance.gameObject);

            TuneSection accessory = NewSection(_tuneContent,
                UiText.T("挂件", "Accessories"), false);
            _tgAccessoryPhysics = NewToggle(_tuneContent,
                UiText.T("挂件物理", "Accessory physics"),
                p.AccessoryPhysics.Value, OnAccessoryPhysicsChanged);
            AddRow(accessory, _tgAccessoryPhysics.gameObject);

            TuneSection surface = NewSection(_tuneContent,
                UiText.T("水面", "Water surface"), false);
            _tgSurfacePhysics = NewToggle(_tuneContent,
                UiText.T("水面物理", "Surface physics"),
                p.SurfacePhysics.Value, OnSurfacePhysicsChanged);
            AddRow(surface, _tgSurfacePhysics.gameObject);
            _slAirGravity = NewSliderRow(_tuneContent,
                UiText.T("空气重力", "Air gravity"), 0f, 20f,
                p.AirGravity.Value, out _valAirGravity, OnAirGravityChanged);
            AddRow(surface, _slAirGravity.gameObject);
            _slAirDamping = NewSliderRow(_tuneContent,
                UiText.T("空气阻力", "Air drag"), 0f, 20f,
                p.AirDamping.Value, out _valAirDamping, OnAirDampingChanged);
            AddRow(surface, _slAirDamping.gameObject);

            TuneSection view = NewSection(_tuneContent, UiText.T("视角", "View"), false);
#if ANDROID_PORT
            // Camera view cycle. A button rather than a key binding: the PDA is
            // the page every touch install can reach (Android also has the
            // two-finger hold, but that one is easy to forget). The PC build
            // keeps its F5 key and gets no extra row.
            _viewModeButton = NewButton(_tuneContent,
                CameraViewLabel(p.CameraViewMode), RowColor, 16);
            LayoutElement viewLe = _viewModeButton.gameObject.AddComponent<LayoutElement>();
            viewLe.preferredHeight = 32f;
            viewLe.minHeight = 32f;
            _viewModeText = _viewModeButton.GetComponentInChildren<Text>();
            _viewModeButton.onClick.AddListener(MmsDelegates.Act(OnCycleCameraView));
            AddRow(view, _viewModeButton.gameObject);

            // The three-finger hold is the documented way in, but it is a gesture
            // nobody discovers and it depends on the touch count reaching three.
            // This page is already the one screen every install can reach, so it
            // gets a plain button as the guaranteed door to the console.
            Button console = NewButton(_tuneContent,
                UiText.T("打开 MMS 控制台（总开关 / 语言 / 音效）",
                    "Open MMS console (master switch, language, audio)"),
                RowColor, 16);
            LayoutElement consoleLe = console.gameObject.AddComponent<LayoutElement>();
            consoleLe.preferredHeight = 32f;
            consoleLe.minHeight = 32f;
            console.onClick.AddListener(MmsDelegates.Act(OnOpenConsole));
            AddRow(view, console.gameObject);
#endif
            _slHeadLook = NewSliderRow(_tuneContent,
                UiText.T("头部俯仰跟随", "Head pitch"), 0f, 1f,
                p.HeadLook.Value, out _valHeadLook, OnHeadLookChanged);
            AddRow(view, _slHeadLook.gameObject);
            _slIdleDelay = NewSliderRow(_tuneContent,
                UiText.T("待机判定延时", "Idle delay"), 0f, 10f,
                p.IdleDelay.Value, out _valIdleDelay, OnIdleDelayChanged);
            AddRow(view, _slIdleDelay.gameObject);
            _slPoseTransition = NewSliderRow(_tuneContent,
                UiText.T("动作衔接时长", "Pose blend"), 0.1f, 2f,
                p.PoseTransition.Value, out _valPoseTransition, OnPoseTransitionChanged);
            AddRow(view, _slPoseTransition.gameObject);

            TuneSection waterEffects=NewSection(_tuneContent,UiText.T("表面湿润","Surface wetness"),false);
            var waterToggle=NewToggle(_tuneContent,UiText.T("出水后保持湿润","Wet surface after leaving water"),p.SurfaceWetnessEnabled,v=>p.SurfaceWetnessEnabled=v);
            AddRow(waterEffects,waterToggle.gameObject);
            TuneSection glow = NewSection(_tuneContent, UiText.T("发光", "Glow"), false);
            _tgEmissionSceneLight=NewToggle(_tuneContent,UiText.T("光照", "Lighting"),p.EmissionSceneLight.Value,value=>{p.EmissionSceneLight.Value=value;p.MarkConfigDirty();});
            AddRow(glow,_tgEmissionSceneLight.gameObject);
            _slEmissionFill=NewSliderRow(_tuneContent,UiText.T("整体补光", "Fill light"),0f,1f,p.EmissionFill.Value,out _valEmissionFill,OnEmissionFillChanged);
            AddRow(glow,_slEmissionFill.gameObject);
            _slAuthoredEmission=NewSliderRow(_tuneContent,UiText.T("原生自发光倍率", "Authored emission multiplier"),0f,3f,p.AuthoredEmission.Value,out _valAuthoredEmission,OnAuthoredEmissionChanged);
            AddRow(glow,_slAuthoredEmission.gameObject);
            _slGlow = NewSliderRow(_tuneContent,
                UiText.T("发光强度", "Glow strength"), 0f, 3f,
                p.HighlightGlow.Value, out _valGlow, OnGlowChanged);
            AddRow(glow, _slGlow.gameObject);

            foreach(var row in hair.Rows)TuningRule(row,TuningFeature.Hair);
            foreach(var row in cloth.Rows)TuningRule(row,TuningFeature.Cloth);
            foreach(var row in accessory.Rows)TuningRule(row,TuningFeature.Accessories);
            foreach(var row in surface.Rows)TuningRule(row,TuningFeature.Physics);
            foreach(var row in new[]{_slGravity.gameObject,_slDamping.gameObject,_slFlow.gameObject})TuningRule(row,TuningFeature.Physics);
            TuningRule(_tgCollision.gameObject,TuningFeature.Hair);TuningRule(_tgLimbCollision.gameObject,TuningFeature.LegacyContact);
            TuningRule(_tgSkirtPhysics.gameObject,TuningFeature.Skirt);TuningRule(_tgClothesPhysics.gameObject,TuningFeature.Clothes);
            foreach(var row in new[]{contacts.gameObject,precision.gameObject,_slFringe.gameObject,_slStiffness.gameObject,_slTwist.gameObject})TuningRule(row,TuningFeature.LegacyHair);
            foreach(var row in new[]{_slHairProtection.gameObject,_tgHairProtection.gameObject,applyProtection.gameObject})TuningRule(row,TuningFeature.PmxRoots);
            TuningRule(_slHairRootHide.gameObject,TuningFeature.PmxVisibility);
            TuningRule(_slAuthoredEmission.gameObject,TuningFeature.AuthoredEmission);
            foreach(var section in _tuningSections)SetSectionExpanded(section,section.Expanded);

            TuneSection audio = NewSection(_tuneContent, UiText.T("音效", "Audio"), false);
            _tgMutePlayer = NewToggle(_tuneContent,
                UiText.T("屏蔽主角音效", "Mute player voice"),
                p.MutePlayerSounds.Value, OnMutePlayerSoundsChanged);
            AddRow(audio, _tgMutePlayer.gameObject);

            Button reset = NewButton(_tuneContent,
                UiText.T("恢复默认值", "Reset to defaults"), RowColor, 16);
            LayoutElement le = reset.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 32f;
            le.minHeight = 32f;
            reset.onClick.AddListener(MmsDelegates.Act(OnResetClicked));

            Text hint = NewText(_tuneContent,
                UiText.T("关闭 PDA 时自动保存", "Saved when the PDA closes"),
                14, DimColor, TextAnchor.MiddleCenter);
            LayoutElement hintLe = hint.gameObject.AddComponent<LayoutElement>();
            hintLe.preferredHeight = 22f;
            hintLe.minHeight = 22f;
        }

        private void OnHairRootHideChanged(float value)
        {var p=Plugin;if(ReferenceEquals(p,null))return;p.HairRootHideLength.Value=Mathf.Round(value)/10000f;_valHairRootHide.text=(p.HairRootHideLength.Value*1000f).ToString("0.0")+" mm";p.RefreshHairRootVisibility();p.MarkConfigDirty();}
        private void OnFringeChanged(float value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.FringeSway.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnStiffnessChanged(float value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.HairStiffness.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnGravityChanged(float value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.HairGravity.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnDampingChanged(float value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.HairDamping.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnFlowChanged(float value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.HairFlow.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnTwistChanged(float value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.HairTwistFollow.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnSkirtStiffnessChanged(float value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.SkirtStiffness.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnSkirtLeashChanged(float value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.SkirtLeash.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnSkirtClearanceChanged(float value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.SkirtClearance.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnAirGravityChanged(float value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.AirGravity.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnAirDampingChanged(float value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.AirDamping.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnHeadLookChanged(float value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.HeadLook.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnIdleDelayChanged(float value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.IdleDelay.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnPoseTransitionChanged(float value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.PoseTransition.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnEmissionFillChanged(float value)
        {var p=Plugin;if(ReferenceEquals(p,null))return;p.EmissionFill.Value=value;p.RefreshGlow();p.MarkConfigDirty();}
        private void OnAuthoredEmissionChanged(float value)
        {var p=Plugin;if(ReferenceEquals(p,null))return;p.AuthoredEmission.Value=value;p.RefreshGlow();p.MarkConfigDirty();}
        private void OnGlowChanged(float value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.HighlightGlow.Value = value;
                p.RefreshGlow();
                p.MarkConfigDirty();
            }
        }

        private void OnMutePlayerSoundsChanged(bool value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.MutePlayerSounds.Value = value;
                MikuPlayerReplacerPlugin.MutePlayerSoundsActive = value;
                p.MarkConfigDirty();
            }
        }

#if ANDROID_PORT
        private static string CameraViewLabel(int mode)
        {
            if (mode == 1)
            {
                return UiText.T("视角：肩后（第三人称）", "View: shoulder (third person)");
            }
            if (mode == 2)
            {
                return UiText.T("视角：第二人称（正面）", "View: front (second person)");
            }
            return UiText.T("视角：第一人称", "View: first person");
        }

        private void OnCycleCameraView()
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (ReferenceEquals(p, null))
            {
                return;
            }
            p.CycleCameraView();
            RefreshViewButton();
        }

#if ANDROID_PORT
        private void OnOpenConsole()
        {
            // The console is a full-screen overlay over the PDA, and this page's
            // buttons are still live underneath it: without closing the PDA first
            // one tap would act on the console and on a model-page control at the
            // same time. CloseOnTap is the game's own close-button path, so nothing
            // here has to touch PDA state machine internals.
            try
            {
                Player player = Player.main;
                PDA pda = player != null ? player.GetPDA() : null;
                if (pda != null && pda.isInUse && pda.ui != null)
                {
                    pda.ui.CloseOnTap();
                }
            }
            catch (Exception)
            {
                // A PDA that will not close must not stop the console from opening.
            }
            AndroidConsole.Open();
        }
#endif

        /// <summary>
        /// The two-finger hold changes the mode outside this page, so the button
        /// label is re-read instead of only updated on click.
        /// </summary>
        private void RefreshViewButton()
        {
            if (_viewModeText == null)
            {
                return;
            }
            MikuPlayerReplacerPlugin p = Plugin;
            string label = CameraViewLabel(ReferenceEquals(p, null) ? 0 : p.CameraViewMode);
            if (_viewModeText.text != label)
            {
                _viewModeText.text = label;
            }
        }
#endif

        private void OnHairPhysicsChanged(bool value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.HairPhysics.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnSkirtPhysicsChanged(bool value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.SkirtPhysics.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnClothesPhysicsChanged(bool value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.ClothesPhysics.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnAccessoryPhysicsChanged(bool value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.AccessoryPhysics.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnSurfacePhysicsChanged(bool value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.SurfacePhysics.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnHairCollisionChanged(bool value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.HairCollision.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnLimbCollisionChanged(bool value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.LimbCollision.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnShowHairChanged(bool value)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (!ReferenceEquals(p, null))
            {
                p.ShowHair.Value = value;
                p.MarkConfigDirty();
            }
        }

        private void OnResetClicked()
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (ReferenceEquals(p, null))
            {
                return;
            }
            p.ResetPhysicsDefaults();
            p.RefreshGlow();
            RefreshTunableValues();
        }

        private void RefreshTunableValues()
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (ReferenceEquals(p, null))
            {
                return;
            }
            if(_tuningSections!=null)foreach(var section in _tuningSections)SetSectionExpanded(section,section.Expanded);
            if(_slHairProtection!=null)_slHairProtection.SetValueWithoutNotify(p.HairRootProtectionLength*10000f);if(_valHairProtection!=null)_valHairProtection.text=(p.HairRootProtectionLength*1000f).ToString("0.0")+" mm";
            SetSlider(_slFringe, _valFringe, p.FringeSway.Value);
            if(_slHairRootHide!=null)_slHairRootHide.SetValueWithoutNotify(p.HairRootHideLength.Value*10000f);
            if(_valHairRootHide!=null)_valHairRootHide.text=(p.HairRootHideLength.Value*1000f).ToString("0.0")+" mm";
            SetSlider(_slStiffness, _valStiffness, p.HairStiffness.Value);
            SetSlider(_slGravity, _valGravity, p.HairGravity.Value);
            SetSlider(_slDamping, _valDamping, p.HairDamping.Value);
            SetSlider(_slFlow, _valFlow, p.HairFlow.Value);
            SetSlider(_slTwist, _valTwist, p.HairTwistFollow.Value);
            SetSlider(_slSkirtStiffness, _valSkirtStiffness, p.SkirtStiffness.Value);
            SetSlider(_slSkirtLeash, _valSkirtLeash, p.SkirtLeash.Value);
            SetSlider(_slSkirtClearance, _valSkirtClearance, p.SkirtClearance.Value);
            SetSlider(_slAirGravity, _valAirGravity, p.AirGravity.Value);
            SetSlider(_slAirDamping, _valAirDamping, p.AirDamping.Value);
            SetSlider(_slGlow, _valGlow, p.HighlightGlow.Value);
            SetSlider(_slAuthoredEmission,_valAuthoredEmission,p.AuthoredEmission.Value);
            SetSlider(_slEmissionFill,_valEmissionFill,p.EmissionFill.Value);
            SetSlider(_slHeadLook, _valHeadLook, p.HeadLook.Value);
            SetSlider(_slIdleDelay, _valIdleDelay, p.IdleDelay.Value);
            SetSlider(_slPoseTransition, _valPoseTransition, p.PoseTransition.Value);
            SetToggle(_tgHairPhysics, p.HairPhysics.Value);
            SetToggle(_tgSkirtPhysics, p.SkirtPhysics.Value);
            SetToggle(_tgClothesPhysics, p.ClothesPhysics.Value);
            SetToggle(_tgAccessoryPhysics, p.AccessoryPhysics.Value);
            SetToggle(_tgSurfacePhysics, p.SurfacePhysics.Value);
            SetToggle(_tgCollision, p.HairCollision.Value);
            SetToggle(_tgLimbCollision, p.LimbCollision.Value);
            SetToggle(_tgShowHair, p.ShowHair.Value);
            SetToggle(_tgMutePlayer, p.MutePlayerSounds.Value);
            SetToggle(_tgEmissionSceneLight,p.EmissionSceneLight.Value);
        }

        private static void SetSlider(Slider slider, Text valueText, float value)
        {
            if (slider == null)
            {
                return;
            }
            slider.SetValueWithoutNotify(value);
            if (valueText != null)
            {
                valueText.text = value.ToString("0.00");
            }
        }

        private static void SetToggle(Toggle toggle, bool value)
        {
            if (toggle == null)
            {
                return;
            }
            toggle.SetIsOnWithoutNotify(value);
            // The checkmark is managed by hand (see NewToggle).
            Transform checkTransform = toggle.transform.Find("Box/Check");
            if (checkTransform != null)
            {
                Image img = checkTransform.GetComponent<Image>();
                if (img != null)
                {
                    img.enabled = value;
                }
            }
        }

        // ---- model list ------------------------------------------------------

        private void OnRefreshClicked()
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (ReferenceEquals(p, null))
            {
                return;
            }
            p.RefreshCatalog();
            BuildModelList();
            BuildMaterialList();
        }

        /// <summary>One line per model row while verbose logging is on: the exact
        /// label, its measured width against the row width, and the first character
        /// the UI font has no glyph for (blank rows are usually a font problem).</summary>
        private void LogRowDiagnostics(int index, string label, Text text)
        {
            try
            {
                RectTransform rt = text.rectTransform;
                float width = rt != null ? rt.rect.width : 0f;
                Font font = text.font;
                string missing = "";
                if (font != null)
                {
                    for (int c = 0; c < label.Length; c++)
                    {
                        if (!font.HasCharacter(label[c]))
                        {
                            missing = " first-missing=U+" + ((int)label[c]).ToString("X4");
                            break;
                        }
                    }
                }
                MikuPlayerReplacerPlugin.LogFromPatch("PdaRow[" + index + "] len=" + label.Length
                    + " width=" + width.ToString("F0") + " pref=" + text.preferredWidth.ToString("F0")
                    + " font=" + (font != null ? font.name : "none") + missing
                    + " text=[" + label + "]");
            }
            catch (Exception)
            {
            }
        }
        /// <summary>Grows a model row until its whole label fits. The label wraps,
        /// and a fixed 34 px row used to hide everything after the first line - which
        /// looked like the model had no name at all for long folder names.</summary>
        private void FitModelRow(int index, string label)
        {
            if (index < 0 || index >= _modelRowLayouts.Count)
            {
                return;
            }
            PdaModelRows.Fit(_modelLabels[index],_modelRowLayouts[index],_modelContent.rect.width,TouchRow(34f));
        }
        private void BuildModelList()
        {
            if (_modelContent == null)
            {
                return;
            }
            MikuPlayerReplacerPlugin p = Plugin;
            if (ReferenceEquals(p, null))
            {
                return;
            }
            if (p.ModelCount == 0)
            {
                if (_modelButtons.Count == 0 && _modelContent.childCount > 0) return;
                ClearChildren(_modelContent);
                PdaModelRows.Reset(_modelButtons,_modelLabels,_modelRowLayouts);
            _modelBrowseKey=null;
                // The mod no longer ships a model, so an empty list is a normal
                // first-run state and has to say what to do about it.
                Text empty = NewText(_modelContent,
                    UiText.T(
                        "没有找到模型。\n请把模型文件夹放进\nBepInEx\\plugins\\" +
                        "PlayerModelReplacer\\Models\\\n然后点下面的“刷新列表”。",
                        "No models found.\nPut a model folder in\nBepInEx\\plugins\\" +
                        "PlayerModelReplacer\\Models\\\nthen click \"Refresh list\" below."),
                    14, DimColor, TextAnchor.UpperLeft);
                LayoutElement emptyLayout = empty.gameObject.AddComponent<LayoutElement>();
                emptyLayout.preferredHeight = 96f;
                emptyLayout.minHeight = 96f;
                return;
            }
            var folders=new List<string>();for(int i=0;i<p.ModelCount;i++)folders.Add(p.ModelFolderAt(i));
            _modelBrowsePath=ModelFolderBrowser.ExistingFolder(folders,_modelBrowsePath);
            var rows=ModelFolderBrowser.Rows(folders,_modelBrowsePath);
            string key=p.CatalogRevision+"|"+_modelBrowsePath;
            if(_modelBrowseKey!=key||_modelButtons.Count!=rows.Count)
            {
                ClearChildren(_modelContent);PdaModelRows.Reset(_modelButtons,_modelLabels,_modelRowLayouts);_modelBrowseKey=key;
                foreach(var entry in rows)
                {
                    var item=entry;Button button=NewButton(_modelContent,"",RowColor,TouchFont(16));
                    var layout=button.gameObject.AddComponent<LayoutElement>();layout.preferredHeight=layout.minHeight=TouchRow(34f);
                    button.onClick.AddListener(MmsDelegates.Act(()=>{if(item.ModelIndex>=0)OnModelClicked(item.ModelIndex);else{_modelBrowsePath=item.Folder;_modelBrowseKey=null;BuildModelList();}}));
                    var text=button.GetComponentInChildren<Text>();PdaModelRows.Configure(text,layout);text.alignment=TextAnchor.MiddleLeft;
                    _modelButtons.Add(button);_modelLabels.Add(text);_modelRowLayouts.Add(layout);
                }
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(_modelContent);
            for(int row=0;row<rows.Count;row++)
            {
                var item=rows[row];bool selected=item.ModelIndex>=0&&p.PreviewModelIndex==item.ModelIndex;
                string label=item.ModelIndex>=0?(selected?"● ":"○ ")+p.ModelFileAt(item.ModelIndex):item.Label;
                if(item.ModelIndex>=0&&p.IsActiveModel(item.ModelIndex))label+=UiText.T("（已穿戴）"," (worn)");
                _modelLabels[row].text=label;_modelButtons[row].targetGraphic.color=selected?RowActiveColor:RowColor;FitModelRow(row,label);
            }
        }

        /// <summary>
        /// A click preloads and previews the model in its T-pose; it does not touch
        /// the worn character. "应用模型" commits it.
        /// </summary>
        private void OnModelClicked(int index)
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (ReferenceEquals(p, null))
            {
                return;
            }
            p.PreviewModelAt(index);
            RefreshTunableValues();
            ResetPreviewView();
            BuildModelList();
            BuildMaterialList();
            UpdateStatus();
        }

        private void OnApplyClicked()
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (ReferenceEquals(p, null))
            {
                return;
            }
            p.ApplyPreviewModel();
            BuildModelList();
            UpdateStatus();
        }

        private void BuildMaterialList()
        {
            if (_materialContent == null)
            {
                return;
            }
            _parts.Clear();
            MikuPlayerReplacerPlugin p = Plugin;
            if (ReferenceEquals(p, null))
            {
                return;
            }
            p.CollectParts(_parts);
            // Opening the page and preview completion often report the same
            // parts. Preserve their controls, scroll position and layout.
            System.Text.StringBuilder key = new System.Text.StringBuilder();
            key.Append(p.BuildGeneration).Append('/').Append(p.PreviewGeneration);
            for (int i = 0; i < _parts.Count; i++)
            {
                MaterialPart part = _parts[i];
                key.Append('\n').Append(part.Name).Append('\t').Append(part.Texture)
                    .Append(p.IsPartHidden(part.Name)).Append(p.IsPartGlowing(part.Name)).Append(p.PartGlowStrength(part.Name))
                    .Append(p.IsPartLightEnabled(part.Name)).Append(p.PartLightStrength(part.Name)).Append(p.CanPartGlow(part.Name));
            }
            string nextKey = key.ToString();
            if (_materialListKey == nextKey) return;
            _materialListKey = nextKey;
            for (int i = 0; i < _parts.Count; i++)
            {
                MaterialPart part = _parts[i];
                string label = string.IsNullOrEmpty(part.Name)
                    ? UiText.T("未命名材质", "Unnamed material")
                    : part.Name;
                if (!string.IsNullOrEmpty(part.Texture))
                {
                    label += "  (" + part.Texture + ")";
                }
                if (i == _materialRows.Count) NewMaterialRow();
                MaterialRowView row = _materialRows[i];
                row.Material = part.Name;
                bool supportsGlow=p.CanPartGlow(part.Name);row.Glow.gameObject.SetActive(supportsGlow);row.Light.gameObject.SetActive(supportsGlow);row.Strength.transform.parent.gameObject.SetActive(supportsGlow);row.LightStrength.transform.parent.gameObject.SetActive(supportsGlow);
                var layout=row.Root.GetComponent<LayoutElement>();layout.preferredHeight=layout.minHeight=TouchRow(supportsGlow?86f:26f);var hideRect=row.Hide.GetComponent<RectTransform>();hideRect.offsetMin=new Vector2(hideRect.offsetMin.x,supportsGlow?TouchRow(60f):0f);hideRect.offsetMax=new Vector2(supportsGlow?-(TouchBox>18f?196f:152f):0f,hideRect.offsetMax.y);
                row.Label.text = label;
                bool hidden = p.IsPartHidden(part.Name);
                bool glow = p.IsPartGlowing(part.Name);
                row.Hide.SetIsOnWithoutNotify(hidden);
                row.Glow.SetIsOnWithoutNotify(glow);
                row.HideCheck.enabled = hidden;
                row.GlowCheck.enabled = glow;
                row.Light.SetIsOnWithoutNotify(p.IsPartLightEnabled(part.Name));row.LightCheck.enabled=p.IsPartLightEnabled(part.Name);
                row.Strength.SetValueWithoutNotify(p.PartGlowStrength(part.Name));row.StrengthValue.text=p.PartGlowStrength(part.Name).ToString("0.00")+"×";
                row.LightStrength.SetValueWithoutNotify(p.PartLightStrength(part.Name));row.LightStrengthValue.text=p.PartLightStrength(part.Name).ToString("0.00")+"×";
                if (!row.Root.activeSelf) row.Root.SetActive(true);
            }
            for (int i = _parts.Count; i < _materialRows.Count; i++)
                if (_materialRows[i].Root.activeSelf) _materialRows[i].Root.SetActive(false);
        }

        /// <summary>One material line: the checkbox on the left hides the part,
        /// the "发光" checkbox on the right makes it glow like the built-in
        /// model's highlights. Both are stored per model.</summary>
        private void NewMaterialRow()
        {
            RectTransform row = NewRect("MaterialRow", _materialContent);
            MaterialRowView view = new MaterialRowView();
            view.Root = row.gameObject;
            LayoutElement le = row.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = TouchRow(86f);
            le.minHeight = TouchRow(86f);
            _materialRows.Add(view);

            RectTransform hideRt = NewRect("Hide", row);
#if ANDROID_PORT
            // The tick boxes grew with the rows, so both cells are wider here.
            Stretch(hideRt, 0f, 0f, 196f, 0f);
#else
            Stretch(hideRt, 0f, 0f, 152f, 0f);
#endif
            // Long material names stop at the glow cell instead of running
            // underneath it.
            view.Hide = BuildToggleParts(hideRt, "", false,
                delegate(bool hidden)
                {
                    MikuPlayerReplacerPlugin plugin = Plugin;
                    if (!ReferenceEquals(plugin, null))
                    {
                        plugin.SetPartHidden(view.Material, hidden);
                    }
                    _previewDirty = true;
                }, 15);
            view.Label = hideRt.GetComponentInChildren<Text>();
            view.Label.horizontalOverflow = HorizontalWrapMode.Wrap;
            view.HideCheck = hideRt.Find("Box/Check").GetComponent<Image>();

            RectTransform glowRt = NewRect("Glow", row);
            glowRt.anchorMin = new Vector2(1f, 0f);
            glowRt.anchorMax = new Vector2(1f, 1f);
            glowRt.pivot = new Vector2(1f, 0.5f);
#if ANDROID_PORT
            glowRt.sizeDelta = new Vector2(96f, 0f);
#else
            glowRt.sizeDelta = new Vector2(74f, 0f);
#endif
            glowRt.anchoredPosition = new Vector2(-glowRt.sizeDelta.x,0);
            view.Glow = BuildToggleParts(glowRt, UiText.T("发光", "Glow"), false,
                delegate(bool glow)
                {
                    MikuPlayerReplacerPlugin plugin = Plugin;
                    if (!ReferenceEquals(plugin, null))
                    {
                        plugin.SetPartGlow(view.Material, glow);
                    }
                    _previewDirty = true;
                }, 15);
            view.GlowCheck = glowRt.Find("Box/Check").GetComponent<Image>();
            hideRt.offsetMin=new Vector2(hideRt.offsetMin.x,TouchRow(60f));
            glowRt.offsetMin=new Vector2(glowRt.offsetMin.x,TouchRow(60f));
            RectTransform lightRt=NewRect("Lighting",row);lightRt.anchorMin=new Vector2(1,0);lightRt.anchorMax=Vector2.one;lightRt.pivot=new Vector2(1,.5f);lightRt.sizeDelta=new Vector2(glowRt.sizeDelta.x,0);lightRt.anchoredPosition=Vector2.zero;lightRt.offsetMin=new Vector2(lightRt.offsetMin.x,TouchRow(60f));
            view.Light=BuildToggleParts(lightRt,UiText.T("光照","Lighting"),true,value=>{var plugin=Plugin;if(!ReferenceEquals(plugin,null))plugin.SetPartLightEnabled(view.Material,value);},15);
            view.LightCheck=lightRt.Find("Box/Check").GetComponent<Image>();
            view.Strength=NewSliderRow(row,UiText.T("部位发光倍率", "Part emission scale"),0f,3f,1f,out view.StrengthValue,
                value=>{var plugin=Plugin;if(!ReferenceEquals(plugin,null))plugin.SetPartGlowStrength(view.Material,value);view.StrengthValue.text=value.ToString("0.00")+"×";_previewDirty=true;});
            var strengthRow=view.Strength.transform.parent.GetComponent<RectTransform>();
            strengthRow.anchorMin=new Vector2(0,0);strengthRow.anchorMax=new Vector2(1,0);strengthRow.pivot=new Vector2(.5f,0);strengthRow.sizeDelta=new Vector2(0,TouchRow(30f));strengthRow.anchoredPosition=new Vector2(0,TouchRow(30f));
            view.LightStrength=NewSliderRow(row,UiText.T("光照倍率","Lighting scale"),0f,3f,1f,out view.LightStrengthValue,
                value=>{var plugin=Plugin;if(!ReferenceEquals(plugin,null))plugin.SetPartLightStrength(view.Material,value);view.LightStrengthValue.text=value.ToString("0.00")+"×";});
            var lightStrengthRow=view.LightStrength.transform.parent.GetComponent<RectTransform>();lightStrengthRow.anchorMin=new Vector2(0,0);lightStrengthRow.anchorMax=new Vector2(1,0);lightStrengthRow.pivot=new Vector2(.5f,0);lightStrengthRow.sizeDelta=new Vector2(0,TouchRow(30f));lightStrengthRow.anchoredPosition=Vector2.zero;
        }

        private void OnShowAllClicked()
        {
            MikuPlayerReplacerPlugin p = Plugin;
            if (ReferenceEquals(p, null))
            {
                return;
            }
            p.ShowAllParts();
            _previewDirty = true;
            // Rebuild so every checkbox shows the restored state.
            BuildMaterialList();
        }

        private static void ClearChildren(RectTransform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                GameObject child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
        }

        // ---- UI helpers ------------------------------------------------------

        /// <summary>
        /// The height a pressable row needs. The game's own PDA toolbar icons
        /// measure 54 units tall on this screen, so the PC rows (26-34 units,
        /// sized for a mouse pointer) are a fingertip's edge and were being
        /// missed. Each call site keeps its PC value; Android only raises it.
        /// </summary>
#if ANDROID_PORT
        private const float ListColumnWidth = 360f;
#else
        private const float ListColumnWidth = 300f;
#endif

        private static float TouchRow(float pc)
        {
#if ANDROID_PORT
            // 54 units is what the game's own toolbar icons measure on this
            // screen, so a row is never smaller than a control the game ships.
            return Mathf.Max(pc, 54f);
#else
            return pc;
#endif
        }

        /// <summary>Row label size to go with <see cref="TouchRow"/>.</summary>
        private static int TouchFont(int pc)
        {
#if ANDROID_PORT
            return Mathf.Max(pc, 18);
#else
            return pc;
#endif
        }

#if ANDROID_PORT
        // An 18 unit tick box inside a 54 unit row reads as "the checkbox is
        // somewhere on this line" on a phone.
        private const float TouchBox = 30f;
#else
        private const float TouchBox = 18f;
#endif

        private static RectTransform NewRect(string name, Transform parent)
        {
            GameObject go = MmsObjects.NewRectObject(name);
            go.layer = parent.gameObject.layer;
            RectTransform rt = MmsObjects.AsRect(go.transform);
            rt.SetParent(parent, false);
            return rt;
        }

        private static void Stretch(RectTransform rt, float left, float bottom, float right, float top)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        private static Image NewImage(Transform parent, Color color)
        {
            RectTransform rt = NewRect("Image", parent);
            Stretch(rt, 0f, 0f, 0f, 0f);
            Image image = rt.gameObject.AddComponent<Image>();
            image.sprite = PdaUiAssets.White;
            image.type = Image.Type.Simple;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private Text NewText(Transform parent, string text, int size, Color color, TextAnchor anchor)
        {
            RectTransform rt = NewRect("Text", parent);
            Text component = rt.gameObject.AddComponent<Text>();
            component.font = _font;
            component.fontSize = size;
            component.color = color;
            component.alignment = anchor;
            component.raycastTarget = false;
            component.supportRichText = false;
            component.horizontalOverflow = HorizontalWrapMode.Wrap;
            component.verticalOverflow = VerticalWrapMode.Truncate;
            component.text = text;
            return component;
        }

        private Text NewHeader(Transform parent, string text, float rightPadding)
        {
            Text header = NewText(parent, text, 18, AccentColor, TextAnchor.MiddleLeft);
            RectTransform rt = header.rectTransform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(8f, -32f);
            rt.offsetMax = new Vector2(-8f - rightPadding, 0f);
            return header;
        }

        private Button NewButton(Transform parent, string label, Color color, int size)
        {
            RectTransform rt = NewRect("Button", parent);
            Image image = rt.gameObject.AddComponent<Image>();
            image.sprite = PdaUiAssets.White;
            image.color = color;
            Button button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
            colors.pressedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            button.colors = colors;

            Text text = NewText(rt, label, size, TextColor, TextAnchor.MiddleCenter);
            Stretch(text.rectTransform, 6f, 2f, 6f, 2f);
            return button;
        }

        private Toggle NewToggle(Transform parent, string label, bool value, Action<bool> onChanged)
        {
            RectTransform row = NewRect("Toggle", parent);
            LayoutElement le = row.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = TouchRow(26f);
            le.minHeight = TouchRow(26f);
            return BuildToggleParts(row, label, value, onChanged, TouchFont(16));
        }

        /// <summary>Builds a checkbox on an existing rect so two of them can share
        /// one row (hide / glow per material).</summary>
        private Toggle BuildToggleParts(RectTransform row, string label, bool value,
            Action<bool> onChanged, int fontSize)
        {
            // Transparent hit area so the whole cell can be clicked, not just the
            // 18 px box.
            RectTransform hit = NewRect("Hit", row);
            Stretch(hit, 0f, 0f, 0f, 0f);
            Image hitImage = hit.gameObject.AddComponent<Image>();
            hitImage.sprite = PdaUiAssets.White;
            hitImage.color = new Color(0f, 0f, 0f, 0f);
            hitImage.raycastTarget = true;

            RectTransform box = NewRect("Box", row);
            box.anchorMin = new Vector2(0f, 0.5f);
            box.anchorMax = new Vector2(0f, 0.5f);
            box.pivot = new Vector2(0f, 0.5f);
            box.anchoredPosition = new Vector2(4f, 0f);
            box.sizeDelta = new Vector2(TouchBox, TouchBox);
            Image boxImage = box.gameObject.AddComponent<Image>();
            boxImage.sprite = PdaUiAssets.White;
            boxImage.color = SunkenColor;
            boxImage.raycastTarget = true;

            RectTransform check = NewRect("Check", box);
            Stretch(check, 3f, 3f, 3f, 3f);
            Image checkImage = check.gameObject.AddComponent<Image>();
            checkImage.sprite = PdaUiAssets.White;
            checkImage.color = AccentColor;
            checkImage.raycastTarget = false;
            checkImage.enabled = value;

            Text text = NewText(row, label, fontSize, TextColor, TextAnchor.MiddleLeft);
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            Stretch(text.rectTransform, TouchBox + 10f, 0f, 2f, 0f);

            Toggle toggle = row.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = boxImage;
            toggle.graphic = null;
            toggle.isOn = value;
            toggle.onValueChanged.AddListener(MmsDelegates.Act<bool>(delegate(bool on)
            {
                checkImage.enabled = on;
                if (onChanged != null)
                {
                    onChanged(on);
                }
            }));
            return toggle;
        }

        private Slider NewSliderRow(Transform parent, string label, float min, float max,
            float value, out Text valueText, Action<float> onChanged)
        {
            RectTransform row = NewRect("SliderRow", parent);
            LayoutElement le = row.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = TouchRow(30f);
            le.minHeight = TouchRow(30f);

            // English labels run longer than the four-character Chinese ones, so
            // that language gets a wider label column and a shorter slider.
            float labelWidth = UiText.English ? 156f : 124f;

            Text labelText = NewText(row, label, 16, DimColor, TextAnchor.MiddleLeft);
            labelText.horizontalOverflow = HorizontalWrapMode.Overflow;
            RectTransform labelRt = labelText.rectTransform;
            labelRt.anchorMin = new Vector2(0f, 0f);
            labelRt.anchorMax = new Vector2(0f, 1f);
            labelRt.pivot = new Vector2(0f, 0.5f);
            labelRt.offsetMin = new Vector2(6f, 0f);
            labelRt.offsetMax = new Vector2(labelWidth, 0f);

            Text valueLabel = NewText(row, value.ToString("0.00"), 15, TextColor, TextAnchor.MiddleRight);
            valueText = valueLabel;
            RectTransform valueRt = valueLabel.rectTransform;
            valueRt.anchorMin = new Vector2(1f, 0f);
            valueRt.anchorMax = new Vector2(1f, 1f);
            valueRt.pivot = new Vector2(1f, 0.5f);
            valueRt.offsetMin = new Vector2(-46f, 0f);
            valueRt.offsetMax = new Vector2(-6f, 0f);

            RectTransform sliderRt = NewRect("Slider", row);
            sliderRt.anchorMin = new Vector2(0f, 0f);
            sliderRt.anchorMax = new Vector2(1f, 1f);
            // Leave a band a fingertip can land in: the whole row is the touch
            // target for the slider, and the handle is wide enough to see under
            // a thumb.
            sliderRt.offsetMin = new Vector2(labelWidth + 4f, 9f);
            sliderRt.offsetMax = new Vector2(-50f, -9f);

            Slider slider = sliderRt.gameObject.AddComponent<Slider>();
            slider.direction = Slider.Direction.LeftToRight;

            RectTransform bg = NewRect("Background", sliderRt);
            bg.anchorMin = new Vector2(0f, 0.35f);
            bg.anchorMax = new Vector2(1f, 0.65f);
            bg.offsetMin = Vector2.zero;
            bg.offsetMax = Vector2.zero;
            Image bgImage = bg.gameObject.AddComponent<Image>();
            bgImage.sprite = PdaUiAssets.White;
            bgImage.color = new Color(0f, 0f, 0f, 0.55f);
            bgImage.raycastTarget = true;

            RectTransform fillArea = NewRect("Fill Area", sliderRt);
            fillArea.anchorMin = new Vector2(0f, 0.35f);
            fillArea.anchorMax = new Vector2(1f, 0.65f);
            fillArea.offsetMin = new Vector2(2f, 0f);
            fillArea.offsetMax = new Vector2(-2f, 0f);
            RectTransform fill = NewRect("Fill", fillArea);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;
            Image fillImage = fill.gameObject.AddComponent<Image>();
            fillImage.sprite = PdaUiAssets.White;
            fillImage.color = AccentColor;
            fillImage.raycastTarget = false;

            RectTransform handleArea = NewRect("Handle Slide Area", sliderRt);
            handleArea.anchorMin = Vector2.zero;
            handleArea.anchorMax = Vector2.one;
            handleArea.offsetMin = new Vector2(8f, 0f);
            handleArea.offsetMax = new Vector2(-8f, 0f);
            RectTransform handle = NewRect("Handle", handleArea);
            handle.anchorMin = new Vector2(0f, 0f);
            handle.anchorMax = new Vector2(1f, 1f);
            handle.sizeDelta = new Vector2(TouchBox, 0f);
            Image handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.sprite = PdaUiAssets.White;
            handleImage.color = TextColor;
            handleImage.raycastTarget = true;

            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = false;
            slider.SetValueWithoutNotify(Mathf.Clamp(value, min, max));
            slider.onValueChanged.AddListener(MmsDelegates.Act<float>(delegate(float v)
            {
                if (valueLabel != null)
                {
                    valueLabel.text = v.ToString("0.00");
                }
                if (onChanged != null)
                {
                    onChanged(v);
                }
            }));
            return slider;
        }

        private ScrollRect NewScroll(Transform parent, string name, out RectTransform content)
        {
            RectTransform root = NewRect(name, parent);
            Image background = root.gameObject.AddComponent<Image>();
            background.sprite = PdaUiAssets.White;
            background.color = SunkenColor;
            background.raycastTarget = true;

            ScrollRect scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 24f;

            RectTransform viewport = NewRect("Viewport", root);
            Stretch(viewport, 2f, 2f, 2f, 2f);
            Image viewportImage = viewport.gameObject.AddComponent<Image>();
            viewportImage.sprite = PdaUiAssets.White;
            viewportImage.color = new Color(1f, 1f, 1f, 0.02f);
            viewportImage.raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            scroll.viewport = viewport;

            content = NewRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;

            VerticalLayoutGroup layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlWidth = true;
            // Preferred heights come from the LayoutElements on each row; without
            // control the layout would fall back to the RectTransform's default
            // 100 px and every row would be huge.
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.spacing = 4f;
            layout.padding = new RectOffset(4, 4, 4, 4);

            ContentSizeFitter fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.content = content;
            return scroll;
        }
    }

    // ------------------------------------------------------------------
    // Renders the preview after the pose has been finalised for the frame.
    // LateRetargetHost runs at 32000, FinalIK later still, so the preview
    // camera is the last thing to look at the model.
    // ------------------------------------------------------------------
#if !ANDROID_PORT
    [DefaultExecutionOrder(33000)]
#endif
    internal sealed class PdaPreviewHost : MonoBehaviour
    {
        internal PdaModelTab Tab;

        private void LateUpdate()
        {
            if (Tab != null)
            {
                Tab.HostLateUpdate();
            }
        }
    }

    /// <summary>
    /// Drags over the preview box are turned into camera orbit. Kept as a
    /// component so uGUI's event system routes the drags here; the page itself
    /// only needs to accumulate the angles.
    /// </summary>
#if ANDROID_PORT
    // Il2CppInterop emits Unity's UI interfaces as classes, so a managed
    // component cannot implement them directly. Preview dragging is re-added
    // later through ClassInjector's interface map; on Android the preview
    // simply stays at its default angle.
    internal sealed class PreviewDragHandler : MonoBehaviour
#else
    internal sealed class PreviewDragHandler : MonoBehaviour, IBeginDragHandler, IDragHandler,
        IScrollHandler
#endif
    {
        internal PdaModelTab Owner;

        public void OnBeginDrag(PointerEventData eventData)
        {
            // Nothing to prepare - implementing the interface is what claims the drag.
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Owner == null)
            {
                return;
            }
            if (eventData.button == PointerEventData.InputButton.Right)
            {
                Owner.OnPreviewPan(new Vector2(eventData.delta.x, eventData.delta.y));
            }
            else
            {
                Owner.OnPreviewDrag(eventData.delta);
            }
        }

        public void OnScroll(PointerEventData eventData)
        {
            if (Owner != null)
            {
                Owner.OnPreviewScroll(eventData.scrollDelta.y);
            }
        }
    }

    // ------------------------------------------------------------------
    // Harmony patches. These run inside the game every time a PDA is
    // created, so every path is wrapped: a failure logs once and leaves the
    // vanilla PDA working.
    // ------------------------------------------------------------------

    /// <summary>
    /// Adds the model tab to every toolbar rebuild. The tab is injected only for
    /// the duration of the call and only when the game is passing its own
    /// regularTabs list, so tabPrev and the game's localization check never see
    /// the custom value.
    /// </summary>
    [HarmonyPatch(typeof(uGUI_PDA), "SetTabs")]
    internal static class PdaSetTabsPatch
    {
        private static bool _injected;

#if ANDROID_PORT
        // The patch parameter must be the native list type for HarmonyX to bind
        // it to the IL2CPP method; identity is compared through the raw pointer.
        [HarmonyPrefix]
        private static void Prefix(Il2CppSystem.Collections.Generic.List<PDATab> tabs)
        {
            _injected = false;
            try
            {
                if (!PdaModelTab.Enabled)
                {
                    return;
                }
                Il2CppSystem.Collections.Generic.List<PDATab> regular = uGUI_PDA.regularTabs;
                if (tabs == null || regular == null || tabs.Pointer != regular.Pointer)
                {
                    return;
                }
                if (tabs.Contains(PdaModelTab.Tab))
                {
                    return;
                }
                tabs.Add(PdaModelTab.Tab);
                _injected = true;
            }
            catch (Exception)
            {
                _injected = false;
            }
        }

        [HarmonyPostfix]
        private static void Postfix(Il2CppSystem.Collections.Generic.List<PDATab> tabs)
        {
            if (!_injected)
            {
                return;
            }
            _injected = false;
            try
            {
                if (tabs != null)
                {
                    tabs.Remove(PdaModelTab.Tab);
                }
            }
            catch (Exception)
            {
            }
        }
#else
        [HarmonyPrefix]
        private static void Prefix(List<PDATab> tabs)
        {
            _injected = false;
            try
            {
                if (!PdaModelTab.Enabled)
                {
                    return;
                }
                List<PDATab> regular = PdaReflection.GetRegularTabs();
                if (tabs == null || regular == null || !ReferenceEquals(tabs, regular))
                {
                    return;
                }
                if (tabs.Contains(PdaModelTab.Tab))
                {
                    return;
                }
                tabs.Add(PdaModelTab.Tab);
                _injected = true;
            }
            catch (Exception)
            {
                _injected = false;
            }
        }

        [HarmonyPostfix]
        private static void Postfix(List<PDATab> tabs)
        {
            if (!_injected)
            {
                return;
            }
            _injected = false;
            try
            {
                if (tabs != null)
                {
                    tabs.Remove(PdaModelTab.Tab);
                }
            }
            catch (Exception)
            {
            }
        }
#endif
    }

    /// <summary>Creates the page after the game has built its tab table.</summary>
    [HarmonyPatch(typeof(uGUI_PDA), "Initialize")]
    internal static class PdaInitializePatch
    {
        private static bool _reported;

        [HarmonyPostfix]
        private static void Postfix(uGUI_PDA __instance)
        {
            try
            {
                if (PdaModelTab.Attach(__instance))
                {
                    if (!_reported)
                    {
                        _reported = true;
                        MikuPlayerReplacerPlugin p = MikuPlayerReplacerPlugin.InstanceBox;
                        if (!ReferenceEquals(p, null))
                        {
                            p.LogInfo("PDA model page installed.");
                        }
                    }
                }
                else
                {
                    PdaModelTab.Enabled = false;
                    PdaModelTab.Fallback(__instance);
                }
            }
            catch (Exception e)
            {
                PdaModelTab.Enabled = false;
                try
                {
                    MikuPlayerReplacerPlugin p = MikuPlayerReplacerPlugin.InstanceBox;
                    if (!ReferenceEquals(p, null))
                    {
                        p.LogWarning("Could not install the PDA model page: " + e);
                    }
                }
                catch (Exception)
                {
                }
                PdaModelTab.Fallback(__instance);
            }
        }
    }

    /// <summary>Replaces the tooltip the game would look up as "Tab8".</summary>
    [HarmonyPatch(typeof(uGUI_PDA), "CacheToolbarTooltips")]
    internal static class PdaTooltipPatch
    {
        [HarmonyPostfix]
        private static void Postfix(uGUI_PDA __instance)
        {
            try
            {
                List<PDATab> currentTabs = PdaReflection.GetCurrentTabs(__instance);
                List<string> tooltips = PdaReflection.GetToolbarTooltips(__instance);
                if (currentTabs == null || tooltips == null)
                {
                    return;
                }
                int index = currentTabs.IndexOf(PdaModelTab.Tab);
                if (index >= 0 && index < tooltips.Count)
                {
                    tooltips[index] = "MMS";
                }
            }
            catch (Exception)
            {
            }
        }
    }

    /// <summary>Supplies the toolbar sprite for the custom tab value.</summary>
    [HarmonyPatch(typeof(SpriteManager), "Get")]
    [HarmonyPatch(new Type[] { typeof(SpriteManager.Group), typeof(string), typeof(Sprite) })]
    internal static class PdaTabSpritePatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(SpriteManager.Group group, string name, ref Sprite __result)
        {
            // SpriteManager may return a non-null fallback or an earlier mod's
            // cached sprite for the dynamically allocated number. This tab is
            // ours: always supply its icon, leaving every other tab untouched.
            if (group == SpriteManager.Group.Tab && name == PdaModelTab.SpriteName)
            {
                try
                {
                    __result = PdaUiAssets.TabIcon;
                }
                catch (Exception)
                {
                }
            }
        }
    }
}
