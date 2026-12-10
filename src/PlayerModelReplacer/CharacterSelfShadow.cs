#if !ANDROID_PORT
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MikuPlayerReplacer
{
    // A light-space map for the replacement character's local shadow detail.
    internal sealed class CharacterSelfShadow
    {
        private const int Size = 512;
        private static readonly int Map = Shader.PropertyToID("_MMSCharacterShadow");
        private static readonly int Matrix = Shader.PropertyToID("_MMSCharacterShadowMatrix");
        private static readonly int Depth = Shader.PropertyToID("_MMSCharacterShadowDepth");
        private static readonly int Enabled = Shader.PropertyToID("_MMSCharacterShadowOn");
        private readonly List<Material> _materials = new List<Material>();
        private readonly Dictionary<Shader, int> _passes = new Dictionary<Shader, int>();
        private Transform _owner;
        private SkinnedMeshRenderer[] _renderers;
        private RenderTexture _target;
        private CommandBuffer _commands;

        public void Render(Transform owner, Vector3 light)
        {
            Shader.SetGlobalFloat(Enabled, 0);
            if (owner == null || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RFloat)) return;
            if (_owner != owner)
            {
                _owner = owner;
                _renderers = owner.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            }

            Bounds bounds = default(Bounds);
            bool hasBounds = false;
            foreach (var renderer in _renderers)
            {
                if (!CanDraw(renderer)) continue;
                if (hasBounds) bounds.Encapsulate(renderer.bounds);
                else { bounds = renderer.bounds; hasBounds = true; }
            }
            if (!hasBounds) return;
            if (_target == null)
            {
                _target = new RenderTexture(Size, Size, 24, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear)
                {
                    name = "MMS character shadow map",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
                _commands = new CommandBuffer { name = "MMS character self-shadow" };
            }
            if (!_target.IsCreated() && !_target.Create()) return;

            float radius = Mathf.Clamp(bounds.extents.magnitude + 0.08f, 0.5f, 3.5f);
            var center = bounds.center;
            var rotation = Quaternion.LookRotation(-light, Mathf.Abs(light.y) < 0.98f ? Vector3.up : Vector3.forward);
            var view = Matrix4x4.TRS(center + light * (radius + 0.05f), rotation, new Vector3(1, 1, -1)).inverse;
            var projection = Matrix4x4.Ortho(-radius, radius, -radius, radius, 0.01f, radius * 2 + 0.10f);
            var matrix = GL.GetGPUProjectionMatrix(projection, true) * view;
            var depth = light / (radius * 2 + 0.10f);

            _commands.Clear();
            _commands.SetRenderTarget(_target);
            _commands.ClearRenderTarget(true, true, Color.clear);
            _commands.SetGlobalMatrix(Matrix, matrix);
            _commands.SetGlobalVector(Depth, new Vector4(depth.x, depth.y, depth.z, 0.5f - Vector3.Dot(center, depth)));
            int draws = 0;
            foreach (var renderer in _renderers)
            {
                if (!CanDraw(renderer)) continue;
                renderer.GetSharedMaterials(_materials);
                int count = Mathf.Min(renderer.sharedMesh.subMeshCount, _materials.Count);
                for (int i = 0; i < count; i++)
                {
                    var material = _materials[i];
                    if (material == null || material.renderQueue >= 3000) continue;
                    if (!_passes.TryGetValue(material.shader, out int pass))
                    {
                        pass = material.FindPass("MMS_CHARACTER_SHADOW");
                        _passes.Add(material.shader, pass);
                    }
                    if (pass < 0) continue;
                    _commands.DrawRenderer(renderer, material, i, pass);
                    draws++;
                }
            }
            if (draws == 0) return;
            Graphics.ExecuteCommandBuffer(_commands);
            Shader.SetGlobalTexture(Map, _target);
            Shader.SetGlobalFloat(Enabled, 1);
        }

        private static bool CanDraw(SkinnedMeshRenderer renderer) => renderer != null
            && renderer.enabled && renderer.gameObject.activeInHierarchy && !renderer.forceRenderingOff
            && renderer.sharedMesh != null && renderer.shadowCastingMode != ShadowCastingMode.ShadowsOnly;

        public void Release()
        {
            Shader.SetGlobalFloat(Enabled, 0);
            _owner = null;
            _renderers = null;
            _passes.Clear();
            _materials.Clear();
            if (_commands != null) { _commands.Release(); _commands = null; }
            if (_target == null) return;
            Shader.SetGlobalTexture(Map, null);
            _target.Release();
            Object.Destroy(_target);
            _target = null;
        }
    }
}
#endif
