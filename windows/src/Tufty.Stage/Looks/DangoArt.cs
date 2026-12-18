using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage;

/// C 版内置团子的十二种表情（Mac DangoFace），顺序和 Mac 一样：表情图从左到右、从上到下就是这个顺序
public enum DangoFace { Smile, Laugh, Curious, Drowsy, Chewing, Surprised, Asleep, Wink, Eager, Sad, Proud, Speaking }

/// C 版内置团子的画法（Mac DangoArt）。原点是下巴，向上为正（和 Mac 一样，画进 y 朝上的画布里，不用翻转）。
/// 只在生成贴纸图时画一次，颜色是 sRGB 十六进制，线头、拐角都是圆的
public sealed class DangoArt
{
    public const int Cocoa = 0x502318;

    readonly SKCanvas c;
    // 后台生成贴纸与舞台渲染可能同时修改颜色、笔宽和着色器，画笔只在本线程复用。
    [ThreadStatic] static SKPaint? localFill;
    static SKPaint fill => localFill ??= new() { IsAntialias = true, Style = SKPaintStyle.Fill };
    [ThreadStatic] static SKPaint? localPen;
    static SKPaint pen => localPen ??= new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };

    public DangoArt(SKCanvas c) { this.c = c; }

    public static SKColor Hex(int n) => new((byte)(n >> 16), (byte)(n >> 8 & 255), (byte)(n & 255));

    /// 椭圆：中心 (x, y)，半径 w × h（Mac oval）
    public static SKPath Oval(float x, float y, float w, float h) => StickerArt.Path(b => b.AddOval(SKRect.Create(x - w, y - h, 2 * w, 2 * h)));

    /// 一笔一笔连起来的路径（Mac DangoPath：to = 直线，q = 二次曲线，curve = 三次曲线）
    public static DangoPath Line(float x, float y) => new(x, y);

    public void Stroke(SKPath p, int ink, float width)
    {
        pen.Color = Hex(ink); pen.StrokeWidth = width;
        c.DrawPath(p, pen);
    }

    public void Stroke(DangoPath p, int ink, float width) { using var path = p.P; Stroke(path, ink, width); }

    /// 填色（有 bottom 就从上到下渐变），有 ink 再描一圈边
    public void Paint(SKPath p, int top, int? bottom = null, int? ink = null, float width = 2.3f)
    {
        if (bottom is int b) StickerArt.Gradient(c, p, Hex(top), Hex(b));
        else { fill.Color = Hex(top); c.DrawPath(p, fill); }
        if (ink is int i) Stroke(p, i, width);
    }

    public void Paint(DangoPath p, int top, int? bottom = null, int? ink = null, float width = 2.3f)
    {
        using var path = p.P;
        Paint(path, top, bottom, ink, width);
    }

    /// 画一遍，再左右镜像画一遍（Mac both）
    public void Both(Action draw)
    {
        draw();
        c.Save();
        c.Scale(-1, 1);
        draw();
        c.Restore();
    }

    /// 金色小星星（口袋、胸针、团子肚子、期待的眼睛）
    public void Star(float x, float y, float size)
    {
        using var p = StickerArt.Path(b =>
        {
            for (int i = 0; i < 10; i++)
            {
                double a = i * Math.PI / 5, r = size * (i % 2 == 0 ? 1 : 0.56);
                var pt = new SKPoint((float)(x + Math.Sin(a) * r), (float)(y + Math.Cos(a) * r));
                if (i == 0) b.MoveTo(pt); else b.LineTo(pt);
            }
            b.Close();
        });
        Paint(p, 0xFFF391, 0xFFAC19, 0x9C521B, size * 0.19f);
        Stroke(Line(x - size * 0.43f, y + size * 0.22f).To(x - size * 0.22f, y + size * 0.26f).To(x, y + size * 0.68f), 0xFFF9CE, size * 0.13f);
    }

    public static SKPath Jaw() => Line(-59, 49).Curve(-70, 10, -35, 0, 0, 0).Curve(35, 0, 70, 10, 59, 49).Q(0, 107, -59, 49).P;

    public static SKPath Hair() => Line(-64, 39).Q(-71, 59, -51, 73).Curve(-34, 109, 35, 106, 51, 73)
        .Q(73, 59, 63, 34).Q(53, 36, 49, 45).Q(32, 43, 24, 64).Q(23, 54, 10, 51)
        .Curve(18, 39, -7, 34, -16, 54).Q(-27, 46, -37, 54).Q(-43, 41, -64, 39).P;

    public static SKPath Curl() => Line(-1, 96).Curve(-13, 115, 17, 126, 24, 106).Curve(12, 112, 7, 105, 9, 96).P;

    /// 头的轮廓：白色贴纸底按它往外加粗（下巴、头发、翘毛、两只耳朵）
    public static SKPath[] Outline() => [Jaw(), Hair(), Curl(), Oval(-58, 32, 10, 12), Oval(58, 32, 10, 12)];

    /// 画一张脸
    public void Draw(DangoFace face)
    {
        const int ink = Cocoa;
        Both(() => { using var ear = Oval(58, 32, 10, 12); Paint(ear, 0xFFDAB5, 0xF3A579, ink); });
        using (var jaw = Jaw()) Paint(jaw, 0xFFF4D7, 0xFFD2A6, ink);
        using (var cheek = Oval(0, 31, 48, 25)) Paint(cheek, 0xFFE8C6, 0xFFDAAE);
        using var hair = Hair();
        Paint(hair, 0xB45829, 0x87351B, ink, 2.6f);
        c.Save();
        c.ClipPath(hair, antialias: true);
        Paint(Line(-65, 41).Q(-43, 45, -39, 61).Q(-31, 53, -15, 63).Q(-10, 49, 3, 51)
            .To(-1, 55).Q(18, 52, 23, 72).Q(39, 52, 51, 65).Q(52, 47, 66, 40)
            .To(70, 26).To(-70, 26), 0x923C1D, 0x642513);
        Stroke(Line(-65, 48).Q(-64, 62, -50, 70).Q(-36, 97, -6, 96), 0xEF893C, 3);
        Stroke(Line(-50, 71).Q(-38, 94, -9, 96), 0xFFC561, 1.7f);
        Stroke(Line(11, 96).Q(36, 93, 48, 74), 0xD16A31, 2.2f);
        c.Restore();
        Stroke(hair, ink, 2.5f);
        using (var curl = Curl()) Paint(curl, 0xD97831, 0x8F361C, ink);
        Stroke(Line(0, 105).Q(5, 115, 16, 112), 0xFFBA60, 2.4f);
        c.Save();
        c.Translate(-32, 81);
        c.RotateRadians(0.58f);
        using (var shine = Oval(0, 0, 12, 5.5f)) Paint(shine, 0xFFFDEA, 0xFFBC58);
        using (var dot = Oval(-2, 1, 7, 2.3f)) Paint(dot, 0xFFFAE5);
        c.Restore();
        using (var spark = Oval(-15, 86, 3.8f, 3)) Paint(spark, 0xFFF9E2, 0xFFD386);
        Both(() =>
        {
            using var blush = Oval(36, 23, face == DangoFace.Chewing ? 14 : 12, 8);
            Paint(blush, 0xFF9477, 0xFFB38D);
            Stroke(Line(32, 21).To(34, 24), 0xEF6042, 1.8f);
            Stroke(Line(37, 21).To(39, 24), 0xEF6042, 1.8f);
        });
        foreach (float side in new[] { -1f, 1f })
        {
            c.Save();
            c.Translate(side * 23 + (face == DangoFace.Curious ? 3 : 0), 35);
            Eye(face, side);
            c.Restore();
        }
        switch (face)
        {
            case DangoFace.Laugh:
                Paint(Line(-9, 28).Q(0, 24, 9, 28).Curve(8, 9, -8, 9, -9, 28), 0xC5473B, 0xFF9681, ink);
                using (var tongue = Oval(0, 19, 4.5f, 2.3f)) Paint(tongue, 0xFFAB95);
                break;
            case DangoFace.Surprised or DangoFace.Curious or DangoFace.Speaking:
            {
                bool small = face == DangoFace.Curious;
                using var mouth = Oval(small ? 2 : 0, 25, small ? 3 : 6, small ? 3 : face == DangoFace.Speaking ? 4 : 7);
                Paint(mouth, 0x70281D, 0xFF9078, ink);
                break;
            }
            case DangoFace.Chewing: Stroke(Line(-4, 24).Q(0, 27, 4, 24), ink, 2.5f); break;
            case DangoFace.Sad: Stroke(Line(-6, 21).Q(0, 28, 6, 21), ink, 2.8f); break;
            case DangoFace.Proud: Stroke(Line(-6, 25).Q(0, 19, 8, 28), ink, 2.8f); break;
            default: Stroke(Line(-8, 27).Q(-7, 21, 0, 26).Q(7, 21, 8, 27), ink, 2.9f); break;
        }
    }

    void Eye(DangoFace face, float side)
    {
        const int ink = Cocoa;
        if (face == DangoFace.Wink && side > 0)
        {
            Stroke(Line(5, 4).Q(-3, 4, -7, -1).Q(1, 1, 6, -3), ink, 3.2f);
            return;
        }
        switch (face)
        {
            case DangoFace.Asleep: Stroke(Line(-7, 0).Q(0, -9, 7, 0), ink, 3.3f); break;
            case DangoFace.Laugh: Stroke(Line(-7, -1).Q(0, 10, 7, -1), ink, 3.3f); break;
            case DangoFace.Drowsy:
                Stroke(Line(-6, 0).To(6, 0), ink, 2.8f);
                using (var lid = Oval(0, -1, 4, 3)) Paint(lid, ink);
                break;
            case DangoFace.Proud:
                Stroke(Line(-6, 1).Q(0, -5, 6, 1), ink, 3);
                Stroke(Line(-4 * side, 7).To(4 * side, 10), ink, 2);
                break;
            case DangoFace.Eager:
                using (var pupil = Oval(0, 0, 8, 9)) Paint(pupil, ink);
                Star(0, 0, 6.2f);
                break;
            default:
            {
                using (var iris = Oval(0, 0, 6, face == DangoFace.Surprised ? 9 : 7.7f)) Paint(iris, 0x35140F, 0x893B1B, ink, 1.1f);
                using (var glint = Oval(-1, 3.5f, 3, 3)) Paint(glint, 0xFFFAF6);
                using (var low = Oval(1, -4.6f, 1.5f, 1.1f)) Paint(low, 0xC87540);
                if (face == DangoFace.Sad)
                {
                    Stroke(Line(-6 * side, 13).Q(0, 9, 5 * side, 9), ink, 2);
                    using var tear = Oval(3 * side, -6, 4, 2.5f);
                    Paint(tear, 0xF6FCFF, 0x83CEEE);
                }
                else if (face == DangoFace.Surprised || (face == DangoFace.Curious && side > 0))
                    Stroke(Line(-4, 11).Q(1, 15, 6, 12), ink, 2);
                break;
            }
        }
    }
}

/// 一笔一笔连起来的路径（Mac DangoPath）。用完 P 以后归调用的人释放
public sealed class DangoPath
{
    readonly SKPathBuilder b = new();
    public DangoPath(float x, float y) { b.MoveTo(x, y); }
    public DangoPath To(float x, float y) { b.LineTo(x, y); return this; }
    public DangoPath Q(float x, float y, float u, float v) { b.QuadTo(x, y, u, v); return this; }
    public DangoPath Curve(float x, float y, float u, float v, float a, float bb) { b.CubicTo(x, y, u, v, a, bb); return this; }
    public SKPath P { get { var p = b.Detach(); b.Dispose(); return p; } }
}

/// 内置团子的身体部件（Mac DangoSprites）。身体以脚底为零点，四肢以关节为零点，负侧镜像复用同一张图
public static class DangoParts
{
    static SKPath Oval(float x, float y, float w, float h) => DangoArt.Oval(x, y, w, h);
    static DangoPath Line(float x, float y) => DangoArt.Line(x, y);

    public static StickerParts.Part Head() =>
        new(DangoArt.Outline(), (c, v) => new DangoArt(c).Draw((DangoFace)v), Enum.GetValues<DangoFace>().Length, 2);

    public static StickerParts.Part Torso(PetStyle style)
    {
        if (style == PetStyle.Mochi)
        {
            var ball = Line(-35, 67).Curve(-74, 49, -66, 0, 0, 0).Curve(66, 0, 74, 49, 35, 67).P;
            return new([ball], c =>
            {
                var a = new DangoArt(c);
                a.Paint(ball, 0xFFC8CC, 0xF47E91, 0x9D3F43);
                using (var hi = Oval(-45, 40, 5, 8)) a.Paint(hi, 0xFFFAEC);
                using (var hi2 = Oval(-42, 28, 2.4f, 2.4f)) a.Paint(hi2, 0xFFEDE4);
                a.Stroke(Line(-35, 12).Q(0, -3, 35, 12), 0xE3677F, 2);
                a.Star(0, 25, 11);
            });
        }
        if (style == PetStyle.Cat)
        {
            var bib = Line(-21, 64).Curve(-38, 37, -35, 4, 0, 4).Curve(35, 4, 38, 37, 21, 64).P;
            return new([bib], c =>
            {
                var a = new DangoArt(c);
                a.Paint(bib, 0xEE872F, 0xFFCA73, 0x91442A);
                using (var belly = Oval(0, 24, 16, 18)) a.Paint(belly, 0xFFF8D7, 0xFFE5B7);
                a.Both(() =>
                {
                    a.Stroke(Line(26, 43).To(19, 39), 0xCD6422, 3.7f);
                    a.Stroke(Line(28, 33).To(21, 30), 0xCD6422, 3.7f);
                });
            });
        }
        var coat = Line(-24, 62).To(-21, 40).To(-25, 22).Q(-25, 14, 0, 15)
            .Q(25, 14, 25, 22).To(21, 40).To(24, 62).To(-24, 62).P;
        var hood = Line(-25, 64).Q(-34, 49, 0, 49).Q(34, 49, 25, 64).P;
        bool suit = style == PetStyle.Suit, uniform = style == PetStyle.Uniform;
        SKPath[] paths = suit ? [coat] : [coat, hood];
        if (suit) hood.Dispose();
        return new(paths, c =>
        {
            var a = new DangoArt(c);
            if (suit)
            {
                a.Paint(coat, 0x576383, 0x29314C, 0x232236);
                a.Paint(Line(-14, 60).To(0, 28).To(14, 60), 0xFFFDF7);
                a.Paint(Line(-5, 55).To(-2, 50).To(-4, 39).To(0, 30).To(4, 39).To(2, 50).To(5, 55), 0xA0C3FA, 0x507DD3, 0x354772, 1.6f);
                a.Both(() => a.Paint(Line(12, 59).To(19, 49).To(14, 46).To(18, 43).To(0, 28), 0x56658A, 0x364361, 0x211F30, 1.6f));
                a.Star(14, 45, 5.2f);
                using var button = Oval(0, 25, 2.1f, 2.1f);
                a.Paint(button, 0xFFEE85, 0xEF961F, 0x43291D, 1);
            }
            else if (uniform)
            {
                a.Paint(coat, 0xFFFFFF, 0xECE1D6, 0x553A32);
                a.Paint(hood, 0x6988EE, 0x2753AC, 0x223C76);
                a.Stroke(Line(0, 51).To(0, 16), 0x345EAE, 3);
                using (var pull = Oval(0, 45, 2, 4)) a.Paint(pull, 0xC6D4F5, null, 0x214987, 1.3f);
                a.Both(() => a.Stroke(Line(8, 32).To(16, 32).To(20, 25), 0xCBBDB4, 1.5f));
            }
            else
            {
                a.Paint(coat, 0xA9C7FF, 0x6686CE, 0x283A66);
                a.Paint(hood, 0x9DB8F4, 0x5374B9, 0x30436D);
                a.Paint(Line(-11, 36).To(-16, 24).Q(0, 21, 16, 24).To(11, 36).To(-11, 36), 0x89A5E1, 0x6585BF, 0x445888, 1.6f);
                a.Both(() =>
                {
                    a.Stroke(Line(8, 51).To(8, 41), 0xFFF4D2, 3.3f);
                    using var tip = Oval(8, 41, 2, 2);
                    a.Paint(tip, 0xFFFDF1, null, 0xCF9651, 0.9f);
                });
                a.Star(0, 30, 9.6f);
            }
            StickerArt.NeckShadow(c, new SKPoint(0, 59), 24);
        });
    }

    public static StickerParts.Part Arm(PetStyle style)
    {
        var paw = Oval(0, 0, 10, 7.8f);
        if (style == PetStyle.Mochi)
            return new([paw], c =>
            {
                var a = new DangoArt(c);
                a.Paint(paw, 0xFFF5E5, 0xFFAEAB, 0x993D43);
                a.Stroke(Line(-2, -4).To(-2, -6), 0xE58A82, 1.3f);
            });
        paw.Dispose();
        var hand = Oval(0, -23, 7.6f, 7.6f);
        var sleeve = Line(-7, 0).Q(0, 12, 7, 0).To(8, -18).Q(0, -16, -8, -18).To(-7, 0).P;
        return new([sleeve, hand], c =>
        {
            var a = new DangoArt(c);
            if (style == PetStyle.Cat)
            {
                a.Paint(sleeve, 0xFFD181, 0xF19A37, 0x994B23);
                a.Stroke(Line(-6, -6).Q(0, -4, 6, -6), 0xD97426, 3);
                a.Stroke(Line(-6, -13).Q(0, -11, 6, -13), 0xD97426, 2.7f);
            }
            else if (style == PetStyle.Uniform)
            {
                a.Paint(sleeve, 0xFFFCF8, 0xEAE1DA, 0x513126);
                a.Stroke(Line(2, 1).To(2, -16), 0x275DCF, 2.1f);
                a.Stroke(Line(6, 0).To(6, -16), 0x275DCF, 1.9f);
            }
            else if (style == PetStyle.Suit) a.Paint(sleeve, 0x515F82, 0x2B3049, 0x222337);
            else a.Paint(sleeve, 0xB2CEFF, 0x6C8FD8, 0x283961);
            a.Paint(hand, 0xFFF2D9, 0xFFC687, DangoArt.Cocoa);
            if (style == PetStyle.Cat) a.Both(() => a.Stroke(Line(2, -26).To(2, -29), 0xAD632B, 1.4f));
        });
    }

    public static StickerParts.Part Leg(PetStyle style)
    {
        var shoe = Oval(2, -17, 11.7f, 6.8f);
        if (style == PetStyle.Cat)
        {
            var thigh = Oval(0, -8, 12, 14);
            return new([thigh, shoe], c =>
            {
                var a = new DangoArt(c);
                a.Paint(shoe, 0xFFF7D8, null, 0x944421);
                a.Paint(thigh, 0xFFCF6D, 0xEF8F37, 0x944421);
                a.Stroke(Line(4, -9).To(10, -10), 0xCC6126, 3);
            });
        }
        var pants = Line(-8, 4).To(8, 4).To(7, -16).To(-8, -16).To(-8, 4).P;
        bool uniform = style == PetStyle.Uniform;
        return new([pants, shoe], c =>
        {
            var a = new DangoArt(c);
            a.Paint(pants, uniform ? 0xF9F9F2 : 0x45506D, uniform ? 0xECE0D5 : 0x283245, 0x30293A);
            if (uniform)
            {
                a.Stroke(Line(4, -3).To(4, -13), 0x285FC6, 3.5f);
                a.Paint(shoe, 0x6280CE, 0x2552C0, DangoArt.Cocoa);
                a.Stroke(Line(-8, -18).Q(1, -24, 12, -18), 0xFFF2D6, 2);
            }
            else
            {
                a.Paint(shoe, 0xAE5F38, 0x62321E, DangoArt.Cocoa);
                using var shine = Oval(5, -15, 3, 1.1f);
                a.Paint(shine, 0xE7A86B);
            }
        });
    }

    public static StickerParts.Part Ear()
    {
        var ear = Line(-18, 0).Q(-2, 17, 11, 18).Q(21, 19, 12, -23).P;
        return new([ear], c =>
        {
            var a = new DangoArt(c);
            a.Paint(ear, 0xFFD373, 0xEE8729, DangoArt.Cocoa);
            a.Paint(Line(-9, 0).Q(3, 12, 9, 12).Q(12, 9, 8, -14), 0xFF9E83, 0xFFE4C0);
        });
    }

    public static StickerParts.Part Tail()
    {
        var tail = Line(0, -5).Curve(35, -6, 38, 26, 32, 38).Curve(29, 48, 14, 44, 18, 33).Q(25, 10, 0, 8).P;
        return new([tail], c =>
        {
            var a = new DangoArt(c);
            a.Paint(tail, 0xFFC25D, 0xEB8225, 0x87411E);
            using (var tip = Oval(25, 36, 6.2f, 6)) a.Paint(tip, 0xFFF5D6);
            a.Stroke(Line(21, 25).To(32, 23), 0xCC6123, 3.4f);
            a.Stroke(Line(19, 17).To(29, 13), 0xCC6123, 3.4f);
        });
    }

    public static StickerParts.Part Fold()
    {
        var p = Line(1, 0).Q(1, 27, 36, 30).To(1, 0).P;
        return new([p], c => new DangoArt(c).Paint(p, 0xFFFDF6, 0xD2B997, 0xB19B81, 1));
    }

    public static StickerParts.Part Cookie()
    {
        var p = Oval(0, 0, 10, 10);
        return new([p], c =>
        {
            var a = new DangoArt(c);
            a.Paint(p, 0xFFE199, 0xE39139, 0x914622);
            foreach (var (x, y) in new[] { (-4, 2), (3, 5), (2, -4) })
            {
                using var chip = Oval(x, y, 1.8f, 1.8f);
                a.Paint(chip, 0x874321);
            }
        });
    }
}
