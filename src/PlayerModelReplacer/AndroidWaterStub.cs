#if ANDROID_PORT
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BepInEx.Configuration;
using UnityEngine;

namespace MikuPlayerReplacer
{
    /// <summary>
    /// Stand-ins for the surface-wetness visuals. The desktop implementation rides
    /// on shader bundles built for the Windows player; the Android core build ships
    /// the model pipeline only, so the film never creates geometry and every entry
    /// point is inert. Members mirror the real classes so the shared plugin code
    /// compiles unchanged.
    /// </summary>
    internal sealed class WetSurfaceFilm
    {
        public void InvalidateVisibility() { }
        public void RefreshCameraVisibility() { }
    }

    internal sealed class BodyWaterDrops
    {
        public void InvalidateVisibility() { }
        public void RefreshCameraVisibility() { }
    }

    public sealed partial class MikuPlayerReplacerPlugin
    {
        private const WaterEffectQuality DefaultWaterQuality = WaterEffectQuality.High;
        private ConfigEntry<bool> _surfaceWetnessEnabled, _waterEffectMarkers;
        private ConfigEntry<WaterEffectQuality> _waterEffectQuality;
        private WetSurfaceFilm _waterDrops;
        private BodyWaterDrops _realtimeWater;
        private bool _wetnessPreparationFailed;

        internal bool WaterEffectMarkers
        {
            get { return _waterEffectMarkers != null && _waterEffectMarkers.Value; }
            set
            {
                if (_waterEffectMarkers != null && value != _waterEffectMarkers.Value)
                {
                    _waterEffectMarkers.Value = value;
                    MarkConfigDirty();
                }
            }
        }

        internal bool SurfaceWetnessEnabled
        {
            get { return _surfaceWetnessEnabled != null && _surfaceWetnessEnabled.Value; }
            set
            {
                if (_surfaceWetnessEnabled == null || _surfaceWetnessEnabled.Value == value) return;
                _surfaceWetnessEnabled.Value = value;
                _wetnessPreparationFailed = false;
            }
        }

        internal WaterEffectQuality WaterQuality
        {
            get { return _waterEffectQuality != null ? _waterEffectQuality.Value : DefaultWaterQuality; }
            set
            {
                if (_waterEffectQuality == null || value == _waterEffectQuality.Value) return;
                _waterEffectQuality.Value = value;
                _wetnessPreparationFailed = false;
            }
        }

        private void UpdateWaterDrops() { }
        private void ReleaseWaterDrops() { _waterDrops = null; _realtimeWater = null; }
        private void ReleaseWaterSystem() { ReleaseWaterDrops(); }
        private void ObserveBodyWater() { }
        private void BeginWaterPreparation() { _wetnessPreparationFailed = true; }
        private void RefreshWaterCameraVisibility(bool first) { }
    }

    /// <summary>
    /// Android decodes MMD BMP/TGA/DDS data on a worker; PNG/JPEG use
    /// UnityWebRequestTexture. Texture upload remains on the Unity thread.
    /// </summary>
    internal static class BackgroundImage
    {
        public static bool IsAsyncDecodable(string path)
        {
            return TexturePrefetch.IsMmdImage(path);
        }

        public static Task<TextureDecoder.Pixels> Read(string path, bool normal = false, bool flip = false)
        {
            return MmsWorker.Run(() => TextureDecoder.DecodePixels(System.IO.File.ReadAllBytes(path)));
        }

        public static Task WarmMaterial(MaterialData material, Dictionary<string, Texture2D> textures, Action guard)
        {
            return Task.CompletedTask;
        }
    }
}
#endif
