namespace Tufty.Stage;

public static class RecallTarget
{
    // 全程使用舞台坐标（物理像素，Y 向上）。Frame 包括任务栏，落点只用工作区。
    public static Vec? Resolve(IReadOnlyList<ScreenInfo> screens, nint requested, nint source, Vec cursor, bool pointer, double petScale = 1)
    {
        var available = screens.Where(s => s.Visible.Width > 0 && s.Visible.Height > 0).ToArray();
        ScreenInfo? Find(nint h) => h == 0 ? null : available.FirstOrDefault(s => s.Handle == h);
        // Windows RECT 左上闭、右下开。转换到 Y 向上的舞台后，上边仍属于这块屏幕。
        var mouse = available.FirstOrDefault(s => cursor.X >= s.Frame.MinX && cursor.X < s.Frame.MaxX
            && cursor.Y > s.Frame.MinY && cursor.Y <= s.Frame.MaxY);
        var target = (pointer ? mouse : Find(requested)) ?? Find(source) ?? mouse ?? available.FirstOrDefault();
        if (target == null) return null;
        var v = target.Visible;
        double scale = target.Scale;
        double dx = Math.Min(v.Width / 2, 90 * scale * petScale);
        // 指针失联时仍回到来源屏的安全落点，不把过期坐标夹到角落。
        bool nearPointer = pointer && mouse != null;
        double dy = Math.Min(v.Height / 2, 220 * scale * (nearPointer ? petScale : Math.Max(1, petScale)));
        if (nearPointer)
            return new(Math.Clamp(cursor.X + dx, v.MinX + dx, v.MaxX - dx),
                Math.Clamp(cursor.Y - 20 * scale, v.MinY + Math.Min(12 * scale, dy), v.MaxY - dy));
        return new(v.MidX, v.MaxY - dy);
    }
}
