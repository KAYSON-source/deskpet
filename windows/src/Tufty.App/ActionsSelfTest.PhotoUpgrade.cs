using SkiaSharp;
using Tufty.Core;
using Tufty.Studio;
using Tufty.UI;

namespace Tufty.App;

sealed partial class ActionsSelfTest
{
    static bool SameAlpha(SKImage a, SKImage b)
    {
        if (a.Width != b.Width || a.Height != b.Height) return false;
        using var x = SKBitmap.FromImage(a);
        using var y = SKBitmap.FromImage(b);
        return x.Pixels.Select(p => p.Alpha).SequenceEqual(y.Pixels.Select(p => p.Alpha));
    }

    IEnumerable<Pause> PhotoUpgradeSection(Guid id, string source, string broken)
    {
        r.Section("照片 D 素材升级");
        var store = app.Store;
        var edited = store.Profile(id)!;
        var edits = store.LoadEdits(id);
        var expected = store.LoadAssets(edited)!;
        using var head = expected.Head;
        using var body = expected.Body;
        var old = store.CreatePet("旧素材", PetStyle.Cat, expected, 1, source, edits: edits);
        var other = store.CreatePet("保留", PetStyle.Suit, expected, PhotoCutter.Version + 1, source);
        r.Check("未来版本、当前版本不入队", !app.QueueUpgrade(other) && !app.QueueUpgrade(edited));
        app.PutOnDesk(old);
        var actor = stage.Actor(old.Id)!;
        var first = actor.Head;
        var portrait = app.PortraitOf(old.Id, PetStyle.Cat);
        r.Check("先使用现有图，同一 ID 只入队一次", first != null && app.UpgradesPending == 1 && !app.QueueUpgrade(old));
        app.SetFollower(actor);
        app.SetPetsHidden(true, say: false);
        yield return Until(60, () => app.UpgradesPending == 0 && app.FacesPending == 0);
        var updated = store.Profile(old.Id)!;
        r.Check("放回后升级，刷新舞台和头像", ok && updated.Algo == PhotoCutter.Version && first != actor.Head
            && !ReferenceEquals(portrait, app.PortraitOf(old.Id, PetStyle.Cat)));
        r.Check("隐藏、名字、跟班、未放出的角色不变", stage.IsConcealed && stage.Follower == actor
            && updated.Name == old.Name && stage.Actor(other.Id) == null && stage.Actor(id) != null);
        r.Check("保留原图、笔刷和头框", File.ReadAllBytes(source).SequenceEqual(File.ReadAllBytes(store.SourcePhotoPath(old.Id)!))
            && edits.HeadBox != null && edits.Strokes.Count > 0 && edits.ToJson().ToJsonString() == store.LoadEdits(old.Id).ToJson().ToJsonString());
        var reopened = store.LoadAssets(updated)!;
        using var newHead = reopened.Head;
        using var newBody = reopened.Body;
        r.Check("重开头与全身透明通道和手修保存一致", SameAlpha(head, newHead) && SameAlpha(body, newBody));
        r.Check("重开手修素材全通道一致", Pixels.From(head).Data.AsSpan().SequenceEqual(Pixels.From(newHead).Data)
            && Pixels.From(body).Data.AsSpan().SequenceEqual(Pixels.From(newBody).Data));
        app.SetPetsHidden(false, say: false);
        foreach (var template in BodyCatalog.All)
        {
            app.SetStyle(old.Id, template.Id);
            yield return Sleep(.25);
            using var frame = stage.Tagalong?.Snapshot();
            r.Check($"照片跟班换装 {template.Id.RawValue}", actor.Style == template.Id && stage.Tagalong?.PetID == old.Id
                && frame != null && Pixels.From(frame).Data.Any(v => v != 0));
        }
        app.SetStyle(old.Id, PetStyle.Paper);
        actor.SetOutfit(new Outfit(HatKind.Party));
        app.SetFollower(null);
        yield return Until(8, () => actor.OutfitShown.Hat == HatKind.Party && OnFloor(actor));
        r.Check("纸片人戴派对帽解除跟班后回到地面", ok && stage.Follower == null && !actor.IsFollowing);
        yield return Sleep(1);
        r.Check("戴帽解除跟班落地一秒后仍接地", OnFloor(actor) && actor.OutfitShown.Hat == HatKind.Party);
        app.DeletePet(old.Id, ask: false);
        app.DeletePet(other.Id, ask: false);

        var batch = Enumerable.Range(1, 3).Select(i =>
            store.CreatePet($"批量{i}", PetStyle.Hoodie, expected, i == 1 ? 1 : 2, source, edits: edits)).ToArray();
        var missing = store.CreatePet("无原图", PetStyle.Cat, expected, 2, null);
        r.Check("无原图不启动升级", !app.QueueUpgrade(missing));
        r.Check("批量入队并拒绝重复", batch.All(p => app.QueueUpgrade(p) && !app.QueueUpgrade(p)));
        yield return Until(90, () => app.UpgradesPending == 0);
        foreach (var p in batch)
        {
            var current = store.Profile(p.Id)!;
            var assets = store.LoadAssets(current)!;
            using var h = assets.Head;
            using var b = assets.Body;
            r.Check($"批量重开 {p.Name}", ok && current.Algo == PhotoCutter.Version &&
                SameAlpha(head, h) && SameAlpha(body, b) && store.LoadEdits(p.Id).HeadBox == edits.HeadBox);
            app.DeletePet(p.Id, ask: false);
        }
        var untouched = store.Profile(missing.Id)!;
        var previous = store.LoadAssets(untouched)!;
        using var missingHead = previous.Head;
        using var missingBody = previous.Body;
        r.Check("v2 缺原图时保留原贴图和版本", untouched.Algo == 2 &&
            Pixels.From(missingBody).Data.AsSpan().SequenceEqual(Pixels.From(body).Data));
        app.DeletePet(missing.Id, ask: false);

        var unmarked = store.CreatePet("无版本", PetStyle.Paper, expected, null, source);
        var deleted = store.CreatePet("待删除", PetStyle.Paper, expected, 1, source);
        var failed = store.CreatePet("坏原图", PetStyle.Paper, expected, 1, broken);
        var race = store.CreatePet("用户抢先保存", PetStyle.Paper, expected, 1, source);
        var invalid = store.CreatePet("无效头框", PetStyle.Cat, expected, 1, source,
            edits: new CutoutEdits { HeadBox = (.9, 0, .5, .5) });
        app.QueueUpgrade(race);
        app.QueueUpgrade(invalid);
        store.UpdateAssets(race.Id, expected, PhotoCutter.Version, edits);
        app.QueueUpgrade(deleted);
        app.DeletePet(deleted.Id, ask: false);
        app.QueueUpgrade(failed);
        app.QueueUpgrade(unmarked);
        app.CancelUpgrade(unmarked.Id);
        yield return Until(60, () => app.UpgradesPending == 0);
        r.Check("删除、分析失败、取消不发布", ok && store.Profile(deleted.Id) == null
            && store.Profile(failed.Id)?.Algo == 1 && store.Profile(unmarked.Id) is { Algo: null });
        r.Check("不兼容的头框跳过升级", store.Profile(invalid.Id)?.Algo == 1);
        var saved = store.LoadAssets(store.Profile(race.Id)!)!;
        using var savedHead = saved.Head;
        using var savedBody = saved.Body;
        r.Check("后台结果不能覆盖抢先保存的头框和素材", SameAlpha(head, savedHead) && SameAlpha(body, savedBody)
            && store.LoadEdits(race.Id).HeadBox == edits.HeadBox);
        app.PutOnDesk(unmarked);
        yield return Until(60, () => app.UpgradesPending == 0 && app.FacesPending == 0);
        r.Check("未记版本重新放出后补算", ok && store.Profile(unmarked.Id)?.Algo == PhotoCutter.Version);
        foreach (var p in new[] { unmarked, failed, race, invalid }) app.DeletePet(p.Id, ask: false);
    }
}
