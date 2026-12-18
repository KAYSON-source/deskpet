using SkiaSharp;
using Tufty.Core;

namespace Tufty.Studio.Tests;

public class PhotoReviewTests
{
    static Pixels Sample(byte color = 160) => ImageKit.Render(120, 160, c =>
        c.Clear(new SKColor(color, 95, 67)));

    [Fact]
    public void ProfileExtendsOnlyBeyondTheContourAndManualBoxIsExact()
    {
        var p = Sample();
        var f = new CutoutDraft.FaceInfo(new(35, 40, 75, 80),
            [new(35, 60), new(40, 70), new(55, 80), new(65, 75), new(85, 60)]);
        var draft = new CutoutDraft(p, p, f);
        var rect = draft.AutoHeadRect!.Value;
        Assert.Equal(13, rect.Left);
        Assert.Equal(119, rect.Right);
        Assert.Equal(new SKRectI(30, 40, 90, 120), draft.PixelRect(new(.25f, .25f, .75f, .75f)));
    }

    [Fact]
    public void NarrowCheekCutsCollarWithoutChangingManualPath()
    {
        var f = new CutoutDraft.FaceInfo(new(30, 20, 90, 80),
            [new(30, 55), new(39, 68), new(60, 80), new(81, 68), new(90, 55)]);
        var px = ImageKit.Render(120, 160, c =>
        {
            c.Clear(SKColors.Transparent);
            using var paint = new SKPaint { Color = SKColors.Black };
            c.DrawRect(30, 10, 60, 150, paint);
            c.DrawRect(0, 65, 120, 95, paint);
        });
        var crop = SKRectI.Create(120, 160);
        using var auto = PhotoCutter.HeadClipPath(f, crop, px);
        using var manual = PhotoCutter.HeadClipPath(f, crop);
        Assert.True(auto.Contains(60, 78));
        Assert.False(auto.Contains(8, 68));
        Assert.True(manual.Contains(8, 68));
    }

    [Fact]
    public void CachedBodyHasIndependentOwnershipAndOldJobsCannotReplaceNewEdits()
    {
        CutoutEditor Editor(byte color) => new(new CutoutDraft(Sample(color), Enumerable.Repeat((byte)255, 120 * 160).ToArray()));
        static void Check(CutoutEditor e)
        {
            var fresh = e.MakeAssets();
            var cached = e.SnapshotRenderer()();
            using var b = cached.Body;
            using var f = fresh.Body;
            using var h = ReferenceEquals(b, cached.Head) ? null : cached.Head;
            using var g = ReferenceEquals(f, fresh.Head) ? null : fresh.Head;
            Assert.Equal(Pixels.From(f).Data, Pixels.From(b).Data);
            Assert.Equal(Pixels.From(fresh.Head).Data, Pixels.From(cached.Head).Data);
        }
        var e = Editor(160);
        var stale = e.SnapshotRenderer();
        var first = stale();
        Assert.Same(first.Head, first.Body);
        first.Body.Dispose();
        Check(e);
        e.HeadBox = new(.1f, .2f, .7f, .8f);
        Check(e);
        e.BeginStroke(true, .1, .5, .5);
        e.EndStroke();
        Check(e);
        using var late = stale().Body;
        Check(e);
        e.Undo();
        Check(e);
        e.Redo();
        Check(e);
        e.ResetStrokes();
        Check(e);
        Check(Editor(45));
    }
}
