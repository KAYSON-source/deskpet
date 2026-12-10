using Tufty.Stage.Interop;

namespace Tufty.Stage;

// 坐标约定（和 Mac 版一样，方便逐行翻、共用测试题）：
// - 桌面坐标 y 朝上：Y = -（Windows 屏幕坐标的 y）。所以 Mac 版里「地面 = 可用区域的 minY」「往上跳 = y 变大」照搬
// - 单位是真实像素（程序声明了「每块屏幕各自缩放」，系统不替我们拉伸）。
//   Mac 版里以「点」写的长度和速度，乘上当前屏幕的缩放（96 DPI = 1）再用

public readonly record struct Vec(double X, double Y)
{
    public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec operator -(Vec a, Vec b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec operator *(Vec a, double k) => new(a.X * k, a.Y * k);
    public double Length => Math.Sqrt(X * X + Y * Y);
    public override string ToString() => $"({X:0.#}, {Y:0.#})";
}

/// y 朝上的矩形
public readonly record struct Box(double MinX, double MinY, double MaxX, double MaxY)
{
    public double Width => MaxX - MinX;
    public double Height => MaxY - MinY;
    public double MidX => (MinX + MaxX) / 2;
    public double MidY => (MinY + MaxY) / 2;

    public static Box FromXYWH(double x, double y, double w, double h) => new(x, y, x + w, y + h);

    /// Windows 屏幕矩形（y 朝下）→ 桌面坐标（y 朝上）
    public static Box FromScreen(RECT r) => new(r.Left, -r.Bottom, r.Right, -r.Top);
    public static Box FromScreen(int left, int top, int right, int bottom) => new(left, -bottom, right, -top);

    /// 桌面坐标里的点 → Windows 屏幕坐标
    public static POINT ToScreen(Vec p) => new((int)Math.Round(p.X), (int)Math.Round(-p.Y));
    public static Vec FromScreen(POINT p) => new(p.X, -p.Y);

    public bool Contains(Vec p, double tol = 0) =>
        p.X >= MinX - tol && p.X < MaxX + tol && p.Y >= MinY - tol && p.Y < MaxY + tol;

    public Box Inset(double dx, double dy) => new(MinX + dx, MinY + dy, MaxX - dx, MaxY - dy);

    public Box? Intersect(Box o)
    {
        var b = new Box(Math.Max(MinX, o.MinX), Math.Max(MinY, o.MinY), Math.Min(MaxX, o.MaxX), Math.Min(MaxY, o.MaxY));
        return b.MaxX > b.MinX && b.MaxY > b.MinY ? b : null;
    }

    /// 点到矩形的距离（在里面 = 0）
    public double Distance(Vec p)
    {
        double dx = Math.Max(Math.Max(MinX - p.X, 0), p.X - MaxX);
        double dy = Math.Max(Math.Max(MinY - p.Y, 0), p.Y - MaxY);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    public override string ToString() => $"[{MinX:0.#},{MinY:0.#} → {MaxX:0.#},{MaxY:0.#}]";
}
