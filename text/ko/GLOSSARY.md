# Korean wording guide (Tufty · 한국어)

How Tufty talks in Korean. Every `text/ko/*.json` file follows this, so the app reads like one voice.
(中文说明：韩语文字表的用词表和语气。用户本人审韩语；改韩语文字前先看这里。)

## Voice and register

- UI text (settings, buttons' explanations, hints, alerts): friendly polite **해요체** ("사진을 골라 주세요", "바로 적용돼요").
  Short labels (buttons, menu items, section titles, segment labels): noun or short verb forms ("저장", "취소", "밥 주기", "숨기기").
- What the pet says: **반말** (casual), each personality in its own voice (see below). The pet calls itself nothing special; it talks to "you" casually.
- Natural Korean, not translationese. Prefer what a Korean app (카카오, 토스 style: warm, short, clear) would say.
- Keep sentences short. Hangul is a bit wider than Chinese; layouts were designed for Chinese.
- Spacing (띄어쓰기) must be correct. Use Korean punctuation as Korean uses it: periods mostly omitted in UI one-liners,
  `…` for ellipsis, “ ” for quotes (or ‘ ’ for short labels). No Chinese full-width punctuation (「」，。、：！？).

## macOS conventions (Korean)

- Menus: "Tufty에 관하여", "설정…", "Tufty 종료", "실행 취소", "실행 복귀", "오려두기", "복사하기", "붙여넣기", "전체 선택", "윈도우", "닫기", "최소화".
- Keep `…` at the end of items that open a window/dialog.
- Names stay as Apple shows them in Korean macOS: 메뉴 막대, Finder, 휴지통, 시스템 설정, 키체인, Apple Intelligence.

## Fixed terms

| 中文 | 한국어 | Notes |
|---|---|---|
| Tufty | Tufty | never translated or transliterated |
| 桌宠 | 펫 | "데스크톱 펫" only where it introduces the idea (onboarding, About) |
| 团子（默认桌宠、造型） | 모찌 | the default pet and the round body style |
| 我的桌宠（窗口） | 내 펫 | |
| 新建桌宠 | 새 펫 | "새 펫 만들기" for the wizard title/button where a verb reads better |
| 设置 | 설정 | |
| 菜单栏 🐾 | 메뉴 막대의 🐾 | Windows: 작업 표시줄 알림 영역의 🐾 (`@windows`) |
| 菜单栏面板 | 메뉴 막대 패널 | |
| 造型 | 스타일 | body style: 후드티, 정장, 교복, 고양이, 모찌, 종이 인형 |
| 装扮 | 꾸미기 | hats, glasses, neckwear (모자, 안경, 목) |
| 风格（界面主题） | 테마 | |
| 性格 | 성격 | 느긋함 (随和), 발랄함 (活泼), 나른함 (慵懒), 껌딱지 (黏人), 츤데레 (傲娇) |
| 人设 | 캐릭터 설정 | |
| 口头禅 | 말버릇 | |
| 称呼（怎么叫你） | 나를 부르는 말 | |
| 亲密度 / 心情 / 饱食度 | 친밀도 / 기분 / 포만감 | |
| 投喂 | 밥 주기 | "밥 주기 🍙" |
| 喂文件 | 파일 먹이기 | the file goes to 휴지통 (Windows: 휴지통 too) |
| 躲到边上 / 不用时自动躲到侧边 | 구석에 숨기 / 안 쓸 때 구석에 숨기 | |
| 出来玩 | 나와서 놀기 | |
| 叫回来 | 불러오기 | |
| 在窗口上玩 | 창 위에서 놀기 | |
| 隐藏全部桌宠 / 显示全部桌宠 | 모든 펫 숨기기 / 모든 펫 보이기 | |
| 鼠标跟班 | 커서 친구 | |
| 电脑联动 | Mac 반응 | Windows: PC 반응 (`@windows`) |
| 番茄钟 | 뽀모도로 | 집중 / 휴식 for the phases |
| 安静 | 조용히 | |
| 提醒频率 | 알림 빈도 | |
| 会议提醒（举牌） | 회의 알림 (팻말 들기) | |
| 会说话 | AI 대화 | the optional AI chat feature (off by default) |
| 本机模型 / Apple 本机模型 | 기기 내 모델 / Apple 기기 내 모델 | |
| 台词本 | 대사집 | |
| 台词 | 대사 | |
| 抠图 | 배경 지우기 / 오려 낸 모습 | |
| 修图 | 다듬기 | wizard step |
| 头部 | 머리 | wizard step |
| 新手介绍 | 처음 안내 | |
| 分享 / 桌宠包（.tufty） | 공유 / 펫 파일(.tufty) | |
| 导入 | 가져오기 | |
| 诊断报告 | 진단 보고서 | |
| 开机自动启动 | 로그인 시 자동 실행 | |

## Particles after placeholders (important)

A particle right after a name or other user text changes with the last syllable (모찌가 / 사장님이).
Never write the particle directly after a `{placeholder}`. Write **`{名字:이/가}`** — the app adds the right one.
Pairs (with final consonant / without): `이/가`, `은/는`, `을/를`, `과/와`, `아/야`, `이랑/랑`, `이에요/예요`, `으로/로`,
`이나/나`, `이라고/라고`, `이라서/라서`, `이면/면`, `이야/야`. Example: `"{名字:이/가} 배고프대요"`, `"{名字:아/야}, 놀자!"`.
After a number use a counter instead ("{个数}마리", "{个数}개", "{分钟}분"), no particle tricks needed.
If a sentence can avoid a particle after the name naturally (e.g. "{名字} · 배고파요"), that's fine too.

## Pet lines

- Easygoing (느긋함) = relaxed, gentle ("천천히 해~"); Lively (발랄함) = bouncy, lots of ! and ~;
  Lazy (나른함) = sleepy, short, 하암…; Clingy (껌딱지) = affectionate, misses you, 애교;
  Sassy (츤데레) = "흥, 딱히 기다린 거 아니거든?" acts cool, secretly cares.
- Bubbles are small: most lines 10–30 Hangul syllables, never more than ~45.
- Write natural Korean lines with the same intent, not word-for-word translations. Jokes: write a Korean joke that works.
- Lines in parentheses are actions "(꾸벅꾸벅)", keep them in parentheses.
