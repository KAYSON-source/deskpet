# 共用测试题

Mac 版和 Windows 版做同一套题，答案必须一字不差。题目是「一串操作」，答案是「每一步之后桌宠做了什么、变成什么样」。

| 文件夹 / 文件 | 是什么 |
|---|---|
| `questions/*.json` | 题目，由 `make_questions.py` 生成（别手改）。改了题目就重新生成、提交 |
| `answers/<语言>/*.txt` | 答案，由 **Mac 版的代码**算出来（别手改）。中文（zh-Hans）、英语（en）、韩语（ko）各一套：Mac 用 `TUFTY_LANG` 指定语言，Windows 测试里临时换成同一种语言再做 |
| `mac-runner/` | 用 Mac 版代码答题的小程序。GitHub 的 macOS 电脑把 `Sources/PetCore/*.swift` 原样复制进来编译，不改 Mac 版 |
| `windows/tests/Tufty.Core.Tests/Shared/` | Windows 版答题，和 `answers` 逐行比（`dotnet test` 里的 `SharedQuestionTests`） |

题目有四类：

- **brain**：大脑。照着 Mac 测试挑的场景（躲边、吃东西、摸头、扔、睡觉、你离开、打招呼、抢食物、取快递、举牌、台词本……），加上 60 串用固定种子随机生成的操作。每一帧动作变了、说了什么、冒了什么都记下来，每一步之后记一遍全身状态
- **dispatch**：电脑上发生的事派给谁（冷却、免打扰、几只一起）
- **pomodoro**：番茄钟（开始、暂停、跳过、电脑睡着、跨午夜、不同时区）
- **text**：文字规则（没模型时怎么回你、整理模型的回答、台词本、人设混进台词、摸头检测、时间显示）

## 答案怎么来

GitHub 上的「Shared answers (Mac)」只在 Mac 版的规则（`Sources/PetCore`）或题目改了时才跑（macOS 电脑占的免费时长按 10 倍算）：

- 在分支上：Mac 算出来的答案变了，就自动提交到这个分支
- 在 main 上：答案和仓库里的不一样就报错 → Mac 版的规则改了，Windows 版要跟着翻

## 答题纸的写法

两边写法一样，见 `Answer.cs` 和 `mac-runner/Sources/MacAnswers/Answer.swift`：

- 数字写最短又能原样读回的十进制（不四舍五入，差一点点也算不一样）
- 文字里的换行写成 `\n`
- 每道题 `== 题目名` 开头；大脑题每一步 `> 第几步 做什么`，`  @时间 …` 是跑的过程中发生的，`  = …` 是这一步做完后的状态
