# Hair routing and cinematic visibility follow-up

Recognizing vertices as hair is distinct from trusting their bone names as a directly simulated rig. PMX hair inferred from materials/attachments remains classified as hair for mesh splitting and visibility. BoneData.InferredHair records that provenance. The imported-strand builder uses the named/inherited rig; inferred long shells use the geometric bundle fallback. A fringe-only rig no longer suppresses that fallback. No model-name condition selects either path.

The reported YYB Miku and Nihua hair is mostly weighted to HA/HZ bones. Both now retain 158 inferred hair bones as metadata while selecting four geometric bundles (8562/7822 vertices respectively), instead of discarding the long hair or stepping every inferred helper independently. Existing cloth-labelled bones may be corrected by dominant explicitly hair-labelled material ownership. Chinese hair tuft/strand/tip labels are recognized.

Reconstructed hair restores the reference root-direction blend and transported frame. Posed synthetic bone positions follow accepted particle joints instead of accumulating another hierarchy of positions. Authored obstacle contact retains visible card offsets and original hair-body radius; it no longer adds the old measured cloth padding on top. Synthetic strands exclude authored hair attachment bodies as unknown-owner body obstacles, avoiding collisions with their own mounts.

Below the scalp, coincident material/UV seam vertices within a 0.1 mm quantization cell are joined for topology grouping. The source mesh and vertex positions are not changed. A regression case with two independently indexed strips now creates one continuous bundle.

Cinematics follow the user's selected policy: distant tails remain visible; fringe, sideburns and roots stay in the skull/near-head hidden subset. The extra renderer that forcibly restored those hidden triangles is removed, including its duplicate mesh memory.

Validation: hair-topology-visibility-final.log reports AUTHORED_COLLISION_ALL_PASS, HAIR_MATERIAL_SEAM_PASS and usable geometric routes on both reported models. Seven real PMX models were imported. Primitive contact, offset surfaces, fringe tunnelling, source limits and group filtering regressions passed. verify_reference_hair.py retains the baseline integration core. Automated route/contact tests are not a visual game pass; user swimming and cinematic testing remains necessary.
