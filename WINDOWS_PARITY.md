# Tufty · Windows 与 Mac 对齐计划

**2026-12-18 · 待机与动作衔接**　Mac `54ac6a7` 已实现 B1、B2、B5。[对照与数据](docs/qa/quiet/README.md) · [Windows 执行单](WINDOWS_PLAN_2.md#quiet-motion) · [Codex 提示词](docs/qa/windows-quiet-prompt.txt)。Windows 端待核实在途实现并验收。

**前置工作**　[动作与照片 V7](WINDOWS_PLAN_2.md#motion-v7) · [Windows Codex 提示词](docs/qa/windows-motion-v7-prompt.txt)。先核实在途工作，分开验证动作和照片。

**当前优先项**　[照片 A 补修和交互验收](WINDOWS_PLAN_2.md#photo-review-1218) · [Windows Codex 提示词](docs/qa/windows-photo-d-prompt.txt)。两条分支分别验证，共同美术已定稿，按[照片 D](WINDOWS_PLAN_2.md#photo-d)在 Windows 照片子分支实现。

2026-12-17　｜　负责人 Codex　｜　对照主线 [d88ee48](https://github.com/KAYSON-source/deskpet/commit/d88ee48)　｜　[Windows 执行单](WINDOWS_PLAN_2.md#4-codex-执行单) · [历史差异表](windows/MAC_GAPS.md) · [产品任务书](TUFTY_TASKS.md)

**先解决差异，再开发新功能。** 当前保持六套默认造型和「奶油贴纸 + 轻液态玻璃」。T01、T02 暂缓。任务分支 `codex/win-parity-1217` 从 `529c2d3` 出发，以下记录覆盖 Windows 源码与隔离测试环境，不代表安装包已经发布。

## 2026-12-18 召回复核

跟班与召回 `8ad6c86` 已合入，Windows 仍需按 [WIN-01 与 WIN-02](WINDOWS_PLAN_2.md#pointer-panel-1218) 验证系统指针读取失败和原面板连续召回。照片 A 视觉验收单独跟踪，不随本轮合并。见 [Mac 回归记录](docs/qa/mac-boundary-1218.md)。

## 2026-12-17 Windows 实机反馈与审查

[首轮 P0](https://github.com/KAYSON-source/deskpet/blob/b41ce1aca9c6b4f95c03c932f8d06ba7a3c42346/docs/qa/windows-p0-20261217-7a8ac8.md) 和 [T07 复测](https://github.com/KAYSON-source/deskpet/blob/891f9111b8f18b9caf69de7915a4a935fa21fc56/docs/qa/windows-t07-first-20261217-0d0e36.md) 均保留独立报告分支。P0 暂不放行。新交互参照[多宠物执行单](WINDOWS_PLAN_2.md#desktop-selection)，需独立验证，不能沿用旧基线的通过数。

- 首图回退归为有环境条件的测量风险。受限环境 641.192 ms 样本中，首次 SKPaint 构造占 439.330 ms。普通账户先绘制托盘并挂载 WPF 创建页，三轮中位数从旧版 315.708 ms 降至 351e947 的 201.626 ms，70df94e 为 183.278 ms。保留现有预览顺序，无需额外预热字体。
- 后续分别记录冷启动、修图就绪、首张高清可用、热缓存与窗口实际呈现。注明账户、素材、版本和样本数，不能把后台就绪当作屏幕呈现，也不跨不同原图排名。
- 待实机验收普通安装、MSIX、登录和 Explorer 重启、混合 DPI、热插拔、休眠恢复、真实拖动和长时资源释放、键盘焦点、Narrator、高对比度与实际缩放。

## 2026-12-17 实施记录

|范围|已改动|仍需实机验收|
|---|---|---|
|P0-1 · 找回与登录|主动打开时重新定位面板。全隐藏时托盘爪印带斜线，注册失败按秒重试最多三次。启动设置回读实际状态并区分策略和用户禁用。|真实登录、MSIX、Explorer 重启、托盘折叠、拔屏和混合 DPI。|
|P0-2 · T07|笔刷预览合并请求，快速图上限 512 px，松手恢复至最多 1000 px。拖框先裁切现有图，停 150 ms 或松手后精修。新建与重修共用后台高清任务。造型页按选择顺序补图，保存只等待当前素材。|授权照片实测边缘、首张高清延时、60 次拖框的 P95 和峰值内存。参见 [Mac 测量口径](docs/archive/T07-Mac-性能测试.md)。|
|P0-3 · 操作反馈|通用按钮使用非命中描边层，快捷按钮内容上移 2 DIP，按下缩至 97%。关闭系统动画时保留静态反馈。分段状态、快捷键和名字示例接入三语文字。|真实鼠标拖出取消、键盘焦点、Narrator、高对比度及缩放。|
|P1-1 · 托盘|新增逐项联动开关，最后一只不能收起时显示原因。关于页和诊断共用版本来源。|打包版的实际版本和策略提示。|
|P1-2 · 页面|设置窗口宽度达到 760 DIP 时使用侧栏，窄窗用目录，六个分区共用滚动定位。详情按当前造型绘制小景。|长文案、多显示器和大字号。|
|P2 · 旧档|增加合成图修图后重新开档的验证，比较原图、笔画、头框、尺寸和透明通道。|Windows 仍为首版算法，不触发存量照片重算。升级时再验证来源识别、冲突保护和失败回退。|

**界面记录**　[托盘](docs/design/windows/panel-all.png) · [设置](docs/design/windows/settings-default.png) · [桌面宠物详情](docs/design/windows/pets-detail.png) · [已收起详情](docs/design/windows/pets-stored.png)。截图来自 Windows 示例数据，浅深色并排。三语图集由 [Windows UI](.github/workflows/windows-ui.yml) 生成，原始产物保留七天。早期方案见[设计和验收档案](docs/archive/README.md)。

### 验收证据

|检查|结果和范围|
|---|---|
|Mac|独立数据目录执行 `bash test.sh`，451 项通过。[共享答案](https://github.com/KAYSON-source/deskpet/actions/runs/50024128121)通过。新增五个 Windows 专用文字键，中英韩齐全。Mac 应用代码未改。|
|Windows 构建|[Release 与单元测试](https://github.com/KAYSON-source/deskpet/actions/runs/50029995190)通过。Core 317、Studio 41、Stage 206、UI 139，共 703 项，零失败、零跳过。检查姿势渲染、托盘模拟失败、同路径换图、连续 100 次笔刷移动、20 次改框立即保存、失败重试和关闭失效。|
|Windows 应用|[隔离运行器](https://github.com/KAYSON-source/deskpet/actions/runs/50029995186)使用空档案，未传人像。提交 `da68e83` 的 451 项动作检查全部通过，另生成 45 张三语界面图。合成图重开回归使用真实素材生成和存储路径，不涵盖人像模型推理。历史交接的 487 项与本轮运行条件不同。|

[第一轮](https://github.com/KAYSON-source/deskpet/actions/runs/50024426820)出现语言切换、玻璃和跟班动作共四项失败。[第二轮](https://github.com/KAYSON-source/deskpet/actions/runs/50026054325)确认系统会接受亚克力请求却输出实色，跟班也可能在两秒设置轮询前使用旧偏好。测试角色改为立即读取覆盖值，系统设置保持原样。Server 采用明确的纯色回退，支持玻璃的客户端仍保留壁纸透射断言。

[第三轮](https://github.com/KAYSON-source/deskpet/actions/runs/50027473610)出现走出窗口和跳回失败。单宠场景将其他角色留在远处，另行验证多宠相遇。[第四轮](https://github.com/KAYSON-source/deskpet/actions/runs/50028821628)跳窗通过，暴露出持扇测试未指定可见姿势。最终回归同时检查坐着持扇、趴下隐藏和坐起恢复。任务分支与主线的运行记录分开保留在 [GitHub Actions](https://github.com/KAYSON-source/deskpet/actions)。

## 开工前的对照表

[交接基线到本次主线的变化](https://github.com/KAYSON-source/deskpet/compare/e13a149...d88ee48) 中，Windows 目录只改了差异说明。Mac 增加了统一交互反馈和 T07 异步预览。下面按用户影响重新排列原表第 5–12 项，另列两项新增差异和一项启动恢复风险。

|批次|场景与来源|当前差异|改完后用户能感受到什么|
|---|---|---|---|
|P0-1|托盘与找回 · 启动规则|Mac 隐藏时换成划线眼睛。Windows 淡化爪印并写提示，更新失败后可能保留错误状态。面板已打开时重复启动不会重新定位。|能看清是隐藏还是退出，任务栏重启或拔屏后仍能叫出面板。|
|P0-1|开机启动 · 原 6|Mac 能提示需要系统批准。Windows 已支持普通安装和 MSIX，菜单和设置调用后都忽略设置返回值。|被用户禁用、系统策略限制或操作失败时，显示真实状态和对应处理办法。|
|P0-2|照片预览 · 新增 T07|Windows 已后台生成六张造型，但要等整批完成才显示。拖框、笔刷和部分图片解码仍同步执行，保存可能重复出图。|拖动跟手，先看到选中造型，立即保存也能保留最后一次修改。|
|P0-3|操作反馈 · 新增|Windows 已有部分悬停、按压和焦点样式，覆盖范围与减弱动画行为尚未统一。|看得出哪里能点，按下与选中容易区分，禁用项不会误导。|
|P0-3|读屏与命名 · 原 12|部分分段控件已写状态，另有硬编码的 `selected`。快捷键主要靠提示，名字框有名称但缺示例。|中英韩均能读出当前状态和快捷键，空名字框能看到填写提示。|
|P1-1|电脑联动 · 原 5|Mac 菜单可直接开关各项。Windows 有设置入口及底层逻辑，托盘菜单缺这层入口。|可从托盘直接暂停某一项联动，不必关闭所有提醒。|
|P1-1|禁用原因 · 原 9|Windows 原生右键菜单和 WPF 面板能力不同。部分按钮已有帮助，菜单里仍难判断为什么不能操作。|例如最后一只不能收起时，能看见原因和「隐藏全部」入口。|
|P1-1|版本识别 · 原 7|Mac 展示版本、内部构建号或开发版。Windows 关于页只取程序集前三段。|反馈问题时能准确指出安装的是哪个构建。|
|P1-2|设置导航 · 原 10|Mac 宽窗有侧栏，窄窗有目录。Windows 以滚动浏览为主，已有跳转到语音设置的逻辑。|外观、行为、联动、聊天、快捷键、通用都可直接定位。|
|P1-2|详情背景 · 原 11|Windows 卡片墙和造型页已有小景，宠物详情仍是暖色渐变。|点进详情后延续当前造型的背景，切换造型同步变化。|
|P2|抠图升级 · 原 8|Mac 有旧素材重算机制。Windows 目前是首版算法，尚未建立迁移流程。|未来升级能保留手工笔画和头框，失败仍可用原来的宠物。|

### 已经有的能力

- **默认团子**　两端均有六套造型、十二种表情、十四组动作。Windows 已接入原生分层绘制、缓动、头像和造型存档。照片角色继续用独立的素材。参见 [P0-C 验收记录](WINDOWS_PLAN_2.md#dango-c) 和 [Windows 动作图](docs/design/dango-c/windows-actions.png)。
- **宠物管理**　新建时选造型、建好后换造型和装扮、人设编辑、贴纸面板、右键分享都已具备。新建时只选造型，装扮在详情里选，两端一致。
- **启动分流**　[LaunchRules](windows/src/Tufty.Core/Launch.cs) 已区分主动打开、登录和导入。[现有自测](windows/src/Tufty.App/ActionsSelfTestDango.cs) 覆盖部分重复启动与找回行为。保留首次引导、单实例和部分宠物躲边时的个人状态。
- **保留平台差异**　Windows 使用托盘、系统启动任务和原生菜单。番茄钟剩余时间可放在托盘提示里。Apple 本机模型、macOS 权限页和 DMG 不列入 Windows 缺陷。

## 各批次的原始要求与验收方法

### P0-1 · 先让启动和找回可靠

1. 在 [TrayWindow.cs](windows/src/Tufty.App/TrayWindow.cs) 和 [TuftyApp.cs](windows/src/Tufty.App/TuftyApp.cs) 先注入通知图标更新失败。现有 `NIM_MODIFY` 失败时未清除 `added`，调用方在成功前就缓存了 `lastTrayTip`。同样的提示可能被跳过。这是源码风险，尚未认定为实际丢图标的唯一原因。
2. 只在成功后缓存。失败时复核注册、有限重试，复用已有 `TaskbarCreated` 逻辑。隐藏图标加斜线，保留提示。面板已显示但被遮挡或移出可用区域时重新定位，尊重用户的系统托盘折叠设置。
3. 在 [Packaged.cs](windows/src/Tufty.App/Packaged.cs)、[LoginItem.cs](windows/src/Tufty.App/LoginItem.cs) 和 [设置页](windows/src/Tufty.UI/SettingsPage.cs) 共用启动结果。请求后回读系统状态，两处入口同步更新。可自行处理时给出系统设置路径，策略锁定时解释限制。
4. **通过条件**　冷启动和重复启动分别测正常、全隐藏、全躲边、部分躲边。重复打开只保留一个实例、一个托盘图标。登录保留隐藏，导入只走文件流程。模拟更新失败、系统拒绝与恢复，再在独立 Windows 环境验证真实登录、Explorer 重启、折叠托盘、混合 DPI 和拔屏。

### P0-2 · 把高清预览和保存拆开

1. 沿用 [StudioEditor](windows/src/Tufty.App/StudioEditor.cs) 的素材快照，调整 [CreateModel](windows/src/Tufty.UI/CreateModel.cs) 与 [CreatePage](windows/src/Tufty.UI/CreatePage.cs)。合并连续笔刷请求，快速预览长边最多 512 像素，拖框裁已有小图。停顿 150 毫秒或松手后精修，同一头框复用已完成或在途的结果。
2. 新建和重修都接入全身照。现在新建注入了 `WizardPortrait`，重修入口只传造型，头框页主要显示头图。先出当前所需的一张，进入造型页再逐张补齐。已选纸片人时可用卫衣演示头框，保存仍保留纸片人。
3. 按照片、编辑版本和造型识别任务，关闭、换图、撤销后拒收过期结果。保存时锁定本次编辑和高清任务，取消无关缩略图。失败允许重试，禁止回写旧图。详见 [T07 技术执行单](WINDOWS_PLAN_2.md#t07)。
4. **通过条件**　同一路径换图、无脸图、100 次笔刷移动、连续改框 20 次立即保存、失败重试和关闭都进入自动回归。重开时核对编辑记录、高清尺寸和透明轮廓。Windows 同机新旧版交替三轮，每轮拖框 60 次，记录 P95、首张高清图和峰值内存。建议以处理 P95 低于 16.7 ms 为初始目标，不直接套用 Mac 的测量值。

### P0-3 · 操作反馈与读屏一起验收

- 对照 [Mac 反馈样式](Sources/PetUI/Feedback.swift)，复用 [WPF 组件](windows/src/Tufty.UI/Components.cs) 和 [贴纸面板](windows/src/Tufty.UI/StickerPanelView.cs) 已有触发器。先查四个快捷按钮、头像、分段和番茄钟，再查创建、详情、设置、分享与聊天。
- 移入立即着色，约 100 ms 完成。快捷按钮最多上移 2 DIP，按下约 55 ms 缩到 97%。固定命中区，拖出取消、禁用、窗口关闭不残留。关闭系统动画时保留静态描边和焦点。
- **通过条件**　用 UI Automation 读取状态，检查焦点、名称、选择和快捷键。中英韩分别核对，使用 Narrator 复核实际朗读。名字框的示例提示不能替代可访问名称。高对比度下选中与焦点仍可区分。

### P1 · 缩短操作路径，再统一外观

- **P1-1**　托盘子菜单复用 `SetLink`，与设置页双向同步。测试重启后状态、不可用项说明和取消操作。关于页区分开发版、普通安装与 MSIX，核对安装信息和诊断报告使用同一版本来源。
- **P1-2**　[设置页](windows/src/Tufty.UI/SettingsPage.cs) 复用现有滚动定位，窄窗改用目录按钮。切换宽窄时不丢输入和滚动位置。[详情页](windows/src/Tufty.UI/PetsPage.cs) 复用 `Sticker.Scenery`，六套造型、照片宠物和收起状态分别检查。验收浅深色、长文案及 100%、125%、150%、200% 缩放。

### P2 · 算法升级时再启用迁移

[Mac 抠图](Sources/PetStudio/Matting.swift) 的版本 3 与 [Windows 抠图](windows/src/Tufty.Studio/PhotoCutter.cs) 的版本 1 分属不同实现，不能按数字直接比较质量或触发覆盖。先准备旧档测试样本。下次 Windows 算法升级时，仅在本机有原图、来源可识别且满足迁移规则时重算。先验证新素材再替换，保留回退路径。无原图、导入包、手工编辑冲突和中途退出都要保持旧档可用。

## 交接基线和后续验收

|证据|本次确认范围|
|---|---|
|[主线 Windows CI](https://github.com/KAYSON-source/deskpet/actions/runs/50019515430)|Release 编译、姿势渲染通过。单测共 689 项，Core 317、Stage 204、UI 129、Studio 39，失败和跳过均为 0。P0-C 的 687 是早期记录。|
|[主线共享规则](https://github.com/KAYSON-source/deskpet/actions/runs/50019515429)|Mac 生成的中英韩共享答案与仓库一致。不能据此判断 Windows 实际画面与输入体验。|
|交接记录|Windows 动作自测 487 项通过来自交接说明。交接时只核对了代码和已有 CI。当时自测范围与本轮的空存档测试不同。P0-C 记录的 450 帧属于渲染检查，单独计数。|

每批按 [同步流程](SYNC.md) 建独立分支。用 Mac 编写两端代码，GitHub Windows 运行器构建和回归，Windows 独立测试环境做实机验收。运行开发版前指定 `DESKPET_DATA_DIR` 指向测试副本。用 `--self-test-actions` 和授权样图覆盖创建流程，不模拟键鼠、不抢焦点、不读取真实档案、不调用付费模型。真实登录、策略和托盘场景仅在专用测试账户或虚拟机内操作。

**发布前还要复核**　真实双屏热插拔、高对比度、睡眠唤醒后长时间运行、MSIX 的系统启动任务与真实登录。P0-C 曾记录单只行走时单核占用从 5.87% 升到 9.18%，应在同机复测 1 只和多只、走动、休眠和全隐藏时的 CPU、内存和句柄趋势。若持续增长，先定位资源释放与重绘问题。

**下一阶段**　先完成 P0 与 P1 的剩余验证。通过后复核两端创建时的素材和存档一致性，再推进合照选主角 T01、快速创建 T02。每批留下提交、测试范围、实测截图和未测项。没有实机证据的项目继续标为待验证。
