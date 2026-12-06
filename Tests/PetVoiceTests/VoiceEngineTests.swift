import Foundation
import Testing
@testable import PetVoice
import PetCore

private let turns = [VoiceTurn(.you, "在吗")]

/// 请求：地址、请求头（Key 只在头里）、模型、流式、思考省着用、换模型兜底（Haiku 不发）、只有文字
@Test func claudeRequestShape() throws {
    let r = ClaudeVoiceEngine.request(apiKey: "sk-ant-test-123", model: .opus, system: "人设", turns: turns)
    #expect(r.url?.absoluteString == "https://api.anthropic.com/v1/messages" && r.httpMethod == "POST")
    #expect(r.value(forHTTPHeaderField: "x-api-key") == "sk-ant-test-123")
    #expect(r.value(forHTTPHeaderField: "anthropic-version") == "2026-10-21")
    #expect(r.value(forHTTPHeaderField: "anthropic-beta") == "server-side-fallback-2026-07-01")
    let body = try #require(r.httpBody)
    let text = String(decoding: body, as: UTF8.self)
    #expect(!text.contains("sk-ant-test-123"))                       // Key 不在请求体里
    let j = try #require(try JSONSerialization.jsonObject(with: body) as? [String: Any])
    #expect(j["model"] as? String == "claude-opus-5-5" && j["stream"] as? Bool == true)
    #expect(j["fallbacks"] as? String == "default")
    #expect((j["output_config"] as? [String: Any])?["effort"] as? String == "low")
    #expect(j["thinking"] == nil && j["temperature"] == nil)          // 这个模型思考关不掉，也不收温度
    let msgs = try #require(j["messages"] as? [[String: Any]])
    #expect(msgs.count == 1 && msgs[0]["role"] as? String == "user" && msgs[0]["content"] as? String == "在吗")
    #expect(!text.contains("image") && !text.contains("base64"))     // 只有文字

    let h = ClaudeVoiceEngine.request(apiKey: "k", model: .haiku, system: "s", turns: turns)
    let hj = try #require(try JSONSerialization.jsonObject(with: h.httpBody!) as? [String: Any])
    #expect(hj["fallbacks"] == nil && h.value(forHTTPHeaderField: "anthropic-beta") == nil)
    #expect(hj["model"] as? String == "claude-haiku-5-5")
}

/// 读流式返回：只要回答的字和用量，思考、换模型的标记跳过
@Test func claudeStreamParsing() throws {
    let lines = [
        "event: message_start",
        #"data: {"type":"message_start","message":{"id":"m","usage":{"input_tokens":1500,"output_tokens":1,"cache_read_input_tokens":800,"cache_creation_input_tokens":0}}}"#,
        "",
        #"data: {"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":""}}"#,
        #"data: {"type":"content_block_delta","index":0,"delta":{"type":"thinking_delta","thinking":"想一想"}}"#,
        #"data: {"type":"content_block_start","index":1,"content_block":{"type":"text","text":""}}"#,
        #"data: {"type":"content_block_delta","index":1,"delta":{"type":"text_delta","text":"老板"}}"#,
        #"data: {"type":"content_block_delta","index":1,"delta":{"type":"text_delta","text":"好哒~"}}"#,
        #"data: {"type":"message_delta","delta":{"stop_reason":"end_turn"},"usage":{"output_tokens":120}}"#,
        #"data: {"type":"message_stop"}"#,
    ]
    var p = ClaudeStreamParser()
    var events: [VoiceEvent] = []
    for l in lines { events += try p.feed(l) }
    try p.finish()
    #expect(p.done)
    let text = events.compactMap { if case .text(let t) = $0 { return t } else { return nil } }.joined()
    #expect(text == "老板好哒~")
    let usage = events.reduce(VoiceUsage()) { if case .usage(let u) = $1 { return $0 + u } else { return $0 } }
    #expect(usage == VoiceUsage(input: 1500, output: 120, cacheRead: 800, cacheWrite: 0))   // 输出不算两遍
}

/// 最后被拒绝：报错（前面的半句不算数）；什么都没说也报错；流里报错
@Test func claudeStreamRefusalAndErrors() throws {
    var p = ClaudeStreamParser()
    _ = try p.feed(#"data: {"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"半句"}}"#)
    _ = try p.feed(#"data: {"type":"message_delta","delta":{"stop_reason":"refusal"},"usage":{"output_tokens":5}}"#)
    #expect(throws: VoiceError.refused) { try p.finish() }
    let empty = ClaudeStreamParser()
    #expect(throws: VoiceError.self) { try empty.finish() }
    var q = ClaudeStreamParser()
    #expect(throws: VoiceError.overloaded) {
        _ = try q.feed(#"data: {"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}"#)
    }
}

/// HTTP 出错翻译成人话
@Test func claudeHTTPErrors() {
    #expect(ClaudeVoiceEngine.error(status: 401, body: #"{"error":{"type":"authentication_error","message":"invalid x-api-key"}}"#) == .badKey)
    #expect(ClaudeVoiceEngine.error(status: 429, body: "") == .rateLimited)
    #expect(ClaudeVoiceEngine.error(status: 529, body: "") == .overloaded)
    #expect(ClaudeVoiceEngine.error(status: 400, body: #"{"error":{"type":"invalid_request_error","message":"Your credit balance is too low"}}"#) == .noCredit)
    #expect(ClaudeVoiceEngine.error(status: 400, body: #"{"error":{"type":"invalid_request_error","message":"bad"}}"#) == .server(400, "bad"))
    #expect(VoiceError.badKey.message.contains("API Key"))
}

/// 假模型：一个字一个字地吐，最后报用量；能假装出错
@Test func fakeEngine() async throws {
    let e = FakeVoiceEngine(delay: 0)
    var pieces = 0, text = "", usage = VoiceUsage()
    for try await ev in e.reply(system: "", turns: [VoiceTurn(.you, "今天好累\n在吗")]) {
        switch ev { case .text(let t): pieces += 1; text += t; case .usage(let u): usage = u }
    }
    #expect(text == "（假模型）收到：在吗" && pieces == text.count && usage.input == 1200)
    let bad = FakeVoiceEngine(delay: 0, failWith: .badKey)
    await #expect(throws: VoiceError.badKey) { _ = try await bad.complete(system: "", turns: turns) }
}

/// Key：显示时只露头尾；粘贴进来的整理一下，不像 Key 的不收
@Test func keyMaskAndClean() {
    #expect(KeyMask.mask("sk-ant-api03-abcdefghijklmnop-1a2b") == "sk-ant-…1a2b")
    #expect(KeyMask.clean("  sk-ant-api03-abcdefghij\n klmnop ") == "sk-ant-api03-abcdefghijklmnop")
    #expect(KeyMask.clean("短") == nil && KeyMask.clean("这不是钥匙这不是钥匙这不是钥匙这不是钥匙") == nil)
    let m = MemoryKeyStore()
    #expect(m.read() == nil && m.save("sk-ant-api03-abcdefghijklmnop") && m.masked() == "sk-ant-…mnop")
    m.delete()
    #expect(m.read() == nil)
}

/// 本机模型：聊天记录排成一段
@Test func applePromptFlatten() {
    #expect(AppleVoice.prompt([VoiceTurn(.you, "在吗")]) == "在吗")
    let p = AppleVoice.prompt([VoiceTurn(.you, "早"), VoiceTurn(.pet, "早呀"), VoiceTurn(.you, "吃了吗")])
    #expect(p == "最近的聊天：\n用户：早\n你：早呀\n\n用户刚说：\n吃了吗")
}

/// 写台词本的请求：结构化输出（JSON Schema）、effort 还是 low、多留 token；聊天的请求没有 format
@Test func claudeBookRequest() throws {
    let r = ClaudeVoiceEngine.request(apiKey: "k", model: .opus, system: "人设", turns: [VoiceTurn(.you, "写台词本")],
                                      schema: LineBookPrompt.schema, maxTokens: ClaudeVoiceEngine.bookMaxTokens)
    let j = try #require(try JSONSerialization.jsonObject(with: r.httpBody!) as? [String: Any])
    let out = try #require(j["output_config"] as? [String: Any])
    let format = try #require(out["format"] as? [String: Any])
    #expect(out["effort"] as? String == "low" && format["type"] as? String == "json_schema")
    #expect(((format["schema"] as? [String: Any])?["required"] as? [String])?.count == LineKey.allCases.count)
    #expect(j["max_tokens"] as? Int == 8000)
    let chat = ClaudeVoiceEngine.request(apiKey: "k", model: .opus, system: "s", turns: turns)
    let cj = try #require(try JSONSerialization.jsonObject(with: chat.httpBody!) as? [String: Any])
    #expect((cj["output_config"] as? [String: Any])?["format"] == nil && cj["max_tokens"] as? Int == 2000)
}

/// 假台词本：读得出来，不合格的那句被丢掉
@Test func fakeBookParses() async throws {
    let r = try await FakeVoiceEngine(delay: 0).write(system: "", prompt: "", schema: nil)
    let lines = try #require(LineBook.parse(r.text, details: false))
    #expect(lines.count == LineKey.allCases.count - 1)                // 只有带 {文件名} 的下载那种没有能用的
    #expect(lines["batteryLow"] == ["（假台词本）只剩 {电量} 了"])
    #expect(LineBook.parse(r.text, details: true)?["downloaded"] == ["（假台词本）{文件名} 到了"])
}
