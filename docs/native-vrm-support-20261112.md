# Native VRM preview, 2026-11-12

VRM files now go through the official UniVRM importers, not VrmReader -> PmxData -> PmxConverter. VRM 0.x uses VRMImporterContext and VRM 1.0 uses Vrm10Importer without normalizing the authored transforms. Both retain the imported renderer hierarchy, skin bind poses, blend shapes, textures and materials. ModelData supplies labels and measurements for the existing game animation driver; it does not reconstruct VRM rendering.

## Materials

Native glTF PBR and MToon shaders are bundled for the game's Unity 2019.4 renderer. Original normal maps and strength, metallic/roughness parameters, emission, occlusion maps, transparency modes and cutoffs are retained by the official importer. Packed PBR textures are handled by UniGLTF, including roughness-to-smoothness conversion. The old suit-material replacement and base-color emission fill are bypassed for native materials. User-selected glow remains an optional override.

Jaiboi retains 21 normal-map materials, one emissive material, eye metallic=1 and authored alpha cutoff. Om retains six normal-map materials. Neither file references a separate AO or metallic-roughness texture, and neither declares a height map. This change does not invent missing source maps or claim support for unspecified height extensions.

## Skeleton, physics and visibility

The game retargeter drives the imported humanoid bones directly. No synthetic PMX skeleton, reconstructed bind poses or generic PMX cloth chains are used. VRM 0.x uses the original VRMSpringBone solver; VRM 1.0 uses the original FastSpringBone buffer/scheduler and authored constraints. Both run once after the final game pose pass, with a bounded timestep. The automatic native animation/physics pass is disabled to avoid duplicate updates.

First-person meshes follow the author's VRM flags and the official head-mesh eraser. Third-person/PDA views retain the full model. Per-instance mesh copies retain original skinning and allow MMS material visibility controls without modifying cached source meshes. Cache eviction and teardown preserve shared resource ownership. Live physics/visibility use a cached binding instead of traversing the hierarchy every frame.

## Dependency provenance

Official UniVRM release: https://github.com/vrm-c/UniVRM/releases/tag/v0.99.4

This is the pinned release used for Unity 2019.4 compatibility, with both UniVRM and VRM release packages. Player runtime assemblies are compiled from player sources; UnityEditor dependencies are rejected by the load probe. MIT licenses accompany the preview package.

Two small SDK patches are reproducibly applied by tools/patch_native_vrm_sdk.py:

- Vrm10Instance destruction disposes an existing runtime without creating one for an inactive cached source asset.
- FastSpringBoneScheduler adds a timestep overload while preserving its original Schedule() API, allowing MMS to cap long frame steps.

## Verification and limits

All eight installed VRMs passed official import and the compiled plugin bridge checks: Jaiboi, Om, erube_v1.5, Hayaseyuuka, 依蕾娜, HatsuneMikuNT, Linne_v16 (VRM 1.0), and f芙宁娜. Checks cover cloned bone references, original bind poses/blendshape counts, normal/emission/occlusion/metallic texture references, numeric PBR parameters, transparency keywords/queues, first/third-person switching, 60 moving-root physics steps with finite transforms, and source-mesh lifetime after clone destruction. All 13 runtime libraries passed player type loading without UnityEditor references. Logs are under build/native-vrm-project.

These are editor integration checks, not an in-game visual or grip-IK approval. Subnautica underwater lighting/postprocessing, held-item alignment, authored spring stability under actual gameplay and cinematic visibility still need user playtesting. Native springs follow author settings; the existing PMX-specific hair/clothing tuning controls do not currently rewrite those settings. VRM extensions unsupported by the pinned SDK are not automatically supported.

The existing MMS-0.1.5.zip remains unchanged. Native support is packaged separately as MMS-NativeVRM-preview.zip.

## Runtime fixes after the first preview

The actual player exposed a missing shader lookup that editor asset registration masked: `MaterialFactory.LoadAsync` failed with `shader: VRM/MToon not found`. The bundled shaders are now supplied through an explicit resolver at material creation time, including the packed-map conversion shaders. Post-import replacement alone was too late. `patch_native_vrm_sdk.py` applies this additional SDK hook reproducibly.

A separate crash was an actual system commit exhaustion. Windows Resource Exhaustion event 2004 at 21:25:58 recorded Subnautica using 18,353,401,856 bytes (about 17.1 GiB). The Unity log shows the next 37,858,872-byte native buffer allocation failing while opening Furina's preview. An earlier 20:11 event also recorded about 18.1 billion bytes for the game; the new VRM pipeline is not the only possible contributor to total memory pressure. The logs do not identify all of that memory's owners.

Native imports now check available Windows commit before parsing and at import checkpoints, retain a safety reserve, serialize imports, and stop superseded preview requests. Failed/canceled import hierarchies are explicitly destroyed. Disk reading runs on a worker, while creation of the parser's Unity native buffers resumes on the Unity context. This avoids additional loads when memory is already exhausted; it does not guarantee recovery from all unrelated system or game allocations.

PMX preview parsing/conversion already runs on a worker, and external PNG/JPEG loading already uses UnityWebRequestTexture. `MatchDecalWeights` now uses a spatial grid, preserving the original radius, nearest-four order and weights. A deterministic 20,000-vertex/1,000-query test, including negative coordinates and boundary/coincident positions, matched exhaustive search exactly with 8,986 candidates instead of 20 million pair checks. This is a query reduction, not an end-to-end game frame-rate measurement. Full PMX live hierarchy/mesh construction is still synchronous; it has not been claimed to be spread across frames.

`ValidateNativeRuntime.Run` now enters Unity play mode and awaits the actual incremental loader. All eight models passed the original bridge checks on this path, alongside low-memory rejection and stale-preview cancellation checks. The revised package is MMS-NativeVRM-preview-fix1.zip. Game visuals and switching latency still require user playtesting; no game was launched by the test.

## Texture memory and failed-import lifetime fix

The SDK's TextureFactory.Dispose originally cleared its cache without destroying cached native textures. Failed/canceled imports do not reach ownership transfer, so repeated failed attempts orphaned those textures. The SDK patch now destroys untransferred cached textures, and releases temporary metallic/occlusion source maps even when conversion is canceled. The per-texture deserializer also destroys its own in-flight texture on cancellation, before it reaches that cache.

Native images now release decoded CPU copies immediately. Oversized textures are resampled on the GPU to a default maximum dimension of 2048, preserving aspect ratio, alpha, sampler settings, and linear/sRGB interpretation. `[Model] VrmMaxTextureSize` can be set from 256 to 8192 and takes effect for newly imported assets after restart. When available system commit is below 2 GiB, the effective limit is at most 1024. Packed-map conversion outputs also release CPU copies. Geometry remains readable for the existing visibility/skinning features.

Memory checks now reserve 128 MiB plus an estimate for the specific phase, instead of requiring a fixed 640 MiB at every checkpoint. PNG/JPEG dimensions are inspected before decode to budget staging allocations. Very large images can still be rejected when even a single decode cannot fit; resampling happens after decoding and does not eliminate that peak. Under pressure the old PDA preview and unused source assets are released before importing the replacement, unused texture prefetches are cleared, and large managed buffers can be collected. The external texture prefetch cache now has a 128 MiB bound in addition to its count limit. The active worn model is retained.

Play-mode validation passed all eight existing VRMs with textures at or below the configured limit and no readable CPU texture copies. Three sequential cancellations after texture allocation left no additional Texture2D objects. A controlled 4096x1024 RGBA test measured 44,739,812 bytes for the default import and 11,185,380 bytes after resampling to 2048x512, about 75% less. Linear and sRGB readback matched within tolerance, including alpha=0.4. These are texture-level editor measurements; they do not establish a percentage reduction for total Subnautica memory. Logs: build/native-vrm-project/native-memory-release.log.

The replacement test package is MMS-NativeVRM-memory-fix.zip. A restart is required to release textures orphaned by the previous build.
