using System.Diagnostics;
using Tufty.Stage.Interop;

namespace Tufty.Stage;

/// 每秒 60 帧的循环（Mac 版用屏幕刷新回调 CADisplayLink）。
///
/// 一个线程同时做两件事：处理窗口消息（鼠标点、拖），和按时画下一帧。
/// 用系统的高精度定时器睡到下一帧该画的时候，中间不空转，不白占 CPU。
/// 屏幕是 144Hz 也只画 60 帧（和 Mac 版一样：桌宠看不出区别，耗电翻倍）
public sealed unsafe class FrameLoop : IDisposable
{
    readonly nint timer;
    readonly Stopwatch clock = Stopwatch.StartNew();
    public double Fps { get; set; } = 60;
    bool running;

    public FrameLoop()
    {
        timer = Native.CreateWaitableTimerExW(0, null, Native.CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, Native.TIMER_ALL_ACCESS);
        // 老系统没有高精度定时器：退回普通的（精度差一点，但能用）
        if (timer == 0) timer = Native.CreateWaitableTimerExW(0, null, 0, Native.TIMER_ALL_ACCESS);
    }

    /// 单调时钟（秒）
    public double Now => clock.Elapsed.TotalSeconds;

    /// 一直跑到 Stop()。frame(now) 每帧调一次
    public void Run(Action<double> frame)
    {
        running = true;
        double next = Now;
        MSG msg;
        while (running)
        {
            double wait = next - Now;
            if (wait > 0)
            {
                long due = -(long)(wait * 10_000_000);       // 负数 = 从现在起多少个 100 纳秒
                Native.SetWaitableTimer(timer, &due, 0, 0, 0, 0);
                nint h = timer;
                Native.MsgWaitForMultipleObjectsEx(1, &h, Native.INFINITE, Native.QS_ALLINPUT, Native.MWMO_INPUTAVAILABLE);
            }
            while (Native.PeekMessageW(&msg, 0, 0, 0, Native.PM_REMOVE) != 0)
            {
                if (msg.message == Native.WM_QUIT) { running = false; break; }
                Native.TranslateMessage(&msg);
                Native.DispatchMessageW(&msg);
            }
            if (!running) break;
            double now = Now;
            if (now + 0.0005 < next) continue;               // 被消息叫醒的，还没到画下一帧的时候
            frame(now);
            double period = 1 / Fps;
            next += period;
            if (next < now - period) next = now + period;    // 卡了一下（比如电脑很忙）：不要连着补画好几帧
        }
    }

    public void Stop() => running = false;

    public void Dispose() => Native.CloseHandle(timer);
}
