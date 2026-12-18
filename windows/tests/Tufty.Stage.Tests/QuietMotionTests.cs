using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage.Tests;

public class QuietMotionTests
{
    [Fact]
    public void ClockSurvivesIdleRestartAndYieldsToFocus()
    {
        var s = new RigState { T = 2.4, ModeTime = 1, Mode = PetMode.Idle };
        Assert.Equal(1, s.QuietGesture.Turn);
        s.BlinkSeed = 15.1;
        Assert.Equal(-1, s.QuietGesture.Turn);
        s.T = 9.2; s.BlinkSeed = 0;
        Assert.Equal(1, s.QuietGesture.Lift);
        s.Look = new Vec(.25, 0);
        Assert.Equal(.5, s.QuietGesture.Lift);
        s.Look = new Vec(0, .5);
        Assert.Equal(default, s.QuietGesture);
        s.Look = default;
        s.Talking = true;
        Assert.Equal(default, s.QuietGesture);
        s.Talking = false; s.Hungry = true;
        Assert.Equal(default, s.QuietGesture);
        s.Hungry = false; s.Holding = PropKind.Book;
        Assert.Equal(default, s.QuietGesture);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    public void InterruptionsStartAtLastOutputAndPhysicsCutsThrough(int hz)
    {
        PoseBlend<double> blend = default;
        double Draw(PetMode mode, double age, double target) =>
            blend.Sample(new RigState { Mode = mode, ModeTime = age }, target, static (a,b,k) => a + (b-a)*k);
        double previous = Draw(PetMode.Walking, 1, 5);
        foreach (var m in new[] { PetMode.Idle, PetMode.Sitting, PetMode.Lying, PetMode.Sleeping, PetMode.Stretching, PetMode.Walking })
        {
            double target = previous + 10;
            Assert.Equal(previous, Draw(m, 0, target));
            previous = Draw(m, 2d / hz, target);
            Assert.InRange(previous, target - 9.99999, target - .001);
        }
        foreach (var m in new[] { PetMode.Dragging, PetMode.Falling, PetMode.Rolling })
        {
            Draw(PetMode.Idle, .01, 1);
            Assert.Equal(42, Draw(m, 0, 42));
            Assert.Equal(0, Draw(PetMode.Idle, 0, 0));
        }
    }

    [Fact]
    public void InterruptedRestKeepsHitAndHeadAlignedAcrossTheSwitch()
    {
        using var head = MochiPainter.DefaultHead();
        using var surface = SKSurface.Create(new SKImageInfo(480, 470));
        foreach (var style in new[] { PetStyle.Hoodie, PetStyle.Suit, PetStyle.Uniform })
        foreach (int variant in new[] { 0, 1 })
        {
            using var look = PetLooks.Make(style, head, PetDefaults.Shirt, PetDefaults.Skin);
            var s = new RigState { Mode = PetMode.Sitting, T = 4, ModeTime = 1, Facing = 1, Squash = 1, Variant = variant };
            void Draw() => look.Draw(surface.Canvas, new SKPoint(240, 360), 1, s);
            Draw();
            foreach (var mode in new[] { PetMode.Lying, PetMode.Idle, PetMode.Sitting })
            {
                var hit = look.HitRect;
                var face = look.HeadRect;
                s.Mode = mode;
                s.ModeTime = 0;
                Draw();
                Assert.Equal(hit, look.HitRect);
                Assert.Equal(face, look.HeadRect);
                s.ModeTime = .1;
                Draw();
            }
        }
    }

    [Fact]
    public void AllRigsReturnToIdleWithoutRootJumps()
    {
        using var head = MochiPainter.DefaultHead();
        using var surface = SKSurface.Create(new SKImageInfo(640, 640));
        foreach (var builtin in new[] { true, false })
        foreach (var item in BodyCatalog.All)
        {
            using var look = PetLooks.Make(item.Id, head, PetDefaults.Shirt, PetDefaults.Skin, head, dango: builtin);
            foreach (var size in new[] { .7, 1, 1.5 })
            foreach (var mode in new[] { PetMode.Walking, PetMode.Sitting, PetMode.Sleeping, PetMode.Lying })
            foreach (int variant in new[] { 0, 1 })
            {
                var s = new RigState { Mode = mode, T = 4, ModeTime = 1, Facing = 1, WalkPhase = 1.5, Squash = 1, Variant = variant };
                look.Draw(surface.Canvas, new SKPoint(320, 490), size, s);
                var before = look.Root;
                s.Mode = PetMode.Idle; s.ModeTime = 0;
                look.Draw(surface.Canvas, new SKPoint(320, 490), size, s);
                foreach (var p in new[] { SKPoint.Empty, new SKPoint(-50, 145), new SKPoint(50, 145) })
                {
                    var d = before.MapPoint(p) - look.Root.MapPoint(p);
                    Assert.True(d.Length < .001, $"{builtin} {item.Id} {mode} {variant}: {d}");
                }
            }
        }
    }
}
