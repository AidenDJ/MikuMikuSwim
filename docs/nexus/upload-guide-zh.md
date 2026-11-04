# MMS 上传 Nexus Mods 操作手册（0.1.3）

本文分三部分：**已打好的发布包**、**上传步骤**、**Nexus 规定与本次发布的风险点**。
Nexus 的页面字段和审核口径会调整，上传时以站内当前提示为准。

---

## 1. 发布包

已生成：

| 文件 | 大小 | 用途 |
| --- | --- | --- |
| `dist/MMS-0.1.3.zip` | 约 1.39 MB | **上传到 Nexus 的文件** |
| `dist/MikuPlayerReplacer.zip` | 约 1.39 MB | 同一内容，项目内部沿用名 |

包内结构：

```
BepInEx/plugins/PlayerModelReplacer/
    PlayerModelReplacer.dll      版本 0.1.3
    MMS_logo.png
    MMS_pda_icon.png
    Models/README.txt
README.md                        中文使用说明（安装、操作、配置）
README_EN.md                     英文使用说明
LICENSE                          MIT
```

包内**没有**：PMX 模型、模型贴图、语音/音频文件、BepInEx 二进制、游戏原文件、
`docs/` 技术文档。技术文档只保留在项目本地，不随包发布。
DLL 已重新编译，版本字符串为 `0.1.3`；相对 0.1.2 修复了三处模型变形（YYB 水手服领子、めんぼう水着大臂、TdaArlvit 腹部），并把贴图 alpha 分成掩码/实心/软叠加/兜底四类、由插件直接解码 DDS（DXT1/3/5）。44 个已装模型转换检查通过。

页面文案已准备好：

- 英文：`docs/nexus/nexus-description-en.md`
- 中文：`docs/nexus/nexus-description-zh.md`
- 英文更新记录：`docs/nexus/changelog-en.md`

---

## 2. 上传步骤

### 2.1 上传前准备

- Nexus 账号已登录、邮箱已验证（建议开 2FA）。
- 一张 **1400×400** 的页头图（可用 `MMS_logo.png` 重新排版，不要用官方初音宣传图）。
- 至少 **5 张 16:9 / 1920×1080** 的游戏截图；只用自己截的图，截图里的模型作者要写进
  Credits。不要带水印、聊天框、他人 ID。
- 确认 `MMS_logo.png`、`MMS_pda_icon.png` 是自己制作或有权使用；不是的话先换掉。
- 确认上传的是 `dist/MMS-0.1.3.zip`，不要误传 `Models` 文件夹；语音插件和音频素材已从项目中删除。

### 2.2 创建 mod 页面

1. 登录后进入 **Subnautica** 游戏页 → **Mods** → **Upload a mod**（也可从用户菜单进入）。
2. 选择游戏 **Subnautica**。
3. 填写基本信息：

   | 字段 | 建议值 |
   | --- | --- |
   | Mod name | `MMS - MikuMikuSwim Player Model Replacer` |
   | Summary | 一句话：把主角换成 MMD/PMX 模型，重定向 55 根原版骨骼；不含模型 |
   | Category | **Models and Textures**（没有该分类时选 **Miscellaneous**） |
   | Version | `0.1.3` |
   | Language | English（页面英文；游戏内界面为简体中文，需在描述里说明） |

4. **Description**：优先粘贴英文版；也可在英文后附中文版。Nexus 编辑器以所见即所得
   为主，如果 Markdown 没被正确渲染，用编辑器工具栏重新排标题和列表即可。
5. **Images**：上传页头图和 5 张以上截图。第一张建议是“模型在游戏里游泳/站立”的
   全景，能一眼看出替换效果。
6. **Permissions / Credits**：
   - 代码是 MIT：允许使用、修改、再分发代码，要求保留版权声明；页面注明
     `Source: https://github.com/AidenDJ/MikuMikuSwim`。
   - 写明“**本模组不包含模型；模型版权归模型作者，不得随本模组再分发**”。
   - Credits 里写 BepInEx、Harmony、PMX 2.1 参考文档，以及截图中模型的作者。
   - 不要选择“允许任意转载整个 mod”之类与 MIT 不冲突但容易引起误解的选项；
     建议保留“转载/搬运需询问”。
7. **Requirements**：添加 **Tobey's BepInEx Pack for Subnautica**
   （`https://www.nexusmods.com/subnautica/mods/1108`）。不要上传 BepInEx 本体。
8. **Adult content**：全部选“无”（本模组无裸露/血腥内容）。如页面询问 AI 生成内容，
   选择“否”。

### 2.3 上传文件

1. 在 **Files** 标签点 **Upload file**。
2. 选择 `dist/MMS-0.1.3.zip`。
3. 填写：
   - File name：`MMS - MikuMikuSwim 0.1.3`
   - File version：`0.1.3`
   - Category：**Main Files**
   - 勾选 **This is the latest version**
   - Description：`BepInEx 5 plugin. No models included. See README.md / README_EN.md inside.`
4. 保存并发布。新文件可能进入审核/扫描队列，期间页面上可能暂时不可见。

### 2.4 发布后

- 在 **Changelog** 里贴 `docs/nexus/changelog-en.md` 的 0.1.3 条目。
- 评论区置顶一条：**如何放模型、模型许可是用户自己的责任、不要在这里求模型下载**。
- 更新版本时：上传新 zip → 设新版本为 latest → 旧文件标为 Old files → 更新 Changelog。
- 收到版权/权限举报时，先隐藏文件并保留沟通记录；Nexus 的权限声明是审核依据。

---

## 3. Nexus 规定（与本模组相关的部分）

以下为 Nexus 官方文件提交准则、最佳实践和审核政策的要点，上传前逐条对照：

### 3.1 版权与权限

- **不能使用没有授权的版权内容**，包括其他游戏、DLC、音乐、其他模组的素材。
- **不能提供指向侵权文件的外部链接**（例如把模型/语音放在网盘再在页面里引流）。
- 使用他人作品必须获得许可；作者没有写明许可时，默认需要先询问。
- 作者写明的权限声明具有约束力；获得许可后要保留沟通记录（论坛私信最好）。
- 不能未经许可转载他人模组，也不能把多个模组打包发布。
- 文件被判定侵权时会被删除，账号可能收到警告或封禁。

### 3.2 页面与文件

- 名称、摘要、描述、分类、标签必须准确，不能夸大或误导（例如未经测量的“提升 FPS”）。
- 必须写清安装方法、依赖和版本要求；依赖用 Requirements 关联，不要私自打包。
- 文件必须托管在 Nexus，不能强制用户去外部站点下载，不能有付费墙/广告跳转。
- 不能包含恶意代码、混淆代码或无法说明用途的可执行文件。
- 图片必须是自己制作或有权使用；截图里的第三方素材要署名。
- 成人内容必须勾选相应标记；违法内容禁止上传。
- 如使用生成式 AI 制作素材，需要按站点要求披露（本模组不涉及）。

### 3.3 本模组的特殊风险点

1. **绝对不要上传模型**：`Models\` 里的 PMX/贴图来自不同作者，很多只允许个人使用，
   不允许再分发。发布包里已经排除。页面上也不要提供模型下载链接或网盘。
2. **语音插件和音频素材已从项目中删除**：独立语音插件、Fallout/冰点之下音频、
   语音工具和 `audio/` 目录都不再保留。不要重新加入、重新下载或在页面/截图/更新记录里
   提及这些内容；它们的素材授权不适合随模组发布。
3. **不要打包 BepInEx**：BepInEx 是第三方项目，正确做法是列为依赖；避免版本冲突。
4. **不要打包游戏原文件**：`Assembly-CSharp.dll`、Unity 引擎 DLL 等一律不进包。
5. **角色 IP**：模组名含 “Miku”，页头和描述里加一句“与 Crypton Future Media 无关，
   初音未来等名称归其权利人所有”。不要使用官方插画/Logo 做页头。
6. **截图里的模型**：确认模型作者的条款允许公开截图；在 Credits 里逐一署名。
   如果条款不允许，换一个允许的模型截图。YYB 系改造模型通常要求同时标注原作者和
   改造者（例如借物表写 `三目YYB/希儿法定配偶`），并遵守其非商业条款。
7. **中文界面**：在描述里明确“游戏内界面为简体中文”，避免英文用户误以为装错。
8. **版本一致性**：页面版本、文件名、DLL 内 `PluginVersion`、README 都应为 `0.1.3`。
   发布包不包含 `docs/`；内部文档只留在项目目录，不上传。README 只保留使用说明，
   不写开发记录、版本历史或实现细节。

### 3.4 官方依据

- File Submission Guidelines：<https://help.nexusmods.com/article/28-file-submission-guidelines>
- Best Practices for Mod Authors：<https://help.nexusmods.com/article/136-best-practices-for-mod-authors>
- Moderation Policy：<https://help.nexusmods.com/article/27-moderation-policy>
- Terms of Service：<https://help.nexusmods.com/article/18-terms-of-service>
- Creating a mod page（页头 1400×400、画廊 1920×1080）：<https://wiki.nexusmods.com/index.php/Creating_a_mod_page>
- Tobey's BepInEx Pack for Subnautica：<https://www.nexusmods.com/subnautica/mods/1108>

> Nexus 没有公开的上传 API，最后一步必须在网页上手动完成。页面字段名称可能随站点
> 改版变化，按当前界面选择含义相同的项即可。
