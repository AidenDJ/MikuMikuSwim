# Roughness 检查

检查当前游戏安装的 `PlayerModelReplacer.dll`（`e2b7574` 对应版本）内嵌着色器，无生产代码修改。

直接读取 Om、Jaiboi 原始 GLB 的 JSON，经 UniGLTF 的正式解析及 PBR 材质参数生成流程，应用到安装版本的 `MMS/NativePBR`，捕获实际 GPU GBuffer1 的光滑度 alpha。测试不解码大型颜色/法线图，也不启动游戏。

| 材质 | 原始 roughness | 转换后 smoothness | GPU alpha |
| --- | ---: | ---: | ---: |
| Om / Set1（腿部衣物等） | 0.285 | 0.715 | 约 0.714 |
| Om / Body | 0.203 | 0.797 | 约 0.796 |
| Jaiboi / BODY - BASE 1 | 0.191 | 0.809 | 约 0.808 |

33 个 PBR 材质的 `smoothness = 1 - roughness` 与实际通道输出均通过，输出差异在 8 位量化范围内。两份原始 VRM 没有声明 metallicRoughnessTexture，采用材质粗糙度参数。

另外验证了带两档粗糙度的测试贴图：glTF 绿色通道乘 roughnessFactor，再转光滑度；PMX 的 RMO、ORM、RMA 经过实际打包后绑定到同一安装版本着色器，最终通道梯度均正确。粗糙度 1/0 的端点分别输出光滑度 0/1。

实际模型的源参数测试使用受控不透明表面，以隔离粗糙度与透明状态；不代表逐个服装网格或游戏全部后处理已重新截图验证。

日志：`build/native-vrm-project/roughness-check-final.log`，标志 `ROUGHNESS_ALL_PASS materials=33 packedLayouts=4`。

逐材质明细：`build/roughness-check/materials.txt`。本轮不需要更新游戏安装文件。
