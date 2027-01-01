using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Disasters;
using Disasters.Flood;
using Disasters.Water;

namespace DisastersTests;

/// <summary>The flood as an event, without the game: its run (B479), tiredness (B480), the refusals (B481) and the texts
/// (B494).</summary>
internal static class FloodEventTests
{
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Phases();
        Stops();
        Swim();
        Refused();
        Texts();
        Shared();
        Siren();
        Wet();
        Words();
        Together();
        Caught();
        Sought();
        NoWrites();
    }

    // B566: the search for missing things, with the objects filtered by name first, gives what asking every object gave.
    private static void Sought()
    {
        // Missing: scene, path and where each started. The same name in two scenes, nested paths, two of one path.
        var missing = new (string Home, double Start)[]
        {
            ("Town/Props/Stall/Crate", 0), ("Harbour/Props/Stall/Crate", 40), ("Town/Props/Crate/Lid", 5), ("Town/Bench", 10),
            ("Town/Bench", 20), ("Town/Gone", 1),
        };
        var objects = new (string Name, string Home, double At)[]
        {
            ("Crate", "Town/Props/Stall/Crate", 0.1), ("Crate", "Harbour/Props/Stall/Crate", 55), ("Crate", "Town/Props/Crate", 5),
            ("Lid", "Town/Props/Crate/Lid", 5.1), ("Bench", "Town/Bench", 19.9), ("Bench", "Town/Bench", 14), ("Bench", "Town/Bench", 300),
            ("Barrel", "Town/Barrel", 2), ("Gone", "Town/Other/Gone", 1),
        };
        string Run(bool filtered)
        {
            var names = GuardRules.Names(missing.Select(m => m.Home));
            var left = missing.Select((m, i) => (m.Home, m.Start, Index: i)).ToList();
            var taken = new int[objects.Length];
            Array.Fill(taken, -1);
            foreach (bool nearest in new[] { false, true })
                for (int i = 0; i < objects.Length; i++)
                {
                    var one = objects[i];
                    if (taken[i] >= 0 || filtered && !names.Contains(one.Name)) continue;
                    var list = left.Where(m => m.Home == one.Home).ToList();
                    int match = GuardRules.Match(list.Count, n => Math.Abs(list[n].Start - one.At), nearest, out _);
                    if (match < 0) continue;
                    taken[i] = list[match].Index;
                    left.Remove(list[match]);
                }
            return string.Join(",", taken);
        }
        string every = Run(false), named = Run(true);
        _check("B566 the search by name first gives the same records as asking every object",
               every == named && every == "0,1,-1,2,4,3,-1,-1,-1", $"every: {every}; by name: {named}");
    }

    // B481: asking whether one may start changes nothing. Read from the source, as it needs the game.
    private static void NoWrites()
    {
        using var stream = typeof(FloodEventTests).Assembly.GetManifestResourceStream("rule/outside/Flood/FloodEvent.cs");
        var source = stream == null ? "" : new System.IO.StreamReader(stream).ReadToEnd();
        var bodies = new[] { "internal static string Refusal(", "internal static bool CanStart(", "private static FloodFacts Facts(" }.Select(head =>
        {
            int at = source.IndexOf(head, StringComparison.Ordinal);
            return at < 0 ? null : source.Substring(at, source.IndexOf(';', at) - at);
        }).ToList();
        // A field of its own, written with or without an operator.
        var writes = bodies.Where(b => b != null && System.Text.RegularExpressions.Regex.IsMatch(b, @"(\b_\w+\s*([-+|&]?=(?!=)|\+\+|--))|\bLastRefusal\s*=(?!=)")).ToList();
        _check("B481 Refusal and CanStart assign no field", bodies.All(b => b != null) && writes.Count == 0, string.Join(" | ", writes));
    }

    // B495
    private static void Wet()
    {
        var wrong = new List<string>();
        if (WetRules.Hide(0.9, false) || !WetRules.Hide(1.1, false) || WetRules.Hide(1.5, true) || !WetRules.Hide(2.1, true))
            wrong.Add("hiding");
        var parts = new Dictionary<string, bool> { ["a"] = true, ["off"] = false, ["b"] = true };
        var off = WetRules.Off(parts.Keys.ToList(), k => parts[k], (k, on) => parts[k] = on);
        if (parts.Values.Any(on => on)) wrong.Add("a part stayed on");
        foreach (var k in off) parts[k] = true;
        if (!parts["a"] || !parts["b"] || parts["off"]) wrong.Add("parts afterwards");
        if (WetRules.Recycle(0.4, false) || WetRules.Recycle(0.6, true) || !WetRules.Recycle(0.6, false) || !WetRules.Recycle(1.6, true))
            wrong.Add("traffic");
        _check("B495 who is hidden, which cars go, and what was off stays off", wrong.Count == 0, string.Join(", ", wrong));
    }

    // B496
    private static void Words()
    {
        var wrong = new List<string>();
        void Want(string line, bool fine, FloodSize? size = null, int fast = 1, uint? seed = null)
        {
            bool read = FloodWords.TryRead(line.Split(' ', StringSplitOptions.RemoveEmptyEntries), out var w);
            if (read != fine || fine && (w.Size != size || w.Fast != fast || w.Seed != seed))
                wrong.Add($"'{line}': {read} {w.Size} x{w.Fast} {w.Seed}");
        }
        Want("", true);
        Want("small x5 123", true, FloodSize.Small, 5, 123);
        Want("123 x5 small", true, FloodSize.Small, 5, 123);
        Want("city x9", true, FloodSize.Medium, 5);
        Want("beach", true, FloodSize.Beach);
        Want("farm x2", true, FloodSize.Big, 2);
        Want("beach farm", false);
        Want("x2 city big", true, FloodSize.Big, 2);
        Want("city", true, FloodSize.Medium);
        Want("small city x5", true, FloodSize.Small, 5);
        Want("city city", false);
        Want("village", false);
        Want("huge", false);
        Want("small big", false);
        Want("x", false);
        Want("-3", false);
        Want("small stop", false);
        if (!FloodWords.TryRead(new[] { "STOP" }, out var stop) || !stop.Stop || !FloodWords.TryRead(new[] { "info" }, out var info) || !info.Info)
            wrong.Add("stop, info");
        _check("B496 the console's words in any order, x9 is 5, a wrong one is refused", wrong.Count == 0, string.Join("; ", wrong));
    }

    // B497: table 1.1 of who may run with whom, as facts.
    private static void Together()
    {
        var wrong = new List<string>();
        var tornado = new SummonFacts
        {
            Active = true, Island = true, Tornados = true, Loaded = true, Most = 5, Asked = true,
            Player = new TargetPlayer { HasPosition = true }, Place = () => Place.Open,
        };
        // What refuses a tornado knows nothing of a flood, so it is allowed in every phase.
        if (typeof(SummonFacts).GetFields(BindingFlags.NonPublic | BindingFlags.Instance).Any(f => f.Name.Contains("Flood") || f.Name.Contains("Water")))
            wrong.Add("a tornado's facts name the flood");
        for (int running = 0; running <= 5; running++)
        {
            tornado.Running = running;
            if ((Refusals.Of(tornado) == null) != (running < 5)) wrong.Add($"tornado with {running}: {Refusals.Of(tornado)}");
        }
        var flood = new FloodFacts { Active = true, Island = true, Floods = true, Mapped = true };
        if (FloodRefusals.Of(flood) != null) wrong.Add("flood beside tornados: " + FloodRefusals.Of(flood));
        flood.Live = flood.HighWaterOn = true;
        if (FloodRefusals.Of(flood) != FloodTexts.Already) wrong.Add("flood in a flood: " + FloodRefusals.Of(flood));
        flood.PuttingBack = true;
        if (FloodRefusals.Of(flood) != FloodTexts.Clearing) wrong.Add("flood in the put-back: " + FloodRefusals.Of(flood));
        // Going down: both refusals are lifted for a player who asks, and for nobody else.
        flood.GoingDown = true;
        if (FloodRefusals.Of(flood) != FloodTexts.Clearing) wrong.Add("by itself in the put-back: " + FloodRefusals.Of(flood));
        flood.PuttingBack = false;
        if (FloodRefusals.Of(flood) != FloodTexts.Already) wrong.Add("by itself while it goes down: " + FloodRefusals.Of(flood));
        flood.Asked = true;
        flood.Player = new TargetPlayer { HasPosition = true };
        if (FloodRefusals.Of(flood) != null) wrong.Add("asked while it goes down: " + FloodRefusals.Of(flood));
        _check("B497 a flood is refused only by a flood and its put-back, a tornado only as without one", wrong.Count == 0,
               string.Join("; ", wrong));
    }

    // B493: the one storm, as Storm and FloodEvent go by StormShare and StormAgain.
    private static void Shared()
    {
        var plan = TornadoPlan.Summon(3, TornadoKind.Normal, new Point2(0, 0), 0);
        double breaks = FlyingPlan.BreakAge(plan);
        var flood = new FloodPlan(3, FloodSize.Small);
        var wrong = new List<string>();
        const double step = 0.5;
        foreach (bool tornado in new[] { false, true })
            foreach (bool sea in new[] { false, true })
                // In which order they end: each started early or late against the other.
                foreach (double born in new[] { 0.0, 200, flood.Begins(FloodPhase.High) + 100 })
                {
                    var entries = new List<VortexEntry>();
                    if (tornado) entries.Add(new VortexEntry { Born = born, Plan = plan });
                    var run = sea ? new FloodRun(flood, 1) : null;
                    int endings = 0;
                    bool was = false;
                    double last = 0, ended = 0;
                    for (double now = 0; now < 2000; now += step)
                    {
                        run?.Step(step);
                        bool wanted = StormShare.Wanted(entries, now, run != null && run.StormWanted);
                        if (wanted) last = now;
                        if (was && !wanted) { endings++; ended = now; }
                        was = wanted;
                    }
                    double tornadoEnds = tornado ? born + plan.Buildup + breaks : 0;
                    double floodEnds = sea ? flood.Begins(FloodPhase.Fall) : 0;
                    double end = Math.Max(tornadoEnds, floodEnds);
                    string what = $"tornado {tornado} at {born:F0}, flood {sea}";
                    // A tornado that waits to form wants it from the start.
                    int want = tornado || sea ? 1 : 0;
                    if (endings != want || (want > 0 && Math.Abs(ended - end) > 2 * step)) wrong.Add($"{what}: {endings} ends, last at {ended:F0}, not {end:F0}");
                }
        _check("B493 the storm is wanted until the last of tornado and flood, and ends once", wrong.Count == 0, string.Join("; ", wrong));

        var none = new List<VortexEntry>();
        var alone = new FloodRun(flood, 1);
        _check("B493 a flood alone is wanted while its storm is pending, for as long as to the fall",
               StormShare.Wanted(none, 0, alone.StormWanted) && alone.WarningLevel < Warning.RainFrom
               && Math.Abs(StormShare.Needed(none, 0, flood.Begins(FloodPhase.Fall)) - flood.Begins(FloodPhase.Fall)) < 1e-9, "");
        var stopped = new List<VortexEntry> { new VortexEntry { Born = 0, Plan = plan, EndedAt = 1 } };
        _check("B493 weather taken away: a stopped tornado wants it no more", !StormShare.Wanted(stopped, 2, false), "");

        var again = new StormAgain();
        var asked = new List<double>();
        for (double now = 0; now < 200; now += step)
        {
            // Taken away again 2 s after each time it was asked for.
            if (now == 10 || (asked.Count > 0 && now == asked[asked.Count - 1] + 2)) again.Lost(now);
            if (again.Due(now)) asked.Add(now);
        }
        _check("B493 the flood asks again 5 s later, 3 times and no more", asked.SequenceEqual(new[] { 15.0, 22, 29 }), string.Join(" ", asked));
    }

    // B498: the sirens' pause counts for tornados and floods together. As Sirens.Tick and the two starts have it.
    private static void Siren()
    {
        Tuning.SirenPause = 1;
        const double step = 0.1;
        var pause = new SirenPause();
        var tornados = new List<VortexEntry>();
        FloodRun run = null;
        bool siren = false;
        double now = 0, last = -1;
        void To(double until)
        {
            for (; now < until - 1e-9; now += step)
            {
                run?.Step(step);
                pause.Tick(now, 1, Warning.Running(tornados, now) || (run != null && run.Warned && siren), true);
                if (pause.Sounding) last = now;
            }
        }
        bool Free() => pause.Free(now, 1, Warning.Running(tornados, now) || (run != null && run.Warned), true);
        bool Call(double length, double fast)
        {
            siren = Free();
            run = new FloodRun(new FloodPlan(5, FloodSize.Small, length), fast);
            return siren;
        }
        tornados.Add(new VortexEntry { Born = Warning.Length, Warning = Warning.Length });
        To(100);
        bool early = Call(1, 1);
        To(400);
        bool late = Call(1, 1);
        _check("B498 a flood within 5 minutes of a tornado's sirens has none, after them it has", !early && late, $"{early}, {late}");
        var wrong = new List<string>();
        foreach (double length in new[] { 0.5, 1, 2 })
            foreach (double fast in new[] { 1.0, 5 })
            {
                To(now + 700);
                double from = now;
                if (!Call(length, fast)) wrong.Add($"{length} x{fast}: none");
                To(now + 200);
                if (Math.Abs(last - from - 60) > 3 * step) wrong.Add($"{length} x{fast}: to {last - from:F1} s");
            }
        _check("B498 they are quiet from second 60 on at any length and speed", wrong.Count == 0, string.Join("; ", wrong));
    }

    private static void Phases()
    {
        var wrong = new List<string>();
        int runs = 0;
        foreach (double step in new[] { 0.02, 0.4 })
            for (uint seed = 1; seed <= 200; seed++)
                foreach (var size in new[] { FloodSize.Random, FloodSize.Small, FloodSize.Medium, FloodSize.Big, FloodSize.Beach })
                    foreach (double length in new[] { 0.5, 1, 2 })
                    {
                        var plan = new FloodPlan(seed, size, length);
                        foreach (double fast in new[] { 1.0, 3, 5 })
                        {
                            var run = new FloodRun(plan, fast);
                            var entered = new List<FloodPhase>();
                            double real = 0, warned = 0;
                            string what = $"{seed} {size} {length} x{fast} step {step}";
                            for (int i = 0; run.Phase != FloodPhase.After && i < 200000; i++)
                            {
                                if (run.Warned) warned += step;
                                real += step;
                                if (run.Step(step))
                                {
                                    entered.Add(run.Phase);
                                    if (run.StormWanted != (run.Phase <= FloodPhase.High)) wrong.Add($"{what}: storm in {run.Phase}");
                                }
                                // The level still to come is looked at twice a second.
                                if (i % (int)(0.5 / Math.Max(step, 0.1) + 1) != 0) continue;
                                double level = plan.LevelAt(run.Age), need = run.Need(level);
                                if (need < level - 1e-9) wrong.Add($"{what}: need {need:F2} under {level:F2} at {run.Age:F0}");
                            }
                            runs++;
                            if (!entered.SequenceEqual(new[] { FloodPhase.Climb, FloodPhase.Streets, FloodPhase.High, FloodPhase.Fall, FloodPhase.After }))
                                wrong.Add($"{what}: {string.Join(" ", entered)}");
                            if (Math.Abs(warned - 60) > step + 1e-6) wrong.Add($"{what}: warned {warned:F2} s");
                            if (run.Step(step) || run.Stop(FloodStop.Asked)) wrong.Add($"{what}: something after the end");
                        }
                    }
        _check("B479 every phase is entered once and in order, warned 60 s at any speed, need covers the level",
               wrong.Count == 0, wrong.Count == 0 ? $"{runs} runs" : $"{wrong.Count}: {string.Join("; ", wrong.Take(3))}");
    }

    private static void Stops()
    {
        var wrong = new List<string>();
        var plan = new FloodPlan(7, FloodSize.Small);
        const double step = 0.02;
        foreach (var phase in new[] { FloodPhase.Warning, FloodPhase.Climb, FloodPhase.Streets, FloodPhase.High, FloodPhase.Fall })
        {
            double begins = plan.Begins(phase), ends = plan.Begins(phase + 1);
            foreach (double at in new[] { begins + step, (begins + ends) / 2, ends - 2 * step })
            {
                var run = new FloodRun(plan, 1);
                while (run.Age < at) run.Step(step);
                double level = plan.LevelAt(run.Age);
                string what = $"{phase} at {run.Age:F2}";
                if (run.Phase != phase) wrong.Add($"{what}: in {run.Phase}");
                double age = run.Age;
                if (!run.Stop(FloodStop.Asked) || run.Stopped != FloodStop.Asked) wrong.Add($"{what}: not stopped");
                if (run.StormWanted || run.Warned || run.WarningLevel != 0) wrong.Add($"{what}: still wants the storm");
                if (run.Need(level) != level) wrong.Add($"{what}: need {run.Need(level):F2}");
                if (run.Stop(FloodStop.Friend) || run.Step(step) || run.Age != age || run.Phase != phase) wrong.Add($"{what}: goes on");
            }
        }
        _check("B479 a stop in any phase: no storm and no warning at once, a second one does nothing", wrong.Count == 0,
               string.Join("; ", wrong.Take(4)));
    }

    private static void Swim()
    {
        const double step = 0.02;
        var wrong = new List<string>();
        void Want(string what, double got, double want)
        {
            if (Math.Abs(got - want) > 0.011) wrong.Add($"{what}: {got:F3}, not {want}");
        }
        var clock = new SwimClock();
        double For(double seconds, bool afloat, bool standing, bool resting, double limit = 40)
        {
            double lift = 1;
            for (int i = 0; i < (int)Math.Round(seconds / step); i++) lift = clock.Step(step, afloat, standing, resting, limit);
            return lift;
        }
        Want("40 s", For(40, true, false, false), 1);
        Want("45 s", For(5, true, false, false), 0.5);
        Want("50 s", For(5, true, false, false), 0);
        clock = new SwimClock();
        For(49, true, false, false);
        Want("holding at 49 s", clock.Step(step, true, false, true, 40), 1);
        Want("after holding", clock.For, 0);
        Want("40 s again", For(40, true, false, false), 1);
        Want("then 45", For(5, true, false, false), 0.5);
        clock = new SwimClock();
        For(20, true, false, false);
        For(1, false, true, false);
        Want("a second of ground", clock.For, 20);
        For(2, false, true, false);
        Want("2 s of ground", clock.For, 0);
        clock = new SwimClock();
        for (int i = 0; i < 40; i++)
        {
            For(1, true, false, false);
            For(0.5, false, false, false);
        }
        Want("afloat with gaps in the air", clock.For, 40);
        clock = new SwimClock();
        Want("never tired", For(3600, true, false, false, 0), 1);

        clock = new SwimClock();
        var said = new List<(int, double)>();
        void Listen(double seconds)
        {
            for (int i = 0; i < (int)Math.Round(seconds / step); i++)
            {
                clock.Step(step, true, false, false, 40);
                if (clock.Says != 0) said.Add((clock.Says, Math.Round(clock.For)));
            }
        }
        Listen(70);
        clock.Step(step, true, false, true, 40);
        Listen(70);
        if (!said.SequenceEqual(new[] { (1, 30.0), (2, 40.0), (1, 30.0), (2, 40.0) })) wrong.Add("lines: " + string.Join(" ", said));
        _check("B480 the lift fades from 40 s to 50; holding and 2 s of ground rest; the two lines once each", wrong.Count == 0,
               string.Join("; ", wrong));
    }

    private static void Refused()
    {
        var fine = new FloodFacts
        {
            Active = true, Island = true, Floods = true, Mapped = true, Asked = true,
            Player = new TargetPlayer { HasPosition = true },
        };
        // In the order in which they are asked.
        var each = new (string Text, Func<FloodFacts, FloodFacts> Make)[]
        {
            ("Disasters is off in this world", f => { f.Active = false; return f; }),
            ("the gate's reason", f => { f.Online = "the gate's reason"; return f; }),
            ("Only on the island", f => { f.Island = false; return f; }),
            ("Floods are off in this world", f => { f.Floods = false; return f; }),
            ("The flood stopped after an error. Load the world again to try again", f => { f.Failed = true; return f; }),
            ("The map of the sea bed didn't load", f => { f.Mapped = false; return f; }),
            ("Wait until the water goes down", f => { f.Live = true; return f; }),
            ("The last flood is still being cleared up", f => { f.HighWaterOn = true; return f; }),
            ("Wait until you are in the world", f => { f.Player.HasPosition = false; return f; }),
            ("Wait until you are back on your feet", f => { f.Player.Dead = true; return f; }),
            ("Not during a cutscene", f => { f.Player.InCutscene = true; return f; }),
        };
        var wrong = new List<string>();
        if (FloodRefusals.Of(fine) != null) wrong.Add("none: " + FloodRefusals.Of(fine));
        var mode = fine;
        mode.WhyOff = "Off while Race is running.";
        if (FloodRefusals.Of(mode) != null) wrong.Add("on, with a mode's reason: " + FloodRefusals.Of(mode));
        mode.Active = false;
        if (FloodRefusals.Of(mode) != "Off while Race is running.") wrong.Add("off in a mode: " + FloodRefusals.Of(mode));
        for (int i = 0; i < each.Length; i++)
        {
            string one = FloodRefusals.Of(each[i].Make(fine));
            if (one != each[i].Text) wrong.Add($"{each[i].Text}: {one}");
            for (int j = i + 1; j < each.Length; j++)
            {
                string two = FloodRefusals.Of(each[j].Make(each[i].Make(fine)));
                if (two != each[i].Text) wrong.Add($"{each[i].Text} + {each[j].Text}: {two}");
            }
        }
        var putting = fine;
        putting.Live = putting.PuttingBack = putting.HighWaterOn = true;
        if (FloodRefusals.Of(putting) != "The last flood is still being cleared up") wrong.Add("put-back: " + FloodRefusals.Of(putting));
        _check("B481 each refusal alone gives its text, of two the upper one", wrong.Count == 0, string.Join("; ", wrong.Take(4)));

        var unasked = fine;
        unasked.Asked = false;
        var jobs = Enum.GetValues<JobKind>().Where(k => FloodRefusals.CanStart(unasked, k, out _)).ToList();
        _check("B481 none may start by itself while anyone is on a job", jobs.SequenceEqual(new[] { JobKind.None }), string.Join(" ", jobs));
    }

    private static void Texts()
    {
        var texts = typeof(FloodTexts).GetFields(BindingFlags.NonPublic | BindingFlags.Static)
            .Where(f => f.IsLiteral).Select(f => (f.Name, Text: (string)f.GetRawConstantValue())).ToList();
        var wrong = texts.Where(t => t.Text.Length > 90 || t.Text.Any(c => c < 32 || c > 126)).Select(t => t.Name).ToList();
        // The question is a sentence in a window; all else here is a headline, a button or a refusal.
        wrong.AddRange(texts.Where(t => t.Name != nameof(FloodTexts.Question) && t.Name != nameof(FloodTexts.QuestionMountain) && t.Text.EndsWith(".")).Select(t => t.Name + " ends in a full stop"));
        // The menu button's help is two sentences, so longer than a headline.
        foreach (double length in new[] { 0.5, 1, 2 })
        {
            string help = FloodTexts.Help(length);
            if (help.Any(c => c < 32 || c > 126) || help.EndsWith(".")) wrong.Add("help " + length);
        }
        _check("B494 the texts are ASCII, at most 90 characters, no headline ends in a full stop",
               wrong.Count == 0 && texts.Count > 20, wrong.Count == 0 ? $"{texts.Count} texts" : string.Join("; ", wrong));
        _check("B494 the button's help goes by the length", FloodTexts.Help(0.5).Contains("for 3 minutes and falls for 3")
               && FloodTexts.Help(1).Contains("for 5 minutes and falls for 5") && FloodTexts.Help(2).Contains("for 10 minutes and falls for 10"),
               FloodTexts.Help(0.5));
    }

    // B499: a thing a tornado holds counts as held: not moved, so never asked whether it is doubled, and taken back when let go.
    private static void Caught()
    {
        var wrong = new List<string>();
        using var stream = typeof(FloodEventTests).Assembly.GetManifestResourceStream("rule/outside/Water/Guard.cs");
        var guard = stream == null ? "" : new System.IO.StreamReader(stream).ReadToEnd();
        foreach (var part in new[]
        {
            "Carried(Record r) => r.Owner && ObjectCatch.Holding(r.Owner.GetInstanceID()) || r.Car && ObjectCatch.Carrying(r.Car);",
            "Held(Record r) => InHands(r) || Carried(r) || r.Owner && Hanging.Falling(r.Owner);",
            "held = hands || carried",
            "if (r.Care != GuardRules.Care.Movable || !r.Present || r.Put) return;",
            "if (Held(r))",
            "if (!r.Present || r.Boat || Held(r) ||",
            "GuardRules.Ready(loaded, Held(r),",
        })
            if (!guard.Contains(part)) wrong.Add("missing: " + part);
        var kept = new GuardRules.Kept();
        for (int look = 0; look < 60; look++)
            if ((GuardRules.Look(kept, true, true, false, false, true, 0.5, false, true) & GuardRules.Todo.Lost) != 0) wrong.Add("lost while held");
        foreach (bool car in new[] { false, true })
        {
            double low = GuardRules.Low(car) - 0.1;
            if (GuardRules.Ready(true, true, false, car, low, 100) != GuardRules.Give.Wait) wrong.Add("held in the sea: not waiting");
            if (GuardRules.Ready(true, false, false, car, low, 100) != GuardRules.Give.Place) wrong.Add("let go in the sea: not placed");
            if (GuardRules.Ready(true, false, false, car, low + 1, 1) != GuardRules.Give.Back) wrong.Add("let go dry: flags not back");
        }
        _check("B499 what a tornado holds is left alone by the guard and taken back once let go", wrong.Count == 0, string.Join("; ", wrong.Take(4)));
    }
}
