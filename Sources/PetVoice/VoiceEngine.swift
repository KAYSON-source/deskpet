import Foundation
import PetCore

// 会说话的「嘴」：给它人设（system）和聊天记录，它一个字一个字地吐回答。
// 三种：Claude（用你的 API Key 联网）、Apple 本机模型（免费、不出电脑）、假模型（自测用，不花钱）

/// 吐出来的东西
package enum VoiceEvent: Equatable, Sendable {
    /// 新的一小段字（接在前面后面）
    case text(String)
    /// 这次用了多少 token（算钱用；本机模型没有）
    case usage(VoiceUsage)
}

/// 出错了（一律退回内置台词，设置页「试一试」时把原因告诉你）
package enum VoiceError: Error, Equatable, Sendable {
    case noKey
    case badKey
    case noCredit
    case rateLimited
    case overloaded
    case refused
    case offline
    case timeout
    case unavailable(String)
    case server(Int, String)

    /// 给你看的原因
    package var message: String {
        switch self {
        case .noKey: return Tr.s("engine.error.no_key")
        case .badKey: return Tr.s("engine.error.bad_key")
        case .noCredit: return Tr.s("engine.error.no_credit")
        case .rateLimited: return Tr.s("engine.error.rate_limited")
        case .overloaded: return Tr.s("engine.error.overloaded")
        case .refused: return Tr.s("engine.error.refused")
        case .offline: return Tr.s("engine.error.offline")
        case .timeout: return Tr.s("engine.error.timeout")
        case .unavailable(let why): return why
        case .server(let code, let msg):
            return msg.isEmpty ? Tr.s("engine.error.server", ["代码": "\(code)"])   // tr:keep 填空
                               : Tr.s("engine.error.server.detail", ["代码": "\(code)", "原因": msg])   // tr:keep 填空
        }
    }
}

/// 一张嘴
package protocol VoiceEngine: Sendable {
    /// - system: 人设和说话规则（`VoicePrompt.system`）
    /// - turns: 聊天记录，最后一句是你说的（`VoicePrompt.chat`）
    func reply(system: String, turns: [VoiceTurn]) -> AsyncThrowingStream<VoiceEvent, Error>

    /// 写一段东西（台词本）：一次给全，不用一个字一个字地出。
    /// schema = 要的 JSON 格式（Claude 用结构化输出保证格式；本机模型只能靠请求里说清楚）
    func write(system: String, prompt: String, schema: String?) async throws -> (text: String, usage: VoiceUsage)
}

package extension VoiceEngine {
    /// 等它说完：整句话 + 用了多少
    func complete(system: String, turns: [VoiceTurn]) async throws -> (text: String, usage: VoiceUsage) {
        var text = "", usage = VoiceUsage()
        for try await e in reply(system: system, turns: turns) {
            switch e {
            case .text(let t): text += t
            case .usage(let u): usage = usage + u
            }
        }
        return (text, usage)
    }
}

/// 假模型（自测、数据副本用）：不联网、不花钱，回答固定，一个字一个字地吐
package struct FakeVoiceEngine: VoiceEngine {
    /// 每个字之间停多久（秒）
    package var delay: Double
    /// 每次算多少 token（让花费那一栏有数可看）
    package var usage: VoiceUsage
    /// 不是 nil：直接报这个错
    package var failWith: VoiceError?

    package init(delay: Double = 0.03, usage: VoiceUsage = VoiceUsage(input: 1200, output: 60), failWith: VoiceError? = nil) {
        self.delay = delay; self.usage = usage; self.failWith = failWith
    }

    /// 它会怎么回答（自测拿来对）
    package static func answer(to turns: [VoiceTurn]) -> String {
        let said = turns.last?.text.split(separator: "\n").last.map(String.init) ?? ""
        return "（假模型）收到：\(said.prefix(12))"   // tr:keep 假模型只在自测、数据副本里用，自测按原文对
    }

    /// 假台词本：每种事几句，有几句带占位符，还混了一句不合格的（自测检查会被丢掉）
    package static func book() -> String {
        var obj: [String: [String]] = [:]
        for k in LineKey.allCases { obj[k.rawValue] = ["（假台词本）\(k.rawValue) 一", "（假台词本）\(k.rawValue) 二"] }   // tr:keep 假模型（自测用）
        obj["batteryLow"] = ["（假台词本）只剩 {电量} 了", "（假台词本）{密码}"]   // tr:keep 假模型（自测用）
        obj["meetingSoon"] = ["（假台词本）{时间} 开「{会议}」", "（假台词本）{时间} 有会"]   // tr:keep 假模型（自测用）
        obj["downloaded"] = ["（假台词本）{文件名} 到了"]   // tr:keep 假模型（自测用）
        obj["gameOpened"] = ["（假台词本）在玩 {App} 呀", "（假台词本）玩游戏呢"]   // tr:keep 假模型（自测用）
        let d = (try? JSONSerialization.data(withJSONObject: obj, options: [.sortedKeys])) ?? Data()
        return String(decoding: d, as: UTF8.self)
    }

    package func write(system: String, prompt: String, schema: String?) async throws -> (text: String, usage: VoiceUsage) {
        if let failWith { throw failWith }
        if delay > 0 { try? await Task.sleep(for: .seconds(delay * 10)) }
        return (Self.book(), VoiceUsage(input: 1500, output: 1800))
    }

    package func reply(system: String, turns: [VoiceTurn]) -> AsyncThrowingStream<VoiceEvent, Error> {
        let text = Self.answer(to: turns), delay = delay, usage = usage, failWith = failWith
        return AsyncThrowingStream { c in
            let task = Task {
                if let failWith { c.finish(throwing: failWith); return }
                for ch in text {
                    if delay > 0 { try? await Task.sleep(for: .seconds(delay)) }
                    if Task.isCancelled { break }
                    c.yield(.text(String(ch)))
                }
                c.yield(.usage(usage))
                c.finish()
            }
            c.onTermination = { _ in task.cancel() }
        }
    }
}
