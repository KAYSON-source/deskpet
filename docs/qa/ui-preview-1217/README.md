# Tufty · Mac 界面预览

基线 [6236f71](https://github.com/KAYSON-source/deskpet/commit/6236f71ef8d1b7efe95ed164bda5555054090388)。仅供设计评审，未合并或安装。原生 SwiftUI 离屏渲染，使用 C 版内置角色、模拟数值和示例名称。六个造型在此用作六个示例成员，与实际默认宠物数量无关。截图没有窗口装饰。

![我的桌宠](pets.png)

|页面|浅色|深色|检查重点|
|---|---|---|---|
|我的桌宠|[浅色](pets.png)|[深色](pets-dark.png)|部分显示时按实际数量描述。用边框和状态区分在桌面、跟随和收起。三只起保留顶部新建入口，省去重复的空卡。|
|详情|[浅色](detail.png)|[深色](detail-dark.png)|状态并排、操作分色，跟班提供切回提示。|
|创建向导|[浅色](create.png)|[深色](create-dark.png)|首次选图时提示本地处理，错误留在照片区域。|
|首次打开|[浅色](welcome.png)|[深色](welcome-dark.png)|同一张贴纸呈现照片和桌宠。|
|设置|[浅色](settings.png)|[深色](settings-dark.png)|宽窗口导航和主题样张。|
|设置窄窗|[浅色](small.png)|[深色](small-dark.png)|640 点宽，保留右上角菜单。|
|聊天|[浅色](chat.png)|[深色](chat-dark.png)|输入焦点描边和头像。|

Mac 单测 455 项通过。正式应用前另验长名称、低饱食、英韩长文案、真实悬停与键盘、VoiceOver、透明度和高对比度回退。创建向导本轮限选图页和共用步骤条。

## Windows 交互分支复查

对照 [b2b15c7 验收记录](https://github.com/KAYSON-source/deskpet/blob/b2b15c7937cdf57faf0814132f1fd8f81b93fc6f/docs/qa/windows-pet-manager-20261217-022c3e.md)。[Windows](https://github.com/KAYSON-source/deskpet/actions/runs/50070816535) 和 [Windows UI](https://github.com/KAYSON-source/deskpet/actions/runs/50070816615) 在 1d4a262 通过。只读核对草稿、撤销和召回代码，不替代实机验收。

**需修正部分显示的标题。** [PetsPage.cs 第 145–176 行](https://github.com/KAYSON-source/deskpet/blob/b2b15c7937cdf57faf0814132f1fd8f81b93fc6f/windows/src/Tufty.UI/PetsPage.cs#L145-L176) 顶部按成员数显示摘要，下面的显示条只判断 Concealed。A、B 在桌面、C 已收起时，上方说只有两只，下方仍说全部显示。建议 Windows 端优先判断全隐藏，再区分全员在桌面与部分在桌面，复用 PetsModel.Summary。覆盖 1/3、3/3、全隐藏、恢复原组合和跟班，确认切换不唤醒已收起的 C。不要直接把预览分支合入 Windows 任务分支。

P0 仍待真人输入、辅助功能、实际混合 DPI、拔屏、休眠、安装和登录验证。保持各验收分支独立。
