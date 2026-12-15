using System.Runtime.InteropServices;
using Tufty.Core;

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

    public bool IsOn => Task()?.State is Windows.ApplicationModel.StartupTaskState.Enabled or Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;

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
