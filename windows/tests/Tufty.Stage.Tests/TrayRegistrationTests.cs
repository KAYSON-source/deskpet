using Tufty.Stage;
using static Tufty.Stage.TrayRegistration.Request;

namespace Tufty.Stage.Tests;

public class TrayRegistrationTests
{
    [Fact]
    public void FailedUpdateCannotBeCachedAsVisible()
    {
        var tray = new TrayRegistration();
        Assert.True(tray.Show(_ => true));
        List<TrayRegistration.Request> sent = [];
        Assert.False(tray.Show(op => { sent.Add(op); return op == Delete; }));
        Assert.Equal([Modify, Delete, Add], sent);
        Assert.False(tray.Active);
        tray.Retry(_ => true);
        Assert.True(tray.Active);
        Assert.True(tray.Show(op => op != Modify, restarted: true));
        tray.Retry(_ => throw new InvalidOperationException());
    }

    [Fact]
    public void FailedVersionRollsBackAndRetriesAreBounded()
    {
        var tray = new TrayRegistration();
        List<TrayRegistration.Request> sent = [];
        Assert.False(tray.Show(op => { sent.Add(op); return op != SetVersion; }));
        Assert.Equal([Add, SetVersion, Delete], sent);
        int attempts = 0;
        for (int i = 0; i < 15; i++) tray.Retry(_ => { attempts++; return false; });
        Assert.Equal(3, attempts);
        Assert.False(tray.Active);
        Assert.False(tray.Show(_ => false));
        tray.Remove(_ => true);
        tray.Retry(_ => true);
        Assert.False(tray.Active);
    }
}
