using System.Runtime.InteropServices;
using SkiaSharp;

namespace Tufty.App;

/// 文件在资源管理器里的图标（Mac PropLayers.icon：访达里的图标）：文件还在就用它自己的（图片会是缩略图），
/// 不在了就按扩展名要一个通用图标。128 像素，透明底
static class FileIcon
{
    const int Size = 128;

    public static SKImage? For(string path)
    {
        if (File.Exists(path) && Shell(path, iconOnly: false) is { } own) return own;
        // 文件不在了（或者拿不到缩略图）：临时文件夹里放一个同扩展名的空文件，要它的图标
        string ext = Path.GetExtension(path);
        if (string.IsNullOrEmpty(ext) || ext.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) ext = ".bin";
        string dir = Path.Combine(Path.GetTempPath(), "Tufty-icons");
        string blank = Path.Combine(dir, "file" + ext.ToLowerInvariant());
        try
        {
            Directory.CreateDirectory(dir);
            if (!File.Exists(blank)) File.WriteAllBytes(blank, []);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        return Shell(blank, iconOnly: true);
    }

    /// 资源管理器的大图标 / 缩略图
    static SKImage? Shell(string path, bool iconOnly)
    {
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, 0, ref iid, out var obj) != 0 || obj is not IShellItemImageFactory f) return null;
        try
        {
            // SIIGBF_BIGGERSIZEOK，只要图标时加 SIIGBF_ICONONLY
            int flags = 0x1 | (iconOnly ? 0x4 : 0);
            if (f.GetImage(new SIZE { cx = Size, cy = Size }, flags, out var hbmp) != 0 || hbmp == 0) return null;
            try { return FromHBitmap(hbmp); }
            finally { DeleteObject(hbmp); }
        }
        finally { Marshal.ReleaseComObject(f); }
    }

    /// GDI 位图（32 位 BGRA）→ SKImage。系统给的有时已经预乘、有时没有：哪个颜色比透明度还大就是没预乘
    static SKImage? FromHBitmap(nint hbmp)
    {
        if (GetObjectW(hbmp, Marshal.SizeOf<BITMAP>(), out var bm) == 0 || bm.bmBitsPixel != 32 || bm.bmBits == 0) return null;
        int w = bm.bmWidth, h = Math.Abs(bm.bmHeight), row = w * 4;
        var px = new byte[row * h];
        for (int y = 0; y < h; y++)       // 正的高度 = 从下往上存的
            Marshal.Copy(bm.bmBits + (bm.bmHeight > 0 ? h - 1 - y : y) * bm.bmWidthBytes, px, y * row, row);
        bool anyAlpha = false, straight = false;
        for (int i = 0; i < px.Length; i += 4)
        {
            byte a = px[i + 3];
            if (a != 0) anyAlpha = true;
            if (px[i] > a || px[i + 1] > a || px[i + 2] > a) straight = true;
        }
        for (int i = 0; i < px.Length; i += 4)
        {
            if (!anyAlpha) { px[i + 3] = 255; continue; }    // 整张没有透明度：当作不透明
            if (!straight) continue;
            int a = px[i + 3];
            px[i] = (byte)(px[i] * a / 255); px[i + 1] = (byte)(px[i + 1] * a / 255); px[i + 2] = (byte)(px[i + 2] * a / 255);
        }
        using var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        Marshal.Copy(px, 0, bmp.GetPixels(), px.Length);
        return SKImage.FromBitmap(bmp);
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out nint phbm);
    }

    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public nint bmBits; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    static extern int SHCreateItemFromParsingName(string path, nint pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object? ppv);
    [DllImport("gdi32.dll")] static extern int GetObjectW(nint h, int size, out BITMAP bm);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint h);
}
