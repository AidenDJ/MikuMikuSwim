# MMS 0.1.3

## 中文

- 修复 YYB 小海军初音领子异常甩动：利用 PMX 动态刚体位置校正偏离布料的骨骼挂点，并按关节关系修正父链。
- 补充肩、上臂等“塗”辅助骨映射，修复部分水着模型抬臂时皮肤折叠。
- 无腰骨的模型可将下半身映射到原版髋骨，改善前游时腹部撕裂。
- 增加 DDS DXT1/DXT3/DXT5 解码；区分裁剪、实心与软透明叠层，改善发影等贴图透明。
- 历史记录中 44 个 PMX 模型通过离线转换检查；最终外观仍需实机确认。

## English

- Fixed unstable sailor-collar motion on a YYB Miku model by aligning displaced secondary bones with PMX dynamic rigid bodies and repairing their joint-based parent links.
- Added shoulder/upper-arm helper-bone mapping to fix folded arm skin on affected swimsuit models.
- Mapped the lower-body bone to the game hips when no waist bone exists, reducing abdominal tearing during forward swimming.
- Added DDS DXT1/DXT3/DXT5 decoding and separated cutout, solid and soft-overlay alpha handling, including hair-shadow layers.
- The historical validation record reports 44 PMX models passing offline conversion checks; final appearance still required in-game testing.

## 记录来源 / Evidence

- [历史兼容记录](https://github.com/AidenDJ/MikuMikuSwim/blob/main/docs/compatibility-0.1.3.md)及原安装包 README。

以上为历史改动整理，不代表本次重新验证了所有旧版。 / Reconstructed historical notes; this is not a fresh full regression of every archived version.
