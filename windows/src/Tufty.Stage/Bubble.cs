using System.Globalization;
using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage;

/// 对话气泡：照着 Mac 版 Sources/PetRender/Bubble.swift 翻的（白底深灰字，下面一个小尖角，13 号字，一行最宽 176 点）。
/// 5 套界面风格的气泡在 W2.5 做；这里先是 Mac 没设风格时的样子（BubbleStyle.plain）。
///
/// 坐标：窗口里的「点」，原点在窗口左下角、y 朝上（和 Mac 一样）。到时间由 Tick 隐藏，出现、消失都淡入淡出
public sealed class Bubble : IDisposable
{
    public const float FontSize = 13, MaxTextWidth = 176, Tail = 7, Radius = 12, HalfTail = 7;
    static readonly SKColor Fill = new(0xFF, 0xFF, 0xFF, (byte)(0.97 * 255));
    static readonly SKColor Edge = new(0xFF, 0xFF, 0xFF, (byte)(0.55 * 255));
    static readonly SKColor Ink = new(0x26, 0x26, 0x26);

    /// 现在显示的这句（自测用）
    public string Text { get; private set; } = "";
    /// 气泡框（点，窗口坐标，含尖角）
    public SKRect Frame { get; private set; }
    double tailX, hideAt = -1, shownAt;
    List<Line> lines = [];
    float opacity, target;

    readonly record struct Run(string Text, SKTypeface Face);
    readonly record struct Line(List<Run> Runs, float Width);

    public bool Showing => target > 0;
    /// 看得见（淡出到一半也算）
    public bool Visible => opacity > 0.01f;
    /// 正在淡入 / 淡出
    public bool Animating => Math.Abs(opacity - target) > 0.001f;

    public void Show(string s, double anchorX, double bottomY, double now, double until,
                     double visMin = 0, double visMax = 320, double maxY = 330)
    {
        Text = s;
        lines = Layout(s);
        float tw = MathF.Ceiling(lines.Count == 0 ? 0 : lines.Max(l => l.Width)) + 4;
        float th = MathF.Ceiling(lines.Count * LineHeight) + 2;
        float w = tw + 22, h = th + 14;
        double x = Math.Max(visMin + 2, Math.Min(visMax - w - 2, anchorX - w / 2));
        double y = Math.Min(bottomY + 4, maxY - h - Tail - 2);
        Frame = SKRect.Create((float)x, (float)y, w, h + Tail);
        tailX = anchorX - x;
        hideAt = until;
        shownAt = now;
        target = 1;
    }

    public void Hide() => target = 0;

    /// 每帧：到时间就开始淡出。dt 用来算淡入淡出（0.2 秒）
    public void Tick(double t, double dt)
    {
        if (target > 0 && t > hideAt) target = 0;
        float step = (float)(dt / 0.2);
        opacity = target > opacity ? Math.Min(target, opacity + step) : Math.Max(target, opacity - step);
    }

    // MARK: 排字

    static SKTypeface? latin, han, hangul;
    static readonly SKFontManager Fonts = SKFontManager.Default;
    static SKTypeface Face(string family, SKTypeface? fallback = null) =>
        SKTypeface.FromFamilyName(family, SKFontStyleWeight.Medium, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright) ?? fallback ?? SKTypeface.Default;

    /// 这个字用哪个字体：中文雅黑、韩文 Malgun Gothic、西文 Segoe UI；这几个都没有的字（emoji 之类）让系统找
    internal static SKTypeface FaceFor(int cp)
    {
        latin ??= Face("Segoe UI");
        han ??= Face("Microsoft YaHei UI", latin);
        hangul ??= Face("Malgun Gothic", latin);
        SKTypeface pick = IsHangul(cp) ? hangul : cp < 0x2E80 ? latin : han;
        if (Has(pick, cp)) return pick;
        if (Has(han, cp)) return han;
        return Fonts.MatchCharacter(cp) ?? pick;
    }

    static bool Has(SKTypeface face, int cp) { using var f = new SKFont(face); return f.ContainsGlyph(cp); }

    static bool IsHangul(int cp) => cp is >= 0xAC00 and <= 0xD7AF or >= 0x1100 and <= 0x11FF or >= 0x3130 and <= 0x318F;
    /// 中日文的字：每个字后面都能换行（Mac 的换行也是这样）
    static bool IsCJK(int cp) => cp is >= 0x2E80 and <= 0x9FFF or >= 0xF900 and <= 0xFAFF or >= 0xFF00 and <= 0xFFEF or >= 0x20000 and <= 0x3FFFF;
    /// 不能放在行首的标点（，。！？、）」…… 之类）
    static bool NoLineStart(string g) => g.Length > 0 && "，。！？、；：）」』】》〉”’…~!?.,;:)]}%".Contains(g[0]);

    static float LineHeight => FontSize * 1.32f;

    static float Measure(string s, SKTypeface face)
    {
        using var font = new SKFont(face, FontSize) { Subpixel = true };
        return font.MeasureText(s);
    }

    /// 按 176 点宽折行：中文、标点按字，英文、韩文按词（太长的词再按字拆）
    static List<Line> Layout(string s)
    {
        var output = new List<Line>();
        foreach (var para in s.Replace("\r\n", "\n").Split('\n'))
        {
            // 拆成「不能再拆的一块」：一个中文字，或者一个词（连着后面的空格）
            var pieces = new List<string>();
            var g = SwiftText.Graphemes(para);
            var word = "";
            foreach (var c in g)
            {
                int cp = char.ConvertToUtf32(c, 0);
                if (IsCJK(cp) && !NoLineStart(c))
                {
                    if (word.Length > 0) pieces.Add(word);
                    word = c;
                    pieces.Add(word); word = "";
                }
                else if (NoLineStart(c) && word.Length == 0 && pieces.Count > 0)
                {
                    pieces[^1] += c;                        // 标点粘在前一块后面
                }
                else
                {
                    word += c;
                    if (c == " ") { pieces.Add(word); word = ""; }
                }
            }
            if (word.Length > 0) pieces.Add(word);

            var line = new List<string>();
            float width = 0;
            foreach (var piece in pieces)
            {
                float pw = Width(piece);
                if (width > 0 && width + pw - TrailingSpace(piece) > MaxTextWidth)
                {
                    output.Add(MakeLine(line));
                    line = []; width = 0;
                }
                if (pw - TrailingSpace(piece) > MaxTextWidth)
                {
                    // 一个词比一行还长：按字拆
                    foreach (var ch in SwiftText.Graphemes(piece))
                    {
                        float cw = Width(ch);
                        if (width > 0 && width + cw > MaxTextWidth) { output.Add(MakeLine(line)); line = []; width = 0; }
                        line.Add(ch); width += cw;
                    }
                    continue;
                }
                line.Add(piece); width += pw;
            }
            output.Add(MakeLine(line));
        }
        return output;
    }

    static float TrailingSpace(string piece) => piece.EndsWith(' ') ? Width(" ") : 0;

    static float Width(string s) => Runs(s).Sum(r => Measure(r.Text, r.Face));

    /// 一段字按字体分成几段（换字体的地方断开）
    static List<Run> Runs(string s)
    {
        var runs = new List<Run>();
        var e = StringInfo.GetTextElementEnumerator(s);
        while (e.MoveNext())
        {
            string g = (string)e.Current;
            var face = FaceFor(char.ConvertToUtf32(g, 0));
            if (runs.Count > 0 && runs[^1].Face == face) runs[^1] = runs[^1] with { Text = runs[^1].Text + g };
            else runs.Add(new Run(g, face));
        }
        return runs;
    }

    static Line MakeLine(List<string> pieces)
    {
        string text = string.Concat(pieces).TrimEnd(' ');
        var runs = Runs(text);
        return new Line(runs, runs.Sum(r => Measure(r.Text, r.Face)));
    }

    // MARK: 画

    /// 画在窗口的画布上。canvas 已经换成「点、原点在窗口左下角、y 朝上」
    public void Draw(SKCanvas c)
    {
        if (opacity <= 0.01f || lines.Count == 0) return;
        var f = Frame;
        float w = f.Width, h = f.Height - Tail;
        using var path = Outline(w, h, Tail, Radius, (float)tailX);
        byte a = (byte)(opacity * 255);
        c.Save();
        c.Translate(f.Left, f.Top);
        // 淡淡的投影（Mac：黑色 18%，半径 4，往下 1）
        using (var shadow = new SKPaint { IsAntialias = true, Color = new SKColor(0, 0, 0, (byte)(0.18 * 255 * opacity)),
                                          ImageFilter = SKImageFilter.CreateBlur(2, 2) })
        {
            c.Save(); c.Translate(0, -1); c.DrawPath(path, shadow); c.Restore();
        }
        using (var fill = new SKPaint { IsAntialias = true, Color = Fill.WithAlpha((byte)(Fill.Alpha * opacity)) })
            c.DrawPath(path, fill);
        using (var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1, StrokeJoin = SKStrokeJoin.Round,
                                        Color = Edge.WithAlpha((byte)(Edge.Alpha * opacity)) })
            c.DrawPath(path, edge);
        // 字：居中，每行从上往下
        c.Scale(1, -1);                                   // 字要 y 朝下画
        using var ink = new SKPaint { IsAntialias = true, Color = Ink.WithAlpha(a) };
        float top = -(Tail + h - 7 - 1);
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            float x = 11 + 2 + (w - 22 - 4 - line.Width) / 2;
            float baseline = top + (i + 1) * LineHeight - LineHeight * 0.26f;
            foreach (var r in line.Runs)
            {
                using var font = new SKFont(r.Face, FontSize) { Subpixel = true, Edging = SKFontEdging.Antialias };
                c.DrawText(r.Text, x, baseline, SKTextAlign.Left, font, ink);
                x += font.MeasureText(r.Text);
            }
        }
        c.Restore();
    }

    /// 气泡外框：圆角矩形 + 下面的小尖角，一笔画完（描边时尖角和矩形之间不会多出一条线）
    public static SKPath Outline(float w, float h, float tail, float radius, float tailX)
    {
        float r = Math.Min(radius, Math.Min(h / 2, w / 2));
        // 尖角不能压到圆角上；气泡太窄放不下时就放正中间
        float lo = r + HalfTail + 1, hi = w - r - HalfTail - 1;
        float tx = lo <= hi ? Math.Clamp(tailX, lo, hi) : w / 2;
        float top = tail + h;
        using var p = new SKPathBuilder();
        p.MoveTo(tx + HalfTail, tail);
        p.ArcTo(new SKPoint(w, tail), new SKPoint(w, top), r);
        p.ArcTo(new SKPoint(w, top), new SKPoint(0, top), r);
        p.ArcTo(new SKPoint(0, top), new SKPoint(0, tail), r);
        p.ArcTo(new SKPoint(0, tail), new SKPoint(w, tail), r);
        p.LineTo(tx - HalfTail, tail);
        p.LineTo(tx, 0.5f);
        p.Close();
        return p.Detach();
    }

    public void Dispose() { }
}
