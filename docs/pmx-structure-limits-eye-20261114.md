# PMX structure, authored limits and eye alignment — 2026-11-14

## Identification
PMX does not define a hair/clothing/accessory semantic category. MMD simulates rigid bodies and joints selected by the author; it does not infer these categories from a universal hair tag.

The PMX secondary-motion classifier now uses mode-0 animated body anchors, breadth-first rigid-body joint connectivity, primary humanoid attachment, bone hierarchy, connected mesh extent near the crown and vertex weights. Secondary bone names, rigid-body names, material names and texture filenames do not select hair physics. Primary humanoid aliases still identify head/hips/limbs for retargeting; eye aliases identify the camera reference. Those are separate from secondary-motion classification.

Unrigged crown-attached long shells use geometric grouping. Source rigs with physical bodies keep their source topology. A rigid head attachment stays fixed when authored that way. A hat and hair with identical topology and geometry cannot always be distinguished semantically: PMX contains no field to resolve that ambiguity. No model-specific YYB/Rapi classification rules were added.

## Rapi author audit
See `rapi-authored-physics-20261114.csv` for every source joint and coefficient. The central fringe root has zero angular freedom; the next joint permits 0–20 degrees about author X, zero Y, and approximately ±20 degrees Z (some mirrored strips are asymmetric). Side-hair roots are locked; their first movable joints permit 0–6.6667 degrees X, zero Y, and ±6.6667 degrees Z, expanding farther down the chain. These are source PMX axes, before coordinate conversion.

Previously only an attachment to a static root constrained the chain swing. Now each applicable child joint has a reference relative to its physical parent and source joint frame. Limits apply after posing, accepted endpoints update particle history, and fringe contact guards preserve original rest overlap rather than forcing it outside the skull. Joint-distance ordering also handles sibling deform bones in lattice rigs; lateral links do not create recursive angular constraints.

## PMX data actually used
| Data | Current use |
| --- | --- |
| Body mode 0/1/2 | Animated proxies versus simulated secondary bones; locked attachments |
| Shape, dimensions, position, rotation, bone binding | Source sphere/box/capsule collision proxies and offsets |
| Collision groups and exclusion masks | Pair selection; directly connected pairs excluded |
| Joint body indices, frame rotation, angular min/max | Physical ancestry and per-bone angular bounds |
| Bone parents, tails, append rotation, vertex indices/weights | Retargeting, strand graph, geometry grouping and skinning |
| Linear damping | Existing strand damping approximation |
| Friction | Product of source pair coefficients, tangent reduction limited by normal contact impulse |
| Mass, angular damping, rotational spring | Existing breast/ear secondary-motion approximation, not a complete hair rigid-body integration |
| Translation min/max, positional spring, restitution | Parsed/exported; not fully solved by the current fixed-length strand integrator |
| IK, SDEF/QDEF, local/fixed axes, other joint types, PMX 2.1 soft bodies | Not a full MMD runtime implementation; no claim of equivalent support |

Resting collisions retain contact in a small separation band so corrected frames do not alternate between losing contact and striking the body again. The existing hair integrator is retained; the native Bullet/PhysX experimental backends are not enabled.

## Camera
Eye detection chooses one left/right eye pair instead of averaging similarly named helper bones. Final first-person alignment runs after head-look rotation, including swim pitch. It translates the replacement model to the gameplay camera; it does not move the gameplay camera. Third-person and cinematic framing retain their separate paths. Models without a valid eye pair retain the existing head fallback; exact eye height cannot be guaranteed from an absent landmark.

## Verification
Production DLL built successfully. Unity tests cover source sphere/box/capsule collisions at 0/+90/-90 degree orientations, fixed segment lengths, masks, linked-skull protection, contact release, and 900-frame land-gravity contact runs. Seven real PMX files cover three YYB 10th variants, Rapi, Linnae, YYB Miku and Nihua. Rapi exercises 8 fringe and 14 side-hair joint bounds at -85/0/+85 degrees. All seven preserve classification after secondary bones, body and material names are anonymized. The legacy integration comparison passes.

These are component and source-data checks. Full swimming motion, land contact appearance and camera framing still require in-game visual confirmation by the user.
