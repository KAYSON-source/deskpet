using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Tufty.UI;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using Windows.System;
using WinRT;

namespace Tufty.App;

/// Windows 11 的系统亚克力能越过 SetWindowRgn。把圆角直接裁在采样桌面的合成图层上。
sealed class PanelGlass : IDisposable
{
    // 不分配矩形重定向底图，否则圆角外露出黑底。窗口不激活、不拦鼠标。
    readonly HwndSource host = new(new HwndSourceParameters("Tufty glass")
    {
        WindowStyle = unchecked((int)0x80000000), // WS_POPUP
        ExtendedWindowStyle = 0x00200000 | 0x08000000 | 0x80 | 0x20 | 8, // NOREDIRECTIONBITMAP, NOACTIVATE, TOOLWINDOW, TRANSPARENT, TOPMOST
        Width = 10, Height = 10
    });
    DispatcherQueueController? controller;
    Compositor? compositor;
    DesktopWindowTarget? target;
    CompositionRoundedRectangleGeometry? outline;
    SpriteVisual? visual;

    public nint Handle => host.Handle;
    public bool Visible => IsWindowVisible(Handle);
    public void Hide() => ShowWindow(Handle, 0);

    void Attach()
    {
        // 复用已有线程队列，只在没有时创建当前 STA 的队列。
        if (DispatcherQueue.GetForCurrentThread() == null)
        {
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new QueueOptions
                { Size = Marshal.SizeOf<QueueOptions>(), ThreadType = 2, Apartment = 0 }, out var raw));
            try { controller = MarshalInterface<DispatcherQueueController>.FromAbi(raw); }
            finally { Marshal.Release(raw); }
        }
        int enable = 1;
        Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(Handle, 17 /* USE_HOSTBACKDROPBRUSH */, ref enable, 4));
        compositor = new Compositor();
        compositor.As<ICompositorDesktopInterop>().CreateDesktopWindowTarget(Handle, true, out var ptr);
        try { target = MarshalInterface<DesktopWindowTarget>.FromAbi(ptr); }
        finally { Marshal.Release(ptr); }
        outline = compositor.CreateRoundedRectangleGeometry();
        visual = compositor.CreateSpriteVisual();
        visual.Brush = compositor.CreateHostBackdropBrush();
        visual.Clip = compositor.CreateGeometricClip(outline);
        target.Root = visual;
    }

    public bool Place(nint content, Rect p)
    {
        if (visual == null) Attach();
        int w = (int)Math.Round(p.Width), h = (int)Math.Round(p.Height);
        // 合成图层和窗口都用目标屏物理像素，贴合 WPF 外壳。
        float radius = (float)(StickerPanelView.Radius * p.Width / StickerPanelView.Width);
        visual!.Size = outline!.Size = new Vector2(w, h);
        outline.CornerRadius = new Vector2(radius);
        return SetWindowPos(Handle, content, (int)Math.Round(p.X), (int)Math.Round(p.Y),
            w, h, 0x0050 /* NOACTIVATE | SHOWWINDOW */);
    }

    public void Dispose()
    {
        target?.Dispose();
        visual?.Dispose();
        outline?.Dispose();
        compositor?.Dispose();
        host.Dispose();
        if (controller != null) _ = controller.ShutdownQueueAsync();
    }

    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICompositorDesktopInterop
    {
        void CreateDesktopWindowTarget(nint hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out nint target);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct QueueOptions { public int Size, ThreadType, Apartment; }
    [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(QueueOptions options, out nint controller);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h, int attr, ref int value, int size);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(nint h, int cmd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint h);
}
