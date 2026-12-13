using System.Text;
using Tufty.App;
using Tufty.Core;

// Tufty（Windows 版）。用法：
//   Tufty                                   桌宠出来（右键桌宠 → 退出 Tufty）
//   Tufty --self-test-actions [--out <文件夹>]
//       动作自测：在窗口上玩、几只之间、电脑联动。会改数据，只能在数据副本上跑：
//       先设 DESKPET_DATA_DIR=<副本文件夹>（和 Mac 一样）
// 开发时运行一律设 DESKPET_DATA_DIR，不碰真的数据

Console.OutputEncoding = Encoding.UTF8;
string? command = args.FirstOrDefault();
string outDir = Path.Combine(Path.GetTempPath(), "tufty-w3");
for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--out") outDir = args[i + 1];

var store = new PetStore(PetStore.DefaultRoot());

switch (command)
{
    case null:
    {
        using var app = new TuftyApp(store);
        app.Run();
        return 0;
    }
    case "--self-test-actions":
    {
        if (!PetStore.IsTestCopy)
        {
            Console.WriteLine($"自测会修改数据，只能在数据副本上跑：先设 {PetStore.DataDirVariable}=<副本文件夹>，再运行 Tufty --self-test-actions");
            return 2;
        }
        using var app = new TuftyApp(store);
        return new ActionsSelfTest(app, outDir).Run();
    }
    default:
        Console.WriteLine("用法见 Program.cs 开头的说明");
        return 2;
}
