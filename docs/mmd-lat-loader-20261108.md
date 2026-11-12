# 对照本机 MMD 材质与恢复旧 VRM 头发路径

## 实际读取的本机证据

对象仍为 MMD 9.26 汉化版，路径及原始指纹见 mmd-binary-analysis-20261108.md。本轮静态提取其 RT_RCDATA 117/118：这些资源实际上是 HLSL 效果源码，不是猜测性的着色器重写。分析副本在 build/mmd-lat-loader/resource-117.fx 与 resource-118.fx，不纳入安装包。

118 中 BShadowTexture 系列注释为“不带漫反射”，DiffuseBSTexture 的顶点阶段则显式加入 EgColor + max(0, DifColor * dot(N,L))，证明 MMD 具有不同的明暗绘制路径。未运行 MMD 渲染 Lat，也尚未完整追踪 CPU 对每个材质选择 technique 的全部条件，不能将本轮 Unity 适配称为精确移植默认 MMD 渲染。

## Lat 原文件

此前 PMX 读取器直接丢弃 toon 选择字段。本轮保留 SharedToon、ToonIndex、ToonTexture，未修改文件字节布局。

| 材质 | Toon | 自阴影接收标记 |
|---|---|---|
| 顔 | 自定义索引 -1，无贴图 | 关闭（flags 6） |
| 顔エッジ | 自定义索引 -1，无贴图 | 关闭（flags 6） |
| 頭髪 | toon_Cool.bmp | 开启 |
| 耳 | toon_hada.bmp | 开启 |

撤销无效的面部法线适配，保留原 UV、原法线。对明确的基础脸部材质、无 Toon、关闭自阴影、完全不透明的组合，采用单独的平面受色适配，避免继续统一套潜水服受光。此判断是根据上述属性和 MMD 路径作出的适配选择，不宣称完整复现 MMD 所有材质规则。

检查游戏 resources.assets 和内置资源后发现 Unlit/Texture 未包含，Standard 存在；因此使用 Standard 的零漫反射、零反射高光及纹理 emission 作为基础颜色，保留游戏雾效。该 emission 不作为 PDA 的额外发光参数更新；材料完整性检查接受此有意选择的材质，避免反复重建。身体、头发和细节材质不一起变平面受色。

## Hayaseyuuka

撤销原生 spring 求解器对 VRM 头发的接管，恢复加入该求解器之前的通用二次运动路径；保留 VRM 定义用于部位识别。具有帽子摆幅限制的头饰，以及裙摆，仍沿用各自已有原生路径。该改动针对路径回退，不声称已在游戏里重现并验证用户的跑动、游泳场景。

## 验证与限制

tools/MmdMaterialProbe.cs 核查 Lat 两个脸部材质的原始字段与适配标记、头发 Toon 元数据、身体未被设为平面受色、源法线未修改。检查通过。22 个实际模型离线转换通过，正式插件编译通过。

未启动或操控游戏，也未启动 MMD；本轮是静态读取实际程序资源和模型字段。实际脸部融合与 VRM 运动表现仍需用户验证。备份、材质表、着色器资源分析及部署日志位于 build/mmd-lat-loader。
