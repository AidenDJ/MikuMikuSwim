# MMS 0.1.1

## 中文

- 修复 YYB 等模型裙摆偶发尖角：根级控制辅助骨及其分支不再被当成布料参与次级运动推断。
- 增加根级控制骨识别的兼容回归检查；普通裙摆和领带的物理链保持可用。

## English

- Fixed skirt spikes on YYB-style rigs by excluding root-level control/helper branches from automatic secondary-motion inference.
- Added compatibility checks for root control bones while retaining ordinary skirt and tie chains.

## 记录来源 / Evidence

- [历史源码提交](https://github.com/AidenDJ/MikuMikuSwim/commit/aa28edf)、源码差异及原安装包 README。

以上为历史改动整理，不代表本次重新验证了所有旧版。 / Reconstructed historical notes; this is not a fresh full regression of every archived version.
