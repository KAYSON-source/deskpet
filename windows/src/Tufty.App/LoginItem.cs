using Microsoft.Win32;
using Tufty.Core;

namespace Tufty.App;

/// 开机自动启动（Mac 的「登录项」）
interface ILoginItem
{
    bool IsOn { get; }
    UI.LoginState State => IsOn ? UI.LoginState.On : UI.LoginState.Off;
    /// 打开 / 关掉。返回是否成功
    bool Set(bool on);
}

/// 现在（没打包的版本）：写在「当前用户登录时运行」的清单里，任务管理器的「启动应用」里也能看到、能关。
/// W8 打包上商店后换成商店版的「启动任务」（StartupTask）
sealed class RunKeyLoginItem : ILoginItem
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Tufty";
    /// 开机启动带上 --autostart：开机时沿用上次的隐藏状态，不打扰（自己双击打开的不带）
    static string Command => $"\"{Environment.ProcessPath}\" {LaunchRules.AutostartFlag}";
    /// 以前的版本写的（没带参数）
    static string OldCommand => $"\"{Environment.ProcessPath}\"";

    string? Value
    {
        get
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(Key);
                return k?.GetValue(Name) as string;
            }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                return null;
            }
        }
    }

    public bool IsOn => Value is { } v && (v.Equals(Command, StringComparison.OrdinalIgnoreCase) || v.Equals(OldCommand, StringComparison.OrdinalIgnoreCase));

    /// 旧版本开的开机启动（没带 --autostart）换成新的写法，开关状态不变
    public void Upgrade()
    {
        if (Value is { } v && v.Equals(OldCommand, StringComparison.OrdinalIgnoreCase)) Set(true);
    }

    public bool Set(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(Key, writable: true);
            if (on) k.SetValue(Name, Command); else k.DeleteValue(Name, throwOnMissingValue: false);
            return on ? Value is { } v && v.Equals(Command, StringComparison.OrdinalIgnoreCase) : Value == null;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return false;
        }
    }
}

/// 测试副本用：只记在内存里，不碰你电脑上真的开机启动
sealed class MemoryLoginItem : ILoginItem
{
    public bool IsOn { get; private set; }
    public bool Set(bool on) { IsOn = on; return true; }
}
