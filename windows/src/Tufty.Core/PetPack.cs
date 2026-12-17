using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using SkiaSharp;
using Tufty.Core.Json;
using static Tufty.Core.Json.SwiftJson;

namespace Tufty.Core;

/// 桌宠包（.tufty）：把一只桌宠存成一个文件，朋友双击就能导入。照着 Mac 版 Sources/PetCore/PetPack.swift 翻的，
/// 文件格式完全一样：一段 JSON（版本号、名字造型这些、抠好的头和身子 PNG 转成 base64）。
/// 不是压缩包，没有路径、没有能运行的东西；读的时候每一项都重新检查、整理，认不出的退回默认。
/// 永远不带：原照片、属性、聊天记录、台词本、设置、API Key
public sealed class PetPack
{
    // MARK: 格式

    public const string FileExtension = "tufty";
    /// 改名前的扩展名，还能打开
    public const string OldFileExtension = "deskpet";
    /// 文件开头的「这是桌宠包」（改名后不变）
    public const string Magic = "deskpet";
    /// 现在的版本。读到比这个新的：说明要先更新 Tufty
    public const int Version = 1;

    /// 文件最大多少
    public const int MaxBytes = 8 * 1024 * 1024;
    /// 图片每边最多多少像素、最少多少
    public const int MaxSide = 2048, MinSide = 16;
    /// 留言最多几个字、名字最多几个字
    public const int MaxNote = 40, MaxName = 12;

    // MARK: 内容

    /// 这只桌宠最早是谁家的哪一只（导入时查重用；转发也不变）
    public Guid Origin;
    public string Name = "";
    public PetStyle Style = PetStyle.Hoodie;
    public Rgb Shirt = PetDefaults.Shirt;
    public Rgb Skin = PetDefaults.Skin;
    public bool HasFace;
    public PetPersonality? Personality;
    public Outfit? Outfit;
    /// 人设：只带口头禅、说话风格、例句；称呼和「你们的关系」不带
    public PetPersona? Persona;
    /// 留言（「这是你！」）
    public string Note = "";
    public DateTimeOffset SentAt;
    /// 抠好的头、全身（PNG 原样的字节）
    public byte[] Head = [];
    public byte[] Body = [];

    /// 从一只桌宠做一个包。withPersona = 带上人设（口头禅、说话风格、例句）
    public static PetPack Make(PetProfile p, byte[] head, byte[] body, bool withPersona, string note, DateTimeOffset? now = null) => new()
    {
        Origin = p.Origin ?? p.Id,
        Name = CleanName(p.Name),
        Style = BodyCatalog.Known(p.Style),
        Shirt = p.Shirt,
        Skin = p.Skin,
        HasFace = p.HasFace,
        Personality = p.Personality,
        Outfit = p.Outfit is { IsEmpty: false } o ? o : null,
        Persona = withPersona ? SharedPersona(p.Voice) : null,
        Note = CleanNote(note),
        SentAt = SwiftJson.Seconds(now ?? DateTimeOffset.UtcNow),
        Head = head,
        Body = body,
    };

    /// 导入后变成的档案（新的 id，记下 origin）
    public PetProfile Profile(Guid? id = null, DateTimeOffset? now = null) => new()
    {
        Id = id ?? Guid.NewGuid(),
        Name = Name, Style = Style, Shirt = Shirt, Skin = Skin, HasFace = HasFace, Algo = null,
        CreatedAt = SwiftJson.Seconds(now ?? DateTimeOffset.UtcNow),
        Personality = Personality,
        Outfit = Outfit == null ? null : Tufty.Core.Outfit.From(Outfit.ToJson()),
        Persona = Persona == null ? null : PetPersona.From(Persona.ToJson()),
        Origin = Origin,
    };

    // MARK: 写

    /// 写成文件内容：一行 JSON，键按字母排（和 Mac 一样，不缩进）
    public byte[] Encoded()
    {
        var o = new JsonObject
        {
            ["format"] = Magic,
            ["version"] = Version,
            ["origin"] = SwiftJson.Uuid(Origin),
            ["name"] = Name,
            ["style"] = Style.RawValue,
            ["shirt"] = Shirt.ToJson(),
            ["skin"] = Skin.ToJson(),
            ["hasFace"] = HasFace,
            ["sentAt"] = SwiftJson.Date(SentAt),
            ["head"] = Convert.ToBase64String(Head),
            ["body"] = Convert.ToBase64String(Body),
        };
        if (Personality is { } p) o["personality"] = Raw.Node(p);
        if (Outfit != null) o["outfit"] = Outfit.ToJson();
        if (Persona != null) o["persona"] = Persona.ToJson();
        if (Note.Length > 0) o["note"] = Note;
        return Encoding.UTF8.GetBytes(SwiftJson.WriteCompact(o));
    }

    // MARK: 读

    public enum ReadError { TooBig, NotAPack, TooNew, BadImage }

    /// 读不了的原因
    public sealed class ReadException(ReadError error, int version = 0) : Exception(MessageFor(error))
    {
        public ReadError Error { get; } = error;
        /// TooNew 时：包的版本
        public int PackVersion { get; } = version;
    }

    /// 给人看的一句
    public static string MessageFor(ReadError e) => Text.One($"pack.error.{Text.KeyOf(e)}");

    /// 读一个桌宠包：检查、整理每一项。坏的、不是桌宠包的直接报错，什么都不导入
    public static PetPack Read(byte[] data)
    {
        if (data.Length > MaxBytes) throw new ReadException(ReadError.TooBig);
        Wire w;
        try { w = Wire.From(SwiftJson.Parse(data) ?? throw new DecodeException("不是 JSON")); }
        catch (DecodeException) { throw new ReadException(ReadError.NotAPack); }
        if (w.Format != Magic || w.Version is not { } v || v < 1) throw new ReadException(ReadError.NotAPack);
        if (v > Version) throw new ReadException(ReadError.TooNew, v);
        if (w.Origin is not { } os || !Guid.TryParseExact(os, "D", out var origin)) throw new ReadException(ReadError.NotAPack);
        byte[]? head = FromBase64(w.Head), body = FromBase64(w.Body);
        if (head == null || body == null || !IsGoodPng(head) || !IsGoodPng(body)) throw new ReadException(ReadError.BadImage);

        return new PetPack
        {
            Origin = origin,
            Name = CleanName(w.Name ?? ""),
            Style = BodyCatalog.Known(new PetStyle(w.Style ?? "")),
            Shirt = CleanColor(w.Shirt, PetDefaults.Shirt),
            Skin = CleanColor(w.Skin, PetDefaults.Skin),
            HasFace = w.HasFace ?? false,
            Personality = w.Personality is { } ps ? Raw.Parse<PetPersonality>(ps) : null,
            Outfit = w.Outfit is { IsEmpty: false } o ? o : null,
            Persona = w.Persona is { } pe ? SharedPersona(pe) : null,
            Note = CleanNote(w.Note ?? ""),
            SentAt = w.SentAt ?? DateTimeOffset.UnixEpoch,
            Head = head,
            Body = body,
        };
    }

    /// 读文件：先看大小再读，太大的不读进内存
    public static PetPack Read(string path)
    {
        long size;
        try { size = new FileInfo(path).Length; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { throw new ReadException(ReadError.NotAPack); }
        if (size > MaxBytes) throw new ReadException(ReadError.TooBig);
        byte[] data;
        try { data = File.ReadAllBytes(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new ReadException(ReadError.NotAPack); }
        return Read(data);
    }

    /// 是真的 PNG、尺寸在范围内：返回解出来的图；不然 null。先看头信息里的尺寸再解码（防止超大图把内存吃光）
    public static SKImage? CheckPng(byte[] data)
    {
        ReadOnlySpan<byte> sig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (data.Length <= 8 || !data.AsSpan(0, 8).SequenceEqual(sig)) return null;
        using var sk = SKData.CreateCopy(data);
        using var codec = SKCodec.Create(sk);
        if (codec == null || codec.EncodedFormat != SKEncodedImageFormat.Png || codec.FrameCount > 1) return null;
        int w = codec.Info.Width, h = codec.Info.Height;
        if (w < MinSide || w > MaxSide || h < MinSide || h > MaxSide) return null;
        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        var bmp = new SKBitmap(info);
        var r = codec.GetPixels(info, bmp.GetPixels());
        if (r != SKCodecResult.Success)     // 解不完整（文件被截断）也不收
        {
            bmp.Dispose();
            return null;
        }
        bmp.SetImmutable();
        var img = SKImage.FromBitmap(bmp);
        bmp.Dispose();
        return img;
    }

    static bool IsGoodPng(byte[] data)
    {
        using var img = CheckPng(data);
        return img != null;
    }

    /// 解出来的素材（读的时候已经检查过；万一失败就是 null）
    public PetAssets? Assets()
    {
        var h = CheckPng(Head);
        var b = CheckPng(Body);
        if (h == null || b == null) { h?.Dispose(); b?.Dispose(); return null; }
        return new PetAssets(h, b, Shirt, Skin, HasFace);
    }

    // MARK: 给人看的

    /// 预览用的一句：「猫猫 · 活泼 · 毛线帽」
    public string Summary
    {
        get
        {
            var parts = new List<string> { BodyCatalog.Name(Style) };
            if (Personality is { } p) parts.Add(p.Title());
            if (Outfit is { IsEmpty: false } o) parts.Add(o.Summary);
            return string.Join(" · ", parts);
        }
    }

    /// 包里带了什么（给收的人看）
    public List<string> Contents
    {
        get
        {
            var output = new List<string> { Text.One("pack.contents.looks"), Text.One("pack.contents.basics") };
            if (Personality != null) output.Add(Text.One("pack.contents.personality"));
            if (Outfit != null) output.Add(Text.One("pack.contents.outfit"));
            if (Persona != null) output.Add(Text.One("pack.contents.persona"));
            return output;
        }
    }

    // MARK: 整理

    /// 包里的人设：只留口头禅、说话风格、例句，每条一行、按上限截；什么都没有就是 null
    public static PetPersona? SharedPersona(PetPersona p)
    {
        var c = new PetPersona
        {
            Catchphrases = p.Catchphrases.Select(OneLine).ToList(),
            Style = OneLine(p.Style),
            Examples = p.Examples.Select(OneLine).ToList(),
        }.Cleaned();
        return c.IsEmpty ? null : c;
    }

    /// 名字：一行、去掉控制字符、最多 12 个字；空的叫「朋友的桌宠」
    public static string CleanName(string s)
    {
        string t = SwiftText.Prefix(OneLine(s), MaxName);
        return t.Length == 0 ? Text.One("pack.defaultName") : t;
    }

    /// 留言：一行、最多 40 个字
    public static string CleanNote(string s) => SwiftText.Prefix(OneLine(s), MaxNote);

    /// 换行、制表这些控制字符（和 Mac 的 CharacterSet.controlCharacters 一样：Cc、Cf 两类）换成空格，去首尾空白
    public static string OneLine(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var r in s.EnumerateRunes())
        {
            var cat = Rune.GetUnicodeCategory(r);
            if (cat is UnicodeCategory.Control or UnicodeCategory.Format) sb.Append(' ');
            else sb.Append(r.ToString());
        }
        return SwiftText.Trim(sb.ToString());
    }

    /// 颜色：每个分量夹到 0…1；没有就用默认
    static Rgb CleanColor(Rgb? c, Rgb fallback)
    {
        if (c is not { } v || !double.IsFinite(v.R) || !double.IsFinite(v.G) || !double.IsFinite(v.B)) return fallback;
        return new Rgb(Math.Clamp(v.R, 0, 1), Math.Clamp(v.G, 0, 1), Math.Clamp(v.B, 0, 1));
    }

    /// base64 → 字节（和 Mac 的 Data(base64Encoded:) 一样严格：有空白、怪字符都不收）
    static byte[]? FromBase64(string? s)
    {
        if (s == null || s.Any(char.IsWhiteSpace)) return null;
        var buf = new byte[s.Length * 3 / 4 + 3];
        return Convert.TryFromBase64String(s, buf, out int n) ? buf[..n] : null;
    }

    /// 文件里的样子。每一项都是可选的；但有的话类型要对（Mac 版是 Swift 自动生成的解码，类型不对整个读不出来）
    sealed class Wire
    {
        public string? Format, Origin, Name, Style, Personality, Note, Head, Body;
        public int? Version;
        public Rgb? Shirt, Skin;
        public bool? HasFace;
        public Outfit? Outfit;
        public PetPersona? Persona;
        public DateTimeOffset? SentAt;

        public static Wire From(JsonNode n)
        {
            var o = SwiftJson.Object(n);
            return new Wire
            {
                Format = o.StrictRef("format", SwiftJson.String),
                Version = o.Strict("version", Int),
                Origin = o.StrictRef("origin", SwiftJson.String),
                Name = o.StrictRef("name", SwiftJson.String),
                Style = o.StrictRef("style", SwiftJson.String),
                Shirt = o.Strict("shirt", Rgb.From),
                Skin = o.Strict("skin", Rgb.From),
                HasFace = o.Strict("hasFace", Bool),
                Personality = o.StrictRef("personality", SwiftJson.String),
                Outfit = o.StrictRef("outfit", Tufty.Core.Outfit.From),
                Persona = o.StrictRef("persona", PetPersona.From),
                Note = o.StrictRef("note", SwiftJson.String),
                SentAt = o.Strict("sentAt", SwiftJson.Date),
                Head = o.StrictRef("head", SwiftJson.String),
                Body = o.StrictRef("body", SwiftJson.String),
            };
        }
    }
}

/// 有哪些造型（W1 只用到名字；身体长什么样 W2 再翻）。和 Mac 版 BodyCatalog 的顺序、名字一样
public static class BodyCatalog
{
    /// 造型和它在文字表（text/zh-Hans）里的键（body.键 = 名字，body.键.blurb = 一句话介绍）
    static readonly (PetStyle Id, string Key)[] Keys =
    [
        (PetStyle.Hoodie, "hoodie"), (PetStyle.Suit, "suit"), (PetStyle.Uniform, "uniform"),
        (PetStyle.Cat, "cat"), (PetStyle.Mochi, "mochi"), (PetStyle.Paper, "paper"),
    ];

    public static readonly (PetStyle Id, string Name)[] All = Keys.Select(k => (k.Id, Text.One($"body.{k.Key}"))).ToArray();

    /// 认得的造型原样；认不出的（以后的新造型）按卫衣
    public static PetStyle Known(PetStyle s) => All.Any(t => t.Id == s) ? s : PetStyle.Hoodie;

    /// 名字（按现在的语言现查；All 里的名字是程序启动时那种语言的）
    public static string Name(PetStyle s) => Text.One($"body.{Keys.First(t => t.Id == Known(s)).Key}");

    /// 一句话介绍（新建向导里显示）
    public static string Blurb(PetStyle s) => Text.One($"body.{Keys.First(t => t.Id == Known(s)).Key}.blurb");
}
