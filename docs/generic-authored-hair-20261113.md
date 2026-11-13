# Generic authored hair graph revision

The shared solver reads PMX rigid-body mode, mass and translation damping. Fully locked joints connecting a dynamic body to an animated static body identify fixed roots. Existing hair chains retain their authored skeleton; models without usable definitions keep the inferred fallback. The YYB-name exception was removed.

PMX hair-to-hair joints now export a distance graph. Cross-chain links are solved before the hair bones are posed, using inverse mass, small compliant slack and fixed animated anchors. Position corrections move the Verlet history equally, so projection does not create velocity. Both the graph and its cached references clear when a model unloads. Collision remains controlled by the existing option.

The legacy fd3ad70 integration, gravity, bending and drag core remains verified by tools/verify_reference_hair.py. Defined roots replace the scalp-distance heuristic on authored PMX chains. Camera-sphere pushing was removed: cutscenes keep visible hair and carry its state through scripted root turns. Measured elliptical body contact from the preceding revision remains in use.

Validation: Unity generic-hair-graph.log reports LOADING_PHYSICS_ALL_PASS. Rapi: 10 fixed/112 dynamic classified hair bones, 199 exported links; Linne: 2/163 and 151; YYB Default: 4/70 and 72; YYB NT: 2/84 and 96; YYB 10th: 0/9 and 0. These are exported counts, not the filtered runtime cross-chain count. Graph tests cover rotated frames (0/90/180 degrees), fixed anchors, inverse mass, convergence and zero resting correction. Contact/length, existing sleeve weights and original 4K loading regressions passed.

This is a generic secondary-motion approximation, not a Bullet/MMD rigid-body implementation. It does not implement every PMX joint angular limit or collision mask. Automated checks do not substitute for visual swimming, running and cinematic verification on every model. Native VRM import/material support is retained; this revision adds PMX graph metadata, not new VRM joint data.
