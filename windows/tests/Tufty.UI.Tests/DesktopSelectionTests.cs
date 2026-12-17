using Tufty.Core;

namespace Tufty.UI.Tests;

public class DesktopSelectionTests
{
    static PetInfo Pet(PetStatus status) => new(Guid.NewGuid(), "同名", null, 50, 20, status);

    [Fact]
    public void DraftSurvivesRefreshAndDoesNotSwitchOrCommitOnCancel()
    {
        var a = Pet(PetStatus.OnDesk);
        var b = Pet(PetStatus.Stored);
        var m = new PanelModel { Perform = _ => Assert.Fail("unexpected commit") };
        m.Update([a,b], false);
        m.BeginSelection();
        m.Check(b.Id, true);
        m.Update([a with { Hunger = 10 }, b], false);
        m.Select(b.Id);
        Assert.Equal(a.Id, m.SelectedId);
        Assert.Equal(1, m.OnDeskCount);
        Assert.True(m.Dirty);
        Assert.Contains(b.Id, m.Draft!);
        m.CancelSelection();
        Assert.Null(m.Draft);
        m.Update([b with { Status = PetStatus.OnDesk }, a with { Status = PetStatus.Stored }], false);
        Assert.Equal(a.Id, m.Pets[0].Id);
    }

    [Fact]
    public void TwoTemporaryDefaultsMayShareAnIdDuringActionTests()
    {
        var d = Pet(PetStatus.OnDesk) with { IsDefault = true };
        var second = d with { Name = "二号" };
        var m = new PanelModel();
        m.Update([d, second], false);
        m.Update([d, second with { Hunger = 22 }], false);
        Assert.Equal(2, m.Pets.Count);
        Assert.Equal(22, m.Pets[1].Hunger);
    }

    [Fact]
    public void InvalidateOnExternalChanges()
    {
        var a = Pet(PetStatus.OnDesk);
        var b = Pet(PetStatus.Stored);
        var m = new PanelModel();
        m.Update([a,b], false);
        m.BeginSelection();
        m.Update([a,b], true);
        Assert.Null(m.Draft);
        m.BeginSelection();
        Assert.Empty(m.Draft!);
        m.Update([a], true);
        Assert.Null(m.Draft);
        m.BeginSelection();
        m.Update([a,b], true);
        Assert.Null(m.Draft);
        m.Update([a,b], false);
        m.BeginSelection();
        m.Update([a,b with { Status = PetStatus.Following }], false);
        Assert.Null(m.Draft);
    }

    [Fact]
    public void PendingLabelsDistinguishPauseFromRemovingMembers()
    {
        var a = Pet(PetStatus.OnDesk);
        var b = Pet(PetStatus.Following);
        var c = Pet(PetStatus.Stored);
        var m = new PanelModel();
        m.Update([a,b,c], false);
        m.BeginSelection();
        m.Check(b.Id, false);
        Assert.Equal("panel.manage.willStore", m.Pending(b));
        Assert.Null(m.Pending(a));
        m.Check(a.Id, false);
        Assert.Equal("panel.manage.willHide", m.Pending(a));
        Assert.Equal("panel.manage.willHide", m.Pending(b));
        Assert.Null(m.Pending(c));
        m.Update([a,b,c], true);
        m.BeginSelection();
        m.Check(c.Id, true);
        Assert.Equal("panel.manage.willShow", m.Pending(c));
        Assert.Equal("panel.manage.willStore", m.Pending(a));
        m.Check(b.Id, true);
        Assert.Equal("panel.manage.willShow", m.Pending(b));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyDoneDispatches(bool all)
    {
        var log = new List<PetAction>();
        var m = new PanelModel { Perform = log.Add };
        m.Update([Pet(PetStatus.OnDesk),Pet(PetStatus.Stored)], false);
        m.BeginSelection();
        m.CheckAll(all);
        Assert.Empty(log);
        m.CommitSelection();
        m.CommitSelection();
        Assert.Equal(all ? 2 : 0, Assert.IsType<PetAction.ApplyDesk>(Assert.Single(log)).Ids.Count);
    }
}
