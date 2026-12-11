import Foundation
import Testing
@testable import PetCore

// 拼出来的键（personality.\(rawValue).idle 这种）：每个枚举值都问一遍，文字表里都要有。
// 加了新的性格、联动、帽子……忘了往 text/ 里加，这里会报出来

/// 这些前缀的键是按枚举值拼的（别的测试会故意问不存在的键，所以只看这些前缀）
private let prefixes = [
    "personality.", "link.", "quiet.", "pomodoro.", "frequency.", "tagalongSize.", "tagalong.",
    "hat.", "glasses.", "neck.", "outfit.", "body.", "today.", "pack.", "model.", "voice.",
]

@Suite struct TextKeysTests {
    @Test func everyEnumValueHasItsText() {
        var out: [String] = []

        for p in PetPersonality.allCases {
            out += [p.title, p.blurb, p.sample]
            out += p.idleLines + p.petLines + p.pokeLines + p.eatLines
            out += p.greetLines("阿呆") + p.replyLines + p.raceLines + p.lostFoodLines("阿呆") + p.winLines("阿呆") + p.snuggleLines
            out += ChatFallback.lines(p)
        }
        out += PetBrain.idleLines + PetBrain.petLines + PetBrain.pokeLines + PetBrain.eatLines

        for l in PetLink.allCases {
            out += [l.name, l.detail]
            if let p = l.permission { out.append(p) }
            out += Happening.demo(l).compactMap(\.tagalongLine)
        }
        let more: [Happening] = [.pluggedIn, .overheated, .breakStarted, .meetingEnded, .typedLong,
                                 .batteryLow(18), .gameOpened("x"), .downloaded(name: "a.zip", path: "/tmp/a.zip"),
                                 .meetingSoon(title: "会", time: "10:30")]
        out += more.compactMap(\.tagalongLine)

        out += [QuietReason.fullscreen, .meeting, .focus].map(\.title)
        out += [Pomodoro.Phase.idle, .focus, .shortBreak, .longBreak].map(\.title)
        for f in ReminderFrequency.allCases { out += [f.title, f.detail] }
        out += TagalongSize.allCases.map(\.title)

        out += HatKind.allCases.map(\.name) + GlassesKind.allCases.map(\.name) + NeckKind.allCases.map(\.name)
        out.append(Outfit().summary)
        out.append(Outfit(hat: .beanie, glasses: .shades).summary)
        for t in BodyCatalog.all { out += [t.name, t.blurb] }

        out += DayTally.Kind.allCases.map { $0.line(3) }
        out += [PetPack.ReadError.tooBig, .notAPack, .tooNew(9), .badImage].map(\.message)
        out += ClaudeModel.allCases.map(\.blurb) + VoiceEngineKind.allCases.map(\.title)

        let shown = out.filter { $0.contains("⟦") }
        #expect(shown.isEmpty, "文字表里没有：\(shown)")
        let missing = Tr.missing.filter { k in prefixes.contains { k.hasPrefix($0) } }.sorted()
        #expect(missing.isEmpty, "文字表里没有：\(missing)")
    }

    /// 拼出来的句子和搬之前的一样
    @Test func filledLinesLookTheSame() {
        #expect(PetPersonality.lively.greetLines("阿呆") == ["阿呆! 来玩呀!", "哟吼~ 阿呆!", "比赛跑步吗?"])
        #expect(Happening.meetingSoon(title: "周会", time: "10:30").tagalongLine == "10:30 要开会：周会")
        #expect(Happening.batteryLow(18).tagalongLine == "电量只剩 18% 了")
        #expect(DayTally.Kind.fed.line(3) == "用户今天喂了你 3 个文件")
        #expect(Outfit(hat: .beanie, glasses: .shades).summary == "毛线帽、墨镜")
        #expect(PetSize.label(0.8) == "小一点 · 80%")
        #expect(PetStore.nextDefaultName(taken: ["桌宠 2"]) == "桌宠 3")
        #expect(HotKeySpec(keyCode: 8, key: "C", command: true).problem == "⌘C 是常用的快捷键，换一个吧（可以加上 ⌃ 或 ⌥）")
        #expect(HotKeySpec(keyCode: 20, key: "3", shift: true, command: true).problem == "⌘⇧3 是系统截屏，换一个吧")
        #expect(PersonaFlavor.sample(PetPersona(nickname: "老板"), personality: .easygoing) == "老板，今天也要加油鸭")
    }
}
