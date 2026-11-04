# MMS 安卓端移植说明

本文记录把 PC 版 MMS（`PlayerModelReplacer.dll`，BepInEx 5 / Mono）移植到
《美丽水世界》官方安卓版（Unity 6 / IL2CPP）的过程、改动、产物与已知风险。

## 1. 目标版本

| 项目 | 值 |
| --- | --- |
| 安装包 | `com.unknownworlds.subnautica.apk`，版本 V1.22.83811 |
| 引擎 | Unity 6000.0.78f1（Unity 6），IL2CPP，arm64-v8a |
| 元数据 | global-metadata.dat v31 |
| 运行环境 | FusionCore（BepInEx 6 IL2CPP 分支，.NET 10），启动器注入，不改 APK |

外层 APK 是分卷安装包，实际内容在 `assets/` 下的 `base.apk`、`split_config.arm64_v8a.apk`、
`split_UnityDataAssetPack.apk`、`split_UnityStreamingAssetsPack.apk`（约 2.1 GB）里。

## 2. 结论

- 游戏侧的类型/方法/字段与 PC 版一致：`Player`、`ArmsController`、`GroundMotor`、
  `UnderwaterMotor`、`uGUI_PDA`、`PDATab`、`SpriteManager`、`BreathingSound` 等
  本模组打了 Harmony 补丁的方法在安卓包里都还在。
- `player_view` 层级与 PC 相同（`body/player_view/export_skeleton/head_rig/...`），
  骨骼映射、T-pose 重定向、发型/裙摆物理等逻辑可以原样复用。
- `MarmosetUBER` 贴图着色器在安卓包内存在，游戏原版潜水服材质路径可用。
- 主要移植工作是 IL2CPP 互操作层的 API 适配，不是玩法逻辑重写。

## 3. 工具链

1. `apktool`/unzip 拆包 → `libil2cpp.so` + `global-metadata.dat`
2. Il2CppDumper v6.7.46 → `dump.cs`、DummyDll、script.json
3. Il2CppInterop CLI 1.5.3 → 114 个互操作程序集（`Android/work/il2cpp/interop`）
   —— 与本机 FusionCore 自带的 Il2CppInterop 运行时 1.5.2 同代
4. FusionCore 的 BepInEx 6 作为加载器（`Android/tools/fusioncore`）
5. `dotnet build` 用 `Android/port/MmsAndroid.csproj` 直接编译现有源码

UnityPy 只用于离线核对资源与层级（着色器名字等），不参与运行。

## 4. 代码改动

统一定义 `ANDROID_PORT`，PC 构建不受影响；所有改动都是条件编译或兼容层。

### 4.1 新增兼容文件（`src/PlayerModelReplacer/`）

| 文件 | 作用 |
| --- | --- |
| `MathCompat.cs` | `MmsMath`：`PI`/`Deg2Rad`/`Rad2Deg` 常量与 `MoveTowardsAngle`（Unity 把这些做成编译期常量或裁剪掉，互操作程序集里没有） |
| `DelegateCompat.cs` | `MmsDelegates`：`Action` → `UnityAction`/`UnityAction<T>`/`Camera.CameraCallback` 的转换（IL2CPP 里这些委托是类而不是委托类型） |
| `ObjectCompat.cs` | `MmsObjects.NewRectObject`：`new GameObject(name, typeof(RectTransform))` 的互操作版本 |
| `AndroidInput.cs` | 触屏与指针读取：安卓包只启用 Input System 包、关掉了旧版 `UnityEngine.Input`，`Input.touchCount` 恒为 0、鼠标接口抛异常，统一改走 `Touchscreen.current` / `Pointer.current` |
| `AndroidTouchInput.cs` | 三指手势：按住 0.8 秒循环切换视角（手机没有 F5）。轻点不做事，两指不绑定任何功能——手机版本身就是双指游玩 |
| `AndroidPauseMenu.cs` | 控制台入口：补丁 `IngameMenu.Awake`，复制暂停菜单的存档按钮做一行“MMS 控制台”，点击先关暂停界面再开控制台 |
| `AndroidLateHook.cs` | 末帧重定向的驱动点：URP 下 `Camera.onPreCull` 不会触发，改为补丁 `RenderPipelineManager.DoRenderLoop_Internal` 的前缀 |

### 4.2 互操作适配点

- **BoneWeight**：手机元数据里只有只读属性，没有 setter；改用互操作结构体里
  可写的 `m_BoneIndex0..3` / `m_Weight0..3` 字段（权重、骨骼索引布局与托管版一致）。
- **GUILayout / IMGUI**：移动端裁掉了 `GUILayout.Window`、`HorizontalScope`、
  `FlexibleSpace`、`GUI.depth`、`GUIStyle.wordWrap` 的 setter、
  `GUI.Button(Rect, string, GUIStyle)` 以及带 `GUIStyle` 的 `Button`/`Toggle` 重载。
  控制台因此：
  - 用 `GUI.Box + BeginArea` 自绘窗口，标题栏拖动由手写鼠标事件实现；
  - 用 `GUILayout.DoButton/DoToggle(GUIContent, style, ...)`；
  - `BeginHorizontal/EndHorizontal` 取代 `HorizontalScope`。
- **uGUI 事件**：`Button.onClick`、`Toggle/Slider.onValueChanged` 等改用
  `MmsDelegates.Act(...)` 传委托。
- **PDA 标签页**：`uGUI_PDA` 的 `regularTabs`/`tabs`/`currentTabs`/`toolbarTooltips`
  在互操作程序集里是属性，直接访问原生列表，不再用 `AccessTools`（IL2CPP 下
  反射不到原生字段）。`SetTabs` 补丁参数改成原生 `List<PDATab>`，按指针比较身份。
- **反射字段**：`ArmsController.animator`、`FPSInputModule.lastGroup` 改为互操作
  属性访问（`_lastGroup_k__BackingField`）。
- **Renderer**：`localBounds`/`receiveShadows` 只有 setter，安卓分支跳过（预览用的
  蒙皮网格已 `updateWhenOffscreen = true`，不影响剔除）。
- **执行顺序**：`DefaultExecutionOrder` 是原生特性，托管组件带不上。末帧重定向改为
  由 `RenderPipelineManager.DoRenderLoop_Internal` 的前缀驱动（每帧一次，在本帧所有
  LateUpdate / FinalIK 之后、渲染之前）。注意不能再用 `Camera.onPreCull`：安卓包用的是
  URP（`GraphicsSettings.m_CustomRenderPipeline` 非空），SRP 下这些旧式相机回调不触发，
  之前因此重定向、剔除、物理全部静默不跑；
  PDA 预览与“上一帧手持物复位”组件保持默认顺序。
- **字体**：安卓不再按名字取字体。`Font.CreateDynamicFontFromOSFont` 对设备上没有的
  字族不报错（返回的字体名就是第一个请求名），所以改为枚举 `Font.GetOSInstalledFontNames()`、
  按 CJK 相关名字打分、最多试 10 个字族，用 `HasCharacter` 在本模组全部中文标签上点数，
  取第一个 0 缺字的（`CreateBestUiFont`）。启动日志会打印
  `UI font: 246 installed, 230 CJK candidate(s) [Noto Sans CJK HK: 0 missing].` 这样的结论行。
  这套系统字体只服务于 PDA 模型页；**控制台改用 TextMeshPro**（见 §7.6）：安卓包是
  TMP-only，游戏自己的界面全部走 TMP，控制台用同一套字体资产渲染。
- **UI 接口**：`IBeginDragHandler` 等在互操作里是类，托管组件无法实现，PDA 预览的
  拖动暂时停用（预览仍以默认角度显示）。

### 4.3 加载入口

BepInEx 6 没有 `BaseUnityPlugin`。新增：

- `port/Shim.cs`：提供 BepInEx 5 风格的 `BaseUnityPlugin`（MonoBehaviour + Logger/Config/Info）
- `port/Loader.cs`：`BasePlugin`，启动时 `AddComponent<MikuPlayerReplacerPlugin>()`

## 5. 产物与安装

产物：`Android/dist/MMS-Android-<版本>.zip`（当前 0.1.3）

```
BepInEx/plugins/PlayerModelReplacer/
    PlayerModelReplacer.dll
    MMS_logo.png
    MMS_pda_icon.png
    native/arm64-v8a/libx.so
    native/arm64-v8a/libc++_shared.so
    Models/README.txt
```

`native/` 不能省：游戏和 FusionCore 都不加载 `libc++_shared.so`，`Loader.cs`
在启动时自己 `dlopen`（`libx.so` 是改了 SONAME 的同一份，见 §4.3 说明）。

安装（手机端 FusionCore 启动器）：

1. 用 FusionCore 启动一次游戏，让它给这个游戏生成 BepInEx 目录。位置随 FusionCore
   版本不同，实测过两种：`/storage/emulated/0/FusionCore/com.unknownworlds.subnautica/BepInEx/`
   和 `/storage/emulated/0/BepInEx_Launcher/com.unknownworlds.subnautica/BepInEx/`，
   以实际生成的为准。
2. 把压缩包里 `BepInEx` 文件夹合并进去（即插件落在
   `.../BepInEx/plugins/PlayerModelReplacer/`）。
3. 把 MMD 模型按 `Models/<模型名>/model.pmx` 放进
   `.../BepInEx/plugins/PlayerModelReplacer/Models/`（模组不附带模型）。
4. 通过 FusionCore 启动。日志在 `.../BepInEx/LogOutput.log`。

游戏内：PDA 标签行最后的 MMS 图标 → 模型页；**暂停菜单里的“MMS 控制台”一行 → 控制台**；
三指按住 0.8 秒（或模型页的“视角”按钮）→ 第一人称 / 肩后 / 正面第三人称循环切换。
三指轻点什么也不做——第三根手指误碰屏幕不该换视角。两指及以下不绑定功能：手机版靠双指
游玩（移动摇杆 + 视角区），原先的两指长按会被正常操作误触发。

## 6. 构建

```bash
cd Android/port
dotnet build -c Release
```

依赖（本机已就位）：

- `Android/work/il2cpp/interop/*.dll`（Il2CppInterop 生成）
- `Android/tools/fusioncore/bepinex/core/*.dll`（BepInEx 6 IL2CPP）

## 7. 真机验证情况

已在 HONOR 30 Lite（Android 10 / arm64）上跑通：

1. **Harmony 补丁**：启动日志 `Harmony patches applied (Player.LateUpdate=True, PDA
   tab=True, second-person movement=True, late pass=True).`；`StartScreen.Start` 用
   data hook 挂上，首次启动的使用须知能弹出、能点。
2. **模型加载**：`Imported .../YYB Miku.pmx: PMX 463 bones / 49062 verts`、
   `Miku player model attached`、`PDA model page installed.` 均出现。
3. **末帧通道**：`Late pass now driven by render loop (frame 1, thread 1).`，
   重定向、剔除、头发/裙摆物理、双臂 IK 每帧都在跑（`Cloth resets in last interval: 0`）。
4. **触屏输入**：`Input System` 的 `Touchscreen.current` 可见（注入点按能读到 1 指），
   旧版 `Input.touchCount` 恒为 0 —— 所以手势必须走 `AndroidInput`。
5. **使用须知**：点按坐标与 `RectTransformUtility` 命中一致（`Notice click at
   1200,480`），勾选与“我同意”都会写回配置。
6. **控制台**：APK 只启用 Input System，IMGUI 收不到事件，且按 1080p 像素写死的尺寸在
   手机屏上太小。控制台改为 uGUI（`AndroidConsole.cs`）：`CanvasScaler` 以 1920x1080 为
   参考分辨率、match 0.5，命中测试走 `AndroidInput` 的指针；PC 端不编译该文件。
   真机日志 `Console shown: screen 2400x1080, scale 1.12, panel 1207x872 px.` 可核对尺寸。

   真机反馈“控制台没有字”，这一轮把渲染链量到底（只用日志）：字体图集不是空的
   （2048×2048 `Alpha8`，`GetCharacterInfo('控')` 的 UV 换算成像素后 32×32 里有 457 个
   非零 alpha、最大 1.000），每个 label 的 `characterCountVisible` 等于文本长度、
   `alpha 1.00`、`cull False`、批次材质 `UI/Default`。字形、图集、布局、材质全对，
   却没有像素——所以控制台文字**改用 TextMeshPro**：安卓包是 TMP-only，
   `Resources.FindObjectsOfTypeAll<Font>()` 里只有模组自己用系统字体建的那一个，
   游戏自己的界面全部是 TMP。现在按覆盖率从已加载的 `TMP_FontAsset` 里挑字体
   （默认资产 `Aller_Rg SDF` 带着游戏的本地化 fallback 链，缺字同为最少时优先它），
   每次打开时补发字体并 `ForceMeshUpdate`（TMP Settings 在 Awake 阶段还没加载完）。
   实测：`Console text: 13 label(s), 103 char(s), 0 missing glyph(s), font Aller_Rg SDF.`、
   `Console font assigned to 13 label(s).`，21 字标题实际生成 21 个字符，
   材质 `TextMeshPro/Distance Field`。另外把控制台 Canvas 根节点从普通 `GameObject`
   改成 `RectTransform`（普通 Transform 上挂 Canvas 时子控件没有可用的 rect）。
   入口：**暂停菜单**里新增一行“MMS 控制台”（`AndroidPauseMenu.cs` 补丁 `IngameMenu.Awake`，
   复制游戏的存档按钮当新行，字体/配色/行高都跟游戏一致；点击先关暂停界面再开控制台）。
   PDA 模型页的“打开 MMS 控制台”按钮仍然保留。三指手势只负责切视角（见 §5）。
7. **性能**（HONOR 30 Lite，同一存档连续 3 分钟，`PerformanceLog=true`）：
   fps 5-7 → 15.4-16.0，frame 125-193 → 63 ms，early/late 两份数据完全一致。
   “越玩越卡”是 `_gameBodyRenderers` 只 `AddRange` 不 `Clear` 造成的列表泄漏（两个 pass
   每帧遍历，2.5 分钟涨到 19-28 ms），不是物理或重定向；细节与分段耗时见
   `Android/archive/MMS-Android-2026-10-30-v2/NOTES.md`。
   复现方式：`Android/port/run_perf.sh`（force-stop → 选择器 → Play → 读档 → 等
   `Miku player model attached` → 45 s 后取 early、150 s 后取 late 两份 `PERF` 数据），
   需要先在配置里把 `[Debug] PerformanceLog` 打开。

尚未在真机上确认：
- 控制台的字是否真的显示出来。这次只验证到“TMP 用游戏自己的字体资产生成了字符、
  材质是 `TextMeshPro/Distance Field`”，像素本身没法用日志证明。
- 暂停菜单里新增的“MMS 控制台”一行的位置与点击（日志已确认它挂在
  `IngameMenu_MobileVariant(Clone)/Main/MenuRoot/ButtonLayout` 下、复制的存档按钮带 TMP 标题）。
- 三指按住 0.8 秒切视角（adb 只能注入单点，多指的时长判定没法在命令行复现）。
- PDA 模型页里的“打开 MMS 控制台”按钮（页面在启动时构建无异常，但点击需要先翻到那一页）。
- 第三人称视角、手持工具与 PDA 长时间使用的发热与稳定性（性能数据来自第一人称游泳）。

## 8. 后续可做

- 用 `ClassInjector` 注册带 UI 接口映射的拖动组件，恢复 PDA 预览拖动。
- IMGUI 控制台在 Input System 后端下的触摸交互验证（uGUI 已确认可用）。
- 真机日志回归后，把 `AdaptiveItemRestoreHost` 的执行顺序也用补丁方式固定。
