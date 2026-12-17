using Tufty.Core;
using Tufty.Studio;

namespace Tufty.App;

sealed partial class TuftyApp
{
    // 任务表仅由 UI 线程读写。后台串行分析，独立模型不与向导共享 ONNX 会话。
    readonly Dictionary<Guid, CancellationTokenSource> upgrades = [];
    readonly SemaphoreSlim upgradeSlot = new(1);
    internal int UpgradesPending => upgrades.Count;

    internal void CancelUpgrade(Guid id)
    {
        if (upgrades.Remove(id, out var job)) job.Cancel();
    }

    internal bool QueueUpgrade(PetProfile p)
    {
        if (p.Id == DefaultPetID || p.Algo >= PhotoCutter.Version || upgrades.ContainsKey(p.Id)
            || Store.SourcePhotoPath(p.Id) is not { } source) return false;
        var job = new CancellationTokenSource();
        upgrades.Add(p.Id, job);
        _ = UpgradePhoto(p.Id, p.Algo, source, job);
        return true;
    }

    static bool Compatible(CutoutEdits edits)
    {
        static bool Unit(double n) => n is >= 0 and <= 1;
        if (edits.HeadBox is { } b && (!Unit(b.X) || !Unit(b.Y) || !(b.W > 0 && b.H > 0)
            || b.X + b.W > 1.00001 || b.Y + b.H > 1.00001)) return false;
        return edits.Strokes.All(s => s.Radius is > 0 and <= 1
            && s.Points.All(p => Unit(p.X) && Unit(p.Y)));
    }

    async Task UpgradePhoto(Guid id, int? previous, string source, CancellationTokenSource job)
    {
        var token = job.Token;
        PetAssets? result = null;
        try
        {
            await upgradeSlot.WaitAsync(token);
            try
            {
                if (Store.ReadEdits(id) is not { } edits || !Compatible(edits)) return;
                var stamp = File.GetLastWriteTimeUtc(source);
                result = await Task.Run(() =>
                {
                    using var engine = new PhotoCutter(ModelsDir);
                    var draft = engine.Analyze(source);
                    token.ThrowIfCancellationRequested();
                    return PhotoCutter.Render(draft, edits);
                }, token);

                // 用户保存、删除、退出或其他写入抢先完成时，丢弃旧任务。
                if (token.IsCancellationRequested || Store.Profile(id) is not { } now || now.Algo != previous
                    || Store.SourcePhotoPath(id) != source || File.GetLastWriteTimeUtc(source) != stamp
                    || Store.ReadEdits(id) is not { } current
                    || !System.Text.Json.Nodes.JsonNode.DeepEquals(edits.ToJson(), current.ToJson())
                    || (now.HasFace && !result.HasFace)
                    || ((result.HasFace || edits.HeadBox != null) && ReferenceEquals(result.Head, result.Body))) return;

                // Publish 从最新目录复制其余文件，再整体替换。保持名字、穿戴、位置、跟班与隐藏组合。
                Store.UpdateAssets(id, result, PhotoCutter.Version);
                ForgetImages(id);
                if (Stage.Actor(id) is { } actor)
                {
                    var assets = result;
                    result = null; // 图像所有权交给舞台
                    actor.SetLook(assets.Head, assets.Shirt, assets.Skin, assets.Body);
                    MakeFaces(actor, assets);
                }
                RefreshUI();
            }
            finally { upgradeSlot.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogDiag($"照片素材升级未完成（{e.GetType().Name}）");
        }
        finally
        {
            if (result != null)
            {
                if (!ReferenceEquals(result.Head, result.Body)) result.Head.Dispose();
                result.Body.Dispose();
            }
            if (upgrades.GetValueOrDefault(id) == job) upgrades.Remove(id);
            job.Dispose();
        }
    }
}
