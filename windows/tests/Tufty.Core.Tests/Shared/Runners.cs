using System.Text.Json.Nodes;
using static Tufty.Core.Tests.Shared.Answer;

namespace Tufty.Core.Tests.Shared;

// 照着题目文件一步步做，把结果写到答题纸上。Mac 那边的 mac-runner/Sources/MacAnswers/Runners.swift 一行一行对应

static class Runners
{
    public static string Run(string area, JsonArray cases) => area switch
    {
        "brain" => Each(cases, Brain),
        "dispatch" => Each(cases, Dispatch),
        "pomodoro" => Each(cases, PomodoroCase),
        "text" => Each(cases, TextCase),
        _ => throw new ArgumentException(area),
    };

    static string Each(JsonArray cases, Action<JsonNode, Sheet> run)
    {
        var sheet = new Sheet();
        foreach (var c in cases)
        {
            sheet.Case(S(c, "name")!);
            run(c!, sheet);
        }
        return sheet.ToString();
    }

    // MARK: - 大脑

    static void Brain(JsonNode c, Sheet o)
    {
        var b = new PetBrain(new PetRandom(c["seed"]!.GetValue<ulong>()));
        var setup = c["setup"];
        if (S(setup, "personality") is { } p) b.Personality = Enum<PetPersonality>(p);
        if (setup?["autoHide"] != null) b.AutoHide = B(setup, "autoHide");
        if (setup?["hunger"] != null) b.Hunger = D(setup, "hunger");
        if (setup?["lineBook"] is { } book) b.LineBook = ReadBook(book);
        if (setup?["bookDetails"] != null) b.BookDetails = B(setup, "bookDetails");

        int index = 0;
        foreach (var step in A(c, "steps"))
        {
            string what = S(step, "do")!;
            o.Line($"> {index++} {what}");
            switch (what)
            {
                case "start": b.Start(); break;
                case "run":
                case "tick":
                    Frames(b, step!, o, what == "run");
                    break;
                case "interacted": b.Interacted(); break;
                case "celebrate": b.Celebrate(); break;
                case "toggleSleep": b.ToggleSleep(); break;
                case "toggleHide": b.ToggleHide(); break;
                case "recall": b.Recall(); break;
                case "petted": b.Petted(); break;
                case "foodSpawned": b.FoodSpawned(); break;
                case "ate": b.Ate(B(step, "handFed"), S(step, "beat")); break;
                case "fileHover": b.FileHover(B(step, "on")); break;
                case "ateFiles": b.AteFiles(I(step, "n")); break;
                case "meet": o.Line("  -> " + Bool(b.Meet(S(step, "name")!, D(step, "delay"), B(step, "reply")))); break;
                case "lostFood":
                    b.LostFood(S(step, "name")!, B(step, "handFed"), D(step, "feetX"),
                               step!["eaterX"] != null ? D(step, "eaterX") : null);
                    break;
                case "beginDrag": b.BeginDrag(); break;
                case "released":
                    b.Released(S(step, "outcome") switch
                    {
                        "poke" => new ReleaseOutcome.Poke(),
                        "dockedAtEdge" => new ReleaseOutcome.DockedAtEdge(),
                        "flung" => new ReleaseOutcome.Flung(),
                        _ => new ReleaseOutcome.Thrown(D(step, "speed")),
                    });
                    break;
                case "handle":
                    b.Handle(S(step, "event") switch
                    {
                        "landed" => new BodyEvent.Landed(D(step, "impact"), B(step, "settled")),
                        "arrived" => new BodyEvent.Arrived(),
                        "reachedFood" => new BodyEvent.ReachedFood(),
                        "docked" => new BodyEvent.Docked(),
                        _ => new BodyEvent.LostGround(),
                    });
                    break;
                case "force":
                {
                    WalkGoal? goal = step!["goal"] is { } g ? S(g, "kind") switch
                    {
                        "wander" => new WalkGoal.Wander(D(g, "x")),
                        "food" => new WalkGoal.Food(),
                        "dock" => new WalkGoal.Dock(),
                        _ => new WalkGoal.Snuggle(D(g, "x")),
                    } : null;
                    b.Force(Enum<PetMode>(S(step, "mode")!), D(step, "duration"), goal);
                    break;
                }
                case "react":
                    b.React(S(step, "event") switch
                    {
                        "userAway" => new PetEvent.UserAway(),
                        "userBack" => new PetEvent.UserBack(),
                        _ => new PetEvent.LateNight(),
                    });
                    break;
                case "perform": b.Perform(ReadHappening(step!["happening"]!), ReadCue(step["cue"])); break;
                case "forget": b.Forget(Enum<PetLink>(S(step, "link")!)); break;
                case "startListening": b.StartListening(); break;
                case "stopListening": b.StopListening(); break;
                case "set":
                    if (step!["quiet"] != null) b.Quiet = B(step, "quiet");
                    if (step["hunger"] != null) b.Hunger = D(step, "hunger");
                    if (step["affection"] != null) b.Stats.Affection = D(step, "affection");
                    if (S(step, "personality") is { } q) b.Personality = Enum<PetPersonality>(q);
                    if (step["hungerNagInterval"] != null) b.HungerNagInterval = D(step, "hungerNagInterval");
                    if (step["autoHide"] != null) b.AutoHide = B(step, "autoHide");
                    break;
                default: throw new ArgumentException(what);
            }
            foreach (var e in b.Drain()) o.Line("  " + Effect(e));
            o.Line("  = " + State(b));
        }
    }

    /// 一帧一帧地跑。run = 用「瞬移的假身体」（掉下来立刻落稳、随便走走立刻到达，和 Mac 测试里的 run 一样）；tick = 只跑大脑
    static void Frames(PetBrain b, JsonNode step, Sheet o, bool fakeBody)
    {
        var i = ReadInput(step["input"]);
        var auto = !fakeBody ? [] : step["auto"] is JsonArray a ? a.Select(x => x!.GetValue<string>()).ToHashSet() : ["land", "arrive"];
        string last = Mode(b);
        double end = b.T + D(step, "seconds");
        while (b.T < end)
        {
            b.Tick(i);
            if (auto.Contains("land") && b.Mode == PetMode.Falling) b.Handle(new BodyEvent.Landed(0, true));
            if (auto.Contains("arrive") && b.Mode is PetMode.Walking or PetMode.Rolling && b.Goal is WalkGoal.Wander)
                b.Handle(new BodyEvent.Arrived());
            if (auto.Contains("food") && b.Mode == PetMode.Walking && b.Goal is WalkGoal.Food) b.Handle(new BodyEvent.ReachedFood());
            if (auto.Contains("dock") && b.Mode == PetMode.Walking && b.Goal is WalkGoal.Dock) b.Handle(new BodyEvent.Docked());
            if (auto.Contains("snuggle") && b.Mode == PetMode.Walking && b.Goal is WalkGoal.Snuggle) b.Handle(new BodyEvent.Arrived());
            if (auto.Contains("fetch") && b.Mode == PetMode.Walking && b.IsFetching) b.Handle(new BodyEvent.Arrived());
            foreach (var e in b.Drain()) o.Line($"  @{Num(b.T)} {Effect(e)}");
            string now = Mode(b);
            if (now != last) { o.Line($"  @{Num(b.T)} {now}"); last = now; }
        }
    }

    static string Mode(PetBrain b) => $"{Name(b.Mode)} {Goal(b.Goal)}";

    static BrainInput ReadInput(JsonNode? i)
    {
        var area = A(i, "area");
        var span = A(i, "span");
        var jump = A(i, "jump");
        return new BrainInput(i?["dt"] != null ? D(i, "dt") : 1.0 / 60)
        {
            FeetX = i?["feetX"] != null ? D(i, "feetX") : 700,
            Area = area.Count == 4 ? new RectD(area[0]!.GetValue<double>(), area[1]!.GetValue<double>(),
                                               area[2]!.GetValue<double>(), area[3]!.GetValue<double>())
                                   : new RectD(0, 0, 1440, 875),
            FoodAvailable = B(i, "food"),
            MouseOverPet = B(i, "mouseOver"),
            MouseNearPet = B(i, "mouseNear"),
            Span = span.Count == 2 ? (span[0]!.GetValue<double>(), span[1]!.GetValue<double>()) : null,
            JumpTarget = jump.Count == 2 ? new PointD(jump[0]!.GetValue<double>(), jump[1]!.GetValue<double>()) : null,
            SleepSpot = i?["sleepSpot"] != null ? D(i, "sleepSpot") : null,
            Racing = B(i, "racing"),
            WaitForBuddy = B(i, "waitForBuddy"),
        };
    }

    static string State(PetBrain b) =>
        $"t={Num(b.T)} mode={Mode(b)} mt={Num(b.ModeTime)} dur={Num(b.ModeDuration)} hunger={Num(b.Hunger)} " +
        $"affection={Num(b.Stats.Affection)} petted={b.Stats.TimesPetted} foods={b.Stats.FoodsEaten} files={b.Stats.FilesEaten} " +
        $"hidden={Bool(b.IsHidden)} prop={Prop(b.Prop)} activity={(b.CurrentActivity is { } a ? Name(a) : "nil")} " +
        $"hot={Bool(b.Hot)} lowPower={Bool(b.LowPower)} quiet={Bool(b.Quiet)} away={Bool(b.UserAway)} racing={Bool(b.Racing)} " +
        $"snuggling={Bool(b.Snuggling)} manualSleep={Bool(b.ManualSleep)} sleepAfterLanding={Bool(b.SleepAfterLanding)} " +
        $"nap={(b.NapUntil is { } n ? Num(n) : "nil")} reveal={Bool(b.WantsReveal)} listening={Bool(b.Listening)} " +
        $"fetching={Bool(b.IsFetching)} speed={Num(b.WalkSpeed)} hideAfter={Num(b.AutoHideAfter)}";

    // MARK: - 派谁去

    static void Dispatch(JsonNode c, Sheet o)
    {
        var d = new Dispatcher();
        foreach (var step in A(c, "steps"))
        {
            if (S(step, "do") == "reset") { d.Reset(); o.Line("> reset"); continue; }
            var pets = A(step, "pets").Select(p => new Dispatcher.Pet(I(p, "id"), D(p, "x"), B(p, "free"), B(p, "awake"))).ToList();
            var h = ReadHappening(step!["happening"]!);
            var plan = d.Plan(h, pets, step["mouseX"] != null ? D(step, "mouseX") : null, D(step, "now"), B(step, "quiet"),
                              Enum<ReminderFrequency>(S(step, "frequency")!), I(step, "seed"));
            o.Line($"> plan {Happening(h)} @{Num(D(step, "now"))}");
            if (plan.Count == 0) o.Line("  (nobody)");
            foreach (var (id, delay, cue) in plan)
                o.Line($"  id={id} delay={Num(delay)} cue={cue.Index},{cue.Seed},{Bool(cue.Quiet)}");
        }
    }

    // MARK: - 番茄钟

    /// 题目里的时间：从 2027-01-15 08:00 UTC（Unix 1800000000）起多少秒
    static DateTimeOffset At(double s) => DateTimeOffset.FromUnixTimeSeconds(1_800_000_000).AddTicks((long)Math.Round(s * TimeSpan.TicksPerSecond));

    static void PomodoroCase(JsonNode c, Sheet o)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(S(c, "zone")!);
        var len = A(c, "lengths").Select(x => x!.GetValue<double>()).ToArray();
        var p = new Pomodoro(new Pomodoro.Lengths(len[0], len[1], len[2]));
        foreach (var step in A(c, "steps"))
        {
            string what = S(step, "do")!;
            var now = At(D(step, "at"));
            var happened = what switch
            {
                "start" => p.Start(now),
                "pause" => p.Pause(now),
                "resume" => p.Resume(now),
                "skip" => p.Skip(now),
                "stop" => p.Stop(),
                _ => p.Tick(now, zone),
            };
            o.Line($"> {what} @{Num(D(step, "at"))}");
            o.Line("  -> " + (happened.Count == 0 ? "-" : string.Join(",", happened.Select(Answer.Happening))));
            double left = p.Remaining(now);
            o.Line($"  = phase={Name(p.CurrentPhase)} round={p.Round} running={Bool(p.IsRunning)} paused={Bool(p.IsPaused)} " +
                   $"left={Num(left)} clock={Pomodoro.Clock(left)} done={p.DoneToday(now, zone)}");
        }
    }

    // MARK: - 文字规则

    static void TextCase(JsonNode c, Sheet o)
    {
        int index = 0;
        foreach (var call in A(c, "calls"))
            o.Line($"{index++} {Call(call!)}");
    }

    static string Call(JsonNode c)
    {
        string fn = S(c, "fn")!;
        string text = S(c, "text") ?? "";
        switch (fn)
        {
            case "chatFallback":
                return Str(ChatFallback.Reply(S(c, "message")!, Enum<PetPersonality>(S(c, "personality")!), new PetRandom((ulong)I(c, "seed"))));
            case "tidy": return Str(VoicePrompt.Tidy(text));
            case "chatClean": return Str(ChatLog.Clean(text));
            case "lineBookClean": return Str(LineBook.Clean(text, Enum<LineKey>(S(c, "key")!), B(c, "details")));
            case "lineBookParse":
            {
                var parsed = LineBook.Parse(text, B(c, "details"));
                if (parsed == null) return "nil";
                return string.Join("; ", System.Enum.GetValues<LineKey>().Select(Name).Where(parsed.ContainsKey)
                                                     .Select(k => k + "=" + string.Concat(parsed[k].Select(x => "[" + Str(x) + "]"))));
            }
            case "lineBookPick":
            {
                var values = c["values"]!.AsObject().ToDictionary(kv => Enum<LinePlaceholder>(kv.Key), kv => kv.Value!.GetValue<string>());
                return Str(ReadBook(c["lines"]!).Pick(Enum<LineKey>(S(c, "key")!), ReadCue(c["cue"]), values, B(c, "details"), S(c, "avoid")));
            }
            case "personaApply":
                return Str(PersonaFlavor.Apply(S(c, "line")!, ReadPersona(c["persona"]), new PetRandom((ulong)I(c, "seed"))));
            case "personaCanFlavor": return Bool(PersonaFlavor.CanFlavor(S(c, "line")!));
            case "personaSample": return Str(PersonaFlavor.Sample(ReadPersona(c["persona"]), Enum<PetPersonality>(S(c, "personality")!)));
            case "personaLines": return string.Concat(PetPersona.Lines(text).Select(x => "[" + Str(x) + "]"));
            case "personaCleaned":
            {
                var p = ReadPersona(c["persona"]).Cleaned();
                return $"nick=[{Str(p.Nickname)}] phrases={string.Concat(p.Catchphrases.Select(x => "[" + Str(x) + "]"))} " +
                       $"style=[{Str(p.Style)}] rel=[{Str(p.Relationship)}] examples={string.Concat(p.Examples.Select(x => "[" + Str(x) + "]"))}";
            }
            case "rub":
            {
                var rub = new RubDetector();
                var hits = new List<int>();
                int i = 0;
                foreach (var pt in A(c, "points"))
                {
                    var a = pt!.AsArray();
                    if (rub.Update(new PointD(a[0]!.GetValue<double>(), 0), a[1]!.GetValue<bool>(), a[2]!.GetValue<double>())) hits.Add(i);
                    i++;
                }
                return hits.Count == 0 ? "-" : string.Join(",", hits);
            }
            case "clock": return Pomodoro.Clock(D(c, "seconds"));
            // 发给模型的提示词（按现在的语言）
            case "promptSystem":
                return Str(VoicePrompt.System(S(c, "name")!, Enum<PetPersonality>(S(c, "personality")!), ReadPersona(c["persona"])));
            case "promptBook":
                return Str(LineBookPrompt.System(S(c, "name")!, Enum<PetPersonality>(S(c, "personality")!), ReadPersona(c["persona"])));
            case "promptRequest": return Str(LineBookPrompt.Request(B(c, "details")));
            case "promptChat":
            {
                var history = A(c, "history").Select(h => new VoiceTurn(h![0]!.GetValue<string>() == "you" ? ChatWho.You : ChatWho.Pet,
                                                                         h[1]!.GetValue<string>())).ToList();
                var today = c["today"]?.AsArray().Select(x => x!.GetValue<string>()).ToList() ?? [];
                var turns = VoicePrompt.Chat(history, S(c, "message")!, today);
                return string.Join(" | ", turns.Select(t => (t.Who == ChatWho.You ? "you:" : "pet:") + Str(t.Text)));
            }
            case "fingerprint":
                return LineBook.MakeFingerprint(S(c, "name")!, Enum<PetPersonality>(S(c, "personality")!), ReadPersona(c["persona"]), B(c, "details"));
            case "bookUsable":
            {
                var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
                var book = new LineBook([], now, "x", "a", language: S(c, "language"));
                var made = new LineBook([], now, "x", "a");   // 不给语言：记下现在的语言
                return $"usable={Bool(book.IsUsable(now))} made={made.Language ?? "nil"}";
            }
            default: throw new ArgumentException(fn);
        }
    }
}
