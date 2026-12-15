using System.Runtime.InteropServices;
using System.Text;
using Tufty.Core;

namespace Tufty.Stage;

// Claude 的 API Key 存在 Windows 凭据管理器里（控制面板 → 凭据管理器 → Windows 凭据 → 普通凭据，能看到、能删）。
// 只在这台电脑、这个用户名下；不写进设置文件，不跟着存档、桌宠包走。
// 说明那一栏存「sk-ant-…1a2b」这样的头尾，设置页显示用。对应 Mac 版的 KeychainKeyStore
public sealed unsafe class CredentialKeyStore(string target = CredentialKeyStore.DefaultTarget) : IKeyStore
{
    public const string DefaultTarget = "Tufty/claude-api-key";

    const int CRED_TYPE_GENERIC = 1;
    const int CRED_PERSIST_LOCAL_MACHINE = 2;

    [StructLayout(LayoutKind.Sequential)]
    struct CREDENTIALW
    {
        public int Flags;
        public int Type;
        public char* TargetName;
        public char* Comment;
        public long LastWritten;
        public int CredentialBlobSize;
        public byte* CredentialBlob;
        public int Persist;
        public int AttributeCount;
        public nint Attributes;
        public char* TargetAlias;
        public char* UserName;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern int CredReadW(string target, int type, int flags, out CREDENTIALW* cred);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern int CredWriteW(CREDENTIALW* cred, int flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern int CredDeleteW(string target, int type, int flags);

    [DllImport("advapi32.dll")]
    static extern void CredFree(void* buffer);

    public string? Read()
    {
        if (CredReadW(target, CRED_TYPE_GENERIC, 0, out var c) == 0) return null;
        try
        {
            if (c->CredentialBlobSize <= 0 || c->CredentialBlob == null) return null;
            var key = Encoding.UTF8.GetString(c->CredentialBlob, c->CredentialBlobSize);
            return key.Length == 0 ? null : key;
        }
        finally { CredFree(c); }
    }

    /// 只看「有没有、头尾是什么」：读说明那一栏
    public string? Masked()
    {
        if (CredReadW(target, CRED_TYPE_GENERIC, 0, out var c) == 0) return null;
        try
        {
            var comment = c->Comment == null ? "" : new string(c->Comment);
            return comment.Length > 0 ? comment : Text.One("engine.key.saved");
        }
        finally { CredFree(c); }
    }

    public bool Save(string key)
    {
        var blob = Encoding.UTF8.GetBytes(key);
        if (blob.Length > 2560) return false;   // 凭据管理器一条最多 5×512 字节
        var mask = KeyMask.Mask(key);
        var user = Text.One("engine.key.keychain_label");
        fixed (char* t = target)
        fixed (char* m = mask)
        fixed (char* u = user)
        fixed (byte* b = blob)
        {
            var c = new CREDENTIALW
            {
                Type = CRED_TYPE_GENERIC,
                TargetName = t,
                Comment = m,
                CredentialBlobSize = blob.Length,
                CredentialBlob = b,
                Persist = CRED_PERSIST_LOCAL_MACHINE,
                UserName = u,
            };
            var ok = CredWriteW(&c, 0) != 0;
            Array.Clear(blob);
            return ok;
        }
    }

    public void Delete() => CredDeleteW(target, CRED_TYPE_GENERIC, 0);
}
