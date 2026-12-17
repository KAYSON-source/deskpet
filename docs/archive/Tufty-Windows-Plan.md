# Tufty · Windows 与 Mac 对齐计划

2026-12-17　｜　负责人 Codex　｜　对照主线 [d88ee48](https://github.com/KAYSON-source/deskpet/commit/d88ee48)　｜　[Windows 执行单](https://github.com/KAYSON-source/deskpet/blob/d88ee48/WINDOWS_PLAN_2.md#4-codex-执行单) · [历史差异表](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/MAC_GAPS.md) · [产品任务书](https://github.com/KAYSON-source/deskpet/blob/d88ee48/TUFTY_TASKS.md)

**先解决用户找不到应用、开关没有生效却不知道原因的问题，再把 Mac 的照片预览体验带到 Windows。** 暂停扩展新造型，保留「奶油贴纸 + 轻液态玻璃」和已有照片桌宠。当前文档只安排后续开发，所有待办以测试通过和实机证据销项。

## 现在两端差在哪里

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

- **默认团子**　两端均有六套造型、十二种表情、十四组动作。Windows 已接入原生分层绘制、缓动、头像和造型存档。照片角色继续用独立的素材。参见 [P0-C 验收记录](https://github.com/KAYSON-source/deskpet/blob/d88ee48/WINDOWS_PLAN_2.md#dango-c) 和 [Windows 动作图](https://github.com/KAYSON-source/deskpet/blob/d88ee48/docs/design/dango-c/windows-actions.png)。
- **宠物管理**　新建时选造型、建好后换造型和装扮、人设编辑、贴纸面板、右键分享都已具备。新建时只选造型，装扮在详情里选，两端一致。
- **启动分流**　[LaunchRules](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/src/Tufty.Core/Launch.cs) 已区分主动打开、登录和导入。[现有自测](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/src/Tufty.App/ActionsSelfTestDango.cs) 覆盖部分重复启动与找回行为。保留首次引导、单实例和部分宠物躲边时的个人状态。
- **保留平台差异**　Windows 使用托盘、系统启动任务和原生菜单。番茄钟剩余时间可放在托盘提示里。Apple 本机模型、macOS 权限页和 DMG 不列入 Windows 缺陷。

## 如何分批实施

### P0-1 · 先让启动和找回可靠

1. 在 [TrayWindow.cs](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/src/Tufty.App/TrayWindow.cs) 和 [TuftyApp.cs](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/src/Tufty.App/TuftyApp.cs) 先注入通知图标更新失败。现有 `NIM_MODIFY` 失败时未清除 `added`，调用方在成功前就缓存了 `lastTrayTip`。同样的提示可能被跳过。这是源码风险，尚未认定为实际丢图标的唯一原因。
2. 只在成功后缓存。失败时复核注册、有限重试，复用已有 `TaskbarCreated` 逻辑。隐藏图标加斜线，保留提示。面板已显示但被遮挡或移出可用区域时重新定位，尊重用户的系统托盘折叠设置。
3. 在 [Packaged.cs](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/src/Tufty.App/Packaged.cs)、[LoginItem.cs](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/src/Tufty.App/LoginItem.cs) 和 [设置页](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/src/Tufty.UI/SettingsPage.cs) 共用启动结果。请求后回读系统状态，两处入口同步更新。可自行处理时给出系统设置路径，策略锁定时解释限制。
4. **通过条件**　冷启动和重复启动分别测正常、全隐藏、全躲边、部分躲边。重复打开只保留一个实例、一个托盘图标。登录保留隐藏，导入只走文件流程。模拟更新失败、系统拒绝与恢复，再在独立 Windows 环境验证真实登录、Explorer 重启、折叠托盘、混合 DPI 和拔屏。

### P0-2 · 把高清预览和保存拆开

1. 沿用 [StudioEditor](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/src/Tufty.App/StudioEditor.cs) 的素材快照，调整 [CreateModel](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/src/Tufty.UI/CreateModel.cs) 与 [CreatePage](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/src/Tufty.UI/CreatePage.cs)。合并连续笔刷请求，快速预览长边最多 512 像素，拖框裁已有小图。停顿 150 毫秒或松手后精修，同一头框复用已完成或在途的结果。
2. 新建和重修都接入全身照。现在新建注入了 `WizardPortrait`，重修入口只传造型，头框页主要显示头图。先出当前所需的一张，进入造型页再逐张补齐。已选纸片人时可用卫衣演示头框，保存仍保留纸片人。
3. 按照片、编辑版本和造型识别任务，关闭、换图、撤销后拒收过期结果。保存时锁定本次编辑和高清任务，取消无关缩略图。失败允许重试，禁止回写旧图。详见 [T07 技术执行单](https://github.com/KAYSON-source/deskpet/blob/d88ee48/WINDOWS_PLAN_2.md#t07)。
4. **通过条件**　同一路径换图、无脸图、100 次笔刷移动、连续改框 20 次立即保存、失败重试和关闭都进入自动回归。重开时核对编辑记录、高清尺寸和透明轮廓。Windows 同机新旧版交替三轮，每轮拖框 60 次，记录 P95、首张高清图和峰值内存。建议以处理 P95 低于 16.7 ms 为初始目标，不直接套用 Mac 的测量值。

### P0-3 · 操作反馈与读屏一起验收

- 对照 [Mac 反馈样式](https://github.com/KAYSON-source/deskpet/blob/d88ee48/Sources/PetUI/Feedback.swift)，复用 [WPF 组件](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/src/Tufty.UI/Components.cs) 和 [贴纸面板](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/src/Tufty.UI/StickerPanelView.cs) 已有触发器。先查四个快捷按钮、头像、分段和番茄钟，再查创建、详情、设置、分享与聊天。
- 移入立即着色，约 100 ms 完成。快捷按钮最多上移 2 DIP，按下约 55 ms 缩到 97%。固定命中区，拖出取消、禁用、窗口关闭不残留。关闭系统动画时保留静态描边和焦点。
- **通过条件**　用 UI Automation 读取状态，检查焦点、名称、选择和快捷键。中英韩分别核对，使用 Narrator 复核实际朗读。名字框的示例提示不能替代可访问名称。高对比度下选中与焦点仍可区分。

### P1 · 缩短操作路径，再统一外观

- **P1-1**　托盘子菜单复用 `SetLink`，与设置页双向同步。测试重启后状态、不可用项说明和取消操作。关于页区分开发版、普通安装与 MSIX，核对安装信息和诊断报告使用同一版本来源。
- **P1-2**　[设置页](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/src/Tufty.UI/SettingsPage.cs) 复用现有滚动定位，窄窗改用目录按钮。切换宽窄时不丢输入和滚动位置。[详情页](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/src/Tufty.UI/PetsPage.cs) 复用 `Sticker.Scenery`，六套造型、照片宠物和收起状态分别检查。验收浅深色、长文案及 100%、125%、150%、200% 缩放。

### P2 · 算法升级时再启用迁移

[Mac 抠图](https://github.com/KAYSON-source/deskpet/blob/d88ee48/Sources/PetStudio/Matting.swift) 的版本 3 与 [Windows 抠图](https://github.com/KAYSON-source/deskpet/blob/d88ee48/windows/src/Tufty.Studio/PhotoCutter.cs) 的版本 1 分属不同实现，不能按数字直接比较质量或触发覆盖。先准备旧档测试样本。下次 Windows 算法升级时，仅在本机有原图、来源可识别且满足迁移规则时重算。先验证新素材再替换，保留回退路径。无原图、导入包、手工编辑冲突和中途退出都要保持旧档可用。

## 验收和交付

|证据|本次确认范围|
|---|---|
|[主线 Windows CI](https://github.com/KAYSON-source/deskpet/actions/runs/50019515430)|Release 编译、姿势渲染通过。单测共 689 项，Core 317、Stage 204、UI 129、Studio 39，失败和跳过均为 0。P0-C 的 687 是早期记录。|
|[主线共享规则](https://github.com/KAYSON-source/deskpet/actions/runs/50019515429)|Mac 生成的中英韩共享答案与仓库一致。不能据此判断 Windows 实际画面与输入体验。|
|交接记录|Windows 动作自测 487 项通过来自交接说明。本次仅核对代码和已有 CI，未在 Windows 真机复跑。P0-C 记录的 450 帧属于渲染检查，单独计数。|

每批按 [同步流程](https://github.com/KAYSON-source/deskpet/blob/d88ee48/SYNC.md) 建独立分支。用 Mac 编写两端代码，GitHub Windows 运行器构建和回归，Windows 独立测试环境做实机验收。运行开发版前指定 `DESKPET_DATA_DIR` 指向测试副本。用 `--self-test-actions` 和授权样图覆盖创建流程，不模拟键鼠、不抢焦点、不读取真实档案、不调用付费模型。真实登录、策略和托盘场景仅在专用测试账户或虚拟机内操作。

**发布前还要复核**　真实双屏热插拔、高对比度、睡眠唤醒后长时间运行、MSIX 的系统启动任务与真实登录。P0-C 曾记录单只行走时单核占用从 5.87% 升到 9.18%，应在同机复测 1 只和多只、走动、休眠和全隐藏时的 CPU、内存和句柄趋势。若持续增长，先定位资源释放与重绘问题。

**下一阶段**　完成上述 P0 后，先复核两端创建时的素材和存档一致性，再推进合照选主角 T01、快速创建 T02。每批留下提交、测试范围、实测截图和未测项。没有实机证据的项目继续标为待验证。
