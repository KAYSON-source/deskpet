namespace Tufty.Studio;

/// 一张浮点图：W × H，第 0 行是顶部
public sealed class Plane
{
    public readonly int W, H;
    public readonly float[] V;
    public Plane(int w, int h, float[] v) { W = w; H = h; V = v; }
    public Plane(int w, int h, float fill = 0) : this(w, h, new float[w * h]) { if (fill != 0) Array.Fill(V, fill); }
    public float this[int x, int y] => V[y * W + x];
    public Plane Map(Func<float, float> f) { var o = new float[V.Length]; for (int i = 0; i < o.Length; i++) o[i] = f(V[i]); return new Plane(W, H, o); }
}

/// 透明度蒙版的精修（和 Mac 版 MatteRefine 一行一行对应）：粗蒙版（模型给的，边缘糊、头发一坨）→ 贴着照片里真实边缘的细蒙版，
/// 再把头发缝里透出来的背景色去掉。全是普通的数值计算，照片不离开这台电脑
public static class MatteRefine
{
    // MARK: 盒式模糊（O(N)，和半径无关）

    /// 每个像素换成以它为中心 (2r+1)² 方框里的平均值（边上按实际落在图里的像素数平均）
    public static Plane BoxMean(Plane p, int r)
    {
        int w = p.W, h = p.H;
        var src = p.V;
        var tmp = new float[w * h];
        var o = new float[w * h];
        var row = new double[w + 1];
        for (int y = 0; y < h; y++)
        {
            int off = y * w;
            for (int x = 0; x < w; x++) row[x + 1] = row[x] + src[off + x];
            for (int x = 0; x < w; x++)
            {
                int a = Math.Max(0, x - r), b = Math.Min(w - 1, x + r);
                tmp[off + x] = (float)((row[b + 1] - row[a]) / (b - a + 1));
            }
        }
        var col = new double[h + 1];
        for (int x = 0; x < w; x++)
        {
            for (int y = 0; y < h; y++) col[y + 1] = col[y] + tmp[y * w + x];
            for (int y = 0; y < h; y++)
            {
                int a = Math.Max(0, y - r), b = Math.Min(h - 1, y + r);
                o[y * w + x] = (float)((col[b + 1] - col[a]) / (b - a + 1));
            }
        }
        return new Plane(w, h, o);
    }

    static Plane Zip(Plane a, Plane b, Func<float, float, float> f)
    {
        var o = new float[a.V.Length];
        for (int i = 0; i < o.Length; i++) o[i] = f(a.V[i], b.V[i]);
        return new Plane(a.W, a.H, o);
    }

    static Plane Mul(Plane a, Plane b)
    {
        var o = new float[a.V.Length];
        for (int i = 0; i < o.Length; i++) o[i] = a.V[i] * b.V[i];
        return new Plane(a.W, a.H, o);
    }

    // MARK: 彩色引导滤波（He et al. 2010）

    /// 以照片（r, g, b 三张 0…1 的图）为向导，把粗蒙版 p 修成跟着照片边缘走的蒙版。
    /// radius：窗口半径（像素），eps：越小越贴边（也越容易把背景纹理带进来）
    public static Plane GuidedFilter(Plane R, Plane G, Plane B, Plane p, int radius, float eps)
    {
        int n = p.V.Length;
        Plane M(Plane x) => BoxMean(x, radius);
        var mR = M(R); var mG = M(G); var mB = M(B); var mP = M(p);
        var rr = M(Mul(R, R)); var rg = M(Mul(R, G)); var rb = M(Mul(R, B));
        var gg = M(Mul(G, G)); var gb = M(Mul(G, B)); var bb = M(Mul(B, B));
        var rp = M(Mul(R, p)); var gp = M(Mul(G, p)); var bp = M(Mul(B, p));

        var aR = new Plane(p.W, p.H); var aG = new Plane(p.W, p.H); var aB = new Plane(p.W, p.H); var bP = new Plane(p.W, p.H);
        for (int i = 0; i < n; i++)
        {
            float mr = mR.V[i], mg = mG.V[i], mb = mB.V[i], mp = mP.V[i];
            // 协方差矩阵 Σ + eps·I（对称 3×3）
            float s00 = rr.V[i] - mr * mr + eps, s01 = rg.V[i] - mr * mg, s02 = rb.V[i] - mr * mb;
            float s11 = gg.V[i] - mg * mg + eps, s12 = gb.V[i] - mg * mb, s22 = bb.V[i] - mb * mb + eps;
            float cr = rp.V[i] - mr * mp, cg = gp.V[i] - mg * mp, cb = bp.V[i] - mb * mp;
            // 3×3 求逆（伴随矩阵 / 行列式）
            float i00 = s11 * s22 - s12 * s12, i01 = s02 * s12 - s01 * s22, i02 = s01 * s12 - s02 * s11;
            float i11 = s00 * s22 - s02 * s02, i12 = s01 * s02 - s00 * s12, i22 = s00 * s11 - s01 * s01;
            float det = s00 * i00 + s01 * i01 + s02 * i02;
            float inv = det != 0 ? 1 / det : 0;
            float ar = (i00 * cr + i01 * cg + i02 * cb) * inv;
            float ag = (i01 * cr + i11 * cg + i12 * cb) * inv;
            float ab = (i02 * cr + i12 * cg + i22 * cb) * inv;
            aR.V[i] = ar; aG.V[i] = ag; aB.V[i] = ab;
            bP.V[i] = mp - ar * mr - ag * mg - ab * mb;
        }
        var maR = M(aR); var maG = M(aG); var maB = M(aB); var mbP = M(bP);
        var q = new Plane(p.W, p.H);
        for (int i = 0; i < n; i++)
            q.V[i] = Math.Clamp(maR.V[i] * R.V[i] + maG.V[i] * G.V[i] + maB.V[i] * B.V[i] + mbP.V[i], 0, 1);
        return q;
    }

    // MARK: 按颜色算边缘带里的透明度

    /// 粗蒙版二值化后，边界两侧 band 像素宽的一条带是「不确定区」；带外直接用粗蒙版。
    /// 带里每个像素：在附近（band×spread 的范围）分别求「确定是人」和「确定是背景」像素的平均颜色 F、B，
    /// 再看这个像素的颜色落在 B→F 这条线上的哪儿：α = (I−B)·(F−B) / |F−B|²。
    /// F 和 B 颜色太接近（分不清）的地方，退回粗蒙版
    /// - spread：求 F、B 平均色的范围是 band 的几倍（越小越「本地」，背景有阴影 / 渐变时不容易错）
    /// - lo, hi：最后把 α 从 [lo, hi] 拉到 [0, 1]：低于 lo 的淡影归零，高于 hi 的算全实
    /// - hardFallback：颜色分不清的地方退回「二值化后轻轻模糊」的蒙版，而不是原来糊糊的粗蒙版
    /// - softReach（Windows 加的，Mac 没有；0 = 不用）：离边界 softReach 以内、粗蒙版自己也拿不准（在 softLo…softHi 之间）的像素
    ///   也算不确定区。稀疏的头发常常比 band 宽，模型给 0.5–0.9，二值化后全当成人，头发缝里的背景色就留下了
    public static Plane ColorMatte(Plane R, Plane G, Plane B, Plane coarse, int band,
                                   int spread = 3, float lo = 0, float hi = 1, bool hardFallback = false, bool connected = false,
                                   int softReach = 0, float softLo = 0.05f, float softHi = 0.95f, bool softFallbackCoarse = false)
    {
        int w = coarse.W, h = coarse.H, n = coarse.V.Length;
        var hard = coarse.Map(v => v >= 0.5f ? 1 : 0);
        // 离边界的距离：用盒式平均判断「附近 band 以内有没有另一边的像素」
        var near = BoxMean(hard, band);
        var nearSoft = softReach > 0 ? BoxMean(hard, softReach) : null;
        var fgK = new Plane(w, h); var bgK = new Plane(w, h);
        var unknown = new bool[n];
        var soft = nearSoft != null && softFallbackCoarse ? new bool[n] : null;
        for (int i = 0; i < n; i++)
        {
            float m = near.V[i];
            if (soft != null && nearSoft!.V[i] > 0.001f && nearSoft.V[i] < 0.999f && coarse.V[i] > softLo && coarse.V[i] < softHi) soft[i] = true;
            if (nearSoft != null && nearSoft.V[i] > 0.001f && nearSoft.V[i] < 0.999f && coarse.V[i] > softLo && coarse.V[i] < softHi)
                unknown[i] = true;
            else if (m > 0.999f) fgK.V[i] = 1; else if (m < 0.001f) bgK.V[i] = 1; else unknown[i] = true;
        }
        int rad = band * spread;
        var wF = BoxMean(fgK, rad); var wB = BoxMean(bgK, rad);
        Plane Avg(Plane c, Plane k, Plane wk) => Zip(BoxMean(Mul(c, k), rad), wk, (s, q) => q > 1e-4f ? s / q : -1);
        var fR = Avg(R, fgK, wF); var fG = Avg(G, fgK, wF); var fB = Avg(B, fgK, wF);
        var bR = Avg(R, bgK, wB); var bG = Avg(G, bgK, wB); var bB = Avg(B, bgK, wB);
        var fallback = hardFallback ? BoxMean(hard, 1) : coarse;
        var o = new Plane(w, h, (float[])(hardFallback ? hard : coarse).V.Clone());
        for (int i = 0; i < n; i++)
        {
            if (!unknown[i]) continue;
            o.V[i] = soft != null && soft[i] ? coarse.V[i] : fallback.V[i];   // 模型拿不准、颜色也分不清：信模型自己的半透明
            if (fR.V[i] < 0 || bR.V[i] < 0) continue;                 // 附近没有确定的人 / 背景
            float dr = fR.V[i] - bR.V[i], dg = fG.V[i] - bG.V[i], db = fB.V[i] - bB.V[i];
            float d2 = dr * dr + dg * dg + db * db;
            float proj = ((R.V[i] - bR.V[i]) * dr + (G.V[i] - bG.V[i]) * dg + (B.V[i] - bB.V[i]) * db) / Math.Max(d2, 1e-6f);
            float a = Math.Clamp(proj, 0, 1);
            float conf = d2 / (d2 + 0.02f);                           // 前景背景颜色差得越多越信颜色
            o.V[i] = conf * a + (1 - conf) * (soft != null && soft[i] ? coarse.V[i] : fallback.V[i]);
        }
        if (lo > 0 || hi < 1)
            for (int i = 0; i < n; i++) if (unknown[i]) o.V[i] = Math.Clamp((o.V[i] - lo) / (hi - lo), 0, 1);
        if (connected) KeepConnected(o, fgK);
        return o;
    }

    /// 只留下和「确定是人」的区域连着的那些半透明像素：和人隔着一道全透明缝的一条条
    /// （背景里的阴影、门框、原图自带的白边）去掉。8 邻接，α > 0.02 算连着
    internal static void KeepConnected(Plane a, Plane seeds)
    {
        int w = a.W, h = a.H, n = a.V.Length;
        var seen = new bool[n];
        var stack = new Stack<int>(4096);
        for (int i = 0; i < n; i++) if (seeds.V[i] > 0 && a.V[i] > 0.02f) { seen[i] = true; stack.Push(i); }
        while (stack.Count > 0)
        {
            int i = stack.Pop();
            int x = i % w, y = i / w;
            for (int dy = -1; dy <= 1; dy++)
            {
                int yy = y + dy;
                if (yy < 0 || yy >= h) continue;
                for (int dx = -1; dx <= 1; dx++)
                {
                    int xx = x + dx;
                    if (xx < 0 || xx >= w) continue;
                    int j = yy * w + xx;
                    if (!seen[j] && a.V[j] > 0.02f) { seen[j] = true; stack.Push(j); }
                }
            }
        }
        for (int i = 0; i < n; i++) if (!seen[i]) a.V[i] = 0;
    }

    // MARK: 去掉头发缝里的背景色（Forte & Pitié 2021，「模糊融合」前景色估计）

    /// 已知照片 I 和透明度 α，估计前景（人）本来的颜色 F：半透明的头发边上，照片颜色 = α·F + (1-α)·背景，
    /// 直接拿照片颜色当 F 就会带着一圈背景色。做两遍（大半径一遍、小半径一遍）
    public static (Plane R, Plane G, Plane B) EstimateForeground(Plane R, Plane G, Plane B, Plane alpha)
    {
        var F = (R, G, B);
        var Bk = (R, G, B);
        foreach (int radius in new[] { 45, 3 }) (F, Bk) = BlurFusion((R, G, B), F, Bk, alpha, radius);
        return F;
    }

    static ((Plane, Plane, Plane), (Plane, Plane, Plane)) BlurFusion((Plane, Plane, Plane) I, (Plane, Plane, Plane) F, (Plane, Plane, Plane) B,
                                                                       Plane a, int radius)
    {
        int n = a.V.Length;
        var inv = a.Map(v => 1 - v);
        var blurA = BoxMean(a, radius); var blurInv = BoxMean(inv, radius);
        (Plane, Plane) One(Plane i, Plane f, Plane b)
        {
            var bf = BoxMean(Mul(f, a), radius); var bb = BoxMean(Mul(b, inv), radius);
            var fo = new Plane(a.W, a.H); var bo = new Plane(a.W, a.H);
            for (int k = 0; k < n; k++)
            {
                float fBlur = bf.V[k] / (blurA.V[k] + 1e-5f);
                float bBlur = bb.V[k] / (blurInv.V[k] + 1e-5f);
                float al = a.V[k];
                float resid = i.V[k] - al * fBlur - (1 - al) * bBlur;
                fo.V[k] = Math.Clamp(fBlur + al * resid, 0, 1);
                bo.V[k] = Math.Clamp(bBlur + (1 - al) * resid, 0, 1);
            }
            return (fo, bo);
        }
        var (f0, b0) = One(I.Item1, F.Item1, B.Item1);
        var (f1, b1) = One(I.Item2, F.Item2, B.Item2);
        var (f2, b2) = One(I.Item3, F.Item3, B.Item3);
        return ((f0, f1, f2), (b0, b1, b2));
    }

    // MARK: 和位图互转（RGBA8 预乘，和 Mac 一样按 R、G、B、A 的顺序）

    /// RGBA8（预乘）像素 → r, g, b（0…1；unpremultiply 时反预乘）和 α
    public static (Plane R, Plane G, Plane B, Plane A) Planes(int w, int h, byte[] rgba, bool unpremultiply = false)
    {
        int n = w * h;
        float[] r = new float[n], g = new float[n], b = new float[n], a = new float[n];
        for (int i = 0; i < n; i++)
        {
            float al = rgba[i * 4 + 3] / 255f;
            float k = unpremultiply && al > 0 ? 1 / al : 1;
            r[i] = Math.Min(1, rgba[i * 4] / 255f * k);
            g[i] = Math.Min(1, rgba[i * 4 + 1] / 255f * k);
            b[i] = Math.Min(1, rgba[i * 4 + 2] / 255f * k);
            a[i] = al;
        }
        return (new Plane(w, h, r), new Plane(w, h, g), new Plane(w, h, b), new Plane(w, h, a));
    }

    /// 前景色 + 透明度 → RGBA8 预乘像素
    public static byte[] Compose(Plane r, Plane g, Plane b, Plane a)
    {
        int n = a.V.Length;
        var o = new byte[n * 4];
        for (int i = 0; i < n; i++)
        {
            float al = a.V[i];
            o[i * 4] = (byte)MathF.Round(r.V[i] * al * 255, MidpointRounding.AwayFromZero);
            o[i * 4 + 1] = (byte)MathF.Round(g.V[i] * al * 255, MidpointRounding.AwayFromZero);
            o[i * 4 + 2] = (byte)MathF.Round(b.V[i] * al * 255, MidpointRounding.AwayFromZero);
            o[i * 4 + 3] = (byte)MathF.Round(al * 255, MidpointRounding.AwayFromZero);
        }
        return o;
    }
}
