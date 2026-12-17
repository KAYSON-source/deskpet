namespace Tufty.Stage;

/// 托盘注册状态只在 ADD 和 SETVERSION 都成功后生效。Explorer 重启时丢弃旧句柄的注册状态。
public sealed class TrayRegistration
{
    public enum Request { Add, Modify, SetVersion, Delete }
    public bool Active { get; private set; }
    int retries;

    public bool Show(Func<Request, bool> send, bool restarted = false)
    {
        if (restarted) Active = false;
        retries = 3;
        return Register(send);
    }

    public void Retry(Func<Request, bool> send)
    {
        if (Active || retries == 0) return;
        retries--;
        Register(send);
    }

    bool Register(Func<Request, bool> send)
    {
        if (Active)
        {
            if (send(Request.Modify)) return true;
            Active = false;
            send(Request.Delete);
        }
        if (!send(Request.Add)) return false;
        Active = send(Request.SetVersion);
        if (!Active) send(Request.Delete);
        return Active;
    }

    public void Remove(Func<Request, bool> send)
    {
        retries = 0;
        if (Active) send(Request.Delete);
        Active = false;
    }
}
