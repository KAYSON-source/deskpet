# Tufty 双端同步流程

2026-12-17 起，Codex 统一负责 Mac 与 Windows。新任务使用独立的 `codex/<任务>` 分支。旧副本与历史提交保留。按 [Windows 执行单](WINDOWS_PLAN_2.md#4-codex-执行单) 分别记录两端验证结果。

唯一远端是公开仓库 `KAYSON-source/deskpet`。正式目录 `~/Developer/Tufty` 跟随 GitHub 的 main，作为阅读和构建基准。原有 Codex 与 Claude 副本仍保留。无需把某个助手的临时目录当作长期主目录。

## 开始开发

1. 检查当前目录的 `git status -sb`。若已有未提交改动，留在原处，不要覆盖或搬走。继续已有任务时回到该任务副本。
2. 在配置了本机同步工具的 Mac 上运行 `~/Developer/tufty-sync start codex <唯一任务名>` 或 `~/Developer/tufty-sync start claude <唯一任务名>`。用实际的短英文任务名替换占位符，例如 `panel-20261216`。进入命令打印的路径开发。每项任务有独立副本，分支从最新 origin/main 创建。
3. 其他设备使用独立克隆，先 fetch，再从 origin/main 创建未使用过的 `codex/任务名` 或 `claude/任务名`。不要复用另一任务的分支或同一个工作目录。

## 开发和交付

- 提交前审查已暂存差异，禁止提交密钥、私人照片、真实存档、运行日志及无关文件。不要全目录自动提交。在已登记的副本中，助手命名空间中的本地提交会自动推送到同名公开分支，未提交文件保持本地。需要立即触发可运行 `~/Developer/tufty-sync now`。任务助手仍需确认分支推送成功，必要时用普通 git push。
- 运行与改动匹配的验证。Mac 代码执行 `bash test.sh`，桌面自测使用隔离测试目录。Windows 和共享规则变化检查对应 GitHub Actions。文档检查链接和 `git diff --check`。涉及界面检查实际画面。禁止后台执行刚拉取的项目代码。
- 在任务副本中再次 fetch。如果当前 origin/main 不是任务提交的祖先，将新主线合并到任务分支，核对差异、重新测试并推送。遇到冲突保留现场，明确列出双方修改，不使用整文件单边覆盖。等待适用的 CI 通过。
- 同一任务副本内，先确认工作区干净，本地 main 仅可快进到 origin/main。切换到 main，执行 `git merge --ff-only origin/main`，核对两者提交相同，再 `git merge --no-ff <任务分支>`。确认合并后的文件树与已测任务分支一致后普通推送 `git push origin main`。若远端拒绝，保留本地提交，从最新主线重新整合并复测。禁止强推。
- 回读 GitHub main，检查提交已包含在内及适用 CI。Mac 应用代码改动后按项目要求验证新包、保留旧版并更新应用。同步服务只管 Git，不自动安装或重启。
- 无需额外询问常规项目同步。若用户要求仅给方案、只读、暂不推送或禁止合并，按本次要求执行。要求仅本地时不要在自动推送的分支上提交。

## 后台服务边界

Mac 登录时和之后约每两分钟检查一次。只在干净、没有进行中 Git 操作且可快进的 main 上更新文件。任务分支不自动合入 main，不自动改写正在开发的文件。断网后下次重试。仅在本机登记的副本生效，其他电脑和新建的外部副本需采用上述流程。

运行 `~/Developer/tufty-sync status` 查看最近一次结果。如果出现本地领先、历史分叉、未提交改动、权限失败或远端拒绝，先核对相应副本，禁止使用 force、reset --hard、clean 或自动 stash。确认问题处理后执行 `~/Developer/tufty-sync now`。

## 维护

- [同步工具源码](tools/sync/tufty-sync)和[独立仓库测试](tools/sync/verify_sync.py)随项目保留。运行 `python3 tools/sync/verify_sync.py` 做离线验证。为避免后台直接执行刚拉取的代码，服务只运行单独安装的已检查版本。
- 本机配置在 `~/Library/Application Support/TuftySync/`，其中 repos.json 记录副本，status.json 记录最后一次检查。登录服务为 `~/Library/LaunchAgents/io.github.kayson-source.tufty-sync.plist`，仅在当前用户会话运行。配置、个人路径和凭据不进 Git。
- 已登记的 Codex 副本只推 codex/ 前缀，Claude 副本只推 claude/ 前缀。工作区有改动时等干净后再推当前任务分支。切走分支前要确认已推送。后台服务不主动上传本地 main 上的提交。
- 临时停用可执行 `launchctl bootout gui/$(id -u) "$HOME/Library/LaunchAgents/io.github.kayson-source.tufty-sync.plist"`，恢复可执行 `launchctl bootstrap gui/$(id -u) "$HOME/Library/LaunchAgents/io.github.kayson-source.tufty-sync.plist"`。若要永久停用，卸载服务后将该 plist 移出 LaunchAgents。此操作不会改动任何代码副本。
