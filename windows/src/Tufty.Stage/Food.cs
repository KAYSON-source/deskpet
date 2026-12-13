using SkiaSharp;

namespace Tufty.Stage;

/// 一个食物：独立的小透明窗口，会掉到地上，可以用鼠标拖去喂桌宠。照着 Mac 版 Sources/PetStage/Food.swift 翻的
public sealed class FoodItem : IPetWindowEvents, IDisposable
{
    /// 窗口大小（点）；食物图 44×44，离窗口底 4
    public const double Size = 56, ImageSize = 44, Bottom = 4;

    readonly Stage stage;
    readonly IPetWindow window;
    readonly SKImage image;
    Vec grab;

    /// 底部中心（桌面坐标）
    public Vec Pos;
    public double Vy;
    public bool OnGround;
    public bool Held;
    /// 一个点几个像素（掉下来时所在那块屏幕的缩放）
    public double Px = 1;

    internal FoodItem(Stage stage, IDesktop desk, SKImage image, Vec at, double px)
    {
        this.stage = stage;
        this.image = image;
        Pos = at;
        Px = px;
        window = desk.CreateWindow(this);
        Render();
        window.Show();
    }

    public nint WindowHandle => window.Handle;

    internal void Render()
    {
        int s = (int)Math.Ceiling(Size * Px);
        double left = Pos.X - Size * Px / 2, top = -Pos.Y - (Size - Bottom) * Px;
        int wx = (int)Math.Floor(left), wy = (int)Math.Floor(top);
        var c = window.BeginFrame(s, s);
        float k = (float)Px, ox = (float)(left - wx), oy = (float)(top - wy);
        var r = SKRect.Create(ox + (float)((Size - ImageSize) / 2) * k, oy + (float)(Size - Bottom - ImageSize) * k,
                              (float)ImageSize * k, (float)ImageSize * k);
        c.DrawImage(image, r, new SKSamplingOptions(SKCubicResampler.Mitchell));
        window.Present(wx, wy);
    }

    internal void Remove() => window.Hide();

    void IPetWindowEvents.MouseDown(Vec at)
    {
        grab = Pos - at;
        Held = true;
        OnGround = false;
    }

    void IPetWindowEvents.MouseMoved(Vec at)
    {
        if (!Held) return;
        Pos = at + grab;
        Render();
    }

    void IPetWindowEvents.MouseUp(Vec at)
    {
        if (!Held) return;
        Held = false;
        Vy = 0;
        stage.FoodReleased(this);
    }

    void IPetWindowEvents.MouseLost() => ((IPetWindowEvents)this).MouseUp(Pos);
    void IPetWindowEvents.RightClick(Vec at) { }
    void IPetWindowEvents.DoubleClick(Vec at) { }

    public void Dispose() => window.Dispose();
}
