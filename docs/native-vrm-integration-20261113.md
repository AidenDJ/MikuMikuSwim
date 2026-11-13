# Native VRM integration corrections — 2026-11-13

This continues the native UniVRM 0.x/1.0 path; it does not convert VRM to PMX. The existing MMS-0.1.5 release archive is not replaced.

## Loading and memory peaks

Jaiboi and Om were rejected by the whole-file allocation estimate: their actual VRM files are 333.3 MiB and 223.5 MiB. Jaiboi contains about 259 MiB of geometry/accessor data, so resizing embedded images alone was insufficient.

NativeVrmPreprocessor streams individual buffer views into a derived native GLB cache. It downsamples oversized images independently and changes suitable morph-delta accessors into standard glTF sparse accessors, including implicit zero accessors. Meshes, skins, nodes, material definitions, expression bindings, and the number/order of morph targets remain intact. Originals are read-only. Cache keys include source path, length, timestamp, texture limit, and cache format version. Caches are stored in the current user's temporary MMS-NativeVRM directory.

The SDK now copies GLB segments directly into native buffers without a temporary full-BIN array. Repeated zero-only morph input arrays share a per-import zero buffer; mutable sparse reconstruction buffers remain separate and are disposed with their importer. File/native buffers can be collected before snapshot construction under memory pressure. Automatic texture limits are at most 1024 below 2 GiB of available system commit and at most 512 below 768 MiB. Remaining memory protection is retained; no unlimited-memory guarantee is made.

tools/verify_native_vrm_cache.py compared every original/cached geometry accessor numerically, with exact float values, and compared structural metadata at the float32 precision consumed by the importer. All eight models passed. Representative cached sizes:

| Model | Original MiB | Cached MiB in validation |
| --- | ---: | ---: |
| Jaiboi | 333.3 | 99.3 |
| Om | 223.5 | 20.1 |
| Hayaseyuuka | 21.2 | 8.0 |
| Linne_v16 | 321.6 | 48.5 |

These are file/cache sizes, not total game-memory measurements. Sizes vary with the automatically selected texture limit. The first cache build takes longer; subsequent loads reuse the cache. Native preview preparation is allowed up to 180 seconds instead of the PMX preview's 30 seconds.

## First person and arms

Native first-person visibility now follows the selected first/third-person view directly. It bypasses the old single-head/body renderer proximity and cinematic subset logic, which assumes the PMX split-renderer layout. Native author flags and the official headless mesh are retained. Tests require at least one renderer to be hidden in first person and check the visibility state of each renderer.

Native humanoid arms now receive the same initial game-bind-pose direction calibration as imported PMX arms. Only the native bones are posed: native mesh vertices and bind poses are not rewritten, preventing double deformation. This change still needs in-game grip/animation approval; an editor import check cannot establish gameplay arm quality.

## Environment lighting and opacity

Subnautica's SkyApplier supplies Marmoset spherical-harmonic irradiance rather than a conventional Unity ambient probe. NativeVrmLighting translates the current sky's coefficients and diffuse exposure into per-renderer Unity SH values, preserving existing property blocks. This avoids using fake emission or an arbitrary minimum brightness. It runs after the final game pose and follows environment changes.

Render tests with native MToon and Standard materials used a black global ambient probe, then applied supplied sky coefficients. Both Forward and DeferredShading paths changed from black to the expected lit output, with alpha=1. Native opaque MToon materials also explicitly restore One/Zero blending, depth writes, opaque render type/queue, and disabled alpha-blend/test keywords. Authored transparent materials keep their mode. Furina's six source materials all declare opaque rendering.

These controlled tests do not reproduce Subnautica's entire underwater/postprocessing pipeline. Furina's reported translucent appearance, first-person clipping in cinematic extremes, and arm alignment must still be confirmed in the actual game. No game was launched or controlled for validation.

## Validation artifacts

- build/native-vrm-project/native-complete-validation2.log: play-mode asynchronous loading, original skinning/morph preservation, first/third-person switching, moving-root physics, shader rendering, cancellation lifetime, and low-memory policy checks.
- build/native-vrm-support/model-fixtures.json and tools/verify_native_vrm_cache.py: original/cache structural and geometry comparisons.
- Player-runtime type-load probe: actual game managed dependencies, no UnityEditor references.

Package: MMS-NativeVRM-integration-fix.zip. Restart the game after installing.

## Startup and cache lifetime follow-up

The subsequent game log showed successful native imports followed by repeated BuildModel failures at IL 0x028f while reading NativeVrmAsset.Instance.gameObject. The cached native component had already been destroyed. The existing host startup code explicitly documents that Subnautica clears the DontDestroyOnLoad scene at StartScreen; unlike parsed PMX data, native Unity model objects cannot survive that purge simply by remaining in a managed cache.

VRM startup import is now deferred until Player.main exists and is processed asynchronously by the existing Player.LateUpdate pump. Destroyed source assets are rejected by both pristine and preview cache lookups. A worn source destroyed by a later scene transition is reloaded instead of repeatedly attempting to instantiate its invalid component. Cache eviction after building a PDA preview now runs after restoring the worn model's metadata, so the temporary preview context cannot cause eviction of the worn source. Disposed assets become invalid immediately, before Unity's deferred destruction runs.

The play-mode lifecycle regression test checks ordinary scene unload, an explicit persistent-source purge, invalidity detection, re-import, and simultaneous protection of active/preview assets while evicting an unused source. These passed along with all eight model import/render/visibility/physics tests. Log: build/native-vrm-project/native-source-lifetime.log. This simulates the relevant lifecycle boundaries; it does not launch Subnautica or claim a full in-game startup test.

Replacement package: MMS-NativeVRM-lifecycle-fix.zip.

## PBR environment reflection, head mask and load scheduling

The diffuse sky bridge did not supply the game's specular environment to Unity's PBR shader. NativeVrmLighting transfers the current sky's specular cubemap, specular exposure and appropriate HDR/RGBM decode parameters. The intermediate implementation used a local reflection probe; gameplay showed that this also changed nearby objects. That probe has been removed. The current implementation supplies renderer-local environment data to a Standard-derived deferred pass, retaining original native material properties/maps and full G-buffer output. The game camera rendering path is not changed.

The shader preserves normal strength/maps, metallic/smoothness values and maps, emission, occlusion, alpha modes/cutoffs, and the imported material samplers. The native importer requests Standard through the explicit shader resolver and receives the bundled native PBR implementation. No VRM-to-PMX conversion is involved.

VRM 0.x's first-person erase root is now explicitly assigned from the imported humanoid Head mapping after cloning. This avoids relying on a missing firstPersonBone declaration or a lookup performed while the import root was dormant. Tests inspect the actual triangles of every visible first-person skinned renderer and reject remaining head/descendant bone influences; counting hidden renderers alone was insufficient.

The runtime importer now cooperatively yields after about 4 ms of scheduled work instead of yielding unconditionally for each tiny importer step. File I/O and suitable importer math remain on workers, cancellation and memory checks remain active, and the source stays dormant during the import. Individual Unity operations are not preemptible, so the budget is not a hard maximum frame time. Detailed per-stage timings and actual yield counts are logged. On a hot-cache editor validation run, Jaiboi took about 6.2 seconds (80 yields) and Om about 2.1 seconds (28 yields). These are not gameplay timing guarantees; initial cache preparation and actual frame rate affect elapsed time.

Render validation with a fully metallic surface, black emission, no direct light and zero diffuse irradiance showed black without the supplied cubemap and the expected colored reflection with it. This passed for both Forward and DeferredShading camera paths. All eight models passed triangle-level head masking, original mesh/bind-pose/material preservation, physics, cancellation and source-lifetime tests. Logs: build/native-vrm-project/native-pbr-head-timing.log. The entire Subnautica postprocessing/camera pipeline still requires user playtesting.

Replacement package: MMS-NativeVRM-pbr-head-fix.zip.

## Deferred visibility and player-pose follow-up

The PBR shader includes its actual deferred pass. Validation captures the camera GBuffer2 after the G-buffer event and checks that the native surface wrote its normal there; final framebuffer alpha alone is insufficient. The intermediate custom environment probe was subsequently removed because it affected nearby objects. Current reflection-isolation tests are described below.

The player build preserves the native transform hierarchy and sibling ordering. NativeVrmAsset.RestorePose restores local poses without rebuilding parents, and the player binding receives the actual constructed head/neck transforms rather than resolving positional paths again after player preparation. Tests now run this restoration path before attaching visibility and check every node identity afterward.

VRM 0.x head masking uses the neck ancestor when present, covering mouth/collar interior faces bound to neck rather than head. Authored Both annotations go through automatic head masking for this camera use. VRM 1.0's generated first-person meshes receive the additional neck erasure too. First-person-hidden native renderers are disabled, rather than merely marked ShadowsOnly; their full head shadow is consequently not retained in first person. The original full mesh is enabled in third person. PDA preview temporarily selects third-person renderers and explicitly restores the worn model's visibility afterward. A camera close to the head also activates masking if camera collision has moved a third-person view inside it.

All eight models passed enabled-state checks and triangle-level head/neck influence checks after native pose restoration. G-buffer output, environment reflections, original bind poses, cancellation and source lifetime checks passed. Log: build/native-vrm-project/native-depth-visibility-release.log. These controlled scene tests still do not reproduce all Subnautica postprocessing and camera animations; the user must confirm the reported screenshot pose in the game.

Intermediate replacement package: MMS-NativeVRM-depth-visibility-fix.zip.

## Source configuration binding and reflection isolation

The latest game log contradicts the earlier editor-only visibility result: Jaiboi logged `firstPerson=True visible=20 hidden=0`, and Furina logged `visible=3 hidden=0`. The previous binding did not establish a headless view in the player, despite receiving first-person state. An editor pass was therefore insufficient evidence of a gameplay fix.

Visibility now reads annotations from the pristine imported source and explicitly erases neck/head-weighted triangles using the actual cloned skin bones. It does not call Setup on a cloned SDK first-person component or depend on that component retaining its runtime configuration. Original full renderers are disabled in first person; separately owned erased meshes retain the body. A missing head mask fails the binding instead of exposing an unmasked model. Native spring roots, collider configuration and VRM 1 constraints are also explicitly rebound from the source to clone transforms, avoiding the same dependency on copied SDK configuration.

Regression tests deliberately remove cloned VRM 0 first-person components and clear copied spring configuration; VRM 1 cloned metadata is also cleared before binding. All eight models passed. Jaiboi produced 20 hidden original renderers and Om 12. Tests inspect visible triangle weights, enabled states, third-person restoration, original bind poses and 60 moving-root simulation steps. This reproduces missing copied configuration but does not prove which exact player serialization step caused the original empty mask.

NativeVrmLighting no longer creates reflection probes or changes global environment settings. The custom Standard-derived deferred pass evaluates its supplied renderer cubemap in the material's indirect-light contribution while writing the normal Standard G-buffers. Forward/deferred GPU tests retain colored reflections on a fully metallic model surface, with no diffuse or emission contribution. A separate nearby Standard sphere remains unchanged, and the reflection-probe count remains zero. Occlusion and authored material parameters are preserved.

Validation log: `build/native-vrm-project/native-source-config-isolated-ibl.log` (`NATIVE_BRIDGE_ALL_PASS`, reflection isolation in both camera paths). Original-model analysis: `build/native-head-analysis/models.json`, generated by `tools/analyze_native_vrm_heads.py`. No Subnautica gameplay was launched or controlled; the reported camera pose still requires user confirmation.

Current replacement package: MMS-NativeVRM-isolated-ibl-head-fix.zip.

## Normal-map pixel regression

The user's missing bump detail was reproduced with a synthetic tilted normal texture: built-in Standard changed GBuffer2, whereas the bundled MMS/NativePBR output was identical with `_NORMALMAP` on and off. Counting bound textures had missed this rendering failure.

The custom deferred pass declared global shader features while reused Standard passes declare the corresponding features as local keywords. These scopes have been aligned with `shader_feature_local` for all matching material features. Before the correction the bundled deferred fragment had 8 programs and no local feature variants; afterward it contains 128 programs, 124 using local keyword combinations.

The regression now checks actual G-buffer pixel differences, not just texture bindings. Synthetic normal-on/off difference changed from zero to 0.4039. Original Jaiboi normal maps passed for 21 materials (largest mean RGB difference 0.1212), and Om for 6 materials (0.1261). Emission-on/off framebuffer checks also passed. The test uses a perspective camera and verifies DeferredShading was actually selected, since Unity 2019 falls back to forward rendering for orthographic cameras. These controlled normal tests ran with the newly bundled player shader, alongside all eight model binding/physics/lifetime tests and reflection-isolation checks.

Log: `build/native-vrm-project/native-normal-keywords-release.log` (`NATIVE_BRIDGE_ALL_PASS`). Actual game lighting remains subject to user confirmation. No original VRM textures or authored normal strength values were modified.

Current replacement package: MMS-NativeVRM-normal-keywords-fix.zip.

## Subsequent quality, opacity and load changes

The subsequent implementation separates normal-map resolution from color maps, bounds total normal storage by the model's available-memory budget, and preserves normal sampling with per-texture anisotropy. Equivalent effective resolutions reuse one cache across memory-budget changes. Shader prewarming is restricted to the selected model's actual feature combinations and uses the import scheduling budget.

Opaque/cutout MToon now writes deferred depth/G-buffers, retains native ambient/rim/matcap/emission/outline calculations, and receives local deferred diffuse lighting. Transparent materials retain their original forward path. Both dynamic-light paths, G-buffer normals and outline coverage have explicit tests. Downward held-arm reach no longer receives the headward-swimming elbow restriction.

See `docs/vrm-quality-opacity-ik-20261113.md` for validation and practical limits. Latest package: `MMS-VRM-quality-opacity-ik-fix.zip`.
