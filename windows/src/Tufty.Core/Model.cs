using System.Text.Json.Nodes;
using SkiaSharp;
using Tufty.Core.Json;
using static Tufty.Core.Json.SwiftJson;

namespace Tufty.Core;

// 照着 Mac 版 Sources/PetCore/Model.swift、Profiles.swift、Stats.swift、Outfit.swift、Persona.swift、Cutout.swift 翻的数据部分。
// 存档里的写法和 Mac 版一字不差（见 SwiftJson）

/// 桌宠的造型（身体模板）。存档里存的是 RawValue；认不出的值按大头Q版卫衣处理
public readonly record struct PetStyle(string RawValue)
{
    /// 大头Q版 · 卫衣（存档里叫 chibi）
    public static readonly PetStyle Hoodie = new("chibi");
    /// 纸片人
    public static readonly PetStyle Paper = new("paper");
    public static readonly PetStyle Suit = new("suit");
    public static readonly PetStyle Uniform = new("uniform");
    public static readonly PetStyle Cat = new("cat");
    public static readonly PetStyle Mochi = new("mochi");

    public override string ToString() => RawValue;
}

/// 颜色（0…1，sRGB）
public readonly record struct Rgb(double R, double G, double B)
{
    public Rgb Scaled(double f) => new(Math.Min(1, R * f), Math.Min(1, G * f), Math.Min(1, B * f));

    public JsonNode ToJson() => new JsonObject { ["r"] = R, ["g"] = G, ["b"] = B };

    public static Rgb From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        return new(o.Required("r", Double), o.Required("g", Double), o.Required("b", Double));
    }
}

/// 没有从照片里取到颜色时用的默认颜色
public static class PetDefaults
{
    public static readonly Rgb Skin = new(1.0, 0.86, 0.74);
    public static readonly Rgb Shirt = new(0.55, 0.74, 0.96);
}

/// 一只桌宠需要的全部素材（W1 只用到头和全身两张图；表情帧 W4 再加）
public sealed class PetAssets(SKImage head, SKImage body, Rgb shirt, Rgb skin, bool hasFace)
{
    /// 抠好的头（带白色贴纸描边）
    public SKImage Head = head;
    /// 抠好的全身（带白色贴纸描边）
    public SKImage Body = body;
    public Rgb Shirt = shirt;
    public Rgb Skin = skin;
    public bool HasFace = hasFace;
    /// 照片头的表情（眨眼、张嘴），在头图上找到眼睛和嘴才有；没有就一直用 Head
    public FaceFrames? Face;
    /// 全身照的表情（纸片人用整张照片，脸也要会眨眼）
    public FaceFrames? BodyFace;
}

public enum FaceEyes { Open, Half, Closed }
public enum FaceMouth { Closed, Small, Big }

/// 照片头的 9 张表情图（和 Mac 版 FaceFrames 一样）：下标 = 眼睛 × 3 + 嘴；第 0 张（睁眼闭嘴）就是原来的头图
public sealed class FaceFrames
{
    public IReadOnlyList<SKImage> Images { get; }
    /// 五官在图上的位置（戴眼镜、帽子用）
    public FaceAnchors? Anchors { get; }

    public FaceFrames(IReadOnlyList<SKImage> images, FaceAnchors? anchors = null)
    {
        if (images.Count != 9) throw new ArgumentException("表情图要 9 张");
        Images = images; Anchors = anchors;
    }

    public SKImage Image(FaceEyes e, FaceMouth m) => Images[(int)e * 3 + (int)m];
}

// MARK: - 性格

/// 性格。存档里认不出的值（以后加了新性格）按「随和」
public enum PetPersonality { Easygoing, Lively, Lazy, Clingy, Tsundere }

// MARK: - 装扮

public enum HatKind { Beanie, Cap, Party, Crown }
public enum GlassesKind { Round, Shades, Heart }
public enum NeckKind { Scarf, Bowtie, Bell }

public static class OutfitNames
{
    public static string Name(this HatKind k) => Text.One($"hat.{Text.KeyOf(k)}");

    public static string Name(this GlassesKind k) => Text.One($"glasses.{Text.KeyOf(k)}");

    public static string Name(this NeckKind k) => Text.One($"neck.{Text.KeyOf(k)}");
}

/// 照片头上的五官位置（头图像素，左上原点，y 向下）：给眼镜、帽子、围巾定位。和 Mac 版 FaceAnchors 一样
public readonly record struct FaceAnchors(PointD LeftEye, PointD RightEye, PointD Chin, double FaceWidth)
{
    public PointD EyeCenter => new((LeftEye.X + RightEye.X) / 2, (LeftEye.Y + RightEye.Y) / 2);
    public double EyeDistance => Math.Sqrt((RightEye.X - LeftEye.X) * (RightEye.X - LeftEye.X) + (RightEye.Y - LeftEye.Y) * (RightEye.Y - LeftEye.Y));
    /// 头歪了多少（弧度，从左眼到右眼的角度；y 向下，所以正数 = 往右下歪）
    public double Roll => Math.Atan2(RightEye.Y - LeftEye.Y, RightEye.X - LeftEye.X);
}

/// 一只桌宠身上戴的东西：帽子、眼镜、脖子上的，各一样或不戴
public sealed class Outfit : Stored
{
    public HatKind? Hat;
    public GlassesKind? Glasses;
    public NeckKind? Neck;

    public Outfit(HatKind? hat = null, GlassesKind? glasses = null, NeckKind? neck = null) { Hat = hat; Glasses = glasses; Neck = neck; }

    public bool IsEmpty => Hat == null && Glasses == null && Neck == null;

    /// 一句话：「毛线帽、墨镜」；什么都没戴 = 「没戴东西」
    public string Summary
    {
        get
        {
            var parts = new[] { Hat?.Name(), Glasses?.Name(), Neck?.Name() }.Where(p => p != null).ToList();
            return parts.Count == 0 ? Text.One("outfit.none") : string.Join("、", parts);
        }
    }

    /// 没戴的项不写进文件
    public override JsonNode ToJson()
    {
        var o = new JsonObject();
        if (Hat is { } h) o["hat"] = Raw.Node(h);
        if (Glasses is { } g) o["glasses"] = Raw.Node(g);
        if (Neck is { } n) o["neck"] = Raw.Node(n);
        return o;
    }

    /// 读不认识的（以后的版本加的新款式、类型不对）就当没戴，不让整个档案读不出来
    public static Outfit From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        T? Read<T>(string k) where T : struct, Enum => o.LooseRef(k, SwiftJson.String) is { } s ? Raw.Parse<T>(s) : null;
        return new Outfit(Read<HatKind>("hat"), Read<GlassesKind>("glasses"), Read<NeckKind>("neck"));
    }
}

// MARK: - 人设

/// 人设：口头禅、怎么称呼你、说话风格、你们的关系、例句
public sealed class PetPersona : Stored
{
    /// 怎么称呼你（「老板」「宝」）；空 = 就说「你」
    public string Nickname = "";
    public List<string> Catchphrases = [];
    public string Style = "";
    public string Relationship = "";
    public List<string> Examples = [];

    public const int MaxNickname = 8;
    public const int MaxCatchphrases = 6, MaxCatchphrase = 14;
    public const int MaxStyle = 200, MaxRelationship = 100;
    public const int MaxExamples = 6, MaxExample = 40;

    public bool IsEmpty => Cleaned().Equals(new PetPersona());

    /// 一行一句的文字 → 列表（编辑框用）：按换行分开，空行不要
    public static List<string> Lines(string text) =>
        text.Split(["\r\n", "\n", "\r", "\v", "\f", "\u0085", "\u2028", "\u2029"], StringSplitOptions.RemoveEmptyEntries).ToList();

    /// 去掉首尾空白、空的条目、重复的，截到上限（和 Mac 版 cleaned() 一样）
    public PetPersona Cleaned()
    {
        static string Trim(string s, int n) => SwiftText.Prefix(SwiftText.Trim(s).Replace("\n", " "), n);
        static List<string> List(List<string> a, int count, int n)
        {
            var seen = new HashSet<string>();
            var output = new List<string>();
            foreach (var s in a.Select(x => Trim(x, n)))
            {
                if (s.Length == 0 || !seen.Add(s)) continue;
                output.Add(s);
                if (output.Count == count) break;
            }
            return output;
        }
        return new PetPersona
        {
            Nickname = Trim(Nickname, MaxNickname),
            Catchphrases = List(Catchphrases, MaxCatchphrases, MaxCatchphrase),
            Style = SwiftText.Prefix(SwiftText.Trim(Style), MaxStyle),
            Relationship = Trim(Relationship, MaxRelationship),
            Examples = List(Examples, MaxExamples, MaxExample),
        };
    }

    public override JsonNode ToJson() => new JsonObject
    {
        ["nickname"] = Nickname,
        ["catchphrases"] = SwiftJson.Array(Catchphrases, s => JsonValue.Create(s)),
        ["style"] = Style,
        ["relationship"] = Relationship,
        ["examples"] = SwiftJson.Array(Examples, s => JsonValue.Create(s)),
    };

    /// Mac 版是 Swift 自动生成的解码：五项都要有
    public static PetPersona From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        return new PetPersona
        {
            Nickname = o.Required("nickname", SwiftJson.String),
            Catchphrases = o.Required("catchphrases", x => SwiftJson.List(x, SwiftJson.String)),
            Style = o.Required("style", SwiftJson.String),
            Relationship = o.Required("relationship", SwiftJson.String),
            Examples = o.Required("examples", x => SwiftJson.List(x, SwiftJson.String)),
        };
    }
}

// MARK: - 属性

/// 一只桌宠的属性，存在 pets/<id>/stats.json
public sealed class PetStats : Stored
{
    /// 饱食度 0…100
    public double Hunger = 80;
    /// 亲密度 0…100
    public double Affection;
    public int TimesPetted;
    public int FoodsEaten;
    public int FilesEaten;
    /// 上次保存的时间，用来补算不在桌面上这段时间
    public DateTimeOffset UpdatedAt = DateTimeOffset.UtcNow;

    /// 不在桌面上时每小时饿 25（在桌面上是 100）
    public const double OfflineHungerPerHour = 25;
    /// 离线最多饿到这里；本来就比这低的保持不变
    public const double OfflineHungerFloor = 20;

    /// 补算从 UpdatedAt 到 now 这段离线时间
    public PetStats CaughtUp(DateTimeOffset now)
    {
        double hours = (now - UpdatedAt).TotalHours;
        var s = Copy();
        s.UpdatedAt = now;
        if (hours <= 0) return s;            // 时钟被往回调了：什么都不补
        double floor = Math.Min(Hunger, OfflineHungerFloor);
        s.Hunger = Math.Max(floor, Hunger - hours * OfflineHungerPerHour);
        return s;
    }

    public PetStats Copy() => (PetStats)MemberwiseClone();

    public override JsonNode ToJson() => new JsonObject
    {
        ["hunger"] = Hunger,
        ["affection"] = Affection,
        ["timesPetted"] = TimesPetted,
        ["foodsEaten"] = FoodsEaten,
        ["filesEaten"] = FilesEaten,
        ["updatedAt"] = SwiftJson.Date(UpdatedAt),
    };

    /// 缺字段就用默认值：以后加新属性，旧文件依然能读（类型不对整个读不出来，和 Mac 一样）
    public static PetStats From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        return new PetStats
        {
            Hunger = o.Strict("hunger", Double) ?? 80,
            Affection = o.Strict("affection", Double) ?? 0,
            TimesPetted = o.Strict("timesPetted", Int) ?? 0,
            FoodsEaten = o.Strict("foodsEaten", Int) ?? 0,
            FilesEaten = o.Strict("filesEaten", Int) ?? 0,
            UpdatedAt = o.Strict("updatedAt", SwiftJson.Date) ?? DateTimeOffset.UtcNow,
        };
    }
}

// MARK: - 档案

/// 一只桌宠的档案（不含图片），存在 pets/<id>/profile.json
public sealed class PetProfile : Stored
{
    public Guid Id = Guid.NewGuid();
    public string Name = "";
    public PetStyle Style = PetStyle.Hoodie;
    public Rgb Shirt = PetDefaults.Shirt;
    public Rgb Skin = PetDefaults.Skin;
    public bool HasFace;
    /// 生成素材时的抠图算法版本
    public int? Algo;
    public DateTimeOffset CreatedAt = SwiftJson.Seconds(DateTimeOffset.UtcNow);
    /// 性格；旧档案没有这一项 = 随和
    public PetPersonality? Personality;
    /// 装扮；没有 = 什么都没戴
    public Outfit? Outfit;
    /// 人设；没有 = 空的
    public PetPersona? Persona;
    /// 从桌宠包导入的：最早那只的 id（自己做的是 null）
    public Guid? Origin;

    public Outfit Wearing => Outfit ?? new Outfit();
    public PetPersonality Temper => Personality ?? PetPersonality.Easygoing;
    public PetPersona Voice => Persona ?? new PetPersona();

    public PetProfile Copy()
    {
        var p = (PetProfile)MemberwiseClone();
        p.Outfit = Outfit == null ? null : Tufty.Core.Outfit.From(Outfit.ToJson());
        p.Persona = Persona == null ? null : PetPersona.From(Persona.ToJson());
        return p;
    }

    public override JsonNode ToJson()
    {
        var o = new JsonObject
        {
            ["id"] = SwiftJson.Uuid(Id),
            ["name"] = Name,
            ["style"] = Style.RawValue,
            ["shirt"] = Shirt.ToJson(),
            ["skin"] = Skin.ToJson(),
            ["hasFace"] = HasFace,
            ["createdAt"] = SwiftJson.Date(CreatedAt),
        };
        if (Algo is { } a) o["algo"] = a;
        if (Personality is { } p) o["personality"] = Raw.Node(p);
        if (Outfit != null) o["outfit"] = Outfit.ToJson();
        if (Persona != null) o["persona"] = Persona.ToJson();
        if (Origin is { } g) o["origin"] = SwiftJson.Uuid(g);
        return o;
    }

    /// Mac 版是 Swift 自动生成的解码：前七项必须有，后面的可以没有
    public static PetProfile From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        return new PetProfile
        {
            Id = o.Required("id", SwiftJson.Uuid),
            Name = o.Required("name", SwiftJson.String),
            Style = new PetStyle(o.Required("style", SwiftJson.String)),
            Shirt = o.Required("shirt", Rgb.From),
            Skin = o.Required("skin", Rgb.From),
            HasFace = o.Required("hasFace", Bool),
            Algo = o.Strict("algo", Int),
            CreatedAt = o.Required("createdAt", SwiftJson.Date),
            Personality = o.Strict("personality", x => Raw.Or(x, PetPersonality.Easygoing)),
            Outfit = o.StrictRef("outfit", Tufty.Core.Outfit.From),
            Persona = o.StrictRef("persona", PetPersona.From),
            Origin = o.Strict("origin", SwiftJson.Uuid),
        };
    }
}

// MARK: - 修图记录

/// 手动修图的一笔：擦掉或补回。坐标归一化（0…1，原点在照片左上角）
public sealed class CutoutStroke
{
    /// true = 擦掉，false = 补回
    public bool Erase;
    /// 笔刷半径，相对照片长边
    public double Radius;
    public List<(double X, double Y)> Points = [];

    public JsonNode ToJson() => new JsonObject
    {
        ["erase"] = Erase,
        ["radius"] = Radius,
        ["points"] = SwiftJson.Array(Points, p => SwiftJson.Point(p.X, p.Y)),
    };

    public static CutoutStroke From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        return new CutoutStroke
        {
            Erase = o.Required("erase", Bool),
            Radius = o.Required("radius", Double),
            Points = o.Required("points", x => SwiftJson.List(x, SwiftJson.Point)),
        };
    }
}

/// 一只桌宠的全部手动修改，存在 pets/<id>/edits.json。没改过就是空的
public sealed class CutoutEdits : Stored
{
    public List<CutoutStroke> Strokes = [];
    /// 头部框（归一化，原点左上）。null = 用自动找到的框
    public (double X, double Y, double W, double H)? HeadBox;

    public bool IsEmpty => Strokes.Count == 0 && HeadBox == null;

    public override JsonNode ToJson()
    {
        var o = new JsonObject { ["strokes"] = SwiftJson.Array(Strokes, s => s.ToJson()) };
        if (HeadBox is { } b) o["headBox"] = SwiftJson.Rect(b.X, b.Y, b.W, b.H);
        return o;
    }

    public static CutoutEdits From(JsonNode n)
    {
        var o = SwiftJson.Object(n);
        return new CutoutEdits
        {
            Strokes = o.Required("strokes", x => SwiftJson.List(x, CutoutStroke.From)),
            HeadBox = o.Strict("headBox", SwiftJson.Rect),
        };
    }
}
