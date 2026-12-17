# Tufty 设计和验收档案

这里保存开发过程中的原稿和阶段报告。旧版界面用于对照，当前开发进度见[产品任务书](../../TUFTY_TASKS.md)和[两端对齐记录](../../WINDOWS_PARITY.md)。HTML 展示页需下载仓库后在浏览器中打开，保留相对目录。相同的图片只存一份。

| 阶段 | 可以查看的材料 |
| --- | --- |
| 初版审查 | [15 个问题和 7 项风险](Tufty-review.md) · [自测明细](checks.md) · [修复验收](Tufty-fixes.md) · [图文报告](Tufty.html) |
| 三种视觉探索 | [设计说明](Tufty-视觉方向.md) · [完整 PDF](Tufty-P0-A.pdf) · [奶油贴纸](Tufty-A.png) · [手绘绘本](Tufty-B.png) · [软陶玩偶](Tufty-C.png) |
| 界面定稿 | [实施计划](Tufty-UI-实施计划.md) · [三版对照](Tufty-三版对照.png) · [面板反馈](Tufty-Feedback.png) · [Windows 面板](../design/windows-flat-panel.png) |
| Mac 适配 | [早期面板](Tufty-Mac-Panel.html) · [多语言面板](Tufty-校准版-多语言.html) · [定稿对照](Tufty-定稿对照.html) · [四窗对照](Tufty-四窗对照.html) |
| 团子造型 | [初稿](P0-Tufty/index.html) · [C 方案](P0-Tufty-C/index.html) · [插画原稿](../design/dango-c/art.png) · [表情](P0-Tufty-C/Faces.png) · [动作](P0-Tufty-C/Motion.png) · [Mac 渲染记录](Tufty-C-Mac/) |
| 性能与移植 | [T07 Mac 测量](T07-Mac-性能测试.md) · [Windows 接手时的计划](Tufty-Windows-Plan.md) · [现行执行单](../../WINDOWS_PLAN_2.md) |

回归测试源文件持续维护在 [PetCoreTests](../../Tests/PetCoreTests/TuftyAuditTests.swift) 与 [PetStageTests](../../Tests/PetStageTests/TuftyStageAuditTests.swift)。本机回退包和测试存档不随文档分发。

历史分工见[初始任务书](Tufty-tasks-v1.md)、[旧版 Windows 执行单](Tufty-Windows-Claude.md)和[旧版 P0 交接](Tufty-Claude-Windows-P0.md)。三份文件只记录当时的安排。
