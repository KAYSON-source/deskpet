using System.Runtime.InteropServices;

namespace Tufty.Stage.Interop;

/// Windows 公开的虚拟桌面接口（IVirtualDesktopManager）：问一个窗口在不在你正看着的那个桌面上、在哪个桌面上，
/// 把自己的窗口挪到某个桌面。切桌面、建桌面这些没有公开的办法，Tufty 也不去做
[ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IVirtualDesktopManager
{
    [PreserveSig] int IsWindowOnCurrentVirtualDesktop(nint hwnd, out int onCurrent);
    [PreserveSig] int GetWindowDesktopId(nint hwnd, out Guid desktop);
    [PreserveSig] int MoveWindowToDesktop(nint hwnd, ref Guid desktop);
}

[ComImport, Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a")]
class VirtualDesktopManagerClass { }

public sealed class VirtualDesktops
{
    readonly IVirtualDesktopManager? m;

    public VirtualDesktops()
    {
        try { m = (IVirtualDesktopManager)new VirtualDesktopManagerClass(); }
        catch (COMException) { m = null; }
    }

    public bool Available => m != null;

    /// 这个窗口在你正看着的桌面上吗（读不到 → null）
    public bool? OnCurrent(nint hwnd) => m != null && m.IsWindowOnCurrentVirtualDesktop(hwnd, out int on) == 0 ? on != 0 : null;

    /// 这个窗口属于哪个桌面（没有归属、读不到 → null）
    public Guid? DesktopOf(nint hwnd) => m != null && m.GetWindowDesktopId(hwnd, out var g) == 0 && g != Guid.Empty ? g : null;

    /// 把自己的窗口挪到某个桌面（只能挪自己的）
    public bool Move(nint hwnd, Guid desktop) => m != null && m.MoveWindowToDesktop(hwnd, ref desktop) == 0;
}
