# 出题：生成 questions/*.json（Mac、Windows 两边跑同一套题）
#
#   python windows/shared-tests/make_questions.py
#
# 题目分两种：照着 Mac 测试挑的场景（写在下面），和用固定种子随机生成的一长串操作（每次生成都一样）。
# 答案（answers/*.txt）由 Mac 版的代码算出来（GitHub 上的 macOS 电脑跑 mac-runner），Windows 版必须算得一模一样。
# 改了这个文件就重新生成、提交；答案由 Mac 那边重新算。

import json
import random
from pathlib import Path

HERE = Path(__file__).parent
OUT = HERE / "questions"

PERSONALITIES = ["easygoing", "lively", "lazy", "clingy", "tsundere"]
MODES = ["idle", "walking", "sleeping", "dragging", "falling", "eating", "happy", "excited",
         "docked", "sitting", "lying", "rolling", "stretching"]
LINKS = ["heat", "battery", "apps", "copy", "screenshot", "pomodoro", "downloads", "calendar", "typing"]
FREQS = ["fewer", "normal", "more"]
LINE_KEYS = ["busy", "overheated", "cooled", "batteryLow", "pluggedIn", "gameOpened", "meetingEnded",
             "copiedBurst", "screenshot", "focusStarted", "breakStarted", "downloaded", "meetingSoon", "typedLong"]
NAMES = ["团子", "Momo", "小王", "阿花"]


def happenings(r: random.Random):
    """随机的一件电脑上的事"""
    k = r.choice(["busy", "overheated", "cooled", "batteryLow", "pluggedIn", "gameOpened", "meetingStarted",
                  "meetingEnded", "copied", "screenshot", "focusStarted", "breakStarted", "focusEnded",
                  "downloaded", "meetingSoon", "typingStarted", "typingStopped", "typedLong"])
    h = {"what": k}
    if k == "batteryLow": h["percent"] = r.choice([20, 10, 5])
    if k in ("gameOpened", "meetingStarted"): h["app"] = r.choice(["原神", "Zoom", "Minecraft", "腾讯会议"])
    if k == "copied": h["burst"] = r.random() < 0.5
    if k == "downloaded": h["name"], h["path"] = r.choice([("旅行照片.zip", "/下载/旅行照片.zip"), ("报告.pdf", "/下载/报告.pdf")])
    if k == "meetingSoon": h["title"], h["time"] = r.choice([("周会", "10:30"), ("和小王对一下", "15:00")])
    return h


# MARK: - 大脑

def brain_input(r: random.Random):
    i = {}
    if r.random() < 0.8: i["feetX"] = round(r.uniform(0, 1440), 2)
    if r.random() < 0.15: i["area"] = r.choice([[1440, 0, 1920, 1050], [0, 40, 1280, 760]])
    if r.random() < 0.25: i["food"] = True
    if r.random() < 0.1: i["mouseOver"] = True
    if r.random() < 0.1: i["mouseNear"] = True
    if r.random() < 0.2:
        lo = round(r.uniform(100, 900), 1)
        i["span"] = [lo, round(lo + r.uniform(30, 500), 1)]
    if r.random() < 0.15: i["jump"] = [round(r.uniform(100, 1300), 1), round(r.uniform(200, 700), 1)]
    if r.random() < 0.1: i["sleepSpot"] = round(r.uniform(100, 1300), 1)
    if r.random() < 0.1: i["racing"] = True
    if r.random() < 0.1: i["waitForBuddy"] = True
    return i


def brain_step(r: random.Random):
    k = r.choices(
        ["run", "tick", "interacted", "celebrate", "toggleSleep", "toggleHide", "recall", "petted", "foodSpawned",
         "ate", "fileHover", "ateFiles", "meet", "lostFood", "beginDrag", "released", "handle", "force", "react",
         "perform", "forget", "startListening", "stopListening", "set"],
        weights=[30, 6, 2, 2, 3, 3, 2, 4, 2, 3, 2, 2, 3, 2, 2, 3, 5, 3, 4, 8, 2, 1, 1, 3])[0]
    s = {"do": k}
    if k in ("run", "tick"):
        s["seconds"] = round(r.choice([r.uniform(0.2, 3), r.uniform(3, 30), r.uniform(30, 120)]), 2)
        if r.random() < 0.7: s["input"] = brain_input(r)
        if k == "run" and r.random() < 0.4:
            s["auto"] = r.choice([["land"], ["land", "arrive", "food"], ["land", "arrive", "dock"], [],
                                  ["land", "arrive", "snuggle", "fetch"]])
    elif k == "ate":
        s["handFed"] = r.random() < 0.5
        if r.random() < 0.3: s["beat"] = r.choice(NAMES)
    elif k == "fileHover": s["on"] = r.random() < 0.6
    elif k == "ateFiles": s["n"] = r.choice([1, 2, 5])
    elif k == "meet":
        s["name"] = r.choice(NAMES)
        s["delay"] = r.choice([0, 0.5, 1.2])
        s["reply"] = r.random() < 0.4
    elif k == "lostFood":
        s["name"] = r.choice(NAMES)
        s["handFed"] = r.random() < 0.4
        s["feetX"] = round(r.uniform(0, 1440), 1)
        if r.random() < 0.6: s["eaterX"] = round(r.uniform(0, 1440), 1)
    elif k == "released":
        s["outcome"] = r.choice(["poke", "poke", "dockedAtEdge", "flung", "thrown"])
        if s["outcome"] == "thrown": s["speed"] = round(r.uniform(50, 2500), 1)
    elif k == "handle":
        e = r.choice(["landed", "landed", "arrived", "reachedFood", "docked", "lostGround"])
        s["event"] = e
        if e == "landed":
            s["impact"] = round(r.uniform(0, 1500), 1)
            s["settled"] = r.random() < 0.7
    elif k == "force":
        s["mode"] = r.choice(MODES)
        s["duration"] = round(r.uniform(0.5, 12), 2)
        if s["mode"] == "walking":
            g = r.choice(["wander", "food", "dock", "snuggle"])
            s["goal"] = {"kind": g}
            if g in ("wander", "snuggle"): s["goal"]["x"] = round(r.uniform(0, 1440), 1)
    elif k == "react": s["event"] = r.choice(["userAway", "userBack", "lateNight"])
    elif k == "perform":
        s["happening"] = happenings(r)
        s["cue"] = {"index": r.choice([0, 0, 1, 2]), "seed": r.randrange(0, 50), "quiet": r.random() < 0.2}
    elif k == "forget": s["link"] = r.choice(LINKS)
    elif k == "set":
        what = r.choice(["quiet", "hunger", "personality", "hungerNagInterval", "autoHide", "affection"])
        if what == "quiet": s["quiet"] = r.random() < 0.5
        if what == "hunger": s["hunger"] = r.choice([0, 5, 19, 24, 30, 80, 100])
        if what == "affection": s["affection"] = r.choice([0, 40, 90, 100])
        if what == "personality": s["personality"] = r.choice(PERSONALITIES)
        if what == "hungerNagInterval": s["hungerNagInterval"] = r.choice([60, 180, 600])
        if what == "autoHide": s["autoHide"] = r.random() < 0.5
    return s


def book(r: random.Random):
    """一本模型写的台词本（有的带占位符）"""
    out = {}
    for k in LINE_KEYS:
        if r.random() < 0.7:
            lines = [f"{k}说{j}" for j in range(r.randint(1, 3))]
            if k == "downloaded": lines.append("{文件名}到啦")
            if k == "meetingSoon": lines += ["{时间}有{会议}", "{时间}要开会"]
            if k == "batteryLow": lines.append("只剩{电量}了")
            if k == "gameOpened": lines.append("又玩{App}")
            out[k] = lines
    return out


def brain_questions():
    cases = []

    def case(name, steps, seed=1, **setup):
        cases.append({"name": name, "seed": seed, "setup": setup, "steps": steps})

    start = [{"do": "start"}]
    standing = start + [{"do": "handle", "event": "landed", "impact": 0, "settled": True}]

    # 照着 Mac 测试挑的场景
    case("没人理就去躲边", start + [{"do": "run", "seconds": 60}])
    case("理了它重新计时", start + [{"do": "run", "seconds": 20}, {"do": "interacted"}, {"do": "run", "seconds": 40}])
    case("躲边后被叫出来", start + [{"do": "run", "seconds": 1}, {"do": "toggleHide"}, {"do": "handle", "event": "docked"},
                              {"do": "run", "seconds": 5, "input": {"mouseNear": True}}, {"do": "recall"},
                              {"do": "run", "seconds": 10}])
    case("饿了去吃", standing + [{"do": "set", "hunger": 10}, {"do": "foodSpawned"},
                             {"do": "run", "seconds": 5, "input": {"food": True}, "auto": ["land", "arrive", "food"]},
                             {"do": "ate", "handFed": False}, {"do": "run", "seconds": 120}])
    case("一直饿着会念叨", standing + [{"do": "set", "hunger": 0}, {"do": "set", "autoHide": False},
                                {"do": "run", "seconds": 400}])
    case("摸头和戳", standing + [{"do": "petted"}, {"do": "run", "seconds": 3}, {"do": "petted"}, {"do": "beginDrag"},
                             {"do": "released", "outcome": "poke"}, {"do": "run", "seconds": 3}])
    case("扔出去摔一下", standing + [{"do": "beginDrag"}, {"do": "released", "outcome": "thrown", "speed": 1800},
                               {"do": "handle", "event": "landed", "impact": 900, "settled": False},
                               {"do": "handle", "event": "landed", "impact": 200, "settled": True},
                               {"do": "run", "seconds": 5}])
    case("甩到边上", standing + [{"do": "beginDrag"}, {"do": "released", "outcome": "flung"},
                             {"do": "handle", "event": "docked"}, {"do": "run", "seconds": 30}])
    case("哄睡再叫醒", standing + [{"do": "toggleSleep"}, {"do": "run", "seconds": 30}, {"do": "toggleSleep"},
                              {"do": "run", "seconds": 5}])
    case("你离开就睡、回来就醒", standing + [{"do": "set", "autoHide": False}, {"do": "react", "event": "userAway"},
                                    {"do": "run", "seconds": 40}, {"do": "react", "event": "userBack"},
                                    {"do": "run", "seconds": 5}])
    case("等同伴先睡再挨着睡", standing + [{"do": "set", "autoHide": False}, {"do": "react", "event": "userAway"},
                                   {"do": "run", "seconds": 5, "input": {"waitForBuddy": True}},
                                   {"do": "run", "seconds": 20, "input": {"sleepSpot": 900}, "auto": ["land", "arrive", "snuggle"]},
                                   {"do": "react", "event": "userBack"}, {"do": "run", "seconds": 60}])
    case("同伴在打盹，过去挨着", standing + [{"do": "set", "autoHide": False},
                                  {"do": "run", "seconds": 120, "input": {"sleepSpot": 500},
                                   "auto": ["land", "arrive", "snuggle"]}], seed=3, personality="clingy")
    case("深夜念叨", standing + [{"do": "set", "autoHide": False}, {"do": "react", "event": "lateNight"},
                             {"do": "run", "seconds": 30}])
    case("站在窗口顶上走、跳上窗口", standing + [{"do": "set", "autoHide": False},
                                      {"do": "run", "seconds": 60, "input": {"span": [300, 640], "feetX": 400}},
                                      {"do": "run", "seconds": 60, "input": {"jump": [900, 400]}}])
    case("打招呼和回应", standing + [{"do": "set", "autoHide": False}, {"do": "meet", "name": "Momo", "delay": 0.6},
                               {"do": "run", "seconds": 3}, {"do": "meet", "name": "Momo", "reply": True},
                               {"do": "run", "seconds": 3}])
    case("抢食物抢输了", standing + [{"do": "foodSpawned"},
                               {"do": "run", "seconds": 2, "input": {"food": True, "racing": True}, "auto": ["land"]},
                               {"do": "lostFood", "name": "Momo", "handFed": False, "feetX": 700, "eaterX": 760},
                               {"do": "run", "seconds": 5}])
    case("抢赢了", standing + [{"do": "foodSpawned"}, {"do": "ate", "handFed": False, "beat": "Momo"},
                            {"do": "run", "seconds": 5}])
    case("吃文件", standing + [{"do": "fileHover", "on": True}, {"do": "run", "seconds": 1}, {"do": "fileHover", "on": False},
                            {"do": "ateFiles", "n": 3}, {"do": "run", "seconds": 4}])
    case("听你说话", standing + [{"do": "startListening"}, {"do": "run", "seconds": 30}, {"do": "stopListening"},
                             {"do": "run", "seconds": 5}])
    for p in PERSONALITIES:
        case(f"性格：{p} 闲逛十分钟", standing + [{"do": "set", "autoHide": False}, {"do": "run", "seconds": 600}],
             seed=7, personality=p)
        case(f"性格：{p} 摸、戳、喂", standing + [{"do": "petted"}, {"do": "run", "seconds": 2}, {"do": "beginDrag"},
                                           {"do": "released", "outcome": "poke"}, {"do": "foodSpawned"},
                                           {"do": "ate", "handFed": True}, {"do": "run", "seconds": 30}],
             seed=11, personality=p)

    # 电脑联动：每件事都派一次
    every = ["busy", "overheated", "cooled", "pluggedIn", "meetingEnded", "screenshot", "focusStarted",
             "breakStarted", "focusEnded", "typingStarted", "typedLong", "typingStopped"]
    steps = standing + [{"do": "set", "autoHide": False}]
    for k in every:
        steps += [{"do": "perform", "happening": {"what": k}, "cue": {"index": 0, "seed": 3}}, {"do": "run", "seconds": 6}]
    steps += [{"do": "perform", "happening": {"what": "batteryLow", "percent": 20}, "cue": {"index": 1, "seed": 2}},
              {"do": "run", "seconds": 6},
              {"do": "perform", "happening": {"what": "gameOpened", "app": "原神"}, "cue": {}},
              {"do": "perform", "happening": {"what": "meetingStarted", "app": "Zoom"}, "cue": {}},
              {"do": "perform", "happening": {"what": "copied", "burst": True}, "cue": {"seed": 1}},
              {"do": "perform", "happening": {"what": "copied", "burst": False}, "cue": {"seed": 1}},
              {"do": "run", "seconds": 6}]
    case("电脑联动每件事", steps)
    case("取快递", standing + [{"do": "set", "autoHide": False},
                            {"do": "perform", "happening": {"what": "downloaded", "name": "报告.pdf", "path": "/下载/报告.pdf"},
                             "cue": {}},
                            {"do": "run", "seconds": 1, "auto": ["land"]}, {"do": "handle", "event": "arrived"},
                            {"do": "run", "seconds": 1, "auto": ["land"]}, {"do": "handle", "event": "arrived"},
                            {"do": "run", "seconds": 2}, {"do": "beginDrag"}, {"do": "released", "outcome": "poke"},
                            {"do": "run", "seconds": 20}])
    case("取快递（跑腿自动到）", standing + [{"do": "set", "autoHide": False},
                            {"do": "perform", "happening": {"what": "downloaded", "name": "旅行照片.zip",
                                                            "path": "/下载/旅行照片.zip"}, "cue": {"index": 1, "seed": 4}},
                            {"do": "run", "seconds": 30, "auto": ["land", "arrive", "fetch"]},
                            {"do": "beginDrag"}, {"do": "released", "outcome": "poke"}, {"do": "run", "seconds": 30}])
    case("会议提醒举牌", standing + [{"do": "set", "autoHide": False},
                               {"do": "perform", "happening": {"what": "focusStarted"}, "cue": {}},
                               {"do": "run", "seconds": 5},
                               {"do": "perform", "happening": {"what": "meetingSoon", "title": "周会", "time": "10:30"},
                                "cue": {}},
                               {"do": "run", "seconds": 40}, {"do": "forget", "link": "pomodoro"}, {"do": "run", "seconds": 5}])
    case("免打扰时不主动说话", standing + [{"do": "set", "quiet": True}, {"do": "set", "autoHide": False},
                                  {"do": "run", "seconds": 300}, {"do": "petted"}, {"do": "run", "seconds": 3}])
    case("台词本", standing + [{"do": "set", "autoHide": False}]
         + [{"do": "perform", "happening": happenings(random.Random(i)), "cue": {"index": i % 2, "seed": i}}
            for i in range(30)] + [{"do": "run", "seconds": 10}],
         lineBook=book(random.Random(5)), bookDetails=False)
    case("台词本（带具体内容）", standing + [{"do": "set", "autoHide": False}]
         + [{"do": "perform", "happening": happenings(random.Random(i)), "cue": {"index": i % 3, "seed": i}}
            for i in range(30)] + [{"do": "run", "seconds": 10}],
         lineBook=book(random.Random(6)), bookDetails=True)

    # 随机操作：固定种子，每次生成都一样
    for n in range(60):
        r = random.Random(1000 + n)
        steps = [{"do": "start"}] + [brain_step(r) for _ in range(r.randint(20, 60))]
        setup = {"personality": r.choice(PERSONALITIES)}
        if r.random() < 0.5: setup["autoHide"] = False
        if r.random() < 0.3: setup["hunger"] = r.choice([5, 30, 60])
        if r.random() < 0.2:
            setup["lineBook"] = book(r)
            setup["bookDetails"] = r.random() < 0.5
        cases.append({"name": f"随机 {n + 1}", "seed": r.randrange(1, 2**53), "setup": setup, "steps": steps})
    return cases


# MARK: - 派谁去

def dispatch_questions():
    cases = []
    for n in range(30):
        r = random.Random(2000 + n)
        count = r.randint(0, 4)
        xs = [round(r.uniform(0, 1440), 0) for _ in range(count)]
        if count >= 2 and r.random() < 0.3: xs[1] = xs[0]   # 一样远（看排序稳不稳）
        steps, now = [], 0.0
        for _ in range(r.randint(5, 25)):
            if r.random() < 0.05:
                steps.append({"do": "reset"})
                continue
            now += r.choice([0, 0.5, 5, 30, 61, 200, 700])
            pets = [{"id": i + 1, "x": xs[i], "free": r.random() < 0.8, "awake": r.random() < 0.8} for i in range(count)]
            s = {"do": "plan", "happening": happenings(r), "pets": pets, "now": now, "quiet": r.random() < 0.25,
                 "frequency": r.choice(FREQS), "seed": r.randrange(0, 1000)}
            if r.random() < 0.6: s["mouseX"] = round(r.uniform(0, 1440), 0)
            steps.append(s)
        cases.append({"name": f"随机 {n + 1}", "steps": steps})
    return cases


# MARK: - 番茄钟

def pomodoro_questions():
    cases = []
    zones = ["UTC", "Asia/Shanghai", "America/New_York"]
    # 固定场景：一整轮
    steps, t = [{"do": "start", "at": 0}], 0
    for _ in range(12):
        t += 60
        steps.append({"do": "tick", "at": t})
    cases.append({"name": "一整轮（每段一分钟）", "zone": "UTC", "lengths": [60, 60, 120], "steps": steps})
    cases.append({"name": "电脑睡着太久就停", "zone": "UTC", "lengths": [60, 60, 120],
                  "steps": [{"do": "start", "at": 0}, {"do": "tick", "at": 1000}, {"do": "tick", "at": 1100}]})
    cases.append({"name": "迟到刚好五分钟还接着、多半秒就停", "zone": "UTC", "lengths": [60, 60, 120],
                  "steps": [{"do": "start", "at": 0}, {"do": "tick", "at": 360}, {"do": "tick", "at": 720.5},
                            {"do": "start", "at": 800}, {"do": "skip", "at": 801}, {"do": "tick", "at": 1161},
                            {"do": "tick", "at": 1221}, {"do": "tick", "at": 1581.5}]})
    cases.append({"name": "跨午夜算哪天", "zone": "Asia/Shanghai", "lengths": [1500, 300, 900],
                  "steps": [{"do": "start", "at": 55000}, {"do": "tick", "at": 56500}, {"do": "tick", "at": 60000}]})
    for n in range(30):
        r = random.Random(3000 + n)
        lengths = r.choice([[1500, 300, 900], [60, 30, 90], [10, 5, 20]])
        t, steps = 0.0, []
        for _ in range(r.randint(10, 40)):
            t += r.choice([0, 0.5, 1, 3, 10, 30, 60, 400, 3600, 40000])
            steps.append({"do": r.choices(["start", "pause", "resume", "skip", "stop", "tick"],
                                          weights=[3, 2, 2, 2, 1, 8])[0], "at": round(t, 1)})
        cases.append({"name": f"随机 {n + 1}", "zone": r.choice(zones), "lengths": lengths, "steps": steps})
    return cases


# MARK: - 文字规则（聊天、台词本、人设、摸头）

def text_questions():
    cases = []
    weird = ["", " ", "　", " 好 ", "\n嗯\n", "  晚安  ", "早", "早点睡吧", "早上好呀", "早!", "谢谢你", "好累啊",
             "你吃饭了吗", "你吃饭了吗？", "真的?", "今天天气不错", "👍🏻👍🏻", "家人👨‍👩‍👧", "「你好」", "“你好”", "\"你好\"",
             "「」", "「a」", "很长" * 40, "第一行\n第二行", "\t制表\t", "🇨🇳中国", "é́", "abc**粗体**", "- 列表",
             "# 标题", "{时间}开会", "{文件名}到啦", "{会议}要开始了", "{电量}", "{App}", "{别的}", "{时间", "有{", "}"]
    # 英语、韩语用户会打的（W1.6：三种语言的规则都要过一遍，每种语言都拿全部题来做）
    weird += ["Good night!", "ok I'm going to bed", "see you tonight", "Morning!", "morning everyone", "good morning :)",
              "I was busy this morning", "GM", "thanks buddy", "Thank you!!", "ty", "so tired today", "ugh, rough day",
              "are you hungry", "lunch?", "What's up", "hi there", "night", "Nite nite", "I'm burnt-out", "you're the best",
              "Your file’s here!", "Missed you…", "See you soon!", "Snack time!", "hello", "You?", "…you", "(yawns) you there?",
              "잘 자~", "나 이제 자러 갈게", "잘했어!", "자료 보냈어", "굿모닝ㅎㅎ", "잘 잤어?", "잘 잤어? 난 이제 자러 갈게", "좋은 아침!", "고마워!!", "ㄱㅅ",
              "오늘 너무 피곤해ㅠㅠ", "야근 중…", "밥 먹었니", "배고파?", "뭐 해", "어때", "안녕", "ㅋㅋㅋㅋ", "너 오늘 피곤해 보여",
              "너무 졸려…", "네가 최고야", "니가 해", "당신 누구", "사장님 안녕",
              "A" * 29, "A" * 30, "A" * 31, "B" * 40, "B" * 41, "C" * 79, "C" * 80, "C" * 81, "한" * 40, "한" * 41,
              "x" * 119 + "!", "y" * 240, "y" * 241, "나" * 100, "나" * 101]

    cases.append({"name": "没有模型时怎么回你",
                  "calls": [{"fn": "chatFallback", "message": m, "personality": p, "seed": s}
                            for i, m in enumerate(weird) for s, p in [(i, PERSONALITIES[i % 5]), (i + 100, PERSONALITIES[(i + 2) % 5])]]})
    cases.append({"name": "整理模型的回答", "calls": [{"fn": "tidy", "text": m} for m in weird + ["「" + "长" * 200 + "」"]]})
    cases.append({"name": "整理你打的字", "calls": [{"fn": "chatClean", "text": m} for m in weird + ["字" * 600]]})
    cases.append({"name": "台词合不合格",
                  "calls": [{"fn": "lineBookClean", "text": m, "key": k, "details": d}
                            for m in weird for k in ["downloaded", "meetingSoon", "batteryLow", "busy"] for d in [False, True]]})
    good = {k: [f"{k}的第{j}句" for j in range(8)] + ["", "「带引号」", "x"] for k in LINE_KEYS[:9]}
    cases.append({"name": "读模型写的台词本", "calls": [
        {"fn": "lineBookParse", "text": json.dumps(good, ensure_ascii=False), "details": False},
        {"fn": "lineBookParse", "text": "好的，这是台词：\n" + json.dumps(good, ensure_ascii=False) + "\n希望你喜欢", "details": True},
        {"fn": "lineBookParse", "text": json.dumps({k: good[k] for k in LINE_KEYS[:7]}, ensure_ascii=False), "details": False},
        {"fn": "lineBookParse", "text": "没有 JSON", "details": False},
        {"fn": "lineBookParse", "text": "} 反的 {", "details": False},
        {"fn": "lineBookParse", "text": json.dumps({**good, "downloaded": ["{文件名}到啦", "到啦", "到啦", "{会议}?"],
                                                    "meetingSoon": ["{时间}开{会议}", "{时间}开会"]}, ensure_ascii=False),
         "details": False},
        {"fn": "lineBookParse", "text": json.dumps({**good, "downloaded": ["{文件名}到啦", "到啦"],
                                                    "meetingSoon": ["{时间}开{会议}", "{时间}开会"]}, ensure_ascii=False),
         "details": True},
    ]})
    lines = {"downloaded": ["{文件名}到啦", "文件到啦", "收到啦"], "meetingSoon": ["{时间}开{会议}", "{时间}有会"],
             "batteryLow": ["只剩{电量}"], "busy": ["好热", "热热热"]}
    picks = []
    for i in range(40):
        r = random.Random(4000 + i)
        values = {}
        for name, v in [("time", "10:30"), ("battery", "20%"), ("app", "原神"), ("file", "报告.pdf"), ("meeting", "周会")]:
            if r.random() < 0.6: values[name] = v
        call = {"fn": "lineBookPick", "lines": lines, "key": r.choice(["downloaded", "meetingSoon", "batteryLow", "busy", "cooled"]),
                "cue": {"index": r.randrange(3), "seed": r.randrange(10)}, "values": values, "details": r.random() < 0.5}
        if r.random() < 0.5: call["avoid"] = r.choice(["文件到啦", "好热", "10:30有会", "报告.pdf到啦"])
        picks.append(call)
    cases.append({"name": "从台词本里挑一句", "calls": picks})
    personas = [{"nickname": "老板", "catchphrases": ["绝了", "冲鸭"]}, {"nickname": "宝", "catchphrases": []},
                {"nickname": "", "catchphrases": ["哈哈"]}, {"nickname": "", "catchphrases": []},
                {"nickname": "你们", "catchphrases": ["一句非常非常非常长的口头禅啊"]}]
    flavor_lines = ["你的文件到啦", "你们好呀", "(发呆)", "（发呆）", "…", "zzZ", "Zz", "好", "好热", "你你你", "老板你好",
                    "要被烤熟了…", "一句很长很长很长很长很长很长很长很长的话啊啊"]
    cases.append({"name": "人设混进台词", "calls": [
        {"fn": "personaApply", "line": l, "persona": p, "seed": 100000 * li + 1000 * pi + s}
        for li, l in enumerate(flavor_lines) for pi, p in enumerate(personas) for s in range(40)]})
    # 英语、韩语的台词和称呼（英语在句末喊、韩语在句首叫；口头禅的长度上限按语言）
    personas_more = [{"nickname": "Sam", "catchphrases": ["no way", "let's go"]}, {"nickname": "사장님", "catchphrases": ["대박"]},
                     {"nickname": "Sam", "catchphrases": ["a really really really long catchphrase, honestly"]},
                     {"nickname": "", "catchphrases": ["ㅋㅋ"]}]
    flavor_more = ["Your file’s here!", "Missed you…", "See you soon!", "Snack time!", "you're the best", "Are you ok?!",
                   "Thank you, Sam!", "Hey you~", "YOU did it.", "young people", "너 오늘 피곤해 보여", "너무 졸려…",
                   "네가 최고야", "니가 해", "당신 누구야", "사장님 안녕", "파일 왔어!",
                   "This line is quite long already, about fifty chars", "이 줄은 꽤 길어서 서른 자가 훨씬 넘는 아주 긴 문장이에요 정말로요"]
    cases.append({"name": "人设混进台词（英语、韩语的句子）", "calls": [
        {"fn": "personaApply", "line": l, "persona": p, "seed": 200000 + 100000 * li + 1000 * pi + s}
        for li, l in enumerate(flavor_more) for pi, p in enumerate(personas + personas_more) for s in range(12)]})
    cases.append({"name": "能不能加料", "calls": [{"fn": "personaCanFlavor", "line": l} for l in flavor_lines + weird]})
    cases.append({"name": "试听的一句", "calls": [{"fn": "personaSample", "persona": p, "personality": q}
                                             for p in personas for q in PERSONALITIES]})
    cases.append({"name": "一行一句", "calls": [{"fn": "personaLines", "text": t} for t in
                                           ["a\nb", "a\r\nb", "a\n\nb\n", "\n", "", "一 二", "一\r二", "x\u0085y"]]})
    cases.append({"name": "整理人设", "calls": [
        {"fn": "personaCleaned", "persona": {"nickname": "  一个超级超级长的称呼  ", "catchphrases": ["绝了", "绝了", " ", "冲\n鸭"] + [f"口头禅{i}" for i in range(8)],
                                             "style": "风" * 300, "relationship": "\n朋友\n", "examples": ["例" * 50, "", "好"]}},
        {"fn": "personaCleaned", "persona": {"nickname": "👨‍👩‍👧👨‍👩‍👧👨‍👩‍👧👨‍👩‍👧👨‍👩‍👧👨‍👩‍👧👨‍👩‍👧👨‍👩‍👧👨‍👩‍👧"}},
    ]})
    # 发给模型的提示词（W1.6：按语言从 prompt.json 拼。Mac 说「Mac 桌面」、Windows 说「Windows 桌面」，比的时候换过来）
    full = {"nickname": "老板", "catchphrases": ["绝了", "冲冲冲"], "style": "爱抬杠，但很照顾人", "relationship": "大学室友",
            "examples": ["你又熬夜？", "明天别喊困啊"]}
    english = {"nickname": "Sam", "catchphrases": ["no way"], "style": "teasing but caring", "relationship": "college roommate",
               "examples": ["Up late again?"]}
    prompts = []
    for q, persona in [("easygoing", {}), ("tsundere", full), ("lazy", english), ("clingy", {"nickname": "사장님"}), ("lively", {"catchphrases": ["a", "b", "c"]})]:
        prompts.append({"fn": "promptSystem", "name": "团子", "personality": q, "persona": persona})
        prompts.append({"fn": "promptBook", "name": "Mochi", "personality": q, "persona": persona})
    prompts += [{"fn": "promptRequest", "details": d} for d in [True, False]]
    prompts += [{"fn": "promptChat", "history": h, "message": m, "today": t} for h, m, t in [
        ([["you", "在吗"], ["pet", "在呀"]], "今天好累", ["现在是星期五 23:10", "今天截了 2 次屏"]),
        ([["pet", "hi"], ["you", "a"], ["you", "b"]], "c", []),
        ([], "only me", ["one thing"]),
    ]]
    cases.append({"name": "发给模型的提示词", "calls": prompts})
    cases.append({"name": "台词本的指纹和语言", "calls": [
        {"fn": "fingerprint", "name": n, "personality": q, "persona": p, "details": d}
        for n, q, p, d in [("团子", "easygoing", {}, False), ("团子", "easygoing", {}, True), ("Mochi", "tsundere", full, False),
                           ("모찌", "lazy", english, True)]
    ] + [{"fn": "bookUsable", "language": l} for l in [None, "zh-Hans", "en", "ko", "fr"]]})
    rubs = []
    for n in range(10):
        r = random.Random(5000 + n)
        x, pts = 100.0, []
        for _ in range(r.randint(30, 200)):
            x += r.choice([-1, 1]) * r.uniform(0, 25)
            pts.append([round(x, 2), r.random() < 0.9, r.choice([1 / 60, 1 / 30])])
        rubs.append({"fn": "rub", "points": pts})
    cases.append({"name": "摸头检测", "calls": rubs})
    cases.append({"name": "番茄钟的时间显示", "calls": [{"fn": "clock", "seconds": s} for s in
                                                [0, 0.1, 0.9, 1, 59.01, 60, 61, 1500, 1499.5, 3599.999, 3600, 36000]]})
    return cases


def write(name, cases):
    OUT.mkdir(exist_ok=True)
    text = json.dumps({"说明": "由 make_questions.py 生成，别手改", "cases": cases}, ensure_ascii=False, indent=1)
    (OUT / f"{name}.json").write_text(text + "\n", encoding="utf-8", newline="\n")
    print(name, len(cases), "道")


if __name__ == "__main__":
    write("brain", brain_questions())
    write("dispatch", dispatch_questions())
    write("pomodoro", pomodoro_questions())
    write("text", text_questions())
