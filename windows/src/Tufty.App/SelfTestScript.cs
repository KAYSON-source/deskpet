using Tufty.Stage.SelfTest;

namespace Tufty.App;

/// 自测脚本：在 Tufty 自己的帧循环里一步步跑（不发假的鼠标键盘，直接指挥桌宠），跑完写报告
abstract class SelfTestScript(TuftyApp app, string outDir, string title, double limit)
{
    protected readonly TuftyApp app = app;
    protected readonly string outDir = outDir;
    protected readonly Report r = new(title);

    /// 脚本里的「等」：等到条件成立或者到时间。等完 ok 是条件成没成立
    protected sealed record Pause(Func<bool> Cond, double Seconds);
    protected bool ok;
    protected static Pause Until(double seconds, Func<bool> cond) => new(cond, seconds);
    protected static Pause Sleep(double seconds) => new(() => false, seconds);

    protected abstract IEnumerable<Pause> Script();
    protected virtual void Prepare() { }
    protected virtual void Cleanup() { }

    public int Run()
    {
        Directory.CreateDirectory(outDir);
        Prepare();
        var it = Script().GetEnumerator();
        Pause? cur = null;
        double start = 0, t0 = app.Now;
        bool done = false;
        app.AfterFrame = now =>
        {
            if (done) return;
            if (now - t0 > limit) { r.Check($"自测在 {limit:0} 秒内跑完", false); done = true; app.Quit(); return; }
            if (cur != null)
            {
                bool met = cur.Cond();
                if (!met && now - start < cur.Seconds) return;
                ok = met;
            }
            if (!it.MoveNext()) { done = true; app.Quit(); return; }
            cur = it.Current;
            start = now;
        };
        try { app.Run(); }
        finally { Cleanup(); }
        return r.Finish(outDir);
    }
}
