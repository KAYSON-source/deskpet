using System.Text.Json;
using System.Text.Json.Nodes;
using SkiaSharp;

namespace Tufty.Core.Tests;

/// 每个测试一个独立的临时数据文件夹，测完删掉
public sealed class TempStore : IDisposable
{
    public readonly string Dir = Path.Combine(Path.GetTempPath(), "TuftyCoreTests-" + Guid.NewGuid().ToString("N"));
    public readonly PetStore Store;

    public TempStore() => Store = new PetStore(Dir);

    public string PathOf(params string[] parts) => Path.Combine([Dir, .. parts]);

    public void Write(string name, string text) => File.WriteAllText(PathOf(name), text);

    public void Dispose()
    {
        // 防空：只删自己建的、名字对得上的临时文件夹
        if (Dir.Contains("TuftyCoreTests-") && Directory.Exists(Dir)) Directory.Delete(Dir, recursive: true);
    }

    public static string CopyOf(string fixture)
    {
        string dst = Path.Combine(Path.GetTempPath(), "TuftyCoreTests-" + Guid.NewGuid().ToString("N"));
        foreach (var f in Directory.GetFiles(fixture, "*", SearchOption.AllDirectories))
        {
            string to = Path.Combine(dst, Path.GetRelativePath(fixture, f));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(f, to);
        }
        return dst;
    }
}

public static class Fixture
{
    public static string MacData => Path.Combine(AppContext.BaseDirectory, "Fixtures", "mac-data");
}

public static class Img
{
    /// 一张纯红的图
    public static SKImage Red(int w, int h)
    {
        using var s = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        s.Canvas.Clear(SKColors.Red);
        return s.Snapshot();
    }

    public static PetAssets Assets(Rgb? shirt = null) =>
        new(Red(4, 6), Red(8, 10), shirt ?? new Rgb(0.1, 0.2, 0.3), new Rgb(0.9, 0.8, 0.7), hasFace: true);
}

public static class JsonCompare
{
    /// 两份 JSON 意思一样（键的顺序、数字写成 1 还是 1.0 不算差别）
    public static bool Same(JsonNode? a, JsonNode? b) => (a, b) switch
    {
        (null, null) => true,
        (JsonObject x, JsonObject y) => x.Count == y.Count && x.All(p => y.TryGetPropertyValue(p.Key, out var v) && Same(p.Value, v)),
        (JsonArray x, JsonArray y) => x.Count == y.Count && x.Zip(y).All(p => Same(p.First, p.Second)),
        (JsonValue x, JsonValue y) when x.GetValueKind() == JsonValueKind.Number && y.GetValueKind() == JsonValueKind.Number
            => x.GetValue<double>() == y.GetValue<double>(),
        (JsonValue x, JsonValue y) => x.GetValueKind() == y.GetValueKind() && x.ToJsonString() == y.ToJsonString(),
        _ => false,
    };
}
