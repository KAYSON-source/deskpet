namespace Tufty.Core;

/// 这次是怎么打开的。桌宠没有主窗口：全部隐藏以后再双击，什么都看不见，很容易以为「打不开」，所以几种入口分开处理
public enum LaunchKind
{
    /// 自己双击 exe、开始菜单、快捷方式
    Normal,
    /// 开机自动启动（Run 键带 --autostart；装成 App 包时是系统的启动任务）
    Login,
    /// 双击 .tufty 桌宠包
    OpenPack,
}

/// 已经有一个在跑时，第二个该做什么
public enum DuplicateAction
{
    /// 什么都不做就退出（开机启动撞上已经在跑的）
    Quit,
    /// 让在跑的那个露面：叫出全部桌宠、打开托盘面板
    ShowRunning,
    /// 把桌宠包交给在跑的那个
    ForwardPack,
}

/// 启动入口的规则（Windows 先定，写进 windows/MAC_GAPS.md 给 Mac 对齐）
public static class LaunchRules
{
    /// 开机启动时加的参数（Run 键里写的就是 "<exe>" --autostart）
    public const string AutostartFlag = "--autostart";

    /// 从命令行看是哪种入口。packagedStartup = 装成 App 包时系统说这次是启动任务
    public static LaunchKind Classify(IReadOnlyList<string> args, bool packagedStartup = false, Func<string, bool>? isPack = null)
    {
        if (packagedStartup || args.Any(a => string.Equals(a, AutostartFlag, StringComparison.OrdinalIgnoreCase))) return LaunchKind.Login;
        if (args.FirstOrDefault() is { } first && !first.StartsWith("--") && (isPack?.Invoke(first) ?? false)) return LaunchKind.OpenPack;
        return LaunchKind.Normal;
    }

    /// 刚打开时要不要把上次隐藏的桌宠叫出来：自己双击的要（不然像打不开），开机启动的不要（尊重上次的选择，不打扰），
    /// 打开桌宠包的交给导入流程（新来的那只上桌时自己会叫出全部）
    public static bool RevealAtLaunch(LaunchKind kind, bool petsHidden) => petsHidden && kind == LaunchKind.Normal;

    /// 已经有一个在跑：第二个做什么。不会再开第二份完整的后台
    public static DuplicateAction OnDuplicate(LaunchKind kind) => kind switch
    {
        LaunchKind.OpenPack => DuplicateAction.ForwardPack,
        LaunchKind.Login => DuplicateAction.Quit,
        _ => DuplicateAction.ShowRunning,
    };
}
