# 生成 App 包用的图标（Assets\*.png）和 Tufty.ico：从 Mac 版的 Resources\AppIcon.icns 里取 1024 的那张，
# 裁成圆角白底整块（W8 比过两种：只要黑色团子的那种在深色任务栏上看不见）。Mac 图标改了以后再跑一次：
#   powershell -ExecutionPolicy Bypass -File windows\packaging\make-assets.ps1
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo = Resolve-Path "$here\..\.."
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.IO; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging;
public static class TuftyIcon {
  public static Bitmap Src;
  public static void Load(string icns) {
    byte[] d = File.ReadAllBytes(icns);
    int i = 8;
    while (i + 8 <= d.Length) {
      string t = System.Text.Encoding.ASCII.GetString(d, i, 4);
      int n = (d[i+4] << 24) | (d[i+5] << 16) | (d[i+6] << 8) | d[i+7];
      if (t == "ic10") { Src = new Bitmap(new MemoryStream(d, i + 8, n - 8)); return; }
      i += n;
    }
    throw new Exception("no 1024 icon in icns");
  }
  static Graphics G(Bitmap b) { var g = Graphics.FromImage(b); g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.CompositingQuality = CompositingQuality.HighQuality; return g; }
  static GraphicsPath Round(float x, float y, float w, float h, float r) { var p = new GraphicsPath(); float d = 2*r; p.AddArc(x,y,d,d,180,90); p.AddArc(x+w-d,y,d,d,270,90); p.AddArc(x+w-d,y+h-d,d,d,0,90); p.AddArc(x,y+h-d,d,d,90,90); p.CloseFigure(); return p; }
  static Bitmap tile;
  // The rounded white tile of the Mac icon (1024 canvas: tile at 100..924, corner 185.4), without the shadow around it
  static Bitmap Tile() {
    if (tile != null) return tile;
    tile = new Bitmap(824, 824, PixelFormat.Format32bppArgb);
    using (var g = G(tile)) { g.SetClip(Round(0, 0, 824, 824, 185.4f)); g.DrawImage(Src, new Rectangle(0, 0, 824, 824), new Rectangle(100, 100, 824, 824), GraphicsUnit.Pixel); }
    return tile;
  }
  // icon px wide inside a w x h canvas (transparent around it)
  public static Bitmap Make(int w, int h, int px) {
    var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
    using (var g = G(b)) { float m = (float)Math.Round(px * 0.02); float s = px - 2*m; g.DrawImage(Tile(), new RectangleF((w - px) / 2f + m, (h - px) / 2f + m, s, s)); }
    return b;
  }
  public static void Png(int w, int h, int px, string path) { using (var b = Make(w, h, px)) b.Save(path, ImageFormat.Png); }
  // .ico with PNG entries
  public static void Ico(int[] sizes, string path) {
    var pngs = new byte[sizes.Length][];
    for (int k = 0; k < sizes.Length; k++) using (var b = Make(sizes[k], sizes[k], sizes[k])) using (var ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); pngs[k] = ms.ToArray(); }
    using (var f = new BinaryWriter(File.Create(path))) {
      f.Write((short)0); f.Write((short)1); f.Write((short)sizes.Length);
      int off = 6 + 16 * sizes.Length;
      for (int k = 0; k < sizes.Length; k++) {
        f.Write((byte)(sizes[k] >= 256 ? 0 : sizes[k])); f.Write((byte)(sizes[k] >= 256 ? 0 : sizes[k])); f.Write((byte)0); f.Write((byte)0);
        f.Write((short)1); f.Write((short)32); f.Write(pngs[k].Length); f.Write(off); off += pngs[k].Length;
      }
      foreach (var p in pngs) f.Write(p);
    }
  }
}
'@
[TuftyIcon]::Load("$repo\Resources\AppIcon.icns")
$assets = "$here\Assets"
if (Test-Path $assets) { Get-ChildItem $assets -Filter *.png | Remove-Item }
New-Item -ItemType Directory -Force $assets | Out-Null
$scales = @{ 100 = 1.0; 125 = 1.25; 150 = 1.5; 200 = 2.0; 400 = 4.0 }
foreach ($s in $scales.Keys) {
  $k = $scales[$s]
  [TuftyIcon]::Png([int][Math]::Round(44*$k), [int][Math]::Round(44*$k), [int][Math]::Round(44*$k), "$assets\Square44x44Logo.scale-$s.png")
  [TuftyIcon]::Png([int][Math]::Round(150*$k), [int][Math]::Round(150*$k), [int][Math]::Round(150*$k*0.66), "$assets\Square150x150Logo.scale-$s.png")
  [TuftyIcon]::Png([int][Math]::Round(310*$k), [int][Math]::Round(150*$k), [int][Math]::Round(150*$k*0.66), "$assets\Wide310x150Logo.scale-$s.png")
  [TuftyIcon]::Png([int][Math]::Round(50*$k), [int][Math]::Round(50*$k), [int][Math]::Round(50*$k), "$assets\StoreLogo.scale-$s.png")
}
# 任务栏、开始菜单、资源管理器里用的小图（不带底色的那一套也一样，白底块本身就是图标）
foreach ($t in 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256) {
  [TuftyIcon]::Png($t, $t, $t, "$assets\Square44x44Logo.targetsize-$t.png")
  [TuftyIcon]::Png($t, $t, $t, "$assets\Square44x44Logo.targetsize-${t}_altform-unplated.png")
  [TuftyIcon]::Png($t, $t, $t, "$assets\Square44x44Logo.targetsize-${t}_altform-lightunplated.png")
}
[TuftyIcon]::Ico(@(16, 20, 24, 32, 40, 48, 64, 256), "$here\Tufty.ico")
Write-Host "图标已生成：$assets、$here\Tufty.ico"
