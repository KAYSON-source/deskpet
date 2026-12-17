> 历史资料，仅供追溯。双端当前由 Codex 维护。以[现行任务书](../../TUFTY_TASKS.md)与[同步约定](../../SYNC.md)为准。

请在 KAYSON-source/deskpet 负责 Windows 端 P0。先读 AGENTS.md、SYNC.md，从最新 origin/main 创建独立 claude/ 任务分支。保留现有改动，禁止覆盖 Mac 或其他助手的工作。

1. 先读 [启动与托盘找回](https://github.com/KAYSON-source/deskpet/blob/main/WINDOWS_PLAN_2.md#reopen-313)。复用现有单实例与启动分流，实测再次主动打开唤出面板、恢复全部隐藏、登录自启动保持隐藏、导入不误触发。补齐隐藏图标、Explorer 重启后的托盘恢复和多屏定位。
2. 按 [鼠标与键盘反馈](https://github.com/KAYSON-source/deskpet/blob/main/WINDOWS_PLAN_2.md#pointer-feedback) 对齐 Mac。优先复用 WPF 模板。四个快捷按钮各用本色高亮，移入立即反馈，按下、键盘焦点和禁用各可辨。保留减少动态效果与高对比度，避免位移造成鼠标反复进出。不要改现有布局、配色方案或照片桌宠。
3. 使用隔离测试档案，跑 Windows 单测和动作回归。逐项记录真实登录、托盘折叠、混合 DPI、浅深色和键盘操作结果，未实测的单独列出。更新 windows/MAC_GAPS.md。按 SYNC.md 推送，确认相关 CI 通过后合并并回读 main。交付提交链接、前后截图、测试结果和剩余问题。
