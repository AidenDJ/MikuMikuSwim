# Authored PMX collision shapes and cinematic hair — 2026-11-14

The active implementation is AuthoredHairCollision.cs. PMX static rigid bodies, and dynamic bodies fully locked to an animated static body, provide the obstacles. The original sphere/capsule/box dimensions, bone-relative position, orientation, collision groups and ignored groups are retained. Source joint pairs exclude direct connected-body contact. There are no Unity Collider components and no game-physics side effects.

Hair that has authored obstacles bypasses the automatically fitted torso volumes and the added cross-strand distance projection. The existing fd3ad70 integration core remains the reference, rather than enabling an unstable full rigid-body backend. Segment contact rotates a fixed-length segment onto an exterior supporting plane; it does not stretch endpoints. The existing contact-history correction prevents positional projection from adding velocity. A broad-phase bound skips far obstacles. Short fringe and sidelocks retain the source attachment joint angular range (without restricting other hair to that small range) and reject rotations that add penetration beyond their authored rest overlap.

When usable PMX body obstacles are absent, the previous inferred fallback remains. VRM is unchanged. This is use of authored collision geometry with the existing secondary-motion solver, not full MMD/Bullet dynamics or complete dynamic hair-to-hair contact. The old YYB-specific classifier suppression has been removed; classification uses the common path.

Cinematics: previously hidden hair triangles left in the skull renderer receive a separate cinematic-only renderer, selected by hair material and hair weights. It activates only while the cinematic hides the skull. It adds no duplicate shadows and is excluded from PDA preview. This addresses hidden fringe/root triangles, not geometry outside the camera frustum.

Validation: ValidateAuthoredHairCollision checks spheres, boxes and capsules at pitch 0/+90/-90, each with 100 contact iterations, fixed segment length, collision-mask exclusions and fringe protection. It imports the real definitions of three YYB variants, Rapi and Linne, and refreshes bone attachments through swim rotations. This does not replace visual game testing.

The attempted native Bullet backend did not pass complex-model stability checks and is not included or enabled. Its software-only source snapshot is preserved in build/mmd-bullet-experiment-20261114. Reference research: https://github.com/mrdoob/three.js/blob/r160/examples/jsm/animation/MMDPhysics.js and https://github.com/CandidumGames/UnityMMDTools .

Release validation: authored-collision-release.log reports AUTHORED_COLLISION_ALL_PASS. Imported obstacle counts: YYB 10th 85, YYB Default 97, YYB NT 94, Rapi 52, Linne 30. Nine primitive/orientation cases passed 100 repeated contacts each. Final game DLL dependency loading must pass before deployment.
