# MMS 0.1.4

## 中文

- 增加 The Prototype / SuitLib 兼容保护，避免对方初始化和装备回调异常打断读档装备恢复、后续穿戴或持物。
- 保护仅在检测到相关模组时启用，可通过 ForeignModGuards 关闭。
- PDA 标签改为动态分配，避免与其他模组占用相同标签值，修复 MMS 图标冲突。
- 启动时提示包含非 ASCII 字符的游戏路径可能导致 HarmonyX 补丁失败。
- 已知边界：SuitLib 套装自身的外观不会自动套到替换模型上。

## English

- Added The Prototype / SuitLib guards so exceptions in their initialization or equipment callbacks do not interrupt equipment restoration, later equipping or held-item use.
- Guards activate only when the relevant mods are detected and can be disabled through ForeignModGuards.
- Dynamically allocated the PDA tab value to avoid collisions with other mods and restore the MMS icon.
- Added a startup warning for non-ASCII game paths that can cause HarmonyX patch compilation failures.
- Known limitation: SuitLib suit visuals are not automatically transferred to replacement models.

## 记录来源 / Evidence

- [历史源码提交](https://github.com/AidenDJ/MikuMikuSwim/commit/c1bc071)、源码差异及原安装包 README。

以上为历史改动整理，不代表本次重新验证了所有旧版。 / Reconstructed historical notes; this is not a fresh full regression of every archived version.
