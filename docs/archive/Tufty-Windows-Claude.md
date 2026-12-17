> 历史资料，仅供追溯。双端当前由 Codex 维护。以[现行任务书](../../TUFTY_TASKS.md)与[同步约定](../../SYNC.md)为准。

# Tufty Windows 版计划（节选）

## 4. Claude 执行单

2026-12-16 · 对照主线 `2b71318`。本节更新了 12 月 12 日的分工和顺序。第 1–3、5–7 节保留当时的技术背景。每次开工先核对最新主线、[T06 进度](https://github.com/KAYSON-source/deskpet/blob/main/TUFTY_TASKS.md) 和 [Windows 差异清单](https://github.com/KAYSON-source/deskpet/blob/main/windows/MAC_GAPS.md)，已完成的部分直接复用。

### 第一轮先交什么

**Claude 负责 Windows。保留当前团子、六种造型、表情、道具与装扮。先用现有 WPF 组件做托盘面板的平面对照稿，让用户选定后再改正式界面。** Codex 负责 Mac 核心、Mac UI 和两端共有的交互约定。此前 Mac 的三套角色提案尚未定稿，Windows 不提前替换角色。

![Windows 托盘面板的浅色和深色排版提案](../design/windows-flat-panel.png)

图为布局示意，用现有蘑菇头特征绘制头像。请用真实 Windows 渲染结果替换评审材料中的示意，注明提交和缩放比例。图中的蓝色只示范雾蓝主题，其他主题沿用各自的强调色。

|顺序|Claude 要做的事|交付与通过条件|
|---|---|---|
|① V07、V08、T04 先评审|读取 [PanelView](https://github.com/KAYSON-source/deskpet/blob/main/windows/src/Tufty.UI/PanelView.cs)、[PanelModel](https://github.com/KAYSON-source/deskpet/blob/main/windows/src/Tufty.UI/PanelModel.cs) 和 [Gallery](https://github.com/KAYSON-source/deskpet/blob/main/windows/src/Tufty.UI/Gallery.cs)。用同一份测试数据导出当前版和扁平版，样稿与正式入口隔离。|第一轮给出浅色、深色各一张前后对照和一个长英文或韩文窄幅例子。注明入口调整、点击次数和保留的快捷键。用户确认前不替换默认样式。|
|② 确认后落地托盘|在 [Theme](https://github.com/KAYSON-source/deskpet/blob/main/windows/src/Tufty.UI/Theme.cs) 和 [Components](https://github.com/KAYSON-source/deskpet/blob/main/windows/src/Tufty.UI/Components.cs) 统一间距、色值、焦点与禁用态，再接 PanelView 和 PomodoroCard。|先校验单宠、多宠、最后一只、跟班、收起、全部隐藏、番茄钟暂停。已有操作可从原位置找到或有明确替代入口。|
|③ V05、V09、T06 补齐宠物屋|复用 [已有画法](https://github.com/KAYSON-source/deskpet/tree/main/windows/src/Tufty.Stage/Looks)，将全身预览接入 PetsPage 和 CreatePage，补六格换造型、装扮选择、全部摘下和右键入口。|同一只宠物在预览、桌面、保存重开后装扮一致。无脸照片允许保留原样。保存失败不显示成功。|
|④ T06、V10 补齐系统交互|核对托盘电脑联动子菜单、启动项被系统禁用时的提示、关于页版本号和灰色菜单原因。再按已确认规范处理设置、分享和聊天。|实机从托盘进入，验证系统拒绝时的反馈与恢复路径。对照差异清单逐条记录，安装未测时单列。|

### 平面设计细则

- 保留 300 DIP 起始宽度。外层一块纯色面板，左右内边距 16，区块之间 12–16，行内间距 8。用字号、留白和 1 DIP 分隔线分组。去掉内层卡片、彩色图标底、渐变、高光和按钮投影。系统窗口边缘可保留系统阴影。
- 顶部保留头像、名字、位置或状态、宠物屋与设置。长名省略时提供完整名称，状态和操作优先可见。饱食、亲密并排显示数值与细条。仅主操作填充强调色，危险操作和错误保留语义色。
- 普通宠物保留投喂、哄睡或叫醒、叫回来、收起。默认团子第四项为换成朋友。先试四个等宽图文操作，按文字实测宽度自动回到两行两列。保留禁用原因、键盘焦点、悬停反馈及屏幕阅读器名称。Mac 概念稿中的聊天快捷键待两端共同确认。
- 单只跟班和全局隐藏各占一行，选中态同时用形状和文字表达。番茄钟空闲仅占一行，运行或暂停时保留时间和相应控制。底部保留切宠与新建。收起的宠物仍可放回桌面。
- 窄屏、系统大字号、125% 或 150% 缩放放不下时，优先换行和自适应高度。托盘弹出位置、Esc、焦点返回、右键、快捷键以及任务栏避让遵从 Windows 行为。

### Mac 每次变化后怎样跟进

1. **Codex 交接。** 在对应的 [总任务](https://github.com/KAYSON-source/deskpet/blob/main/TUFTY_TASKS.md) 下写 Mac 基准提交、确认过的截图或状态表、入口与操作结果、三语键、存档或分享格式变化、测试样例。只给方案的项目标记为“待选稿”。Mac 端后续有变动时列出增量。
2. **Claude 查差异。** 按 [SYNC.md](https://github.com/KAYSON-source/deskpet/blob/main/SYNC.md) 从最新 origin/main 开独立的 `claude/<任务>` 分支。确认上次已对齐的 Mac 提交，比较该提交至当前主线之间的相关文件。先看未合并分支，避免重复工作。按“需要同步、Windows 原生差异、已覆盖、待确认”分类，记录在 [差异清单](https://github.com/KAYSON-source/deskpet/blob/main/windows/MAC_GAPS.md)。尚无已验证基准时先建一条，不能用当天日期代替提交号。
3. **分别实现。** Codex 维护 Swift、通用三语键和共享规则基准。Claude 维护 WPF、C#、Windows 测试和平台专属文案。共用 text 变更同一批指定一方提交中英韩三份，另一方接入。规则变化先对齐输入和预期，再核对 Windows 结果。共享答案由 Mac 规则生成，禁止为消除失败手改答案或删用例。若两端需同时改才能通过 CI，先在独立分支整合两端提交后再合主线。
4. **验证并回写。** 先验证任务分支，主线有新提交时先整合并复测。按 SYNC.md 正常推送、合并和回读。Claude 更新 Windows 差异清单、ROADMAP 和对应任务的 Windows 进度，保留 Mac 记录。双方更新同一文档时合并各自条目，禁止整页替换。Git 自动同步只传递提交，Swift 与 C# 的行为对齐由两端开发者实测确认。

|Mac 参考位置|Windows 对应位置|双方对齐的内容|
|---|---|---|
|PetUI/MenuPanel、ViewState|PanelView、PanelModel、PanelSheet|动作、可用条件、单只和全部的范围|
|PetUI/PetsPage、CreatePage|PetsPage、CreatePage、各自 Model|预览、取消、保存与重开|
|PetRender、PetStage|Tufty.Stage/Looks、PetActor、Stage|造型 ID、状态、触发时机，允许渲染细节不同|
|PetCore、text、共享题|Tufty.Core、Tufty.Core.Tests、shared-tests|默认值、升级兼容、三语文案、同一输入的规则结果|

### 每次交付如何验收

- 视觉变更用隔离数据导出中文、英文、韩文 × 五主题 × 浅深色，共 30 个组合。重点复查长名字、五只以上、禁用、跟班和全局隐藏。检查键盘操作、焦点与文字对比度。Windows 实机检查 100%、125%、150%、200% 缩放和跨屏弹出位置。
- 在 windows 目录执行 `dotnet build Tufty.slnx -c Release -warnaserror` 和 `dotnet test Tufty.slnx -c Release --no-build`，按范围运行应用自测、Windows CI 与共享答案检查。改动存档或分享格式时增加旧档读取、Mac → Windows → Mac 往返。只用合成或已授权素材。
- 每项记录按以下格式回填。自动化通过、界面已检查和 Windows 实机已验证分别写，未验证的保留待办。

|任务号|Mac 基准提交与设计状态|Windows 分支及提交|前后图与 CI|实机结果|剩余差异与下一步|
|---|---|---|---|---|---|
|V07 / V08|以 2b71318 为本次比对起点，平面方向待选稿|待 Claude 制作样稿|待出图|未验证|保留原角色，先评审托盘|

---
