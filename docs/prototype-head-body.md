# The Prototype 头身姿态排查

实际测试游戏为工作区 Subnautica 子目录，含 PrototypeSubMod 和 SuitLib；D盘 Steam 游戏没有这些插件且日志更旧。先前手臂补丁未部署到实际测试目录，本轮纠正目标。

反编译实际 PropulsionGlovesManager 确认其使用 SetWorldIKTarget(null,right) 和 holding_flare，并不直接更改头部。MMS在重定向后会额外旋转颈部，以及将第一人称头骨覆盖成绝对摄像机朝向。这使抓取时原生头身姿态可能被拆开；模型锚定又早于额外颈部旋转。

本轮候选修复仅在 holding_flare 生效时保留原生头颈朝向，过场仍沿用过场保护；抓取状态在头部修正后再次保持既定锚点。限量记录24次 External grip head/body 诊断。上一轮 AdaptiveHeldIk 右臂补丁保持撤销。

完整编译通过；IL确认两个视角头部入口都有抓取保护，文件哈希确认旧右臂补丁未重新引入。未启动游戏，不能声称已通过实际前游测试；仍需实际视角和诊断日志判断根因是否完全消除。