using System.Runtime.InteropServices;
using Tufty.Core;
using Tufty.UI;
using StartupState = Windows.ApplicationModel.StartupTaskState;

namespace Tufty.App;

/// W8：装成 Windows 的 App 包（MSIX，商店装的就是这种）时和直接运行时不一样的地方
static partial class Packaged
{
    [LibraryImport("kernel32.dll")]
    private static partial int GetCurrentPackageFullName(ref uint length, nint name);

    const int APPMODEL_ERROR_NO_PACKAGE = 15700;

    /// 是不是以 App 包的身份在跑（从开始菜单、商店装的那份）
    public static bool IsPackaged { get; } = Check();

    static bool Check()
    {
        try
        {
            uint len = 0;
            return GetCurrentPackageFullName(ref len, 0) != APPMODEL_ERROR_NO_PACKAGE;
        }
        catch (Exception) { return false; }
    }

    /// 数据放哪：装成 App 包时，系统会把写进 %LOCALAPPDATA% 的东西悄悄挪到别处（资源管理器里就找不到了），
    /// 所以直接放在 App 自己的文件夹（…\Packages\<包名>\LocalState）；测试副本照旧用 DESKPET_DATA_DIR
    public static string DataRoot()
    {
        if (!PetStore.IsTestCopy && IsPackaged)
        {
            try { return Windows.Storage.ApplicationData.Current.LocalFolder.Path; }
            catch (Exception) { }
        }
        return PetStore.DefaultRoot();
    }

    /// 装成 App 包时，这次是不是系统的开机启动任务拉起来的（直接运行时看命令行里的 --autostart）
    public static bool LaunchedAtStartup()
    {
        if (!IsPackaged) return false;
        try
        {
            return Windows.ApplicationModel.AppInstance.GetActivatedEventArgs()?.Kind == Windows.ApplicationModel.Activation.ActivationKind.StartupTask;
        }
        catch (Exception) { return false; }
    }
}

/// 装成 App 包以后的开机自动启动：用系统的「启动任务」（AppxManifest.xml 里的 TuftyStartup），
/// 任务管理器的「启动应用」里能看到、能关。用户在那里关掉的，程序没法替他再打开，只能请他去那里开
sealed class StartupTaskLoginItem : ILoginItem
{
    const string TaskId = "TuftyStartup";

    static Windows.ApplicationModel.StartupTask? Task()
    {
        try { return Windows.ApplicationModel.StartupTask.GetAsync(TaskId).AsTask().GetAwaiter().GetResult(); }
        catch (Exception) { return null; }
    }

    public LoginState State => Task()?.State switch
    {
        StartupState.Enabled => LoginState.On,
        StartupState.Disabled => LoginState.Off,
        StartupState.DisabledByUser => LoginState.NeedsApproval,
        StartupState.DisabledByPolicy => LoginState.PolicyOff,
        StartupState.EnabledByPolicy => LoginState.PolicyOn,
        _ => LoginState.Unavailable
    };
    public bool IsOn => State is LoginState.On or LoginState.PolicyOn;

    public bool Set(bool on)
    {
        if (Task() is not { } t) return false;
        try
        {
            if (on) return t.RequestEnableAsync().AsTask().GetAwaiter().GetResult() is Windows.ApplicationModel.StartupTaskState.Enabled or Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;
            t.Disable();
            return !IsOn;
        }
        catch (Exception) { return false; }
    }
}

/// 装成 App 包以后的自测（Tufty --self-test-package，要以包的身份启动，见 packaging/build-msix.ps1 -TestAlias）：
/// 不开桌宠、不弹窗口（不抢焦点），只查这几件事，结果写进独立测试文件夹（package-self-test.txt），然后退出
static partial class PackageSelfTest
{
    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int AssocQueryStringW(int flags, int str, string assoc, string? extra, [Out] char[] outBuf, ref uint outLen);

    const int ASSOCSTR_EXECUTABLE = 2, ASSOCSTR_FRIENDLYDOCNAME = 3;

    static string Assoc(int what, string ext)
    {
        var buf = new char[1024];
        uint len = (uint)buf.Length;
        return AssocQueryStringW(0, what, ext, null, buf, ref len) == 0 ? new string(buf, 0, (int)Math.Max(0, len - 1)) : "";
    }

    public static int Run()
    {
        if (!PetStore.IsTestCopy) return 2;
        var lines = new List<string>();
        int failed = 0;
        void Check(string name, bool ok, string detail = "")
        {
            if (!ok) failed++;
            lines.Add($"{(ok ? "✓" : "✗")} {name}{(detail.Length > 0 ? "  " + detail : "")}");
        }
        Text.Use(Text.Resolve(null, System.Globalization.CultureInfo.CurrentUICulture.Name));
        Check("以 App 包的身份在跑", Packaged.IsPackaged);
        string local = "";
        try
        {
            var id = Windows.ApplicationModel.Package.Current.Id;
            lines.Add($"  包：{id.Name} {id.Version.Major}.{id.Version.Minor}.{id.Version.Build}.{id.Version.Revision}");
            lines.Add($"  装在：{Windows.ApplicationModel.Package.Current.InstalledLocation.Path}");
            local = Windows.Storage.ApplicationData.Current.LocalFolder.Path;
        }
        catch (Exception e) { Check("读得到包的信息", false, e.Message); }
        string root = Packaged.DataRoot();
        Check("包提供 LocalState", local.Length > 0 && Path.GetFileName(local) == "LocalState");
        Check("测试数据使用独立目录", PetStore.IsTestCopy && root == PetStore.DefaultRoot()
            && !string.Equals(root, local, StringComparison.OrdinalIgnoreCase));
        bool writable = false;
        try
        {
            using var probe = new FileStream(Path.Combine(root, Path.GetRandomFileName()), FileMode.CreateNew,
                FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose);
            probe.WriteByte(42);
            probe.Position = 0;
            writable = probe.ReadByte() == 42;
        }
        catch (Exception) { }
        Check("测试目录可读写", writable && Directory.Exists(root));

        // 不假定首次安装，也不能改变用户或系统策略设定的启动选项。
        var state = new StartupTaskLoginItem().State;
        Check("可以读取启动任务状态（不切换）", state != LoginState.Unavailable, state.ToString());

        string kind = Assoc(ASSOCSTR_FRIENDLYDOCNAME, ".tufty"), exe = Assoc(ASSOCSTR_EXECUTABLE, ".tufty");
        Check("双击 .tufty：文件类型名是这种语言的", kind == Text.One("system.filetype.pet"), kind);
        Check("双击 .tufty：用这个 Tufty 打开", exe.Length > 0, exe);
        Check("以前的 .deskpet 也认", Assoc(ASSOCSTR_FRIENDLYDOCNAME, ".deskpet") == kind);

        lines.Add(failed == 0 ? $"全部通过（{lines.Count(l => l.StartsWith('✓'))} 项）" : $"没过 {failed} 项");
        try { File.WriteAllLines(Path.Combine(root, "package-self-test.txt"), lines); } catch (Exception) { }
        foreach (var l in lines) Console.WriteLine(l);
        return failed == 0 ? 0 : 1;
    }
}
