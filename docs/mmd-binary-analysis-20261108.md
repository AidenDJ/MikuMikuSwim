# MMD 二进制解析分析：第一阶段

分析对象为用户本机的 MMD 9.26 x64 汉化版，而非声称得到 MMD 源代码。路径、SHA256、导入表及相关字符串见 `build/mmd-reverse/inventory.json`。本阶段只做静态分析，没有修改或运行 MMD，也没有启动游戏。

## 已验证的二进制证据

- PE 为 AMD64，SHA256 为 `9dd5e96af1b0bc00bb5c7c40bb3f3e4d233d1b95fbab2ff5877849c0979c0696`。
- `0x1400a9c30` 引用 UTF8 PMX 不支持提示。相邻块从文件连续读取单字节头字段，并检查对象偏移 `0x21f0`。这只能证明本版本的编码检查路径，不能直接外推为其他版本也不支持 UTF8。
- `0x1400b23ee` 引用 PMX 版本不为2.0的提示；错误分支跳回共享退出路径。这里的异常展开记录把大函数拆成若干块，不能把每个块误认为独立完整解析器。
- `0x1400a9800..0x1400b2500` 区域定位到327个 `_read` 调用位置，包含1/2/4字节及向量块读取。完整汇编和调用前参数上下文分别保存于 `pmx-loader-region.asm`、`pmx-read-calls.json`；不是327种字段的推断。
- 程序含 `Bullet Physics Library Ver.2.75` 和 Bullet 动力学类型信息。由此可以确认它包含 Bullet 物理代码；本阶段尚未逐项追踪刚体创建、碰撞过滤和动画回写函数，不能声称已复原整个求解过程。
- DirectX 导入表存在 `D3DXCreateTextureFromFileExW` 与 `D3DXCreateTextureFromFileInMemoryEx` 等入口。它不能证明 Unity 的纹理解码、深度写入和材质参数等效，Lat 面部问题仍需对照具体材质与绘制调用。

## 对真实模型的检查

用模组现有生产 PMX 读取器扫描目标文件，记录原始刚体与关节，而非按贴图猜测：

| 模型 | 刚体 | 关节 | 非静态刚体 | 未被当前分类启用的非静态刚体 |
|---|---:|---:|---:|---:|
| Lat 793CoolS | 47 | 22 | 20 | 0 |
| 拟花夜蛉1.2 | 484 | 727 | 447 | 148 |

拟花夜蛉的 `右HZ2`、`右HA1` 等记录已有动态mode、关节、碰撞组和不碰撞掩码，但分类结果为0。不能从本表直接断言148个都是头发，但可以确定：现有逻辑让名称/部位分类阻断了文件明确声明的物理对象。这是需要修正的具体入口。原始记录位于 `pmx-native-physics.tsv`，可用 `NativePhysicsProbe.cs` 重现。

六个VRM中，五个具有VRM0原生SpringBone定义，数量如下。`vrm-authored-physics.json` 保留根节点、碰撞组索引、dragForce、stiffiness、gravityPower和hitRadius。

| VRM | boneGroups | colliderGroups |
|---|---:|---:|
| erube | 1 | 5 |
| Hayaseyuuka | 6 | 18 |
| 依蕾娜 | 6 | 11 |
| HatsuneMikuNT | 2 | 4 |
| Linne | 0 | 0 |
| 芙宁娜 | 3 | 0 |

当前VrmReader没有消费这些原生SpringBone字段，却会通过PMX式启发式分类选出大量衣物链。因此“成功读出glTF骨骼/蒙皮”不能等同于“正确加载VRM物理”。MMD本身不提供这六个VRM的解析依据，需要对照UniVRM公开实现，而非把PMX刚体机制直接套到VRM。

## 据此确定的改造边界

1. PMX启用物理的首要依据必须是刚体mode和关节连接；名称只决定用户开关归类，不能把有效物理对象静默排除。必须保留质量、阻尼、形状、碰撞组/掩码、关节限制和弹簧参数直到运行时；不能读完后只留下一个“头发”布尔值。
2. 继续追踪Bullet刚体构造与骨骼回写，明确mode0/1/2的动画和物理所有权，以及物理时步、重置和碰撞过滤。未核实前不把简化Verlet发链称为原生MMD物理。
3. VRM0首先读取实际boneGroups与colliderGroups，仅驱动它们声明的节点及引用碰撞体；没有SpringBone定义的文件才进入可辨识的后备方案。VRM1需另读VRMC_springBone。
4. 材质应独立验证diffuse/alpha、贴图解码、球面/toon及绘制状态，不能用全局透明或全局不透明修复面部。

## 公开资料（与上面的反汇编证据分开）

- PMX字段规格：https://github.com/dskjal/OpenMMD/blob/main/docs/specification/pmx2.1-specification.md
- UniVRM SpringBone说明：https://vrm.dev/en/univrm/springbone/univrm_secondary/
- UniVRM官方源码：https://github.com/vrm-c/UniVRM

本次提交的是可复核的分析材料，不是新物理求解器。此前Lat面部、拟花头发与VRM抖动的实际问题仍未宣称解决，也没有部署新的猜测性补丁。
