import Foundation
import PetCore

// Claude：直接调 Anthropic 的 Messages API（Swift 没有官方 SDK，用 URLSession 发 HTTPS），流式返回。
// 只发文字：人设、聊天记录。API Key 只放在请求头里，不写日志、不存设置文件

package struct ClaudeVoiceEngine: VoiceEngine {
    package static let endpoint = URL(string: "https://api.anthropic.com/v1/messages")!
    package static let apiVersion = "2026-10-21"
    package static let fallbackBeta = "server-side-fallback-2026-07-01"
    /// 回答很短，但模型会先想一想（思考也算在这里面）：留够，免得话说一半被截断
    package static let maxTokens = 2000

    package let apiKey: String
    package let model: ClaudeModel
    package var timeout: TimeInterval = 40
    package var onUsage: (@Sendable (VoiceUsage) -> Void)?

    package init(apiKey: String, model: ClaudeModel) {
        self.apiKey = apiKey; self.model = model
    }

    package func reply(system: String, turns: [VoiceTurn]) -> AsyncThrowingStream<VoiceEvent, Error> {
        stream(Self.request(apiKey: apiKey, model: model, system: system, turns: turns, timeout: timeout))
    }

    /// 写台词本：结构化输出保证是那个格式的 JSON；写得长，多留点 token、多等一会儿
    package func write(system: String, prompt: String, schema: String?) async throws -> (text: String, usage: VoiceUsage) {
        let r = Self.request(apiKey: apiKey, model: model, system: system, turns: [VoiceTurn(.you, prompt)],
                             schema: schema, maxTokens: Self.bookMaxTokens, timeout: 150)
        var text = "", usage = VoiceUsage()
        for try await e in stream(r) {
            switch e {
            case .text(let t): text += t
            case .usage(let u): usage = usage + u
            }
        }
        return (text, usage)
    }

    package static let bookMaxTokens = 8000

    private func stream(_ request: URLRequest) -> AsyncThrowingStream<VoiceEvent, Error> {
        AsyncThrowingStream { c in
            let task = Task {
                do {
                    let (bytes, response) = try await URLSession.shared.bytes(for: request)
                    let status = (response as? HTTPURLResponse)?.statusCode ?? 0
                    guard status == 200 else {
                        var body = ""
                        for try await line in bytes.lines { body += line; if body.count > 4000 { break } }
                        throw Self.error(status: status, body: body)
                    }
                    var parser = ClaudeStreamParser()
                    for try await line in bytes.lines {
                        for e in try parser.feed(line) {
                            if case .usage(let delta) = e { onUsage?(delta) }
                            c.yield(e)
                        }
                        if parser.done { break }
                    }
                    try parser.finish()
                    c.finish()
                } catch let e as VoiceError {
                    c.finish(throwing: e)
                } catch let e as URLError {
                    c.finish(throwing: Self.error(e))
                } catch {
                    c.finish(throwing: VoiceError.server(0, error.localizedDescription))
                }
            }
            c.onTermination = { _ in task.cancel() }
        }
    }

    // MARK: 请求长什么样（纯函数，单元测试检查）

    /// 请求体（JSON）。思考关不掉，用 effort low 让它快一点、省一点；
    /// 被安全规则拒绝时让服务器换一个模型接着答（Haiku 没有这个功能，不发）；
    /// 顶层的缓存标记让人设 + 聊天记录在几分钟内复用（太短的话服务器自己不缓存，不收钱）
    package static func body(model: ClaudeModel, system: String, turns: [VoiceTurn], schema: String? = nil,
                             maxTokens: Int = maxTokens) -> [String: Any] {
        var output: [String: Any] = ["effort": "low"]
        if let schema, let s = try? JSONSerialization.jsonObject(with: Data(schema.utf8)) {
            output["format"] = ["type": "json_schema", "schema": s]
        }
        var b: [String: Any] = [
            "model": model.rawValue,
            "max_tokens": maxTokens,
            "stream": true,
            "system": [["type": "text", "text": system]],
            "messages": turns.map { ["role": $0.who == .you ? "user" : "assistant", "content": $0.text] },
            "output_config": output,
            "cache_control": ["type": "ephemeral"],
        ]
        if model.hasServerFallback { b["fallbacks"] = "default" }
        return b
    }

    package static func request(apiKey: String, model: ClaudeModel, system: String, turns: [VoiceTurn],
                                schema: String? = nil, maxTokens: Int = maxTokens, timeout: TimeInterval = 40) -> URLRequest {
        var r = URLRequest(url: endpoint, timeoutInterval: timeout)
        r.httpMethod = "POST"
        r.setValue("application/json", forHTTPHeaderField: "Content-Type")
        r.setValue(apiKey, forHTTPHeaderField: "x-api-key")
        r.setValue(apiVersion, forHTTPHeaderField: "anthropic-version")
        if model.hasServerFallback { r.setValue(fallbackBeta, forHTTPHeaderField: "anthropic-beta") }
        r.httpBody = try? JSONSerialization.data(withJSONObject: body(model: model, system: system, turns: turns,
                                                                      schema: schema, maxTokens: maxTokens),
                                                 options: [.sortedKeys])
        return r
    }

    // MARK: 出错

    /// HTTP 不是 200：按状态码和返回的错误类型翻译成人话
    package static func error(status: Int, body: String) -> VoiceError {
        let json = (try? JSONSerialization.jsonObject(with: Data(body.utf8))) as? [String: Any]
        let err = json?["error"] as? [String: Any]
        let type = err?["type"] as? String ?? ""
        let msg = err?["message"] as? String ?? ""
        switch status {
        case 401: return .badKey
        case 403 where type == "permission_error" || type == "authentication_error": return .badKey
        case 402: return .noCredit
        case 400 where msg.lowercased().contains("credit balance"): return .noCredit
        case 429: return .rateLimited
        case 529: return .overloaded
        case 500...599 where type == "overloaded_error": return .overloaded
        default: return .server(status, String(msg.prefix(80)))
        }
    }

    static func error(_ e: URLError) -> VoiceError {
        switch e.code {
        case .notConnectedToInternet, .networkConnectionLost, .cannotFindHost, .cannotConnectToHost, .dnsLookupFailed:
            return .offline
        case .timedOut: return .timeout
        case .cancelled: return .server(0, Tr.s("engine.error.cancelled"))
        default: return .server(e.errorCode, e.localizedDescription)
        }
    }
}

/// 读 Claude 的流式返回（一行一行喂进来）：只要回答里的字和用量，思考、换模型的标记都跳过。
/// 最后的结果是「拒绝」就报错（前面吐出来的半句不算数，App 退回内置台词）
package struct ClaudeStreamParser {
    package private(set) var done = false
    private var stopReason: String?
    private var sawText = false
    /// 已经报过多少输出 token（开头报一点，后面报的是累计数：只报多出来的，免得算两遍）
    private var reportedOutput = 0

    package init() {}

    package mutating func feed(_ line: String) throws -> [VoiceEvent] {
        guard line.hasPrefix("data:") else { return [] }
        let payload = line.dropFirst(5).trimmingCharacters(in: .whitespaces)
        guard let obj = (try? JSONSerialization.jsonObject(with: Data(payload.utf8))) as? [String: Any],
              let type = obj["type"] as? String else { return [] }
        switch type {
        case "message_start":
            let u = (obj["message"] as? [String: Any])?["usage"] as? [String: Any] ?? [:]
            reportedOutput = Self.int(u["output_tokens"])
            return [.usage(VoiceUsage(input: Self.int(u["input_tokens"]), output: Self.int(u["output_tokens"]),
                                      cacheRead: Self.int(u["cache_read_input_tokens"]),
                                      cacheWrite: Self.int(u["cache_creation_input_tokens"])))]
        case "content_block_delta":
            guard let d = obj["delta"] as? [String: Any], d["type"] as? String == "text_delta",
                  let t = d["text"] as? String, !t.isEmpty else { return [] }
            sawText = true
            return [.text(t)]
        case "message_delta":
            if let r = (obj["delta"] as? [String: Any])?["stop_reason"] as? String { stopReason = r }
            // 这里的 output_tokens 是到目前为止一共多少（开头那次报的输出很少，减掉免得算两遍）
            let u = obj["usage"] as? [String: Any] ?? [:]
            let out = Self.int(u["output_tokens"])
            guard out > reportedOutput else { return [] }
            defer { reportedOutput = out }
            return [.usage(VoiceUsage(output: out - reportedOutput))]
        case "message_stop":
            done = true
            return []
        case "error":
            let e = obj["error"] as? [String: Any] ?? [:]
            let et = e["type"] as? String ?? ""
            throw et == "overloaded_error" ? VoiceError.overloaded
                : VoiceError.server(0, String((e["message"] as? String ?? et).prefix(80)))
        default:
            return []
        }
    }

    /// 流结束了：被拒绝、什么都没说就报错
    package func finish() throws {
        if stopReason == "refusal" { throw VoiceError.refused }
        if !sawText { throw VoiceError.server(0, Tr.s("engine.error.silent")) }
    }

    private static func int(_ v: Any?) -> Int { (v as? NSNumber)?.intValue ?? 0 }
}
