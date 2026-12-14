using Tufty.Core;

namespace Tufty.Core.Tests;

/// 读日历订阅链接（.ics）：Google、Outlook、iCloud 给的样子；重复的会、时区、改期、取消
public class IcsTests
{
    public IcsTests() => Text.Use("zh-Hans");

    static string Cal(string body, string head = "") =>
        "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//test//EN\r\n" + head + body + "END:VCALENDAR\r\n";

    static string Ev(string lines) => "BEGIN:VEVENT\r\n" + lines.Replace("\n", "\r\n").TrimEnd() + "\r\nEND:VEVENT\r\n";

    static readonly TimeSpan CN = TimeSpan.FromHours(8);
    static DateTimeOffset At(int y, int mo, int d, int h, int mi, TimeSpan? off = null) => new(y, mo, d, h, mi, 0, off ?? CN);

    [Fact]
    public void GoogleStyleSingleEventUtcAndName()
    {
        var c = Ics.Parse(Cal(Ev("""
            DTSTART:20260302T010000Z
            DTEND:20260302T013000Z
            UID:abc@google.com
            SUMMARY:产品评审\, 第二轮
            STATUS:CONFIRMED
            BEGIN:VALARM
            ACTION:DISPLAY
            SUMMARY:别读我
            TRIGGER:-PT10M
            END:VALARM
            """), "X-WR-CALNAME:工作\r\nX-WR-TIMEZONE:Asia/Shanghai\r\n"));
        Assert.Equal("工作", c.Name);
        var e = Assert.Single(c.Between(At(2026, 3, 2, 0, 0), At(2026, 3, 3, 0, 0), "g"));
        Assert.Equal(("abc@google.com", "产品评审, 第二轮", "g"), (e.Id, e.Title, e.CalendarID));
        Assert.Equal(At(2026, 3, 2, 9, 0), e.Start);
        Assert.Equal(At(2026, 3, 2, 9, 30), e.End);
        Assert.False(e.AllDay || e.Canceled);
    }

    [Fact]
    public void FoldedLinesAndEscapes()
    {
        var c = Ics.Parse("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:x\r\nDTSTART:20260302T010000Z\r\nSUMMARY:很长很长的\r\n  标题\\n第二行\\;分号\r\nEND:VEVENT\r\nEND:VCALENDAR");
        Assert.Equal("很长很长的 标题\n第二行;分号", c.Events[0].Title);
        Assert.Equal(c.Events[0].Start, c.Events[0].End);       // 没写结束：就是一个时间点
    }

    [Fact]
    public void WeeklyWithTzidExdateAndMovedOccurrence()
    {
        var c = Ics.Parse(Cal(Ev("""
            UID:weekly
            DTSTART;TZID=Asia/Shanghai:20260302T100000
            DTEND;TZID=Asia/Shanghai:20260302T103000
            RRULE:FREQ=WEEKLY;BYDAY=MO,TH
            EXDATE;TZID=Asia/Shanghai:20260305T100000
            SUMMARY:站会
            """) + Ev("""
            UID:weekly
            RECURRENCE-ID;TZID=Asia/Shanghai:20260309T100000
            DTSTART;TZID=Asia/Shanghai:20260309T150000
            DTEND;TZID=Asia/Shanghai:20260309T153000
            SUMMARY:站会（改到下午）
            """)));
        var got = c.Between(At(2026, 3, 1, 0, 0), At(2026, 3, 13, 0, 0));
        Assert.Equal([At(2026, 3, 2, 10, 0), At(2026, 3, 9, 15, 0), At(2026, 3, 12, 10, 0)], got.Select(e => e.Start));
        Assert.Equal("站会（改到下午）", got[1].Title);
        Assert.All(got, e => Assert.Equal(TimeSpan.FromMinutes(30), e.End - e.Start));
    }

    [Fact]
    public void OutlookWindowsZoneNameAndVTimezone()
    {
        var c = Ics.Parse(Cal(Ev("""
            UID:o1
            DTSTART;TZID="China Standard Time":20260302T140000
            DTEND;TZID="China Standard Time":20260302T150000
            SUMMARY:Outlook 会
            STATUS:CANCELLED
            """), """
            BEGIN:VTIMEZONE
            TZID:China Standard Time
            BEGIN:STANDARD
            DTSTART:16010101T000000
            TZOFFSETFROM:+0800
            TZOFFSETTO:+0800
            END:STANDARD
            END:VTIMEZONE

            """.Replace("\n", "\r\n")));
        var e = Assert.Single(c.Between(At(2026, 3, 2, 0, 0), At(2026, 3, 3, 0, 0)));
        Assert.Equal(At(2026, 3, 2, 14, 0), e.Start);
        Assert.True(e.Canceled);
    }

    /// 系统不认得的时区名：按 .ics 自己写的规则（这里是美东：3 月第 2 个周日起夏令时，11 月第 1 个周日结束）
    [Fact]
    public void CustomVTimezoneWithDaylightSaving()
    {
        string zone = """
            BEGIN:VTIMEZONE
            TZID:My Weird Eastern
            BEGIN:DAYLIGHT
            DTSTART:20070311T020000
            TZOFFSETFROM:-0500
            TZOFFSETTO:-0400
            RRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=2SU
            END:DAYLIGHT
            BEGIN:STANDARD
            DTSTART:20071104T020000
            TZOFFSETFROM:-0400
            TZOFFSETTO:-0500
            RRULE:FREQ=YEARLY;BYMONTH=11;BYDAY=1SU
            END:STANDARD
            END:VTIMEZONE

            """.Replace("\n", "\r\n");
        var c = Ics.Parse(Cal(Ev("""
            UID:ny
            DTSTART;TZID=My Weird Eastern:20260302T090000
            DTEND;TZID=My Weird Eastern:20260302T093000
            RRULE:FREQ=WEEKLY
            SUMMARY:纽约周会
            """), zone));
        var got = c.Between(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 3, 18, 0, 0, 0, TimeSpan.Zero));
        // 3 月 8 日起夏令时：墙上时间一直是 9 点，偏移从 -5 变成 -4
        Assert.Equal([new DateTimeOffset(2026, 3, 2, 14, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 3, 9, 13, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 3, 16, 13, 0, 0, TimeSpan.Zero)], got.Select(e => e.Start.ToUniversalTime()));
    }

    [Fact]
    public void IanaZoneDaylightSavingKeepsWallClock()
    {
        var c = Ics.Parse(Cal(Ev("""
            UID:la
            DTSTART;TZID=America/Los_Angeles:20260302T090000
            DURATION:PT45M
            RRULE:FREQ=WEEKLY;COUNT=3
            SUMMARY:LA
            """)));
        var got = c.Between(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal([17, 16, 16], got.Select(e => e.Start.ToUniversalTime().Hour));     // 3 月 8 日夏令时
        Assert.All(got, e => Assert.Equal(TimeSpan.FromMinutes(45), e.End - e.Start));
    }

    [Fact]
    public void AllDayEvents()
    {
        var c = Ics.Parse(Cal(Ev("""
            UID:d
            DTSTART;VALUE=DATE:20260302
            DTEND;VALUE=DATE:20260303
            SUMMARY:出差
            """)));
        var e = Assert.Single(c.Between(At(2026, 3, 2, 0, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 3, 2))), At(2026, 3, 3, 0, 0)));
        Assert.True(e.AllDay);
        Assert.Equal(new DateTime(2026, 3, 2), e.Start.Date);
    }

    static List<DateTime> Dates(string rule, string dtstart = "20260130T090000", int days = 400)
    {
        var c = Ics.Parse(Cal(Ev($"UID:r\nDTSTART;TZID=Asia/Shanghai:{dtstart}\nDTEND;TZID=Asia/Shanghai:{dtstart[..9]}100000\nRRULE:{rule}\nSUMMARY:r")));
        var from = At(2026, 1, 1, 0, 0);
        return c.Between(from, from.AddDays(days)).Select(e => e.Start.ToOffset(CN).DateTime.Date).ToList();
    }

    [Fact]
    public void RecurrenceRules()
    {
        // 每月最后一个周五（Outlook 常见）
        Assert.Equal([new DateTime(2026, 1, 30), new DateTime(2026, 2, 27), new DateTime(2026, 3, 27)], Dates("FREQ=MONTHLY;BYDAY=-1FR;COUNT=3"));
        // 每月最后一个工作日（BYSETPOS）
        Assert.Equal([new DateTime(2026, 1, 30), new DateTime(2026, 2, 27), new DateTime(2026, 3, 31)],
            Dates("FREQ=MONTHLY;BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-1;COUNT=3"));
        // 每月 31 号：没有 31 号的月份跳过
        Assert.Equal([new DateTime(2026, 1, 31), new DateTime(2026, 3, 31), new DateTime(2026, 5, 31)], Dates("FREQ=MONTHLY;COUNT=3", "20260131T090000"));
        // 工作日每天，到 2 月 4 日为止（UNTIL 带 Z）
        Assert.Equal([new DateTime(2026, 1, 30), new DateTime(2026, 2, 2), new DateTime(2026, 2, 3), new DateTime(2026, 2, 4)],
            Dates("FREQ=DAILY;BYDAY=MO,TU,WE,TH,FR;UNTIL=20260204T010000Z"));
        // 隔周
        Assert.Equal([new DateTime(2026, 1, 30), new DateTime(2026, 2, 13), new DateTime(2026, 2, 27)], Dates("FREQ=WEEKLY;INTERVAL=2;COUNT=3"));
        // 每年
        Assert.Equal([new DateTime(2026, 1, 30), new DateTime(2027, 1, 30)], Dates("FREQ=YEARLY", days: 600));
        // 每月倒数第 2 天
        Assert.Equal([new DateTime(2026, 1, 30), new DateTime(2026, 2, 27)], Dates("FREQ=MONTHLY;BYMONTHDAY=-2;COUNT=2"));
        // 认不得的（每小时）：只算第一次
        Assert.Equal([new DateTime(2026, 1, 30)], Dates("FREQ=HOURLY"));
    }

    [Fact]
    public void OldRecurringMeetingStillExpandsToday()
    {
        // 2019 年起每周一的会：展开到现在也很快、算得对
        var c = Ics.Parse(Cal(Ev("UID:old\nDTSTART;TZID=Asia/Shanghai:20190107T100000\nDTEND;TZID=Asia/Shanghai:20190107T110000\nRRULE:FREQ=WEEKLY;BYDAY=MO\nSUMMARY:老周会")));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var got = c.Between(At(2026, 3, 1, 0, 0), At(2026, 3, 3, 0, 0));
        Assert.True(sw.ElapsedMilliseconds < 500);
        Assert.Equal([At(2026, 3, 2, 10, 0)], got.Select(e => e.Start));
    }

    [Fact]
    public void BrokenInputDoesNotThrow()
    {
        Assert.Empty(Ics.Parse("").Events);
        Assert.Empty(Ics.Parse("<html>not a calendar</html>").Events);
        var c = Ics.Parse(Cal(Ev("UID:a\nSUMMARY:没开始时间")+ Ev("UID:b\nDTSTART:garbage\nSUMMARY:坏的") + Ev("UID:c\nDTSTART:20260302T010000Z\nRRULE:FREQ=WEEKLY;COUNT=abc;BYDAY=XX\nSUMMARY:好的")));
        var e = Assert.Single(c.Events);
        Assert.Equal("好的", e.Title);
        Assert.Equal(2, c.Between(At(2026, 3, 1, 0, 0), At(2026, 3, 15, 0, 0)).Count);
    }

    [Fact]
    public void WorksWithReminderRule()
    {
        var c = Ics.Parse(Cal(Ev("UID:w\nDTSTART;TZID=Asia/Shanghai:20260302T100000\nDTEND;TZID=Asia/Shanghai:20260302T110000\nRRULE:FREQ=DAILY\nSUMMARY:晨会")));
        var r = new MeetingReminderRule();
        var now = At(2026, 3, 3, 9, 56);
        var due = r.Due(c.Between(now.AddMinutes(-1), now.AddHours(36), "feed"), now, 300);
        Assert.Equal([At(2026, 3, 3, 10, 0)], due.Select(e => e.Start));
        Assert.Empty(r.Due(c.Between(now.AddMinutes(-1), now.AddHours(36)), now.AddMinutes(1), 300));
    }
}

public class CalendarFeedTests
{
    [Fact]
    public void NormalizesPastedLinks()
    {
        Assert.Equal("https://calendar.google.com/calendar/ical/x/basic.ics", CalendarFeed.Normalize("  webcal://calendar.google.com/calendar/ical/x/basic.ics "));
        Assert.Equal("https://p01-caldav.icloud.com/published/2/abc", CalendarFeed.Normalize("webcals://p01-caldav.icloud.com/published/2/abc"));
        Assert.Equal("https://outlook.office365.com/owa/calendar/a/b/calendar.ics", CalendarFeed.Normalize("\"https://outlook.office365.com/owa/calendar/a/b/calendar.ics\""));
        Assert.StartsWith("file:///", CalendarFeed.Normalize(@"C:\Users\me\日历.ics"));
        Assert.Null(CalendarFeed.Normalize(@"C:\Users\me\notes.txt"));
        Assert.Null(CalendarFeed.Normalize("会议链接"));
        Assert.Null(CalendarFeed.Normalize("ftp://x/y.ics"));
        Assert.Null(CalendarFeed.Normalize(""));
        Assert.Null(CalendarFeed.Normalize(null));
    }

    [Fact]
    public void IdIsStableAndDoesNotContainTheLink()
    {
        var a = new CalendarFeed("https://example.com/secret-token/basic.ics");
        Assert.Equal(a.Id, (a with { Name = "工作" }).Id);
        Assert.StartsWith("feed:", a.Id);
        Assert.DoesNotContain("secret", a.Id);
        Assert.NotEqual(a.Id, new CalendarFeed("https://example.com/other/basic.ics").Id);
    }

    [Fact]
    public void SavedOnlyWhenThereAreFeeds()
    {
        var s = new AppSettings();
        Assert.False(s.ToJson().AsObject().ContainsKey("calendarFeeds"));       // Mac 的设置文件一字不变
        s.CalendarFeeds.Add(new CalendarFeed("https://example.com/a.ics", "工作"));
        s.CalendarFeeds.Add(new CalendarFeed("https://example.com/b.ics"));
        var back = AppSettings.From(System.Text.Json.Nodes.JsonNode.Parse(s.ToJson().ToJsonString())!);
        Assert.Equal(s.CalendarFeeds, back.CalendarFeeds);
        // 存坏了：只丢这一项
        var o = s.ToJson().AsObject();
        o["calendarFeeds"] = "oops";
        var broken = AppSettings.From(o);
        Assert.Empty(broken.CalendarFeeds);
        Assert.Equal(s.ThemeID, broken.ThemeID);
    }
}
