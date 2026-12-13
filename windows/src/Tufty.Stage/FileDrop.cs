using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Tufty.Stage;

/// 能接拖进来的文件的（桌宠）：文件悬在身上 / 拿开、放下
public interface IFileDrops
{
    void FileHover(bool on);
    void FilesDropped(IReadOnlyList<string> paths);
}

/// 让一个窗口能接住从文件资源管理器拖来的文件（系统的 OLE 拖放）。
/// 透明的像素系统本来就当作不在窗口上，所以只有拖到桌宠身上才算
sealed class FileDropTarget : FileDropTarget.IDropTarget
{
    [ComImport, Guid("00000122-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDropTarget
    {
        [PreserveSig] int DragEnter(IDataObject data, int keys, long pt, ref int effect);
        [PreserveSig] int DragOver(int keys, long pt, ref int effect);
        [PreserveSig] int DragLeave();
        [PreserveSig] int Drop(IDataObject data, int keys, long pt, ref int effect);
    }

    const int DROPEFFECT_NONE = 0, DROPEFFECT_MOVE = 2;
    const short CF_HDROP = 15;

    readonly IFileDrops owner;
    bool hasFiles, hovering;

    FileDropTarget(IFileDrops owner) => this.owner = owner;

    /// 注册到窗口上。成功返回 true（自测看这个）
    public static bool Register(nint hwnd, IFileDrops owner)
    {
        OleInitialize(0);                     // 同一个线程多次调用没关系（返回 S_FALSE）
        return RegisterDragDrop(hwnd, new FileDropTarget(owner)) == 0;
    }

    public static void Revoke(nint hwnd) => RevokeDragDrop(hwnd);

    int IDropTarget.DragEnter(IDataObject data, int keys, long pt, ref int effect)
    {
        hasFiles = Paths(data, peek: true).Count > 0;
        effect = hasFiles ? DROPEFFECT_MOVE : DROPEFFECT_NONE;
        if (hasFiles && !hovering) { hovering = true; owner.FileHover(true); }
        return 0;
    }

    int IDropTarget.DragOver(int keys, long pt, ref int effect)
    {
        effect = hasFiles ? DROPEFFECT_MOVE : DROPEFFECT_NONE;
        return 0;
    }

    int IDropTarget.DragLeave()
    {
        if (hovering) { hovering = false; owner.FileHover(false); }
        hasFiles = false;
        return 0;
    }

    int IDropTarget.Drop(IDataObject data, int keys, long pt, ref int effect)
    {
        hovering = false;
        var paths = Paths(data, peek: false);
        effect = paths.Count > 0 ? DROPEFFECT_MOVE : DROPEFFECT_NONE;
        if (paths.Count > 0) owner.FilesDropped(paths);
        else owner.FileHover(false);
        return 0;
    }

    /// 拖的东西里的文件路径（不是文件 = 空）
    static List<string> Paths(IDataObject data, bool peek)
    {
        var list = new List<string>();
        var fmt = new FORMATETC { cfFormat = CF_HDROP, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_HGLOBAL };
        try
        {
            if (data.QueryGetData(ref fmt) != 0) return list;
            if (peek) { list.Add(""); return list; }   // 只看有没有，不读
            data.GetData(ref fmt, out var med);
            try
            {
                uint n = DragQueryFileW(med.unionmember, 0xFFFFFFFF, null, 0);
                for (uint i = 0; i < n; i++)
                {
                    uint len = DragQueryFileW(med.unionmember, i, null, 0);
                    var buf = new char[len + 1];
                    DragQueryFileW(med.unionmember, i, buf, len + 1);
                    list.Add(new string(buf, 0, (int)len));
                }
            }
            finally { ReleaseStgMedium(ref med); }
        }
        catch (COMException) { list.Clear(); }
        return list;
    }

    [DllImport("ole32.dll")] static extern int OleInitialize(nint reserved);
    [DllImport("ole32.dll")] static extern int RegisterDragDrop(nint hwnd, IDropTarget target);
    [DllImport("ole32.dll")] static extern int RevokeDragDrop(nint hwnd);
    [DllImport("ole32.dll")] static extern void ReleaseStgMedium(ref STGMEDIUM med);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint DragQueryFileW(nint hDrop, uint index, char[]? file, uint size);
}
