using Tufty.Core;
using Tufty.UI;

namespace Tufty.UI.Tests;

/// Mac Tests/PetUITests/PetsPageTests.swift 的移植（putAwayRules 在 PanelTests 里）
public class PetsPageTests
{
    static PetInfo Pet(string name, PetStatus s, double affection = 10, bool isDefault = false, DateTime? createdAt = null) =>
        new(Guid.NewGuid(), name, null, 50, affection, s) { IsDefault = isDefault, CreatedAt = createdAt };

    public PetsPageTests() => Text.Use("zh-Hans");

    /// 亲密度每 20 点一级，满 100 是最高的 Lv 6；还差多少升级
    [Fact]
    public void BondLevelsFollowAffection()
    {
        Assert.True(Bond.Level(0) == 1 && Bond.Level(19.9) == 1);
        Assert.True(Bond.Level(20) == 2 && Bond.Level(99) == 5);
        Assert.True(Bond.Level(100) == Bond.MaxLevel && Bond.Level(150) == Bond.MaxLevel);
        Assert.Equal(1, Bond.Level(-5));
        Assert.Equal(7, Bond.ToNext(13));
        Assert.Equal(1, Bond.ToNext(19.5));               // 差半点也说「再亲近 1 点」，不说 0
        Assert.Null(Bond.ToNext(100));
        Assert.True(Bond.Title(1) == "刚认识" && Bond.Title(99) == Bond.Titles[^1]);
    }

    /// 改名：去掉首尾空白、换行变空格、太长截断；空的不改
    [Fact]
    public void NamesAreCleanedUp()
    {
        Assert.Equal("小胖墩", PetsModel.CleanName("  小胖墩 \n"));
        Assert.Equal("大 胖", PetsModel.CleanName("大\n胖"));
        Assert.Null(PetsModel.CleanName(" \n\t "));
        Assert.Equal(PetsModel.MaxNameLength, PetsModel.CleanName(new string('a', 40))!.Length);
        // Windows 加的：emoji 不截一半
        Assert.Equal(string.Concat(Enumerable.Repeat("🐱", PetsModel.MaxNameLength)), PetsModel.CleanName(string.Concat(Enumerable.Repeat("🐱", 20))));
        Assert.Equal("a b", PetsModel.CleanName("a\r\nb"));
    }

    /// 卡片墙标题下面那行
    [Fact]
    public void SummaryLine()
    {
        Assert.Equal("还没有桌宠", PetsModel.Summary([], false));
        Assert.Equal("1 只，在桌面上", PetsModel.Summary([Pet("a", PetStatus.OnDesk)], false));
        Assert.Equal("2 只，都在桌面上", PetsModel.Summary([Pet("a", PetStatus.OnDesk), Pet("b", PetStatus.Sleeping)], false));
        Assert.Equal("3 只 · 1 只在桌面上", PetsModel.Summary([Pet("a", PetStatus.OnDesk), Pet("b", PetStatus.Stored), Pet("c", PetStatus.Stored)], false));
        Assert.Equal("2 只 · 全部隐藏中", PetsModel.Summary([Pet("a", PetStatus.Hidden), Pet("b", PetStatus.Stored)], true));
    }

    /// 正在看的那只被删了：回卡片墙；打开不存在的：留在卡片墙
    [Fact]
    public void DetailClosesWhenPetDisappears()
    {
        PetInfo a = Pet("a", PetStatus.OnDesk), b = Pet("b", PetStatus.Stored);
        var m = new PetsModel();
        m.Update([a, b], false);
        m.Open(b.Id);
        Assert.Equal("b", m.Opened?.Name);
        m.Update([a, b], true);
        Assert.Equal(b.Id, m.OpenId);                     // 刷新不会把详情关掉
        m.Update([a], false);
        Assert.Null(m.OpenId);
        m.Open(Guid.NewGuid());
        Assert.Null(m.OpenId);
    }

    /// 认识第几天：来的那天算第 1 天，按日历日算（不是满 24 小时）
    [Fact]
    public void DayCountUsesCalendarDays()
    {
        var came = new DateTime(2026, 12, 3, 23, 50, 0, DateTimeKind.Local);
        var p = Pet("a", PetStatus.OnDesk, createdAt: came.ToUniversalTime());
        Assert.Equal(1, p.DayCount(came));
        Assert.Equal(2, p.DayCount(came.AddMinutes(20)));           // 过了午夜
        Assert.Equal(1, p.DayCount(came.AddDays(-3)));              // 时钟被往回调了
        Assert.Null(Pet("团子", PetStatus.OnDesk, isDefault: true).DayCount());
    }

    /// 刷新同样的内容不通知（Windows 加的：页面不用整块重搭）
    [Fact]
    public void UpdateOnlyNotifiesOnChanges()
    {
        PetInfo a = Pet("a", PetStatus.OnDesk);
        var m = new PetsModel(); int n = 0; m.Changed += () => n++;
        m.Update([a], false); m.Update([a], false);
        Assert.Equal(1, n);
        m.Open(a.Id); m.Open(a.Id);
        Assert.Equal(2, n);
    }
}
