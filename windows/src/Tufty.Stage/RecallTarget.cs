namespace Tufty.Stage;

public static class RecallTarget
{
    // Windows 屏幕像素左上闭、右下开。合法原点和读取失败必须分开。
    public static ScreenInfo? PointerScreen(IReadOnlyList<ScreenInfo> screens, Vec? cursor)
    {
        if (cursor is not { } p) return null;
        foreach (var s in screens)
            if (s.Visible.Width > 0 && s.Visible.Height > 0 &&
                p.X >= s.Frame.MinX && p.X < s.Frame.MaxX && p.Y > s.Frame.MinY && p.Y <= s.Frame.MaxY)
                return s;
        return null;
    }

    // 全程使用舞台坐标（物理像素，Y 向上）。Frame 包括任务栏，落点只用工作区。
    public static Vec? Resolve(IReadOnlyList<ScreenInfo> screens, nint requested, nint source, Vec? cursor, bool pointer, double petScale = 1)
    {
        var available = screens.Where(s => s.Visible.Width > 0 && s.Visible.Height > 0).ToArray();
        ScreenInfo? Find(nint h) => h == 0 ? null : available.FirstOrDefault(s => s.Handle == h);
        var mouse = PointerScreen(available, cursor);
        bool nearPointer = requested == 0 && pointer && mouse != null;
        var target = Find(requested) ?? (nearPointer ? mouse : null) ?? Find(source) ?? mouse
            ?? available.FirstOrDefault(s => s.Primary) ?? available.FirstOrDefault();
        if (target == null) return null;
        var v = target.Visible;
        double scale = target.Scale;
        double dx = Math.Min(v.Width / 2, 90 * scale * petScale);
        // 指针失联时仍回到来源屏的安全落点，不把过期坐标夹到角落。
        double dy = Math.Min(v.Height / 2, 220 * scale * (nearPointer ? petScale : Math.Max(1, petScale)));
        if (nearPointer && cursor is { } at)
            return new(Math.Clamp(at.X + dx, v.MinX + dx, v.MaxX - dx),
                Math.Clamp(at.Y - 20 * scale, v.MinY + Math.Min(12 * scale, dy), v.MaxY - dy));
        return new(v.MidX, v.MaxY - dy);
    }
}
