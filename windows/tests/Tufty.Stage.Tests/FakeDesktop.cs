using SkiaSharp;

namespace Tufty.Stage.Tests;

/// 假的桌面：屏幕、鼠标、别的窗口、时钟都是测试自己定的；窗口只是内存里的一张图，不会出现在你的屏幕上
public sealed class FakeDesktop : IDesktop
{
    public List<ScreenInfo> ScreenList = [];
    public IReadOnlyList<ScreenInfo> Screens => ScreenList;
    public Vec? Cursor { get; set; } = new(-10_000, -10_000);
    public bool MouseButtonDown { get; set; }
    /// 别的 App 的窗口（从前往后）
    public List<PlatformFinder.Win> OtherWindows = [];
    /// 正全屏的那块屏幕的外框（null = 没有全屏）
    public Box? Fullscreen;
    public TaskbarInfo? Taskbar { get; set; } = new(global::Tufty.Stage.Taskbar.Edge.Bottom, false);
    public double Now { get; set; } = 100;
    public DateTimeOffset Clock { get; set; } = new(2026, 12, 13, 10, 0, 0, TimeSpan.FromHours(9));
    public readonly List<FakeWindow> Created = [];

    public FakeDesktop(params ScreenInfo[] screens) =>
        ScreenList = screens.Length > 0 ? [.. screens] : [new ScreenInfo(1, "MAIN", new Box(0, 0, 1440, 900), new Box(0, 25, 1440, 900), 96, true, 60)];

    public IReadOnlyList<PlatformFinder.Win> Windows(IReadOnlySet<nint> alsoOwn) => OtherWindows;
    public Box? FrameOf(nint window, IReadOnlySet<nint> alsoOwn) =>
        OtherWindows.Where(w => w.Id == window).Select(w => (Box?)w.Frame).FirstOrDefault();
    public Box? FullscreenScreen() => Fullscreen;

    public IPetWindow CreateWindow(IPetWindowEvents events)
    {
        var w = new FakeWindow(events, Created.Count + 1000);
        Created.Add(w);
        return w;
    }

    /// 时间往前走：每帧 1/60 秒，调 stage.Step
    public void Run(Stage stage, double seconds, Func<bool>? until = null)
    {
        for (int i = 0; i < (int)Math.Round(seconds * 60); i++)
        {
            Now += 1.0 / 60;
            Clock = Clock.AddSeconds(1.0 / 60);
            stage.Step(Now);
            if (until?.Invoke() == true) return;
        }
    }
}

public sealed class FakeWindow(IPetWindowEvents events, nint handle) : IPetWindow
{
    public readonly IPetWindowEvents Events = events;
    SKSurface? surface;
    int width, height, left, top;
    public int Presents;

    public SKCanvas BeginFrame(int w, int h)
    {
        if (surface == null || w != width || h != height)
        {
            surface?.Dispose();
            surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            width = w; height = h;
        }
        surface.Canvas.ResetMatrix();
        surface.Canvas.Clear(SKColors.Transparent);
        return surface.Canvas;
    }

    public void Present(int l, int t) { left = l; top = t; Presents++; }
    public void Show() => Visible = true;
    public void Hide() => Visible = false;
    public bool Visible { get; private set; }
    public Box Frame => Box.FromScreen(left, top, left + width, top + height);
    public bool ClickThrough { get; set; } = true;
    public nint Handle => handle;
    public SKImage? Snapshot() => surface?.Snapshot();
    public void Dispose() => surface?.Dispose();
}
