using SkiaSharp;
using Tufty.Core;
using Tufty.Stage;

namespace Tufty.Proto;

/// 内置团子（C 版）对照图和检查：十二种表情、六套造型 × 十四组动作、四种缩放，
/// 每格量一下画出来的范围有没有出窗口（Mac dangoMotionFitsWindow），姿势切换有没有跳变（Mac DangoMotion）
static class DangoSheet
{
    public static readonly PetStyle[] Styles = [PetStyle.Hoodie, PetStyle.Suit, PetStyle.Uniform, PetStyle.Cat, PetStyle.Mochi, PetStyle.Paper];

    /// 十四组动作（用户验收单的顺序）：名字 + 那一刻的状态
    public static (string Name, RigState S)[] Actions() =>
    [
        ("呼吸", new RigState { Mode = PetMode.Idle, T = 0.42, ModeTime = 5, Squash = 1, Facing = 1 }),
        ("散步", new RigState { Mode = PetMode.Walking, T = 0.8, ModeTime = 1, WalkPhase = 1.32, Squash = 1, Facing = 1 }),
        ("坐下", new RigState { Mode = PetMode.Sitting, T = 0.42, ModeTime = 1, Squash = 1, Facing = 1 }),
        ("打盹", new RigState { Mode = PetMode.Sleeping, T = 0.42, ModeTime = 1, Squash = 1, Facing = 1 }),
        ("挥手", new RigState { Mode = PetMode.Happy, T = 0.3, ModeTime = 0.3, Squash = 1, Facing = 1 }),
        ("开心跳", new RigState { Mode = PetMode.Happy, T = 0.92, ModeTime = 0.92, Squash = 1, Facing = 1 }),
        ("进食", new RigState { Mode = PetMode.Eating, T = 0.42, ModeTime = 0.13, Squash = 1, Facing = 1 }),
        ("伸懒腰", new RigState { Mode = PetMode.Stretching, T = 0.9, ModeTime = 0.9, Squash = 1, Facing = 1 }),
        ("趴下", new RigState { Mode = PetMode.Lying, T = 0.42, ModeTime = 1, Squash = 1, Facing = 1 }),
        ("打滚", new RigState { Mode = PetMode.Rolling, T = 0.42, ModeTime = 1, WalkPhase = 4, Squash = 1, Facing = 1 }),
        ("被拎起", new RigState { Mode = PetMode.Dragging, T = 0.2, ModeTime = 0.2, Squash = 1, Swing = 0.6, Facing = 1 }),
        ("落地回弹", new RigState { Mode = PetMode.Idle, T = 0.42, ModeTime = 0.05, Squash = 0.8, Facing = 1 }),
        ("探头", new RigState { Mode = PetMode.Docked, T = 0.42, ModeTime = 1, Squash = 1, Facing = -1, Reveal = 1 }),
        ("说话", new RigState { Mode = PetMode.Idle, T = 0.42, ModeTime = 5, Squash = 1, Facing = 1, Talking = true }),
    ];

    static readonly string[] StyleNames = ["卫衣", "西装", "校服", "橘猫", "糯米团子", "纸片人"];

    public static int Render(string dir)
    {
        Directory.CreateDirectory(dir);
        bool ok = true;
        // ① 十二种表情（和 Mac faces.png 同样的排法）
        using (var faces = DangoHeads.FaceSheet())
        using (var s = SKSurface.Create(new SKImageInfo(faces.Width, faces.Height)))
        {
            s.Canvas.Clear(new SKColor(0xFF, 0xF8, 0xEE));
            s.Canvas.DrawImage(faces, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
            Save(s, Path.Combine(dir, "faces.png"));
        }
        // ② 六套造型 × 十四组动作，四种缩放
        var actions = Actions();
        using var font = new SKFont(SKTypeface.FromFamilyName("Microsoft YaHei"), 15);
        using var text = new SKPaint { Color = new SKColor(0x53, 0x6B, 0x82), IsAntialias = true };
        foreach (double unit in new[] { 1.0, 1.25, 1.5, 2.0 })
        {
            int cw = (int)Math.Ceiling(150 * unit), ch = (int)Math.Ceiling(190 * unit), top = 26, left = 80;
            using var s = SKSurface.Create(new SKImageInfo(left + cw * actions.Length, top + ch * Styles.Length));
            var c = s.Canvas;
            c.Clear(new SKColor(0xFF, 0xFD, 0xF8));
            for (int col = 0; col < actions.Length; col++)
                c.DrawText(actions[col].Name, left + cw * col + cw / 2f, 18, SKTextAlign.Center, font, text);
            for (int row = 0; row < Styles.Length; row++)
            {
                c.DrawText(StyleNames[row], 8, top + ch * row + ch / 2f, SKTextAlign.Left, font, text);
                using var look = new DangoLook(Styles[row]);
                for (int col = 0; col < actions.Length; col++)
                {
                    c.Save();
                    c.Translate(left + cw * col, top + ch * row);
                    look.Draw(c, new SKPoint(cw / 2f, ch - (float)(16 * unit)), unit, actions[col].S);
                    c.Restore();
                }
            }
            Save(s, Path.Combine(dir, $"actions-{unit * 100:0}.png"));
        }
        // ③ 每套造型、每组动作若干帧：画出来的范围要在桌宠窗口里（320 × 330，脚底离下边 44），而且和点得到的地方重叠
        int frames = 0, bad = 0;
        foreach (var style in Styles)
        {
            using var look = new DangoLook(style);
            var modes = new[] { PetMode.Idle, PetMode.Walking, PetMode.Happy, PetMode.Eating, PetMode.Sitting, PetMode.Sleeping, PetMode.Stretching,
                                PetMode.Happy, PetMode.Dragging, PetMode.Falling, PetMode.Lying, PetMode.Rolling, PetMode.Docked, PetMode.Idle };
            for (int index = 0; index < modes.Length; index++)
            {
                var mode = modes[index];
                for (int frame = 0; frame < (mode == PetMode.Rolling ? 36 : 3); frame++)
                {
                    double age = frame * 0.1 + (index == 2 ? 0.2 : 0.77);
                    double phase = mode == PetMode.Rolling ? frame : age * 4;
                    var st = new RigState
                    {
                        Mode = mode, T = age, ModeTime = age, Facing = frame == 0 ? -1 : 1, WalkPhase = phase,
                        Squash = mode == PetMode.Falling ? 1.23 : 1, Swing = 0.9, Reveal = 1,
                        Perched = mode == PetMode.Sitting && frame == 1, Talking = index == 13,
                    };
                    var (box, visible) = Ink(look, st);
                    frames++;
                    if (box.IsEmpty || box.Left < 1 || box.Top < 1 || box.Right > PetActor.WinW - 1 || box.Bottom > PetActor.WinH - 1 || !visible)
                    {
                        bad++;
                        Console.WriteLine($"✗ {style.RawValue} {mode} 第 {frame} 帧：画到了 {box}（窗口 320×330）{(visible ? "" : "，和点得到的地方不重叠")}");
                    }
                }
            }
        }
        ok &= bad == 0;
        Console.WriteLine($"{(bad == 0 ? "✓" : "✗")} 六套造型 × 十四组动作共 {frames} 帧都在桌宠窗口里，和点得到的地方重叠");
        // ④ 姿势衔接：换状态后从已经显示的姿势接着过渡，不跳（Mac dangoWakesAndStandsWithoutSnapping 那几个时间点）
        ok &= Transitions(dir);
        Console.WriteLine($"出图在：{dir}");
        return ok ? 0 : 1;
    }

    /// 画在 320×330 的窗口画布里（和桌面上一样），量出有颜色的范围（窗口像素、y 朝下）；visible = 和头 ∪ 身子的点击区域重叠
    static (SKRect Box, bool Visible) Ink(DangoLook look, in RigState st)
    {
        int w = (int)PetActor.WinW, h = (int)PetActor.WinH;
        using var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(SKColors.Transparent);
            look.Draw(c, new SKPoint(w / 2f, h - (float)PetActor.FeetY), 1, st);
        }
        var px = bmp.GetPixelSpan();
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (px[(y * w + x) * 4 + 3] > 8) { minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); }
        if (maxX < 0) return (SKRect.Empty, false);
        var box = new SKRect(minX, minY, maxX + 1, maxY + 1);
        Box hr = look.HeadRect, hb = look.HitRect;
        // 点得到的地方（脚底坐标、y 朝上）→ 窗口像素
        var area = new SKRect((float)(w / 2.0 + Math.Min(hr.MinX, hb.MinX)), (float)(h - PetActor.FeetY - Math.Max(hr.MaxY, hb.MaxY)),
                              (float)(w / 2.0 + Math.Max(hr.MaxX, hb.MaxX)), (float)(h - PetActor.FeetY - Math.Min(hr.MinY, hb.MinY)));
        return (box, area.IntersectsWith(box));
    }

    /// 起身、坐下、趴下、醒来：每 1/30 秒一帧，头的位置每帧最多挪几个点。打断时（坐到一半去走）也不跳
    static bool Transitions(string dir)
    {
        bool ok = true;
        var plan = new (PetMode Mode, double Seconds)[]
        {
            (PetMode.Idle, 0.5), (PetMode.Sitting, 0.6), (PetMode.Idle, 0.5), (PetMode.Lying, 0.8), (PetMode.Idle, 0.5),
            (PetMode.Sleeping, 0.6), (PetMode.Idle, 0.5), (PetMode.Sitting, 0.12), (PetMode.Walking, 0.5),
        };
        using var font = new SKFont(SKTypeface.FromFamilyName("Microsoft YaHei"), 13);
        using var text = new SKPaint { Color = new SKColor(0x53, 0x6B, 0x82), IsAntialias = true };
        foreach (var style in Styles)
        {
            using var look = new DangoLook(style);
            double t = 0, worst = 0, moving = 0;
            SKPoint? last = null;
            var strip = new List<(string, RigState)>();
            foreach (var (mode, seconds) in plan)
            {
                int n = (int)Math.Round(seconds * 30);
                for (int k = 0; k < n; k++)
                {
                    double age = k / 30.0;
                    t += 1 / 30.0;
                    var st = new RigState { Mode = mode, T = t, ModeTime = age, WalkPhase = mode == PetMode.Walking ? age * 9 : 0, Squash = 1, Facing = 1 };
                    using (var scratch = SKSurface.Create(new SKImageInfo(4, 4))) look.Draw(scratch.Canvas, new SKPoint(2, 2), 1, st);
                    var hr = look.HeadRect;
                    var p = new SKPoint((float)((hr.MinX + hr.MaxX) / 2), (float)((hr.MinY + hr.MaxY) / 2));
                    // 刚换状态的那一帧：缓动从已经显示的姿势起步，头几乎不动；直接跳到新姿势的话这里会一下子挪很多
                    if (last is { } q)
                    {
                        double d = SKPoint.Distance(p, q);
                        if (age == 0) worst = Math.Max(worst, d); else moving = Math.Max(moving, d);
                    }
                    last = p;
                    if (k % 3 == 0 && strip.Count < 60) strip.Add(($"{mode} {age:0.0}", st));
                }
            }
            bool good = worst < 2;
            ok &= good;
            Console.WriteLine($"{(good ? "✓" : "✗")} {style.RawValue} 姿势切换：换状态那一帧头挪 {worst:0.00} 点（过渡当中每帧最多 {moving:0.0} 点）");
            // 胶片条：每 0.1 秒一格
            using var fresh = new DangoLook(style);
            int cw = 110, ch = 160;
            using var s = SKSurface.Create(new SKImageInfo(cw * strip.Count, ch + 20));
            s.Canvas.Clear(new SKColor(0xFF, 0xFD, 0xF8));
            for (int i = 0; i < strip.Count; i++)
            {
                s.Canvas.Save();
                s.Canvas.Translate(cw * i, 0);
                fresh.Draw(s.Canvas, new SKPoint(cw / 2f, ch - 8), 0.7, strip[i].Item2);
                s.Canvas.Restore();
                s.Canvas.DrawText(strip[i].Item1, cw * i + cw / 2f, ch + 14, SKTextAlign.Center, font, text);
            }
            Save(s, Path.Combine(dir, $"motion-{style.RawValue}.png"));
        }
        return ok;
    }

    /// 每帧画一只要多久（走路，换造型的都量）：和旧的默认团子、照片卫衣比
    public static int Bench()
    {
        foreach (double unit in new[] { 1.0, 1.5 })
        {
            int w = (int)Math.Ceiling(PetActor.WinW * unit), h = (int)Math.Ceiling(PetActor.WinH * unit);
            using var s = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            var feet = new SKPoint(w / 2f, h - (float)(PetActor.FeetY * unit));
            void Time(string name, IPetLook look)
            {
                var st = new RigState { Mode = PetMode.Walking, Squash = 1, Facing = 1, ModeTime = 5 };
                for (int i = 0; i < 60; i++) { s.Canvas.Clear(SKColors.Transparent); look.Draw(s.Canvas, feet, unit, st); }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                const int n = 1500;
                for (int i = 0; i < n; i++)
                {
                    st.WalkPhase = i * 0.06; st.T = i / 60.0; st.ModeTime = 5 + i / 60.0;
                    s.Canvas.Clear(SKColors.Transparent);
                    look.Draw(s.Canvas, feet, unit, st);
                    s.Flush();
                }
                Console.WriteLine($"缩放 {unit * 100:0}%  {name}：每帧 {sw.Elapsed.TotalMilliseconds / n:0.000} ms");
            }
            using (var old = new MochiPainter()) Time("旧默认团子（一张身体图 + 头）", old);
            using (var chibi = PetLooks.Make(PetStyle.Hoodie, PetLooks.DefaultHead(), PetDefaults.Shirt, PetDefaults.Skin)) Time("照片卫衣（对照）", chibi);
            foreach (var style in Styles)
                using (var d = new DangoLook(style)) Time($"C 版团子 {style.RawValue}", d);
        }
        return 0;
    }

    static void Save(SKSurface s, string path)
    {
        using var img = s.Snapshot();
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        using var f = File.Create(path);
        data.SaveTo(f);
    }
}
