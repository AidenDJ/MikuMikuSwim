# Lat 黑脸：直接贴图着色器

上一版以 Standard 零漫反射加 emission 模拟平面受色，在用户实际游戏中仍然黑脸。日志确认该分支确实被使用，故不能继续把“存在 Standard shader”视为 emission 变体能正常工作的证据。本轮移除该实现，其他材质和物理不改。

使用 src/FaceShader/Face.shader：直接采样 MainTex，保留 UV、深度测试与深度写入、Cull 和 Unity 雾，不依赖灯光或 emission 关键字。仅沿用已标记的两个 Lat 基础脸部材质；眼睛、鼻线、身体、头发和半透明叠层仍走原路径。

Unity 编辑器最初因未激活而不能编译，用户在 Unity Hub 激活后正常运行。使用本机 2019.4.36f1c1，为 StandaloneWindows64 编译 mms-face-shader AssetBundle，工具/build_plugin.ps1 将其内嵌为 MMS.FlatFaceBundle；运行时从内嵌资源加载 shader 并保持引用。缺失时记录错误并返回受光材质，不再将漫反射设黑。

## 实际渲染检查

- BuildFaceShader.Run：Direct3D11 离屏测试输入 (0.8, 0.6, 0.4)，读回同值，FACE_RENDER_PASS。
- ValidateLatFace.Run：加载打包后的 shader，使用生产 PMX 读取器读取 Lat 原始顔/顔エッジ网格，生产 BMP 解码器读取 huku3w.bmp，使用原 UV 转换渲染 256×256 图像。可见非黑皮肤像素 27137，通过阈值检查，LAT_FACE_RENDER_PASS。未修改模型文件。
- 正式插件编译通过，并检查 DLL 内包含 MMS.FlatFaceBundle。

日志：build/face-shader-project/build.log、lat-render.log；图片：face-render.png、lat-face-render.png。这验证实际 GPU 渲染和打包资源，仍不能替代 Subnautica 中完整模型、摄像机和后处理的最终确认。没有启动或操作游戏。
