# Tufty 双端界面实施计划

2026-12-16 · 基线 [df8d188](https://github.com/KAYSON-source/deskpet/commit/df8d188) · [总任务书](https://github.com/KAYSON-source/deskpet/blob/main/TUFTY_TASKS.md) · [Windows 执行单](https://github.com/KAYSON-source/deskpet/blob/main/WINDOWS_PLAN_2.md#4-claude-执行单)

**目标**　采用「奶油贴纸 + 轻液态玻璃」。右图为默认视觉，左图为减少透明度、高对比度时的纯色方案。保留五主题、三语、系统浅深色和原有角色。图中的头像与聊天按钮只作样式示范，菜单功能调整单独验收。

![默认效果与回退](../design/panel-glass.png)

|顺序|负责与范围|交付和验收|
|---|---|---|
|1 · V07 / V08|Codex 改 Mac 菜单栏面板，Claude 对照实现 Windows 托盘|暖色纸面、轻玻璃外壳、并排属性、彩色快捷操作、跟班与全局分组、番茄钟和切宠。长文案换行，保留投喂、哄睡或叫醒、召回、换成朋友或收起。对比实际截图和操作路径。|
|2 · T04 / V08|Codex 梳理找回与状态反馈，Claude 逐项核对|在桌面、躲边、跟班、已收起、全局隐藏逐一检查。明确操作对象及不可用原因。最后一只不能误收起。|
|3 · V09 / T06|两端宠物屋与创建页|沿用同一套控件。检查全身预览、换造型、装扮、取消、重开，保留原照片和存档兼容。Windows 详情与装扮已在 b7c8b79 合入，剩余创建向导的全身预览、造型和装扮。|
|4 · V10|两端设置、聊天、分享和新手引导|按使用频率逐页迁移。只给外壳添加材质，输入区、长文和预览保持清晰。验证键盘、深色模式和错误反馈。|
|5 · 交付|各端独立验证，共同记录差异|每批跑相关测试。五主题 × 中英韩 × 浅深色，抽检复杂壁纸、低饱食、长名字、禁用和多宠。Mac 验签、备份再安装。Windows 检查缩放、多屏和系统透明度设置。|

每批从最新主线开独立分支。先记录基准和隔离测试数据，再对照截图、回归与合并。双方在对应任务下记录提交、结果和未测环境。Git 同步不代替跨平台验证。角色重画和新增功能分开排期。

## 第一批交接

Mac 面板宽 340 pt，左右留白 18 pt，圆角 25 pt。四个操作按钮最小高度 68 pt，间距 8 pt。按主题字体实测，四列容不下最长标题时切换为两列。低饱食时属性上下排列，给警示标签让出空间。状态标签移至名字下方。Windows 沿用自己的 DPI 和原生控件，行为对照 [MenuPanel.swift](https://github.com/KAYSON-source/deskpet/blob/main/Sources/PetUI/MenuPanel.swift)。

以下为 SwiftUI 测试窗口实拍，使用内置团子和合成背景。Windows 另交 WPF 实机图。

|浅色|深色|
|---|---|
|![浅色面板](Tufty-Mac-light.png)|![深色面板](Tufty-Mac-dark.png)|

### Mac 首批验证记录

- 面板实现 [a5f97aa](https://github.com/KAYSON-source/deskpet/commit/a5f97aa)，合入 Windows T06 后在 567f897 复测 427 项单元测试。签名通用包通过 68 项宠物屋和面板、75 项跟班与恢复、54 项发布和迁移检查。
- 生成 60 张隔离截图。五主题、三语、浅深色共 30 张纯色基线，雾蓝另测 24 张状态图和 6 张原生材质图。修复低饱食英文断词和跟班提示截断。未在 Intel 实机、旧 macOS 或 Windows 上验证。
- Windows 样稿分支 `claude/v08-flat-panel` 与正式入口分开。同步时保留各端记录，核对禁用条件和四个操作，Windows 结果以 Claude 的实测为准。
