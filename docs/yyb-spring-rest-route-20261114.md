# Restore long-hair motion on zero-range spring networks

The preceding structural classification correctly found YYB Miku head-attached hair bodies, but the runtime treated their zero angular ranges as hard locks. It also mistook the short fringe bodies for a usable long-hair rig, preventing the existing bundle fallback. This caused the regression reported by the user.

Routing now distinguishes articulated joints from zero-range rotational-spring networks, using PMX fields only. Long shells driven by the latter return to the existing common geometric bundle solver. Fixed anchors and the explicitly articulated fringe remain on their source bones. A usable authored long rig must have a dynamic supported branch with at least 0.30 m rest reach; static bodies and a collection of short fringe bones do not satisfy the test. A prepared geometric plan takes priority over native-strand early exits.

This is a compatibility fallback for a reduced strand solver, not a claim that zero angular limits are free axes in MMD. It does not alter the source file or add YYB-specific name rules. Native VRM physics, Rapi articulated limits, first-person camera and culling are unchanged.

Verification: build; source-core regression check; Unity validation on seven real PMX files; anonymized classification; original fixed-root/fringe safeguards and land contact tests. YYB Miku routes to two bundles / 8,562 vertices; Nihua routes to two bundles / 7,822 vertices. YYB 10th Hair and NT variants also select geometric fallback; the Default Hair variant retains a usable articulated rig. In-game appearance still requires user verification.
