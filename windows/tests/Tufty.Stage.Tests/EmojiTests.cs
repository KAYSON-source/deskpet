using SkiaSharp;

namespace Tufty.Stage.Tests;

public class EmojiTests
{
    /// emoji 画出来是彩色的（不是黑白的方块或者空白）
    [Theory]
    [InlineData("💤")]
    [InlineData("❤️")]
    [InlineData("🍙")]
    [InlineData("👋")]
    public void EmojiAreDrawnInColor(string e)
    {
        var img = Emoji.Image(e, 96);
        using var bmp = SKBitmap.FromImage(img);
        int colored = 0, visible = 0;
        for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++)
            {
                var c = bmp.GetPixel(x, y);
                if (c.Alpha < 128) continue;
                visible++;
                if (Math.Max(Math.Abs(c.Red - c.Green), Math.Max(Math.Abs(c.Green - c.Blue), Math.Abs(c.Red - c.Blue))) > 40) colored++;
            }
        Assert.True(visible > 96 * 96 / 10, $"{e} 几乎是空的：{visible}");
        Assert.True(colored > visible / 4, $"{e} 不是彩色的：{colored}/{visible}");
        var dir = Environment.GetEnvironmentVariable("TUFTY_SHOTS");
        if (dir != null) File.WriteAllBytes(Path.Combine(dir, $"emoji-{char.ConvertToUtf32(e, 0):x}.png"), img.Encode().ToArray());
    }
}
