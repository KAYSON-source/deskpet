using Tufty.Core;
using Tufty.Stage;

namespace Tufty.Stage.Tests;

/// Windows 凭据管理器：存、读、只看头尾、删。用一条测试专用的名字（不是 Tufty 真的那条），测完删掉
public class CredentialKeyStoreTests
{
    [Fact]
    public void SaveReadMaskDelete()
    {
        Text.Use("zh-Hans");
        var target = $"Tufty/test-{Guid.NewGuid():N}";
        Assert.NotEqual(CredentialKeyStore.DefaultTarget, target);
        IKeyStore s = new CredentialKeyStore(target);
        try
        {
            Assert.Null(s.Read());
            Assert.Null(s.Masked());
            Assert.True(s.Save("sk-ant-api03-test-only-not-a-real-key-1a2b"));
            Assert.Equal("sk-ant-api03-test-only-not-a-real-key-1a2b", s.Read());
            Assert.Equal("sk-ant-…1a2b", s.Masked());
            // 再存一次：换掉，不是多一条
            Assert.True(s.Save("sk-ant-api03-test-only-second-key-9z9z"));
            Assert.Equal("sk-ant-…9z9z", s.Masked());
            Assert.Equal("sk-ant-api03-test-only-second-key-9z9z", new CredentialKeyStore(target).Read());
            // 太长的存不进去（凭据管理器一条最多 2560 字节）
            Assert.False(s.Save(new string('k', 3000)));
        }
        finally { s.Delete(); }
        Assert.Null(s.Read());
        Assert.Null(s.Masked());
        s.Delete();     // 没有也不出错
    }
}
