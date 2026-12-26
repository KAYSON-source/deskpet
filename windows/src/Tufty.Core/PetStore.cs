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

    /// 真的数据在哪（%LOCALAPPDATA%\Tufty）
    public static string RealRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), FolderName);

    /// 默认位置 %LOCALAPPDATA%\Tufty；设了 DESKPET_DATA_DIR 就用它（不安全的测试位置会抛 UnsafeTestLocation）
    public static string DefaultRoot() => Resolve(Environment.GetEnvironmentVariable(DataDirVariable), RealRoot, PackagesDir);

    /// 装成 App 包的那些（商店装的 Tufty 的数据就在这下面）
    static string PackagesDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");

    public sealed class UnsafeTestLocation(string why) : Exception(why);

    /// 测试副本放哪（Mac 审计加的规矩）：空的、就是真的数据、在真的数据里面、把真的数据包在里面、
    /// 绕个链接指回真的数据、pets 里有链接的，都不行——自测会改数据，不能碰到你真的桌宠
    public static string Resolve(string? custom, string real, params string[] alsoForbidden)
    {
        if (custom == null) return Path.GetFullPath(real);
        if (string.IsNullOrWhiteSpace(custom)) throw new UnsafeTestLocation($"{DataDirVariable} 是空的");
        string root = Path.GetFullPath(custom.Trim());
        string pets = Path.Combine(root, "pets");
        if (Directory.Exists(pets))
            foreach (var e in new DirectoryInfo(pets).EnumerateFileSystemInfos())
                if (e.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new UnsafeTestLocation($"{pets} 里有链接：{e.Name}");
        foreach (var bad in alsoForbidden.Prepend(real))
        {
            string b = Canonical(bad);
            foreach (var item in new[] { root, pets })
            {
                string c = Canonical(item);
                if (c.StartsWith(b, StringComparison.OrdinalIgnoreCase) || b.StartsWith(c, StringComparison.OrdinalIgnoreCase))
                    throw new UnsafeTestLocation($"{custom} 碰到了真的数据（{bad}）");
            }
        }
        return root;
    }

    /// 真实路径（链接、连接点都解开；还没建的那几层接在后面），小写，以 \ 结尾
    static string Canonical(string path)
    {
        string p = Path.GetFullPath(path).TrimEnd('\\');
        var tail = new Stack<string>();
        while (!Directory.Exists(p) && !File.Exists(p) && Path.GetDirectoryName(p) is { } up)
        {
            tail.Push(Path.GetFileName(p));
            p = up;
        }
        if (p.EndsWith(':')) p += "\\";   // 盘符本身（C: 是「C 盘的当前文件夹」，C:\ 才是根）
        string head = FinalPath(p) ?? p;
        foreach (var t in tail) head = Path.Combine(head, t);
        return head.TrimEnd('\\').ToLowerInvariant() + "\\";
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern nint CreateFileW(string name, uint access, uint share, nint sec, uint disposition, uint flags, nint template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetFinalPathNameByHandleW(nint file, char[] path, uint len, uint flags);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(nint h);

    static string? FinalPath(string path)
    {
        const uint OPEN_EXISTING = 3, FILE_FLAG_BACKUP_SEMANTICS = 0x02000000, SHARE_ALL = 7;
        nint h = CreateFileW(path, 0, SHARE_ALL, 0, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, 0);
        if (h == -1) return null;
        try
        {
            var buf = new char[1024];
            uint n = GetFinalPathNameByHandleW(h, buf, (uint)buf.Length, 0);
            if (n == 0 || n >= buf.Length) return null;
            string r = new(buf, 0, (int)n);
            if (r.StartsWith(@"\\?\UNC\")) r = @"\\" + r[8..];
            else if (r.StartsWith(@"\\?\")) r = r[4..];
            return r;
        }
        finally { CloseHandle(h); }
    }

    /// 用的是测试副本（不碰真的数据、全局快捷键）
    public static bool IsTestCopy => Environment.GetEnvironmentVariable(DataDirVariable) != null;

    string PetsDir => Path.Combine(Root, "pets");
    string SettingsPath => Path.Combine(Root, "settings.json");
    string Dir(Guid id) => Path.Combine(PetsDir, Name(id));
    string FileOf(Guid id, string name) => Path.Combine(Dir(id), name);

    /// 文件夹名：UUID 大写（和 Mac 一样）
    public static string Name(Guid id) => id.ToString("D").ToUpperInvariant();

    // MARK: 设置

    string PreviousSettingsPath => Path.Combine(Root, "settings.previous.json");

    /// 没有 → 默认的；坏了 → 用上一份好的；两份都坏了 → 默认的，但先把桌宠藏起来（和 Mac 一样）
    public AppSettings LoadSettings()
    {
        if (!File.Exists(SettingsPath)) return new AppSettings();
        return Load(SettingsPath, AppSettings.From) ?? Load(PreviousSettingsPath, AppSettings.From) ?? new AppSettings { PetsHidden = true };
    }

    /// 存之前把原来那份留一下：好的放 settings.previous.json，坏的另起名字留着（不覆盖掉，方便查）
    public void SaveSettings(AppSettings s)
    {
        byte[] data = SwiftJson.WriteBytes(s.ToJson());
        if (File.Exists(SettingsPath))
        {
            byte[] old = File.ReadAllBytes(SettingsPath);
            if (old.AsSpan().SequenceEqual(data)) return;
            bool valid = Load(SettingsPath, AppSettings.From) != null;
            WriteAtomic(valid ? PreviousSettingsPath : Path.Combine(Root, $"settings.invalid-{Guid.NewGuid().ToString("D").ToUpperInvariant()}.json"), old);
        }
        WriteAtomic(SettingsPath, data);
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

    /// 清空全部聊天记录。返回没删掉的有几处（链接、删不掉的；Mac 审计加的，界面上要告诉你）
    public int DeleteAllChats()
    {
        int failures = 0;
        var files = new List<string> { ChatPath(null) };
        try
        {
            foreach (var d in new DirectoryInfo(PetsDir).EnumerateDirectories())
            {
                if (!Guid.TryParse(d.Name, out _)) continue;
                if (d.Attributes.HasFlag(FileAttributes.ReparsePoint)) { failures++; continue; }
                files.Add(Path.Combine(d.FullName, "chat.json"));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failures++; }
        foreach (var f in files)
        {
            var info = new FileInfo(f);
            if (!info.Exists) { if (Directory.Exists(f)) failures++; continue; }
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint)) { failures++; continue; }
            try { info.Delete(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failures++; }
        }
        return failures;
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
                                PetPersonality? personality = null, CutoutEdits? edits = null, DateTimeOffset? createdAt = null, Guid? id = null)
    {
        var p = new PetProfile
        {
            Id = id ?? Guid.NewGuid(),
            Name = name, Style = style, Shirt = assets.Shirt, Skin = assets.Skin, HasFace = assets.HasFace, Algo = algo,
            // 取整到秒：JSON 里的时间只精确到秒，这样存进去和读出来完全一样
            CreatedAt = SwiftJson.Seconds(createdAt ?? DateTimeOffset.UtcNow),
            Personality = personality,
        };
        Publish(p, assets, sourcePhoto, edits);
        return p;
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
        try { Publish(p, a); }
        finally { a.Head.Dispose(); a.Body.Dispose(); }
        return p;
    }

    /// 已经有的同一只（自己做的那只，或者以前从同一只导入的）
    public List<PetProfile> SamePets(Guid origin) => ListPets().Where(p => p.Id == origin || p.Origin == origin).ToList();

    /// 重新抠图（修图）后替换素材；edits 给了就一起换。要么全换成功，要么一点不变
    public PetProfile UpdateAssets(Guid id, PetAssets assets, int? algo, CutoutEdits? edits = null)
    {
        var p = Profile(id) ?? throw new FileNotFoundException("没有这只桌宠", FileOf(id, "profile.json"));
        p.Shirt = assets.Shirt; p.Skin = assets.Skin; p.HasFace = assets.HasFace; p.Algo = algo;
        Publish(p, assets, edits: edits, replacing: true);
        return p;
    }

    /// 手动修图记录。没修过 = 空
    public CutoutEdits LoadEdits(Guid id) => ReadEdits(id) ?? new CutoutEdits();

    /// 自动升级时必须区分「从未修图」和「修图文件不可读」。
    public CutoutEdits? ReadEdits(Guid id)
    {
        string path = FileOf(id, "edits.json");
        try { _ = File.GetAttributes(path); }
        catch (FileNotFoundException) { return new CutoutEdits(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        return Load(path, CutoutEdits.From);
    }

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
            // 换素材时没删干净的旧的一份先清掉，免得下次启动把删掉的桌宠又找回来
            foreach (var old in ReplacedCopies(id)) TryDelete(old);
            if (toRecycleBin) RecycleBin.Send(dir);
            else Directory.Delete(dir, recursive: true);
        }
        var s = LoadSettings();
        if (s.ActivePetIDs.Remove(id)) SaveSettings(s);
    }

    // MARK: 中断后找回

    /// 换素材的最后一步是「原来的挪开、新的挪进来」。正好在这中间断电或崩溃，pets 里就没有这只了，
    /// 原来那份还完整地留在 .replaced-*。把它放回去；pets 里已经有完整一份的，留下的旧的一份删掉。
    /// 读不全的不动，留着方便查。
    /// 只能在启动时、确定没有别的 Tufty 在用这份数据以后调：正在换素材时也有 .replaced-*。
    /// 返回找回了几只
    public int RecoverReplaced()
    {
        int recovered = 0;
        // 同一只有好几份：最近换下来的那份排前面，先放回去
        foreach (var (old, id) in ReplacedCopies().OrderByDescending(c => c.SavedAt).Select(c => (c.Path, c.Id)).ToList())
        {
            string target = Dir(id);
            if (Directory.Exists(target))
            {
                if (IsComplete(target, id)) TryDelete(old);
                continue;
            }
            if (File.Exists(target) || !IsComplete(old, id)) continue;
            try { Directory.Move(old, target); recovered++; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // 这次挪不动，下次启动再试
        }
        return recovered;
    }

    const string ReplacedPrefix = ".replaced-";

    /// 换下来还没删掉的那些：在哪、是哪一只、什么时候存的。认不出是哪一只的、链接都跳过
    List<(string Path, Guid Id, DateTime SavedAt)> ReplacedCopies()
    {
        var found = new List<(string, Guid, DateTime)>();
        try
        {
            foreach (var d in new DirectoryInfo(Root).EnumerateDirectories(ReplacedPrefix + "*"))
            {
                if (d.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                string profile = Path.Combine(d.FullName, "profile.json");
                if (Load(profile, PetProfile.From) is { } p) found.Add((d.FullName, p.Id, File.GetLastWriteTimeUtc(profile)));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return found;
    }

    List<string> ReplacedCopies(Guid id) => ReplacedCopies().Where(c => c.Id == id).Select(c => c.Path).ToList();

    /// 档案对得上，两张图都在、都认得出是图片
    static bool IsComplete(string dir, Guid id)
    {
        if (Load(Path.Combine(dir, "profile.json"), PetProfile.From) is not { } p || p.Id != id) return false;
        using var head = LoadImage(Path.Combine(dir, "head.png"));
        using var body = LoadImage(Path.Combine(dir, "body.png"));
        return head != null && body != null;
    }

    static void TryDelete(string dir)
    {
        try { Directory.Delete(dir, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // MARK: 工具

    /// 一只桌宠的完整一份先在旁边的临时文件夹里写好、读回来核对，再换上去（Mac 审计加的）：
    /// 新建 = 整个挪过去；替换 = 原来的先挪开、新的挪进来、再删原来的。中途出错原来那份原样不动；
    /// 正好在两次挪动之间断电、崩溃，下次启动由 RecoverReplaced 放回去
    void Publish(PetProfile p, PetAssets assets, string? source = null, CutoutEdits? edits = null, bool replacing = false)
    {
        string target = Dir(p.Id);
        string temp = Path.Combine(Root, $".pending-{Guid.NewGuid():N}");
        try
        {
            if (replacing) CopyDir(target, temp);
            else Directory.CreateDirectory(temp);
            foreach (var (name, image) in new[] { ("head.png", assets.Head), ("body.png", assets.Body) })
            {
                string f = Path.Combine(temp, name);
                if (Directory.Exists(f)) throw new IOException($"{name} 不是文件");
                WritePng(image, f);
                using var back = LoadImage(f) ?? throw new IOException($"{name} 写进去读不回来");
                if (back.Width != image.Width || back.Height != image.Height) throw new IOException($"{name} 读回来大小不对");
            }
            if (source != null) File.WriteAllBytes(Path.Combine(temp, "source.img"), File.ReadAllBytes(source));
            if (edits != null)
            {
                string f = Path.Combine(temp, "edits.json");
                if (edits.IsEmpty) { if (File.Exists(f)) File.Delete(f); else if (Directory.Exists(f)) throw new IOException("edits.json 不是文件"); }
                else WriteAtomic(f, edits.ToJson());
            }
            WriteAtomic(Path.Combine(temp, "profile.json"), p.ToJson());
            if (!replacing) { Directory.Move(temp, target); return; }
            string old = Path.Combine(Root, $"{ReplacedPrefix}{Guid.NewGuid():N}");
            Directory.Move(target, old);
            try { Directory.Move(temp, target); }
            catch { Directory.Move(old, target); throw; }
            TryDelete(old);
        }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        foreach (var d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
    }

    public static void WritePng(SKImage img, string path)
    {
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        WriteAtomic(path, data.ToArray());
    }

    public static SKImage? LoadImage(string path)
    {
        if (!File.Exists(path)) return null;
        try { return SKImage.FromEncodedData(path); } catch (IOException) { return null; }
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
