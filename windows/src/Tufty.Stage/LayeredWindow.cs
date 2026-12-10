using System.Runtime.InteropServices;
using SkiaSharp;
using Tufty.Stage.Interop;

namespace Tufty.Stage;

/// 桌宠住的透明窗口（Windows 的「分层窗口」）。
///
/// - 每帧用 SkiaSharp 直接画进窗口的像素里，再整张贴给系统（UpdateLayeredWindow）
/// - 透明的像素鼠标点得穿：点到团子身上才算点到它，旁边的地方点下去是下面的窗口
/// - 不抢焦点：点它不会把你正在打字的窗口换掉；不在任务栏和 Alt+Tab 里出现；总在最上面
public sealed unsafe class LayeredWindow : IDisposable
{
    public nint Hwnd { get; }
    public int Width { get; private set; }
    public int Height { get; private set; }

    nint memDC, dib, oldBitmap;
    void* bits;
    SKSurface? surface;
    readonly Native.WndProc proc;          // 留着，免得被回收
    static readonly string ClassName = "TuftyPet";
    static bool registered;

    /// handler：窗口收到的消息（返回 null = 交给系统默认处理）
    public LayeredWindow(Func<nint, uint, nint, nint, nint?> handler)
    {
        proc = (h, m, w, l) => handler(h, m, w, l) ?? Native.DefWindowProcW(h, m, w, l);
        var inst = Native.GetModuleHandleW(null);
        if (!registered)
        {
            fixed (char* name = ClassName)
            {
                var wc = new WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(WNDCLASSEXW),
                    lpfnWndProc = Marshal.GetFunctionPointerForDelegate(SharedProc),
                    hInstance = inst,
                    hCursor = Native.LoadCursorW(0, Native.IDC_ARROW),
                    lpszClassName = name,
                };
                if (Native.RegisterClassExW(&wc) == 0) throw new InvalidOperationException($"RegisterClassEx 失败 {Marshal.GetLastWin32Error()}");
            }
            registered = true;
        }
        uint ex = Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE;
        pending = proc;
        Hwnd = Native.CreateWindowExW(ex, ClassName, "Tufty", Native.WS_POPUP, 0, 0, 1, 1, 0, 0, inst, 0);
        pending = null;
        if (Hwnd == 0) throw new InvalidOperationException($"CreateWindowEx 失败 {Marshal.GetLastWin32Error()}");
        procs[Hwnd] = proc;
    }

    // 所有桌宠窗口共用一个窗口过程，按窗口号分给各自的 handler
    static readonly Dictionary<nint, Native.WndProc> procs = [];
    [ThreadStatic] static Native.WndProc? pending;
    static readonly Native.WndProc SharedProc = (h, m, w, l) =>
    {
        if (procs.TryGetValue(h, out var p) || (p = pending) != null) return p(h, m, w, l);
        return Native.DefWindowProcW(h, m, w, l);
    };

    /// 开始画一帧：画布大小变了就重新建；先清成全透明
    public SKCanvas BeginFrame(int width, int height)
    {
        width = Math.Max(1, width); height = Math.Max(1, height);
        if (surface == null || width != Width || height != Height) Allocate(width, height);
        var c = surface!.Canvas;
        c.ResetMatrix();
        c.Clear(SKColors.Transparent);
        return c;
    }

    void Allocate(int width, int height)
    {
        FreeBitmap();
        Width = width; Height = height;
        var screen = Native.GetDC(0);
        memDC = Native.CreateCompatibleDC(screen);
        Native.ReleaseDC(0, screen);
        var bi = new BITMAPINFOHEADER
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = width, biHeight = -height,   // 负数 = 第 0 行在最上面
            biPlanes = 1, biBitCount = 32,
        };
        void* p;
        dib = Native.CreateDIBSection(memDC, &bi, 0, &p, 0, 0);
        if (dib == 0) throw new InvalidOperationException("CreateDIBSection 失败");
        bits = p;
        oldBitmap = Native.SelectObject(memDC, dib);
        // 系统要的是「预乘透明度」的 BGRA，Skia 直接画成这个格式
        surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul), (nint)p, width * 4);
    }

    /// 把画好的这一帧贴到屏幕上：左上角放在 (x, y)（Windows 屏幕坐标，真实像素）
    public bool Present(int x, int y)
    {
        surface!.Flush();
        var dst = new POINT(x, y);
        var size = new SIZE(Width, Height);
        var src = new POINT(0, 0);
        var blend = new BLENDFUNCTION { BlendOp = Native.AC_SRC_OVER, SourceConstantAlpha = 255, AlphaFormat = Native.AC_SRC_ALPHA };
        return Native.UpdateLayeredWindow(Hwnd, 0, &dst, &size, memDC, &src, 0, &blend, Native.ULW_ALPHA) != 0;
    }

    public void Show() => Native.ShowWindow(Hwnd, Native.SW_SHOWNA);
    public void Hide() => Native.ShowWindow(Hwnd, Native.SW_HIDE);

    /// 现在这一帧的像素（自测出图用：只截自己画的东西）
    public SKImage Snapshot() => surface!.Snapshot();

    /// 某个像素是不是透明的（点得穿）
    public byte AlphaAt(int x, int y) =>
        x < 0 || y < 0 || x >= Width || y >= Height ? (byte)0 : ((byte*)bits)[(y * Width + x) * 4 + 3];

    void FreeBitmap()
    {
        surface?.Dispose(); surface = null;
        if (memDC != 0)
        {
            Native.SelectObject(memDC, oldBitmap);
            Native.DeleteDC(memDC); memDC = 0;
        }
        if (dib != 0) { Native.DeleteObject(dib); dib = 0; }
    }

    public void Dispose()
    {
        FreeBitmap();
        procs.Remove(Hwnd);
        Native.DestroyWindow(Hwnd);
    }
}
