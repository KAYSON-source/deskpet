using SkiaSharp;
using Tufty.Core;

namespace Tufty.Studio;

/// 照片头的表情（和 Mac 版 FaceRig 一行一行对应）：在抠好的头图上找眼睛、眉毛、嘴、下巴，把照片本身变形成眨眼、张嘴的样子。
///
/// - 闭眼：眼睛上方的眼皮（眼睛和眉毛之间那块皮肤）往下拉，盖住眼睛，盖到哪儿画一道睫毛线
/// - 张嘴：上嘴唇不动，下嘴唇往下挪（下巴不动，中间压扁一点），空出来的地方画嘴里（深色、舌头、张大时露上牙）
///
/// 全在本机算，只用头图本身。找不到脸、或者脸太小，就没有表情
public static class FaceRig
{
    /// 头图上的关键点（像素，左上原点，y 向下）
    public sealed record Landmarks(SKPoint[][] Eyes, SKPoint[][] Brows, SKPoint[] OuterLips, SKPoint[] InnerLips, SKPoint[] Contour);

    /// 9 张表情图（下标 = 眼睛 × 3 + 嘴；第 0 张就是原来的头图）和五官位置
    public sealed record Frames(Pixels[] Images, FaceAnchors? Anchors)
    {
        public Pixels Image(FaceEyes e, FaceMouth m) => Images[(int)e * 3 + (int)m];
    }

    /// 眼睛：睁 / 半闭 / 闭，嘴：闭 / 微张 / 张大
    static readonly float[] EyeClosure = [0, 0.55f, 1];
    static readonly float[] MouthOpening = [0, 0.42f, 1];

    /// 在头图上找五官再做表情（找不到 → null）
    public static Frames? For(Pixels head, FaceMesh mesh) => Detect(head, mesh) is { } lm ? Make(head, lm) : null;

    // MARK: 找关键点

    public static Landmarks? Detect(Pixels head, FaceMesh mesh)
    {
        // 贴纸是透明底：先铺在白底上（和白色描边一个颜色），认得更稳
        var flat = ImageKit.Render(head.W, head.H, c =>
        {
            c.Clear(SKColors.White);
            using var img = head.ToImage();
            c.DrawImage(img, 0, 0, SKSamplingOptions.Default);
        });
        if (mesh.Find(flat) is not { } f) return null;
        return FromMesh(f);
    }

    /// MediaPipe 的 478 个点 → 和 Mac（Vision）一样的几组：两只眼睛、两条眉毛、外唇、内唇、下巴那一圈
    public static Landmarks FromMesh(FaceFound f) =>
        new([f.Pick(FaceFound.RightEye), f.Pick(FaceFound.LeftEye)], [f.Pick(FaceFound.RightBrow), f.Pick(FaceFound.LeftBrow)],
            f.Pick(FaceFound.OuterLips), f.Pick(FaceFound.InnerLips), PhotoCutter.Jaw(f));

    // MARK: 几何

    /// 一个五官的局部坐标：s 沿着两个角的连线，t 垂直于它、往上为正
    internal readonly struct Frame
    {
        public readonly float Cx, Cy, Ux, Uy, Half;
        public float Nx => Uy;          // 往上（图像 y 向下）
        public float Ny => -Ux;

        public Frame(SKPoint a, SKPoint b)
        {
            var (l, r) = a.X <= b.X ? (a, b) : (b, a);
            Cx = (l.X + r.X) / 2; Cy = (l.Y + r.Y) / 2;
            float dx = r.X - l.X, dy = r.Y - l.Y;
            float len = Math.Max(1e-3f, MathF.Sqrt(dx * dx + dy * dy));
            Ux = dx / len; Uy = dy / len; Half = len / 2;
        }

        public (float s, float t) Local(float x, float y)
        {
            float dx = x - Cx, dy = y - Cy;
            return (dx * Ux + dy * Uy, dx * Nx + dy * Ny);
        }

        public (float x, float y) World(float s, float t) => (Cx + s * Ux + t * Nx, Cy + s * Uy + t * Ny);
        public float T(SKPoint p) => Local(p.X, p.Y).t;
        public float S(SKPoint p) => Local(p.X, p.Y).s;

        /// 一块 s∈[s0,s1]、t∈[t0,t1] 的区域在图上的外接框（像素，已截到图里）
        public (int x0, int x1, int y0, int y1) Bounds(float s0, float s1, float t0, float t1, int w, int h)
        {
            var cs = new[] { World(s0, t0), World(s0, t1), World(s1, t0), World(s1, t1) };
            int x0 = Math.Max(0, (int)MathF.Floor(cs.Min(c => c.x)) - 1), x1 = Math.Min(w - 1, (int)MathF.Ceiling(cs.Max(c => c.x)) + 1);
            int y0 = Math.Max(0, (int)MathF.Floor(cs.Min(c => c.y)) - 1), y1 = Math.Min(h - 1, (int)MathF.Ceiling(cs.Max(c => c.y)) + 1);
            return (x0, x1, y0, y1);
        }
    }

    /// 眼睛：上眼皮高 Up、下眼皮深 Down（正数），上面可以往下拉的眼皮皮肤有 Skin 那么高
    internal sealed record Eye(Frame F, float Up, float Down, float Skin, float Reach, (float r, float g, float b) Lash, float LashWidth);

    /// 嘴：上下唇的缝在中间离两嘴角连线 Seam 高；下巴尖在 Chin（负数）；最多张开 Open
    internal sealed record Mouth(Frame F, float Reach, float Seam, float Chin, float Open, float Lift);

    internal static Eye? EyeGeometry(SKPoint[] pts, SKPoint[]? brows, Pixels px)
    {
        if (pts.Length < 4) return null;
        var f = new Frame(pts.MinBy(p => p.X), pts.MaxBy(p => p.X));
        if (f.Half < 3) return null;
        var ts = pts.Select(f.T).ToArray();
        // 眼睛轮廓常常比真的眼皮小一圈：上下各放宽一点，免得闭眼后上面还露一条眼白
        float up = Math.Max(1.5f, ts.Max() * 1.2f + 0.8f), down = Math.Max(1, -ts.Min() * 1.15f + 0.6f);
        float skin = (up + down) * 1.1f;
        if (brows is { Length: > 0 })
        {
            float low = brows.Select(f.T).Min();
            if (low > up + 1) skin = Math.Max((up + down) * 0.7f, (low - up) * 0.8f);
        }
        // 睫毛颜色：眼睛范围里最暗的那些像素，再压暗一点
        var lum = new List<(float l, float r, float g, float b)>();
        var (x0, x1, y0, y1) = f.Bounds(-f.Half, f.Half, -down, up, px.W, px.H);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                int i = (y * px.W + x) * 4;
                float a = px.Data[i + 3] / 255f;
                if (a <= 0.9f) continue;
                float r = px.Data[i] / 255f / a, g = px.Data[i + 1] / 255f / a, b = px.Data[i + 2] / 255f / a;
                lum.Add((0.3f * r + 0.59f * g + 0.11f * b, r, g, b));
            }
        // Mac 用的是稳定性不保证的 sort；亮度一样的像素谁先谁后不影响平均值
        lum.Sort((p, q) => p.l.CompareTo(q.l));
        var dark = lum.Take(Math.Max(1, lum.Count / 7)).ToList();
        var lash = (0.12f, 0.09f, 0.08f);
        if (dark.Count > 0)
        {
            float n = dark.Count;
            lash = (dark.Sum(d => d.r) / n * 0.6f, dark.Sum(d => d.g) / n * 0.6f, dark.Sum(d => d.b) / n * 0.6f);
        }
        return new Eye(f, up, down, skin, f.Half * 1.15f, lash, Math.Max(0.9f, (up + down) * 0.1f));
    }

    internal static Mouth? MouthGeometry(SKPoint[] outer, SKPoint[] inner, SKPoint[] contour)
    {
        if (outer.Length < 4) return null;
        var f = new Frame(outer.MinBy(p => p.X), outer.MaxBy(p => p.X));
        if (f.Half < 4) return null;
        // 上下唇的缝：内唇轮廓中间那段的平均高度
        var mid = inner.Where(p => Math.Abs(f.S(p)) < f.Half * 0.5f).ToArray();
        float seam = mid.Length == 0 ? 0 : mid.Average(f.T);
        float lipBottom = outer.Min(f.T);
        // 下巴尖：脸轮廓里嘴正下方最低的点；没有就按下唇往下估
        var below = contour.Where(p => Math.Abs(f.S(p)) < f.Half * 0.5f).Select(f.T).ToArray();
        float chin = below.Length > 0 ? below.Min() : lipBottom - (seam - lipBottom) * 1.6f;
        chin = Math.Min(chin, lipBottom - 2);
        float open = Math.Min(f.Half * 0.5f, (seam - chin) * 0.5f);
        if (open < 1.5f) return null;
        float lipTop = outer.Max(f.T);
        return new Mouth(f, f.Half * 1.04f, seam, chin, open, Math.Max(3, (lipTop - seam) * 1.9f));
    }

    // MARK: 变形

    public static Frames? Make(Pixels head, Landmarks lm)
    {
        SKPoint[]? BrowFor(SKPoint[] eye)
        {
            if (eye.Length == 0) return null;
            float ex = eye.Average(p => p.X);
            return lm.Brows.Length == 0 ? null : lm.Brows.MinBy(b => Math.Abs(b.Average(p => p.X) - ex));
        }
        var eyes = lm.Eyes.Select(e => EyeGeometry(e, BrowFor(e), head)).OfType<Eye>().ToList();
        if (eyes.Count != 2 || MouthGeometry(lm.OuterLips, lm.InnerLips, lm.Contour) is not { } mouth) return null;
        var images = new List<Pixels>();
        foreach (float k in EyeClosure)
        {
            var withEyes = head with { Data = (byte[])head.Data.Clone() };
            if (k > 0) foreach (var e in eyes) CloseEye(e, k, head, withEyes);
            foreach (float m in MouthOpening)
            {
                if (k == 0 && m == 0) { images.Add(head); continue; }
                var o = withEyes with { Data = (byte[])withEyes.Data.Clone() };
                if (m > 0) OpenMouth(mouth, m, withEyes, o);
                images.Add(o);
            }
        }
        return new Frames([.. images], Anchors(lm, mouth));
    }

    static float Smooth(float x) { float k = Math.Clamp(x, 0, 1); return k * k * (3 - 2 * k); }
    static (float, float, float) Mix((float, float, float) a, (float, float, float) b, float k) =>
        (a.Item1 + (b.Item1 - a.Item1) * k, a.Item2 + (b.Item2 - a.Item2) * k, a.Item3 + (b.Item3 - a.Item3) * k);

    /// 五官位置：两眼中心、下巴尖、脸宽（给眼镜、帽子、围巾定位）
    internal static FaceAnchors? Anchors(Landmarks lm, Mouth mouth)
    {
        var centers = lm.Eyes.Where(e => e.Length > 0)
            .Select(e => new PointD(e.Average(p => (double)p.X), e.Average(p => (double)p.Y))).OrderBy(p => p.X).ToArray();
        if (centers.Length != 2) return null;
        double d = Math.Sqrt((centers[1].X - centers[0].X) * (centers[1].X - centers[0].X) + (centers[1].Y - centers[0].Y) * (centers[1].Y - centers[0].Y));
        PointD chin;
        if (lm.Contour.Length > 0) { var low = lm.Contour.MaxBy(p => p.Y); chin = new PointD(low.X, low.Y); }
        else { var p = mouth.F.World(0, mouth.Chin); chin = new PointD(p.x, p.y); }
        var xs = lm.Contour.Select(p => (double)p.X).ToArray();
        double width = xs.Length >= 2 ? Math.Max(xs.Max() - xs.Min(), d * 1.6) : d * 2.3;
        return new FaceAnchors(centers[0], centers[1], chin, width);
    }

    /// 双线性取样（预乘 RGBA），出界取边上的
    static (float, float, float, float) Sample(Pixels p, float x, float y)
    {
        float fx = Math.Clamp(x - 0.5f, 0, p.W - 1), fy = Math.Clamp(y - 0.5f, 0, p.H - 1);
        int x0 = (int)fx, y0 = (int)fy, x1 = Math.Min(x0 + 1, p.W - 1), y1 = Math.Min(y0 + 1, p.H - 1);
        float ax = fx - x0, ay = fy - y0;
        float r = 0, g = 0, b = 0, a = 0;
        void Add(int xx, int yy, float w)
        {
            int i = (yy * p.W + xx) * 4;
            r += p.Data[i] * w; g += p.Data[i + 1] * w; b += p.Data[i + 2] * w; a += p.Data[i + 3] * w;
        }
        Add(x0, y0, (1 - ax) * (1 - ay)); Add(x1, y0, ax * (1 - ay)); Add(x0, y1, (1 - ax) * ay); Add(x1, y1, ax * ay);
        return (r, g, b, a);
    }

    /// 写回一个像素，透明度保持原图这个位置的（变形只动脸里面，外轮廓一点不变）
    static void Put(Pixels p, int x, int y, (float r, float g, float b, float a) c0)
    {
        int i = (y * p.W + x) * 4;
        float a = p.Data[i + 3];
        float k = c0.a > 0 ? a / c0.a : 0;
        p.Data[i] = (byte)Math.Clamp(MathF.Round(c0.r * k, MidpointRounding.AwayFromZero), 0, 255);
        p.Data[i + 1] = (byte)Math.Clamp(MathF.Round(c0.g * k, MidpointRounding.AwayFromZero), 0, 255);
        p.Data[i + 2] = (byte)Math.Clamp(MathF.Round(c0.b * k, MidpointRounding.AwayFromZero), 0, 255);
    }

    /// 把不透明的颜色 col（0…1）按 cover 盖到预乘像素 c 上
    static (float, float, float, float) Over((float r, float g, float b, float a) c, (float r, float g, float b) col, float cover)
    {
        float k = Math.Clamp(cover, 0, 1);
        return (c.r * (1 - k) + col.r * 255 * k, c.g * (1 - k) + col.g * 255 * k, c.b * (1 - k) + col.b * 255 * k, c.a * (1 - k) + 255 * k);
    }

    /// 闭眼 k（0 睁开，1 闭上）：眼皮的下沿从上眼皮移到 lid = up − k(up + down)，
    /// 眼皮上面那块皮肤 [up, up+skin] 拉长铺满 [lid, up+skin]，下沿画睫毛线
    static void CloseEye(Eye e, float k, Pixels src, Pixels dst)
    {
        var f = e.F;
        var (x0, x1, y0, y1) = f.Bounds(-e.Reach, e.Reach, -e.Down - 3, e.Up + e.Skin + 1, src.W, src.H);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var (s, t) = f.Local(x + 0.5f, y + 0.5f);
                if (Math.Abs(s) >= e.Reach) continue;
                float q = 1 - (s / e.Reach) * (s / e.Reach);           // 眼睛中间 1，两角 0（眼睛是橄榄形）
                float up = e.Up * q, down = e.Down * q;
                float top = up + e.Skin;
                float lid = up - k * (up + down);
                if (t < lid - 2 || t > top) continue;
                (float, float, float, float) c;
                if (t >= lid)
                {
                    float ts = up + (t - lid) * (top - up) / Math.Max(top - lid, 1e-3f);
                    var (sx, sy) = f.World(s, ts);
                    c = Sample(src, sx, sy);
                }
                else c = Sample(src, x + 0.5f, y + 0.5f);
                // 睫毛线：中间粗、眼角细；只在闭到一半以上时画
                if (k >= 0.5f)
                {
                    float w = e.LashWidth * (0.35f + 0.65f * MathF.Sqrt(q)) * (0.6f + 0.4f * k);
                    float d = Math.Abs(t - lid);
                    c = Over(c, e.Lash, (w + 0.7f - d) / 1.2f * 0.82f);
                }
                Put(dst, x, y, c);
            }
    }

    /// 张嘴 k（0 闭，1 张到最大）：嘴缝往上下分开（下巴往下多、上唇往上少），
    /// 上唇到鼻子下面、下唇到下巴尖这两段各自压扁一点（外轮廓不动），空出来的地方画嘴里
    static void OpenMouth(Mouth m, float k, Pixels src, Pixels dst)
    {
        var f = m.F;
        var (x0, x1, y0, y1) = f.Bounds(-m.Reach, m.Reach, m.Chin - 1, Math.Max(m.Seam, 0) + m.Lift + 1, src.W, src.H);
        bool big = k > 0.7f;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var (s, t) = f.Local(x + 0.5f, y + 0.5f);
                if (Math.Abs(s) >= m.Reach) continue;
                float q = 1 - (s / m.Reach) * (s / m.Reach);
                float seam = m.Seam * q;                                // 嘴角处缝贴着两角连线
                float ceil = seam + m.Lift;
                float o = m.Open * k * MathF.Pow(q, 0.85f);
                float top = seam + o * 0.28f, bottom = seam - o * 0.72f;
                if (t > ceil || t < m.Chin) continue;
                float ts;
                if (t >= top) ts = seam + (t - top) * (ceil - seam) / Math.Max(ceil - top, 1e-3f);
                else if (t <= bottom) ts = m.Chin + (t - m.Chin) * (seam - m.Chin) / Math.Max(bottom - m.Chin, 1e-3f);
                else ts = seam;
                var (sx, sy) = f.World(s, ts);
                var c = Sample(src, sx, sy);
                // 嘴里：深色腔（上唇底下更暗），中间靠下是舌头，张大时上面露一排牙；边上 1 像素多软过渡
                if (o > 0.3f && t <= top + 1 && t >= bottom - 1)
                {
                    float v = (top - t) / Math.Max(o, 1e-3f);             // 0 上唇 → 1 下唇
                    float side = Math.Abs(s) / m.Reach;
                    var col = Mix((0.15f, 0.04f, 0.045f), (0.3f, 0.09f, 0.1f), Smooth(v / 0.6f) * (1 - side));
                    float tongue = Smooth((v - 0.5f) / 0.4f) * Math.Max(0, 1 - side / 0.7f);
                    col = Mix(col, (0.6f, 0.27f, 0.28f), tongue * 0.85f);
                    if (big)
                    {
                        float teethH = 0.3f - 0.15f * side * side;     // 中间的牙露得多，两边少
                        if (v < teethH && side < 0.6f)
                        {
                            float shade = 0.72f + 0.22f * (1 - Smooth((side - 0.25f) / 0.35f));
                            float edge = Smooth((teethH - v) * o / 1.4f) * Smooth((0.6f - side) / 0.08f);
                            col = Mix(col, (0.9f * shade, 0.87f * shade, 0.8f * shade), edge);
                        }
                    }
                    float cover = Math.Min(1, Math.Min((top + 1 - t) / 1.5f, (t - (bottom - 1)) / 1.5f));
                    c = Over(c, col, cover);
                }
                Put(dst, x, y, c);
            }
    }
}
