using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;
using Tufty.Core;
using Tufty.UI;

namespace Tufty.App;

// 分享（和 Mac 版 DeskPetApp/Share.swift 一样）：把一只存成桌宠包（存成文件 / 复制文件去聊天窗口粘贴），导入朋友发来的。
// 界面在 Tufty.UI/SharePage.cs；这里做文件读写、对话框、导入后放上桌面
sealed partial class TuftyApp
{
    /// 打开了、还没确认的桌宠包（只留最新的一个）
    readonly Dictionary<Guid, PetPack> pendingPacks = [];

    void PerformShare(PetAction action)
    {
        switch (action)
        {
            case PetAction.Share s:
                if (Store.Profile(s.Id) is not { } p) return;
                ShowPets(s.Id, focus: !PetStore.IsTestCopy);
                PetsModel.StartShare(s.Id, p.Persona is { } persona && PetPack.SharedPersona(persona) != null);
                break;
            case PetAction.SavePack sp:
                SavePack(sp.Id, sp.Note, sp.Persona);
                break;
            case PetAction.CopyPack cp:
                CopyPack(cp.Id, cp.Note, cp.Persona);
                break;
            case PetAction.ImportPack:
                ChooseImport();
                break;
            case PetAction.ImportFile f:
                OpenPack(f.Path);
                break;
            case PetAction.ConfirmImport ci:
                ConfirmImport(ci.Draft, ci.Consented);
                break;
            case PetAction.RevealFile r:
                Reveal(r.Path);
                break;
        }
    }

    // MARK: 发出去

    /// 写一个桌宠包到 path
    public void WritePack(Guid id, string note, bool persona, string path)
    {
        var pack = Store.MakePack(id, persona, note) ?? throw new FileNotFoundException();
        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, pack.Encoded());
        File.Move(tmp, path, overwrite: true);
    }

    /// 「复制文件」用的文件：写到临时文件夹（每次一个新的子文件夹，文件名就是桌宠的名字）。
    /// 只清掉一天以前的：上一份可能还在剪贴板里没粘贴（Mac 审计加的）；测试副本用另一个文件夹
    public string? PackFile(Guid id, string note, bool persona)
    {
        if (Store.Profile(id) is not { } p) return null;
        var root = Path.Combine(Path.GetTempPath(), PetStore.IsTestCopy ? "Tufty-share-tests" : "Tufty-share");
        try
        {
            if (Directory.Exists(root))
                foreach (var old in new DirectoryInfo(root).EnumerateDirectories())
                    if (Guid.TryParseExact(old.Name, "N", out _) && old.CreationTimeUtc < DateTime.UtcNow.AddDays(-1)) old.Delete(recursive: true);
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
        var dir = Path.Combine(root, Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, ShareRules.FileName(p.Name));
            WritePack(id, note, persona, path);
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            PetsModel.SetNotice(new Notice(Text.One("app.share.make_failed", ("原因", e.Message)), IsError: true));
            return null;
        }
    }

    /// 复制成文件：到微信、QQ 的聊天窗口里粘贴（Ctrl+V）就能发出去（Mac 上是系统的分享菜单）
    void CopyPack(Guid id, string note, bool persona)
    {
        if (PackFile(id, note, persona) is not { } path) return;
        try
        {
            if (TestClipboard != null) TestClipboard(path);
            else System.Windows.Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection { path });
        }
        catch (System.Runtime.InteropServices.ExternalException e)
        {
            PetsModel.SetNotice(new Notice(Text.One("app.share.make_failed", ("原因", e.Message)), IsError: true));
            return;
        }
        LastPackFile = path;
        PetsModel.CancelShare();
        PetsModel.SetNotice(new Notice(Text.One("win.app.share.copied"), Reveal: path));
    }

    /// 自测：剪贴板不空时（里面是你的东西）不去动它，换成这个
    public Action<string>? TestClipboard;

    /// 最近一次「复制文件」写的文件（自测用）
    public string? LastPackFile { get; private set; }

    /// 自测：存盘对话框换成直接给路径（不弹窗）
    public Func<string, string?>? TestSavePath;

    /// 存成文件：弹存盘对话框（挂在「我的桌宠」窗口上）
    void SavePack(Guid id, string note, bool persona)
    {
        if (Store.Profile(id) is not { } p) return;
        string? path;
        if (TestSavePath != null) path = TestSavePath(ShareRules.FileName(p.Name));
        else
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = Text.One("app.share.save.title"),
                FileName = ShareRules.FileName(p.Name),
                DefaultExt = "." + PetPack.FileExtension,
                Filter = $"{Text.One("win.app.share.filter")} (*.{PetPack.FileExtension})|*.{PetPack.FileExtension}",
                AddExtension = true,
                OverwritePrompt = true,
            };
            path = dlg.ShowDialog(PetsWin.Window) == true ? dlg.FileName : null;
        }
        if (path == null) return;
        try
        {
            WritePack(id, note, persona, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            PetsModel.SetNotice(new Notice(Text.One("app.share.save.failed", ("原因", e.Message)), IsError: true));
            return;
        }
        PetsModel.CancelShare();
        PetsModel.SetNotice(new Notice(Text.One("app.share.save.done", ("文件名", Path.GetFileName(path))), Reveal: path));
    }

    static void Reveal(string path)
    {
        if (!File.Exists(path)) return;
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false }); }
        catch (Exception) { }
    }

    // MARK: 收进来

    /// 「导入…」：选一个桌宠包
    void ChooseImport()
    {
        if (!PetsWin.IsShown) ShowPets(null, focus: !PetStore.IsTestCopy);
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Text.One("app.share.import.title"),
            Filter = $"{Text.One("win.app.share.filter")} (*.{PetPack.FileExtension};*.{PetPack.OldFileExtension})|*.{PetPack.FileExtension};*.{PetPack.OldFileExtension}",
            Multiselect = false,
        };
        if (dlg.ShowDialog(PetsWin.Window) == true) OpenPack(dlg.FileName);
    }

    /// 打开一个桌宠包（双击、拖进来、选的）：读出来、检查，弹确认卡片。坏的说明原因，什么都不导入
    public void OpenPack(string path)
    {
        if (!PetsWin.IsShown) ShowPets(null, focus: !PetStore.IsTestCopy);
        PetPack pack;
        try
        {
            pack = PetPack.Read(path);
        }
        catch (Exception e) when (e is PetPack.ReadException or IOException or UnauthorizedAccessException)
        {
            PetsModel.CancelImport();
            string why = e is PetPack.ReadException ? e.Message : e is FileNotFoundException ? PetPack.MessageFor(PetPack.ReadError.NotAPack) : e.Message;
            PetsModel.SetNotice(new Notice(Text.One("app.share.import.bad_file", ("文件名", Path.GetFileName(path)), ("原因", why)), IsError: true));
            return;
        }
        var id = Guid.NewGuid();
        pendingPacks.Clear();
        pendingPacks[id] = pack;
        var same = Store.SamePets(pack.Origin).Select(p => p.Name).ToList();
        PetsModel.ShowImport(new ImportDraft(id, pack.Name, pack.Summary, pack.Note, pack.Contents, Png(pack.Head), same, Path.GetFileName(path)));
    }

    /// 确认卡片上的头像：直接用包里的图
    static BitmapSource? Png(byte[] data)
    {
        try
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.StreamSource = new MemoryStream(data);
            b.DecodePixelWidth = 256;
            b.EndInit();
            b.Freeze();
            return b;
        }
        catch (Exception) { return null; }
    }

    /// 确认导入：要勾了「照片里的人同意」。导入后放上桌面、打开它的详情
    public PetProfile? ConfirmImport(Guid draft, bool consented)
    {
        if (!consented || !pendingPacks.TryGetValue(draft, out var pack)) return null;
        PetProfile p;
        try
        {
            p = Store.ImportPet(pack);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or PetPack.ReadException)
        {
            PetsModel.SetNotice(new Notice(Text.One("app.share.import.failed", ("原因", e.Message)), IsError: true));
            return null;
        }
        pendingPacks.Clear();
        PetsModel.CancelImport();
        WelcomeImported(p);
        RefreshUI();
        PetsModel.Open(p.Id);
        PetsModel.SetNotice(new Notice(Text.One("app.share.import.done", ("名字", p.Name))));
        return p;
    }

    /// 新来的一只：大家先叫出来，默认团子让位，它从屏幕上方掉下来、高兴一下、打个招呼
    void WelcomeImported(PetProfile p)
    {
        SetPetsHidden(false);
        if (Stage.Actor(null) is { } tuanzi) Stage.Remove(tuanzi);
        var a = Put(p, dropIn: true);
        SaveDesk();
        a.Celebrate();
        a.Say(Text.One("app.say.imported", ("名字", p.Name)), 4);
    }
}
