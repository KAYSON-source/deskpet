using Tufty.Core;

namespace Tufty.Core.Tests;

/// Mac SensorRulesTests.swift 里「事件总线」「感官管理」的部分照搬，加上联动总管、离开 / 深夜感官（读数用假的）
public class SensorHubTests
{
    public SensorHubTests() => Text.Use("zh-Hans");

    [Fact]
    public void BusDeliversInOrderAndUnsubscribes()
    {
        var bus = new EventBus();
        var got = new List<string>();
        int a = bus.Subscribe(e => got.Add($"a:{e.GetType().Name}"));
        bus.Subscribe(e => got.Add($"b:{e.GetType().Name}"));
        bus.Publish(new PetEvent.UserAway());
        bus.Unsubscribe(a);
        bus.Publish(new PetEvent.UserBack());
        Assert.Equal(["a:UserAway", "b:UserAway", "b:UserBack"], got);
        Assert.Equal([new PetEvent.UserAway(), new PetEvent.UserBack()], bus.History.Select(h => h.Event));
    }

    [Fact]
    public void BusHistoryIsBounded()
    {
        var bus = new EventBus();
        for (int i = 0; i < 250; i++) bus.Publish(new PetEvent.LateNight());
        Assert.Equal(100, bus.History.Count);
    }

    sealed class FakeSensor(string id) : ISensor
    {
        public string Id => id;
        public Action<PetEvent>? Publish;
        public int Stops, Ticks;
        public List<ReminderFrequency> Reminders = [];
        public void Start(Action<PetEvent> publish) => Publish = publish;
        public void Stop() { Publish = null; Stops++; }
        public void Tick(double now) => Ticks++;
        public void Apply(ReminderFrequency f) => Reminders.Add(f);
    }

    [Fact]
    public void HubStartsEnabledSensorsAndForwardsEvents()
    {
        var bus = new EventBus();
        var got = new List<PetEvent>();
        bus.Subscribe(got.Add);
        var a = new FakeSensor("a"); var b = new FakeSensor("b");
        var hub = new SensorHub(bus, [a, b]);
        hub.Start(["b"]);
        Assert.True(hub.IsEnabled("a") && !hub.IsEnabled("b"));
        Assert.Null(b.Publish);
        a.Publish!(new PetEvent.LateNight());
        Assert.Equal([new PetEvent.LateNight()], got);
        hub.Tick(1);
        Assert.Equal((1, 0), (a.Ticks, b.Ticks));             // 关着的不 Tick
        hub.SetEnabled("a", false);
        Assert.True(a.Stops == 1 && a.Publish == null);
        hub.SetEnabled("a", false);
        Assert.Equal(1, a.Stops);
        hub.SetEnabled("b", true);
        b.Publish!(new PetEvent.UserAway());
        Assert.Equal([new PetEvent.LateNight(), new PetEvent.UserAway()], got);
    }

    [Fact]
    public void HubForwardsReminderFrequencyToEverySensor()
    {
        var a = new FakeSensor("a"); var b = new FakeSensor("b");
        var hub = new SensorHub(new EventBus(), [a, b]);
        hub.Start(["b"]);
        Assert.Equal(ReminderFrequency.Normal, hub.Reminders);
        hub.SetReminders(ReminderFrequency.More);
        Assert.Equal([ReminderFrequency.More], a.Reminders);
        Assert.Equal([ReminderFrequency.More], b.Reminders);   // 关着的也要知道
    }

    sealed class FakeLink(PetLink link, bool available = true) : ILinkSensor
    {
        public PetLink Link => link;
        public bool Available => available;
        public Action<Happening>? Publish;
        public void Start(Action<Happening> publish) => Publish = publish;
        public void Stop() => Publish = null;
        public void Tick(double now) { }
    }

    [Fact]
    public void LinkHubWrapsHappeningsAndSkipsUnavailable()
    {
        var bus = new EventBus();
        var got = new List<PetEvent>();
        bus.Subscribe(got.Add);
        var copy = new FakeLink(PetLink.Copy); var battery = new FakeLink(PetLink.Battery, available: false);
        var hub = new LinkHub(bus, [copy, battery]);
        Assert.Equal(new HashSet<PetLink> { PetLink.Copy }, hub.Ready);
        Assert.Equal(new HashSet<PetLink> { PetLink.Battery }, hub.Unavailable);
        hub.SetEnabled(PetLink.Battery, true);
        Assert.False(hub.IsEnabled(PetLink.Battery));          // 台式机没电池：开不了
        hub.SetEnabled(PetLink.Copy, true);
        copy.Publish!(new Happening.Copied(false));
        Assert.Equal([new PetEvent.Computer(new Happening.Copied(false))], got);
        hub.StopAll();
        Assert.False(hub.IsEnabled(PetLink.Copy));
        Assert.Null(copy.Publish);
    }

    [Fact]
    public void IdleSensorReadsEveryHalfSecondAndSaysBackWhenStopped()
    {
        double idle = 0;
        var got = new List<PetEvent>();
        var s = new IdleSensor(() => idle);
        s.Start(got.Add);
        s.Tick(0);
        idle = 200;
        s.Tick(0.2);                                           // 还没到半秒：不读
        Assert.Empty(got);
        s.Tick(0.6);
        Assert.Equal([new PetEvent.UserAway()], got);
        s.Stop();                                              // 关掉时别让它一直以为你不在
        Assert.Equal([new PetEvent.UserAway(), new PetEvent.UserBack()], got);
    }

    [Fact]
    public void LateNightSensorWaitsAfterStartAndFollowsHour()
    {
        int hour = 2; double idle = 1;
        var got = new List<PetEvent>();
        var s = new LateNightSensor(() => idle, () => hour);
        s.Start(got.Add);
        s.Tick(1000);                                          // 刚打开：先等 30 秒
        s.Tick(1020);
        Assert.Empty(got);
        s.Tick(1031);
        Assert.Equal([new PetEvent.LateNight()], got);
        s.Apply(ReminderFrequency.More);
        hour = 9;
        s.Tick(1031 + ReminderFrequency.More.LateNightCooldown() + 1);
        Assert.Single(got);                                    // 天亮了
    }

    [Fact]
    public void EveryFiresOnSchedule()
    {
        var e = new Every(2);
        Assert.True(e.Due(0));
        Assert.False(e.Due(1.9));
        Assert.True(e.Due(2));
        e.Reset();
        Assert.True(e.Due(2.1));
    }
}
