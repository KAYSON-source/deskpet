# Tufty 架构设计（以前叫 DeskPet）

第 0 阶段打地基时定下的结构，之后的阶段都沿用。「现在的问题」一节记的是 MVP 当时的情况。

## 现在的问题

MVP 的代码能跑，但有三个问题，会让后面越写越难：

1. **`PetController` 什么都管**：既决定"想干什么"（状态机、台词），又算"怎么动"（物理、躲边），还管窗口和鼠标。加一个新功能就要改这个 600 行的文件。
2. **只能养一只**：素材直接存在 `DeskPet/head.png`，属性（饱食度）只在内存里，关掉就没了。
3. **电脑联动是写死的**：用户空闲、深夜、吃文件都是在 update 里直接 if 判断，加一个联动要动核心逻辑。

## 拆分思路：大脑 / 身体 / 外表 / 感官

把一只桌宠想成一个小动物：

| 部分 | 负责 | 对应模块 |
|---|---|---|
| **大脑** | 我现在想干嘛？饿不饿？开不开心？该说什么？ | `PetCore` |
| **外表** | 长什么样、每个动作怎么摆 | `PetRender` |
| **身体** | 在屏幕上的位置、重力、走路、被拖、躲边 | `PetStage` |
| **感官** | 感知电脑上发生了什么（删文件、下载、电量……） | `PetSensors` |
| **造型师** | 把照片变成素材 | `PetStudio` |
| **App** | 菜单、主界面、设置，把上面的拼起来 | `DeskPetApp` |

## 模块和依赖

箭头 = "依赖于"。上层可以用下层，下层不知道上层存在。

```
                    DeskPetApp（可执行程序：菜单栏、SwiftUI 界面、组装）
                   /        |          \            \
            PetStage    PetSensors    PetStudio   PetVoice
           (窗口/物理)   (电脑联动)    (抠图)       (会说话)
              |    \        |            |           |
              |   PetRender |            |           |
              |   (骨骼动画) |            |           |
               \      |     |           /           /
                ----------- PetCore --------------
                (数据模型、大脑、属性、事件、存储；不依赖 AppKit 窗口)
```

### PetCore（最底层，纯逻辑，可单元测试）
- **数据模型**：`PetProfile`（id、名字、造型（身体模板 id）、性格、衣服和肤色、算法版本）、`CutoutEdits`（手动修图：每一笔 + 头部框，坐标都是相对照片的 0…1）、`PetStats`（饱食、亲密度、摸头 / 吃东西 / 吃文件次数）、`AppSettings`（自动躲边、桌面上有哪几只、关掉了哪些联动、是否隐藏、界面风格、桌宠大小 `PetSize`、提醒频率 `ReminderFrequency`、隐藏快捷键 `HotKeySpec` 和开关、是否看过新手介绍 `onboarded`；每一项读坏了只影响它自己）。开机自启由系统（`SMAppService`）记，不在设置文件里
  - 性格 `PetPersonality`：一组行为参数（溜达概率、发呆时长、说话概率、走路速度、躲边等待、亲密度倍数、打盹）+ 各自的台词。存档里认不出的性格按「随和」读
  - 不做心情、等级、经验（养成系统已取消）
- **大脑** `PetBrain`：状态机。输入"现在几点、鼠标在哪、发生了什么事件"，输出"意图"（走到哪、去躲边、说一句话、做个表情）。**不碰窗口**，所以可以用假时钟写测试
- **属性系统**：饱食随时间下降、离线期间按时间补算（有下限，不会关一晚上就饿死）
- **事件总线** `EventBus`：所有"发生了什么"统一成 `PetEvent`（被摸、被喂、吃了文件、用户回来了、深夜、下载完成、电量低……）
- **台词**：按场景分组（闲着、被摸、被戳、吃东西、饿了……）；闲着、被摸、被戳、吃东西这几组按性格不同（`PetPersonality`），其余共用。以后挪到 JSON
- **存储** `PetStore`：多桌宠目录结构 + 旧数据迁移
- **桌宠包** `PetPack`（第 5 阶段）：`.deskpet` 文件就是一段 JSON（`format`、`version`、名字造型颜色性格装扮、只含口头禅 / 风格 / 例句的人设、留言、base64 的头和全身 PNG）。读的时候先看大小（≤ 8 MB），图片必须是真 PNG、每边 16…2048 像素，每一项重新整理（名字一行 12 个字、颜色夹到 0…1、不认识的造型性格装扮退回默认）；版本比自己新的提示先更新。不带原照片、属性、聊天、台词本、设置。`PetProfile.origin` 记最早那只的 id（转发不变），导入时据此查重

### PetStudio（造型师）
- `Matting`：两步。`analyze` 读图、跑 Vision（前景实例挑人、人像分割精细档当粗蒙版、人脸关键点），再用 `MatteRefine` 精修，得到 `CutoutDraft`（原图、自动蒙版、人脸框和下巴轮廓）；`render(draft, edits)` 按手动修改出素材。`process` = 两步连起来、不修改
- `MatteRefine`：纯数值计算的蒙版精修。`colorMatte`：粗蒙版二值化后边界两侧一条带是不确定区，每个像素按附近确定的人 / 背景的平均色算 α =（I−B）·（F−B）/|F−B|²，颜色分不清的地方退回轻模糊的硬蒙版，再去淡影、只留和人连着的部分；`estimateForeground`：模糊融合法估计前景色，去掉发丝缝里透出的背景色；还有 `guidedFilter`、O(N) 的 `boxMean`。`MattingLab`（`--matting-lab`）并排比较各种做法
- `MaskPainter`：软边圆笔刷。一笔里取所有章的最大覆盖度、最后才作用一次，所以来回涂不会越涂越硬，拖着画和存档重放结果完全一样
- `CutoutEditor`：修图界面背后的编辑器（实现 PetCore 的 `CutoutEditing` 协议，界面层只认协议）：笔画、撤销 / 重做（「全部还原」也算一步）、头部框、预览、后台出图
- `ImageKit`（贴纸描边、取色）、`DefaultPet`
- 测试用合成图（不用任何真人照片）：读不了的文件、纯色图、浅色背景上的「小人」
- 只依赖 PetCore 的类型；输入一张照片，输出 `PetAssets`

### PetRender（外表）
- **身体模板库**（数据在 PetCore 的 `Bodies.swift`）：`PetStyle` 是造型 id（存档里的字符串，旧版的 `chibi` / `paper` 原样沿用，认不出的按卫衣显示、不改存档）；`BodyTemplate` = 名字 + 介绍 + 骨架 `BodySkeleton`（biped / cat / blob / paper）+ 衣服画法 `BodyOutfit` + 主色 / 点缀色从哪来 `BodyColor`（照片衣服色 / 照片色但黑白灰时用备用色 / 固定色）。界面、右键菜单、新建向导都遍历 `BodyCatalog.all`
- 每帧的 `RigState` 里有 `perched`（站在窗口顶上：坐下时腿垂下来）和 `variant`（同一个动作的第几种样子，大脑每次换动作时随机挑，用单独的随机数，不影响行为的可重复性）。打滚、侧躺用 `Figure`：头的轮廓（抠图里不透明的部分）+ 身子方块，转任何角度都把最低点放回地面；这时点击和摸头的范围也跟着转
- `PetRig` 协议，一副骨架一个实现：`ChibiRig`（Q版小人，卫衣 / 西装 / 校服共用一套动作，只是 `ChibiBodyPainter` 按衣服画法画得不一样）、`CatRig`（前爪、坐着的后腿、尾巴）、`MochiRig`（团子身 + 小圆手小圆脚，走路靠蹦）、`PaperRig`。`RigFactory` 按模板的骨架挑。以后的表情、装扮也加在这里
- 贴纸风部件（`Sticker.swift`）：所有带身体的造型共用——`StickerArt` 画「彩色本体 + 往外加粗一圈的白色底」，`StickerPart` 是一个部件的两张图层，`StickerBody` 把所有白色底放一组（带投影）垫在所有彩色部件下面，`HeadLayer` 是照片头。描边粗细、投影处处一致
- 表情：`PetAssets.face` / `bodyFace`（PetCore 的 `FaceFrames`，9 张和头图 / 全身照一样大的图；全身照的给纸片人）由 PetStudio 的 `FaceRig` 从头图做出来；PetStage 不认识 PetStudio，App 把它装进 `Stage.faceMaker`，`PetController` 拿到照片头后在后台调用、做好再 `setAssets`。每帧 `HeadLayer.express` 用 `Expression.pick(RigState)` 挑一张，只在换了的时候换图层内容。`RigState.talking`（说话时）、`blinkSeed`（几只错开眨眼）由 `PetController` 填
- 装扮：`PetProfile.outfit`（PetCore 的 `Outfit`：帽子 / 眼镜 / 脖子上的，各可空）→ `PetController.setOutfit` → `PetRig.setOutfit`。`FaceRig` 做表情图时顺便记下 `FaceAnchors`（两眼、下巴、脸宽），放在 `FaceFrames.anchors`；`AccessoryLayers` 挂在头图层（纸片人是照片图层）下面，`AccessoryFit` 用照片的透明度 + 定位点算位置，照片、表情图、装扮任何一样变了就重摆。界面里 `DPPetAction.setOutfit` 由 App 存档并应用
- Q版小人的身体由 `ChibiBodyPainter` 画：每个部件（身体、两条腿、手臂）只在换颜色时画一次，画成「白色贴纸底 + 彩色本体」两张图；之后每帧只由 Core Animation 转动、移动图层，不重画。所有白色底叠在彩色部件下面并带投影，所以描边是连成一整圈的
- 气泡（`Bubble`，样子由 `Bubble.style` 决定，App 按界面风格设置；外框是一笔画出来的圆角矩形 + 尖角）、粒子特效
- `Snapshot`：离屏渲染，用来做外观回归检查

### PetStage（身体 + 舞台）
- `PetBody`：位置、速度、重力、走路（打滚也按走路移动）、躲边定位、拖拽和甩出去、站在别的窗口顶上（`standingOn` 记窗口号：窗口挪了跟着挪，走出顶边 / 窗口没了就 `lostGround`）、跳到某个落脚点（`jump(to:)` 算抛物线）
- `Tagalong`（第 6 阶段「鼠标跟班」）：缩小的桌宠跟着指针怎么动。和 `PetBody` 一样是纯计算：每帧传进指针位置、按了什么（`PointerInput`）、各块屏幕的可用区域，算出位置、`TagPose`（跑 / 冲刺 / 帮忙搬 / 站 / 坐 / 趴 / 睡 / 晕）、一下子的动作（`TagAction`）、离地高度和事件。待在指针右下（靠边换边，回来有余量）；路线会挡住箭头尖就绕过去，指针撞上来就挤开，所以箭头尖永远露着；快到了匀减速刹住；跨屏幕离得远就直接出现
- `TagalongActor`：把跟班画出来。缩小的同一套骨骼放在一个永远点不到的窗口里（`TagalongPanel`，比桌宠窗口高一层），跟班的样子对应到骨骼现有的动作（跑 → 走路、坐 → 坐、帮忙搬 → 走路 + 头顶小纸箱、晕 → 晃 + 绕头转的星星……）。指针来自 `PointerSource`：真鼠标 `SystemPointer`（位置每帧读，按键用全局 + 本 App 监听，不用权限），自测换成编好的路线。**省电**：挪窗口很贵（每次都和窗口管理进程来回好几趟，每帧挪一次约多 8% CPU），所以窗口每边比跟班大 200 点，图层按屏幕坐标摆在 `world` 里，跟班快走出窗口才挪窗口、`world` 反着挪；跑起来每秒只挪一两次。舞台负责驱动它（`Stage.setTagalong`），藏起来时一起藏。头顶的气泡（`say`）跟着跟班走，靠离指针远的那边对齐，不挡箭头
- 谁当跟班：`Stage.setFollower(_:)` 让桌面上的某只去当（`PetController.startFollowing`：桌面窗口收起来，大脑照常走——会饿、会念叨，身子在看不见的地方照常走，不读鼠标不画；说的话、冒的 emoji 转到跟班身上），新的跟班从它在桌面上的位置出发跑向指针（`Tagalong.place`）。关掉时从跟班的位置掉回桌面（`stopFollowing`）。跟班不参加几只之间的事（分食物、打招呼、挨着睡），投喂直接喂到嘴里，「叫回来」「全部躲到边上」不管它。电脑联动不派它；桌面上只剩它时在它旁边说一句（`Happening.tagalongLine`）。全部隐藏、全屏（不管「全屏时安静」开没开）、开视频会议时跟班先不露面（`tagalongPaused`）。设置里记着 `tagalongOn` / `tagalongID` / `tagalongSize`，启动时恢复
- `Platforms.swift`：`PlatformFinder` 从 `CGWindowList` 读普通窗口的位置（不需要权限），纯函数 `platforms(from:areas:headroom:)` 算出能站的顶边（减去被前面窗口挡住的部分、太窄的、离菜单栏太近放不下桌宠的），可以单元测试。`Stage` 按「在窗口上玩」开关定时读，传给每只桌宠
- `PetWindow`：透明窗口、点击穿透、文件拖放
- `PetController` = 一只桌宠在桌面上的组装件 = Brain + Body + Rig + Window（原计划叫 PetActor）
- `Stage`：管理屏幕上的**所有**桌宠和食物（多只同时在桌面上）
- `Social.swift`：几只之间的规则，全是纯函数。`Stage` 每帧把每只的样子（`SocialPet`：位置、身宽、站在哪个地面、状态）交给它：`assignFood` 分食物（各吃各的、不够就抢，`racing` 标出谁在抢）、`sleepSpot` 找挨着睡的位置、`waitsForBuddy` 你离开时谁先睡；一秒五次 `meetings` 看谁碰到谁，调两只的 `meet`（先打招呼的 / 晚 0.7 秒回应的）。大脑那边只是 `BrainInput` 多了 `sleepSpot` / `racing` / `waitForBuddy`，`WalkGoal` 多了 `.snuggle(x)`，加上 `meet` / `lostFood` 两个方法
  - 帧率：每帧回调最多 60 帧（120Hz 屏上也不跑满）；每帧结束看一眼是不是全部「安静」（`PetController.isCalm`：站着 / 睡着 / 躲边、身子不在动、鼠标不在 120pt 以内；且地上没有食物），安静就降到 30 帧，否则回到 60。窗口位置没变就不 `setFrameOrigin`
  - 每帧回调挂在一块屏幕上：接 / 拔显示器、改分辨率时重新挂，跑到已经不存在的屏幕上的桌宠叫回主屏幕
  - Mac 睡眠：停每帧回调，属性冻住；醒来按离线补算（和 App 关着时一样）
  - 隐藏期间不把事件交给桌宠，但记住「你离开 / 回来了」，显示时补上

### PetSensors（感官）
- 每个联动是一个独立的 `Sensor`：声明自己需要什么权限、能不能开关，检测到事情就往 EventBus 发事件
- 第 0 阶段先把现有的两个搬过来：`IdleSensor`（用户离开 / 回来）、`LateNightSensor`（深夜还在用电脑）
- 拖文件给它吃**不是**感官：那是对某一只桌宠的直接互动（只有被拖到的那只会吃），所以仍然直接调用那只的大脑；感官发的是"所有桌宠都该知道"的事
- 每个感官的判断规则写成纯逻辑的小结构（`IdleTracker`、`LateNightRule`），可以单独测试；Sensor 本身只负责定时读系统状态
- 以后加联动 = 新写一个 Sensor 文件，核心代码不用动
- **电脑联动**（第 3 阶段）：感官发 `PetEvent.computer(Happening)`，事件带内容（文件名、会议标题……）。舞台**不是**广播给每只，而是交给 `Dispatcher`（纯规则，`PetCore/Computer.swift`）决定派谁：只派一只（离鼠标最近、有空、醒着）还是大家一起（错开时间、台词不重样），加上冷却和免打扰（`QuietState`：全屏、开会、专注）。派到的那只调 `PetBrain.perform(_:cue:)`。真的感官是 `LinkSensor`（`PetSensors/LinkSensors.swift`），由 `LinkHub` 按设置里每项联动的开关启停；判断「算不算一回事」的规则（持续多久算热、哪些 App 算会议……）单独放在 `LinkRules.swift`，只吃读数、吐 `Happening`，可以直接单元测试。番茄钟不是感官，是 App 自己的计时器：规则在 `PetCore/Pomodoro.swift`（只吃「现在几点」、吐 `focusStarted` / `breakStarted` / `focusEnded`），状态存在 `AppSettings.pomodoro`，每秒的表和菜单入口在 `DeskPetApp/PomodoroClock.swift`。要系统权限的感官（「下载」文件夹、日历）实现 `PermissionedSensor`：设置里打开时 `LinkHub.requestAndEnable` 先问系统、拿到了才启动，被拒了 `blocked`，设置页给「去系统设置」；数据副本运行时 `downloadsFolder()` 返回副本里的假文件夹、`calendarSource()` 返回假日程（`FakeCalendarSource`），绝不碰真的「下载」和日历。打字节奏（`TypingSensor`）只读系统的按键计数器（`CGEventSource.counterForEventType`，只有次数），自测把 `counter` 换成假的
- 道具（扇子、牌子、文件、书、键盘）：大脑只说「现在拿着什么」（`PetBrain.prop`），`PropLayers`（`PetRender/Props.swift`）画出来、挂到骨骼上；`RigState.holding` 让骨骼摆出拿着的姿势。每副骨架可以自己改拿在哪（`PetRig.propSpot`）

### PetVoice（会说话，第 4 阶段）
- 依赖 PetCore。纯规则（用哪档、价格、记账 `VoiceLedger`、拼发出去的文字 `VoicePrompt`、设置 `VoiceSettings`）放在 `PetCore/Voice.swift`，不碰网络，可以直接单元测试
- 一张「嘴」= `VoiceEngine` 协议：给人设（system）和聊天记录，吐 `AsyncThrowingStream<VoiceEvent>`（一小段一小段的字 + 用量）。三种：
  - `ClaudeVoiceEngine`：Swift 没有官方 SDK，`URLSession` 直接调 `POST /v1/messages`（流式），请求体用 `effort: low`、顶层 `cache_control`，Opus / Sonnet 带服务端 `fallbacks`；`ClaudeStreamParser` 一行一行读 SSE，只要文字和用量，被拒（`refusal`）就报错、半句作废
  - `AppleVoiceEngine`：macOS 26 的 FoundationModels，本机生成；`AppleVoice.status()` 给设置页说明能不能用
  - `FakeVoiceEngine`：固定回答，测试副本一律用它，绝不调用真的 API
- API Key 只在系统钥匙串（`KeychainKeyStore`，服务名 `local.deskpet.app.claude-api-key`）；条目的说明里存头尾（`sk-ant-…1a2b`），设置页只读说明，不读 Key 本身，打开设置页不会弹授权框。测试副本用 `MemoryKeyStore`
- 聊天（4.3）：纯规则在 `PetCore/Chat.swift`（`ChatLog` 聊天记录、`DayTally` 今天的小事几次、`ChatFallback` 内置回答）；大脑 `startListening` / `stopListening`（站着听、不插嘴）；`PetController.listen` 时大脑自己想说的话不出气泡；输入框 `DPChatWindow`（PetUI，`.nonactivatingPanel`，能打字但不抢别的 App）；App 这边 `DeskPetApp/Chat.swift` 挑嘴、流式出字、记账、出错退回内置。双击由 `Stage.chatOpener` 交给 App，今天的小事由 `Stage.onTally` 报给 App 存进 `AppSettings.today`
- 事件台词本（4.4）：纯规则在 `PetCore/LineBook.swift`（`LineKey` 14 种事、`LinePlaceholder` 占位符、`LineBook.parse/clean/pick`、`LineBookPrompt`）；`VoiceEngine.write` 一次写完（Claude 带 `output_config.format` JSON Schema）；大脑 `lineBook` 有就从里面挑（`PetEffect.sayAsIs`，控制器原样说、不加口头禅），没有就内置；App 这边 `DeskPetApp/LineBooks.swift` 管什么时候写、存（每只 `lines.json`）、装到桌宠身上
- App 这边在 `DeskPetApp/Voice.swift`：`voiceEngine()` 按设置挑嘴（没 Key、到上限、本机模型不能用都返回原因），`voiceSystem(for:)` 按每只的名字、性格、人设拼 system，`voiceToday()` 只放时间和次数；设置页「试一试」「看看会发什么」走这里

### PetUI（界面，SwiftUI）
- **设计基础** `DP`（`Theme.swift`）：颜色（每个都有浅色 / 深色两套，`DPColor`）、字体、间距、圆角、阴影。页面里不写死颜色、字号和尺寸（特殊字号用 `DP.text(size, weight)`）
- **字体** `DPFonts`：英文数字用系统字体的衬线 / 圆体，中文接上同风格的宋体 / 圆体（系统自己的 `.serif` / `.rounded` 对中文不起作用）。圆体没装就请系统下载，下好后界面自动刷新
- **风格** `DPTheme`：一套风格 = 颜色 + 标题 / 正文字体风格 + 圆角倍数，共 5 套。`DPThemeStore.shared` 是唯一的切换入口：改 `DP.theme`，通知 App 保存（`AppSettings.themeID`）；窗口根视图加 `.dpThemedRoot()`，换风格时整页重建
- **玻璃** `dpGlass`：macOS 26 以上用液态玻璃（玻璃本身不染色，上面铺一层半透明纸面色，任何壁纸上字都清楚；纸面色不能当 tint，液态玻璃会把 tint 的色相放大）；macOS 14–15 自动换成磨砂玻璃 + 高光描边；离屏截图时换成不透明纸面
- **组件**：按钮（主要 / 次要 / 文字 / 危险）、圆形图标按钮、卡片、玻璃面板、属性条、状态标签、头像、设置行、开关、键帽、快捷操作方块
- **页面**：「界面样板」（`DesignSamplePage`，开发用，`--open-ui-sample` 打开）、**菜单栏面板**（`MenuPanel.swift`）、**我的桌宠**（`PetsPage.swift`）、**创建向导**（`CreatePage.swift`）、**设置**（`SettingsPage.swift`）、**新手介绍**（`OnboardingPage.swift`）
- **设置**：`DPSettingsModel` 持有一份 `DPSettingsState`（App 每次改完重新拼一份填回来，以真实结果为准，比如快捷键注册失败），界面只发 `DPSettingsAction`，由 App 的 `performSetting`（`SettingsBridge.swift`）执行。录快捷键用只看本 App 窗口的本地按键监听（`DPHotKeyRecorder` 把按键翻译成 `HotKeySpec`），录的时候 App 先放开旧的全局快捷键
- **桌宠信息** `DPPetInfo`（`PetInfo.swift`）：界面需要的一只桌宠的全部信息（名字、头像、属性、状态、造型、小档案、来的那天），由 App 填好传进来。亲密等级 `DPBond` 只是把亲密度换个说法（每 20 点一级），不另外存
- **菜单栏面板**：`DPMenuModel`（桌宠列表、选中哪只、是否全部隐藏）+ `DPMenuPanel`（SwiftUI 界面）+ `DPMenuPanelWindow`（无边框、不抢焦点的 `NSPanel`）
  - 界面不直接做事：每个按钮发一个 `DPPetAction`（投喂、哄睡、放到桌面上、改名、删除……，面板和我的桌宠共用），由 App 的 `perform` 执行，执行完把新的 `DPPetInfo` 列表 `update` 回来
  - 选中的那只跨刷新保持（按 id 找）；它被删了就退回第一只在桌面上的。面板该显示什么（全部隐藏 / 收起来的 / 正常按钮）是纯函数 `DPMenuModel.body(for:concealed:)`，有单元测试
  - 窗口：系统窗口阴影是直角的，所以关掉、改由 SwiftUI 画阴影（四周留 22pt 透明边）；内容变了高度跟着变，顶边不动；点外面（全局 + 本地鼠标监听）或 Esc 关闭。点菜单栏图标关面板时全局监听会先触发，用 `justAutoClosed` 防止马上又打开
- **我的桌宠**：`DPPetsModel`（桌宠列表、正在看哪只的详情）+ `DPPetsPage`（卡片墙 / 详情两页，切换带滑动）+ `DPPetsWindow`（普通窗口，关掉不销毁，位置自动记住）
  - 和面板同一套：按钮发 `DPPetAction`，App 做完 `update`。正在看的那只被删了自动回卡片墙
  - 全身照由 App 传一个函数进来（`portrait(id, 造型)`），App 用 `PetRender.Portrait` 渲染一帧站着的样子，按「id + 造型」缓存；换了素材、删除时清掉
  - 规则都是纯函数，有单元测试：名字整理 `cleanName`、能不能收起 `canPutAway`、标题下那行 `summary`、亲密等级、认识第几天（按日历日算）
  - Esc 返回用的是一个看不见的 `.cancelAction` 快捷键按钮，只在不改名时挂上（改名时 Esc 只取消改名）
- 只依赖 PetCore；桌宠信息通过 `DPPetInfo` 传进来，界面层不直接读写存储
- 颜色对比度有单元测试：正文 ≥ 7:1、次要文字和按钮文字 ≥ 4.5:1（WCAG AA）、点缀的淡灰字 ≥ 3:1，浅色深色都测
- 注意：这台电脑只有命令行工具，新 SDK 的 `@State` 是宏、编译不了，用 `@ViewState`（同样效果）代替；迁移到 Xcode 后可以换回

### DeskPetApp（组装）
- `main`、`AppDelegate`、菜单栏、全局快捷键（`GlobalHotKey`，⌃⌥P 隐藏 / 显示）
- 菜单栏图标：系统爪印符号 `pawprint.fill` 做成模板图（深色 / 浅色菜单栏由系统上色，桌宠藏起来时变淡）；左键开关面板；右键 / ⌃ 单击临时挂上老菜单再 `performClick`，菜单关了再摘掉（挂着的话左键也会弹菜单）
- App 图标（`AppIconFlat`，2026-12-08 起）：平面风格「探头」——一个圆头从桌边探出来，头顶一根呆毛，两只眼睛是镂空的；白底黑标，几乎纯色，没有高光细节（新版 macOS 会自己加玻璃质感）。参数化（头宽、露出多少、桌边、眼睛、呆毛），`--render-peek-sheet` 出几版对比，`chosen` 是现在用的那版。以前的写实风格方案还在 `AppIconArt`（Core Graphics 画在 1024 画布上，824 连续圆角方块 + 投影，团子的头用 `DefaultPet.drawHead`）。投影按输出像素换算，小尺寸按像素数重画而不是缩小。`--render-iconset` 出 iconset，`make_icon.sh` 用 iconutil 打成 `Resources/AppIcon.icns`，`build_app.sh` 拷进包里并写 `CFBundleIconFile`
- `MainMenu`：屏幕顶上不显示的主菜单（菜单栏小工具没有自己的菜单栏），但窗口里的 ⌘C / ⌘V / ⌘A / ⌘Z / ⌘W / ⌘Q 要靠它
- 改名：存档案，桌面上的那只同时改名并说一句；换造型：桌面上的马上换，收起来的只改档案
- `SelfTest`（`--self-test-pets`）：直接给 `perform` 发和按钮一样的动作，再查存档、桌面、界面状态，逐项打印。不模拟鼠标键盘（用户可能正在用电脑，模拟的按键会打到别的 App 里），只能在数据副本上跑
- `SelfTestCreate`（`--self-test-create --photo <照片>`）：同样的思路走新建向导：笔刷、拖框都直接调 `DPCreateModel` 的方法
- `SelfTestSettings`（`--self-test-settings`）：设置页每一项直接调 `DPSettingsModel`；测试副本不注册 ⌃⌥P，只用一个没人用的组合（⌃⌥⇧⌘F19）试一下真正的注册和占用检测
- `SelfTestOnboarding`（`--self-test-onboarding --photo <照片>`，空数据目录）：模拟第一次打开，直接调 `DPOnboardingModel` 的翻页 / 跳过 / 选照片，接着走完新建向导
- 自测都带看门狗（`SelfTestWatchdog`）：输出逐行刷新；120 秒（`DESKPET_SELFTEST_TIMEOUT` 可改）没结束就把调用栈存到临时目录再退出（退出码 3），不会一直挂着；数据副本上遇到 Objective-C 异常直接崩溃（`NSApplicationCrashOnExceptions`），不让 AppKit 吞掉后带着半截状态继续跑。`--self-test-create` 没有 `--photo` 时直接报错退出
- 新手介绍（`Onboarding.swift`）：启动时 `AppSettings.needsOnboarding`（没看过 + 没有桌宠）才弹；`DPOnboardingModel` 只管翻页，选好照片 / 跳过交给 App 的闭包，App 记 `onboarded` 并打开新建向导；拖照片和新建向导共用 `DPPhotoDrop`
- 新建向导：`DPCreateModel`（PetUI）管步骤和界面状态，抠图通过 App 传进来的 `analyze` 闭包拿到 `CutoutEditing`，全身照通过 `portrait` 闭包；走完交回 `DPNewPet`，App 存档、放上桌面。重新修图是同一个向导的 `.edit` 模式

## 一帧里发生了什么

```
Sensors ──事件──▶ EventBus ──▶ PetBrain（决定意图）──▶ PetBody（执行：走/跳/躲）
                                    │                        │
                                    └──── 状态 + 表情 ────▶ PetRig（画出来）
```

## 存储结构（迁移后）

```
~/Library/Application Support/Tufty/（改名前是 DeskPet/，第一次打开时整个复制过来）
├── settings.json             # 全局设置
└── pets/
    └── <uuid>/
        ├── profile.json      # 名字、风格、性格、颜色、算法版本
        ├── stats.json        # 饱食、亲密度、各种次数、上次更新时间
        ├── source.img        # 原图（本机保存，用于重新修图、算法升级后重新抠图）
        ├── edits.json        # 手动修图（没修过就没有这个文件）
        ├── head.png
        └── body.png
```

`profile.json` 里的 `origin`：从桌宠包导入的才有（最早那只的 id）。导入的没有 `source.img`，所以不能「调整抠图」、算法升级也不重抠。

第一次启动新版时，自动把旧的 `head.png / body.png / config.json` 迁移成第一只桌宠。

## 第 0 阶段分步（每步一个提交，推到 GitHub）

| 步骤 | 内容 | 怎么验证 |
|---|---|---|
| 0.1 | git + GitHub 私密仓库 | ✅ |
| 0.2 | 拆成 5 个 target，只搬文件不改行为（`PetSensors` 在 0.5 有内容时再建，SwiftPM 不允许空模块） | ✅ 拆分前后的渲染图和抠图结果逐字节一致 |
| 0.3 | 数据模型 + `PetStore` + 旧数据迁移 | ✅ 11 个单元测试；在真实数据副本上验证迁移 |
| 0.4 | 从 `PetController` 拆出 `PetBrain` / `PetBody` | ✅ 43 个新单元测试（大脑 29 个用假时钟 + 固定随机种子，身体 14 个）；渲染图逐字节一致 |
| 0.5 | `EventBus` + 把现有联动改成 Sensor | ✅ 大脑不再直接读空闲时间和钟点，改成收事件；菜单里可以单独开关每项联动；新增 9 个测试（规则、总线、开关） |
| 0.6 | `Stage` 支持多只桌宠同时在桌面 | ✅ 在数据副本上同时放 3 只，确认 3 个窗口按间隔排开；旧的单只设置自动转换；新增 3 个测试 |
| 0.7 | 属性存盘 + 离线补算 + 开机自启 | ✅ 10 个新测试（离线 8 小时饿到 20 为止、不会被补高、时钟回拨不变……）；在数据副本上验证启动时补算、每 30 秒自动存盘 |
