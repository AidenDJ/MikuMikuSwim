using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace MikuPlayerReplacer
{
    internal enum WaterEffectQuality { Low, Medium, High }

    public sealed partial class MikuPlayerReplacerPlugin
    {
        private const WaterEffectQuality DefaultWaterQuality = WaterEffectQuality.High;
        private static readonly int WaterDebug = Shader.PropertyToID("_MMSWaterDebug");
        private static readonly int OceanWaterline = Shader.PropertyToID("_MMSOceanWaterline");
        private static readonly int OceanDisplacement = Shader.PropertyToID("_MMSOceanDisplacement");
        private static readonly int WaterFirstPerson = Shader.PropertyToID("_MMSWaterFirstPerson");
        private static readonly AccessTools.FieldRef<Player, IWaterPlane> PlayerWaterPlane =
            AccessTools.FieldRefAccess<Player, IWaterPlane>("waterPlaneOverride");
        private ConfigEntry<bool> _surfaceWetnessEnabled, _waterEffectMarkers;
        internal bool WaterEffectMarkers
        {
            get => _waterEffectMarkers != null && _waterEffectMarkers.Value;
            set { if (_waterEffectMarkers != null && value != _waterEffectMarkers.Value) { _waterEffectMarkers.Value = value; MarkConfigDirty(); } }
        }
        private ConfigEntry<WaterEffectQuality> _waterEffectQuality;
        private BodyWaterDrops _realtimeWater;
        private WetGroundPuddles _mediumPuddles;
        private readonly System.Random _mediumWaterRandom = new System.Random();
        private readonly bool[] _footContact = new bool[2];
        private readonly Vector3[] _lastFootprint = new Vector3[2];
        private readonly float[] _nextFootprint = new float[2];
        private readonly float[] _footWetUntil = new float[2];
        private Mesh _footprintMesh;
        private Transform _footprintOwner;
        private ModelSole[] _footprintSoles;
        private AnimatedOceanSurface _animatedOcean;
        private float _effectWaterline, _immersionAge, _mediumDepositUntil;
        private float _lastFullWaterAt = float.NegativeInfinity;
        private Vector4 _renderWaterline;
        private bool _effectSubmerged, _effectDryInterior, _effectLocalWater, _effectFullySubmerged;
        private WetSurfaceFilm _waterDrops;
        private Coroutine _wetnessPreparation, _wetnessShaderPreload;
        private Player _wetnessPlayer;
        private const float DryingSeconds = 20f;
        private float _surfaceWetness;
        private bool _wetnessPreparationFailed, _ownsWetnessCapture;

        internal bool SurfaceWetnessEnabled
        {
            get => _surfaceWetnessEnabled != null && _surfaceWetnessEnabled.Value;
            set
            {
                if (_surfaceWetnessEnabled == null || _surfaceWetnessEnabled.Value == value) return;
                _surfaceWetnessEnabled.Value = value;
                _wetnessPreparationFailed = false;
                MarkConfigDirty();
                if (!value) ReleaseWaterSystem();
                else if (_built) BeginWaterPreparation();
            }
        }

        internal WaterEffectQuality WaterQuality
        {
            get => _waterEffectQuality != null ? _waterEffectQuality.Value : DefaultWaterQuality;
            set
            {
                if (_waterEffectQuality == null || value == _waterEffectQuality.Value) return;
                _waterEffectQuality.Value = value;
                _immersionAge = _mediumDepositUntil = 0;
                _effectSubmerged = false;
                _wetnessPreparationFailed = false;
                MarkConfigDirty();
                SaveConfigIfDirty();
                if (_built && SurfaceWetnessEnabled) BeginWaterPreparation();
                else ReleaseWaterDrops();
            }
        }

        private void ObserveBodyWater()
        {
            var player = Player.main;
            if (player != _wetnessPlayer)
            {
                if (_wetnessPlayer != null || player == null) ReleaseWaterDrops();
                _wetnessPlayer = player;
                _surfaceWetness = 0;
                _immersionAge = _mediumDepositUntil = 0;
                _lastFullWaterAt = float.NegativeInfinity;
                Array.Clear(_footWetUntil, 0, _footWetUntil.Length);
                _effectSubmerged = false;
            }
            if (!MasterEnabled || !SurfaceWetnessEnabled || player == null)
            {
                _surfaceWetness = 0;
                return;
            }
            bool gameSubmerged = player.IsUnderwater();
            bool decals = WaterQuality != WaterEffectQuality.High;
            _renderWaterline = Vector4.zero;
            bool enclosed = player.IsInside() || player.GetMode() == Player.Mode.LockedPiloting;
            _effectLocalWater = enclosed || player.currentWaterPark != null;
            IWaterPlane waterOverride = PlayerWaterPlane(player);
            bool hasOverride = waterOverride != null && !waterOverride.Equals(null);
            _effectDryInterior = !gameSubmerged && (_effectLocalWater || player.precursorOutOfWater && !hasOverride);
            _effectWaterline = WaterSurfaceY();
            if (!_effectDryInterior && !_effectLocalWater && !hasOverride)
            {
                Vector3 position = player.transform.position;
                if (Mathf.Abs(position.y - _effectWaterline) < 5f)
                {
                    if (_animatedOcean == null) _animatedOcean = new AnimatedOceanSurface();
                    var camera = Camera.main;
                    if (_animatedOcean.TryHeight(position, camera ? camera.transform.position : position, out float animatedHeight))
                    {
                        _effectWaterline = animatedHeight;
                        float delta = position.y - animatedHeight;
                        if (!decals) gameSubmerged = delta < (_effectSubmerged ? .025f : -.025f);
                    }
                    _renderWaterline = _animatedOcean.RenderWaterline;
                }
            }
            if (decals)
            {
                ObserveDecalWater(gameSubmerged || player.IsSwimming(), Time.time, Time.deltaTime);
                return;
            }
            _effectSubmerged = gameSubmerged;
            _effectFullySubmerged = gameSubmerged && (_effectLocalWater || player.transform.position.y < _effectWaterline - 2f);
            if (_effectFullySubmerged) _lastFullWaterAt = Time.time;
            _surfaceWetness = gameSubmerged
                ? 1
                : Mathf.MoveTowards(_surfaceWetness, 0, Time.deltaTime / DryingSeconds);
        }

        private void ObserveDecalWater(bool swimming, float now, float dt)
        {
            if (swimming)
            {
                _immersionAge += dt;
                _mediumDepositUntil = 0;
                _surfaceWetness = 1;
            }
            else
            {
                if (_effectSubmerged && _immersionAge >= .22f) _mediumDepositUntil = now + 5f;
                _immersionAge = 0;
                _surfaceWetness = Mathf.MoveTowards(_surfaceWetness, 0, dt / DryingSeconds);
            }
            _effectSubmerged = swimming;
        }

        private void ReleaseWaterDrops()
        {
            if (_wetnessPreparation != null) StopCoroutine(_wetnessPreparation);
            _wetnessPreparation = null;
            var film = _waterDrops;
            var realtime = _realtimeWater;
            var puddles = _mediumPuddles;
            _waterDrops = null;
            _realtimeWater = null;
            _mediumPuddles = null;
            WaterSceneCopy.SetPuddleActor(null);
            film?.Dispose();
            realtime?.Dispose();
            puddles?.Dispose();
            Shader.SetGlobalFloat(WaterDebug, 0);
            Shader.SetGlobalFloat(WaterFirstPerson, 0);
            Array.Clear(_footContact, 0, _footContact.Length);
            Array.Clear(_nextFootprint, 0, _nextFootprint.Length);
            if (_ownsWetnessCapture)
            {
                WaterSceneCopy.Active = false;
                WaterSceneCopy.Release();
                _ownsWetnessCapture = false;
            }
        }

        private void RefreshWaterCameraVisibility(bool first)
        {
            if (_waterDrops == null && _realtimeWater == null) return;
            Shader.SetGlobalFloat(WaterFirstPerson, first ? 1 : 0);
            _waterDrops?.RefreshCameraVisibility();
            _realtimeWater?.RefreshCameraVisibility();
        }

        private void ReleaseWaterSystem()
        {
            ReleaseWaterDrops();
            ReleaseAnimatedOcean();
            _mediumDepositUntil = _immersionAge = 0;
            _effectSubmerged = false;
            _lastFullWaterAt = float.NegativeInfinity;
            Array.Clear(_footWetUntil, 0, _footWetUntil.Length);
            _surfaceWetness = 0;
        }

        private void ReleaseAnimatedOcean()
        {
            _animatedOcean?.Dispose();
            _animatedOcean = null;
            _renderWaterline = Vector4.zero;
            Shader.SetGlobalVector(OceanWaterline, Vector4.zero);
            Shader.SetGlobalTexture(OceanDisplacement, null);
        }

        private void BeginWaterPreparation()
        {
            ReleaseWaterDrops();
            if (SurfaceWetnessEnabled && _container != null && !_wetnessPreparationFailed)
                _wetnessPreparation = StartCoroutine(PrepareSurfaceWetness(_container));
        }

        private IEnumerator PrepareSurfaceWetness(Transform owner)
        {
            yield return null;
            if (!WaterEffectShaders.Ready)
            {
                if (_wetnessShaderPreload == null)
                    _wetnessShaderPreload = StartCoroutine(WaterEffectShaders.PreloadAsync());
                yield return _wetnessShaderPreload;
                _wetnessShaderPreload = null;
            }
            if (owner == null || owner != _container)
            {
                _wetnessPreparation = null;
                yield break;
            }

            try
            {
                if (!WaterEffectShaders.Ready)
                    throw WaterEffectShaders.PreloadError ?? new InvalidOperationException("Wet surface shader preload failed.");
                var skins = new List<SkinnedMeshRenderer>();
                int cameraMask = 0;
                foreach (var skin in owner.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (skin == _neckInterior || skin.sharedMesh == null) continue;
                    skins.Add(skin);
                    cameraMask |= 1 << skin.gameObject.layer;
                }
                if (skins.Count == 0)
                {
                    _wetnessPreparation = null;
                    yield break;
                }
                var sources = skins.ToArray();
                if (WaterQuality != WaterEffectQuality.Low) WaterSceneCopy.SetPuddleActor(sources);
                if (WaterQuality == WaterEffectQuality.High)
                {
                    _realtimeWater = new BodyWaterDrops(sources[0], sources, true) { LabAttachedMode = true };
                    _realtimeWater.SetHairSource(_hairRenderer);
                    _realtimeWater.SetReceiverExclusion(owner);
                    WaterSceneCopy.Active = false;
                }
                else
                {
                    _waterDrops = new WetSurfaceFilm(sources) { LocalWetOnly = true, BaseWet = 1, Visible = false, HairSource = _hairRenderer };
                    _waterDrops.EnableSurfaceDecals();
                    WaterSceneCopy.Acquire(cameraMask);
                    WaterSceneCopy.Active = false;
                    _ownsWetnessCapture = true;
                    if (WaterQuality == WaterEffectQuality.Medium)
                        _mediumPuddles = new WetGroundPuddles(owner) { ActorModel = owner };
                }
            }
            catch (Exception error) { FailSurfaceWetness(error); }

            while (_waterDrops != null || _realtimeWater != null)
            {
                if (owner == null || owner != _container)
                {
                    _wetnessPreparation = null;
                    ReleaseWaterDrops();
                    yield break;
                }
                bool ready;
                try { ready = _realtimeWater != null ? _realtimeWater.PrepareNext() : _waterDrops.PrepareNext(); }
                catch (Exception error) { FailSurfaceWetness(error); break; }
                if (ready)
                {
                    if (_realtimeWater != null)
                        _realtimeWater.Soak(Mathf.Clamp01(1 - (Time.time - _lastFullWaterAt) / DryingSeconds));
                    Logger.LogInfo("Water effect ready. Quality=" + WaterQuality);
                    break;
                }
                yield return null;
            }
            _wetnessPreparation = null;
        }

        private void FailSurfaceWetness(Exception error)
        {
            _wetnessPreparationFailed = true;
            _wetnessPreparation = null;
            Logger.LogError("Water effects failed: " + error);
            ReleaseWaterDrops();
        }

        private void UpdateWaterDrops()
        {
            var player = Player.main;
            if (!MasterEnabled || !SurfaceWetnessEnabled || player == null || _wetnessPreparationFailed) return;
            if (_waterDrops == null && _realtimeWater == null)
            {
                if ((_surfaceWetness > .005f || _renderWaterline.x > 0) && _wetnessPreparation == null && RuntimeRigReady())
                    BeginWaterPreparation();
                return;
            }
            if (_wetnessPreparation != null) return;
            try { StepWaterEffects(player); }
            catch (Exception error) { FailSurfaceWetness(error); }
        }

        private void StepWaterEffects(Player player)
        {
            bool submerged = _effectSubmerged;
            Shader.SetGlobalVector(OceanWaterline, _renderWaterline);
            Shader.SetGlobalTexture(OceanDisplacement, _renderWaterline.x > 0 ? _animatedOcean?.RenderDisplacement : null);
            Shader.SetGlobalFloat(WaterDebug, WaterEffectMarkers ? 1 : 0);
            if (_realtimeWater != null)
            {
                _realtimeWater.GameSubmerged = _effectFullySubmerged;
                _realtimeWater.RenderAnimatedOcean = _renderWaterline.x > 0;
                UpdateWetFootprints(player);
                _realtimeWater.Step(Time.deltaTime, _effectWaterline, _effectDryInterior, Camera.main);
                return;
            }

            bool visible = _surfaceWetness > .005f;
            if (_mediumPuddles != null)
            {
                _mediumPuddles.Visible = !submerged;
                if (submerged) _mediumPuddles.HideRenderers();
                if (visible && !submerged && Time.time < _mediumDepositUntil && DepositMediumWater(player))
                    _mediumDepositUntil = 0;
                _mediumPuddles.Step(Time.deltaTime);
            }
            if (!visible && !_waterDrops.Visible)
            {
                WaterSceneCopy.Active = _mediumPuddles != null && _mediumPuddles.HasVisibleWater;
                return;
            }
            _waterDrops.Visible = visible;
            _waterDrops.Step(_surfaceWetness, _effectWaterline, _effectDryInterior, Time.unscaledTime);
            WaterSceneCopy.Active = _waterDrops.VisibleSurfaces > 0 || (_mediumPuddles != null && _mediumPuddles.HasVisibleWater);
        }

        private bool DepositMediumWater(Player player)
        {
            var left = ModelTransform("ankle_L") ?? SourceTransform("ankle_L");
            var right = ModelTransform("ankle_R") ?? SourceTransform("ankle_R");
            Vector3 center = left && right ? (left.position + right.position) * .5f : player.transform.position - Vector3.up * .5f;
            float stance = left && right ? Vector3.ProjectOnPlane(left.position - right.position, Vector3.up).magnitude : .2f;
            Vector3 origin = center + Vector3.up * .24f;
            if (!_mediumPuddles.TraceFloor(origin, .65f, .026f)) return false;
            Vector3 forward = Vector3.ProjectOnPlane(_container.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .5f) forward = Vector3.forward;
            Vector3 lateral = Vector3.Cross(Vector3.up, forward);
            float phase = (float)_mediumWaterRandom.NextDouble() * 6.283185f;
            for (int i = 0; i < 24; i++)
            {
                float angle = phase + i * 2.399963f;
                float jitter = (float)_mediumWaterRandom.NextDouble();
                float spread = Mathf.Sqrt((i + .5f) / 24f) * (.65f + jitter * .45f);
                Vector3 offset = lateral * (Mathf.Cos(angle) * spread * Mathf.Clamp(.32f + stance * .5f, .35f, .65f))
                    + forward * (Mathf.Sin(angle) * spread * .48f);
                float diameter = Mathf.Lerp(.028f, .010f, Mathf.Clamp01(spread)) * (.75f + jitter * .5f);
                _mediumPuddles.TraceFloor(origin + offset, .65f, diameter);
            }
            return true;
        }

        private void UpdateWetFootprints(Player player)
        {
            var controller = player.playerController;
            var motor = controller ? controller.activeController : null;
            bool canPlant = motor is GroundMotor && motor.grounded && player.motorMode != Player.MotorMode.Vehicle;
            float now = Time.time;
            float waterline = _effectDryInterior ? float.NegativeInfinity : _effectWaterline;
            if (!_effectSubmerged && _surfaceWetness <= 0 && now >= _footWetUntil[0] && now >= _footWetUntil[1]
                && (_effectDryInterior || Mathf.Abs(player.transform.position.y - waterline) > 2f))
            {
                if (_footContact[0] || _footContact[1]) Array.Clear(_footContact, 0, _footContact.Length);
                return;
            }
            var mesh = _bodyRenderer ? _bodyRenderer.sharedMesh : null;
            if (_footprintOwner != _container || _footprintMesh != mesh)
            {
                _footprintOwner = _container;
                _footprintMesh = mesh;
                _footprintSoles = mesh ? new[] { ModelSole.Build(_bodyRenderer, ModelTransform("ankle_L")),
                    ModelSole.Build(_bodyRenderer, ModelTransform("ankle_R")) } : null;
            }
            for (int i = 0; i < 2; i++)
            {
                var sole = _footprintSoles?[i];
                if (sole == null) { _footContact[i] = false; continue; }
                sole.UpdatePose();
                Vector3 position = sole.Center;
                if (_effectFullySubmerged || sole.Lowest.y < waterline)
                    _footWetUntil[i] = now + DryingSeconds;
                float wetness = Mathf.Clamp01((Mathf.Max(_footWetUntil[i], _lastFullWaterAt + DryingSeconds) - now) / DryingSeconds);
                if (!canPlant || wetness <= 0)
                {
                    _footContact[i] = false;
                    continue;
                }
                bool moved = Vector3.ProjectOnPlane(position - _lastFootprint[i], Vector3.up).sqrMagnitude > .18f * .18f;
                bool stamp = now >= _nextFootprint[i] && (!_footContact[i] || moved);
                _footContact[i] = _realtimeWater.TraceFootprint(sole, stamp ? wetness : 0, waterline);
                if (_footContact[i] && stamp)
                {
                    _lastFootprint[i] = position;
                    _nextFootprint[i] = now + .18f;
                }
            }
        }

    }
}
