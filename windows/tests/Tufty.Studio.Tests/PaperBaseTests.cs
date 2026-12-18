using SkiaSharp;
using Tufty.Core;

namespace Tufty.Studio.Tests;

public class PaperBaseTests
{
    static Pixels Sample(int w = 120, int h = 160) =>
        ImageKit.Render(w, h, c => c.Clear(new SKColor(140, 60, 20)));

    static byte Alpha(Pixels p, int x, int y) => p.Data[(y * p.W + x) * 4 + 3];

    [Fact]
    public void ArcKeepsCenterAndDoesNotChangeOriginalOrReapplyToEdits()
    {
        var px = Sample(800, 1200);
        var draft = new CutoutDraft(px, px, new(new(210, 120, 590, 530), null));
        var e = new CutoutEditor(draft);
        var original = (byte[])px.Data.Clone();
        var cached = e.SnapshotRenderer();
        var a = cached();
        using var h = a.Head;
        using var b = a.Body;
        var bytes = Pixels.From(b);
        Assert.Equal(680, b.Height);
        Assert.True(Alpha(bytes, 25, 630) < 10);
        Assert.True(Alpha(bytes, bytes.W / 2, 655) > 240);
        Assert.Equal(original, px.Data);
        e.HeadBox = new(.1f, .02f, .75f, .5f);
        void Check(bool arc)
        {
            var saved = e.SnapshotRenderer()();
            var reopened = new CutoutEditor(draft, e.Edits).MakeAssets();
            using var h1 = saved.Head;
            using var h2 = reopened.Head;
            using var b1 = saved.Body;
            using var b2 = reopened.Body;
            Assert.Equal(Pixels.From(b1).Data, Pixels.From(b2).Data);
            Assert.Equal(arc, bytes.Data.AsSpan().SequenceEqual(Pixels.From(b1).Data));
        }
        Check(true);
        e.BeginStroke(false, .03, .95, .98);
        e.EndStroke();
        Check(false);
        e.Undo(); Check(true);
        e.Redo(); Check(false);
        e.ResetStrokes(); Check(true);
    }

    [Theory]
    [InlineData(120, 157, 90)]
    [InlineData(31, 160, 90)]
    [InlineData(120, 160, 50)]
    [InlineData(120, 160, 150)]
    public void RejectsCompleteSmallOrTooClose(int width, int bottom, int chin)
    {
        var p = Sample();
        Assert.Same(p, PhotoCutter.PaperBase(p, p, new(0, 0, width, bottom), new(38, 28, 78, chin), []));
    }

    [Fact]
    public void NoFaceOrSeparatedFeetKeepOriginal()
    {
        var p = Sample();
        SKRectI box = new(0, 0, p.W, p.H);
        Assert.Same(p, PhotoCutter.PaperBase(p, p, box, null, []));
        for (int i = 48; i < 72; i++) p.Data[(159 * 120 + i) * 4 + 3] = 0;
        Assert.Same(p, PhotoCutter.PaperBase(p, p, box, new(35, 32, 80, 94), []));
    }

    [Theory]
    [InlineData(54, 100, true)]
    [InlineData(53, 100, false)]
    [InlineData(54, 99, false)]
    public void LastRowThresholdUsesContiguousAlpha(int length, byte alpha, bool crop)
    {
        var p = Sample();
        for (int i = 0; i < p.W; i++) p.Data[(157 * 120 + i) * 4 + 3] = i < length ? alpha : (byte)0;
        Assert.Equal(crop, !ReferenceEquals(p, PhotoCutter.PaperBase(p, p, new(0, 0, 120, 158), new(25, 60, 84, 92), [])));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RadiusProtectsEvenOutsideShallowerCloseUpArc(bool erase)
    {
        var p = Sample();
        var stroke = new CutoutStroke { Erase = erase, Radius = .04, Points = [(.3, .82)] };
        SKRect face = new(30, 50, 90, 120);
        SKRectI box = new(0, 0, 120, 160);
        Assert.Same(p, PhotoCutter.PaperBase(p, p, box, face, [stroke]));
        stroke.Points = [(.3, .5)];
        Assert.NotSame(p, PhotoCutter.PaperBase(p, p, box, face, [stroke]));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void TwoPortraitsUseRealBoundaryAndRejectWeakEvidence(int side)
    {
        var p = ImageKit.Render(240, 180, c =>
        {
            c.Clear(SKColors.Black);
            using var fill = new SKPaint { Color = SKColors.White };
            c.DrawRect(120, 0, 120, 180, fill);
        });
        int x = side == 1 ? 65 : 175;
        var f = new FaceFound(SKRect.Create(x - 45, 28, 90, 90), .94f, [], Enumerable.Repeat(new SKPoint(x, 73), 478).ToArray());
        var other = SKRect.Create(240 - x - 45, 32, 90, 90);
        var mask = new Plane(240, 180, 1);
        PortraitSeam.Separate(p, mask, f, other, .55f);
        Assert.Equal(1f, mask[240 - x, 90]);
        PortraitSeam.Separate(Sample(240, 180), mask, f, other, .96f);
        Assert.Equal(1f, mask[240 - x, 90]);
        PortraitSeam.Separate(p, mask, f, other, .96f);
        Assert.Equal(1f, mask[x, 90]);
        Assert.Equal(0f, mask[240 - x, 90]);
    }
}
