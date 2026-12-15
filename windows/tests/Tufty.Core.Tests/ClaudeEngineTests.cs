using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using Tufty.Core;
using Xunit;

namespace Tufty.Core.Tests;

/// Claude 那张嘴（照着 Mac 版 VoiceEngineTests.swift）：请求长什么样、读流式返回、出错的翻译。
/// 不连真的 Claude：网络那一层换成假的服务器
public class ClaudeEngineTests
{
    static readonly List<VoiceTurn> Turns = [new(ChatWho.You, "在吗")];

    static async Task<(HttpRequestMessage R, string Body, JsonObject J)> Make(ClaudeModel m, string? schema = null, int max = ClaudeVoiceEngine.MaxTokens)
    {
        var r = ClaudeVoiceEngine.Request("sk-ant-test-123", m, "人设", Turns, schema, max);
        var body = await r.Content!.ReadAsStringAsync();
        return (r, body, (JsonObject)JsonNode.Parse(body)!);
    }

    static string? Header(HttpRequestMessage r, string name) => r.Headers.TryGetValues(name, out var v) ? string.Join(",", v) : null;

    /// 请求：地址、请求头（Key 只在头里）、模型、流式、思考省着用、换模型兜底（Haiku 不发）、只有文字
    [Fact]
    public async Task RequestShape()
    {
        var (r, body, j) = await Make(ClaudeModel.Opus);
        Assert.Equal("https://api.anthropic.com/v1/messages", r.RequestUri!.ToString());
        Assert.Equal(HttpMethod.Post, r.Method);
        Assert.Equal("sk-ant-test-123", Header(r, "x-api-key"));
        Assert.Equal("2026-10-21", Header(r, "anthropic-version"));
        Assert.Equal("server-side-fallback-2026-07-01", Header(r, "anthropic-beta"));
        Assert.DoesNotContain("sk-ant-test-123", body);                 // Key 不在请求体里
        Assert.Equal("claude-opus-5-5", (string?)j["model"]);
        Assert.True((bool)j["stream"]!);
        Assert.Equal("default", (string?)j["fallbacks"]);
        Assert.Equal("low", (string?)j["output_config"]!["effort"]);
        Assert.Equal("ephemeral", (string?)j["cache_control"]!["type"]);
        Assert.Null(j["thinking"]);
        Assert.Null(j["temperature"]);
        Assert.Null(j["output_config"]!["format"]);
        Assert.Equal(2000, (int)j["max_tokens"]!);
        var msgs = j["messages"]!.AsArray();
        Assert.Single(msgs);
        Assert.Equal("user", (string?)msgs[0]!["role"]);
        Assert.Equal("在吗", (string?)msgs[0]!["content"]);
        Assert.Equal("人设", (string?)j["system"]![0]!["text"]);
        Assert.DoesNotContain("image", body);
        Assert.DoesNotContain("base64", body);

        var (h, _, hj) = await Make(ClaudeModel.Haiku);
        Assert.Null(hj["fallbacks"]);
        Assert.Null(Header(h, "anthropic-beta"));
        Assert.Equal("claude-haiku-5-5", (string?)hj["model"]);
    }

    /// 写台词本的请求：结构化输出（JSON Schema）、effort 还是 low、多留 token
    [Fact]
    public async Task BookRequest()
    {
        var (_, _, j) = await Make(ClaudeModel.Opus, LineBookPrompt.Schema, ClaudeVoiceEngine.BookMaxTokens);
        var fmt = j["output_config"]!["format"]!;
        Assert.Equal("low", (string?)j["output_config"]!["effort"]);
        Assert.Equal("json_schema", (string?)fmt["type"]);
        Assert.Equal(Enum.GetValues<LineKey>().Length, fmt["schema"]!["required"]!.AsArray().Count);
        Assert.Equal(8000, (int)j["max_tokens"]!);
    }

    static readonly string[] Lines =
    [
        "event: message_start",
        """data: {"type":"message_start","message":{"id":"m","usage":{"input_tokens":1500,"output_tokens":1,"cache_read_input_tokens":800,"cache_creation_input_tokens":0}}}""",
        "",
        """data: {"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":""}}""",
        """data: {"type":"content_block_delta","index":0,"delta":{"type":"thinking_delta","thinking":"想一想"}}""",
        """data: {"type":"content_block_start","index":1,"content_block":{"type":"text","text":""}}""",
        """data: {"type":"content_block_delta","index":1,"delta":{"type":"text_delta","text":"老板"}}""",
        """data: {"type":"content_block_delta","index":1,"delta":{"type":"text_delta","text":"好哒~"}}""",
        """data: {"type":"message_delta","delta":{"stop_reason":"end_turn"},"usage":{"output_tokens":120}}""",
        """data: {"type":"message_stop"}""",
    ];

    /// 读流式返回：只要回答的字和用量，思考、换模型的标记跳过；输出不算两遍
    [Fact]
    public void StreamParsing()
    {
        var p = new ClaudeStreamParser();
        var events = Lines.SelectMany(p.Feed).ToList();
        p.Finish();
        Assert.True(p.Done);
        Assert.Equal("老板好哒~", string.Concat(events.OfType<VoiceEvent.Text>().Select(t => t.Value)));
        var usage = events.OfType<VoiceEvent.Usage>().Aggregate(new VoiceUsage(), (a, u) => a + u.Value);
        Assert.Equal(new VoiceUsage(1500, 120, 800, 0), usage);
    }

    /// 最后被拒绝：报错（前面的半句不算数）；什么都没说也报错；流里报错
    [Fact]
    public void StreamRefusalAndErrors()
    {
        var p = new ClaudeStreamParser();
        p.Feed("""data: {"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"半句"}}""");
        p.Feed("""data: {"type":"message_delta","delta":{"stop_reason":"refusal"},"usage":{"output_tokens":5}}""");
        Assert.Equal(VoiceErrorKind.Refused, Assert.Throws<VoiceError>(p.Finish).Kind);
        Assert.Throws<VoiceError>(new ClaudeStreamParser().Finish);
        var q = new ClaudeStreamParser();
        Assert.Equal(VoiceErrorKind.Overloaded, Assert.Throws<VoiceError>(() => q.Feed("""data: {"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}""")).Kind);
        Assert.Empty(q.Feed("data: 不是 JSON"));
    }

    /// HTTP 出错翻译成人话
    [Fact]
    public void HttpErrors()
    {
        Assert.Equal(VoiceErrorKind.BadKey, ClaudeVoiceEngine.Error(401, """{"error":{"type":"authentication_error","message":"invalid x-api-key"}}""").Kind);
        Assert.Equal(VoiceErrorKind.BadKey, ClaudeVoiceEngine.Error(403, """{"error":{"type":"permission_error","message":"no"}}""").Kind);
        Assert.Equal(VoiceErrorKind.RateLimited, ClaudeVoiceEngine.Error(429, "").Kind);
        Assert.Equal(VoiceErrorKind.Overloaded, ClaudeVoiceEngine.Error(529, "").Kind);
        Assert.Equal(VoiceErrorKind.NoCredit, ClaudeVoiceEngine.Error(400, """{"error":{"type":"invalid_request_error","message":"Your credit balance is too low"}}""").Kind);
        var e = ClaudeVoiceEngine.Error(400, """{"error":{"type":"invalid_request_error","message":"bad"}}""");
        Assert.True(e.Kind == VoiceErrorKind.Server && e.Code == 400 && e.Detail == "bad");
        Assert.Contains("API Key", new VoiceError(VoiceErrorKind.BadKey).Why);
    }

    /// 假的服务器：按给的状态码和内容回（流式的一行一行），记下收到的请求
    sealed class FakeServer(HttpStatusCode status, string body, bool hang = false) : HttpMessageHandler
    {
        public HttpRequestMessage? Got;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Got = request;
            if (hang) await Task.Delay(System.Threading.Timeout.Infinite, ct);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "text/event-stream") };
        }
    }

    /// 整个过程：发出去、一段段读回来；出错的状态码变成人话；等太久算超时
    [Fact]
    public async Task EndToEndWithFakeServer()
    {
        var ok = new FakeServer(HttpStatusCode.OK, string.Join("\n", Lines) + "\n");
        var r = await new ClaudeVoiceEngine("sk-ant-test", ClaudeModel.Sonnet) { Handler = ok }.Complete("人设", Turns);
        Assert.Equal("老板好哒~", r.Text);
        Assert.Equal(1500, r.Usage.Input);
        Assert.Equal("sk-ant-test", ok.Got!.Headers.GetValues("x-api-key").Single());

        var bad = new FakeServer(HttpStatusCode.Unauthorized, """{"error":{"type":"authentication_error","message":"invalid x-api-key"}}""");
        var e = await Assert.ThrowsAsync<VoiceError>(() => new ClaudeVoiceEngine("k", ClaudeModel.Opus) { Handler = bad }.Complete("", Turns));
        Assert.Equal(VoiceErrorKind.BadKey, e.Kind);

        var slow = new FakeServer(HttpStatusCode.OK, "", hang: true);
        var t = await Assert.ThrowsAsync<VoiceError>(() =>
            new ClaudeVoiceEngine("k", ClaudeModel.Opus) { Handler = slow, Timeout = TimeSpan.FromMilliseconds(100) }.Complete("", Turns));
        Assert.Equal(VoiceErrorKind.Timeout, t.Kind);

        // 你自己取消的不算超时
        using var cts = new CancellationTokenSource(100);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new ClaudeVoiceEngine("k", ClaudeModel.Opus) { Handler = new FakeServer(HttpStatusCode.OK, "", hang: true) }.Complete("", Turns, cts.Token));

        // 台词本：结构化输出那段字原样拼回来
        var book = new FakeServer(HttpStatusCode.OK,
            """data: {"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"{\"a\":"}}""" + "\n" +
            """data: {"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"1}"}}""" + "\n" +
            """data: {"type":"message_stop"}""" + "\n");
        var w = await new ClaudeVoiceEngine("k", ClaudeModel.Opus) { Handler = book }.Write("s", "p", LineBookPrompt.Schema);
        Assert.Equal("{\"a\":1}", w.Text);
    }
}
