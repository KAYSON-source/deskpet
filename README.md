# DeskPet 桌宠（macOS MVP）

把朋友的照片变成桌面宠物。抠图全部在本机用 Apple Vision 完成，照片不会上传。

## 运行

```bash
./build_app.sh          # 生成 build/DeskPet.app
open build/DeskPet.app
```

需要 macOS 14+。菜单栏出现 🐾 即运行成功。

## 玩法

| 操作 | 效果 |
|---|---|
| 菜单栏 🐾 / 右键桌宠 → 上传朋友照片 | 自动抠图，新建一只桌宠 |
| **⌃⌥P**（任何时候）/ 菜单 → 隐藏桌宠 | 全部桌宠和食物一下子消失，只剩菜单栏的 🐾（变淡）；再按一次就回来。藏着时不动、不说话、不占 CPU，饿得和关掉 App 时一样慢；重启后依然藏着 |
| 菜单栏 🐾 → 桌面上的桌宠 | 勾选好几只，同时在桌面上玩（它们会抢食物） |
| 右键某一只 | 单独给它换造型（A 大头Q版 / B 纸片人）、投喂、哄睡、收起、删除（移到废纸篓） |
| 菜单栏 🐾 → 风格 | 换界面风格：陶土（默认）/ 奶糖 / 抹茶 / 雾蓝 / 樱花。界面和对话气泡一起变，重启后记住 |
| 鼠标在它头上来回滑 | 摸头，冒爱心 |
| 拖起来 / 甩出去 | 有重力、会弹、落地会被压扁 |
| 拖着往屏幕边上一甩 / 在边上松手 | 飞过去吸附在边上（甩到多高就贴在多高），缩进去只露半个头 |
| 单击 | 戳它一下 |
| 菜单 → 投喂 | 掉下食物，它会自己走过去吃；也可以把食物拖到它身上亲手喂 |
| 把 Finder 里的文件拖到它身上 | 吃掉文件（移到废纸篓，可以找回） |
| 3 分钟不碰电脑 | 自动睡觉，你一动就醒 |
| 凌晨 0–5 点 | 催你睡觉 |
| 菜单 → 开机自动启动 | 登录 Mac 后自动出现（第一次可能要在系统设置 → 登录项里允许） |
| 菜单 → 电脑联动 | 单独开关每一项联动（离开时睡觉、深夜催睡） |
| 25 秒不理它 | 躲到屏幕侧边只露半个头，鼠标靠近会探头 |

## 代码结构

按模块拆分，设计思路见 [ARCHITECTURE.md](ARCHITECTURE.md)。依赖只能从上往下：

| 模块 | 内容 |
|---|---|
| `PetCore` | 数据模型、存储、位图读写、**大脑** `PetBrain`（状态机、饱食度、台词）（最底层，不依赖界面框架） |
| `PetStudio` | 抠图：`Matting`（Vision 抠图 + 沿下巴裁头）、`ImageKit`（贴纸描边、取色）、`DefaultPet` |
| `PetRender` | 外表：`ChibiRig`（A）、`PaperRig`（B）、气泡、emoji、`SheetRenderer` |
| `PetStage` | **舞台** `Stage`（桌面上所有桌宠和食物）、**身体** `PetBody`（重力、走路、躲边定位、拖拽和甩）、`PetController`（把大脑、身体、外表、窗口连起来）、透明窗口、食物 |
| `PetSensors` | 感官：`IdleSensor`（你离开 / 回来）、`LateNightSensor`（深夜），通过 `EventBus` 把事件发给桌宠 |
| `PetUI` | 界面（SwiftUI）：设计基础（颜色、字体、间距）、5 套界面风格、液态玻璃 / 磨砂玻璃、组件库、界面样板页 |
| `DeskPetApp` | 菜单栏、全局快捷键、组装、调试命令 |

## 数据

存在 `~/Library/Application Support/DeskPet/`：`settings.json` + 每只桌宠一个文件夹 `pets/<id>/`（档案、属性 `stats.json`、图片、原图）。属性每 30 秒、退出时、Mac 睡眠前保存；App 关着、隐藏着或者 Mac 睡着的时候它也会慢慢饿（每小时 25），但最多饿到 20。旧版数据会在第一次启动时自动迁移，旧文件备份在 `legacy-backup/`。

## 开发

```bash
./test.sh                                              # 单元测试（存储、大脑、身体物理、舞台、联动、Q版身体、气泡、抠图、界面风格和对比度）
.build/debug/DeskPet --snapshot <目录> [--photo <照片>]   # 不开窗口，把各个动作渲染成 sheet.png
DESKPET_DATA_DIR=<目录> .build/debug/DeskPet --list-pets  # 在指定数据目录上迁移并列出所有桌宠
.build/debug/DeskPet --ui-sample <目录>                 # 不开窗口，把界面样板页渲染成 ui-light.png / ui-dark.png（玻璃换成纸面）
.build/debug/DeskPet --open-ui-sample [light|dark] [frosted]   # 启动并直接打开界面样板窗口（真玻璃效果）
.build/debug/DeskPet --style-preview <主题> [light|dark]        # 只开一张某个风格的预览卡片（不保存）
.build/debug/DeskPet --switch-theme <主题>                       # 3 秒后换风格（和菜单里选一样，会保存）
```

用 `DESKPET_DATA_DIR` 调试时不会注册全局快捷键 ⌃⌥P，免得和正在用的 DeskPet 抢。

菜单栏 🐾 → **风格** 可以换界面风格（陶土 / 奶糖 / 抹茶 / 雾蓝 / 樱花），桌宠的对话气泡也会跟着变，重启后记住。

菜单栏 🐾 → **界面样板…** 可以看新界面的颜色、字体、组件，能切换风格、浅色 / 深色、液态玻璃 / 旧系统效果。
