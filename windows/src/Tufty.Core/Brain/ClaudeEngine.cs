using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Tufty.Core;

// Claude：直接调 Anthropic 的 Messages API（和 Mac 版 ClaudeEngine.swift 一样用 HTTPS 发，不装额外的库），流式返回。
// 只发文字：人设、聊天记录。API Key 只放在请求头里，不写日志、不存设置文件
public sealed class ClaudeVoiceEngine(string apiKey, ClaudeModel model) : IVoiceEngine
{
    public static readonly Uri Endpoint = new("https://api.anthropic.com/v1/messages");
    public const string ApiVersion = "2026-10-21";
    public const string FallbackBeta = "server-side-fallback-2026-07-01";
    /// 回答很短，但模型会先想一想（思考也算在这里面）：留够，免得话说一半被截断
    public const int MaxTokens = 2000;
    public const int BookMaxTokens = 8000;
    static readonly HttpClient http = new() { Timeout = System.Threading.Timeout.InfiniteTimeSpan };

    public ClaudeModel Model { get; } = model;
    /// 等多久没回音就算超时（聊天 40 秒，写台词本 150 秒）
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(40);
    /// 单元测试换成假的服务器
    public HttpMessageHandler? Handler { get; init; }

    public IAsyncEnumerable<VoiceEvent> Reply(string system, IReadOnlyList<VoiceTurn> turns, CancellationToken ct = default) =>
        Stream(Request(apiKey, Model, system, turns), Timeout, ct);

    /// 写台词本：结构化输出保证是那个格式的 JSON；写得长，多留点 token、多等一会儿
    public async Task<(string Text, VoiceUsage Usage)> Write(string system, string prompt, string? schema, CancellationToken ct = default)
    {
        var r = Request(apiKey, Model, system, [new VoiceTurn(ChatWho.You, prompt)], schema, BookMaxTokens);
        var text = new StringBuilder();
        var usage = new VoiceUsage();
        await foreach (var e in Stream(r, TimeSpan.FromSeconds(150), ct))
        {
            if (e is VoiceEvent.Text t) text.Append(t.Value);
            else if (e is VoiceEvent.Usage u) usage += u.Value;
        }
        return (text.ToString(), usage);
    }

    async IAsyncEnumerable<VoiceEvent> Stream(HttpRequestMessage request, TimeSpan timeout, [EnumeratorCancellation] CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        var client = Handler != null ? new HttpClient(Handler, disposeHandler: false) { Timeout = System.Threading.Timeout.InfiniteTimeSpan } : http;
        HttpResponseMessage response;
        try { response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token); }
        catch (Exception e) { throw Error(e, ct); }
        using var _ = response;
        StreamReader reader;
        try
        {
            if (response.StatusCode != HttpStatusCode.OK)
            {
                var body = await response.Content.ReadAsStringAsync(limit.Token);
                throw Error((int)response.StatusCode, body.Length > 4000 ? body[..4000] : body);
            }
            reader = new StreamReader(await response.Content.ReadAsStreamAsync(limit.Token), Encoding.UTF8);
        }
        catch (VoiceError) { throw; }
        catch (Exception e) { throw Error(e, ct); }
        using var __ = reader;
        var parser = new ClaudeStreamParser();
        while (!parser.Done)
        {
            string? line;
            try { line = await reader.ReadLineAsync(limit.Token); }
            catch (Exception e) { throw Error(e, ct); }
            if (line == null) break;
            foreach (var ev in parser.Feed(line)) yield return ev;
        }
        parser.Finish();
    }

    // MARK: 请求长什么样（纯函数，单元测试检查）

    /// 请求体（JSON）。思考关不掉，用 effort low 让它快一点、省一点；
    /// 被安全规则拒绝时让服务器换一个模型接着答（Haiku 没有这个功能，不发）；
    /// 顶层的缓存标记让人设 + 聊天记录在几分钟内复用（太短的话服务器自己不缓存，不收钱）
    public static JsonObject Body(ClaudeModel model, string system, IReadOnlyList<VoiceTurn> turns, string? schema = null, int maxTokens = MaxTokens)
    {
        var output = new JsonObject { ["effort"] = "low" };
        if (schema != null && JsonNode.Parse(schema) is { } s) output["format"] = new JsonObject { ["type"] = "json_schema", ["schema"] = s };
        var messages = new JsonArray();
        foreach (var t in turns)
            messages.Add(new JsonObject { ["role"] = t.Who == ChatWho.You ? "user" : "assistant", ["content"] = t.Text });
        var b = new JsonObject
        {
            ["model"] = model.Id(),
            ["max_tokens"] = maxTokens,
            ["stream"] = true,
            ["system"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = system }),
            ["messages"] = messages,
            ["output_config"] = output,
            ["cache_control"] = new JsonObject { ["type"] = "ephemeral" },
        };
        if (model.HasServerFallback()) b["fallbacks"] = "default";
        return b;
    }

    public static HttpRequestMessage Request(string apiKey, ClaudeModel model, string system, IReadOnlyList<VoiceTurn> turns,
                                             string? schema = null, int maxTokens = MaxTokens)
    {
        var r = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new StringContent(Body(model, system, turns, schema, maxTokens).ToJsonString(), Encoding.UTF8, "application/json"),
        };
        r.Headers.TryAddWithoutValidation("x-api-key", apiKey);
        r.Headers.Add("anthropic-version", ApiVersion);
        if (model.HasServerFallback()) r.Headers.Add("anthropic-beta", FallbackBeta);
        return r;
    }

    // MARK: 出错

    /// HTTP 不是 200：按状态码和返回的错误类型翻译成人话
    public static VoiceError Error(int status, string body)
    {
        string type = "", msg = "";
        try
        {
            if (JsonNode.Parse(body)?["error"] is JsonObject e)
            {
                type = (string?)e["type"] ?? "";
                msg = (string?)e["message"] ?? "";
            }
        }
        catch (JsonException) { }
        return status switch
        {
            401 => new VoiceError(VoiceErrorKind.BadKey),
            403 when type is "permission_error" or "authentication_error" => new VoiceError(VoiceErrorKind.BadKey),
            402 => new VoiceError(VoiceErrorKind.NoCredit),
            400 when msg.Contains("credit balance", StringComparison.OrdinalIgnoreCase) => new VoiceError(VoiceErrorKind.NoCredit),
            429 => new VoiceError(VoiceErrorKind.RateLimited),
            529 => new VoiceError(VoiceErrorKind.Overloaded),
            >= 500 and <= 599 when type == "overloaded_error" => new VoiceError(VoiceErrorKind.Overloaded),
            _ => VoiceError.Server(status, msg.Length > 80 ? msg[..80] : msg),
        };
    }

    /// 连不上、等太久、被取消
    public static Exception Error(Exception e, CancellationToken caller)
    {
        if (e is VoiceError) return e;
        if (e is OperationCanceledException)
            return caller.IsCancellationRequested ? e : new VoiceError(VoiceErrorKind.Timeout);
        for (var x = e; x != null; x = x.InnerException)
            if (x is SocketException or HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError })
                return new VoiceError(VoiceErrorKind.Offline);
        return VoiceError.Server(0, e.Message.Length > 80 ? e.Message[..80] : e.Message);
    }
}

/// 读 Claude 的流式返回（一行一行喂进来）：只要回答里的字和用量，思考、换模型的标记都跳过。
/// 最后的结果是「拒绝」就报错（前面吐出来的半句不算数，App 退回内置台词）
public sealed class ClaudeStreamParser
{
    public bool Done { get; private set; }
    string? stopReason;
    bool sawText;
    /// 已经报过多少输出 token（开头报一点，后面报的是累计数：只报多出来的，免得算两遍）
    int reportedOutput;

    public List<VoiceEvent> Feed(string line)
    {
        if (!line.StartsWith("data:", StringComparison.Ordinal)) return [];
        JsonObject? obj;
        try { obj = JsonNode.Parse(line[5..].Trim()) as JsonObject; }
        catch (JsonException) { return []; }
        if (obj?["type"] is not JsonValue tv || tv.GetValueKind() != JsonValueKind.String) return [];
        switch ((string)tv!)
        {
            case "message_start":
                var u = obj["message"]?["usage"] as JsonObject;
                reportedOutput = Int(u?["output_tokens"]);
                return [new VoiceEvent.Usage(new VoiceUsage(Int(u?["input_tokens"]), Int(u?["output_tokens"]),
                    Int(u?["cache_read_input_tokens"]), Int(u?["cache_creation_input_tokens"])))];
            case "content_block_delta":
                if (obj["delta"] is not JsonObject d || Str(d["type"]) != "text_delta" || Str(d["text"]) is not { Length: > 0 } t) return [];
                sawText = true;
                return [new VoiceEvent.Text(t)];
            case "message_delta":
                if (Str(obj["delta"]?["stop_reason"]) is { } r) stopReason = r;
                int output = Int(obj["usage"]?["output_tokens"]);
                if (output <= reportedOutput) return [];
                var more = output - reportedOutput;
                reportedOutput = output;
                return [new VoiceEvent.Usage(new VoiceUsage(Output: more))];
            case "message_stop":
                Done = true;
                return [];
            case "error":
                var e = obj["error"] as JsonObject;
                var et = Str(e?["type"]) ?? "";
                if (et == "overloaded_error") throw new VoiceError(VoiceErrorKind.Overloaded);
                var m = Str(e?["message"]) ?? et;
                throw VoiceError.Server(0, m.Length > 80 ? m[..80] : m);
            default:
                return [];
        }
    }

    /// 流结束了：被拒绝、什么都没说就报错
    public void Finish()
    {
        if (stopReason == "refusal") throw new VoiceError(VoiceErrorKind.Refused);
        if (!sawText) throw VoiceError.Server(0, Text.One("engine.error.silent"));
    }

    static string? Str(JsonNode? n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? (string?)v : null;
    static int Int(JsonNode? n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.Number ? (int)v.GetValue<double>() : 0;
}
