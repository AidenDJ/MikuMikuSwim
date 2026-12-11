<div align="center">

# MikuMikuSwim

**带上喜欢的角色，潜入 4546B。**

深海迷航主角模型替换模组 · PMX / VRM · 当前正式版 **0.1.6-hotfix**

[下载最新版](https://github.com/AidenDJ/MikuMikuSwim/releases/latest) · [更新日志](docs/changelog-0.1.6-hotfix.md) · [反馈问题](https://github.com/AidenDJ/MikuMikuSwim/issues) · [English](README_EN.md)

</div>

![MMS 游戏内角色展示](docs/images/gameplay-showcase.png)

<p align="center"><sub>游戏内实机画面 · 示例模型需自行安装</sub></p>

## 让角色融入深海

- **完整角色与动作**：行走、游泳、持物和手指动作跟随游戏，支持工具握持与手臂 IK。
- **VR 支持**：可在 VR 模式下使用角色模型与模组视角。
- **自由切换视角**：第一人称、越肩第三人称与正面视角，兼顾探索和欣赏角色。
- **头发与衣物物理**：适配陆地与水下运动，支持头发、裙摆和挂件。
- **材质与个性化**：PBR、SPA / SPH、整体补光及分部位发光，可在游戏内调整。
- **PDA 模型管理**：按文件夹分类、预览与应用 PMX / VRM 模型，保存各模型设置。

## 三步开始

**适用环境**：PC 版 Subnautica / Steam 1.22（Unity 2019.4、Mono x64）与 BepInEx 5.4.x。

1. 安装 [BepInEx 5（Subnautica 整合包）](https://www.nexusmods.com/subnautica/mods/1108)，启动一次游戏后退出。
2. 从 [Releases](https://github.com/AidenDJ/MikuMikuSwim/releases/latest) 下载发布包，将其中的 `BepInEx` 文件夹合并到游戏根目录。更新时保留自己的模型与配置，避免重复安装插件 DLL。
3. 将模型及配套贴图放入下方目录，进游戏打开 **PDA → MMS**，选择模型预览，再点击 **应用模型**。

```text
Subnautica/BepInEx/plugins/PlayerModelReplacer/Models/
├─ 游戏或角色分类/
│  └─ 模型文件夹/       ← model.pmx 与原有贴图目录
└─ 其他分类/
   └─ character.vrm
```

模型可以按实际子文件夹分层整理；PMX 贴图的相对路径需保持完整。

| 默认按键 | 功能 |
| :--- | :--- |
| **V** | 打开 PDA 模型页 |
| **F5** | 循环切换三种视角 |
| **F2** | 打开 MMS 控制台与调试设置 |

<details>
<summary><b>常见问题与使用提示</b></summary>

- **模型从哪里来？** 可在 [DeviantArt](https://www.deviantart.com/)、[Bilibili](https://www.bilibili.com/) 和 [BowlRoll](https://bowlroll.net/) 查找作者发布的 PMX / VRM 模型。请遵守各模型的使用许可与传播规则；模组不附带模型。
- **模型不显示或贴图缺失？** 检查 BepInEx 是否加载、是否存在重复 DLL，以及模型的配套文件是否完整。反馈时附上游戏版本、模型格式和 `BepInEx/LogOutput.log`。
- **帧率下降或局部穿模？** 复杂头发、布料和高面数模型的成本更高，可降低物理相关设置。不同模型的骨骼和权重会影响表现。
- **安卓支持？** 安卓移植为独立开发内容，此 PC 发布包不适用于安卓。
- **如何卸载？** 备份模型与设置后，删除 `BepInEx/plugins/PlayerModelReplacer/`。

</details>

<details>
<summary><b>版本、构建与详细文档</b></summary>

- [全部版本与下载](https://github.com/AidenDJ/MikuMikuSwim/releases)
- [0.1.6-hotfix 更新日志](docs/changelog-0.1.6-hotfix.md)
- [源码对应关系与构建说明](docs/source-0.1.6-hotfix.md)
- [性能与构建备注](docs/performance.md)
- [旧版详细说明与开发记录（归档，含旧参数）](docs/readme-legacy.md)

</details>

---

代码采用 [MIT 许可](LICENSE)。模型、角色及贴图的权利归原作者所有；本项目不包含模型或游戏原文件，与 Crypton Future Media 无关联。

感谢 [BepInEx](https://github.com/BepInEx/BepInEx)、Harmony，以及 **DankDC** 和 **Aquaヅ** 对 VRM 与材质支持的帮助。
