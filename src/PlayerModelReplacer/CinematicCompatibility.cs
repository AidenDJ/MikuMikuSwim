using UnityEngine;
using UnityEngine.Rendering;

namespace MikuPlayerReplacer
{
    public sealed partial class MikuPlayerReplacerPlugin
    {
        private Vector3 _camAppliedLocalPos;
        private Transform _cinematicHeadRig;
        private Quaternion _cinematicHeadRest;
        private SkinnedMeshRenderer _neckInterior;
        private readonly System.Collections.Generic.List<Material> _neckInteriorMaterials =
            new System.Collections.Generic.List<Material>();

        private void ReleaseNeckInterior()
        {
            _neckInterior = null;
            foreach (Material material in _neckInteriorMaterials)
                if (material != null) Destroy(material);
            _neckInteriorMaterials.Clear();
        }

        private void BuildNeckInterior()
        {
            if (_bodyRenderer == null || _headRenderer == null || _neckBone == null || _headBone == null)
                return;
            MeshData body = null, head = null;
            foreach (MeshData md in _data.Meshes)
            {
                if (md.Role == MeshData.RoleBody && body == null) body = md;
                if (md.Role == MeshData.RoleHead && head == null) head = md;
            }
            if (body == null || head == null) return;
            Transform space = _bodyRenderer.transform;
            MeshData cap = NeckCapGeometry.Build(body, head,
                space.InverseTransformPoint(_neckBone.position), space.InverseTransformPoint(_headBone.position));
            if (cap == null)
            {
                Logger.LogInfo("Neck interior: no closed head/body seam found; no synthetic surface added.");
                return;
            }
            Shader shader = Shader.Find("Standard");
            if (shader == null) return;
            GameObject go = new GameObject("Miku_NeckInterior");
            go.layer = space.gameObject.layer;
            go.transform.SetParent(space, false);
            Mesh mesh = new Mesh();
            mesh.name = cap.Name;
            mesh.vertices = cap.Vertices;
            mesh.uv = cap.Uvs;
            mesh.boneWeights = cap.Weights;
            mesh.bindposes = _bodyRenderer.sharedMesh.bindposes;
            mesh.subMeshCount = cap.Indices.Length;
            Material[] materials = new Material[cap.Indices.Length];
            for (int i = 0; i < materials.Length; i++)
            {
                mesh.SetTriangles(cap.Indices[i], i);
                Material source = _materials[cap.SubMeshMaterials[i]];
                Material material = new Material(shader);
                material.name = "Miku_NeckInterior_" + i;
                material.mainTexture = source.mainTexture;
                material.mainTextureScale = source.mainTextureScale;
                material.mainTextureOffset = source.mainTextureOffset;
                material.color = source.HasProperty("_Color") ? source.color : Color.white;
                material.SetFloat("_Glossiness", 0f);
                material.SetFloat("_SpecularHighlights", 0f);
                // A dedicated opaque material: do not alter the model's alpha
                // textures or let atlas transparency reopen the neck cap.
                _neckInteriorMaterials.Add(material);
                materials[i] = material;
            }
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _neckInterior = go.AddComponent<SkinnedMeshRenderer>();
            _neckInterior.sharedMesh = mesh;
            _neckInterior.bones = _bodyRenderer.bones;
            _neckInterior.rootBone = _bodyRenderer.rootBone;
            _neckInterior.sharedMaterials = materials;
            _neckInterior.updateWhenOffscreen = true;
            _neckInterior.shadowCastingMode = ShadowCastingMode.Off;
            _neckInterior.enabled = false;
            Logger.LogInfo("Neck interior: " + cap.Vertices.Length + " seam vertices, "
                + cap.Indices.Length + " closed rings.");
        }

        // Release only transforms we still own. A scripted camera may already
        // have written a fresh position/rotation before our final late pass.
        private void ReleaseCinematicView(Camera cam)
        {
            Transform t = cam.transform;
            if (_camMoved && _camMovedT == t)
            {
                if ((t.localPosition - _camAppliedLocalPos).sqrMagnitude < 0.000001f)
                    t.localPosition = _camBaseLocalPos;
                if (Quaternion.Angle(t.localRotation, _camAppliedLocalRot) < 0.05f)
                    t.localRotation = _camBaseLocalRot;
            }
            _camMoved = false;
            _viewBlend = 0f;
            _viewApplied = 0;
        }

        private void UpdateCinematicEyeCamera(Camera camera, bool forceFirstPerson)
        {
            ReleaseCinematicView(camera);
            if (_headBone == null || !_hasModelEyeAnchor) return;
            Transform view = camera.transform;
            if (!forceFirstPerson &&
                (_viewMode != 0 || (view.position - _headBone.position).sqrMagnitude >= .64f))
                return;

            _camBaseLocalPos = view.localPosition;
            _camBaseLocalRot = view.localRotation;
            view.position = _headBone.TransformPoint(_modelEyeHeadLocal) - view.forward * .02f;
            _camAppliedLocalPos = view.localPosition;
            _camAppliedLocalRot = view.localRotation;
            _camMovedT = view;
            _camMoved = true;
        }

        private void ApplyFirstPersonHeadLook()
        {
            if (DroneViewActive || ExternalCyclopsView || ForceFirstPersonCinematic()) return;
            if (_headBone == null || _container == null)
                return;
            bool cinematic = CinematicActive();
            if (cinematic && _viewMode != 0 && !VrIsActive) return;
            // Third-person look is handled separately. First person must also
            // follow the camera while idle and while holding an item.
            float weight = cinematic || _viewApplied == 0 ? 1f : 1f - _viewBlend;
            if (weight <= 0.0001f) return;
            Camera cam = Camera.main;
            Transform parent = _container.parent;
            if (parent == null || !TryGetPlayerViewPose(out var viewPosition, out var viewRotation)) return;
            if (cinematic && !VrIsActive && !FreecamActive && cam != null)
            {
                ReleaseCinematicView(cam);
                viewPosition = cam.transform.position;
                viewRotation = cam.transform.rotation;
            }
            // An external shot owns its own framing; it must not turn the
            // character to match a camera metres away from the source skull.
            if (cinematic && !VrIsActive && (viewPosition - _headBone.position).sqrMagnitude > 0.64f) return;
            if (_cinematicHeadRig != _headBone)
            {
                _cinematicHeadRig = null;
                for (int i = 0; i < _pairs.Length; i++)
                {
                    if (_pairs[i].Target != _headBone) continue;
                    _cinematicHeadRest = _pairs[i].TargetRestRot;
                    _cinematicHeadRig = _headBone;
                    break;
                }
            }
            if (_cinematicHeadRig == null) return;
            // Some sequences animate the camera only, leaving the source skull
            // upright. Replace its look in mesh space, including roll; adding
            // the camera delta to the animated head would double the tilt.
            Quaternion target = _container.rotation * Quaternion.Inverse(parent.rotation)
                * viewRotation * _cinematicHeadRest;
            if(!cinematic && _viewApplied==0 && _hasModelEyeAnchor && !_neckPivotHeadLook)
                EyeAnchor.RotateHead(_headBone,_modelEyeHeadLocal,target,weight);
            else _headBone.rotation = Quaternion.Slerp(_headBone.rotation, target, weight);
        }

        // Camera animations can finish after LateUpdate. Check visibility again
        // immediately before the main camera culls; preview cameras are excluded.
        internal static void ProtectFirstPersonCamera(Camera camera)
        {
            MikuPlayerReplacerPlugin p = _instanceBox as MikuPlayerReplacerPlugin;
            if (ReferenceEquals(p, null) || camera == null || camera != Camera.main
                || !p.MasterEnabled) return;
            if (!DetachedCamera && (ForceFirstPersonCinematic() || CinematicActive() && p._viewMode != 0 && !VrIsActive)) p.UpdateViewCamera(false);
            p.UpdateVrCamera(camera);
            p.UpdatePlayerMask();
            if(p._container==null||!p._built||!p._container.gameObject.activeInHierarchy)return;
            p.UpdateFirstPersonVisibility();
        }

        private bool _transitionHeadHidden;

        private void UpdateFirstPersonVisibility()
        {
            Camera cam = Camera.main;
            bool cinematic = CinematicActive();
            bool vehicleFirst=Player.main!=null&&Player.main.motorMode==Player.MotorMode.Vehicle&&!IsCyclopsPilot(Player.main);
            bool nearHead=cam!=null&&_headBone!=null&&(cam.transform.position-_headBone.position).sqrMagnitude<.64f;
            PDA pda=Player.main!=null?Player.main.GetPDA():null;
            if(pda!=null&&pda.isInUse&&_viewMode!=0&&cam!=null&&_headBone!=null)
            {
                Vector3 eye=_hasModelEyeAnchor?_headBone.TransformPoint(_modelEyeHeadLocal):_headBone.position;
                float reach=Mathf.Max(.06f,_headHideDistance.Value)+cam.nearClipPlane;
                nearHead=(cam.transform.position-eye).sqrMagnitude<reach*reach;
            }
            bool forceFirstPerson=ForceFirstPersonCinematic();
            int effectiveView=forceFirstPerson ? 0 : CameraVisibilityPolicy.EffectiveView(_viewMode, vehicleFirst && !cinematic);
            bool first=!DetachedCamera&&(VrIsActive||CameraVisibilityPolicy.FirstPerson(effectiveView,cinematic,nearHead,pda!=null&&pda.isInUse));
            bool canHide = !DetachedCamera && cam != null && _headBone != null
                && (_hideHead.Value || cinematic || forceFirstPerson);
            bool transition = canHide && !VrIsActive && !cinematic && !forceFirstPerson &&
                (_viewApplied != 0 || _viewMode != 0 && (pda == null || !pda.isInUse) && !vehicleFirst);
            bool hide = false;
            if (transition)
            {
                Vector3 eye = _hasModelEyeAnchor ? _headBone.TransformPoint(_modelEyeHeadLocal) : _headBone.position;
                float distance = Vector3.Distance(cam.transform.position, eye);
                float nearPlaneAllowance = Mathf.Min(.045f, cam.nearClipPlane);
                float edge = (_transitionHeadHidden ? .155f : .115f) + nearPlaneAllowance;
                hide = _viewBlend < .999f && distance < edge;
            }
            else if (canHide && first)
            {
                float pad = cam.nearClipPlane * Mathf.Tan(cam.fieldOfView * 0.5f * MmsMath.Deg2Rad)
                    * Mathf.Sqrt(1f + cam.aspect * cam.aspect);
                hide = _nativeBinding != null ||
                    (cam.transform.position - _headBone.position).sqrMagnitude < Mathf.Pow(_headHideDistance.Value + pad, 2f);
                if (!hide && _headRenderer != null)
                {
                    Bounds bounds = _headRenderer.bounds;
                    bounds.Expand(pad * 2f);
                    hide = bounds.Contains(cam.transform.position) ||
                        bounds.Contains(cam.transform.position + cam.transform.forward * cam.nearClipPlane);
                }
            }
            _transitionHeadHidden = hide;
            if (_nativeBinding != null)
            {
                _nativeBinding.SetFirstPerson(hide);
                RefreshWaterCameraVisibility(hide || first);
                return;
            }
            SetHeadHidden(hide);
            if (cinematic && _hairRenderer != null)
            {
                if (!_hairRenderer.enabled) _hairRenderer.enabled = true;
                if (_hairRenderer.shadowCastingMode != ShadowCastingMode.On)
                    _hairRenderer.shadowCastingMode = ShadowCastingMode.On;
            }

            UpdateCinematicHairClip(cam,false); // Restore original topology; no cinematic triangle clipping.

            // Vehicle seating must retain the full model. Do not substitute an
            // arms-only mesh when the seated camera approaches the torso.
            if (_neckInterior != null) _neckInterior.enabled = hide;
            RefreshWaterCameraVisibility(hide || first);
        }
    }
}
