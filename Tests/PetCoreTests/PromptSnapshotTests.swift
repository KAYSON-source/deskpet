import Foundation
import Testing
@testable import PetCore

// 中文提示词的快照（多语言 L4）：提示词搬进文字表以后，中文的必须和搬之前一字不差。
// Fixtures/prompt-zh.txt 是搬之前的代码生成的；没有这个文件时（第一次）写一份
@Suite struct PromptSnapshotTests {
    static let fixture = URL(fileURLWithPath: #filePath).deletingLastPathComponent()
        .appendingPathComponent("Fixtures/prompt-zh.txt")

    static func render() -> String {
        var full = PetPersona()
        full.nickname = "老板"; full.catchphrases = ["绝了", "冲冲冲"]; full.style = "爱抬杠，但很照顾人"
        full.relationship = "大学室友"; full.examples = ["你又熬夜？", "明天别喊困啊"]
        var out: [String] = []
        for (p, persona) in [(PetPersonality.easygoing, PetPersona()), (.tsundere, full)] {
            out.append("== system \(p.rawValue)\n" + VoicePrompt.system(name: "团子", personality: p, persona: persona))
            out.append("== book system \(p.rawValue)\n" + LineBookPrompt.system(name: "团子", personality: p, persona: persona))
        }
        out.append("== book request details\n" + LineBookPrompt.request(details: true))
        out.append("== book request no details\n" + LineBookPrompt.request(details: false))
        let turns = VoicePrompt.chat(history: [VoiceTurn(.you, "在吗"), VoiceTurn(.pet, "在呀")], message: "今天好累",
                                     today: ["现在是星期五 23:10", "今天截了 2 次屏"])
        out.append("== chat\n" + turns.map { "\($0.who == .you ? "you" : "pet"): \($0.text)" }.joined(separator: "\n"))
        return out.joined(separator: "\n\n") + "\n"
    }

    @Test func chinesePromptsUnchanged() throws {
        guard Tr.language == Tr.base else { return }   // 快照是中文的
        let now = Self.render()
        guard let saved = try? String(contentsOf: Self.fixture, encoding: .utf8) else {
            try now.write(to: Self.fixture, atomically: true, encoding: .utf8)
            return
        }
        // 不一样时把这次的写到 prompt-zh.txt.new，方便对比
        if now != saved { try? now.write(to: Self.fixture.appendingPathExtension("new"), atomically: true, encoding: .utf8) }
        #expect(now == saved, "中文提示词变了（这次的在 Fixtures/prompt-zh.txt.new）")
    }
}
