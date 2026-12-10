# MMS 0.1.5

## 中文

- 增加 VRM 0.x 导入：解析 GLB/glTF、Humanoid 骨骼、蒙皮网格和内嵌贴图，并转换模型单位。
- 加入 VRM 朝向与左右骨骼映射选项，避免重定向覆盖导入方向后关节映射错位。
- VRM 材质跳过 MToon 轮廓通道，头发使用双面绘制，减少发片暗块和背面不可见。
- 原生头发骨骼链优先于网格推断长发，避免两套处理同时拉扯同一批马尾顶点。
- PDA 模型名称左对齐，行高随文本调整，改善长文件夹名截断；补充导入骨架和列表诊断。
- 此版本使用早期 VRM 转换流程，不等同于后续版本的原生 UniVRM 导入。

## English

- Added VRM 0.x importing: GLB/glTF parsing, humanoid bones, skinned meshes, embedded textures and unit conversion.
- Added VRM orientation and left/right bone-mapping options to keep imported joints aligned during retargeting.
- Skipped the MToon outline pass and rendered VRM hair double-sided to reduce dark hair patches and missing backfaces.
- Prioritized explicit hair bone chains over mesh-derived long-hair plans so two solvers no longer fight over the same ponytail vertices.
- Left-aligned PDA model names, adapted row heights to text and added imported-rig/list diagnostics.
- This was the early VRM conversion pipeline, not the native UniVRM importer introduced later.

## 记录来源 / Evidence

- [历史源码提交](https://github.com/AidenDJ/MikuMikuSwim/commit/ae1ec76)、源码差异及原安装包 README。

以上为历史改动整理，不代表本次重新验证了所有旧版。 / Reconstructed historical notes; this is not a fresh full regression of every archived version.
