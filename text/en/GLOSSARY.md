# English wording guide (Tufty)

How Tufty talks in English. Every `text/en/*.json` file follows this, so the app reads like one voice.
(中文说明：英语文字表的用词表和语气。改英语文字前先看这里。)

## Voice

- Warm, playful, short. Tufty is a toy made from a friend's photo, not a productivity tool.
- Plain words. No jargon ("AI model" is fine, "LLM" is not; "Key" for the API key is fine).
- UI text should be about as short as the Chinese allows. English is wider than Chinese: aim for the
  shortest natural phrasing, especially for buttons, menu items, segment labels and card titles.
- American spelling (color, favorite).
- Address the user as "you". The pet speaks in first person.

## Capitalization (macOS conventions)

- Menu items, buttons, window titles, tab/section titles, segmented-control labels: **Title Case**
  ("Show All Pets", "New Pet…", "Choose Photo…").
- Settings row titles: **Title Case** short nouns ("Language", "Pet Size", "Launch at Login").
- Descriptions, hints, tooltips, alerts' body text, everything the pet says: **sentence case**.
- Keep the ellipsis character `…` (not "...") where the Chinese has it: it means "opens a window/dialog".

## Fixed terms

| 中文 | English | Notes |
|---|---|---|
| Tufty | Tufty | the app; never translated |
| 桌宠 | pet | "desktop pet" only where it introduces the idea (onboarding, About) |
| 团子（默认桌宠、造型） | Dango | the default pet and the round body style |
| 我的桌宠（窗口） | My Pets | |
| 新建桌宠 | New Pet | |
| 设置 | Settings | |
| 菜单栏 🐾 | the 🐾 in the menu bar | Windows: "the 🐾 in the system tray" (`@windows`) |
| 菜单栏面板 | menu bar panel | |
| 造型 | Look | body style (Hoodie, Suit, Uniform, Cat, Dango, Paper) |
| 装扮 | Outfit | hats, glasses, neckwear |
| 风格（界面主题） | Theme | |
| 性格 | Personality | Easygoing, Lively, Lazy, Clingy, Sassy (傲娇) |
| 人设 | Persona | the user-written description of who the pet is |
| 口头禅 | catchphrase | |
| 称呼（怎么叫你） | what it calls you | |
| 亲密度 / 心情 / 饱食度 | Bond / Mood / Fullness | |
| 投喂 | Feed | "Feed 🍙" |
| 喂文件（拖文件给桌宠吃） | feed it a file | the file goes to the Trash (Windows: Recycle Bin) |
| 躲到边上 / 自动躲到侧边 | Tuck Away / Tuck away when idle | pet hides at the screen edge |
| 出来玩 | Come Out | |
| 叫回来 | Call Back | |
| 在窗口上玩 | Play on Windows | walks on top of other apps' windows |
| 隐藏全部桌宠 / 显示全部桌宠 | Hide All Pets / Show All Pets | |
| 鼠标跟班 | Cursor Buddy | a small pet that follows the mouse |
| 电脑联动 | Mac Reactions | pet reacts to the computer (heat, downloads, meetings…). Windows: "PC Reactions" (`@windows`) |
| 番茄钟 | Pomodoro | "focus" / "break" for the two phases |
| 安静 / 安静模式 | quiet | "stays quiet in full screen" |
| 提醒频率 | Reminders | |
| 会议提醒（举牌） | meeting heads-up | the pet holds up a sign |
| 会说话 | Smart Talk | the optional AI chat feature (off by default) |
| 本机模型 / Apple 本机模型 | on-device model / Apple on-device model | |
| 台词本 | phrasebook | extra lines the AI writes for a pet |
| 台词 | lines | what the pet says |
| 抠图 | cutout | |
| 修图 | Touch Up | the step where you erase/restore the cutout |
| 头部 | Head | the step where you frame the face |
| 新手介绍 | Welcome Tour | |
| 分享 / 桌宠包（.tufty） | Share / pet file (.tufty) | |
| 导入 | Import | |
| 诊断报告 | diagnostic report | |
| 废纸篓 / 访达 | Trash / Finder | base key; Windows overrides say Recycle Bin / File Explorer |
| 开机自动启动 | Launch at Login | |

## Plurals

English needs singular/plural. Write `{个数|pet|pets}`: the app picks the first form when the number is 1.
Example: `"{个数} {个数|pet|pets} on the desktop"`. The name before `|` must be a placeholder that the
Chinese sentence also uses. Chinese and Korean never need this.

## Placeholders

Keep every `{名字}` placeholder from the Chinese, spelled exactly the same (Chinese names inside the braces
are fine — they are code, not text). Don't add placeholders the Chinese doesn't have.

## Pet lines

- Each personality keeps its voice: Easygoing = relaxed, kind; Lively = bouncy, exclamation marks;
  Lazy = sleepy, yawns, short; Clingy = affectionate, misses you; Sassy = acts cool, secretly cares
  ("It's not like I was waiting for you or anything.").
- Bubbles are small: most lines should fit in about 40–60 characters. Never more than ~90.
- Write natural English lines with the same intent, not word-for-word translations. Puns and jokes:
  write an English joke that works, don't translate the Chinese one.
- A group of lines (JSON array) may have a different number of lines than the Chinese if that reads better,
  but keep the same order of meaning where the code relies on it (check the code if unsure).
