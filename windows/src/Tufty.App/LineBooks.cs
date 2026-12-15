using Tufty.Core;
using Tufty.Stage;
using Tufty.UI;

namespace Tufty.App;

// 事件台词本（和 Mac 版 DeskPetApp/LineBooks.swift 一样）：开了「会说话」时，后台按人设给桌面上的每只写一本台词（每种事几句），
// 平时发生事件时大脑直接从里面挑。一次只写一只；3 天重写一次，人设、名字、性格、「带具体内容」变了马上重写；
// 写失败了 30 分钟后再试（改了 Key、模型、上限马上再试），一直写不成的旧台词本 7 天后不再用（退回内置台词）。
// 关掉「会说话」立刻不用；桌宠都藏起来时不写
sealed partial class TuftyApp
{
    /// 写失败了多久以后再试
    static readonly TimeSpan BookRetryAfter = TimeSpan.FromMinutes(30);
    readonly Dictionary<string, LineBook> books = [];
    readonly Dictionary<string, (DateTimeOffset At, string Why)> bookFailed = [];
    /// 设置页「现在重写」：这些不管新旧马上写
    readonly HashSet<string> bookForce = [];
    string? bookWriting;
    Task? bookTask;
    /// 设置变了以后什么时候再看（帧循环的时间；0 = 没有）
    double bookDue;
    double nextBookCheck = 15;
    /// 自测：不自己定时写（只写点了「现在重写」的）
    public bool BooksAuto = true;

    static string BookKey(PetActor a) => a.PetID?.ToString().ToUpperInvariant() ?? "default";

    string BookFingerprint(PetActor a) => LineBook.MakeFingerprint(a.Name, a.Personality, a.Persona, Settings.Voice.ShareDetails);

    /// 每帧看一眼：启动 15 秒后检查一次，之后每 10 分钟一次
    void BooksTick(double now)
    {
        if (bookDue > 0 && now >= bookDue) { bookDue = 0; RefreshBooks(); }
        if (now < nextBookCheck) return;
        nextBookCheck = now + 600;
        RefreshBooks();
    }

    /// 人设、名字、性格、设置变了：稍等一下（连着改好几处只算一次）再看要不要重写
    public void ScheduleBooks()
    {
        if (bookDue == 0) bookDue = Now + 1;
    }

    /// 把台词本装到这只身上（没开「会说话」、过期了就不装）
    void ApplyBook(PetActor a, DateTimeOffset now)
    {
        var key = BookKey(a);
        if (!books.ContainsKey(key) && Store.LoadBook(a.PetID) is { } b) books[key] = b;
        a.BookDetails = Settings.Voice.ShareDetails;
        a.LineBook = Settings.Voice.On && books.TryGetValue(key, out var have) && have.IsUsable(now) ? have : null;
    }

    public void ApplyBooks()
    {
        var now = DateTimeOffset.Now;
        foreach (var a in Stage.Actors) ApplyBook(a, now);
    }

    /// 看看谁的台词本该写了，一次写一只（写完接着看下一只）
    public void RefreshBooks()
    {
        var now = DateTimeOffset.Now;
        ApplyBooks();
        RefreshSettings();
        // 桌宠都藏起来了：用不上，先不写（不花这个钱）
        if (!Settings.Voice.On || bookTask != null || !(BooksAuto || bookForce.Count > 0) || Stage.IsConcealed) return;
        foreach (var a in Stage.Actors)
        {
            var key = BookKey(a);
            if (!bookForce.Contains(key))
            {
                if (!BooksAuto) continue;
                if (books.TryGetValue(key, out var b) && !b.NeedsRefresh(now, BookFingerprint(a))) continue;
                if (bookFailed.TryGetValue(key, out var f) && now - f.At < BookRetryAfter) continue;
            }
            WriteBook(a);
            return;
        }
    }

    /// 设置页「现在重写」：桌面上的每只都重写一遍
    public void RewriteBooks()
    {
        foreach (var a in Stage.Actors) bookForce.Add(BookKey(a));
        bookFailed.Clear();
        RefreshBooks();
    }

    void WriteBook(PetActor a)
    {
        var key = BookKey(a);
        bool details = Settings.Voice.ShareDetails;
        var fp = BookFingerprint(a);
        var system = LineBookPrompt.System(a.Name, a.Personality, a.Persona);
        var prompt = LineBookPrompt.Request(details);
        int bytes = System.Text.Encoding.UTF8.GetByteCount(system + prompt + LineBookPrompt.Schema);
        var (req, err) = ReserveVoice(bytes, book: true);
        if (req == null)
        {
            // 没 Key、到上限、本机模型不能用：这一轮谁都写不了，记下原因，过一会儿再试
            foreach (var x in Stage.Actors) bookFailed[BookKey(x)] = (DateTimeOffset.Now, err!.Why);
            bookForce.Clear();
            RefreshSettings();
            return;
        }
        var (engine, paid) = (req.Engine, req.Paid);
        var author = PetStore.IsTestCopy ? Text.One("app.voice.engine.fake")
            : paid is { } pm ? "Claude " + pm.Title() : Text.One("app.voice.engine.apple");
        var id = a.PetID;
        bookWriting = key;
        RefreshSettings();
        bookTask = Write();

        async Task Write()
        {
            LineBook? made = null;
            VoiceError? failed = null;
            var used = new VoiceUsage();
            try
            {
                var r = await engine.Write(system, prompt, LineBookPrompt.Schema);
                used = r.Usage;
                if (LineBook.Parse(r.Text, details) is { } lines) made = new LineBook(lines, DateTimeOffset.Now, fp, author);
                else failed = VoiceError.Server(0, Text.One("app.books.bad_format"));
            }
            catch (Exception ex)
            {
                failed = ex as VoiceError ?? VoiceError.Server(0, ex.Message);
            }
            finally { SettleVoice(req, used); }
            if (made != null)
            {
                try { Store.SaveBook(id, made); } catch (Exception) { }
                books[key] = made;
                bookFailed.Remove(key);
            }
            else bookFailed[key] = (DateTimeOffset.Now, failed!.Why);
            bookForce.Remove(key);
            bookWriting = null;
            bookTask = null;
            RefreshBooks();
        }
    }

    /// 自测：现在有没有在写
    public bool BookBusy => bookTask != null || bookDue > 0;

    /// 设置页里每只的台词本
    List<BookInfo> BookInfos()
    {
        var now = DateTimeOffset.Now;
        return Stage.Actors.Select(a =>
        {
            var key = BookKey(a);
            var info = new BookInfo(key, a.Name)
            {
                Writing = bookWriting == key,
                Failed = bookWriting != key && bookFailed.TryGetValue(key, out var f) ? f.Why : null,
            };
            if (books.TryGetValue(key, out var b))
                info = info with
                {
                    Count = b.Count,
                    Written = Text.One("app.books.written_by", ("时间", BookTime(b.CreatedAt, now)), ("作者", b.Author)),
                    Usable = b.IsUsable(now),
                    Sample = BookSample(b),
                };
            return info;
        }).ToList();
    }

    /// 「今天 10:32 写好」「昨天 22:10 写好」「12月3日 写好」
    public static string BookTime(DateTimeOffset d, DateTimeOffset now)
    {
        var local = d.ToLocalTime();
        var today = now.ToLocalTime().Date;
        var key = local.Date == today ? "app.books.time.today" : local.Date == today.AddDays(-1) ? "app.books.time.yesterday" : "app.books.time.date";
        return Text.One("app.books.time.written", ("时间", SwiftDate.Format(local, Text.One(key))));
    }

    /// 给你看几句（占位符换成例子）
    static List<string> BookSample(LineBook b)
    {
        var example = new Dictionary<LinePlaceholder, string>
        {
            [LinePlaceholder.Time] = "10:30", [LinePlaceholder.Battery] = "20%", [LinePlaceholder.App] = Text.One("app.books.sample.app"),
            [LinePlaceholder.File] = Text.One("app.books.sample.file"), [LinePlaceholder.Meeting] = Text.One("app.books.sample.meeting"),
        };
        return new[] { LineKey.Downloaded, LineKey.MeetingSoon, LineKey.TypedLong, LineKey.Screenshot, LineKey.Overheated }
            .Select(k => b.Lines.TryGetValue(Tufty.Core.Json.Raw.Of(k), out var l) && l.Count > 0 ? LineBook.Fill(l[0], example) : null)
            .OfType<string>().ToList();
    }
}
