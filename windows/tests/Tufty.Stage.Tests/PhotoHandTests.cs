using SkiaSharp;
using Tufty.Core;
using static Tufty.Stage.ChibiLook.Hand;

namespace Tufty.Stage.Tests;

public class PhotoHandTests
{
    [Fact]
    public void EatingFistsStayApartThroughTheEntireChew()
    {
        // 左拳最靠中线的轮廓加半个手部线宽。右拳为关于身体中线的镜像。
        for (int i = 100; i >= 0; i--)
        {
            using var fist = ChibiLook.HandPath(Grip);
            var angle = (float)ChibiLook.EatingAngle(i / 100.0);
            fist.Transform(SKMatrix.CreateRotation(angle));
            float gap = 2 * (ChibiLook.ShoulderX - fist.TightBounds.Right - ChibiLook.HandLineWidth / 2);
            Assert.True(gap > 0, $"chew={i}% gap={gap}");
        }
    }

    [Fact]
    public void IndependentGesturesAndPropPrecedence()
    {
        var s = new RigState { Mode = PetMode.Docked, Reveal = .5, Facing = -1 };
        Assert.Equal((Rest, Rest), ChibiLook.Hands(s));
        s.Reveal = .501;
        Assert.Equal((Open, Rest), ChibiLook.Hands(s));
        s.Facing = 1;
        Assert.Equal((Rest, Open), ChibiLook.Hands(s));
        foreach (var mode in Enum.GetValues<PetMode>())
        {
            s.Mode = mode;
            s.Holding = PropKind.Fan;
            Assert.Equal((Grip, Rest), ChibiLook.Hands(s));
            s.Holding = PropKind.Sign;
            Assert.Equal((Rest, Grip), ChibiLook.Hands(s));
            s.Holding = PropKind.File;
            Assert.Equal((Grip, Grip), ChibiLook.Hands(s));
            s.Holding = PropKind.Book;
            Assert.Equal((Grip, Grip), ChibiLook.Hands(s));
            s.Holding = PropKind.Keyboard;
            Assert.Equal((Open, Open), ChibiLook.Hands(s));
            s.Holding = null;
            s.Reveal = .5;
            var expected = mode switch
            {
                PetMode.Eating or PetMode.Rolling => Grip,
                PetMode.Dragging or PetMode.Falling or PetMode.Happy or PetMode.Excited or PetMode.Stretching => Open,
                _ => Rest
            };
            Assert.Equal((expected, expected), ChibiLook.Hands(s));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void CachedHandsReturnToOriginalAcrossScaleAndTransitions(int index)
    {
        var style = new[] { PetStyle.Hoodie, PetStyle.Suit, PetStyle.Uniform }[index];
        using var head = MochiPainter.DefaultHead();
        using var look = ChibiLook.Make(head, style, PetDefaults.Shirt, PetDefaults.Skin);
        using var canvas = SKSurface.Create(new SKImageInfo(520, 520));
        string Frame(PetMode mode, double scale, double facing = 1, PropKind? prop = null)
        {
            canvas.Canvas.Clear(SKColors.Transparent);
            look.Draw(canvas.Canvas, new SKPoint(260, 460), scale,
                new RigState { Mode = mode, T = .45, ModeTime = .1, Squash = 1, Facing = facing, Reveal = .75, Holding = prop });
            using var image = canvas.Snapshot();
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png.AsSpan()));
        }
        var idle = Frame(PetMode.Idle, 1);
        var eat = Frame(PetMode.Eating, 1);
        var happy = Frame(PetMode.Happy, 1);
        Assert.Equal(3, new[] { idle, eat, happy }.Distinct().Count());
        Assert.NotEqual(Frame(PetMode.Docked, 1, -1), Frame(PetMode.Docked, 1, 1));
        foreach (var p in Enum.GetValues<PropKind>()) Frame(PetMode.Idle, 1, prop: p);
        foreach (var mode in Enum.GetValues<PetMode>()) Frame(mode, 2);
        Assert.Equal(eat, Frame(PetMode.Eating, 1));
        Assert.Equal(happy, Frame(PetMode.Happy, 1));
        Assert.Equal(idle, Frame(PetMode.Idle, 1));
    }
}
