# Tufty 1.0 · macOS 体验与工程审查

2026 年 12 月 15 日 · Apple Silicon，macOS 27.2.1，Swift 6.4.2 · 只读审查，未修改原仓库、安装包或正式桌宠档案

**建议先处理保存可靠性、聊天清空和联动演示，再发下一版。** 日常创建、养成和跟随已经能连贯使用。最容易伤害信任的情况是软件明确告诉用户操作成功，实际结果却会在几秒后或下次启动时改变。最值得投入的新体验是让用户在合照里选对人，并让每只宠物在日常动作上体现个性。

## 测试范围与证据

- 直接运行 /Applications/Tufty.app 的 Build 171，用独立目录和系统企鹅图、Matplotlib 示例人像创建测试宠物。窗口由 App 自带的操作入口驱动，查看了向导、修图、详情、设置、分享、菜单、对话和动作画面。没有自动点击每个像素，也没有给系统新增权限。
- 本机代码副本来自干净的 d90b51e，与提交计数为 171 的 [be2b70c](https://github.com/KAYSON-source/deskpet/commit/be2b70ccac79a80cd514ee3119bcc658d7b964e5) 仅差文档。安装包内文案与该版对应。构建号与打包方式支持这个判断，未证明二进制逐字节一致。
- [主分支固定版本](https://github.com/KAYSON-source/deskpet/commit/e3278bf3155006b9672b91f27245af5d08a4db59) 相对上述提交新增 81 个提交。[对比记录](https://github.com/KAYSON-source/deskpet/compare/be2b70ccac79a80cd514ee3119bcc658d7b964e5...e3278bf3155006b9672b91f27245af5d08a4db59) 中没有 Mac Swift 源码或测试变更。取回 37 份改动过的共享 JSON，分别跑了两个版本的原有测试，再在副本加入额外测试和计时。
- 本地基线 **411/411**，主分支 **410/411**。后者同一个测试报两项断言，详见 15。首次精简拷贝漏带 site，补齐后基线通过。额外编写的 **10 个针对性测试全部复现下列异常**，不计入原测试的失败率。
- 安装版 14 组常规流程在最终采用的隔离条件下通过 **721 项检查**。聊天初跑有 2 条、跟随初跑有 1 条断言失败。清空测试日统计、停掉真实截图及复制监听并关闭截图采集后重跑均通过。多项条件同时改变，不能唯一归因。模拟崩溃重启和新增专项测试另列，不合并计数。
- 没有使用私人照片、真实日程、真实下载目录做样本。模型使用项目内置假模型，未拨打付费接口或验证真实 Apple 模型。未验证生产钥匙串、系统级快捷键冲突、真实通知授权、登录启动、外部分享送达、公证、Intel、Windows 或实体双屏。未对 29,052 行 Swift 逐行做形式化检查。下文标明实测、模拟和代码推断。

## 15 项有复现证据的问题

优先级按影响和触发条件综合排序。P1 建议发版前修，P2 在下一轮体验修复中处理，P3 适合跟随对应模块维护。源码链接固定到审查时的主分支。

### 01 · P1 · 清空聊天后，最后一条回复会回来

**应用副本、假模型。** 发送一句话，120 ms 后调用设置的清空操作，记录数由 1 变 0。再等 1.8 秒，文件里又出现 1 条宠物回复。假模型会在回复中复述输入，所以删除后的内容可能再次出现。没有观察到用户原消息整条恢复。

[Voice.swift L132](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/Voice.swift#L132) 只删磁盘记录。[Chat.swift L123](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/Chat.swift#L123) 在异步回复完成后重新读取并写入，[PetStore.swift L178](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/PetStore.swift#L178) 也吞掉删除错误。清空时取消所有相关任务，递增会话版本号，写回前检查版本与宠物 ID。删除失败时显示尚未清除的数量。验收要覆盖生成中、生成完、重启和删除失败，清空后下一次提示词不应包含旧内容。

### 02 · P1 · 修图写入失败，仍报告成功

**故障注入。** 将测试宠物的 body.png 替换为同名目录，触发素材更新。调用未抛错，算法版本仍由 2 升到 3。[Bitmap.swift L21](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/Bitmap.swift#L21) 忽略创建失败和 Finalize 的布尔结果。[PetStore.swift L232](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/PetStore.swift#L232) 继续写档案，[AppDelegate.swift L751](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/AppDelegate.swift#L751) 关闭编辑器并更新内存。重启若读不到素材，[AppDelegate.swift L366](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/AppDelegate.swift#L366) 会用默认团子代替。

让 PNG 写入抛错。将两张图、修图记录和档案作为同一版本写到临时目录，回读验证后再替换，保留上一版用于回退。失败应保持编辑器打开，重启仍能看到旧造型。导入流程 [PetStore.swift L212](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/PetStore.swift#L212) 已经有部分回读校验，可以共用。

### 03 · P1 · 一个错误字段会重置整份设置，隐藏状态也会解除

**安装版。** 仅把 autoHide 改成字符串，保留隐藏、clay、1.3 倍、韩语。启动后回读为显示、mist、1 倍、跟随系统。[Profiles.swift L121](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/Profiles.swift#L121) 的部分字段解码失败会整体抛错，[PetStore.swift L91](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/PetStore.swift#L91) 返回全套默认值，[AppDelegate.swift L136](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/AppDelegate.swift#L136) 启动后立即保存。

各字段独立解码，坏文件先保留副本。整份不可读时，优先用上一次成功保存的版本，恢复前保持隐藏并通过菜单栏提示。验证损坏字段和未来版本未知字段，尤其检查语言、联动开关和隐藏状态。

### 04 · P1 · 演示番茄钟会解除正在进行的免打扰

**应用副本。** 开始专注，确认计时器运行且存在 focus。点番茄钟演示，8.5 秒后计时器仍运行，focus 已被移除。[ComputerLinks.swift L93](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/ComputerLinks.swift#L93) 把模拟事件送进真实舞台，[Computer.swift L127](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/Computer.swift#L127) 在 8 秒后发送结束，[Computer.swift L332](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/Computer.swift#L332) 清除同一标记。

演示独立显示动作和气泡，不改真实状态。若共用状态机，让每个来源独立持有状态，结束时只移除自己的记录。测试演示期间真专注开始、暂停、结束、连续演示两次。电量、热度和打字也共用类似逻辑，建议一并测。

### 05 · P1 · 联动演示进入真实统计和聊天上下文

**应用副本。** 关闭截图和下载联动，计数均为 0。各演示一次后均为 1，voiceToday() 生成了“今天下载好了 1 个文件”和“今天截了 1 次图”。验证到本地提示词组装，未发送给外部模型。[Stage.swift L478](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetStage/Stage.swift#L478) 在派发前就计数，[Voice.swift L39](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/Voice.swift#L39) 读取，[ComputerLinks.swift L95](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/ComputerLinks.swift#L95) 还会重置其他事件的冷却。

区分真实、演示、自动测试三种来源。只有真实事件推进统计和冷却。演示使用局部状态，按钮说明“只预览动作，不计入今天”。另测真实批量下载，[LinkRules.swift L235](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetSensors/LinkRules.swift#L235) 把多个文件合成一次事件，而统计加 1。应明确统计单位并单独携带文件数。

### 06 · P2 · 切到第二只发消息，会中断第一只

**应用副本、假模型。** A 发言后 120 ms 切到 B 并发送，等待后 A 留下 1 条用户消息，B 有完整的 2 条。[Chat.swift L95](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/Chat.swift#L95) 取消全局唯一任务，[Chat.swift L146](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/Chat.swift#L146) 直接修改当前窗口等待状态。关闭聊天后继续回复的既有设计与跨宠物取消不一致。

按宠物 ID 管理任务和等待态，重新打开同一只应能看到生成进度。若产品决定仅允许一个请求，切换时明确提示停止上一条，并给 A 留下重试入口。取消后的已发生用量另行结算。

### 07 · P2 · 原图为符号链接时，创建成功但无法再修图

**安装版及单测。** 系统自带 Penguin.heic 是相对符号链接。首次引导 26 项全过，存档中的 source.img 却指向不存在的位置。普通文件对照可再次修图。[PetStore.swift L194](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/PetStore.swift#L194) 和 [PetStore.swift L337](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/PetStore.swift#L337) 复制了链接，[AppDelegate.swift L1133](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/AppDelegate.swift#L1133) 根据文件是否存在决定入口。

导入时读取选中的实际字节，保留格式和方向信息，验证副本能够独立解码。对旧档案提供“重新关联原图”。验收在移动或删除来源后重新打开编辑器。

### 08 · P2 · 创建失败会遗留头像和身体图片

**故障注入。** 照片分析完成后、保存前源文件不可读，创建抛错，但 pets 下保留一个含图片且没有 profile.json 的目录。[PetStore.swift L192](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/PetStore.swift#L192) 先写图片再拷原图，[PetStore.swift L105](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/PetStore.swift#L105) 列表跳过该目录。用户看不到也无法通过应用删除。

进入向导时保留受控临时副本。创建失败清理本次新建目录，已存在的历史残留只提供查看与恢复选项，避免误删手动备份。

### 09 · P2 · 旧版迁移失败重试会生成两只

**故障注入。** 用普通文件占住 legacy-backup 路径，第一次迁移在归档阶段失败，解除阻塞重试，列表里从一份旧素材生成了两只。[PetStore.swift L296](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/PetStore.swift#L296) 每次先生成新 UUID，归档在保存之后。

迁移写入固定来源标记和进度，重试优先继续归档。备份同名时保留原备份。对创建后、设置写入后、归档一半三个中断点分别验收。

### 10 · P2 · 同一份崩溃记录会跨重启反复提醒

**安装版，合成 .ips。** 注入一份时间尾数为 .56 的记录，三个独立进程都识别成新崩溃。设置只保留整秒，下一次比较时原始时间永远较新。[PetCore/Diagnostics.swift L84](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/Diagnostics.swift#L84)、[PetCore/Diagnostics.swift L140](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/Diagnostics.swift#L140)、[DeskPetApp/Diagnostics.swift L46](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/Diagnostics.swift#L46)、[PetStore.swift L343](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/PetStore.swift#L343)。

存最近已读报告的稳定 ID 和毫秒时间，兼容历史整秒值。验收一份记录仅提醒一次，同一秒的两份仍可识别。未人为制造系统崩溃，合成报告不会生成“马上故意崩一次”的前置日志，该条自测失败不算产品缺陷。

### 11 · P2 · 屏幕边缘有食物，宠物一直够不到

**物理层模拟。** 把食物中心拖到 x=5，默认比例从 x=200 追 600 帧，脚停在 x=40，始终没有 reachedFood。[Food.swift L56](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetStage/Food.swift#L56) 允许自由拖动，[PetBody.swift L136](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetStage/PetBody.swift#L136) 要求距离小于 24，[PetBody.swift L169](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetStage/PetBody.swift#L169) 又限制脚离边至少 40。

松手且未命中手喂时，将落点吸附到当前屏幕可达区。追逐目标按身体宽度和比例计算，持续无进展时重新选路。覆盖左右两边、70% 至 130% 和 Dock 侧置。

### 12 · P2 · 站在窗口顶上能隔空吃掉地面食物

**物理层模拟。** 脚在 y=350 的窗口，地面 y=0，食物与脚的 x 同为 300，下一帧发出了 reachedFood。[PetController.swift L419](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetStage/PetController.swift#L419) 只传 x，[PetBody.swift L136](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetStage/PetBody.swift#L136) 只算横向距离，[Stage.swift L435](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetStage/Stage.swift#L435) 也按 x 分配食物。

分配时加入屏幕、落地点和所在平台。优先同层，跨层先规划安全下落，再以嘴部或身体接触食物为准。直接拖到身上的手喂应继续立即生效。

### 13 · P2 · 跨屏窗口只能识别一侧的顶边

**几何模拟。** 两块并排的 1440 点显示器，窗口横跨 x=1200 至 1680，x=1300 可站，1560 不可站。[Platforms.swift L37](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetStage/Platforms.swift#L37) 用第一个相交屏幕裁剪后结束。逐屏求交、各自检查头部空间和遮挡，再按窗口 ID 合并同高度相邻片段。实体双屏还需覆盖负坐标、错位和拔插。

### 14 · P3 · 重复的活动 ID 会生成两个共用存档的角色

**应用副本。** 向 activePetIDs 写入同一 ID 两次，启动得到 2 个角色、1 个唯一 ID。[Profiles.swift L122](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/Profiles.swift#L122) 原样读取，[AppDelegate.swift L124](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/AppDelegate.swift#L124) 逐项放入。普通 UI 未发现会生成重复 ID 的路径。读入时保序去重，舞台添加时再校验，避免两个实例分别回写同一份状态。

### 15 · 工程回归 · 主分支语言测试失败

[LanguageTests.swift L49](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Tests/PetCoreTests/LanguageTests.swift#L49) 直接比较原始键名。韩语多出 diag.settings.links@windows、talk.on.detailOn@windows，英语多出 talk.on.detailOn@windows。[Tr.swift L108](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/Tr.swift#L108) 支持语言独立的平台覆盖。这是测试规则与文案组织方式不一致，不能据此判断 Mac 界面缺字。

分别用 mac、windows 解析三个语言表，比较实际生效的基础键和占位符。单独检查后缀是否合法、覆盖项是否有基础键。保留多余基础键的报错。CI 在共享 text 改动时也运行 Swift 测试。

## 仍需验证的代码风险

这些是从调用路径推导的风险，不计入上面的 15 项。

| 风险 | 依据与建议 |
|---|---|
| 自测目录判定有缺口，建议最先修 | [PetStore.swift L29](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/PetStore.swift#L29) 忽略空字符串，[PetStore.swift L52](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/PetStore.swift#L52) 却按环境变量是否存在判定。空值可能让修改型自测落到正式目录，而 [AppDelegate.swift L885](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/AppDelegate.swift#L885) 在测试模式会直接移除目录。未用正式数据尝试。用一个解析器同时返回根目录和运行模式，禁止空值、正式目录及解析链接后指向正式目录的测试路径。用注入的临时 home 验证。 |
| 测试模式隔离不完整 | [ComputerLinks.swift L26](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/ComputerLinks.swift#L26) 和 [ComputerLinks.swift L37](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/ComputerLinks.swift#L37) 仅在有 DATA_DIR 时提供假日历和假下载目录。只指定 SUPPORT_DIR 时有可能构造系统来源。统一从已解析的测试根目录创建替身。 |
| 后台重抠可能覆盖刚保存的手工结果 | [AppDelegate.swift L800](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/AppDelegate.swift#L800) 读取旧笔画后异步分析，回写时没比对修图版本。用源图摘要和编辑版本号校验，用户保存后旧任务自动作废。 |
| 造型修改可能在重启时消失 | [AppDelegate.swift L901](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/AppDelegate.swift#L901) 先改变舞台，再用 try? 写档案。复用相邻的装扮处理方式，失败提示并恢复上一个选项。 |
| 消费上限是按已入账金额判断 | [DeskPetApp/Voice.swift L15](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/Voice.swift#L15)、[Chat.swift L141](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/Chat.swift#L141)、[LineBooks.swift L102](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/LineBooks.swift#L102)。聊天、试用和写台词本可能同时开始。取消流时可能绕过已接收用量的记账。建议共用 actor 预留预算、结算已知用量，明确显示“估算”，用假模型并发测。未验证真实账单。 |
| 多文件分享容易遗漏 | [Share.swift L162](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/Share.swift#L162) 只取首个文件，[Share.swift L51](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/Share.swift#L51) 生成新分享时先删除整个临时分享目录。多选时提示仅支持单个或逐个确认。临时文件按请求管理，分享完成后或到期再清理。 |
| 自测容易受到真实桌面事件干扰 | [SelfTestChat.swift L164](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/SelfTestChat.swift#L164) 假定截图总数为一次。带截图运行时，历史计数或同时发生的截图也会被统计。改用计数差和可注入的事件源，测试截图输出到不被监听的位置。设置与发布自测里直接比对中文的断言要限定语言。 |

## 实测性能与优化顺序

### 常驻进程

安装版、相同企鹅素材。启动 3 秒后每秒采一次进程 CPU 和 RSS，共 12 次，表中为中位数。CPU 的 100% 约为一个逻辑核，RSS 是驻留内存。其他桌宠自测同时运行，动作有随机性。短样本只描述这台机器上的现象，不能推算耗电量、长时间泄漏或其他 Mac 的性能。

| 场景 | CPU | RSS |
|---|---:|---:|
| 桌面 1 只 | 2.0% | 122.1 MiB |
| 桌面 4 只 | 5.2% | 127.5 MiB |
| 4 只全部隐藏 | 0.0% | 123.3 MiB |

跟班内置基准测得无跟班 2.5%、坐着 2.3%、跑动 5.0%、睡眠 3.1%，跑动时平均每秒移动窗口 1.5 次。保留 [Stage.swift L216](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetStage/Stage.swift#L216) 隐藏时暂停帧回调、安静时降帧以及跟班窗口批量移动的设计。隐藏后内存保留可以换取快速恢复，单凭这个数字不能判定泄漏。

### 打开菜单与宠物列表

在 Debug 副本里直接计时 petInfos()，每组仅 1 只在桌面，其余收起，头像素材相同且为独立文件。首次调用后再取 40 次。计时不含 SwiftUI 绘制，首次调用也不能视为磁盘完全冷启动。

| 总数 | 首次 ms | 后续中位附近 ms | P95 ms |
|---:|---:|---:|---:|
| 1 | 0.77 | 0.23 | 0.33 |
| 10 | 8.63 | 0.88 | 1.01 |
| 50 | 42.68 | 3.16 | 3.63 |
| 100 | 74.31 | 6.19 | 6.72 |

1. **先改列表读盘。** [AppDelegate.swift L1122](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/AppDelegate.swift#L1122) 每次列目录、解档案和属性，[AppDelegate.swift L1152](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/DeskPetApp/AppDelegate.swift#L1152) 只需头像时仍加载头和身体。菜单每 0.5 秒，宠物页每 1 秒刷新。按 ID 缓存档案和缩略图，只更新在桌宠物的易变属性。后台按需解图，按修改事件失效。建议目标为 50 只时首次主线程工作少于 16 ms，热刷新 P95 小于 2 ms，再以 Release 复测。
2. **让社交行为按事件更新。** [Stage.swift L430](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetStage/Stage.swift#L430) 每帧为每只找同伴、食物及睡点，[Social.swift L90](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetStage/Social.swift#L90) 为每项重新扫描目标。先将竞争计数改为一次建表，食物落地、被拖走或吃掉时再分配，低频重新评估距离。给当前目标小幅优先权，避免两只中途反复换道。碰撞和拖拽仍逐帧更新。先在 10 只、20 份食物下测帧时间，再决定是否需要空间索引。
3. **统一时间基准。** [Stage.swift L345](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetStage/Stage.swift#L345) 把每帧 dt 限为 50 ms，[PetBrain.swift L209](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/PetBrain.swift#L209) 也用这段时间扣饱食。人工卡顿时物理限步合理，但养成时间可能变慢。用可注入时钟计算耗时，睡眠和隐藏继续沿用 [Stats.swift L29](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetCore/Stats.swift#L29)，避免重复扣减。
4. **降低重绘成本。** [CreateModel.swift L326](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetUI/CreateModel.swift#L326) 一次出图会为所有造型生成肖像。先显示当前造型，其余按可见性生成。快速拖动头框时只保留最新请求，把等待轮询换成可取消的 Task。复测连续拖动后立即保存，最后预览必须等于重开结果。

## 交互、算法和新功能

### 最值得先做的三个改动

**让用户在合照中点选主角。** [Matting.swift L50](https://github.com/KAYSON-source/deskpet/blob/e3278bf3155006b9672b91f27245af5d08a4db59/Sources/PetStudio/Matting.swift#L50) 目前取面积最大的脸，再取脸框中心一个像素对应的实例。选错时要靠笔刷擦掉别人。保留单人快速路径，多脸时在原图给每张脸加可点轮廓。按脸框内部多点投票选实例，结合脸部关键点和实例覆盖率，低置信度显示两个候选。没有人脸时允许点选前景对象。存归一化选择区域，模型版本更新后重新匹配。用遮挡、帽子、眼镜、逆光、多人贴脸和宠物照片组成授权测试集，记录选对率、手工笔画数和首次完成用时。

**把第一次创建缩短为一次确认。** 现有五步适合精修。自动结果可用时，先显示真实大小的桌宠，给“放到桌面”和“继续调整”两个操作。保留现有修图、头框、造型和性格页。人脸定位不可靠时默认展示纸片人，同时允许手动框头。企鹅自测中换装会出现整只企鹅架在短身体上的效果，建议明确提供“保留原样”。取消后可选择保留本机草稿，并能随时删除。

**让用户分清收起、隐藏和躲边。** 面板已有四个动作、鼠标跟班、全局显示、番茄钟和切宠区。建议在名字下显示位置，如“在主屏右边”“在跟随鼠标”“已收进宠物屋”。始终标明单只或全部。最后一只的“收起”目前变灰，提供原因和“隐藏全部”替代入口。多宠时在头像行末显示剩余数量或渐隐，键盘可左右切换。保留已有右键和快捷键。

### 下一轮可以直接拆成需求的体验建议

| 使用场景 | 具体改动 | 怎么验收 |
|---|---|---|
| 一边工作一边养宠 | 在现有全屏、会议和番茄钟规则上增加定时安静 30 分钟、直至会议结束、只保留紧急提醒。菜单显示当前原因和恢复条件 | 同时进入会议与专注，会议结束后仍保持专注免打扰 |
| 想聊两句 | 面板给选中宠物加小型聊天入口。生成时提供停止，失败保留重试。明确当前为内置台词、本机模型或云端 | 无密钥、离线、超限、换宠时能看清回复来源和是否会保存 |
| 使用朋友的照片 | 创建结束展示本机保留原图的原因，允许删除原图并说明之后不能重新抠图。分享前逐项展示即将带出的口头禅、例句和留言 | 导入包检查无源照片和聊天记录，例句可单独取消分享 |
| 让个性更明显 | 把性格落实为反应延迟、行动路线和主动接近偏好。亲密等级解锁专属小动作，例如熟悉后主动靠近、一起趴下。避免反复摸头刷满 | 同一触发在不同性格下可辨认，连续操作有递减收益，长时间离线无惩罚 |
| 多宠相处 | 记住最近的玩伴和争抢结果，允许指定某份食物的优先对象。自由投喂仍可争抢 | 一分钟内不重复同一对白，较慢或较饿的宠物不会长期吃不到 |
| 偏爱安静或有视觉敏感 | 接入系统减少动态效果，替代大幅弹跳和甩动。对主要动作、状态和灰色不可用项补 VoiceOver 说明，检查键盘焦点顺序 | 仅键盘可创建、切换、找回和隐藏，减少动态效果后状态仍清晰 |
| 希望陪伴有延续 | 做可关闭的本地纪念册，记录第一次见面、一起完成的专注和两只宠物第一次互动。默认不记录文件名、日程标题、截图或原始对话 | 用户可单独关闭和清空，演示事件不入册，离线可用 |

### 三语界面

[简体中文](zh-Hans.png) · [English](en.png) · [한국어](ko.png)。三张均来自基于主分支资源的实际菜单渲染，同一份测试档案，宠物名“桌宠 1”沿用创建时名称。英文 Cursor Buddy 的副说明换为两行，面板随之增高，在这组样本中未遮挡按钮。建议固定测试最长名称、跟随中、全局隐藏、番茄钟暂停和 5 只以上宠物。设置页可加分区跳转，在原授权行就地说明为何需要日历或下载访问，以及关闭后停止什么。

## 建议执行次序

1. 将自测目录解析、隔离和生产保护收敛到同一处。先让下面的回归测试进入独立测试分支，保留失败证据。
2. 修复 01–05，再统一处理 07–10 的文件与恢复逻辑。每个故障都做一次退出重启后的回读。
3. 修复 06、11–15，给系统事件加可控时钟和假数据源。发布检查同时覆盖三语和双平台文案规则。
4. 优先上线合照选择、快速创建和状态说明。按完成耗时与返工次数判断效果，之后再做长期养成。

## 回归测试交付

在临时检出中，将 TuftyAuditTests.swift 放进 Tests/PetCoreTests，将 TuftyStageAuditTests.swift 放进 Tests/PetStageTests。运行下列命令。当前代码会出现 7 个存储及状态失败、3 个舞台失败，合计 11 条断言。测试描述的是修复后的期望行为。若将修复放在更上层，例如松手时夹取食物坐标，应将对应测试改为覆盖该入口。

```sh
bash test.sh --filter 'Tufty(Audit|StageAudit)'
```

应用层的清空与切宠、演示、列表计时使用临时插入自测入口的探针。探针只改变测试步骤，沿用原业务实现。每组操作的输入、时序、读数和验收条件见正文。[测试明细](checks.md)
