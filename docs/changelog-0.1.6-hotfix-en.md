# MMS 0.1.6-hotfix Changelog

December 1, 2026 · Changes since the 0.1.6 release

## Camera and Vehicles

- Fixed the character model moving along with freecam or the Scanner Room drone. The drone can be controlled from third person, and exiting drone view restores the previous camera view.
- The intro and the Seamoth and Prawn Suit boarding and docking sequences now use the mod's first-person eye position to reduce camera clipping. This includes the relevant Moonpool and Cyclops docking sequences.
- Fixed the dive mask obstructing the view while boarding or piloting the Seamoth and Prawn Suit. Adjusted the Seamoth's arm IK to reduce outward elbow flare.
- Reduced over-the-shoulder camera jitter near bulkheads while piloting the Cyclops and fixed the front-facing camera getting stuck in place.

## Model Physics and Materials

- Reduced abnormal twitching in PMX bangs, side locks, and other hair strands while preserving their natural sway as the character turns. Hair strands, animated anchors, and neck colliders now advance together in each fixed physics step. Post-solve joint projection, which could repeatedly pull strands out of place, has been disabled.
- Fixed some translucent PMX fabric rendering as opaque and restored smooth transparency gradients in eye overlays.

## Exit-Water Effects

- The F2 exit-water effects quality now defaults to **High** for new configurations, enabling real-time droplets, runoff, and puddles where water lands. Existing configurations keep their saved quality setting.
- First-person view now culls facial wetness and droplets that get too close to the camera, keeping them from obstructing the view.

## Installation

- The archive includes the `BepInEx/plugins/PlayerModelReplacer/Models/` directory and installation instructions in English and Chinese. Place PMX or VRM files in that directory or its subfolders.
- Close the game, then merge the archive's `BepInEx` folder into the game directory. Keep your existing models and configuration files. The internal plugin version remains `0.1.6`.

The hair solver passed Unity batch regression tests. In-game visuals and headset behavior still need verification.
