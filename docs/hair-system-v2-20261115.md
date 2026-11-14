# Hair system v2: first runtime implementation

## Pipeline
Recognition remains name-led with inherited/material evidence, as explicitly requested. Source rigid shapes and masks are retained. Supported source bones and geometric fallback bundles feed the same new PMX long-strand dynamics path, preventing an authored zero-range joint from freezing an entire long strand in the pose stage. Short fringe/sideburn constraints and native VRM spring simulation retain their existing backends.

## New dynamics
HairDynamics owns explicit world-space particle velocity and rest curvature. A step is subdivided to at most 1/120 s (bounded at six substeps). Only the attachment point is pinned; the old 10 cm pin, world-rest leash, root aim blend and per-bone hard pose clamp no longer drive long hair. Segment lengths are projected from the attachment outward. Bending follows the previous segment's transported local rest curvature, not a spring pulling every particle to a world-space default pose. Air/water gravity and damping use existing controls, and submerged flow is an acceleration.

Contacts run inside substeps. Projection removes incoming normal velocity instead of creating rebound energy; longitudinal velocity is removed by the length constraint. The source moving-contact response updates velocity once per rendered step. Source head surfaces additionally reject motion deeper into the skull while preserving rest overlap. Rest poses and teleports clear kinetic state. Cached arrays and per-chain contact callbacks avoid per-frame particle allocations.

## Posing and visibility
The existing minimal-twist skinning frames are reused. Their artificial first-segment aim blend is skipped for v2 long hair. Imported source hard angle clamping is not reapplied after v2 projection; this avoids freezing zero-range spring networks. The new backend is consequently an approximation, not an MMD rigid-body implementation. Source angular limits are retained by the short-hair backend.

First-person visibility is still the existing separate head/long-hair split; this release does not claim to have redesigned its camera-local clipping. Cinematic long-hair completeness still needs separate visual validation. Native VRM and garments are not migrated to this new solver.

## Validation and remaining work
New solver tests: 30/60/144 FPS, eight-second moving-root/settling run, fixed lengths and root anchoring, plus 1200-frame contact run. Existing moving surface, friction, release, seven-model route and source-limit tests pass. Non-migrated legacy integration comparison passes. These checks do not establish rendered quality for Springfield, Linnae, YYB racing or every other model; runtime logs now identify each v2 chain.

Outstanding from the user's prior report: verify/repair cinematic clipping, Welder free-hand animation, native VRM Furina garment deformation, Symphony eye rendering and main-thread loading/application hitches. A complete universal hair system is not claimed finished by this first runtime iteration.
