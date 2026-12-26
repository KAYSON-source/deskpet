<p align="center">
  <img src="docs/design/readme/hero.png" width="100%" alt="Tufty · 让照片里的朋友，住进桌面。支持 macOS 和 Windows">
</p>

<p align="center">
  <strong>一张照片，六种造型。没有照片？团子已经在等你了。</strong><br>
  A little desktop companion for macOS and Windows. Start with Tufty or bring a photo.
</p>

<p align="center">
  <a href="https://github.com/KAYSON-source/deskpet/releases/download/windows-v1.0.2-preview.1/Tufty-1.0.2-preview.1-Windows-x64-Setup.exe"><img width="184" src="docs/design/readme/windows.svg" alt="Windows 下载 · x64 EXE 安装版"></a>
  <a href="https://github.com/KAYSON-source/deskpet/releases/download/macos-v1.0-build435/Tufty-1.0-build435-macOS.dmg"><img width="184" src="docs/design/readme/mac.svg" alt="macOS 下载 · 通用 DMG"></a>
  <a href="https://github.com/KAYSON-source/deskpet/releases/download/windows-v1.0.2-preview.1/Tufty-1.0.2-preview.1-Windows-x64-Portable.zip"><img width="184" src="docs/design/readme/portable.svg" alt="便携版下载 · Windows x64 ZIP"></a>
  <a href="https://github.com/KAYSON-source/deskpet/releases/download/windows-v1.0.0-rc1/Tufty-1.0.1-preview.1-Windows-x64.msix"><img width="184" src="docs/design/readme/msix.svg" alt="Windows MSIX 下载 · 上一版，未签名，仅供部署测试"></a>
</p>

<p align="center">
  <a href="#快速开始">安装说明</a> · <a href="#造型">六种造型</a> · <a href="#玩法">桌面玩法</a> · <a href="#开发">开发指南</a>
</p>

## 快速开始

**Tufty 公开预览 · Windows 1.0.2-preview.1 / macOS 1.0 Build 435** · 请先备份已有存档。遇到系统拦截时，请保留安全防护。

**[Windows 版本说明与校验](https://github.com/KAYSON-source/deskpet/releases/tag/windows-v1.0.2-preview.1)** · Windows 10 22H2 或 Windows 11，x64。三个包均未签名。

- **EXE 安装版** · 退出 Tufty 后运行安装程序，安装到当前用户目录，默认创建桌面和开始菜单快捷方式。
- **ZIP 便携版** · 想直接试用，选这个。完整解压后运行 `Tufty.exe`，无需另装 .NET。EXE 和 ZIP 默认共用 `%LOCALAPPDATA%\Tufty` 存档，请勿同时运行。
- **MSIX 部署测试包** · 仍是上一版 1.0.1-preview.1，仅供部署测试，无法常规双击安装。

**[macOS 安装与校验](https://github.com/KAYSON-source/deskpet/releases/tag/macos-v1.0-build435)** · macOS 14 起，支持 Apple 芯片和 Intel。打开 DMG，将 Tufty 拖入「应用程序」。本版使用本地签名，未经 Apple 公证，系统可能阻止打开。

第一次打开，试着摸摸团子的头，或者把它拖到窗口边上。点菜单栏或系统托盘里的**爪印**，就能投喂、聊天、哄睡。找不到它时，再次打开 Tufty 就能唤出面板。

## 造型

点 **新建一只**，选一张照片，修整轮廓、调整头框，再挑一套衣服、起个名字。下面六只都来自同一张合成示例照。

[![同一张示例照生成的卫衣、西装、校服、猫猫、团子和纸片人](docs/design/readme/looks.png)](docs/qa/photo-d-stress/after/sheet.png)

卫衣会借用照片里衣服的颜色，纸片人保留原来的穿搭。想换个样子，打开宠物详情就能重新选择。

<details>
<summary>查看六种造型的配色细节</summary>

| 造型 | 样子 | 颜色 |
|---|---|---|
| 卫衣 | 大头 + 圆滚滚的小卫衣（口袋、帽绳） | 取自照片里的衣服 |
| 西装 | 小西装、白衬衫、领带、皮鞋 | 外套藏青；领带取自照片（照片衣服是黑白灰时用红色） |
| 校服 | 蓝白运动校服（肩膀色块、拉链、裤子侧边白条、小白鞋） | 固定蓝白 |
| 猫猫 | 正面坐着的橘猫身子、白爪子、会摇的尾巴 | 固定橘猫 |
| 团子 | 没有手脚的软团子，一蹦一蹦地走 | 按照片衣服的色相挑一种粉彩色（樱花粉、柠檬、抹茶、天蓝、薰衣草、糯米白） |
| 纸片人 | 整个人一张纸片，一弹一弹 | 照片原样 |

</details>

**不用照片也可以玩。** 默认团子会伸懒腰、打盹，还会在你拖动它时晃晃手脚。

<p align="center">
  <img src="docs/design/dango-c/motion.gif" width="100%" alt="团子的六个造型动作演示，上排为卫衣、西装和校服，下排为猫猫、团子和纸片人">
</p>

<p align="center">
  <a href="docs/design/dango-c/looks.png">静态造型</a> · <a href="docs/design/dango-c/faces.png">十二种表情</a> · <a href="docs/design/dango-c/windows-actions.png">Windows 动作图鉴</a>
</p>

## 玩法

<p align="center">
  <img width="36%" src="docs/design/mac-panel-light.png" alt="Mac 菜单栏面板，查看状态、投喂、聊天和开启番茄钟">　<img width="57%" src="docs/qa/mac-hybrid/pets.png" alt="Mac 我的桌宠卡片墙，分别管理六只桌宠">
</p>

<p align="center">
  macOS · <a href="docs/qa/mac-hybrid/detail.png">宠物详情</a> · <a href="docs/qa/mac-hybrid/create.png">创建向导</a> · <a href="docs/qa/mac-hybrid/settings.png">设置</a>
</p>

| 想做什么 | 试试这样做 |
| --- | --- |
| 让它跟着鼠标 | 选中一只，切到「跟班」。指针停下，它也会在旁边坐下。 |
| 只留下喜欢的几只 | 在「我的桌宠」里逐只选择。误收起来时，5 秒内可以撤销。 |
| 把它叫回另一块屏幕 | 打开「找到它」，选目标显示器，或让它回到指针附近。 |
| 陪你专注一会儿 | 在面板开启 25 分钟番茄钟。还可以让桌宠在全屏时保持安静。 |

**Windows · 浅色与深色**

[![Windows 宠物详情页的浅色与深色界面](docs/design/windows/pets-detail.png)](docs/design/windows/pets-detail.png)

<p align="center">
  <a href="docs/design/windows/panel-all.png">托盘面板</a> · <a href="docs/design/windows/pets-stored.png">收起状态</a> · <a href="docs/design/windows/settings-default.png">设置</a>
</p>

<details>
<summary>macOS 完整操作表与快捷键</summary>

| 操作 | 效果 |
|---|---|
| 单击菜单栏的爪印图标 | 看位置、饱食与亲密度。点「投喂」「聊天」「哄睡 / 叫醒」「找到它」操作当前宠物。下方分别切换这只的跟班模式和全部宠物的可见性。点头像切宠，超过四只时点「+数量」选择其余宠物。点外面或按 Esc 关闭。 |
| 面板右上角网格 / 点面板里的头像和名字 | 打开「我的桌宠」：所有桌宠的卡片墙，点一张看详情——改名、换造型、亲密等级、认识第几天、小档案、放上桌面 / 收起、删除。Esc 返回，⌘W 关窗口 |
| 面板里右键顶部或底部头像 | 默认小团子可以「换成朋友」。其他桌宠可以放到桌面上 / 收起、换造型（卫衣 / 西装 / 校服 / 猫猫 / 团子 / 纸片人）、删除（收起来的也能删） |
| 右键（或 ⌃ 单击）菜单栏的爪印 | 打开完整菜单 |
| 面板「新建一只」/ 右键桌宠 → 上传朋友照片 | 自动抠图，新建一只桌宠 |
| **⌃⌥P**（任何时候）/ 面板、我的桌宠、右键菜单里的「显示 \| 隐藏」 | 全部桌宠和食物一下子消失，菜单栏的爪印变成带斜线的眼睛；再按一次就回来。藏着时不动、不说话、暂停动画，饿得和关掉 App 时一样慢；登录自启动时保留隐藏状态 |
| 双击 Tufty 应用图标 | 正在运行时打开控制面板。全部隐藏时会恢复显示，全部躲在屏幕边时也会出来。菜单栏图标不可见时，面板会在当前屏幕顶部打开 |
| 面板头像 → 放到桌面上 / 右键菜单栏爪印 → 桌面上的桌宠 | 好几只同时在桌面上玩（它们会抢食物） |
| 右键某一只 | 单独给它换造型（卫衣 / 西装 / 校服 / 猫猫 / 团子 / 纸片人）、投喂、哄睡、收起、删除（移到废纸篓） |
| 面板右上角 ⚙ / ⌘, → 设置 | 风格（雾蓝（默认）/ 陶土 / 奶糖 / 抹茶 / 樱花）、桌宠大小、自动躲边、在窗口上玩、提醒频率、每项电脑联动、隐藏快捷键、开机自启，改了马上生效 |
| 第一次打开 | 团子打招呼，弹出 3 页新手介绍，最后一页直接选照片做第一只；想再看：右键菜单栏爪印 → 新手介绍… |
| 鼠标在它头上来回滑 | 摸头，冒爱心 |
| 拖起来 / 甩出去 | 有重力、会弹、落地会被压扁 |
| 拖着往屏幕边上一甩 / 在边上松手 | 飞过去吸附在边上（甩到多高就贴在多高），缩进去只露半个头 |
| 单击 | 戳它一下 |
| 面板 → 投喂 | 掉下食物，它会自己走过去吃；也可以把食物拖到它身上亲手喂 |
| 把 Finder 里的文件拖到它身上 | 吃掉文件（移到废纸篓，可以找回） |
| 3 分钟不碰电脑 | 自动睡觉，你一动就醒 |
| 凌晨 0–5 点 | 催你睡觉 |
| 25 秒不理它 | 躲到屏幕侧边只露半个头，鼠标靠近会探头 |
| 闲着的时候 | 自己坐下、趴着、打滚、伸懒腰（看性格：慵懒的爱趴，活泼的爱滚）；睡醒先伸个懒腰 |
| 别的窗口顶上 | 会跳上去走走、坐在边上晃腿，走过头就掉下来；拖着它放到窗口顶上也行；窗口挪了它跟着走。设置 → 桌宠行为「在窗口上玩」可以关（只读窗口位置，不需要权限） |
| 右键某一只 → 当鼠标跟班（或菜单栏爪印 → 鼠标跟班、面板「在桌面 \| 跟鼠标」、设置 → 鼠标跟班） | 它缩小到三分之一左右跟着鼠标跑（设置里可以选小 / 中 / 大）：停下坐在指针旁边，停久了趴下、睡着；单击蹦、双击转圈、右键歪头，拖东西时帮忙搬，晃指针会晕。点不到、不挡箭头；全屏、开视频会议、隐藏全部时先不跟。右键别的桌宠「让「某某」回到桌面」或菜单栏「不要跟班」就掉回桌面。重启后还记得 |

</details>

## 语言与隐私

- 界面支持**简体中文、English、한국어**。
- 照片抠图在本机完成。原图保存在本地，方便以后重新修整。
- 使用可选的联网 AI 聊天时，对话内容会发送给你配置的服务。日常桌宠互动无需配置 AI。

## 开发

<p align="center">
  <a href="https://github.com/KAYSON-source/deskpet/releases"><img src="https://img.shields.io/badge/Tufty-1.0%20preview-ffdf9c?labelColor=273e57" alt="Tufty 1.0 公开预览"></a>
  <a href="https://github.com/KAYSON-source/deskpet/actions/workflows/windows.yml"><img src="https://github.com/KAYSON-source/deskpet/actions/workflows/windows.yml/badge.svg?branch=main" alt="Windows 构建与测试"></a>
  <a href="https://github.com/KAYSON-source/deskpet/actions/workflows/windows-ui.yml"><img src="https://github.com/KAYSON-source/deskpet/actions/workflows/windows-ui.yml/badge.svg?branch=main" alt="Windows 界面与动作"></a>
  <a href="https://github.com/KAYSON-source/deskpet/actions/workflows/shared-answers.yml"><img src="https://github.com/KAYSON-source/deskpet/actions/workflows/shared-answers.yml/badge.svg?branch=main" alt="Mac 跨平台规则校验"></a>
</p>

在仓库根目录执行对应平台的命令。

<a id="mac-build"></a>

### macOS 14 及以上

安装 Xcode 命令行工具后运行以下命令。生成的应用留在本地构建目录，已有安装保持不变。

```bash
DESKPET_NO_INSTALL=1 ./build_app.sh
open build/Tufty.app
```

<details>
<summary>macOS 安装、打包与签名说明</summary>

```bash
./build_app.sh          # 生成 build/Tufty.app，并装一份到 /Applications/Tufty.app（改名前装的 DeskPet.app 挪到废纸篓）
open /Applications/Tufty.app
LC_ALL=C ./make_dmg.sh           # 出安装包 build/Tufty-1.0.dmg（拖到「应用程序」的那种；通用版，Apple 芯片和 Intel 都能跑）
```

只要 build/ 里那份、不装到「应用程序」：`DESKPET_NO_INSTALL=1 ./build_app.sh`。

需要 macOS 14+。菜单栏出现爪印图标即运行成功。

应用标识为 `io.github.kayson-source.tufty`。本地构建优先使用本机签名证书，缺少证书时使用临时签名。其他 Mac 可能会拦截未经 Apple 公证的安装包。

</details>

<a id="win-build"></a>

### Windows 10 22H2 或 Windows 11 · x64

安装 .NET 10 SDK 后，在 PowerShell 中运行以下命令。

```powershell
dotnet build windows/Tufty.slnx -c Release
dotnet run --project windows/src/Tufty.App/Tufty.App.csproj -c Release
```

### 项目资料

[架构设计](ARCHITECTURE.md) · [Windows 源码](windows/src) · [双端对齐记录](WINDOWS_PARITY.md) · [三语资源](text/README.md) · [验收记录](docs/qa)

<details>
<summary>macOS 源码模块</summary>

按模块拆分，设计思路见 [ARCHITECTURE.md](ARCHITECTURE.md)。依赖只能从上往下：

| 模块 | 内容 |
|---|---|
| `PetCore` | 数据模型、存储、位图读写、**大脑** `PetBrain`（状态机、饱食度、台词）（最底层，不依赖界面框架） |
| `PetStudio` | 抠图：`Matting`（Vision 找人 + `MatteRefine` 按颜色精修头发边缘、去背景色 + 沿下巴裁头，分成「分析」和「按手动修改出图」两步）、`CutoutEditor` / `MaskPainter`（修图笔刷、撤销、头部框）、`FaceRig`（在头图上找眼睛和嘴，变形出眨眼、张嘴的表情图）、`ImageKit`（贴纸描边、取色）、`DefaultPet` |
| `PetRender` | 外表：每副骨架一个 rig——`ChibiRig`（Q版小人：卫衣 / 西装 / 校服）、`CatRig`（猫猫）、`MochiRig`（团子）、`PaperRig`（纸片人），共用的贴纸风部件 `Sticker`、`Expression`（什么状态什么表情、眨眼节奏）、气泡、emoji、`SheetRenderer`、`Portrait`（界面里的全身照）、`Accessories`（装扮：贴纸风的帽子 / 眼镜 / 脖子上的，`AccessoryFit` 按照片上的眼睛、下巴和头的轮廓算戴在哪） |
| `PetStage` | **舞台** `Stage`（桌面上所有桌宠和食物）、**身体** `PetBody`（重力、走路、躲边定位、拖拽和甩）、`PetController`（把大脑、身体、外表、窗口连起来）、`Social`（几只之间：碰到打招呼、分食物 / 抢食物、挨着睡）、透明窗口、食物 |
| `PetSensors` | 感官：`IdleSensor`（你离开 / 回来）、`LateNightSensor`（深夜），通过 `EventBus` 把事件发给桌宠 |
| `PetUI` | 界面（SwiftUI）：设计基础（颜色、字体、间距）、5 套界面风格、液态玻璃 / 磨砂玻璃、组件库、菜单栏面板、「我的桌宠」、新建向导、设置、新手介绍、界面样板页（开发用） |
| `DeskPetApp` | 可执行程序 Tufty：菜单栏、全局快捷键、组装、「关于 Tufty」、安装包窗口布局、调试命令 |

</details>

<details>
<summary>macOS 存档、迁移与诊断</summary>


存在 `~/Library/Application Support/Tufty/`：`settings.json` + 每只桌宠一个文件夹 `pets/<id>/`（档案、属性 `stats.json`、图片、原图）。属性每 30 秒、退出时、Mac 睡眠前保存；App 关着、隐藏着或者 Mac 睡着的时候它也会慢慢饿（每小时 25），但最多饿到 20。旧版数据会在第一次启动时自动迁移，旧文件备份在 `legacy-backup/`。

文字：给用户看的文字都在 `text/zh-Hans/*.json`（Mac 和 Windows 共用，格式见 `text/README.md`），代码里用 `Tr.s("键")` 取，不直接写中文。

出问题时：运行记录在 `Tufty/logs/tufty.log`；崩溃用系统自己写的记录；菜单「导出诊断报告…」存成文本文件（名字、用户名都换掉）。

改名搬家：第一次以 Tufty 打开时，`Tufty/` 还没有、`DeskPet/` 在，就把 `DeskPet/` 整个复制成 `Tufty/`（先复制到临时文件夹，完整了再改名）；`DeskPet/` 原样留着当备份。复制失败就继续用 `DeskPet/`，下次再试。桌宠包也改成 `.tufty`，以前的 `.deskpet` 照样能打开。

</details>

<details>
<summary>展开 macOS 开发、自测和诊断命令</summary>

```bash
./test.sh                                              # 单元测试（存储、大脑、身体物理、窗口顶边、舞台、联动、各造型的动作、气泡、抠图、界面风格和对比度）
.build/debug/Tufty --snapshot <目录> [--photo <照片>]   # 不开窗口，把每种造型的各个动作渲染成 sheet.png（一行一种），actions.png 是坐 / 坐在窗口边上 / 两种趴 / 打滚 / 伸懒腰，palettes.png 是颜色取自照片的造型在 8 种衣服颜色下的样子
.build/debug/Tufty --list-platforms                   # 列出现在屏幕上的普通窗口和能站的顶边
.build/debug/Tufty --matting-lab <照片> <目录>          # 同一张照片：旧抠图、几种候选和现在用的并排比较（头部放大贴在深色 / 洋红 / 青色底上），外加整张粗蒙版
.build/debug/Tufty --render-icon <目录> [head|headCream|photo|paw|peek]   # 画以前那几种 App 图标方案（1024 + 各尺寸），用来比较
.build/debug/Tufty --render-peek-sheet <目录>   # 平面风格「探头」的几版变化对比图 + 深色程序坞效果
DESKPET_DATA_DIR=<目录> .build/debug/Tufty --list-pets  # 在指定数据目录上迁移并列出所有桌宠
.build/debug/Tufty --ui-sample <目录>                 # 不开窗口，把界面样板页渲染成 ui-light.png / ui-dark.png（玻璃换成纸面）
.build/debug/Tufty --open-ui-sample [light|dark] [frosted]   # 启动并直接打开界面样板窗口（真玻璃效果）
.build/debug/Tufty --style-preview <主题> [light|dark]        # 只开一张某个风格的预览卡片（不保存）
.build/debug/Tufty --switch-theme <主题>                       # 3 秒后换风格（和菜单里选一样，会保存）
.build/debug/Tufty --open-menu-panel [light|dark] [主题]      # 1 秒后弹出菜单栏面板（截图检查用，风格不保存）
.build/debug/Tufty --open-pets [light|dark] [主题] [detail|stored]   # 1 秒后打开「我的桌宠」（detail / stored：直接进第一只 / 第一只收起来的详情），准备好后打印 READY <窗口号>
DESKPET_DATA_DIR=<副本> .build/debug/Tufty --self-test-pets [--shots <目录>]   # 自测：自动走一遍「我的桌宠」的操作，逐项打印 ✅ / ❌（会改数据，只能用副本）
DESKPET_DATA_DIR=<副本> .build/debug/Tufty --self-test-create --photo <照片> [--shots <目录>]   # 自测：新建向导、重新修图、取消、换性格
DESKPET_DATA_DIR=<副本> .build/debug/Tufty --self-test-settings [--shots <目录>]   # 自测：设置页每一项都改一遍
DESKPET_DATA_DIR=<副本> .build/debug/Tufty --self-test-actions [--shots <目录>]   # 自测：开一个不抢焦点的假窗口，掉上去、坐着晃腿、跟着窗口挪、走下去、跳回去、窗口关掉、设置关掉
DESKPET_DATA_DIR=<副本> .build/debug/Tufty --self-test-tagalong [--shots <目录>]   # 自测：鼠标跟班的各种姿势（编好的指针路线，不动真鼠标）、CPU
DESKPET_DATA_DIR=<副本> .build/debug/Tufty --self-test-follow [--shots <目录>]，再跑一次加 --phase 2   # 自测：鼠标跟班的开关和入口；第 2 次是重启以后
DESKPET_DATA_DIR=<副本> .build/debug/Tufty --self-test-diagnostics --phase 1，然后 --crash-for-test，再 --phase 2、--phase 3   # 自测：出问题时（真的崩一次、发现、提醒、导出诊断报告、名字都换掉）
.build/debug/Tufty --render-site-art <目录>   # 下载页（site/）用的团子姿势图，透明底
DESKPET_SUPPORT_DIR=<假的应用支持文件夹> build/Tufty.app/Contents/MacOS/Tufty --self-test-release [--shots <目录>]，再跑一次加 --phase 2   # 自测：发布前整理（App 包、加固运行时、日历权限声明、改名搬家、关于、桌宠包）。假文件夹里放一份旧的 DeskPet/ 数据
DESKPET_DATA_DIR=<副本> .build/debug/Tufty --open-settings [light|dark] [主题] [appearance|behavior|links|hotKey|general] [record]   # 打开设置页滚到某一块，准备好后打印 READY <窗口号>
DESKPET_DATA_DIR=<空目录> .build/debug/Tufty --self-test-onboarding --photo <照片> [--shots <目录>]   # 自测：第一次打开的介绍、跳过、再打开、选照片做出第一只
DESKPET_DATA_DIR=<副本> .build/debug/Tufty --open-onboarding [light|dark] [主题] [page=1|2|3]   # 打开新手介绍某一页，准备好后打印 READY <窗口号>
# 自测超过 120 秒没结束会存下调用栈并以退出码 3 退出；DESKPET_SELFTEST_TIMEOUT=<秒> 可改。参数要分开传（zsh 里别用没加引号的 $变量 拼参数）
# DESKPET_LOG_FPS=1：每 5 秒打印实际帧率、安静帧比例和各只的状态（查耗电用）
DESKPET_DATA_DIR=<副本> .build/debug/Tufty --open-create <照片> [light|dark] [主题] [photo|touchUp|head|outfit|identity] [min]   # 打开向导走到某一步（截图检查用；min = 最小窗口），准备好后打印 READY <窗口号>
```

用 `DESKPET_DATA_DIR` 调试时不会注册全局快捷键 ⌃⌥P，免得和正在用的 DeskPet 抢；打开的窗口和面板也不抢焦点（只放到最前面，键盘还在你正在用的 App 里），删除的桌宠直接删、不进废纸篓。

设置 → 外观可以换界面风格（雾蓝（默认）/ 陶土 / 奶糖 / 抹茶 / 樱花），桌宠的对话气泡也会跟着变，重启后记住。

界面样板页（颜色、字体、组件，能切风格、浅色 / 深色、液态玻璃 / 旧系统效果）是开发用的，不在菜单里，用 `--open-ui-sample` 打开。

</details>
