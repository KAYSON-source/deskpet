namespace Tufty.UI;

public sealed record DeskRoster(IReadOnlySet<Guid> Members, IReadOnlySet<Guid> Active, bool Hidden)
{
    public bool Matches(IEnumerable<PetInfo> pets, bool hidden) =>
        Hidden == hidden && Members.SetEquals(pets.Select(p => p.Id)) &&
        Active.SetEquals(pets.Where(p => p.Status != PetStatus.Stored).Select(p => p.Id));
}

public sealed partial class PanelModel
{
    public bool CanUndo { get; private set; }
    public void SetUndo(bool value)
    {
        if (CanUndo == value) return;
        CanUndo = value;
        if (Draft == null) Changed?.Invoke();
    }

    DeskRoster? initial;
    HashSet<Guid>? draft;
    public IReadOnlySet<Guid>? Draft => draft;
    public bool Dirty => initial != null && draft != null &&
        (initial.Hidden ? draft.Count > 0 : !draft.SetEquals(initial.Active));

    public string? Pending(PetInfo pet)
    {
        if (draft == null) return null;
        bool stored = pet.Status == PetStatus.Stored;
        if (draft.Contains(pet.Id)) return Concealed || stored ? "panel.manage.willShow" : null;
        if (stored) return null;
        if (draft.Count > 0) return "panel.manage.willStore";
        return Concealed ? null : "panel.manage.willHide";
    }

    public void BeginSelection()
    {
        if (draft != null) return;
        initial = new(Pets.Select(p => p.Id).ToHashSet(),
            Pets.Where(p => p.Status != PetStatus.Stored).Select(p => p.Id).ToHashSet(), Concealed);
        draft = Concealed ? [] : new(initial.Active);
        Changed?.Invoke();
    }

    // 勾选时局部更新，避免整页重建丢掉滚动位置和键盘焦点。
    public void Check(Guid id, bool value)
    {
        if (draft == null || !initial!.Members.Contains(id)) return;
        if (value) draft.Add(id);
        else draft.Remove(id);
    }

    public void CheckAll(bool value)
    {
        if (draft == null) return;
        draft.Clear();
        if (value) draft.UnionWith(initial!.Members);
    }

    void ResetDraft() { draft = null; initial = null; }

    public void CancelSelection()
    {
        if (draft == null) return;
        ResetDraft();
        Changed?.Invoke();
    }

    public void CommitSelection()
    {
        if (draft == null) return;
        var action = new PetAction.ApplyDesk(draft, initial);
        ResetDraft();
        Perform(action);
        Changed?.Invoke();
    }
}
