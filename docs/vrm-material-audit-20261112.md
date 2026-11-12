# Jaiboi / Om VRM 材质兼容性核查

仅核查，不修改或部署插件。来源为游戏 Models 目录中的 Jaiboi.vrm、Om.vrm，完整原始材质字段摘录保存在 build/vrm-material-audit-20261112/materials.json。统计按引用材质数，不是独立贴图文件数。

## 文件提供的数据

| 项目 | Jaiboi | Om |
|---|---:|---:|
| 材质数 | 27 | 6 |
| 内嵌 images 数 | 43 | 12 |
| 引用 baseColorTexture 的材质 | 23 | 6 |
| 引用 normalTexture 的材质 | 21 | 6 |
| 引用 emissiveTexture 的材质 | 1（EYE NEW） | 0 |
| 引用 metallicRoughnessTexture | 0 | 0 |
| 引用 occlusionTexture | 0 | 0 |
| metallicFactor / roughnessFactor | 27 / 27 | 6 / 6 |
| alphaMode | MASK 20 / OPAQUE 6 / BLEND 1 | MASK 1 / OPAQUE 5 |

VRM materialProperties 中 shader 均为 VRM_USE_GLTFSHADER，使用 glTF/PBR 路径，不是 MToon。Jaiboi EYE NEW 的 metallicFactor=1，roughnessFactor≈0.209，emissiveFactor≈(0.265,0.300,1)。BODY - BASE 1 的 normalTexture.scale=1.7，roughness≈0.191。Om Body roughness≈0.203，所有材质 metallic=0。

两个文件未发现单独的高度贴图定义；未引用 AO 并不排除 AO 已烘焙进基础色。它们声明的 KHR_texture_transform 当前均为 offset(0,0)、scale(1,1)，因此本次 UV 变换忽略并不是已证实的模型差异来源。

## 当前实现及缺陷

VrmModel.cs 将 glTF 转成 PmxData。MaterialTextureIndex 仅访问 pbrMetallicRoughness.baseColorTexture；颜色读取 baseColorFactor，透明度仅取该 factor 的 alpha，读取 doubleSided。没有读取法线贴图及强度、自发光贴图及颜色、metallic/roughness 数值和贴图、AO、alphaMode/alphaCutoff。MToon 参数也不完整支持，但不是这两个模型的主要路径。

中间 MaterialData 只有单个 Texture 路径和 Diffuse、Alpha、Cull 等简化字段，无法保留完整 PBR 信息。游戏材质创建会清空潜水服 normal/specular maps；这是避免错用游戏贴图，但没有导入模型贴图作为替代。Standard 分支使用统一的 metallic/glossiness 设置。模组的 EmissionFill 和手选 Glow 用基础色生成发光，不是源模型的 emissiveTexture/emissiveFactor。

因此“只导入基础色贴图、丢失其余材质细节”的批评成立。需要区分 normal map 和几何顶点法线：后者已读取，前者未读取。对这两个实际文件，最直接的损失是法线贴图、粗糙度参数、Jaiboi 眼睛的金属度/自发光，以及作者指定的透明模式/裁切阈值。不能说它们都包含 AO、高度或金属粗糙度贴图而被忽略。

## 修复方向（本轮未执行）

先扩展中间材质数据并完整解析 glTF/PBR，再适配游戏 shader 的 normal、emission、metallic/roughness 和 alpha 状态。按目标 shader 的打包方式做通道转换，不能直接把 glTF 粗糙度图当 smoothness 图；同时处理线性数据贴图、法线方向和切线。之后再独立完善 MToon 路径。

规格参考：https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html 。
