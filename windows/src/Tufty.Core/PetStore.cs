using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using SkiaSharp;
using Tufty.Core.Json;

namespace Tufty.Core;

/// 多桌宠存储。照着 Mac 版 Sources/PetCore/PetStore.swift 翻的，文件夹结构和文件格式完全一样：
///
///     <root>/
///     ├── settings.json
///     ├── default-chat.json、default-lines.json      ← 默认团子（没有档案）的聊天记录、台词本
///     └── pets/<UUID 大写>/profile.json, stats.json, chat.json, lines.json, edits.json, head.png, body.png, source.img
///
/// 和 Mac 版不一样的地方：
/// - 默认位置是 %LOCALAPPDATA%\Tufty（Mac 是 ~/Library/Application Support/Tufty）
/// - 没有「旧版单桌宠迁移」和「DeskPet 改名搬家」：那是 Mac 1.0 之前的老数据，Windows 版没有过
/// - 删掉的桌宠放进回收站（Mac 是废纸篓）
public sealed class PetStore
{
    public string Root { get; }

    public PetStore(string root)
    {
        Root = Path.GetFullPath(root);
        Directory.CreateDirectory(PetsDir);
    }

    public const string FolderName = "Tufty";

    /// 开发、测试用：指定数据文件夹（和 Mac 版同一个名字），不碰真的数据
    public const string DataDirVariable = "DESKPET_DATA_DIR";

    /// 默认位置 %LOCALAPPDATA%\Tufty；设了 DESKPET_DATA_DIR 就用它
    public static string DefaultRoot()
    {
        return ResolveRoot(Environment.GetEnvironmentVariable(DataDirVariable),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), FolderName));
    }

    internal static string ResolveRoot(string? custom, string production)
    {
        if (custom == null) return production;
        if (string.IsNullOrWhiteSpace(custom)) throw new ArgumentException(nameof(custom));
        string full = Path.GetFullPath(custom);
        string candidate = Path.TrimEndingDirectorySeparator(full) + Path.DirectorySeparatorChar;
        string real = Path.TrimEndingDirectorySeparator(Path.GetFullPath(production)) + Path.DirectorySeparatorChar;
        if (Path.GetPathRoot(full) == Path.TrimEndingDirectorySeparator(full) ||
            candidate.StartsWith(real, StringComparison.OrdinalIgnoreCase) ||
            real.StartsWith(candidate, StringComparison.OrdinalIgnoreCase))
            throw new IOException("测试目录不能与正式存档重叠");
        for (DirectoryInfo? d = new DirectoryInfo(Path.Combine(full, "pets")); d != null; d = d.Parent)
            if (d.LinkTarget != null) throw new IOException("测试目录不能经过链接");
        return full;
    }

    public static bool IsTestCopy => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(DataDirVariable));

    string PetsDir => Path.Combine(Root, "pets");
    string SettingsPath => Path.Combine(Root, "settings.json");
    string Dir(Guid id) => Path.Combine(PetsDir, Name(id));
    string FileOf(Guid id, string name) => Path.Combine(Dir(id), name);

    /// 文件夹名：UUID 大写（和 Mac 一样）
    public static string Name(Guid id) => id.ToString("D").ToUpperInvariant();

    // MARK: 设置

    string BackupPath => Path.Combine(Root, "settings.previous.json");
    public AppSettings LoadSettings() => !File.Exists(SettingsPath) ? new AppSettings() :
        Load(SettingsPath, AppSettings.From) ?? Load(BackupPath, AppSettings.From) ?? new AppSettings { PetsHidden = true };

    public void SaveSettings(AppSettings s)
    {
        if (File.Exists(SettingsPath))
        {
            string path = Load(SettingsPath, AppSettings.From) != null ? BackupPath :
                Path.Combine(Root, $"settings.invalid-{Guid.NewGuid():N}.json");
            WriteAtomic(path, File.ReadAllBytes(SettingsPath));
        }
        WriteAtomic(SettingsPath, s.ToJson());
    }

    // MARK: 桌宠

    /// 所有桌宠，按创建时间排序；读不了的档案直接跳过
    public List<PetProfile> ListPets()
    {
        if (!Directory.Exists(PetsDir)) return [];
        return Directory.GetDirectories(PetsDir)
            .Select(d => Load(Path.Combine(d, "profile.json"), PetProfile.From))
            .OfType<PetProfile>()
            .OrderBy(p => p.CreatedAt).ThenBy(p => Name(p.Id), StringComparer.Ordinal)
            .ToList();
    }

    public PetProfile? Profile(Guid id) => Load(FileOf(id, "profile.json"), PetProfile.From);

    public void SaveProfile(PetProfile p)
    {
        Directory.CreateDirectory(Dir(p.Id));
        WriteAtomic(FileOf(p.Id, "profile.json"), p.ToJson());
    }

    public PetAssets? LoadAssets(PetProfile p)
    {
        var h = LoadImage(FileOf(p.Id, "head.png"));
        var b = LoadImage(FileOf(p.Id, "body.png"));
        if (h == null || b == null) { h?.Dispose(); b?.Dispose(); return null; }
        return new PetAssets(h, b, p.Shirt, p.Skin, p.HasFace);
    }

    /// 属性；没存过（或读不了）就是 null
    public PetStats? LoadStats(Guid id) => Load(FileOf(id, "stats.json"), PetStats.From);

    public void SaveStats(Guid id, PetStats s)
    {
        if (!Directory.Exists(Dir(id))) return;   // 已经删掉了就不再写
        WriteAtomic(FileOf(id, "stats.json"), s.ToJson());
    }

    // MARK: 聊天记录（每只一个文件；默认团子没有档案，存在根目录）

    string ChatPath(Guid? id) => id is { } g ? FileOf(g, "chat.json") : Path.Combine(Root, "default-chat.json");

    public ChatLog LoadChat(Guid? id) => Load(ChatPath(id), ChatLog.From) ?? new ChatLog();

    public void SaveChat(Guid? id, ChatLog log)
    {
        if (id is { } g && !Directory.Exists(Dir(g))) return;
        WriteAtomic(ChatPath(id), log.ToJson());
    }

    /// 全部聊天记录一共几句
    public int ChatCount() => ListPets().Aggregate(LoadChat(null).Count, (n, p) => n + LoadChat(p.Id).Count);

    /// 清空全部聊天记录
    public void DeleteAllChats()
    {
        TryDelete(ChatPath(null));
        foreach (var p in ListPets()) TryDelete(ChatPath(p.Id));
    }

    // MARK: 台词本（每只一个文件；默认团子存在根目录）

    string BookPath(Guid? id) => id is { } g ? FileOf(g, "lines.json") : Path.Combine(Root, "default-lines.json");

    public LineBook? LoadBook(Guid? id) => Load(BookPath(id), LineBook.From);

    public void SaveBook(Guid? id, LineBook b)
    {
        if (id is { } g && !Directory.Exists(Dir(g))) return;
        WriteAtomic(BookPath(id), b.ToJson());
    }

    // MARK: 新建、换素材、删除

    /// 新建一只：写图片、复制原图、写档案
    public PetProfile CreatePet(string name, PetStyle style, PetAssets assets, int? algo, string? sourcePhoto,
                                PetPersonality? personality = null, CutoutEdits? edits = null, DateTimeOffset? createdAt = null)
    {
        var p = new PetProfile
        {
            Name = name, Style = style, Shirt = assets.Shirt, Skin = assets.Skin, HasFace = assets.HasFace, Algo = algo,
            // 取整到秒：JSON 里的时间只精确到秒，这样存进去和读出来完全一样
            CreatedAt = SwiftJson.Seconds(createdAt ?? DateTimeOffset.UtcNow),
            Personality = personality,
        };
        Directory.CreateDirectory(Dir(p.Id));
        try
        {
            WriteImages(assets, p.Id);
            if (sourcePhoto != null) CopyReplacing(sourcePhoto, FileOf(p.Id, "source.img"));
            if (edits != null) SaveEdits(p.Id, edits);
            SaveProfile(p);
            return p;
        }
        catch
        {
            Directory.Delete(Dir(p.Id), recursive: true);
            throw;
        }
    }

    // MARK: 桌宠包

    /// 把一只做成桌宠包。素材读不到就是 null
    public PetPack? MakePack(Guid id, bool withPersona, string note, DateTimeOffset? now = null)
    {
        if (Profile(id) is not { } p) return null;
        try
        {
            return PetPack.Make(p, File.ReadAllBytes(FileOf(id, "head.png")), File.ReadAllBytes(FileOf(id, "body.png")), withPersona, note, now);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// 导入桌宠包：新建一只（新的 id，记下最早那只的 id）。图片解出来重新存一遍（只留像素）。
    /// 不放到桌面上，由 App 决定
    public PetProfile ImportPet(PetPack pack, DateTimeOffset? now = null)
    {
        var a = pack.Assets() ?? throw new PetPack.ReadException(PetPack.ReadError.BadImage);
        var p = pack.Profile(now: now);
        Directory.CreateDirectory(Dir(p.Id));
        try
        {
            WriteImages(a, p.Id);
            var back = LoadAssets(p) ?? throw new IOException("图片写进去读不回来");
            back.Head.Dispose(); back.Body.Dispose();
            SaveProfile(p);
        }
        catch
        {
            Directory.Delete(Dir(p.Id), recursive: true);   // 半截的不留
            throw;
        }
        finally { a.Head.Dispose(); a.Body.Dispose(); }
        return p;
    }

    /// 已经有的同一只（自己做的那只，或者以前从同一只导入的）
    public List<PetProfile> SamePets(Guid origin) => ListPets().Where(p => p.Id == origin || p.Origin == origin).ToList();

    /// 重新抠图后替换素材
    public PetProfile UpdateAssets(Guid id, PetAssets assets, int? algo, CutoutEdits? edits = null)
    {
        var p = Profile(id) ?? throw new FileNotFoundException("没有这只桌宠", FileOf(id, "profile.json"));
        // 所有新内容先编码成功，再逐个原子替换。后续失败时倒序恢复已替换的文件。
        p.Shirt = assets.Shirt; p.Skin = assets.Skin; p.HasFace = assets.HasFace; p.Algo = algo;
        var changes = new List<(string Name, byte[]? Data)>
        {
            ("head.png", EncodePng(assets.Head)), ("body.png", EncodePng(assets.Body)),
            ("profile.json", SwiftJson.WriteBytes(p.ToJson()))
        };
        if (edits != null) changes.Add(("edits.json", edits.IsEmpty ? null : SwiftJson.WriteBytes(edits.ToJson())));
        var rollback = new Stack<(string Path, byte[]? Data)>();
        static void Apply(string path, byte[]? data)
        {
            if (data == null) File.Delete(path);
            else WriteAtomic(path, data);
        }
        try
        {
            foreach (var (name, data) in changes)
            {
                string path = FileOf(id, name);
                if (Directory.Exists(path)) throw new IOException(name);
                byte[]? old = File.Exists(path) ? File.ReadAllBytes(path) : null;
                Apply(path, data);
                rollback.Push((path, old));
            }
        }
        catch
        {
            foreach (var entry in rollback) Apply(entry.Path, entry.Data);
            throw;
        }
        return p;
    }

    /// 手动修图记录。没修过 = 空
    public CutoutEdits LoadEdits(Guid id) => Load(FileOf(id, "edits.json"), CutoutEdits.From) ?? new CutoutEdits();

    /// 存修图记录；空的就删掉文件
    public void SaveEdits(Guid id, CutoutEdits e)
    {
        if (!Directory.Exists(Dir(id))) return;
        string path = FileOf(id, "edits.json");
        if (e.IsEmpty) { if (File.Exists(path)) File.Delete(path); }
        else WriteAtomic(path, e.ToJson());
    }

    /// 本机保存的原图（没有就是 null）
    public string? SourcePhotoPath(Guid id)
    {
        string p = FileOf(id, "source.img");
        return File.Exists(p) ? p : null;
    }

    /// 新桌宠的默认名字：按第几只起「桌宠 N」；这个号已经有了就往后找
    public static string NextDefaultName(IReadOnlyCollection<string> taken)
    {
        int n = taken.Count + 1;
        static string Name(int n) => Text.One("pet.defaultName", ("个数", $"{n}"));
        while (taken.Contains(Name(n))) n++;
        return Name(n);
    }

    /// 删除一只（同时从桌面上拿走）。默认放进回收站（可以找回）
    public void DeletePet(Guid id, bool toRecycleBin = true)
    {
        string dir = Dir(id);
        if (Directory.Exists(dir))
        {
            if (toRecycleBin) RecycleBin.Send(dir);
            else Directory.Delete(dir, recursive: true);
        }
        var s = LoadSettings();
        if (s.ActivePetIDs.Remove(id)) SaveSettings(s);
    }

    // MARK: 工具

    void WriteImages(PetAssets a, Guid id)
    {
        WritePng(a.Head, FileOf(id, "head.png"));
        WritePng(a.Body, FileOf(id, "body.png"));
    }

    public static void WritePng(SKImage img, string path) => WriteAtomic(path, EncodePng(img));

    static byte[] EncodePng(SKImage img)
    {
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data?.ToArray() ?? throw new IOException("PNG");
    }

    public static SKImage? LoadImage(string path)
    {
        if (!File.Exists(path)) return null;
        try { return SKImage.FromEncodedData(path); } catch (IOException) { return null; }
    }

    static void CopyReplacing(string src, string dst)
    {
        if (string.Equals(Path.GetFullPath(src), Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase)) return;
        File.Copy(src, dst, overwrite: true);
    }

    static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// 读一个 JSON 文件；没有、坏了、格式不对都是 null（和 Mac 版的 try? 一样）
    static T? Load<T>(string path, Func<JsonNode, T> from) where T : class
    {
        byte[] data;
        try { data = File.ReadAllBytes(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        if (SwiftJson.Parse(data) is not { } node) return null;
        try { return from(node); } catch (SwiftJson.DecodeException) { return null; }
    }

    static void WriteAtomic(string path, JsonNode node) => WriteAtomic(path, SwiftJson.WriteBytes(node));

    /// 先写到旁边的临时文件，写完整了再换过去（中途断电不会只剩半个文件；和 Mac 的 .atomic 一样）
    static void WriteAtomic(string path, byte[] data)
    {
        string temp = Path.Combine(Path.GetDirectoryName(path)!, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temp, data);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}

/// 放进回收站（Windows 自带的「删除」，可以从回收站还原）
/// 放进回收站（能从回收站拿回来）
public static class RecycleBin
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCTW
    {
        public nint hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        public int fAnyOperationsAborted;
        public nint hNameMappings;
        public string? lpszProgressTitle;
    }

    const uint FO_DELETE = 3;
    const ushort FOF_SILENT = 0x4, FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_NOERRORUI = 0x400;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHFileOperationW(ref SHFILEOPSTRUCTW op);

    public static void Send(string path)
    {
        var op = new SHFILEOPSTRUCTW
        {
            wFunc = FO_DELETE,
            pFrom = Path.GetFullPath(path) + "\0\0",   // 要两个 \0 结尾
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI,
        };
        int r = SHFileOperationW(ref op);
        if (r != 0 || op.fAnyOperationsAborted != 0) throw new IOException($"放进回收站没成功（{r}）：{path}");
    }
}
