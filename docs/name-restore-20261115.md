# Restore name-led PMX compatibility

Restored the pre-structure classifier (bone names, inherited names and material evidence) from commit 962f861, with traditional fringe spelling recognized. Source bodies, masks and articulated limits remain available. Anonymous-name invariance is deliberately no longer a requirement at the user request.

Welder is explicitly a right-hand-only adaptive tool; left target metadata cannot claim its free arm. Alpha-zero head hiding is now restricted to face-labelled surfaces and includes near-invisible (<=2%) face overlays, protecting optional eye materials. This model policy requires visual validation and is not a full material-morph implementation.

Geometric long-hair root skinning now blends onto the first simulated bone over a shorter span, reducing the rigid root region. First-person tail root trimming is reduced from 12 cm to 2.5 cm; long tails retain more of their upper geometry in cinematics while scalp/fringe still use the head split.

Build, collision and real-model routing checks pass with the restored name classifier. This does not establish visual correctness of the 10th preview, Symphony eyes, Welder free-arm animation or cinematics. Main-thread alpha scanning/mesh upload/application remains a source of short loading hitches; previous async parse and image-consumption changes remain, and complete loading optimization is still outstanding.
