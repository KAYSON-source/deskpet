namespace Tufty.Core.Tests;

/// 和 Mac 版 Tests/PetCoreTests/OutfitTests.swift 的 faceAnchorGeometry 一样
public class FaceAnchorTests
{
    /// 两眼中点、眼距、歪头角度
    [Fact]
    public void FaceAnchorGeometry()
    {
        var a = new FaceAnchors(new PointD(10, 20), new PointD(40, 60), new PointD(0, 0), 80);
        Assert.Equal(new PointD(25, 40), a.EyeCenter);
        Assert.True(Math.Abs(a.EyeDistance - 50) < 1e-9);
        Assert.True(a.Roll > 0);       // 右眼更低：往右下歪
    }
}
