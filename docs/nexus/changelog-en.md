# Changelog

## 0.1.3 — model compatibility fixes

- Fixed the YYB sailor-uniform collar: its cloth bones sat about a metre away from the
  mesh while parented to the skirt chain, so the collar swung on a metre-long lever.
  Bones whose PMX rigid body is far from the bone are now placed on the body and
  re-hung from the joint graph.
- Fixed the menbou swimsuit upper arm folding in half: skin placed on `左肩塗` / `左腕塗`
  copy bones was folded into the chest; those bones now follow the mapped shoulder and
  upper arm.
- Fixed the TdaArlvitHiroMikuWater belly tearing while swimming: the model has no `腰`
  bone, so its `下半身` pelvis now follows the game's hips.
- DDS textures (DXT1 / DXT3 / DXT5) are decoded by the plugin.
- Texture alpha is classified as mask, solid, soft overlay (for soft shadow overlays such
  as `HairShadow`) or a safe fallback, instead of one threshold for every texture.
- All 44 installed models pass the offline conversion and compatibility checks.

No models, model textures, voice/audio files, BepInEx binaries or game files are included.

## 0.1.2 — English interface

- The in-game interface is now bilingual: the PDA **Model** page, the MMS console (**F2**)
  and the first-run notice.
- The language follows the game's own language setting by default: change the game to
  English and the MMS pages follow immediately, with no restart.
- The MMS console (**F2**) has an **Interface language** row (Auto / Chinese / English)
  that applies the moment it is clicked.
- `UiLanguage` under `[Interface]` in
  `BepInEx\config\com.miku.subnautica.playerreplacer.cfg` forces one language; a hand edit
  there needs a restart.
- English labels are longer than the Chinese ones, so the slider label column widens in
  English.
- Models, physics and rig behaviour are unchanged.

No models, model textures, voice/audio files, BepInEx binaries or game files are included.

## 0.1.1 — automatic parts fix

- Fixed a stray skirt-hem spike on some YYB models (for example YYB Styled Re Mikus Miku).
  Root-level helper bones (`センター先` / `Y先`) were incorrectly detected as clothing and
  simulated, which pulled a single visible shirt vertex away from the mesh. Root-level
  control bones and their branches are now excluded from automatic secondary-motion
  detection.
- Added a regression check for this case to the model compatibility probe.

No models, model textures, voice/audio files, BepInEx binaries or game files are included.

## 0.1.0 — first public release

Initial public release of MMS (MikuMikuSwim).

- Full-body retargeting of 55 vanilla player bones, including both legs, both arms and all
  fingers.
- First-person, over-the-shoulder third-person and front-facing second-person cameras.
- PDA **Model** page: preview before applying, per-material hide, glow, physics toggles and
  sliders for hair/cloth behaviour; settings stored per model.
- Hair, skirt, clothing and accessory physics with body collision.
- Held-item arm IK that preserves the vanilla item trajectory.
- Cinematic/PDA camera compatibility, first-person head handling and a generated neck cap.
- Automatic hair/clothing/accessory detection on model import, including PMX rigid-body
  and joint metadata.
- MMS console (**F2**) for master switch, key rebinding and model rebuild.

No models, model textures, voice/audio files, BepInEx binaries or game files are included.

### Development notes

Earlier internal builds used their own 0.1.x sequence and are not public releases. Their
technical notes are kept in the project's local `docs/` folder and are not included in the
release archive. Public releases start at 0.1.0.
