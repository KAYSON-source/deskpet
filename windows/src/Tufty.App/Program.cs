using System.Text;
using Tufty.App;
using Tufty.Core;

// Tufty（Windows 版）。用法：
//   Tufty                                   桌宠出来（右键桌宠 → 退出 Tufty）。上次全藏起来了也叫出来；已经开着就叫开着的那个露面
//   Tufty --autostart                       开机启动用：沿用上次的隐藏状态，不打扰
//   Tufty --self-test-onboarding [--out <文件夹>] --photo <照片>（要空的数据副本）
//   Tufty --self-test-actions [--out <文件夹>] [--photo <照片>]（给了照片就再走一遍新建向导）
//       动作自测：在窗口上玩、几只之间、电脑联动。会改数据，只能在数据副本上跑：
//       先设 DESKPET_DATA_DIR=<副本文件夹>（和 Mac 一样）
//   Tufty --watch-desktops [--seconds 180] [--out <文件夹>]
//       看着你自己切虚拟桌面，记下桌宠跟没跟过去、站在窗口上的掉没掉下来（也只能在数据副本上跑）
//   Tufty --self-test-package
//       只在测试副本检查包身份、只读启动状态和文件关联（见 packaging/build-msix.ps1 -TestAlias）
//   Tufty --crash-for-test
//       在数据副本上故意崩一次（看下次打开能不能发现、诊断报告里有没有）
//   Tufty --self-test-power [--seconds 15] [--out <文件夹>]
//       耗电自测：走、站、睡、躲边、全部隐藏各量一会儿处理器时间和帧率（也只能在数据副本上跑）
// 开发时运行一律设 DESKPET_DATA_DIR，不碰真的数据

static class Program
{
    /// 托盘面板是 WPF 窗口，主线程要是 STA（单线程套间）
    [STAThread]
    static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        // await 之后回到主线程（创建向导在后台抠图，抠好了要改界面）：消息循环会顺带处理 WPF 的派发
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));
        // 几种入口分开（LaunchRules）：自己双击、开机启动、双击桌宠包
        var launch = LaunchRules.Classify(args, Packaged.LaunchedAtStartup(), Tufty.UI.ShareRules.IsPackFile);
        string? command = launch == LaunchKind.Login ? null : args.FirstOrDefault();
        // 双击 .tufty（以前的 .deskpet）：第一个参数就是文件
        string? openPack = launch == LaunchKind.OpenPack ? Path.GetFullPath(args[0]) : null;
        if (openPack != null) command = null;
        string outDir = Path.Combine(Path.GetTempPath(), "tufty-w3");
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--out") outDir = args[i + 1];

        // 自测里的检查按中文写：自测一律用中文（和 Mac 一样；平时照样跟设置、跟系统）
        if (command != null && command.StartsWith("--self-test-") && command != "--self-test-package") TuftyApp.ForcedLanguage = "zh-Hans";
        if (command == "--self-test-package" && !PetStore.IsTestCopy)
        {
            Console.WriteLine($"包自测需要独立的 {PetStore.DataDirVariable}。");
            return 2;
        }
        PetStore store;
        try { store = new PetStore(Packaged.DataRoot()); }
        catch (PetStore.UnsafeTestLocation e)
        {
            // 测试副本的位置碰到了真的数据：不开（Mac 审计加的规矩）
            Console.WriteLine($"测试数据的位置不安全：{e.Message}");
            return 2;
        }
        // 崩的那一刻记一份（「出问题时」导出的诊断报告里用）
        TuftyApp.WatchForCrashes(store);
        // 装成 App 包以后的自测：不开桌宠，查完就退出
        if (command == "--self-test-package") return PackageSelfTest.Run();
        // 自测用：故意崩一次（不占「只开一个」：正在跑的自测就是要等它崩完再看）
        if (command == "--crash-for-test")
        {
            if (!PetStore.IsTestCopy) { Console.WriteLine($"只能在测试副本里崩：先设 {PetStore.DataDirVariable}=<副本文件夹>"); return 2; }
            TuftyApp.CrashForTest(store);
        }

        // 只开一个：同一份数据只能有一个 Tufty 在跑（不同的测试副本各算各的，自测可以和你平时用的那个同时跑）
        string mutexName = "Local\\Tufty-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(store.Root.ToLowerInvariant())))[..16];
        nint mutex = AppNative.CreateMutexW(0, 1, mutexName);
        if (mutex != 0 && System.Runtime.InteropServices.Marshal.GetLastWin32Error() == AppNative.ERROR_ALREADY_EXISTS)
        {
            // 已经在跑：不再开第二个。桌宠包交给它；自己双击的叫它露面（叫出桌宠、打开托盘面板）；开机启动的直接退出
            switch (command == null ? LaunchRules.OnDuplicate(launch) : DuplicateAction.Quit)
            {
                case DuplicateAction.ForwardPack when openPack != null && AppNative.ForwardOpen(store.Root, openPack): return 0;
                case DuplicateAction.ShowRunning when AppNative.ForwardShow(store.Root): return 0;
            }
            Console.WriteLine("Tufty 已经在运行了（看任务栏右下角的爪印图标）");
            return 3;
        }

        // 上次换素材换到一半断电、崩溃了：把那只放回来。拿到「只开一个」的锁以后才做，免得动到别的 Tufty 正在换的
        if (store.RecoverReplaced() is > 0 and var found)
            new DiagLog(TuftyApp.LogDir(store)).Write($"找回了 {found} 只换素材时中断的桌宠");

        switch (command)
        {
            case null:
            {
                bool relaunch;
                using (var app = new TuftyApp(store))
                {
                    app.Launch = launch;
                    app.PendingPack = openPack;
                    app.Run();
                    relaunch = app.RelaunchRequested;
                }
                // 设置里换了语言点「现在重开」：先放开「只开一个」的锁，再开一个新的
                if (relaunch && Environment.ProcessPath is { } exe)
                {
                    AppNative.CloseHandle(mutex);
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false });
                }
                return 0;
            }
            case "--self-test-actions":
            {
                if (!PetStore.IsTestCopy)
                {
                    Console.WriteLine($"自测会修改数据，只能在数据副本上跑：先设 {PetStore.DataDirVariable}=<副本文件夹>，再运行 Tufty --self-test-actions");
                    return 2;
                }
                using var app = new TuftyApp(store);
                string? photo = null;
                for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--photo") photo = args[i + 1];
                return new ActionsSelfTest(app, outDir, photo).Run();
            }
            case "--self-test-onboarding":
            {
                if (!PetStore.IsTestCopy)
                {
                    Console.WriteLine($"自测会修改数据，只能在空的数据副本上跑：先设 {PetStore.DataDirVariable}=<空文件夹>");
                    return 2;
                }
                using var app = new TuftyApp(store);
                string? photo = null;
                for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--photo") photo = args[i + 1];
                return new OnboardingSelfTest(app, outDir, photo).Run();
            }
            case "--watch-desktops":
            {
                if (!PetStore.IsTestCopy)
                {
                    Console.WriteLine($"只能在数据副本上跑：先设 {PetStore.DataDirVariable}=<副本文件夹>");
                    return 2;
                }
                double seconds = 180;
                for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--seconds") seconds = double.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);
                using var app = new TuftyApp(store);
                return new DesktopWatch(app, outDir, seconds).Run();
            }
            case "--self-test-power":
            {
                if (!PetStore.IsTestCopy)
                {
                    Console.WriteLine($"自测会修改数据，只能在数据副本上跑：先设 {PetStore.DataDirVariable}=<副本文件夹>");
                    return 2;
                }
                double seconds = 15;
                for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--seconds") seconds = double.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);
                using var app = new TuftyApp(store);
                return new PowerSelfTest(app, outDir, seconds).Run();
            }
            default:
                Console.WriteLine("用法见 Program.cs 开头的说明");
                return 2;
        }
    }
}
