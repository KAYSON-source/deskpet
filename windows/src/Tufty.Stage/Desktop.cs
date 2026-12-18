using SkiaSharp;

namespace Tufty.Stage;

/// 舞台看到的外面的世界：屏幕、鼠标、别的窗口、时钟。
/// 真的用 Win32Desktop；测试换成假的（不开真窗口、不读你的屏幕），整个舞台就能在测试里跑
public interface IDesktop
{
    /// 现在所有屏幕（主屏第一个）
    IReadOnlyList<ScreenInfo> Screens { get; }
    /// 鼠标在哪（桌面坐标）
    Vec? Cursor { get; }
    /// 鼠标左键 / 右键有没有按着（摸头时不能按着键）
    bool MouseButtonDown { get; }
    /// 别的 App 的普通窗口，从前往后（找能站的窗口顶边）。alsoOwn：自测自己开的测试窗口也算
    IReadOnlyList<PlatformFinder.Win> Windows(IReadOnlySet<nint> alsoOwn);
    /// 某个窗口现在的外框（站在上面时每帧读一次）；窗口没了 / 看不见了 → null
    Box? FrameOf(nint window, IReadOnlySet<nint> alsoOwn);
    /// 正全屏着的那块屏幕的外框（全屏看视频、玩游戏、演示）；没有全屏 → null
    Box? FullscreenScreen();
    /// 任务栏在哪条边、是不是自动隐藏；读不到 → null
    TaskbarInfo? Taskbar { get; }
    /// 单调时钟（秒）
    double Now { get; }
    /// 现在几点（算饿了多久、存属性）
    DateTimeOffset Clock { get; }
    /// 开一个桌宠住的透明窗口
    IPetWindow CreateWindow(IPetWindowEvents events);
}

/// 窗口收到的鼠标（只有点在桌宠身上才会收到：别的地方点得穿）
public interface IPetWindowEvents
{
    void MouseDown(Vec at);
    void MouseMoved(Vec at);
    void MouseUp(Vec at);
    /// 拖着的时候鼠标被别人抢走了（弹出了系统对话框之类）：当作松手
    void MouseLost();
    void RightClick(Vec at);
    void DoubleClick(Vec at);
}

/// 一个透明窗口（桌宠、食物都住在这样的窗口里）
public interface IPetWindow : IDisposable
{
    /// 开始画一帧：画布大小（像素），先清成全透明
    SKCanvas BeginFrame(int width, int height);
    /// 画好了：贴到屏幕上，左上角放在 (left, top)（Windows 屏幕坐标，y 朝下）
    void Present(int left, int top);
    void Show();
    void Hide();
    bool Visible { get; }
    /// 窗口现在在哪（桌面坐标，y 朝上）
    Box Frame { get; }
    /// 鼠标点得穿（桌宠身子以外的地方）
    bool ClickThrough { get; set; }
    /// 窗口号（截图、自测用）
    nint Handle { get; }
    /// 现在这一帧画的东西（自测出图用：只截自己画的）
    SKImage? Snapshot();
    /// 摆到别的置顶窗口（桌宠们）上面
    void Raise() { }
}
