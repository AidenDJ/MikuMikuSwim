# Hair-only rollback

User clarified that the rollback covers hair identification and handling, not the entire mod. Restored those subsystems from 6d955bc (the implementation following the request to identify from MMD/PMX structure rather than secondary-part names).

Restored: structural secondary-motion classifier and authored-hair selection; source collision response and geometry grouping; hair preparation/build routing; root visibility trimming; legacy strand simulation, posing and authored angular limit application. HairDynamics v2 has no callers and is inactive. Source history and the pre-rollback version remain preserved in Git.

Preserved unrelated later changes: eye-pivot/camera alignment, Welder ownership correction, third-person interaction targeting, asynchronous PMX selection/preview image consumption, and face/eye material policies. VRM continues using its existing native backend.

Verification: build, legacy integrator comparison, seven actual PMX model checks including anonymous-secondary-name invariance, Rapi fringe/side-hair limits, source primitive collisions. Rollback restores the historical behavior, including limitations that led to later hair experiments; no claim that all earlier hair issues are resolved.
