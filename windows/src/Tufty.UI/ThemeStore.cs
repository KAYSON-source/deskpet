using Tufty.Core;

namespace Tufty.UI;

/// 用户选的风格。换风格只走这里：它改全局的 DP.Theme，再通知打开着的界面整页重建、通知 App 保存设置（和 Mac 版 DPThemeStore 一样）
public sealed class ThemeStore
{
    public static ThemeStore Shared { get; } = new();

    public DPTheme Theme { get; private set; } = DP.Theme;
    /// 风格变了（启动时 Load 也算）：打开着的界面用它整页重建
    public event Action<DPTheme>? Rebuild;
    /// 用户换了风格（App 用来保存设置、刷新气泡）。启动时 Load 不会触发
    public event Action<DPTheme>? Changed;

    /// 菜单里「风格」那一项的名字
    public static string MenuTitle => Text.One("ui.theme.menu.title");

    /// 菜单里每种风格的名字：默认的那个标着（默认）
    public static string MenuName(DPTheme t) =>
        t.Id == DPTheme.Default.Id ? Text.One("ui.theme.menu.defaultName", ("名字", t.Name)) : t.Name;

    /// 启动时读设置用：认不出的 id 用默认风格
    public void Load(string id)
    {
        var t = DPTheme.All.FirstOrDefault(x => x.Id == id) ?? DPTheme.Default;
        DP.Theme = Theme = t;
        Rebuild?.Invoke(t);
    }

    /// 用户选了某个风格
    public void Select(string id)
    {
        var t = DPTheme.All.FirstOrDefault(x => x.Id == id);
        if (t == null || t.Id == Theme.Id) return;
        DP.Theme = Theme = t;
        Rebuild?.Invoke(t);
        Changed?.Invoke(t);
    }
}
