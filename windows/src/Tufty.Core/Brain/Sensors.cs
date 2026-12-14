namespace Tufty.Core;

// 感官和管它们的「总管」（Mac Sensor.swift、LinkSensors.swift 里的 SensorHub / LinkHub）。
// Mac 用计时器；Windows 由 App 的帧循环每帧调 Tick(now)，感官自己决定多久读一次系统

/// 一个「感官」：感知电脑上的某一类事（离开、深夜……），变成 PetEvent 发出去。每个都能在设置里单独关
public interface ISensor
{
    /// 稳定的英文 id，存在设置里（关掉了哪些）
    string Id { get; }
    void Start(Action<PetEvent> publish);
    /// 停止（被关掉时）。有「进行中」的状态要发收尾事件
    void Stop();
    void Tick(double now);
    /// 提醒频率变了（只有会「提醒」的感官关心）
    void Apply(ReminderFrequency f) { }
}

/// 一项电脑联动的感官（开关在设置页「电脑联动」那九项里）
public interface ILinkSensor
{
    PetLink Link { get; }
    /// 这台电脑上有没有这回事（台式机没有电池）
    bool Available => true;
    void Start(Action<Happening> publish);
    void Stop();
    void Tick(double now);
}

/// 管所有感官：统一开关，事件发到同一条总线上
public sealed class SensorHub(EventBus bus, IReadOnlyList<ISensor> sensors)
{
    public IReadOnlyList<ISensor> Sensors => sensors;
    readonly HashSet<string> running = [];
    public ReminderFrequency Reminders { get; private set; } = ReminderFrequency.Normal;

    public void Start(IEnumerable<string> disabled)
    {
        var off = disabled.ToHashSet();
        foreach (var s in sensors.Where(s => !off.Contains(s.Id))) SetEnabled(s.Id, true);
    }

    public void SetReminders(ReminderFrequency f)
    {
        Reminders = f;
        foreach (var s in sensors) s.Apply(f);       // 关着的也给，下次打开就按新的来
    }

    public bool IsEnabled(string id) => running.Contains(id);

    public void SetEnabled(string id, bool on)
    {
        if (sensors.FirstOrDefault(s => s.Id == id) is not { } s || on == running.Contains(id)) return;
        if (on) { running.Add(id); s.Start(e => bus.Publish(e)); }
        else { running.Remove(id); s.Stop(); }
    }

    public void Tick(double now) { foreach (var s in sensors.Where(s => running.Contains(s.Id)).ToList()) s.Tick(now); }

    public void StopAll() { foreach (var id in running.ToList()) SetEnabled(id, false); }
}

/// 管电脑联动的感官：按设置开关，事件包成 PetEvent.Computer 发到总线上
public sealed class LinkHub(EventBus bus, IReadOnlyList<ILinkSensor> sensors)
{
    public IReadOnlyList<ILinkSensor> Sensors => sensors;
    readonly HashSet<PetLink> running = [];

    public ILinkSensor? Sensor(PetLink l) => sensors.FirstOrDefault(s => s.Link == l);
    /// 已经有感官、这台电脑也用得上的
    public IReadOnlySet<PetLink> Ready => sensors.Where(s => s.Available).Select(s => s.Link).ToHashSet();
    /// 有这一项、但这台电脑用不上（台式机的电量）
    public IReadOnlySet<PetLink> Unavailable => sensors.Where(s => !s.Available).Select(s => s.Link).ToHashSet();

    public bool IsEnabled(PetLink l) => running.Contains(l);

    public void SetEnabled(PetLink l, bool on)
    {
        if (Sensor(l) is not { } s || !s.Available || on == running.Contains(l)) return;
        if (on) { running.Add(l); s.Start(h => bus.Publish(new PetEvent.Computer(h))); }
        else { running.Remove(l); s.Stop(); }
    }

    public void Tick(double now) { foreach (var s in sensors.Where(s => running.Contains(s.Link)).ToList()) s.Tick(now); }

    public void StopAll() { foreach (var l in running.ToList()) SetEnabled(l, false); }
}

/// 隔一段时间做一次（感官大多是轮询系统状态）：Due(now) 到点了返回 true
public sealed class Every(double seconds)
{
    double next = double.NegativeInfinity;
    public double Seconds = seconds;
    public bool Due(double now)
    {
        if (now < next) return false;
        next = now + Seconds;
        return true;
    }
    public void Reset() => next = double.NegativeInfinity;
}

// MARK: 离开 / 深夜（读数从外面给：多久没碰键鼠、现在几点）

/// 你离开电脑时它去睡觉，你回来时它醒来打招呼
public sealed class IdleSensor(Func<double> secondsSinceInput) : ISensor
{
    public string Id => "idle";
    IdleTracker tracker = new();
    readonly Every every = new(0.5);
    Action<PetEvent>? publish;

    public void Start(Action<PetEvent> publish) { this.publish = publish; tracker = new(); every.Reset(); }

    public void Stop()
    {
        if (tracker.Away) publish?.Invoke(new PetEvent.UserBack());   // 关掉时别让它一直以为你不在
        tracker = new();
        publish = null;
    }

    public void Tick(double now)
    {
        if (!every.Due(now)) return;
        if (tracker.Update(secondsSinceInput()) is { } e) publish?.Invoke(e);
    }
}

/// 凌晨还在用电脑时催你早点睡
public sealed class LateNightSensor(Func<double> secondsSinceInput, Func<int> hour) : ISensor
{
    public string Id => "lateNight";
    LateNightRule rule = new(0);
    double cooldown = ReminderFrequency.Normal.LateNightCooldown();
    readonly Every every = new(10);
    Action<PetEvent>? publish;
    bool fresh;

    public void Apply(ReminderFrequency f) { cooldown = f.LateNightCooldown(); rule.Cooldown = cooldown; }
    public void Start(Action<PetEvent> publish) { this.publish = publish; fresh = true; every.Reset(); }
    public void Stop() => publish = null;

    public void Tick(double now)
    {
        if (fresh) { rule = new LateNightRule(now, cooldown); fresh = false; }
        if (!every.Due(now)) return;
        if (rule.Check(now, hour(), secondsSinceInput())) publish?.Invoke(new PetEvent.LateNight());
    }
}
