# PMX PBR 与法线贴图

开始修改前的本地存档提交：`df6e2c8`。此前的部署包 `dist/MMS-NativeVRM-normal-keywords-fix.zip` 保留不动。

PMX 2.x 原生材质没有标准法线、金属度或粗糙度贴图槽。新流程在读取 PMX 时为材质寻找配套图片，创建使用游戏环境光照的 PBR 材质；没有匹配图片的材质沿用现有 MMD 渲染。不会执行模型附带的 MME `.fx`，也不会把 sphere/toon 图片当作金属度或法线图。

## 自动匹配

以漫反射图片去除 `_d`、`_c`、`_diffuse`、`_albedo`、`_basecolor` 等后缀后的文件名为主，也接受材质中英文名。只匹配同一模型目录内明确的同名配套图，不做模糊相似度匹配。相同候选有多份时，优先唯一的漫反射同目录图片；仍不明确则不自动选择。

| 图片后缀 | 用途 |
| --- | --- |
| `_normal`、`_normalgl`、`_normal_gl`、`_nrm`、`_nor`、`_n` | RGB 切线空间法线，默认 OpenGL 方向 |
| `_normaldx`、`_normal_dx` | DirectX 法线，翻转绿色通道 |
| `_metallic`、`_metalness`、`_metal` | 金属度，红通道 |
| `_roughness`、`_rough` | 粗糙度，红通道 |
| `_smoothness`、`_smooth` | 光滑度，红通道，优先于粗糙度 |
| `_occlusion`、`_ao` | 环境遮蔽，红通道 |
| `_emission`、`_emissive` | 自发光颜色 |
| `_height`、`_displacement` | 视差高度，灰度图；不改变实际几何 |
| `_rmo`、`_rma` | RGB = 粗糙度、金属度、AO |
| `_orm` | RGB = AO、粗糙度、金属度 |

允许末尾 `_06_12_2025` 这类日期。独立贴图覆盖打包图的对应通道。没有贴图的金属度默认为 0，粗糙度默认为 0.5；不会根据 PMX 的高光颜色擅自判断金属。

数据贴图在线性空间读取，自发光保留颜色空间。法线忽略源图片 alpha，保留配置强度。运行时把金属度、AO 和光滑度转换成着色器需要的通道；模型切换时与已有贴图资源一起回收。数据贴图按现有内存预算限制尺寸并释放 CPU 副本。

玩家身体、头部、拆分头发和 PDA 预览网格均生成切线。混合透明、透明裁切、双面设置继续使用当前材质判断。PBR 使用与 VRM 相同的模型独立环境光和反射通道，不生成影响周围物体的反射探针。

## 特殊命名与方向配置

将 `<模型文件名>.mms-materials.json` 放在 PMX 旁；如果不存在，读取同目录 `mms-materials.json`。按 PMX 的完整材质名匹配，优先中文/日文名，再尝试英文名。配置改变后重新启动游戏以清除模型解析缓存。

```json
{
  "materials": {
    "Body": {
      "normal": "Textures/body_n.png",
      "normalScale": 1.0,
      "flipNormalY": false,
      "packed": "Textures/body_orm.png",
      "layout": "ORM",
      "occlusionStrength": 1.0,
      "emission": "Textures/body_emission.png",
      "emissionColor": [1.0, 1.0, 1.0]
    },
    "Metal": {
      "metallic": 1.0,
      "roughness": 0.25
    },
    "KeepOriginal": {
      "enabled": false
    }
  }
}
```

图片路径相对于 PMX 目录。支持 `metallicMap`、`roughnessMap`、`smoothnessMap`、`occlusion`、`height`、`heightScale`；`normal` 等图片字段填空字符串可取消自动匹配。数字 `metallic` 和 `roughness` 是没有对应图片时的常量。未知布局、非法数值及不存在/越出模型目录的明确图片路径会报告错误。

自动识别只适用于上述常见命名与通道约定。任意游戏导出的特殊压缩法线、非标准通道或 MME 效果需要明确适配，不能仅凭 PMX 文件还原完整效果。

## 验证

验证包含自动匹配、同名歧义、日期后缀、配置覆盖、禁用和路径错误，以及 RMO/RMA/ORM 的实际 GPU 通道输出、法线翻转、透明/裁切参数、原模型材质转换与切线生成。法线使用像素对比检查，不只检查贴图绑定。

本地模型 `_可露凯衣装泳装` 已识别出 11 个带配套图片的材质。没有明确匹配的模型保留旧材质。8 个 VRM 和 PMX 的组合回归日志：`build/native-vrm-project/pmx-pbr-release.log`；最终材质复用、透明、自发光恢复、非法材质名处理和 PMX 专项复查：`build/native-vrm-project/pmx-pbr-material-release.log`。游戏实际画面仍需用户验证。

材质恢复检查接受新 PBR 材质，避免将它误判为异常游戏材质而反复重建。当前包：`dist/MMS-PMX-PBR-support.zip`。
