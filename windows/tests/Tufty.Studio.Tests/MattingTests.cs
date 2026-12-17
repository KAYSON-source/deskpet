using SkiaSharp;
using Tufty.Core;
using Tufty.Studio;

namespace Tufty.Studio.Tests;

/// 和 Mac 版 Tests/PetStudioTests/MattingTests.swift 对应，再加 Windows 这边自己的几条。
/// 要用模型的几条：模型文件不在仓库里（太大），这台电脑上没有模型就只跑不用模型的部分
public class MattingTests
{
    static string Temp(string name)
    {
        var dir = Path.Combine(Path.GetTempPath(), "tufty-studio-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, name);
    }

    /// 模型文件夹：TUFTY_MODELS_DIR，或者 文档\Tufty-models。没有 → null
    static string? Models()
    {
        var d = Environment.GetEnvironmentVariable("TUFTY_MODELS_DIR")
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Tufty-models");
        return File.Exists(Path.Combine(d, "modnet", "model.onnx")) && File.Exists(Path.Combine(d, "mediapipe-face", "face_landmarks_detector.onnx")) ? d : null;
    }

    static void SavePng(Pixels px, string path) => px.SavePng(path);

    /// 读不了的文件：给出「无法读取这张图片」，不会崩（读图在加载模型之前，没有模型也能测）
    [Fact]
    public void MattingRejectsUnreadableFile()
    {
        var u = Temp("broken.jpg");
        File.WriteAllText(u, "not an image");
        using var cutter = new PhotoCutter(Path.Combine(Path.GetTempPath(), "no-models-here"));
        var e = Assert.Throws<MattingException>(() => cutter.Process(u));
        Assert.Equal("matting.error.cannotLoad", e.Key);
        Assert.Equal(Text.One("matting.error.cannotLoad"), e.Message);
        Assert.False(string.IsNullOrWhiteSpace(e.Message));
    }

    /// 一张什么都没有的纯色图：告诉你没找到人物
    [Fact]
    public void MattingRejectsEmptyPhoto()
    {
        if (Models() is not { } m) return;
        var u = Temp("blank.png");
        SavePng(ImageKit.Render(400, 300, c => c.Clear(new SKColor(242, 242, 242))), u);
        using var cutter = new PhotoCutter(m);
        var e = Assert.Throws<MattingException>(() => cutter.Process(u));
        Assert.Equal("matting.error.noSubject", e.Key);
    }

    /// 有明显主体的图（浅色背景上一个「小人」）：MODNet 只认真人，画出来的小人认不认得出看模型，
    /// 认出来了就要抠出来、头和全身都带贴纸白边；认不出要给「没找到人物」，不能崩（Mac 版同一条也是这样放宽的）
    [Fact]
    public void MattingCutsOutAClearSubject()
    {
        if (Models() is not { } m) return;
        var u = Temp("figure.png");
        SavePng(ImageKit.Render(600, 800, c =>
        {
            c.Clear(new SKColor(237, 237, 237));
            using var skin = new SKPaint { Color = new SKColor(230, 184, 153), IsAntialias = true };
            c.DrawOval(SKRect.Create(230, 120, 140, 160), skin);                                  // 头
            using var shirt = new SKPaint { Color = new SKColor(38, 89, 191) };
            c.DrawRect(SKRect.Create(190, 270, 220, 330), shirt);                                 // 身体
            using var legs = new SKPaint { Color = new SKColor(51, 51, 51) };
            c.DrawRect(SKRect.Create(210, 590, 70, 150), legs); c.DrawRect(SKRect.Create(320, 590, 70, 150), legs);
        }), u);
        using var cutter = new PhotoCutter(m);
        PetAssets a;
        try { a = cutter.Process(u); }
        catch (MattingException e) { Assert.Equal("matting.error.noSubject", e.Key); return; }
        Assert.True(a.Body.Width > 100 && a.Body.Height > 100);
        Assert.True(a.Head.Width > 20 && a.Head.Height > 20);
    }

    // —— Windows 自己加的（不用模型） ——

    /// 合照：只要和脸连着的那个人，旁边的人不要
    [Fact]
    public void GroupPhotoKeepsThePersonWithTheFace()
    {
        int w = 120, h = 60;
        var person = new Plane(w, h);
        for (int y = 10; y < 50; y++)
        {
            for (int x = 10; x < 40; x++) person.V[y * w + x] = 0.95f;      // 有脸的人
            for (int x = 80; x < 110; x++) person.V[y * w + x] = 0.95f;     // 旁边的人
        }
        var face = new FaceFound(SKRect.Create(15, 12, 20, 20), 0.9f, new SKPoint[6], new SKPoint[478]);
        var chosen = PhotoCutter.PersonAt(person, face);
        Assert.Equal(1, chosen[25, 30]);
        Assert.Equal(0, chosen[95, 30]);
        // 没有脸：两个人都要
        var all = PhotoCutter.PersonAt(person, null);
        Assert.Equal(1, all[95, 30]);
        // 粗蒙版：旁边那个人也去掉了
        var coarse = Matting.CoarseMask(chosen, person);
        Assert.Equal(0, coarse[95, 30]);
        Assert.Equal(0.95f, coarse[25, 30]);
    }

    [Fact]
    public void NeckFadeOnlySoftensCenterOfBorder()
    {
        var src = ImageKit.Render(200, 200, c => c.Clear(SKColors.Teal));
        var plain = ImageKit.Sticker(src, 9);
        var faded = ImageKit.Sticker(src, 9, neck: true);
        static byte Alpha(Pixels p, int x, int y) => p.Data[(y * p.W + x) * 4 + 3];
        Assert.True(Alpha(faded, 118, 221) < Alpha(plain, 118, 221));
        Assert.Equal(Alpha(plain, 40, 221), Alpha(faded, 40, 221));
        Assert.Equal(255, Alpha(faded, 118, 216));
    }

    [Fact]
    public void NoFaceFallbackMatchesSaveAndPreviewCanCancel()
    {
        var src = ImageKit.Render(760, 800, c => c.Clear(SKColors.Teal));
        var draft = new CutoutDraft(src, Enumerable.Repeat((byte)255, 760 * 800).ToArray());
        var editor = new CutoutEditor(draft);
        Assert.Null(editor.HeadPreview());
        var preview = editor.StickerPreview()!;
        using var body = editor.MakeAssets().Body;
        Assert.Equal(680, preview.H);
        Assert.Equal(preview.Data, Pixels.From(body).Data);
        Assert.Throws<OperationCanceledException>(() =>
            CutoutEditor.RenderPreview(src, editor.Mask, 760, 800, false, new CancellationToken(true)));
    }

    [Fact]
    public void JawRetainsSideHairInOffsetCrop()
    {
        var face = new CutoutDraft.FaceInfo(SKRect.Create(100,70,100,100),
            [new(100,120), new(120,149), new(135,166), new(150,170), new(165,166), new(180,149), new(200,120)]);
        var crop = SKRectI.Create(50,30,200,200);
        using var path = PhotoCutter.HeadClipPath(face,crop);
        Assert.True(path.Contains(47,126) && path.Contains(153,126));
        Assert.True(path.Contains(100,139));
        Assert.False(path.Contains(100,150));
        using var fallback = PhotoCutter.HeadClipPath(face with { Contour = [new(150,170)] },crop);
        Assert.True(fallback.Contains(100,135));
        Assert.False(fallback.Contains(100,160));
    }

    [Fact]
    public void EditorPreviewAndFinalPreserveHolesAtFullResolution()
    {
        var src = ImageKit.Render(800,1000,c => c.Clear(SKColors.Teal));
        var mask = Enumerable.Repeat((byte)255,800000).ToArray();
        for (int y=300; y<500; ++y) Array.Clear(mask,y*800+300,200);
        var d = new CutoutDraft(src,mask);
        var editor = new CutoutEditor(d) { HeadBox = SKRect.Create(0,0,1,.8f) };
        var preview = editor.HeadPreview()!;
        Assert.Equal(476,preview.W);
        Assert.Equal(0,preview.Data[(preview.H/2*preview.W+preview.W/2)*4+3]);
        var a = editor.MakeAssets();
        using var head = a.Head;
        using var body = a.Body;
        Assert.Equal(preview.W,head.Width);
        Assert.Equal(680,body.Height);
        Assert.True(preview.Data.AsSpan().SequenceEqual(Pixels.From(head).Data));
    }

    /// 头部贴纸：下巴以下（脖子、衣服）切掉，下巴以上（脸、头发）留着
    [Fact]
    public void HeadStickerCutsBelowTheChin()
    {
        // 300×400 的原图：上面一个「头」（圆），下面一个「身体」（方块），全都抠出来了
        var src = ImageKit.Render(300, 400, c =>
        {
            using var p = new SKPaint { Color = new SKColor(200, 160, 140), IsAntialias = true };
            c.DrawCircle(150, 110, 70, p);
            c.DrawRect(SKRect.Create(60, 170, 180, 230), p);
        });
        var mask = new byte[300 * 400];
        for (int i = 0; i < mask.Length; i++) mask[i] = src.Data[i * 4 + 3];
        // 脸框：下巴在 y = 170
        var d = new CutoutDraft(src, mask, SKRect.Create(100, 70, 100, 100));
        var head = PhotoCutter.HeadSticker(d, d.Masked, null);
        Assert.NotNull(head);
        // 贴纸 = 裁掉透明边后两侧各加 18 像素的边。头高 = 圆顶（y 40）到切的地方，不能一直到身体底（y 400）
        int contentH = head.H - 36;
        Assert.True(contentH < 200, $"头的高度 {contentH}：身体没切掉");
        Assert.True(contentH > 120, $"头的高度 {contentH}：脸被切掉太多");
        // 头框往下多留了一点，框里有一小条比头宽的肩膀（x 60…240）：按下巴切了，就只剩头那么宽（圆的直径 140）
        int contentW = head.W - 36;
        Assert.True(contentW < 160, $"头的宽度 {contentW}：肩膀没切掉");
        // 没有脸、也没框：不单独出头
        var noFace = new CutoutDraft(src, mask);
        Assert.Null(PhotoCutter.HeadSticker(noFace, noFace.Masked, null));
        // 没有脸但手动框了：按框裁
        var boxed = PhotoCutter.HeadSticker(noFace, noFace.Masked, new SKRect(0.2f, 0.05f, 0.8f, 0.45f));
        Assert.NotNull(boxed);
    }

    /// 稀疏头发比边缘带宽：模型拿不准（0.7）的那一条，Mac 的做法当成全实，头发缝里透出的蓝背景留在头发上。
    /// Windows 的做法：那一条也按颜色重算透明度，再去掉背景色（测试照片头顶那块深蓝，2026-12-14 复查发现）
    [Fact]
    public void SparseHairDropsTheBackgroundColour() => SparseHair([48, 116, 179], colourful: true);

    /// 背景和头发颜色差不多（深灰墙、黑头发）：颜色分不清，就信模型自己给的半透明，不当成全实
    [Fact]
    public void SparseHairOnASimilarBackgroundStaysSoft() => SparseHair([38, 26, 24], colourful: false);

    static void SparseHair(byte[] bg, bool colourful)
    {
        const int w = 200, h = 400;
        byte[] hair = [35, 22, 20];
        var data = new byte[w * h * 4];
        var coarse = new Plane(w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                // 190 行以上是蓝背景；190–200 行是稀疏头发（一半头发一半背景，模型给 0.7）；200 行以下是浓密的头发
                float mix = y < 190 ? 0 : y < 200 ? 0.5f : 1;
                for (int c = 0; c < 3; c++) data[i * 4 + c] = (byte)Math.Round(bg[c] + (hair[c] - bg[c]) * mix);
                data[i * 4 + 3] = 255;
                coarse.V[i] = y < 190 ? 0 : y < 200 ? 0.7f : 1;
            }
        var src = new Pixels(w, h, data);
        (float A, float B) At(Pixels p, int x, int y)
        {
            int i = (y * w + x) * 4;
            float a = p.Data[i + 3] / 255f;
            return (a, a > 0 ? p.Data[i + 2] / a : 0);   // 透明度、反预乘后的蓝色
        }

        // Mac 的做法：边缘带（4 像素）以外的稀疏头发当成全实（蓝背景时蓝色留着）
        var mac = At(Matting.Refine(src, coarse, Matting.HairOptions.MacOnly), 100, 197);
        Assert.True(mac.A > 0.95f, $"Mac 做法：透明度 {mac.A:0.00}");
        if (colourful) Assert.True(mac.B > 80, $"Mac 做法：蓝 {mac.B:0}");
        if (!colourful)
        {
            // 颜色分不清：透明度跟着模型的 0.7（拉伸后约 0.73），不是全实
            var (a, _) = At(Matting.Refine(src, coarse), 100, 197);
            Assert.InRange(a, 0.6f, 0.85f);
            return;
        }

        // Windows：半透明，颜色是头发本来的颜色（不带蓝）
        var win = Matting.Refine(src, coarse);
        foreach (int y in new[] { 194, 197 })
        {
            var (a, b) = At(win, 100, y);
            Assert.InRange(a, 0.3f, 0.7f);
            Assert.True(b < 60, $"第 {y} 行还带着蓝色：{b:0}");
        }
        // 浓密的头发和背景不受影响
        Assert.True(At(win, 100, 260).A > 0.99f);
        Assert.True(At(win, 100, 120).A < 0.01f);
    }
}
