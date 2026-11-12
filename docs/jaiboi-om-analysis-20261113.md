# Jaiboi / Om 原始 VRM 检查

直接解析游戏 Models 目录中的原始 GLB/VRM，检查 humanoid 映射、节点层级、逆绑定矩阵、实际蒙皮权重和材质索引；没有修改原始模型。

| 项目 | Jaiboi | Om |
| --- | --- | --- |
| 格式 / 材质 | VRM 0.x / glTF PBR | VRM 0.x / glTF PBR |
| 原始文件大小 | 333.3 MiB | 223.5 MiB |
| 材质数量 | 27 | 6 |
| 使用法线贴图的材质 | 21 | 6 |
| 头骨节点 | 30 / Head | 43 / head |
| 颈骨节点 | 29 / Neck | 42 / neck |
| 第一人称 meshAnnotations | 空 | 空 |

两者都有正常的 humanoid 头颈映射，但没有显式 firstPersonBone 和网格可见性注释，需要加载器建立自动剔除。头部附近也存在绑定到颈部的顶点，只删除 Head 权重不够。按身高划定的近头部采样区中，Jaiboi 有 1947 个材质顶点引用没有 Head 权重，Om 有 2652 个；包含 Neck 后分别剩 13 和 0。计数可能跨材质重复，是空间采样而非逐点人工解剖标注，不代表模型缺陷。

游戏日志的直接问题是第一人称 `hidden=0`：完整头部网格没有被隐藏。当前修复直接使用原始导入数据和实例骨骼建立头颈剔除，绕过复制出来的 SDK 第一人称配置。故障注入测试清空复制配置后，两个模型仍分别建立了 20 和 12 个隐藏完整网格，并验证可见替代网格不含头颈权重三角形。

PBR 方面，两者都需要保留原始法线强度、粗糙度和金属度；当前并非只有漫反射贴图。两者没有声明独立 AO、metallicRoughness 图或高度图，不能凭空补出这些贴图。Jaiboi 的部分眼睛材质声明金属度与自发光。此前用于环境反射的局部探针会影响附近物体，已移除，改成模型渲染器单独接收环境数据。

完整采样数据：`build/native-head-analysis/models.json`。测试日志：`build/native-vrm-project/native-source-config-isolated-ibl.log`。这些是原文件分析与 Unity 受控测试，实际游戏效果仍需确认。
