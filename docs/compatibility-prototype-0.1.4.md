# 0.1.4 与 The Prototype / SuitLib 的兼容

## 现象

同时装 MMS 与 The Prototype（Nexus 2461，依赖 SuitLib / Sub Library / Nautilus）时：

- 读档后身上穿着的装备消失，之后也放不进装备槽；
- 手上拿不住东西，工具像没被装备一样；
- MMS 的换模本身完全正常，模型照样好看；
- 只装 MMS（加它自己的依赖）时一切正常。

另外，"游戏认为 ECC Library 是 1.24（实际 1.25）"与 MMS 无关：MMS 不引用、不加载、不修改任何
其它插件，也无法改变别的插件自报的版本号。那只能是 `BepInEx\plugins` 里真的有一份旧
`ECCLibrary.dll`（多半是随某个内容 mod 的包带进来的），被检测器读到或被 BepInEx 先加载。

## 根因

### 1. 装备恢复是一条会被打断的事件链

读档时 `Inventory.OnProtoDeserializeAsync` 逐件恢复：

```
StorageHelper.RestoreEquipmentAsync
  -> Equipment.AddItem
       -> SendEquipmentEvent
       -> NotifyEquip -> onEquip
```

`NotifyEquip` 在 `AddItem` 的最后一步，**在同一个调用栈里**执行所有订阅者。任何一个订阅者抛
异常，异常就会穿过 `AddItem` 冒到恢复协程里，协程当场结束，后面的装备再也不会恢复；之后往装备
槽放东西走的是同一条链，同样失败。这就是"读档丢装备 + 装不上"的同一个死法。

MMS 不在这条链上：它整个代码里没有对 `Equipment` 的引用，只读
`Inventory.main.quickSlots.heldItem` 来判断手上有没有东西。

### 2. SuitLib 的 `Player.Start` prefix 会整段吃掉 `Player.Start`

`SuitLib/Patches/Player_Patches.cs` 的 `Start()` 是 `Player.Start` 的 **prefix**，里面

```csharp
Transform geo = Player.main.transform.Find("body/player_view/male_geo");
Transform diveSuit = geo.Find("diveSuit");
```

没有任何判空，而女性角色只有 `female_geo`。Harmony 的规则是 prefix 抛异常就跳过原方法，于是
`Player.Start` 整个不执行——包括它自己那句
`Inventory.main.equipment.onEquip += EquipmentChanged;`。套装模型从此不再随装备变化。

### 3. Prototype 的手套/套装回调在自身初始化之前就被调用

`PrototypeSubMod/Patches/Inventory_Patches.cs` 在 `Inventory.Awake` 的 postfix 里挂了
`PropulsionGlovesManager`，并把 `equipment.onEquip/onUnequip`、`quickSlots.onSelect` 全部接到
`UpdateToolActive()`；而它的 `suitManager` 字段是在自己的 `Start` 协程里才赋值的。读档恢复装备
正好落在这个窗口里，`else` 分支里 `suitManager.DeregisterEmissionController(this)` 直接空引用。

同一条装备事件上还有 `PrecursorSuitManager.OnEquippedSuitChanged`（写 `stillsuit_01_body_geo` 的
发光材质）和 `SuitLib` 的 `EquipmentChanged_Patch`（改套装模型的贴图与激活状态），两者都可能抛。

### 4. PDA 页签值是硬编码的

MMS 原来写死 `(PDATab)8` 和图标名 `"Tab8"`，而 Prototype 也会往 `uGUI_PDA.tabs` 里加一个
transmission 页签。两边撞在同一个枚举值上时，`tabs[Tab] = tab` 会把对方的页面覆盖掉，而 MMS 原来
在"值已被占用"时 `return true`（当作安装成功），结果就是点自己的标签打开别人的页面。

### 5. 附带发现：非 ASCII 路径会让所有 Harmony 补丁失效

在 `G:\美丽水世界模型替换\Subnautica` 这份拷贝里，MMS 的 12 个补丁**全部**失败：

```
[HarmonyException: IL Compile Error (unknown location)]
System.ExecutionEngineException: String conversion error: Illegal byte sequence encounted in the input.
```

把同一个目录用 ASCII 名的 junction（`G:\mmsTest`）指向后再启动，全部补丁正常。也就是说
BepInEx 5.4.23.5 / HarmonyX 在路径含中文（非 ASCII）时无法编译补丁，而且失败得很安静：插件加载
成功、自检通过、只是什么都不生效。这与 The Prototype 无关，但对中文路径下的用户是致命的。

## 改动

### 新增 `src/PlayerModelReplacer/CompatShims.cs`

纯反射，只在检测到对应类型时安装，找不到就完全休眠：

| 目标 | 方式 | 作用 |
| --- | --- | --- |
| `PrototypeSubMod...PropulsionGlovesManager.UpdateToolActive` / `Update` | prefix | `suitManager` 还是 null（或 `Player.main`/`armsController` 还没就绪）时直接跳过，避免空引用 |
| `PrototypeSubMod...PrecursorSuitManager.OnEquippedSuitChanged` / `Update` | finalizer | 吞掉异常并记一次日志，不让它穿过 `NotifyEquip` |
| `PrototypeSubMod.Patches.uGUI_PDA_Patches.Initialize_Postfix` / `Start_Postfix` / `OpenTab_Prefix` | finalizer | `Initialize_Postfix` 用 `Dictionary.Add` 加页签，第二次初始化就抛 `ArgumentException`，而它是在 `Player.Awake` 的调用栈里跑的 |
| `SuitLib.Patches.Player_Patches.Start` | finalizer | 同上；保住 `Player.Start` 与它的 `equipment.onEquip` 挂接 |
| `SuitLib...EquipmentChanged_Patch` / `HasReinforcedSuit_Patch` / `HasReinforcedGloves_Patch` | finalizer | 同一条装备链上的回调 |

拦截到的异常只在第一次打印：

```
[Warning: MMS] Compatibility guard suppressed SuitLib.Patches.Player_Patches.Start:
NullReferenceException: Object reference not set to an instance of an object (reported once)
```

配置项：`[Compatibility] ForeignModGuards`（默认 true）。关掉即可看到原始异常。

插件加载顺序不确定，所以除了 `Awake` 里试一次，还挂 `AppDomain.AssemblyLoad` 重试。

### PDA 页签

`PdaModelTab.Tab` 从 `const` 改成可调整的静态值：注册前若发现该值已被别的 mod 占用，就取
"现有最大值 + 1"；图标名从 `"Tab8"` 改成按当前值推导（游戏是用 `"Tab" + PDATab.ToString()`
找图的）。已在用同一个实例的第二次 `Initialize` 仍然直接返回。

### 路径诊断

补丁失败且 `Paths.GameRootPath` 含非 ASCII 字符时，启动日志直接给出结论与建议（换 ASCII 路径或
用 junction），不再让人怀疑是 mod 坏了。

## 验证

用两个"假 mod"（类型名/方法名与真身一致，内部必定抛空引用）替代那 700 MB 依赖，确认守卫确实
安装并吞掉异常；随后用真实的 Nautilus / Sub Library / SuitLib / Terrain Patcher / The Prototype
2.0.5 启动，日志确认 7 条 Prototype 守卫与 4 条 SuitLib 守卫全部装上，且读档时原有的
`ArgumentException: ProtoTransmissionEntry`（发生在 `Player.Awake` 里）被拦下。

未完全验证的部分：真实存档里"读档后装备是否还在"。判据是日志中出现
`Compatibility guard suppressed ...`；如果一条都没有，说明丢装备走的是另一条链。

## 边界

- 守卫只是不让第三方异常打断游戏流程，不改变对方的行为，也不修改 `Equipment` 的任何语义；
- 关掉 `ForeignModGuards` 后行为与 0.1.3 完全一致；
- 非 ASCII 路径问题不是 MMS 能修的（发生在 Harmony/MonoMod 内部），只能提示。
