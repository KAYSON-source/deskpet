# Windows 多宠物管理复查 · 暂缓 P0 放行

依据 [产品代码 1d4a262](https://github.com/KAYSON-source/deskpet/commit/1d4a26265a7ead5e60ba05d4a21febad3e61deb0) 和 [验收报告 b2b15c7](https://github.com/KAYSON-source/deskpet/blob/b2b15c7937cdf57faf0814132f1fd8f81b93fc6f/docs/qa/windows-pet-manager-20261217-022c3e.md)。两提交之间只有文档变化。复核 [Windows CI](https://github.com/KAYSON-source/deskpet/actions/runs/50070816535) 与 [Windows UI CI](https://github.com/KAYSON-source/deskpet/actions/runs/50070816615) 均成功。715 项单测和 470 项动作结果来自 Windows 端。本次在 Mac 上静态审查，并使用 .NET 10 单独复现坐标问题。

## 1 · 指针在上下屏交界时选错显示器，已复现

[RecallTarget.cs](https://github.com/KAYSON-source/deskpet/blob/1d4a26265a7ead5e60ba05d4a21febad3e61deb0/windows/src/Tufty.Stage/RecallTarget.cs#L8-L12) 以 Frame.Contains 判断指针归属。[Geometry.cs](https://github.com/KAYSON-source/deskpet/blob/1d4a26265a7ead5e60ba05d4a21febad3e61deb0/windows/src/Tufty.Stage/Geometry.cs#L29-L39) 取反 Y 后，矩形的上边对应 MaxY。Windows 光标像素应满足 MinY < y ≤ MaxY。通用 Contains 正好包含另一端。

- 用原版 RecallTarget、Geometry、ScreenInfo、POINT、RECT 运行附带的 [复现程序](boundary.cs.txt)。主屏左上为 (0,0)，上屏左上为 (0,-1080)，均 1920 × 1080，无任务栏。主屏发起，指针 X=400，上屏 DPI 取 96、120、144、192。
- 每次测 Y=-1080、-1079、-1、0、1、1079。原版 16/24。-1080 漏掉上屏，回退到主屏。0 错归上屏。四档 DPI 各错两次。
- 只在指针命中测试将 X 限定为左闭右开，Y 限定为下开上闭，隔离对照 24/24。建议提取只供指针像素使用的判断，别全局替换物理碰撞的 Contains。也可在 Windows 原生坐标里判断。加入上下屏、左右屏、缺屏、负坐标和任务栏回归。原来的指定屏 → 发起屏 → 指针屏 → 首个可用屏顺序、空屏保护、工作区和缩放换算保持。
- 这组测试仅验证解析函数，不能替代真实 HMONITOR、DPI 切换及拔屏验证。未改 Windows 分支。

## 2 · 全隐藏后从托盘更换跟班，会改写组合且无法撤销

静态路径见 [TuftyApp.cs 托盘跟班入口](https://github.com/KAYSON-source/deskpet/blob/1d4a26265a7ead5e60ba05d4a21febad3e61deb0/windows/src/Tufty.App/TuftyApp.cs#L768-L791) 和 [派发](https://github.com/KAYSON-source/deskpet/blob/1d4a26265a7ead5e60ba05d4a21febad3e61deb0/windows/src/Tufty.App/TuftyApp.cs#L866-L869)。A、B 在桌面，B 跟随，C 已收起。暂时全隐藏后，从托盘改选 A 跟随。现有分支先 Choose({A}) 再 SaveDesk，B 被收起，且没有通过 ChangeDesk 建立新撤销项。旧记录被清除。尚未真人点击。

建议保持当前只显示 A 的行为，将这次改变成员的操作作为整体提供一次撤销。恢复时应回到 A、B 全隐藏且 B 为跟班，之后恢复显示不得带出 C。普通可见状态只换跟班时继续让旧撤销失效，保留现有 ActionsSelfTest 第 731 行断言。Mac 也有同类路径，双方确认语义后一起验证。

## 3 · 显示条和“放回”文案与实际结果不符

- [PetsPage.cs 145–176](https://github.com/KAYSON-source/deskpet/blob/1d4a26265a7ead5e60ba05d4a21febad3e61deb0/windows/src/Tufty.UI/PetsPage.cs#L145-L176) 部分在桌面时标题仍显示全部。建议按全隐藏、部分在桌面、全部在桌面三种状态选择标题。核对 1/3、3/3、暂停与恢复。
- [StickerPanelView.cs 300–311](https://github.com/KAYSON-source/deskpet/blob/1d4a26265a7ead5e60ba05d4a21febad3e61deb0/windows/src/Tufty.UI/StickerPanelView.cs#L300-L311) 在全隐藏时仍为 C 提供「放到桌面上」，提示会和其他宠物一起玩。[PutOnDesk](https://github.com/KAYSON-source/deskpet/blob/1d4a26265a7ead5e60ba05d4a21febad3e61deb0/windows/src/Tufty.App/TuftyApp.cs#L451-L456) 实际只显示 C。建议此时只保留「只显示这只」与「恢复之前的组合」两个不同入口，同查卡片、详情、右键和三语文案。

## 其余逻辑

- [成员与撤销](https://github.com/KAYSON-source/deskpet/blob/1d4a26265a7ead5e60ba05d4a21febad3e61deb0/windows/src/Tufty.App/DesktopSelection.cs) 先比对名单、可见组合与隐藏标志，再核对目标。空选保留组合，取消与关窗丢弃草稿。新增成员、移除成员、恢复跟班之后再解除隐藏。
- 常规撤销以单调时钟严格小于五秒、现状匹配为前提，先消费记录再恢复。删除、外部换组、普通跟班变化使旧记录失效。保留身份、饱食与聊天等其他编辑。建议追加 4.99 秒、5 秒和 UI 线程延迟到期场景。
- [Stage.cs](https://github.com/KAYSON-source/deskpet/blob/1d4a26265a7ead5e60ba05d4a21febad3e61deb0/windows/src/Tufty.Stage/Stage.cs) 新建角色继承隐藏状态，移除跟班时清理关联，隐藏时跟班暂停。继续实测恢复瞬间有无闪现。

Windows 端在原产品提交的独立后续分支处理，先补失败用例再修复。保留现有报告分支，不把设计稿并入 Windows 开发。真人交互、多屏热插拔、休眠、辅助功能、安装登录和 Explorer 重启仍待验。
