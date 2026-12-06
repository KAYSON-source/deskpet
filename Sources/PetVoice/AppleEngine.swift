import Foundation
import PetCore
#if canImport(FoundationModels)
import FoundationModels
#endif

// Apple 本机模型（macOS 26 的 FoundationModels）：免费、不联网、不出电脑。
// 要这台 Mac 打开「Apple 智能」并下载好模型；不能用时设置页说明原因

package enum AppleVoice {
    /// 现在能不能用；不能用的话为什么（给你看的话）
    package static func status() -> (ok: Bool, why: String) {
        #if canImport(FoundationModels)
        if #available(macOS 26, *) {
            switch SystemLanguageModel.default.availability {
            case .available:
                return (true, "可以用：在这台 Mac 上生成，不联网、不花钱")
            case .unavailable(.appleIntelligenceNotEnabled):
                return (false, "要先打开「Apple 智能」：系统设置 → Apple 智能与 Siri")
            case .unavailable(.modelNotReady):
                return (false, "本机模型还没准备好（一般是还在下载），过一会儿再看")
            case .unavailable(.deviceNotEligible):
                return (false, "这台 Mac 不支持 Apple 智能")
            case .unavailable:
                return (false, "本机模型现在用不了")
            }
        }
        #endif
        return (false, "要 macOS 26 以上才有本机模型")
    }

    /// 能用的话给一张嘴，不能用就是 nil
    package static func engine() -> VoiceEngine? {
        #if canImport(FoundationModels)
        if #available(macOS 26, *), status().ok { return AppleVoiceEngine() }
        #endif
        return nil
    }

    /// 本机模型一次只吃一段话：把聊天记录排成一段
    package static func prompt(_ turns: [VoiceTurn]) -> String {
        guard let last = turns.last else { return "" }
        let before = turns.dropLast()
        if before.isEmpty { return last.text }
        let log = before.map { ($0.who == .you ? "用户：" : "你：") + $0.text }.joined(separator: "\n")
        return "最近的聊天：\n\(log)\n\n用户刚说：\n\(last.text)"
    }
}

#if canImport(FoundationModels)
@available(macOS 26, *)
struct AppleVoiceEngine: VoiceEngine {
    /// 写台词本：本机模型没有结构化输出（要宏，这台电脑编译不了），靠请求里说清楚要 JSON，读的时候再检查
    func write(system: String, prompt: String, schema: String?) async throws -> (text: String, usage: VoiceUsage) {
        do {
            let session = LanguageModelSession(instructions: system)
            let r = try await session.respond(to: prompt)
            return (r.content, VoiceUsage())
        } catch let e as LanguageModelSession.GenerationError {
            throw Self.error(e)
        } catch let e as VoiceError {
            throw e
        } catch {
            throw VoiceError.server(0, error.localizedDescription)
        }
    }

    static func error(_ e: LanguageModelSession.GenerationError) -> VoiceError {
        switch e {
        case .guardrailViolation, .refusal: return .refused
        case .assetsUnavailable: return .unavailable(AppleVoice.status().why)
        default: return .server(0, e.localizedDescription)
        }
    }

    func reply(system: String, turns: [VoiceTurn]) -> AsyncThrowingStream<VoiceEvent, Error> {
        AsyncThrowingStream { c in
            let task = Task {
                do {
                    let session = LanguageModelSession(instructions: system)
                    var said = ""
                    // 每次拿到的是「到现在为止的整句」：只把多出来的那段吐出去
                    for try await snap in session.streamResponse(to: AppleVoice.prompt(turns)) {
                        let now = snap.content
                        if now.hasPrefix(said) {
                            let more = String(now.dropFirst(said.count))
                            if !more.isEmpty { c.yield(.text(more)) }
                        }
                        said = now
                    }
                    if said.isEmpty { throw VoiceError.server(0, "没有说话") }
                    c.finish()
                } catch let e as VoiceError {
                    c.finish(throwing: e)
                } catch let e as LanguageModelSession.GenerationError {
                    c.finish(throwing: Self.error(e))
                } catch {
                    c.finish(throwing: VoiceError.server(0, error.localizedDescription))
                }
            }
            c.onTermination = { _ in task.cancel() }
        }
    }
}
#endif
