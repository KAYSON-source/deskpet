using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage;

/// 帽子、眼镜、脖子上的（Mac AccessoryArt）：全是程序画的贴纸风（彩色本体 + 白色贴纸底 + 线稿），和身体一个风格。
/// 每件画在自己的坐标系里（点，y 向上），原点就是挂的位置：帽子 = 帽檐中间，眼镜 = 两眼中间，脖子上的 = 下巴尖
public static class AccessoryArt
{
    static SKColor Rgb(double r, double g, double b, double a = 1) => new Tufty.Core.Rgb(r, g, b).Sk().WithAlpha((byte)Math.Round(a * 255));
    static SKColor Line(double r, double g, double b, double a = 1) => Tone.Line(new Tufty.Core.Rgb(r, g, b)).Sk().WithAlpha((byte)Math.Round(a * 255));
    static SKColor Rgb((double r, double g, double b) c, double a = 1) => Rgb(c.r, c.g, c.b, a);
    static SKColor Line((double r, double g, double b) c, double a = 1) => Line(c.r, c.g, c.b, a);
    static SKPath Circle(double x, double y, double r) => StickerArt.Oval((float)(x - r), (float)(y - r), (float)(2 * r), (float)(2 * r));
    static SKPath RoundRect(double x, double y, double w, double h, double r) => StickerArt.RoundRect((float)x, (float)y, (float)w, (float)h, (float)r);
    static float LineW(double w) => (float)Math.Max(0.9, Math.Min(1.6, w * 0.016));
    static void Fill(SKCanvas c, SKPath p, SKColor col) => StickerArt.Fill(c, p, col);
    static void Stroke(SKCanvas c, SKPath p, SKColor col, double w) => StickerArt.Stroke(c, p, col, (float)w);
    static SKPoint P(double x, double y) => new((float)x, (float)y);

    // MARK: 帽子（w = 头在帽檐那儿的宽度）

    public static PropSticker Hat(HatKind k, double w, float px) => k switch
    {
        HatKind.Beanie => Beanie(w, px),
        HatKind.Cap => Cap(w, px),
        HatKind.Party => Party(w, px),
        _ => Crown(w, px),
    };

    /// 毛线帽：圆顶 + 翻边罗纹 + 顶上一个毛球
    static PropSticker Beanie(double w, float px)
    {
        var dome = StickerArt.Path(b =>
        {
            b.MoveTo(P(-0.47 * w, 0.08 * w));
            b.CubicTo(P(-0.49 * w, 0.38 * w), P(-0.28 * w, 0.52 * w), P(0, 0.52 * w));
            b.CubicTo(P(0.28 * w, 0.52 * w), P(0.49 * w, 0.38 * w), P(0.47 * w, 0.08 * w));
            b.Close();
        });
        var cuff = RoundRect(-0.52 * w, -0.07 * w, 1.04 * w, 0.2 * w, 0.07 * w);
        var pom = Circle(0, 0.55 * w, 0.1 * w);
        var main = (0.86, 0.37, 0.34); var band = (0.76, 0.28, 0.27); var cream = (0.99, 0.95, 0.88);
        float lw = LineW(w);
        return PropArt.Sticker([dome, cuff, pom], px, c =>
        {
            Fill(c, pom, Rgb(cream)); Stroke(c, pom, Line(0.85, 0.8, 0.7), lw);
            Fill(c, dome, Rgb(main));
            // 毛线的纹路
            c.Save(); c.ClipPath(dome, antialias: true);
            using (var knit = StickerArt.Path(b =>
            {
                for (int i = -3; i <= 3; i++)
                {
                    double x = i * 0.13 * w;
                    b.MoveTo(P(x, 0.1 * w));
                    b.QuadTo(P(x * 1.05, 0.36 * w), P(x * 0.5, 0.54 * w));
                }
            }))
                Stroke(c, knit, Line(main, 0.35), lw * 0.8);
            c.Restore();
            Stroke(c, dome, Line(main), lw);
            Fill(c, cuff, Rgb(band));
            c.Save(); c.ClipPath(cuff, antialias: true);
            using (var ribs = StickerArt.Path(b =>
            {
                for (double x = -0.48 * w; x < 0.5 * w; x += 0.075 * w) { b.MoveTo(P(x, -0.05 * w)); b.LineTo(P(x, 0.11 * w)); }
            }))
                Stroke(c, ribs, Line(band, 0.45), lw * 0.8);
            c.Restore();
            Stroke(c, cuff, Line(band), lw);
        });
    }

    /// 棒球帽（正面）：半圆的帽顶、中间一道缝、顶上一颗扣子，下面一圈帽舌
    static PropSticker Cap(double w, float px)
    {
        var crown = StickerArt.Path(b =>
        {
            b.MoveTo(P(-0.47 * w, 0.03 * w));
            b.CubicTo(P(-0.47 * w, 0.36 * w), P(-0.27 * w, 0.47 * w), P(0, 0.47 * w));
            b.CubicTo(P(0.27 * w, 0.47 * w), P(0.47 * w, 0.36 * w), P(0.47 * w, 0.03 * w));
            b.Close();
        });
        var bill = StickerArt.Path(b =>
        {
            b.MoveTo(P(-0.5 * w, 0.05 * w));
            b.QuadTo(P(0, 0.13 * w), P(0.5 * w, 0.05 * w));
            b.QuadTo(P(0, -0.2 * w), P(-0.5 * w, 0.05 * w));
            b.Close();
        });
        var button = Circle(0, 0.47 * w, 0.035 * w);
        var main = (0.29, 0.5, 0.85); var dark = (0.2, 0.36, 0.67);
        float lw = LineW(w);
        return PropArt.Sticker([crown, bill, button], px, c =>
        {
            Fill(c, crown, Rgb(main));
            using (var seams = StickerArt.Path(b =>
            {
                b.MoveTo(P(0, 0.46 * w)); b.LineTo(P(0, 0.33 * w));
                b.MoveTo(P(-0.06 * w, 0.45 * w)); b.QuadTo(P(-0.28 * w, 0.36 * w), P(-0.3 * w, 0.06 * w));
                b.MoveTo(P(0.06 * w, 0.45 * w)); b.QuadTo(P(0.28 * w, 0.36 * w), P(0.3 * w, 0.06 * w));
            }))
                Stroke(c, seams, Line(main, 0.6), lw * 0.8);
            using (var badge = Circle(0, 0.24 * w, 0.075 * w))
            {
                Fill(c, badge, Rgb(1, 0.98, 0.94)); Stroke(c, badge, Line(main), lw * 0.8);
            }
            using (var dot = Circle(0, 0.24 * w, 0.03 * w)) Fill(c, dot, Rgb(1, 0.78, 0.3));
            Stroke(c, crown, Line(main), lw);
            Fill(c, button, Rgb(dark)); Stroke(c, button, Line(dark), lw * 0.7);
            Fill(c, bill, Rgb(dark)); Stroke(c, bill, Line(dark), lw);
        });
    }

    /// 派对帽：斜条纹的尖帽子，帽尖一个毛球，帽底一圈毛边
    static PropSticker Party(double w, float px)
    {
        double bw = 0.6 * w, h = 0.88 * w;
        var cone = StickerArt.Path(b =>
        {
            b.MoveTo(P(-bw / 2, 0.02 * w)); b.LineTo(P(0.02 * w, h)); b.LineTo(P(bw / 2, 0.02 * w)); b.Close();
        });
        var trim = RoundRect(-bw / 2 - 0.04 * w, -0.05 * w, bw + 0.08 * w, 0.11 * w, 0.05 * w);
        var pom = Circle(0.02 * w, h, 0.075 * w);
        var pink = (0.98, 0.47, 0.62); var yellow = (1.0, 0.84, 0.38);
        float lw = LineW(w);
        return PropArt.Sticker([cone, trim, pom], px, c =>
        {
            Fill(c, cone, Rgb(pink));
            c.Save(); c.ClipPath(cone, antialias: true);
            for (double y = -0.3 * w; y < h; y += 0.22 * w)
            {
                using var band = StickerArt.Path(b =>
                {
                    b.MoveTo(P(-w, y)); b.LineTo(P(w, y + 0.45 * w)); b.LineTo(P(w, y + 0.55 * w)); b.LineTo(P(-w, y + 0.1 * w)); b.Close();
                });
                Fill(c, band, Rgb(yellow));
            }
            c.Restore();
            Stroke(c, cone, Line(pink), lw);
            Fill(c, trim, Rgb(0.99, 0.96, 0.9)); Stroke(c, trim, Line(0.85, 0.8, 0.72), lw);
            Fill(c, pom, Rgb(yellow)); Stroke(c, pom, Line(yellow), lw);
        });
    }

    /// 皇冠：金色五个尖，尖上和中间镶宝石
    static PropSticker Crown(double w, float px)
    {
        double cw = 0.72 * w;
        var body = StickerArt.Path(b =>
        {
            b.MoveTo(P(-cw / 2, 0)); b.LineTo(P(-cw / 2, 0.3 * w)); b.LineTo(P(-cw / 4, 0.16 * w)); b.LineTo(P(0, 0.36 * w));
            b.LineTo(P(cw / 4, 0.16 * w)); b.LineTo(P(cw / 2, 0.3 * w)); b.LineTo(P(cw / 2, 0)); b.Close();
        });
        var band = StickerArt.Path(b => b.AddRect(SKRect.Create(-(float)(cw / 2), 0, (float)cw, (float)(0.1 * w))));
        SKPath[] tips = [Circle(-cw / 2, 0.3 * w, 0.035 * w), Circle(0, 0.36 * w, 0.04 * w), Circle(cw / 2, 0.3 * w, 0.035 * w)];
        var gold = (0.99, 0.8, 0.28); var deep = (0.93, 0.64, 0.17);
        (double, double, double)[] gems = [(0.35, 0.6, 0.95), (0.92, 0.25, 0.32), (0.35, 0.78, 0.5)];
        float lw = LineW(w);
        return PropArt.Sticker([body, .. tips], px, c =>
        {
            Fill(c, body, Rgb(gold));
            Fill(c, band, Rgb(deep));
            Stroke(c, body, Line(gold), lw);
            for (int i = 0; i < 3; i++) { Fill(c, tips[i], Rgb(gems[i])); Stroke(c, tips[i], Line(gold), lw * 0.8); }
            using (var gem = Circle(0, 0.05 * w, 0.04 * w)) { Fill(c, gem, Rgb(0.92, 0.25, 0.32)); Stroke(c, gem, Line(deep), lw * 0.8); }
            // 一点反光
            using (var shine = Circle(-cw / 2 + 0.07 * w, 0.2 * w, 0.02 * w)) Fill(c, shine, Rgb(1, 1, 1, 0.7));
            band.Dispose();
        });
    }

    // MARK: 眼镜（d = 两眼距离）

    public static PropSticker Glasses(GlassesKind k, double d, float px)
    {
        float fw = (float)Math.Max(1.1, 0.075 * d);            // 镜框粗细
        double r = 0.42 * d;
        SKPath[] lenses = k switch
        {
            GlassesKind.Round => [Circle(-d / 2, 0, r), Circle(d / 2, 0, r)],
            GlassesKind.Shades => [.. new[] { -1.0, 1.0 }.Select(s => RoundRect(s * d / 2 - 0.46 * d, -0.32 * d, 0.92 * d, 0.62 * d, 0.24 * d))],
            _ => [Heart(-d / 2, -0.02 * d, 0.98 * d), Heart(d / 2, -0.02 * d, 0.98 * d)],
        };
        double inner = k == GlassesKind.Shades ? 0.46 * d : r;
        using var frame = StickerArt.Path(b =>
        {
            foreach (var l in lenses) b.AddPath(l);
            b.MoveTo(P(-d / 2 + inner * 0.92, 0.08 * d));
            b.QuadTo(P(0, 0.2 * d), P(d / 2 - inner * 0.92, 0.08 * d));
            if (k == GlassesKind.Shades) { b.MoveTo(P(-d / 2 - 0.3 * d, 0.29 * d)); b.LineTo(P(d / 2 + 0.3 * d, 0.29 * d)); }
            foreach (double s in new[] { -1.0, 1.0 })
            {
                b.MoveTo(P(s * (d / 2 + inner * 0.98), 0.1 * d));
                b.LineTo(P(s * (d / 2 + inner + 0.14 * d), 0.14 * d));
            }
        });
        // 白色贴纸底只垫在镜框下面（镜片是透明的，不能垫白）
        using var pen = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = fw, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, StrokeMiter = 4 };
        var band = pen.GetFillPath(frame)!;
        var (tint, rim) = k switch
        {
            GlassesKind.Round => (Rgb(0.78, 0.9, 1, 0.22), Rgb(0.27, 0.2, 0.16)),
            GlassesKind.Shades => (Rgb(0.07, 0.07, 0.09, 0.9), Rgb(0.08, 0.08, 0.1)),
            _ => (Rgb(1, 0.42, 0.62, 0.55), Rgb(0.86, 0.16, 0.42)),
        };
        var sticker = PropArt.Sticker([band], px, c =>
        {
            foreach (var l in lenses)
            {
                Fill(c, l, tint);
                // 镜片左上一道反光
                c.Save(); c.ClipPath(l, antialias: true);
                var b = l.Bounds;
                using (var glint = StickerArt.Path(pb =>
                {
                    pb.MoveTo(b.Left + b.Width * 0.22f, b.Top + b.Height * 0.55f);
                    pb.QuadTo(b.Left + b.Width * 0.24f, b.Top + b.Height * 0.8f, b.Left + b.Width * 0.48f, b.Top + b.Height * 0.84f);
                }))
                    Stroke(c, glint, Rgb(1, 1, 1, k == GlassesKind.Shades ? 0.45 : 0.75), Math.Max(0.8, 0.07 * d));
                c.Restore();
            }
            Stroke(c, frame, rim, fw);
        }, outline: 1.3f);
        foreach (var l in lenses) l.Dispose();
        return sticker;
    }

    /// 爱心（中心在 (x, y)，宽 s）
    static SKPath Heart(double x, double y, double s)
    {
        double h = s * 0.9;
        return StickerArt.Path(b =>
        {
            b.MoveTo(P(x, y - h * 0.48));
            b.CubicTo(P(x - s * 0.12, y - h * 0.3), P(x - s * 0.5, y - h * 0.12), P(x - s * 0.5, y + h * 0.12));
            b.CubicTo(P(x - s * 0.5, y + h * 0.5), P(x - s * 0.08, y + h * 0.52), P(x, y + h * 0.3));
            b.CubicTo(P(x + s * 0.08, y + h * 0.52), P(x + s * 0.5, y + h * 0.5), P(x + s * 0.5, y + h * 0.12));
            b.CubicTo(P(x + s * 0.5, y - h * 0.12), P(x + s * 0.12, y - h * 0.3), P(x, y - h * 0.48));
            b.Close();
        });
    }

    // MARK: 脖子上的（w = 宽度，原点在下巴尖）

    public static PropSticker Neck(NeckKind k, double w, float px) => k switch
    {
        NeckKind.Scarf => Scarf(w, px),
        NeckKind.Bowtie => Bowtie(w, px),
        _ => Bell(w, px),
    };

    /// 围巾：绕脖子一圈，右边垂下一截，末端有流苏，两道米色条纹
    static PropSticker Scarf(double w, float px)
    {
        var wrap = StickerArt.Path(b =>
        {
            b.MoveTo(P(-0.5 * w, 0.02 * w));
            b.QuadTo(P(0, -0.06 * w), P(0.5 * w, 0.02 * w));
            b.LineTo(P(0.47 * w, -0.16 * w));
            b.QuadTo(P(0, -0.26 * w), P(-0.47 * w, -0.16 * w));
            b.Close();
        });
        using var tail = RoundRect(0.1 * w, -0.62 * w, 0.22 * w, 0.5 * w, 0.04 * w);
        // 垂下来的那截绕 (0.21w, -0.14w) 转 0.14
        var tilt = SKMatrix.CreateTranslation((float)(0.21 * w), (float)(-0.14 * w))
            .PreConcat(SKMatrix.CreateRotation(0.14f))
            .PreConcat(SKMatrix.CreateTranslation((float)(-0.21 * w), (float)(0.14 * w)));
        var tailT = StickerArt.Path(b => b.AddPath(tail, tilt));
        var main = (0.8, 0.25, 0.27); var cream = (0.98, 0.92, 0.82);
        float lw = LineW(w);
        return PropArt.Sticker([wrap, tailT], px, c =>
        {
            Fill(c, tailT, Rgb(main));
            c.Save(); c.ClipPath(tailT, antialias: true);
            c.Concat(tilt);
            StickerArt.FillRect(c, SKRect.Create(0, (float)(-0.5 * w), (float)w, (float)(0.05 * w)), Rgb(cream));
            StickerArt.FillRect(c, SKRect.Create(0, (float)(-0.4 * w), (float)w, (float)(0.05 * w)), Rgb(cream));
            // 流苏
            using (var fringe = StickerArt.Path(b =>
            {
                for (double x = 0.12 * w; x < 0.32 * w; x += 0.04 * w) { b.MoveTo(P(x, -0.62 * w)); b.LineTo(P(x, -0.56 * w)); }
            }))
                Stroke(c, fringe, Line(main), lw * 0.8);
            c.Restore();
            Stroke(c, tailT, Line(main), lw);
            Fill(c, wrap, Rgb(main));
            c.Save(); c.ClipPath(wrap, antialias: true);
            using (var stripes = StickerArt.Path(b =>
            {
                foreach (double dx in new[] { -0.25, 0.25 }) { b.MoveTo(P(dx * w, 0.05 * w)); b.LineTo(P(dx * w + 0.03 * w, -0.25 * w)); }
            }))
                Stroke(c, stripes, Rgb(cream), 0.045 * w);
            c.Restore();
            Stroke(c, wrap, Line(main), lw);
        });
    }

    /// 领结
    static PropSticker Bowtie(double w, float px)
    {
        double cy = -0.08 * w;
        var wings = StickerArt.Path(b =>
        {
            foreach (double s in new[] { -1.0, 1.0 })
            {
                b.MoveTo(P(s * 0.03 * w, cy));
                b.LineTo(P(s * 0.25 * w, cy + 0.1 * w));
                b.QuadTo(P(s * 0.29 * w, cy), P(s * 0.25 * w, cy - 0.1 * w));
                b.Close();
            }
        });
        var knot = RoundRect(-0.05 * w, cy - 0.05 * w, 0.1 * w, 0.1 * w, 0.03 * w);
        var main = (0.84, 0.18, 0.25);
        float lw = LineW(w);
        return PropArt.Sticker([wings, knot], px, c =>
        {
            Fill(c, wings, Rgb(main));
            // 褶子
            using (var folds = StickerArt.Path(b =>
            {
                foreach (double s in new[] { -1.0, 1.0 })
                {
                    b.MoveTo(P(s * 0.08 * w, cy + 0.02 * w)); b.LineTo(P(s * 0.17 * w, cy + 0.05 * w));
                    b.MoveTo(P(s * 0.08 * w, cy - 0.02 * w)); b.LineTo(P(s * 0.17 * w, cy - 0.05 * w));
                }
            }))
                Stroke(c, folds, Line(main, 0.6), lw * 0.8);
            Stroke(c, wings, Line(main), lw);
            Fill(c, knot, Rgb(0.72, 0.13, 0.2)); Stroke(c, knot, Line(main), lw);
        });
    }

    /// 铃铛项圈：一条红色项圈，中间挂一颗金铃铛
    static PropSticker Bell(double w, float px)
    {
        var collar = StickerArt.Path(b =>
        {
            b.MoveTo(P(-0.44 * w, 0.01 * w));
            b.QuadTo(P(0, -0.09 * w), P(0.44 * w, 0.01 * w));
            b.LineTo(P(0.43 * w, -0.07 * w));
            b.QuadTo(P(0, -0.17 * w), P(-0.43 * w, -0.07 * w));
            b.Close();
        });
        double r = 0.075 * w;
        var ball = Circle(0, -0.19 * w, r);
        var main = (0.87, 0.22, 0.28); var gold = (0.99, 0.8, 0.3);
        float lw = LineW(w);
        return PropArt.Sticker([collar, ball], px, c =>
        {
            Fill(c, collar, Rgb(main)); Stroke(c, collar, Line(main), lw);
            Fill(c, ball, Rgb(gold));
            StickerArt.Lines(c, Line(gold), lw, ((float)(-r * 0.85), (float)(-0.2 * w), (float)(r * 0.85), (float)(-0.2 * w)));
            using (var slot = Circle(0, -0.19 * w - r * 0.5, r * 0.18)) Fill(c, slot, Line(gold));
            Stroke(c, ball, Line(gold), lw);
            using (var shine = Circle(-r * 0.35, -0.19 * w + r * 0.4, r * 0.18)) Fill(c, shine, Rgb(1, 1, 1, 0.8));
        });
    }
}

/// 在一张照片（头图或全身照）上找帽子、眼镜、脖子上的该挂在哪（Mac AccessoryFit；像素，左上原点，y 向下）
public readonly record struct AccessoryFit(AccessoryFit.Spot Hat, AccessoryFit.Spot? Glasses, AccessoryFit.Spot Neck)
{
    /// angle：图像坐标里的角度（y 向下：正数 = 顺时针）
    public readonly record struct Spot(double X, double Y, double Width, double Angle);

    /// neckScale：脖子上的东西比脸宽窄多少（大头 Q 版身子细，取小一点）
    public static AccessoryFit Fit(SKImage img, FaceAnchors? a, HatKind? kind, double neckScale)
    {
        int w = img.Width, h = img.Height;
        using var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        img.ReadPixels(bmp.Info, bmp.GetPixels(), bmp.RowBytes, 0, 0);
        var px = bmp.GetPixelSpan().ToArray();
        int bpr = bmp.RowBytes;
        bool Solid(int x, int y) => px[y * bpr + x * 4 + 3] > 128;   // y = 0 是最上面一行

        // 脸的中线：有眼睛用两眼中间，没有用最上面那段的重心
        int cx = a is { } an ? (int)an.EyeCenter.X : w / 2;
        if (a == null)
        {
            long sum = 0; int n = 0;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++) if (Solid(x, y)) { sum += x; n++; }
                if (n > w * 4) break;
            }
            if (n > 0) cx = (int)(sum / n);
        }
        cx = Math.Clamp(cx, 0, w - 1);
        int half = Math.Max(2, (int)(a is { } a1 ? a1.EyeDistance * 0.6 : w * 0.12));
        int b0 = Math.Max(0, cx - half), b1 = Math.Min(w - 1, cx + half);
        bool RowHas(int y) { for (int x = b0; x <= b1; x++) if (Solid(x, y)) return true; return false; }
        int top = 0; while (top < h && !RowHas(top)) top++;
        if (top == h) top = 0;
        int bottom = h - 1; while (bottom >= 0 && !RowHas(bottom)) bottom--;
        if (bottom < 0) bottom = h - 1;
        int eyeY = a is { } a2 ? (int)a2.EyeCenter.Y : top + (int)((bottom - top) * 0.42);

        // 帽檐在头顶到眼睛之间的哪儿：毛线帽盖得多，派对帽、皇冠只放在头顶
        double k = kind switch
        {
            HatKind.Beanie => 0.5,
            HatKind.Cap => 0.4,
            HatKind.Party => 0.2,
            HatKind.Crown => 0.24,
            _ => 0.3,
        };
        int brimY = Math.Min(h - 1, top + (int)(Math.Max(0, eyeY - top) * k));
        // 那一行里包含中线的那段不透明的宽度（含白边）
        int l = cx, r = cx;
        if (!Solid(cx, brimY))
        {
            int best = -1;
            for (int x = 0; x < w; x++) if (Solid(x, brimY) && (best < 0 || Math.Abs(x - cx) < Math.Abs(best - cx))) best = x;
            if (best >= 0) { l = best; r = best; }
        }
        while (l > 0 && Solid(l - 1, brimY)) l--;
        while (r < w - 1 && Solid(r + 1, brimY)) r++;
        double roll = a?.Roll ?? 0;
        var hat = new Spot((l + r) / 2.0, brimY, r - l + 1, roll);

        Spot? glasses = a is { } g ? new Spot(g.EyeCenter.X, g.EyeCenter.Y, g.EyeDistance, g.Roll) : null;

        var neck = a is { } f
            ? new Spot(f.Chin.X, f.Chin.Y + f.FaceWidth * 0.02, f.FaceWidth * neckScale, roll)
            : new Spot(cx, bottom, w * 0.6 * neckScale, 0);
        return new AccessoryFit(hat, glasses, neck);
    }
}

/// 一张照片（头图 / 全身照）上的装扮（Mac AccessoryLayers）：跟着照片一起动、一起转。
/// 照片换了、装扮换了、表情图（带五官位置）到了、缩放变了，都重新摆、重新画
public sealed class Dressing(double neckScale) : IDisposable
{
    (SKImage Image, FaceAnchors? Anchors, HatKind? Hat, GlassesKind? Glasses, NeckKind? Neck, double Scale, double Unit)? key;
    AccessoryFit fit;
    PropSticker? hat, glasses, neck;
    readonly SKPaint paint = new() { IsAntialias = true };
    readonly SKPaint shadowPaint = new() { IsAntialias = true, Color = SKColors.Black.WithAlpha((byte)Math.Round(StickerArt.ShadowOpacity * 0.8 * 255)) };
    static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.None);

    /// 真的戴上了的（自测用；没找到眼睛就戴不了眼镜）
    public Outfit Shown { get; private set; } = new();

    /// photo：照片左下角在画布上的位置（点、y 向上 → 画布像素，含照片的转动）；scale = 一个照片像素几个点
    public void Draw(SKCanvas c, SKMatrix photo, SKImage image, double scale, FaceAnchors? anchors, Outfit outfit, double unit)
    {
        if (outfit.IsEmpty) { Free(); Shown = new(); return; }
        var k = (image, anchors, outfit.Hat, outfit.Glasses, outfit.Neck, scale, unit);
        if (key != k)
        {
            Free();
            key = k;
            fit = AccessoryFit.Fit(image, anchors, outfit.Hat, neckScale);
            float px = (float)Math.Max(3, unit * 2);
            hat = outfit.Hat is { } hk ? AccessoryArt.Hat(hk, fit.Hat.Width * scale, px) : null;
            glasses = outfit.Glasses is { } gk && fit.Glasses is { } gs ? AccessoryArt.Glasses(gk, gs.Width * scale, px) : null;
            neck = outfit.Neck is { } nk ? AccessoryArt.Neck(nk, fit.Neck.Width * scale, px) : null;
            Shown = new Outfit(hat != null ? outfit.Hat : null, glasses != null ? outfit.Glasses : null, neck != null ? outfit.Neck : null);
        }
        double H = image.Height;
        c.Save();
        // 从后往前：脖子上的、眼镜、帽子
        Put(c, photo, neck, fit.Neck, H, scale, unit, 0);
        if (fit.Glasses is { } g) Put(c, photo, glasses, g, H, scale, unit, 0);
        Put(c, photo, hat, fit.Hat, H, scale, unit, outfit.Hat == HatKind.Party ? -0.18 : 0);
        c.Restore();
    }

    void Put(SKCanvas c, SKMatrix photo, PropSticker? s, AccessoryFit.Spot spot, double H, double scale, double unit, double extra)
    {
        if (s == null) return;
        var m = photo.PreConcat(SKMatrix.CreateTranslation((float)(spot.X * scale), (float)((H - spot.Y) * scale)))
                     .PreConcat(SKMatrix.CreateRotation((float)(-spot.Angle + extra)));
        Blit(c, SKMatrix.CreateTranslation(0, (float)(StickerArt.ShadowDown * unit)).PreConcat(m), s.Shadow, s.ShadowRect, shadowPaint);
        Blit(c, m, s.Image, s.Rect, paint);
    }

    static void Blit(SKCanvas c, SKMatrix m, SKImage img, SKRect r, SKPaint p)
    {
        c.SetMatrix(m.PreConcat(SKMatrix.CreateScale(1, -1)));
        c.DrawImage(img, new SKRect(r.Left, -r.Bottom, r.Right, -r.Top), Sampling, p);
    }

    void Free()
    {
        hat?.Dispose(); glasses?.Dispose(); neck?.Dispose();
        hat = glasses = neck = null;
        key = null;
    }

    public void Dispose()
    {
        Free();
        paint.Dispose(); shadowPaint.Dispose();
    }
}
