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
    }

    private static void Phases()
    {
        var wrong = new List<string>();
        int runs = 0;
        foreach (double step in new[] { 0.02, 0.4 })
            for (uint seed = 1; seed <= 200; seed++)
                foreach (var size in new[] { FloodSize.Random, FloodSize.Small, FloodSize.Medium, FloodSize.Big })
                    foreach (double length in new[] { 0.5, 1, 1.5 })
                    {
                        var plan = new FloodPlan(seed, size, seed % 2 == 0, length);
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
                                    if (run.StormWanted != (run.Phase < FloodPhase.High)) wrong.Add($"{what}: storm in {run.Phase}");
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
        var plan = new FloodPlan(7, FloodSize.Small, false);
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
            ("It's already flooding", f => { f.Live = true; return f; }),
            ("The last flood is still being cleared up", f => { f.HighWaterOn = true; return f; }),
            ("Wait until you are in the world", f => { f.Player.HasPosition = false; return f; }),
            ("Wait until you are back on your feet", f => { f.Player.Dead = true; return f; }),
            ("Not during a cutscene", f => { f.Player.InCutscene = true; return f; }),
        };
        var wrong = new List<string>();
        if (FloodRefusals.Of(fine) != null) wrong.Add("none: " + FloodRefusals.Of(fine));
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
        wrong.AddRange(texts.Where(t => t.Name != nameof(FloodTexts.Question) && t.Text.EndsWith(".")).Select(t => t.Name + " ends in a full stop"));
        // The menu button's help is two sentences, so longer than a headline.
        foreach (double length in new[] { 0.5, 1, 1.5 })
        {
            string help = FloodTexts.Help(length);
            if (help.Any(c => c < 32 || c > 126) || help.EndsWith(".")) wrong.Add("help " + length);
        }
        _check("B494 the texts are ASCII, at most 90 characters, no headline ends in a full stop",
               wrong.Count == 0 && texts.Count > 20, wrong.Count == 0 ? $"{texts.Count} texts" : string.Join("; ", wrong));
        _check("B494 the button's help goes by the length", FloodTexts.Help(0.5).Contains("for 5 minutes and falls for 5")
               && FloodTexts.Help(1).Contains("for 10 minutes and falls for 10"), FloodTexts.Help(0.5));
    }
}
