# MMS — MikuMikuSwim

Replace the Subnautica player character with a full MMD (PMX) model. MMS retargets 55
bones of the vanilla player skeleton at runtime, so the model follows the game's swimming,
walking, arm, hand and finger animations instead of being a static prop attached to the
camera.

**No models are included.** You supply PMX models and textures; MMS loads them at runtime.
Each model remains subject to its author's own license.

## Features

- Full-body retargeting: 55 bones, including both legs, both arms and all fingers.
- Three camera modes: first person, over-the-shoulder third person and front-facing
  second person (**F5**).
- PDA **Model** tab: preview before applying, per-material hide, glow, hair/skirt/clothing/
  accessory/water physics toggles, and sliders for hair stiffness, gravity, head pitch
  following and more. Settings are saved per model.
- Hair, skirt, clothing and accessory physics with body collision.
- Held-item arm IK that preserves the vanilla item trajectory; smoother transitions when
  switching held items.
- Cinematic/PDA camera compatibility, first-person head handling and a generated neck cap.
- **MMS console** (**F2**): master switch, rebind menu/console keys, rebuild the model.
- Automatic model analysis on import: hair, clothing and accessory chains are detected
  from bone names, materials, skin weights and PMX rigid-body metadata.

## Requirements

- **Subnautica** 1.22.83031 (Steam, 64-bit, Unity 2019.4.36).
- **BepInEx 5.4.x** (x64 / Unity Mono). Recommended:
  [Tobey's BepInEx Pack for Subnautica](https://www.nexusmods.com/subnautica/mods/1108).
- A PMX model of your choice (not included).

## Installation

1. Install BepInEx 5 and confirm the game creates `BepInEx\LogOutput.log`.
2. Close the game.
3. Extract the `BepInEx` folder from this archive into the game root, merging folders:

   ```
   ...\steamapps\common\Subnautica\BepInEx\plugins\PlayerModelReplacer\...
   ```

4. Put each model in its own folder under
   `BepInEx\plugins\PlayerModelReplacer\Models\`, for example:

   ```
   Models\MyModel\
       model.pmx
       tex\...
   ```

5. Start the game. The MMS notice appears on first run; read it, then tick
   *Don't show again* and choose **I agree** (我同意). **I refuse** (我拒绝) quits the game.

Manual installation is recommended. Keep the `BepInEx` folder structure intact.

## How to use

| Key | Action |
| --- | --- |
| **V** (configurable) | Open the PDA **Model** page |
| **F2** (configurable) | MMS console |
| **F5** | Cycle first person → third person → second person |
| **Numpad 4/6, 8/2, +/-** | Move the third/second-person camera; **5** resets |

On the Model page, click a model name to preview its T-pose, then click **Apply model**
(应用模型). Drag with the left mouse button to rotate the preview, use the wheel to zoom
and the right mouse button to pan. Material checkboxes hide parts or enable glow; the
physics groups and sliders take effect immediately. Added a model while the game is
running? Click **Refresh list** (刷新列表).

The in-game interface follows the game's own language setting: switch the game to English
and the MMS pages switch with it, no restart. The MMS console (**F2**) has an **Interface
language** row that applies immediately as well. `[Interface] UiLanguage` in
`BepInEx\config\com.miku.subnautica.playerreplacer.cfg` (`Auto`, `Chinese` or `English`)
also works, but a hand edit needs a restart. This page describes the main controls; the
archive includes a Chinese manual (`README.md`) and an English quick start (`README_EN.md`).

## Models and licensing

- MMS does not bundle models, model textures or game files.
- Before using a model, read its own README/terms: credit requirements, modification
  rules, commercial-use restrictions and prohibited uses. Model copyright and permissions
  belong to the model's author.
- **Do not redistribute models through this mod, and do not upload models you do not have
  permission to share.**
- Screenshots on this page show models made by their respective authors; credits are
  listed below.

## Known limitations

- Model proportions differ from the game's dive suit. Hand thickness and some item grips
  may show slight intersections; this is a property of the model, not the vanilla item.
- Hair and skirts use a simplified cloth simulation. Fast arm swings may briefly intersect
  the cloth; increasing hair stiffness reduces it.
- The plugin is built for game version 1.22.83031. A game update may require a rebuild.
- The mod is only active while the player character is visible; vehicles and some
  scripted states show the vanilla character or hide the model.

## Credits

- [BepInEx](https://github.com/BepInEx/BepInEx) and Harmony — mod loader and runtime patching.
- PMX 2.1 field layout reference: [OpenMMD specification](https://github.com/dskjal/OpenMMD/blob/main/docs/specification/pmx2.1-specification.md).
- Model authors whose models appear in the screenshots: *(add the names/handles here and
  link to their pages if they allow it)*.
- MMS / MikuMikuSwim is not affiliated with Crypton Future Media. Hatsune Miku and other
  character names are trademarks of their respective owners.

## Permissions

- Plugin source code: MIT License — https://github.com/AidenDJ/MikuMikuSwim
- You may use the plugin and its code under the MIT terms with credit.
- Please do not re-upload this mod or its files to other sites without permission.
- Models are not part of this mod and may not be redistributed with it.

## Version

0.1.3 — model compatibility fixes. See the changelog on this page.
