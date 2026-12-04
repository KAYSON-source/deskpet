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
| 菜单栏 🐾 / 右键桌宠 → 上传朋友照片 | 自动抠图，生成桌宠 |
| 菜单 → A 大头Q版 / B 纸片人 | 切换风格 |
| 鼠标在它头上来回滑 | 摸头，冒爱心 |
| 拖起来 / 甩出去 | 有重力、会弹、落地会被压扁 |
| 单击 | 戳它一下 |
| 菜单 → 投喂 | 掉下食物，它会自己走过去吃；也可以把食物拖到它身上亲手喂 |
| 把 Finder 里的文件拖到它身上 | 吃掉文件（移到废纸篓，可以找回） |
| 3 分钟不碰电脑 | 自动睡觉，你一动就醒 |
| 凌晨 0–5 点 | 催你睡觉 |

## 代码结构

| 文件 | 内容 |
|---|---|
| `Matting.swift` | Vision 抠图 + 人脸定位 + 取衣服颜色和肤色 |
| `ImageKit.swift` | 裁边、缩放、白色贴纸描边 |
| `Rigs.swift` | `ChibiRig`（A：照片头 + 程序画的身体）、`PaperRig`（B：整张抠图做挤压拉伸） |
| `PetController.swift` | 状态机、物理、摸头、拖拽、喂食、吃文件 |
| `PetView.swift` | 透明窗口、气泡、粒子特效、文件拖放 |
| `Food.swift` | 食物小窗口 |
| `Storage.swift` | 存到 `~/Library/Application Support/DeskPet/` |

调试：`.build/debug/DeskPet --snapshot <目录> [--photo <照片>]` 不开窗口，直接把两种风格的各个动作渲染成 `sheet.png`。
