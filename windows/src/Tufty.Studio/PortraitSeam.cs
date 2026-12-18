using SkiaSharp;

namespace Tufty.Studio;

/// MODNet 只给前景概率。两张高置信、左右并排的近景脸共用一块前景时，
/// 沿两人之间连续的背景、发际或衣缘分开。没有足够证据时交给手修。
internal static class PortraitSeam
{
    internal static void Separate(Pixels pixels, Plane mask, FaceFound main, SKRect other, float score)
    {
        var face = main.Box;
        int width = pixels.W, height = pixels.H;
        float size = face.Width;
        int sign = other.MidX > face.MidX ? 1 : -1;
        float gap = Math.Abs(other.MidX - face.MidX);
        if (main.Score < .8f || score < .8f || size < 32 || size < height * .22f ||
            other.Width < size * .6f || gap < size * .78f || gap > size * 1.7f ||
            Math.Abs(other.MidY - face.MidY) > size * .75f ||
            face.MidY < 0 || face.MidY >= height || other.MidY < 0 || other.MidY >= height ||
            Math.Min(face.MidX, other.MidX) < 0 || Math.Max(face.MidX, other.MidX) >= width ||
            mask[(int)face.MidX, (int)face.MidY] < .8f || mask[(int)other.MidX, (int)other.MidY] < .8f)
            return;

        // 横轴从主脸向另一张脸。每一行保留主脸网格的外缘，禁止路径穿过五官。
        int X(int i) => (int)face.MidX + sign * i;
        int start = (int)(.16f * size), stop = (int)(gap - .2f * other.Width);
        int radius = Math.Max(1, (int)(size / 80));
        if (stop <= start || Math.Min(X(start), X(stop - 1)) < radius ||
            Math.Max(X(start), X(stop - 1)) >= width - radius) return;
        var edge = new int[height];
        foreach (int id in FaceFound.Oval)
        {
            var p = main.Mesh[id];
            int pad = (int)(.04f * size);
            for (int y = Math.Max(0, (int)p.Y - pad); y <= Math.Min(height - 1, (int)p.Y + pad); y++)
                edge[y] = Math.Max(edge[y], (int)((p.X - face.MidX) * sign));
        }

        var cost = new double[stop];
        var next = new double[stop];
        var parent = new int[height, stop];
        for (int y = 0; y < height; y++)
        {
            double below = Math.Clamp((y - face.Bottom) / (.4 * size), 0, 1);
            double center = gap * (.5 - below * .18);
            for (int i = start; i < stop; i++)
            {
                int x = X(i);
                int a = (y * width + x - radius) * 4, b = a + 8 * radius;
                int delta = 0;
                for (int c = 0; c < 3; c++) delta += Math.Abs(pixels.Data[a + c] - pixels.Data[b + c]);
                double gradient = Math.Min(1, delta / 150.0);
                double local = mask[x, y] * (1 - .85 * gradient) + 2 * Math.Abs(i - center) / gap;
                if (i < edge[y]) local += 20;
                // 脸颊旁常贴着另一人的头发。沿网格外侧找边，避免走到对方的发际线。
                if (edge[y] > 0 && y >= face.Top)
                    local += Math.Max(0, i - edge[y] - .015 * size) * 9 / size;
                double best = double.PositiveInfinity;
                for (int j = Math.Max(start, i - 2); j <= Math.Min(stop - 1, i + 2); j++)
                {
                    double candidate = cost[j] + .10 * Math.Abs(i - j);
                    if (candidate >= best) continue;
                    best = candidate;
                    parent[y, i] = j;
                }
                next[i] = best + local;
            }
            (cost, next) = (next, cost);
        }

        int at = start;
        for (int i = start + 1; i < stop; i++) if (cost[i] < cost[at]) at = i;
        var seam = new int[height];
        int evidence = 0;
        for (int y = height - 1; y >= 0; y--)
        {
            if (at < edge[y]) return;
            int x = seam[y] = X(at);
            if (mask[x, y] < .3f || Math.Abs(pixels.Data[(y * width + x - radius) * 4] -
                pixels.Data[(y * width + x + radius) * 4]) > 20) evidence++;
            at = parent[y, at];
        }
        if (evidence < height * .35) return;
        for (int y = 0; y < height; y++)
            for (int x = seam[y]; x >= 0 && x < width; x += sign)
                mask.V[y * width + x] = 0;
    }
}
