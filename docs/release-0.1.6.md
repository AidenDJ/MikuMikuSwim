# MMS 0.1.6 更新日志（对比 0.1.5）

发布日期：2026-11-28
适用：Subnautica 1.22 / Unity 2019.4 / Mono / x64 / BepInEx 5

## 相比 0.1.5 的主要变化

- **导入**：完善 PMX / VRM 导入与兼容性，支持原生高分辨率贴图，修复部分模型异常透明；补充 PMX 伴随贴图、法线、粗糙度与材质覆盖。
- **材质与光照**：扩展 PBR、法线、粗糙度、SPH/SPA 支持，改善材质光照与阴影；支持整体补光、原生自发光倍率、按材质独立的发光和周围光照，颜色跟随材质贴图。
- **头发与物理**：重写通用 PMX 头发处理，利用作者刚体、关节、碰撞和骨骼拓扑，按发束长度与质量分布调整响应；改善穿模、拉伸、抽搐和过度甩动；补全长发布料、发束合并、发根/头皮固定和手臂/腿部碰撞。
- **视角与 IK**：改善眼位对齐、第一人称头发显示和发根隐藏；修复部分 PDA、持物、载具手部 IK；取消载具内额外身体防遮挡。
- **VR**：支持模型眼位绑定，修复偏移累积，接入完整过场动画路径。
- **PDA / 界面**：支持文件夹分层浏览、模型目录内保存设置、手柄操作与物理调节；修复有效设置入口消失；模型页支持中英文。
- **性能与诊断**：优化加载、预览、应用模型与物理计算；增加骨骼、碰撞体和性能调试显示。
- **兼容性修复**：补齐未绑定骨骼的作者刚体和物理父路径；统一春田「静享芳醇」两侧响应；按质量集中程度降低短发过大摆幅。
- **出水与水效**：新增出水湿身、滴水、地面水洼/湿痕与局部水流；三档质量，可在 F2 控制台切换或关闭。

## 水效与水物理（0.1.5 之后新增）

- **出水湿身**：离开水面后身体和衣物保留湿润贴花，随时间和运动逐渐变干；重新入水会再次浸湿。湿润会改变材质的反射、粗糙度和明暗，头发湿度还会改变头发/布料的阻尼，干燥后恢复。
- **局部水效**：身体表面的水滴、贴身细流、地面水洼与湿痕、落点积水。积水按 **48×48** 的水深/湿度网格模拟，单块最多 **32** 个活跃区域，水洼约 **180 秒**、湿痕约 **300 秒** 衰减；更新和纹理上传分帧处理，避免同一帧集中开销。
- **三档质量**：F2 → “启用出水效果”：
  - **Low**：仅全身湿润贴花；
  - **Medium**：贴花 + 脚下积水；
  - **High**：贴花 + 积水 + 实时水滴、水流和落点积水。
  配置项 `[Effects] WaterQuality`，总开关 `[Effects] ExitWaterDrops`。
- **湿态物理**：`[Physics] SurfacePhysics`（默认开）把水面以上/以下分开：露出水面的布料按干布处理（真实向下的重力、空气阻尼、几乎没有暗流），水下保持湿布的漂浮和阻力；基地、逃生舱、载具内部按空气处理。关掉则全部按水下计算。
- 这是有界的局部近似（水深网格、少量面片/水团、粒子），不是全局流体或 GPU 流体模拟；不会改变游戏本体的水面渲染。

## 本次 0.1.6 构建新增（2026-11-28）

### VR

- **左摇杆按下（L3）循环视角**：第一人称 → 越肩 → 第二人称 → 第一人称。
  - 主路径读 OpenVR 原生控制器状态（Vive 触摸板 / Index 摇杆按下，`k_EButton_Axis0`），左右手都可；
  - 兜底读 Unity XR `primary2DAxisClick` 与旧版 `JoystickButton8/9`；
  - 边沿触发 + 0.35 秒防抖，避免误触；
  - 配置：`[VR] StickClickSwitchesView = true`。
- **VR 第三人称（实验性）**：`_viewMode != 0` 时不再把头显锁死在第一人称，而是保留头显姿态、把视点沿头显朝向后拉：
  `ThirdPersonDistance / ThirdPersonHeight / ThirdPersonSide` 可在 `[View]` 调整，小键盘 4/6/8/2/+/- 也可实时调。
  第一人称路径完全不变。

### 性能

- 布料碰撞求解缓存每条链的根矩阵与 rest frame，循环内 `TransformPoint` 改为矩阵乘法（结果逐点一致）。
- 原生头发每个刚体的作者角阻尼常量改为构建时预计算，不再每个子步 `log/clamp`。
- `UpdatePoseState` 缓存 `PlayerController`，去掉每帧 `GetComponent`。
- 新增可选 `[Physics] SkipClothFirstPerson`（默认 `false`）：
  第一人称时裙摆/外套通常在画面外，跳过其布料求解可省约 **0.82 ms**；
  代价是第一人称低头看身体时裙摆可能静止，切回第三人称恢复。默认关闭，画面不变。

## 已知限制

- 部分模型仍可能出现穿模、材质或 IK 异常；复杂模型性能、加载停顿和 VR 兼容性仍在改进。
- **VR 第三人称是实验性的**：镜头离开头部，舒适度、比例和遮挡需要真实头显验证；不适应就按 L3 切回第一人称。
- 左摇杆按下依赖 OpenVR 的 `Axis0` 位；个别控制器/SteamVR 绑定可能不同，若无效请反馈手柄型号。
- 真实头显中的具体过场仍需进一步实测。

## 安装

退出游戏并备份旧插件，将包内 `BepInEx` 文件夹合并到游戏目录。不要同时保留多个 `PlayerModelReplacer.dll`。

不包含角色模型、音乐或动作资源。保留已有 `Models` 目录、模型 `.mms.json` 设置及 BepInEx 配置。插件内部版本为 0.1.6。

## 可选模型包

`MMS-0.1.6-optional-models-nikke.zip` 是单独下载的可选内容，**不安装也能正常使用 0.1.6**：

- “胜利女神：妮姬”目录下全部 **6 个模型 / 7 个 PMX**，含各自贴图与 `.mms.json`；
- 解压后把包内 `BepInEx` 合并到游戏根目录即可，与主包同一位置；
- 模型版权归原作者，包内保留各模型的 `Chinese.txt` / `English.txt` / `れどめ.txt`，使用前请阅读；
- 主包 `release-manifest.json` 的 `optionalModelPacks` 字段记录了该包的文件名、大小、SHA256 和模型列表，标记为可选。

## 致谢

特别感谢 **DankDC** 和 **Aquaヅ** 在 VRM 模型与材质支持上的帮助。

---

# MMS 0.1.6 Changelog (since 0.1.5)

Release date: 2026-11-28
Target: Subnautica 1.22 / Unity 2019.4 / Mono / x64 / BepInEx 5

## Main changes since 0.1.5

- **Importing**: improved PMX / VRM importing and compatibility, native high-resolution textures, fixes for unintended transparency, and PMX companion textures, normals, roughness, and material overrides.
- **Materials and lighting**: expanded PBR, normal map, roughness, and SPH/SPA support; overall fill lighting, an authored emission multiplier, and independent per-material emission and scene-light controls.
- **Hair and physics**: reworked generic PMX hair around authored rigid bodies, joints, collisions, and topology; response follows strand length and mass distribution, improving clipping, stretching, jitter, and excessive swinging; long-hair cloth, strand merging, scalp/root pinning, and limb collisions completed.
- **View and IK**: improved eye alignment, first-person hair visibility, and root hiding; fixed several PDA, held-item, and vehicle hand IK issues; removed extra vehicle body hiding.
- **VR**: model eye anchoring, fixed accumulating offsets, and the full cinematic animation path.
- **PDA / UI**: folder-based browsing, model-local settings, controller navigation, physics controls, restored missing settings entries, and bilingual UI.
- **Performance and diagnostics**: faster loading, previews, model application, and physics; added bone, collider, and performance overlays.
- **Compatibility fixes**: unbound authored physics links and physical parent traversal, Springfield hair response, and reduced short-hair swing for root-heavy strands.
- **Exit water and wetness**: new wet-body effects, dripping, ground puddles/stains and local water flows; three quality levels, switchable or disableable from the F2 console.

## Water effects and wet physics (new since 0.1.5)

- **Wet after exiting water**: the body and clothes keep wet decals after surfacing and dry over time and movement; entering water wets them again. Wetness changes reflection, roughness and darkening, and hair/cloth damping follows the moisture level and returns to normal when dry.
- **Local water effects**: body droplets, clinging streams, ground puddles and wet stains, and impact pools. Puddles use a **48×48** depth/wetness grid per patch, at most **32** active patches, decaying over about **180 s** for puddles and **300 s** for stains; simulation and texture uploads are spread across frames.
- **Three quality levels** (F2 → Enable exit-water effects):
  - **Low**: body wetness decals only;
  - **Medium**: decals + puddles under the character;
  - **High**: decals + puddles + realtime droplets, streams and impact pools.
  Config: `[Effects] WaterQuality`; master switch: `[Effects] ExitWaterDrops`.
- **Wet physics**: `[Physics] SurfacePhysics` (default on) splits above/below the waterline. Cloth above water behaves like dry fabric (real downward gravity, air damping, almost no current); submerged parts keep the wet-cloth buoyancy and drag. Bases, lifepods and vehicle interiors are treated as air. Turning it off simulates everything as underwater.
- This is a bounded local approximation (depth grids, a few sheets/parcels, particles), not a global fluid or GPU fluid simulation; it does not change the game's own ocean rendering.

## Added in this 0.1.6 build (2026-11-28)

### VR

- **Left-stick click (L3) cycles the camera view**: first person → shoulder → second person → first person.
  - Primary path reads the native OpenVR controller state (Vive touchpad / Index thumbstick click, `k_EButton_Axis0`), either hand;
  - Falls back to Unity XR `primary2DAxisClick` and legacy `JoystickButton8/9`;
  - Edge-triggered with a 0.35 s debounce;
  - Config: `[VR] StickClickSwitchesView = true`.
- **VR third person (experimental)**: for `_viewMode != 0`, the headset is no longer locked to first person. The head pose is preserved and the eye is pulled back along the gaze using `ThirdPersonDistance / ThirdPersonHeight / ThirdPersonSide`. First person is unchanged.

### Performance

- Cloth collision caches each chain's root matrix and rest frame; `TransformPoint` in the inner loop becomes a matrix multiply (point-for-point identical).
- Native hair precomputes the authored angular damping constant per body instead of `log/clamp` every substep.
- `UpdatePoseState` caches `PlayerController`, removing a per-frame `GetComponent`.
- Optional `[Physics] SkipClothFirstPerson` (default `false`): skips skirt/coat cloth solving in first person where the cloth is normally off-screen, saving about **0.82 ms**. The trade-off is a frozen hem if you look straight down at your body; third person is unaffected. Off by default, so the picture is unchanged.

## Known limitations

- Some models may still show clipping, material, or IK issues; complex-model performance, loading stalls, and VR compatibility remain under improvement.
- **VR third person is experimental**: the camera leaves the head, so comfort, scale, and occlusion need real-headset validation. Press L3 to return to first person.
- L3 detection depends on OpenVR's `Axis0` bit; some controllers or SteamVR bindings differ. Report the controller model if it does not work.
- Individual cinematics still need real-headset testing.

## Installation

Close the game and back up the old plugin, then merge the included `BepInEx` folder into the game directory. Do not keep more than one `PlayerModelReplacer.dll`.

No character models, music, or motion assets are included. Preserve your existing `Models` folder, model `.mms.json` settings, and BepInEx configuration. The internal plugin version is 0.1.6.

## Optional model pack

`MMS-0.1.6-optional-models-nikke.zip` is a separate optional download; **0.1.6 works without it**:

- all **6 model folders / 7 PMX files** under “Goddess of Victory: Nikke”, with their textures and `.mms.json`;
- merge the included `BepInEx` folder into the game root, next to the main package;
- the models belong to their original authors; their `Chinese.txt` / `English.txt` / `れどめ.txt` readmes are kept in each folder — read them before use;
- the main package's `release-manifest.json` lists it under `optionalModelPacks` with its filename, size, SHA256 and model list, marked optional.

## Acknowledgements

Special thanks to **DankDC** and **Aquaヅ** for their help with VRM model and material support.
