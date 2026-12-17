using System.Diagnostics;
using System.Windows.Threading;
using Tufty.Core;
using Tufty.Stage;
using Tufty.Stage.Interop;
using Tufty.UI;

namespace Tufty.App;

sealed partial class TuftyApp
{
    sealed record DeskState(HashSet<Guid> Members, Guid? Follower, bool Hidden)
    {
        public bool Matches(DeskState other) => Hidden == other.Hidden && Follower == other.Follower &&
            Members.SetEquals(other.Members);
    }

    static Guid Identity(PetActor a) => a.PetID ?? DefaultPetID;
    DeskState CurrentDesk => new(Stage.Actors.Select(Identity).ToHashSet(),
        Stage.Follower is { } f ? Identity(f) : null, Stage.IsConcealed);

    sealed record UndoEntry(DeskState Before, DeskState After, long Start);
    UndoEntry? undo;
    static readonly TimeSpan UndoDuration = TimeSpan.FromSeconds(5);
    readonly DispatcherTimer expiry = new() { Interval = UndoDuration };
    // Dispatcher 忙时计时器可能晚到，实际点击仍按单调时钟判定。
    internal static bool WithinUndoWindow(TimeSpan elapsed) => elapsed >= TimeSpan.Zero && elapsed < UndoDuration;

    void ClearUndo()
    {
        if (undo == null) return;
        expiry.Stop();
        undo = null;
        PanelModel.SetUndo(false);
        PetsModel.SetUndo(false);
    }

    void ChangeDesk(Action change)
    {
        var before = CurrentDesk;
        change();
        var after = CurrentDesk;
        if (before.Matches(after)) return;
        expiry.Stop();
        undo = new(before, after, Stopwatch.GetTimestamp());
        PanelModel.SetUndo(true);
        PetsModel.SetUndo(true);
        expiry.Start();
    }

    void UndoDesk()
    {
        var saved = undo;
        ClearUndo();
        if (saved != null && WithinUndoWindow(Stopwatch.GetElapsedTime(saved.Start))
            && saved.After.Matches(CurrentDesk))
            ApplyDesk(saved.Before);
    }

    void Choose(IReadOnlySet<Guid> ids, DeskRoster? expected = null)
    {
        if (expected != null && !expected.Matches(PetInfos(), Stage.IsConcealed)) return;
        if (ids.Count == 0) { SetPetsHidden(true); return; }
        Guid? follower = CurrentDesk.Follower;
        ApplyDesk(new(ids.ToHashSet(), follower is Guid id && ids.Contains(id) ? id : null, false));
    }

    void ApplyDesk(DeskState target)
    {
        if (target.Members.Count == 0 || target.Matches(CurrentDesk)) return;
        var profiles = Store.ListPets().ToDictionary(p => p.Id);
        // 在触碰任何窗口前核对整组，包括本次无需重建的成员。
        if (target.Members.Any(id => id == DefaultPetID ? Stage.Actor(null) == null : !profiles.ContainsKey(id))) return;
        if (target.Hidden) SetPetsHidden(true, say: false);
        foreach (var id in target.Members)
            if (ActorFor(id) == null) Put(profiles[id], dropIn: true);
        foreach (var a in Stage.Actors.Where(a => !target.Members.Contains(Identity(a))).ToArray())
            TakeOff(a);
        Stage.SetFollower(target.Follower is Guid f ? ActorFor(f) : null);
        SaveDesk();
        SetPetsHidden(target.Hidden, say: false);
    }

    // 新建和导入共用。先替换旧名单，最后才允许显示窗口。
    PetActor Welcome(PetProfile p)
    {
        if (Stage.Actor(null) is { } dango) Stage.Remove(dango);
        var a = Put(p, dropIn: true);
        if (Stage.IsConcealed)
            foreach (var other in Stage.Actors.Where(x => x != a).ToArray()) TakeOff(other);
        SaveDesk();
        SetPetsHidden(false, say: false);
        return a;
    }

    IReadOnlyList<(nint Handle, string Name)> Displays() =>
        Screens.Read().Select((s, i) => (s.Handle, $"{i + 1} · {s.Device} ({s.Scale:P0})")).ToArray();

    void Dispatch(PetAction action, nint hwnd)
    {
        if (action is not PetAction.Recall r) { Perform(action); return; }
        nint source = hwnd == 0 ? 0 : Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST);
        Recall(r, source);
    }

    void Recall(PetAction.Recall request, nint source)
    {
        if (Stage.IsConcealed || ActorFor(request.Id) is not { IsFollowing: false } actor) return;
        if (Desk.RefreshScreens(out bool available)) Stage.ScreensChanged();
        if (!available) return;
        if (RecallTarget.Resolve(Desk.Screens, request.Display, source, Desk.Cursor, request.Pointer, actor.Scale) is not { } point) return;
        Panel.Close();
        actor.Recall(point);
    }
}
