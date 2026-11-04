# Nexus upload fields — MMS 0.1.3

## Description

MMS (MikuMikuSwim) replaces the Subnautica player with a full MMD/PMX model. It retargets
55 bones of the vanilla player skeleton at runtime, so swimming, walking, arm, hand and
finger animations all follow the game character.

No models are included. You supply your own PMX model and textures, subject to the model
author's license. The in-game interface follows the game's language setting, and can be
switched instantly from the MMS console (F2); `UiLanguage` under `[Interface]` in the
config file forces either language too. Plugin code is MIT-licensed:
https://github.com/AidenDJ/MikuMikuSwim

## Installation instructions

1. Install BepInEx 5.4.x (x64 / Unity Mono):
   https://www.nexusmods.com/subnautica/mods/1108

2. Close the game, then merge the archive's `BepInEx` folder into the Subnautica root.

3. Put each model in its own folder under
   `BepInEx\plugins\PlayerModelReplacer\Models\` (`model.pmx` + textures).

4. Launch the game, accept the MMS notice with **I agree** (我同意), then load a save.

In game: **V** = PDA Model page, **F2** = MMS console, **F5** = first/third/second person.

## Main features

- 55-bone full-body retargeting, including all fingers
- First person, over-the-shoulder third person and front-facing second person (F5)
- PDA Model page: preview/apply models, hide or glow materials, physics sliders
- Hair, skirt, clothing and accessory physics with body collision
- Held-item arm IK that keeps the vanilla item animation
- Automatic hair/clothing/accessory detection on model import
- PMX 2.0/2.1 (PMD not supported); png/jpg/bmp/tga/dds textures
- F2 console: master switch, key rebinding and model rebuild

## Requirements

- Subnautica 1.22.83031 (Steam, 64-bit)
- BepInEx 5.4.x x64 / Unity Mono (not included):
  https://www.nexusmods.com/subnautica/mods/1108
- A PMX model and its textures (not included)

## Shout outs

- Thank you to the MMD creators who make and share Miku models — your work is what makes
  this mod possible.
- Screenshot model: 三目YYB / 希儿法定配偶. All model rights remain with the authors.
- Credit is not permission: using any model still requires following its terms and, where
  required, getting the creator's permission. No endorsement by the model authors is implied.
- Thanks to the BepInEx and Harmony teams.
- MMS is not affiliated with Crypton Future Media; Hatsune Miku and other character names
  belong to their respective owners.
