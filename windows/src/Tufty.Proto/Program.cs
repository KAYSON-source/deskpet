using System.Text;
using Tufty.Proto;
using Tufty.Stage;
using Tufty.Stage.Prototype;

// W0 小样。用法：
//   TuftyProto walk                      小样 1：团子在任务栏上走（右键团子 → 退出）
//   TuftyProto perch                     小样 2：团子跳到窗口顶上坐着，挪窗口跟着走
//   TuftyProto screens [--pretend-dpi \\.\DISPLAY2=144]   小样 3：在两块屏幕之间走来走去
//   TuftyProto --screens                 列出屏幕和任务栏
//   TuftyProto --self-test-walk    [--seconds 30] [--out <文件夹>]
//   TuftyProto --self-test-perch   [--out <文件夹>]
//   TuftyProto --self-test-screens [--out <文件夹>]
//   TuftyProto --render-poses <文件夹>   各种姿势 × 缩放出图（只画团子自己，不截屏）
//   TuftyProto --render-dango <文件夹>   C 版内置团子：十二种表情、六套造型 × 十四组动作 × 四种缩放，检查出界和姿势跳变
//   TuftyProto --matting-lab <照片或照片文件夹> <输出文件夹> [<模型文件夹>]
//       抠图对比：几种模型 / 做法并排出图（模型文件夹默认是 文档\Tufty-models）。照片只在本机处理
//   TuftyProto --ui-sample <输出文件夹> [<头像 png>]
//       界面样板页：3 种语言 × 5 种风格 × 浅色 / 深色出图（不开窗口）
//   TuftyProto --ui-panel <输出文件夹> [<头像 png>]
//       托盘面板：6 种情况 × 3 种语言 × 5 种风格 × 浅色 / 深色出图
//   TuftyProto --ui-pets <输出文件夹> [<头像 png>] [<情况,情况…>]
//   TuftyProto --ui-chat <输出文件夹> [<头像 png>|none] [<语言,…>] [<风格,…>]
//   TuftyProto --ui-onboarding <输出文件夹> [<页,…>] [<语言,…>] [<风格,…>]
//   TuftyProto --ui-settings <输出文件夹> [<情况,…>] [<语言,…>] [<风格,…>]
//   TuftyProto --ui-create <输出文件夹> <照片> [<情况,…>] [<语言,…>] [<风格,…>]（模型在 文档\Tufty-models）
//       我的桌宠：卡片墙、几种详情 × 3 种语言 × 5 种风格 × 浅色 / 深色出图
//   TuftyProto --icon-lab <输出文件夹> <符号名>...
//       图标对比：候选图标和旁边的系统图标放一起，各种大小、在属性条和快捷方块里
//   TuftyProto --font-lab <输出文件夹> [<字体文件夹>]
//       字体对比：圆体、衬线体的候选并排出图（字体文件夹默认是 文档\Tufty-fonts）

Console.OutputEncoding = Encoding.UTF8;
var opts = Options.Parse(args);

switch (opts.Command)
{
    case "--screens":
        foreach (var s in Screens.Read()) Console.WriteLine(s);
        if (Taskbar.Read() is { } tb) Console.WriteLine($"任务栏：{tb.edge} {tb.rect}{(tb.autoHide ? "（自动隐藏）" : "")}");
        return 0;
    case "walk" or "perch" or "screens":
    {
        var demo = opts.Command switch { "perch" => Demo.Perch, "screens" => Demo.Screens, _ => Demo.Walk };
        using var app = new PetApp(demo);
        foreach (var (k, v) in opts.PretendDpi) app.PretendDpi[k] = v;
        app.ReadScreens();
        app.PlaceOnFloor(app.Primary, 0.5);
        Console.WriteLine("团子出来了。拖它、扔它都行；右键团子 → 退出小样");
        app.Run();
        return 0;
    }
    case "--self-test-walk": return SelfTests.Walk(opts);
    case "--self-test-perch": return SelfTests.Perch(opts);
    case "--self-test-screens": return SelfTests.ScreensTest(opts);
    case "--render-looks": return SelfTests.RenderLooks(opts.Rest.FirstOrDefault() ?? opts.Out, opts.Rest.Skip(1).FirstOrDefault());
    case "--render-props": return SelfTests.RenderProps(opts.Rest.FirstOrDefault() ?? opts.Out, opts.Rest.Skip(1).FirstOrDefault());
    case "--render-outfits": return SelfTests.RenderOutfits(opts.Rest.FirstOrDefault() ?? opts.Out, opts.Rest.Skip(1).FirstOrDefault());
    case "--render-poses": return SelfTests.RenderPoses(opts.Rest.FirstOrDefault() ?? opts.Out);
    case "--render-dango": return DangoSheet.Render(opts.Rest.FirstOrDefault() ?? opts.Out);
    case "--bench-dango": return DangoSheet.Bench();
    case "--bench-draw": return SelfTests.BenchDraw();
    case "--ui-sample" when args.Length >= 2:
        foreach (var f in Tufty.UI.Gallery.Sample(args[1], args.Length >= 3 ? args[2] : null)) Console.WriteLine($"  → {f}");
        return 0;
    case "--ui-panel" when args.Length >= 2:
        foreach (var f in Tufty.UI.Gallery.Panel(args[1], args.Length >= 3 ? args[2] : null)) Console.WriteLine($"  → {f}");
        return 0;
    case "--ui-pets" when args.Length >= 2:
    {
        // 头像图旁边有 body.png（--matting-lab 出的）就用它画全身照
        string? avatar = args.Length >= 3 ? args[2] : null;
        var portraits = SelfTests.SheetPortraits(avatar != null ? Path.GetDirectoryName(Path.GetFullPath(avatar)) : null);
        string[]? Pick(int i) => args.Length > i && args[i] != "all" ? args[i].Split(',') : null;
        foreach (var f in Tufty.UI.Gallery.Pets(args[1], avatar, Pick(3), Pick(4), Pick(5), portraits)) Console.WriteLine($"  → {f}");
    }
        return 0;
    case "--ui-panel-flat" when args.Length >= 2:
    {
        // 托盘面板扁平样稿评审图：--ui-panel-flat <dir> [头像.png] [语言,..|all] [风格,..|all]
        string[]? Pick(int i) => args.Length > i && args[i] != "all" ? args[i].Split(',') : null;
        var dangoHead = Tufty.Stage.PetLooks.DefaultAvatar(Tufty.Core.PetStyle.Hoodie);     // 缓存的，不释放
        using var data = dangoHead.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        var bmp = new System.Windows.Media.Imaging.BitmapImage();
        bmp.BeginInit(); bmp.StreamSource = new MemoryStream(data.ToArray()); bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bmp.EndInit(); bmp.Freeze();
        foreach (var f in Tufty.UI.Gallery.StickerPanel(args[1], args.Length >= 3 && args[2] != "none" ? args[2] : null, bmp, Pick(3), Pick(4))) Console.WriteLine($"  → {f}");
        return 0;
    }
    case "--ui-chat" when args.Length >= 2:
    {
        string[]? Pick(int i) => args.Length > i && args[i] != "all" ? args[i].Split(',') : null;
        // 托盘、聊天框里用的是这套造型的半身头像（缓存在 DangoHeads 里，不要释放）
        var av = Tufty.Stage.PetLooks.DefaultAvatar(Tufty.Core.PetStyle.Hoodie);
        using var avData = av.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        var dango = new System.Windows.Media.Imaging.BitmapImage();
        dango.BeginInit(); dango.StreamSource = new MemoryStream(avData.ToArray()); dango.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; dango.EndInit(); dango.Freeze();
        foreach (var f in Tufty.UI.Gallery.Chat(args[1], args.Length >= 3 && args[2] != "none" ? args[2] : null, dango, Pick(3), Pick(4))) Console.WriteLine($"  → {f}");
        return 0;
    }
    case "--ui-onboarding" when args.Length >= 2:
    {
        string[]? Pick(int i) => args.Length > i && args[i] != "all" ? args[i].Split(',') : null;
        using var mascotLook = Tufty.Stage.PetLooks.Make(Tufty.Core.PetStyle.Hoodie, null, Tufty.Core.PetDefaults.Shirt, Tufty.Core.PetDefaults.Skin, dango: true);
        using var still = Tufty.Stage.Portrait.Render(mascotLook, 2)!;
        using var data = still.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        var bmp = new System.Windows.Media.Imaging.BitmapImage();
        bmp.BeginInit(); bmp.StreamSource = new MemoryStream(data.ToArray()); bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bmp.EndInit(); bmp.Freeze();
        foreach (var f in Tufty.UI.Gallery.Onboarding(args[1], bmp, Pick(2), Pick(3), Pick(4))) Console.WriteLine($"  → {f}");
        return 0;
    }
    case "--ui-settings" when args.Length >= 2:
    {
        string[]? Pick(int i) => args.Length > i && args[i] != "all" ? args[i].Split(',') : null;
        foreach (var f in Tufty.UI.Gallery.Settings(args[1], Pick(2), Pick(3), Pick(4))) Console.WriteLine($"  → {f}");
        return 0;
    }
    case "--ui-create" when args.Length >= 3:
    {
        string[]? Pick(int i) => args.Length > i && args[i] != "all" ? args[i].Split(',') : null;
        string models = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Tufty-models");
        foreach (var f in CreateSheet.Render(args[1], args[2], models, Pick(3), Pick(4), Pick(5))) Console.WriteLine($"  → {f}");
        return 0;
    }
    case "--icon-lab" when args.Length >= 3:
        foreach (var f in Tufty.UI.IconLab.Render(args[1], args[2..], ["heart.fill", "moon.fill", "face.smiling", "photo"]))
            Console.WriteLine($"  → {f}");
        return 0;
    case "--font-lab" when args.Length >= 2:
    {
        string fonts = args.Length >= 3 ? args[2]
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Tufty-fonts");
        foreach (var f in Tufty.UI.FontLab.Render(args[1], fonts)) Console.WriteLine($"  → {f}");
        return 0;
    }
    case "--crown-lab" when args.Length >= 3:
    {
        string models = args.Length >= 4 ? args[3]
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Tufty-models");
        (string, Tufty.Studio.Matting.HairOptions)[] options =
        [
            ("0 现在（和 Mac 一样）", Tufty.Studio.Matting.HairOptions.MacOnly),
            ("5 拿不准的也重算（3 倍范围），取色 4 倍，分不清时信模型", new(3, 0.05f, 0.95f, 4, true)),
        ];
        Console.WriteLine($"  → {Tufty.Studio.MattingLab.Crown(args[1], args[2], models, Console.Out, options)}");
        return 0;
    }
    case "--matting-lab" when args.Length >= 3:
    {
        string models = args.Length >= 4 ? args[3]
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Tufty-models");
        string[] exts = [".jpg", ".jpeg", ".png", ".webp", ".bmp"];
        var photos = Directory.Exists(args[1])
            ? Directory.GetFiles(args[1]).Where(f => exts.Contains(Path.GetExtension(f).ToLowerInvariant())).Order().ToArray()
            : [args[1]];
        int failed = 0;
        foreach (var photo in photos)
        {
            var dir = photos.Length == 1 ? args[2] : Path.Combine(args[2], Path.GetFileNameWithoutExtension(photo));
            try
            {
                foreach (var f in Tufty.Studio.MattingLab.Compare(photo, dir, models, Console.Out)) Console.WriteLine($"  → {f}");
                Console.WriteLine($"  → {Tufty.Studio.MattingLab.Assets(photo, dir, models, Console.Out)}");
                Console.WriteLine($"  → {Tufty.Studio.MattingLab.Brush(photo, dir, models, Console.Out)}");
            }
            catch (Exception e) { failed++; Console.WriteLine($"  ✗ {Path.GetFileName(photo)}：{e.Message}"); }
        }
        return failed == 0 ? 0 : 1;
    }
    default:
        Console.WriteLine("用法见 Program.cs 开头的说明");
        return 2;
}

sealed class Options
{
    public string Command = "";
    public double Seconds = 30;
    public string Out = Path.Combine(Path.GetTempPath(), "tufty-w0");
    public Dictionary<string, int> PretendDpi = [];
    public List<string> Rest = [];

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--seconds": o.Seconds = double.Parse(args[++i]); break;
                case "--out": o.Out = args[++i]; break;
                case "--pretend-dpi":
                    var kv = args[++i].Split('=');
                    o.PretendDpi[kv[0]] = int.Parse(kv[1]);
                    break;
                default:
                    if (o.Command == "") o.Command = args[i]; else o.Rest.Add(args[i]);
                    break;
            }
        }
        return o;
    }
}
