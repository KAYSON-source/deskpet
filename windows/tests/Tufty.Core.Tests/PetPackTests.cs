using System.Text;
using System.Text.Json.Nodes;
using SkiaSharp;

namespace Tufty.Core.Tests;

/// 照着 Mac 版 Tests/PetCoreTests/PetPackTests.swift 翻的，加上一个 Mac 格式的样本包（Fixtures/mac-pack.tufty）
public class PetPackTests
{
    static readonly DateTimeOffset T0 = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    static SKImage Image(int w, int h, double red = 1)
    {
        using var s = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        s.Canvas.Clear(new SKColor((byte)(red * 255), (byte)(0.3 * 255), (byte)(0.2 * 255)));
        return s.Snapshot();
    }

    static byte[] Encode(SKImage img, SKEncodedImageFormat f = SKEncodedImageFormat.Png)
    {
        using var d = img.Encode(f, 90);
        return d.ToArray();
    }

    /// 一只有人设、装扮、性格的桌宠
    static PetProfile MakePet(PetStore s)
    {
        var a = new PetAssets(Image(40, 50), Image(60, 80, 0.5), new Rgb(0.1, 0.2, 0.3), new Rgb(0.9, 0.8, 0.7), hasFace: true);
        var p = s.CreatePet("阿呆", PetStyle.Cat, a, 3, null, personality: PetPersonality.Lively);
        p.Outfit = new Outfit(HatKind.Beanie);
        p.Persona = new PetPersona { Nickname = "老板", Catchphrases = ["绝了", "绝了", "冲"], Style = "说话很快\n爱用感叹号", Relationship = "大学室友", Examples = ["走 吃饭去"] };
        s.SaveProfile(p);
        s.SaveStats(p.Id, new PetStats());
        return p;
    }

    /// 改一改文件里的 JSON 再读
    static byte[] Tweak(byte[] data, Action<JsonObject> change)
    {
        var o = (JsonObject)JsonNode.Parse(data)!;
        change(o);
        return Encoding.UTF8.GetBytes(o.ToJsonString());
    }

    static PetPack.ReadError? Err(byte[] d)
    {
        try { PetPack.Read(d); return null; }
        catch (PetPack.ReadException e) { return e.Error; }
    }

    /// 存了再读一模一样；不带的东西确实没有；人设只带口头禅、风格、例句
    [Fact]
    public void RoundTrip()
    {
        using var t = new TempStore();
        var p = MakePet(t.Store);
        var pack = t.Store.MakePack(p.Id, withPersona: true, note: " 这是你！\n哈哈 ", now: T0)!;
        byte[] data = pack.Encoded();
        var back = PetPack.Read(data);
        Assert.Equal(data, back.Encoded());
        Assert.True(back.Origin == p.Id && back.Name == "阿呆" && back.Style == PetStyle.Cat && back.Personality == PetPersonality.Lively);
        Assert.Equal(new Outfit(HatKind.Beanie), back.Outfit);
        Assert.Equal("这是你！ 哈哈", back.Note);
        Assert.Equal(new PetPersona { Catchphrases = ["绝了", "冲"], Style = "说话很快 爱用感叹号", Examples = ["走 吃饭去"] }, back.Persona);
        // 文件里没有称呼、关系、属性、原图、算法版本
        string text = Encoding.UTF8.GetString(data);
        foreach (var word in new[] { "老板", "大学室友", "algo", "stats", "hunger", "source", "createdAt" }) Assert.DoesNotContain(word, text);
        Assert.StartsWith("{", text);
        Assert.Contains("\"format\":\"deskpet\"", text);
        Assert.Contains("\"version\":1", text);
        Assert.DoesNotContain("\n", text);                     // 一行（和 Mac 一样不缩进）
        // 不带人设
        var plain = t.Store.MakePack(p.Id, withPersona: false, note: "", now: T0)!;
        Assert.Null(PetPack.Read(plain.Encoded()).Persona);
        Assert.DoesNotContain("绝了", Encoding.UTF8.GetString(plain.Encoded()));
        Assert.DoesNotContain("\"note\"", Encoding.UTF8.GetString(plain.Encoded()));   // 没留言就不写
        Assert.Contains("人设（口头禅、说话风格）", pack.Contents);
        Assert.DoesNotContain("人设（口头禅、说话风格）", plain.Contents);
        Assert.Equal("猫猫 · 活泼 · 毛线帽", pack.Summary);
    }

    /// 导入：新的 id、记下来源；图片能读；没有属性、原图；再导一次能认出来；转发出去来源不变
    [Fact]
    public void Import()
    {
        using var ta = new TempStore();
        using var tb = new TempStore();
        var p = MakePet(ta.Store);
        var pack = ta.Store.MakePack(p.Id, withPersona: true, note: "", now: T0)!;
        Assert.Empty(tb.Store.SamePets(pack.Origin));
        var q = tb.Store.ImportPet(pack, now: T0);
        Assert.True(q.Id != p.Id && q.Origin == p.Id && q.Name == "阿呆" && q.Algo == null && q.CreatedAt == T0);
        Assert.True(q.Persona?.Nickname == "" && q.Persona.Catchphrases.SequenceEqual(["绝了", "冲"]));
        Assert.Equal(q, tb.Store.Profile(q.Id));
        var assets = tb.Store.LoadAssets(q)!;
        Assert.True(assets.Head.Width == 40 && assets.Body.Height == 80 && assets.Shirt == p.Shirt);
        Assert.Null(tb.Store.LoadStats(q.Id));
        Assert.Null(tb.Store.SourcePhotoPath(q.Id));
        Assert.Equal([q.Id], tb.Store.SamePets(pack.Origin).Select(x => x.Id));
        Assert.Equal([p.Id], ta.Store.SamePets(pack.Origin).Select(x => x.Id));   // 自己导自己做的那只也认得
        // 朋友再转发：来源还是最早那只
        Assert.Equal(p.Id, tb.Store.MakePack(q.Id, withPersona: true, note: "", now: T0)!.Origin);
    }

    /// 坏文件：什么都不导入，说清楚原因
    [Fact]
    public void RejectsBadFiles()
    {
        using var t = new TempStore();
        var p = MakePet(t.Store);
        byte[] good = t.Store.MakePack(p.Id, withPersona: true, note: "", now: T0)!.Encoded();

        Assert.Equal(PetPack.ReadError.NotAPack, Err(Encoding.UTF8.GetBytes("随便一段字")));
        Assert.Equal(PetPack.ReadError.NotAPack, Err([]));
        Assert.Equal(PetPack.ReadError.NotAPack, Err(Encoding.UTF8.GetBytes("""{"format":"别的","version":1}""")));
        Assert.Equal(PetPack.ReadError.NotAPack, Err(Tweak(good, o => o.Remove("format"))));
        Assert.Equal(PetPack.ReadError.NotAPack, Err(Tweak(good, o => o["version"] = 0)));
        Assert.Equal(PetPack.ReadError.NotAPack, Err(Tweak(good, o => o["version"] = "1")));     // 类型不对
        try { PetPack.Read(Tweak(good, o => o["version"] = 99)); Assert.Fail("应该读不了"); }
        catch (PetPack.ReadException e) { Assert.Equal((PetPack.ReadError.TooNew, 99), (e.Error, e.PackVersion)); Assert.Contains("更新", e.Message); }
        Assert.Equal(PetPack.ReadError.NotAPack, Err(Tweak(good, o => o["origin"] = "../../etc")));
        Assert.Equal(PetPack.ReadError.BadImage, Err(Tweak(good, o => o.Remove("head"))));
        Assert.Equal(PetPack.ReadError.BadImage, Err(Tweak(good, o => o["head"] = "不是base64")));
        Assert.Equal(PetPack.ReadError.BadImage, Err(Tweak(good, o => o["head"] = Convert.ToBase64String(Encoding.UTF8.GetBytes("假的 PNG")))));
        Assert.Equal(PetPack.ReadError.BadImage, Err(Tweak(good, o => o["body"] = Convert.ToBase64String(Encode(Image(30, 30), SKEncodedImageFormat.Jpeg)))));   // 不是 PNG
        Assert.Equal(PetPack.ReadError.BadImage, Err(Tweak(good, o => o["body"] = Convert.ToBase64String(Encode(Image(4, 30))))));    // 太小
        Assert.Equal(PetPack.ReadError.BadImage, Err(Tweak(good, o => o["body"] = Convert.ToBase64String(Encode(Image(3000, 20))))));  // 太大
        // 截断的 PNG（下载到一半）
        byte[] png = Encode(Image(40, 40));
        Assert.Equal(PetPack.ReadError.BadImage, Err(Tweak(good, o => o["body"] = Convert.ToBase64String(png[..(png.Length / 2)]))));
        Assert.Equal(PetPack.ReadError.TooBig, Err(new byte[PetPack.MaxBytes + 1]));
        // 太大的文件不读进来
        string big = t.PathOf("big.deskpet");
        using (var f = File.Create(big)) f.SetLength(PetPack.MaxBytes + 10);
        Assert.Equal(PetPack.ReadError.TooBig, Assert.Throws<PetPack.ReadException>(() => PetPack.Read(big)).Error);
        Assert.Equal(PetPack.ReadError.NotAPack, Assert.Throws<PetPack.ReadException>(() => PetPack.Read(big + ".没有")).Error);
        Assert.Single(t.Store.ListPets());
    }

    /// 读的时候整理每一项：名字一行、最多 12 个字；不认识的造型、性格、装扮退回默认；颜色夹到 0…1；人设过一遍上限
    [Fact]
    public void CleansFields()
    {
        using var t = new TempStore();
        var p = MakePet(t.Store);
        byte[] good = t.Store.MakePack(p.Id, withPersona: true, note: "", now: T0)!.Encoded();
        byte[] messy = Tweak(good, o =>
        {
            o["name"] = "  一二三四五六\n七八九十一二三四  ";
            o["style"] = "dragon";
            o["personality"] = "evil";
            o["outfit"] = new JsonObject { ["hat"] = "crown3000", ["glasses"] = "shades" };
            o["shirt"] = new JsonObject { ["r"] = 7.0, ["g"] = -1.0, ["b"] = 0.5 };
            o["note"] = new string('长', 100);
            o["persona"] = new JsonObject
            {
                ["nickname"] = "坏人",
                ["catchphrases"] = new JsonArray([.. new[] { "x" }.Concat(Enumerable.Range(1, 20).Select(i => $"口头禅{i}")).Select(s => (JsonNode)s)]),
                ["style"] = "a\u0007b",
                ["relationship"] = "仇人",
                ["examples"] = new JsonArray(new string('例', 99)),
            };
        });
        var x = PetPack.Read(messy);
        Assert.Equal("一二三四五六 七八九十一", x.Name);
        Assert.Equal(PetPack.MaxName, SwiftText.Count(x.Name));
        Assert.True(x.Style == PetStyle.Hoodie && x.Personality == null);
        Assert.Equal(new Outfit(glasses: GlassesKind.Shades), x.Outfit);
        Assert.Equal(new Rgb(1, 0, 0.5), x.Shirt);
        Assert.Equal(PetPack.MaxNote, SwiftText.Count(x.Note));
        var pe = x.Persona!;
        Assert.True(pe.Nickname.Length == 0 && pe.Relationship.Length == 0);         // 称呼、关系不收
        Assert.Equal(PetPersona.MaxCatchphrases, pe.Catchphrases.Count);
        Assert.Equal("a b", pe.Style);
        Assert.Equal(PetPersona.MaxExample, SwiftText.Count(pe.Examples[0]));
        // 名字空的
        Assert.Equal("朋友的桌宠", PetPack.Read(Tweak(good, o => o["name"] = " \n ")).Name);
        // 没有的项（旧的、手写的）：用默认
        var bare = PetPack.Read(Tweak(good, o =>
        {
            foreach (var k in new[] { "name", "style", "shirt", "skin", "hasFace", "personality", "outfit", "persona", "note", "sentAt" }) o.Remove(k);
        }));
        Assert.True(bare.Name == "朋友的桌宠" && bare.Style == PetStyle.Hoodie && bare.Shirt == PetDefaults.Shirt && bare.Persona == null && bare.Note == "");
    }

    // MARK: Mac 格式的样本包

    static string MacPack => Path.Combine(AppContext.BaseDirectory, "Fixtures", "mac-pack.tufty");

    /// Mac 做的包（一行 JSON、键按字母排、base64 里的 / 写成 \/）：每一项都读对，能导入
    [Fact]
    public void ReadsAMacPack()
    {
        var x = PetPack.Read(MacPack);
        Assert.Equal(Guid.Parse("3F2504E0-4F89-11D3-9A0C-0305E82C3301"), x.Origin);
        Assert.Equal("阿呆", x.Name);
        Assert.Equal(PetStyle.Cat, x.Style);
        Assert.Equal(new Rgb(0.1, 0.2, 0.3), x.Shirt);
        Assert.Equal(new Rgb(0.9, 0.8, 0.7), x.Skin);
        Assert.True(x.HasFace);
        Assert.Equal(PetPersonality.Lively, x.Personality);
        Assert.Equal(new Outfit(HatKind.Beanie), x.Outfit);
        Assert.Equal(["绝了", "冲"], x.Persona!.Catchphrases);
        Assert.Equal("这是你！ 哈哈", x.Note);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_800_000_000), x.SentAt);
        Assert.Equal("猫猫 · 活泼 · 毛线帽", x.Summary);

        using var t = new TempStore();
        var q = t.Store.ImportPet(x, now: T0);
        var a = t.Store.LoadAssets(q)!;
        Assert.Equal((40, 50, 60, 80), (a.Head.Width, a.Head.Height, a.Body.Width, a.Body.Height));
        using var bmp = SKBitmap.FromImage(a.Head);
        Assert.Equal(new SKColor(255, 77, 51), bmp.GetPixel(20, 25));     // 像素原样
    }

    /// Mac 的包读进来、Windows 再写出去：意思一样（图片字节都不变）
    [Fact]
    public void MacPackRoundTripsUnchanged()
    {
        var original = JsonNode.Parse(File.ReadAllBytes(MacPack))!;
        var written = JsonNode.Parse(PetPack.Read(MacPack).Encoded())!;
        Assert.True(JsonCompare.Same(original, written), written.ToJsonString());
    }

    /// 改名前的 .deskpet 文件也能打开（内容一样）
    [Fact]
    public void OldExtensionStillOpens()
    {
        using var t = new TempStore();
        string old = t.PathOf("阿呆.deskpet");
        File.Copy(MacPack, old);
        Assert.Equal("阿呆", PetPack.Read(old).Name);
    }

    [Fact]
    public void ImportLeavesNothingBehindWhenItFails()
    {
        using var t = new TempStore();
        var pack = PetPack.Read(MacPack);
        pack.Head = Encoding.UTF8.GetBytes("坏了");      // 读进来以后又被改坏（不会发生，以防万一）
        Assert.Throws<PetPack.ReadException>(() => t.Store.ImportPet(pack));
        Assert.Empty(t.Store.ListPets());
        Assert.Empty(Directory.GetDirectories(t.PathOf("pets")));
    }
}
