using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage;

/// 一件道具挂在身上哪儿（Mac PropSpot）：相对脚底，y 向上；跟着身子一起动
public readonly record struct PropSpot(double X, double Y, double Angle = 0, bool Grounded = false);

public static class PropSpots
{
    /// 默认的位置（Mac defaultPropSpot）：按头和身子的范围算。
    /// 扇子握在左手（脸左边），牌子举在右边（板子往外伸），文件和书捧在胸前，键盘放在脚前面的地上
    public static PropSpot Default(IPetLook look, PropKind k)
    {
        Box head = look.HeadRect, body = look.HitRect;
        return k switch
        {
            PropKind.Fan => new(body.MinX - 13, head.MinY + 2, 0.3),
            PropKind.Sign => new(body.MaxX + 12, Math.Max(16, head.MinY * 0.55), -0.06),
            PropKind.File => new(0, Math.Max(14, head.MinY * 0.5)),
            PropKind.Book => new(0, Math.Max(8, head.MinY * 0.3)),
            _ => new(0, -14, 0, true),
        };
    }
}

/// 画好的一件道具：本体（白色贴纸底 + 彩色 + 线稿）和投影，rect = 在道具自己的坐标里占的范围（点，y 向上）
public sealed class PropSticker(SKImage image, SKImage shadow, SKRect rect, SKRect shadowRect) : IDisposable
{
    public readonly SKImage Image = image, Shadow = shadow;
    public readonly SKRect Rect = rect, ShadowRect = shadowRect;
    public void Dispose() { Image.Dispose(); Shadow.Dispose(); }
}

/// 道具（Mac PropArt）：小团扇、牌子、叼来的文件、小键盘、书。和装扮一样是程序画的贴纸风（彩色本体 + 白色贴纸底 + 线稿）。
/// 每件画在自己的坐标系里（点，y 向上），原点就是拿着的位置：扇子 / 牌子 = 握柄底端，文件 / 书 = 正中下方，键盘 = 底边中间（放在地上）
public static class PropArt
{
    /// 白色贴纸底的宽度（Mac AccessoryArt.outline）
    public const float Outline = 2.2f;

    static SKColor Rgb(double r, double g, double b) => new Tufty.Core.Rgb(r, g, b).Sk();
    static SKColor Line(double r, double g, double b) => Tone.Line(new Tufty.Core.Rgb(r, g, b)).Sk();
    static readonly (SKColor Fill, SKColor Line) Wood = (Rgb(0.78, 0.56, 0.34), Line(0.78, 0.56, 0.34));

    static SKPath Rect(float x, float y, float w, float h, float r = 0) =>
        r > 0 ? StickerArt.RoundRect(x, y, w, h, r) : StickerArt.Path(b => b.AddRect(SKRect.Create(x, y, w, h)));
    static SKPath Circle(float x, float y, float w, float h) => StickerArt.Oval(x, y, w, h);

    /// 画一件道具。k = 每点几个像素；icon = 文件的图标（没有就画一张折了角的纸）
    public static PropSticker Render(Prop p, float k, SKImage? icon = null) => p switch
    {
        Prop.Fan => Fan(k),
        Prop.Sign s => Sign(s.Text, k),
        Prop.File f => File(f.Name, icon, k),
        Prop.Keyboard => Keyboard(k),
        _ => Book(k),
    };

    /// 小团扇：圆扇面 + 扇骨 + 木柄
    static PropSticker Fan(float k)
    {
        var handle = Rect(-1.8f, 0, 3.6f, 17, 1.8f);
        var face = Circle(-15, 15, 30, 30);
        return Sticker([handle, face], k, c =>
        {
            StickerArt.Fill(c, handle, Wood.Fill);
            StickerArt.Stroke(c, handle, Wood.Line, 1.1f);
            StickerArt.Fill(c, face, Rgb(0.74, 0.89, 0.98));
            // 扇面上一朵小花
            c.Save();
            c.ClipPath(face, antialias: true);
            for (int i = 0; i < 5; i++)
            {
                double a = i / 5.0 * 2 * Math.PI + 0.3;
                StickerArt.FillOval(c, SKRect.Create((float)(6 + Math.Cos(a) * 3.4 - 2.6), (float)(34 + Math.Sin(a) * 3.4 - 2.6), 5.2f, 5.2f), Rgb(1, 0.66, 0.76));
            }
            StickerArt.FillOval(c, SKRect.Create(4.6f, 32.6f, 2.8f, 2.8f), Rgb(1, 0.86, 0.4));
            // 扇骨：从柄头散开
            var ribs = new (float, float, float, float)[7];
            for (int i = 0; i < 7; i++)
            {
                double a = Math.PI * (0.18 + 0.64 * i / 6);
                ribs[i] = (0, 16, (float)(Math.Cos(a) * 30), (float)(16 + Math.Sin(a) * 30));
            }
            StickerArt.Lines(c, Rgb(0.55, 0.74, 0.88), 0.7f, ribs);
            c.Restore();
            StickerArt.Stroke(c, face, Line(0.6, 0.78, 0.92), 1.3f);
        });
    }

    /// 举着的牌子：木棍 + 米色板子，上面写一两行字（第一行大一点、红色，比如会议时间）
    static PropSticker Sign(string text, float k)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').Take(2).ToArray();
        var first = new TextArt(lines.Length > 0 ? lines[0] : "", 15, SKFontStyleWeight.ExtraBold, Rgb(0.86, 0.28, 0.24), 104);
        var second = lines.Length > 1 ? new TextArt(lines[1], 12, SKFontStyleWeight.Bold, Rgb(0.3, 0.24, 0.2), 104) : null;
        float textW = Math.Max(first.Width, second?.Width ?? 0);
        float w = Math.Min(118, Math.Max(64, textW + 18));
        float h = second == null ? 32 : 48;
        var stick = Rect(-2, 0, 4, 34, 2);
        // 棍子握在板子靠左的地方：板子往外伸，不挡脸
        const float left = -14;
        var board = Rect(left, 30, w, h, 7);
        return Sticker([stick, board], k, c =>
        {
            StickerArt.Fill(c, stick, Wood.Fill);
            StickerArt.Stroke(c, stick, Wood.Line, 1.1f);
            StickerArt.Fill(c, board, Rgb(1, 0.97, 0.88));
            StickerArt.Stroke(c, board, Line(0.84, 0.66, 0.42), 1.6f);
            // 两颗钉子
            foreach (float x in new[] { left + 6, left + w - 6 })
                StickerArt.FillOval(c, SKRect.Create(x - 1.6f, 30 + h - 7.6f, 3.2f, 3.2f), Rgb(0.7, 0.55, 0.38));
            if (second != null)
            {
                first.Draw(c, left + w / 2, 30 + h - 21);
                second.Draw(c, left + w / 2, 30 + 9);
            }
            else first.Draw(c, left + w / 2, 30 + h / 2 - 5);
        });
    }

    /// 叼来的文件：文件图标（白底圆角贴纸）+ 下面一个小名牌
    static PropSticker File(string name, SKImage? icon, float k)
    {
        var label = new TextArt(name, 9, SKFontStyleWeight.SemiBold, Rgb(0.25, 0.25, 0.28), 74);
        float tagW = label.Width + 10;
        var card = Rect(-19, 2, 38, 38, 8);
        var tag = Rect(-tagW / 2, -13, tagW, 14, 7);
        return Sticker([card, tag], k, c =>
        {
            if (icon != null)
            {
                // 图片是 y 向下的：翻过来画
                c.Save();
                c.Translate(-17, 38);
                c.Scale(1, -1);
                using var paint = new SKPaint { IsAntialias = true };
                c.DrawImage(icon, SKRect.Create(0, 0, 34, 34), new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
                c.Restore();
            }
            else
            {
                // 没有图标：画一张折了角的纸
                using var paper = StickerArt.Path(b =>
                {
                    b.MoveTo(-11, 6); b.LineTo(11, 6); b.LineTo(11, 28); b.LineTo(4, 35); b.LineTo(-11, 35); b.Close();
                });
                StickerArt.Fill(c, paper, Rgb(0.97, 0.97, 0.99));
                StickerArt.Stroke(c, paper, Rgb(0.6, 0.62, 0.7), 1.2f);
            }
            StickerArt.Fill(c, tag, Rgb(1, 1, 1));
            StickerArt.Stroke(c, tag, Rgb(0.78, 0.8, 0.86), 0.9f);
            label.Draw(c, 0, -9.2f);
        });
    }

    /// 小键盘：放在地上，三排小键 + 一条空格
    static PropSticker Keyboard(float k)
    {
        const float w = 78, h = 22;
        var keyboardBase = Rect(-w / 2, 0, w, h, 5);
        return Sticker([keyboardBase], k, c =>
        {
            StickerArt.Fill(c, keyboardBase, Rgb(0.92, 0.93, 0.96));
            StickerArt.Stroke(c, keyboardBase, Line(0.62, 0.64, 0.72), 1.4f);
            const float keyW = 5.6f, gap = 1.5f;
            for (int row = 0; row < 3; row++)
            {
                int n = 10 - row;
                float rowW = n * keyW + (n - 1) * gap;
                for (int i = 0; i < n; i++)
                {
                    float x = -rowW / 2 + i * (keyW + gap);
                    using var key = Rect(x, 15 - row * 4 - 1.6f, keyW, 3.4f, 0.9f);
                    StickerArt.Fill(c, key, (row + i) % 7 == 3 ? Rgb(1, 0.72, 0.8) : Rgb(1, 1, 1));
                    StickerArt.Stroke(c, key, Rgb(0.7, 0.72, 0.8), 0.5f);
                }
            }
            using var space = Rect(-15, 2.6f, 30, 3.4f, 1);
            StickerArt.Fill(c, space, Rgb(1, 1, 1));
            StickerArt.Stroke(c, space, Rgb(0.7, 0.72, 0.8), 0.5f);
        });
    }

    /// 打开的书：红色封皮 + 两页，书页上几行字
    static PropSticker Book(float k)
    {
        var cover = StickerArt.Path(b =>
        {
            b.MoveTo(-27, 3); b.LineTo(0, 0); b.LineTo(27, 3); b.LineTo(27, 31); b.LineTo(0, 28); b.LineTo(-27, 31); b.Close();
        });
        static SKPath Page(float s) => StickerArt.Path(b =>
        {
            b.MoveTo(0, 2.5f); b.LineTo(s * 24.5f, 5); b.LineTo(s * 24.5f, 31); b.QuadTo(s * 12, 33.5f, 0, 29.5f); b.Close();
        });
        return Sticker([cover], k, c =>
        {
            StickerArt.Fill(c, cover, Rgb(0.86, 0.36, 0.34));
            StickerArt.Stroke(c, cover, Line(0.86, 0.36, 0.34), 1.3f);
            foreach (float s in new[] { -1f, 1f })
            {
                using var p = Page(s);
                StickerArt.Fill(c, p, Rgb(1, 0.99, 0.95));
                StickerArt.Stroke(c, p, Rgb(0.78, 0.72, 0.64), 0.8f);
                var text = new (float, float, float, float)[4];
                for (int i = 0; i < 4; i++)
                {
                    float y = 10 + i * 4.6f;
                    text[i] = (s * 4, y, s * (i == 3 ? 13 : 20), y + 1);
                }
                StickerArt.Lines(c, Rgb(0.72, 0.7, 0.72), 1, text);
            }
        });
    }

    /// 白色贴纸底 + 画上去的本体（Mac AccessoryArt.render），再做一张模糊的投影
    /// outline = 白色贴纸底多宽（眼镜细一点：1.3）
    internal static PropSticker Sticker(SKPath[] shapes, float k, Action<SKCanvas> draw, float outline = Outline)
    {
        using var white = new SKPaint
        {
            Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.StrokeAndFill, StrokeWidth = outline * 2,
            StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round,
        };
        var box = StickerArt.Bounds(shapes);
        box.Inflate(outline + 2, outline + 2);
        var (image, rect) = Draw(box, k, c =>
        {
            foreach (var p in shapes) c.DrawPath(p, white);
            draw(c);
        });
        // 投影：白底的形状涂黑、模糊 0.7 点（Mac 投影半径 1.4 ≈ 高斯 σ 0.7），四周多留一点
        var shadowBox = box;
        shadowBox.Inflate(2.5f, 2.5f);
        var (shadow, shadowRect) = Draw(shadowBox, k, c =>
        {
            using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 0.7f);
            using var black = new SKPaint
            {
                Color = SKColors.Black, IsAntialias = true, Style = SKPaintStyle.StrokeAndFill, StrokeWidth = outline * 2,
                StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round, MaskFilter = blur,
            };
            foreach (var p in shapes) c.DrawPath(p, black);
        });
        foreach (var p in shapes) p.Dispose();
        return new PropSticker(image, shadow, rect, shadowRect);
    }

    static (SKImage, SKRect) Draw(SKRect box, float k, Action<SKCanvas> draw)
    {
        var info = new SKImageInfo(Math.Max(1, (int)Math.Ceiling(box.Width * k)), Math.Max(1, (int)Math.Ceiling(box.Height * k)), SKColorType.Bgra8888, SKAlphaType.Premul);
        using var s = SKSurface.Create(info);
        var c = s.Canvas;
        c.Clear(SKColors.Transparent);
        c.Scale(k, -k);                         // 点、y 朝上 → 图片像素
        c.Translate(-box.Left, -box.Bottom);
        draw(c);
        return (s.Snapshot(), new SKRect(box.Left, box.Bottom - info.Height / k, box.Left + info.Width / k, box.Bottom));
    }
}

/// 一行字（Mac TextArt）：量好宽度，太长就缩小字号（最小到 3/4），再长就截掉中间加「…」。
/// 中文用雅黑、韩文 Malgun Gothic、西文 Segoe UI（和气泡一样），按要的粗细
internal sealed class TextArt
{
    readonly List<(string Text, SKFont Font)> runs = [];
    readonly SKColor color;
    public float Width { get; }
    /// 实际画出来的字（截过的话带「…」）
    public string Text { get; }

    public TextArt(string s, float size, SKFontStyleWeight weight, SKColor color, float maxWidth)
    {
        this.color = color;
        float sz = size;
        var g = SwiftText.Graphemes(s).ToList();
        float w = Measure(g, sz, weight);
        while (w > maxWidth && sz > size * 0.75f) { sz -= 0.5f; w = Measure(g, sz, weight); }
        if (w > maxWidth)
        {
            // 截掉中间，留头尾（文件名的扩展名还看得见）
            var kept = g;
            int cut = 1;
            while (cut < g.Count)
            {
                int headN = (g.Count - cut + 1) / 2, tailN = g.Count - cut - headN;
                kept = [.. g.Take(headN), "…", .. g.Skip(g.Count - tailN)];
                if (Measure(kept, sz, weight) <= maxWidth) break;
                cut++;
            }
            g = kept;
        }
        Text = string.Concat(g);
        Build(g, sz, weight);
        Width = runs.Sum(r => r.Font.MeasureText(r.Text));
    }

    static readonly Dictionary<(string, SKFontStyleWeight), SKTypeface> Faces = [];

    static SKTypeface Face(string grapheme, SKFontStyleWeight weight)
    {
        var basic = Bubble.FaceFor(char.ConvertToUtf32(grapheme, 0));
        var key = (basic.FamilyName, weight);
        lock (Faces)
        {
            if (!Faces.TryGetValue(key, out var face))
                Faces[key] = face = SKTypeface.FromFamilyName(basic.FamilyName, weight, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright) ?? basic;
            return face;
        }
    }

    static float Measure(List<string> g, float size, SKFontStyleWeight weight)
    {
        float w = 0;
        foreach (var piece in g)
        {
            using var f = new SKFont(Face(piece, weight), size) { Subpixel = true };
            w += f.MeasureText(piece);
        }
        return w;
    }

    void Build(List<string> g, float size, SKFontStyleWeight weight)
    {
        foreach (var piece in g)
        {
            var face = Face(piece, weight);
            if (runs.Count > 0 && runs[^1].Font.Typeface == face) runs[^1] = (runs[^1].Text + piece, runs[^1].Font);
            else runs.Add((piece, new SKFont(face, size) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias }));
        }
    }

    /// 在 y 向上的画布上画：中间对准 centerX，基线在 baselineY
    public void Draw(SKCanvas c, float centerX, float baselineY)
    {
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        float x = centerX - Width / 2;
        foreach (var (text, font) in runs)
        {
            c.Save();
            c.Translate(x, baselineY);
            c.Scale(1, -1);
            c.DrawText(text, 0, 0, SKTextAlign.Left, font, paint);
            c.Restore();
            x += font.MeasureText(text);
            font.Dispose();
        }
        runs.Clear();
    }
}

/// 桌宠的道具（Mac PropLayers）：一个拿在手上（跟着身子一起动），一个放在地上（键盘，不跟着身子弹）。
/// 每帧 Draw：道具换了就重画，姿势不对（睡着、被拎着……）就先不画；扇子一直扇、牌子轻轻晃
public sealed class PropLayer : IDisposable
{
    /// 文件的图标（App 那边用系统的图标；没有就画一张纸）
    public static Func<string, SKImage?>? FileIcon;

    Prop? current;
    SKImage? icon;
    PropSticker? sticker;
    double stickerUnit = -1;
    readonly SKPaint paint = new() { IsAntialias = true };
    readonly SKPaint shadowPaint = new() { IsAntialias = true, Color = SKColors.Black.WithAlpha((byte)Math.Round(StickerArt.ShadowOpacity * 0.8 * 255)) };
    static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.None);

    /// 正在显示的道具（自测用）
    public Prop? Shown { get; private set; }

    /// root = 身子那层（点、y 向上，跟着身子动）；ground = 脚底那层（不跟着身子弹）
    public void Draw(SKCanvas c, IPetLook look, SKMatrix ground, Prop? p, PetMode mode, double t, double unit)
    {
        Shown = null;
        if (!Equals(p, current))
        {
            current = p;
            Free();
            if (p is Prop.File f)
            {
                try { icon = FileIcon?.Invoke(f.Path); }
                catch (Exception e) when (e is not OutOfMemoryException) { icon = null; }
            }
        }
        if (p == null || !p.Kind.Shown(mode)) return;
        if (sticker == null || unit != stickerUnit)
        {
            sticker?.Dispose();
            stickerUnit = unit;
            // Mac 道具图按 3 倍画：屏幕上至少 3 倍，放大时跟着变清楚
            sticker = PropArt.Render(p, (float)Math.Max(3, unit * 2), icon);
        }

        var spot = look.SpotFor(p.Kind);
        double angle = spot.Angle, dy = 0;
        switch (p.Kind)
        {
            case PropKind.Fan: angle += Math.Sin(t * 11) * 0.3; break;                       // 一直扇
            case PropKind.Sign: angle += Math.Sin(t * 2.2) * 0.05; dy = Math.Sin(t * 4.4) * 1.5; break;
            case PropKind.File or PropKind.Book: dy = Math.Sin(t * 2.4) * 0.8; break;
        }
        var m = (spot.Grounded ? ground : look.Root)
            .PreConcat(SKMatrix.CreateTranslation((float)spot.X, (float)(spot.Y + dy)))
            .PreConcat(SKMatrix.CreateRotation((float)angle));
        c.Save();
        // 投影往下挪一点（屏幕上的方向，和贴纸身子一样）
        Blit(c, SKMatrix.CreateTranslation(0, (float)(StickerArt.ShadowDown * unit)).PreConcat(m), sticker.Shadow, sticker.ShadowRect, shadowPaint);
        Blit(c, m, sticker.Image, sticker.Rect, paint);
        c.Restore();
        Shown = p;
    }

    static void Blit(SKCanvas c, SKMatrix m, SKImage img, SKRect r, SKPaint paint)
    {
        c.SetMatrix(m.PreConcat(SKMatrix.CreateScale(1, -1)));
        c.DrawImage(img, new SKRect(r.Left, -r.Bottom, r.Right, -r.Top), Sampling, paint);
    }

    void Free()
    {
        sticker?.Dispose(); sticker = null;
        icon?.Dispose(); icon = null;
        stickerUnit = -1;
    }

    public void Dispose()
    {
        Free();
        paint.Dispose(); shadowPaint.Dispose();
    }
}
