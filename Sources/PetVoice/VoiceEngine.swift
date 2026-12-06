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
        case .noKey: return "还没有填 API Key"
        case .badKey: return "API Key 不对（或者被删掉了）"
        case .noCredit: return "Claude 账户余额不够了"
        case .rateLimited: return "说得太快了，等一会儿再试"
        case .overloaded: return "Claude 现在太忙，等一会儿再试"
        case .refused: return "这句模型不肯回答"
        case .offline: return "连不上网"
        case .timeout: return "等太久没回音"
        case .unavailable(let why): return why
        case .server(let code, let msg): return "出错了（\(code)）\(msg.isEmpty ? "" : "：\(msg)")"
        }
    }
}

/// 一张嘴
package protocol VoiceEngine: Sendable {
    /// - system: 人设和说话规则（`VoicePrompt.system`）
    /// - turns: 聊天记录，最后一句是你说的（`VoicePrompt.chat`）
    func reply(system: String, turns: [VoiceTurn]) -> AsyncThrowingStream<VoiceEvent, Error>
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
        return "（假模型）收到：\(said.prefix(12))"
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
