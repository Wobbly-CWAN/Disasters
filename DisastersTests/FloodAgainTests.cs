using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Disasters;
using Disasters.Flood;
using Disasters.Water;
using Disasters.Weather;

namespace DisastersTests;

/// <summary>A flood summoned while the last one goes down (B850 to B865).</summary>
internal static class FloodAgainTests
{
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Unchanged();
        HandOvers();
        Rising();
        Lowering();
        Again();
        StopSpeed();
        Runs();
        CutShort();
        Seas();
        Cleaned();
        Refused();
        Sources();
        Timer();
        Shared();
        Fits();
        Kept();
    }

    // B865: boats let go and floating stay free for as long as the sea moves; the 17th hanging one must not wait for that.
    private static void Kept()
    {
        double calm = 0;
        bool stays = HangRules.Settled(true, 10, 0, true, ref calm, 0.2, 5, 30, true, true) == HangRules.End.No;
        calm = 0;
        bool lies = HangRules.Settled(true, 10, 0, true, ref calm, 0.2, 2, 30, true, false) == HangRules.End.Free;
        bool floats = HangRules.Floats(true, true) && !HangRules.Floats(false, true) && !HangRules.Floats(true, false);
        bool room = !HangRules.Room(16, 0) && HangRules.Room(16, 1) && HangRules.Room(40, 25) && !HangRules.Room(20, 4);
        string keeper = Outside("Water/Hanging.cs");
        bool used = keeper.Contains("!HangRules.Room(Down.Count, AfloatCount)")
                    && keeper.Contains("item.Afloat = HangRules.Floats(bottom - support <= HangRules.Gap, onWater);");
        _check("B865 a freed thing that floats or lies still no longer counts among the 16 falling", stays && lies && floats && room && used,
               $"floating kept {stays}, lying given back {lies}, floats {floats}, room {room}, used {used}");
    }

    // B857
    private static void Refused()
    {
        var wrong = new List<string>();
        var fine = new FloodFacts { Active = true, Island = true, Floods = true, Mapped = true, Player = new TargetPlayer { HasPosition = true } };
        foreach (var (name, goingDown, puttingBack) in new[] { ("the fall", true, false), ("a stop", true, false), ("the put-back", true, true) })
            foreach (bool asked in new[] { false, true })
            {
                var f = fine;
                f.Live = f.HighWaterOn = true;
                f.GoingDown = goingDown;
                f.PuttingBack = puttingBack;
                f.Asked = asked;
                if ((FloodRefusals.Of(f) == null) != asked) wrong.Add($"{(asked ? "a player" : "by itself")} in {name}: {FloodRefusals.Of(f)}");
            }
        var waiting = fine;
        waiting.Asked = waiting.Live = waiting.HighWaterOn = true;
        if (FloodRefusals.Of(waiting) != FloodTexts.Already) wrong.Add("with one asked for: " + FloodRefusals.Of(waiting));
        if (!Outside("Flood/FloodEvent.cs").Contains("GoingDown = _asked == null && _run != null && _run.GoesDown,")) wrong.Add("the fact");
        _check("B857 a player may summon from the fall on, in a stop and in the put-back; none comes by itself then", wrong.Count == 0,
               string.Join("; ", wrong));
    }

    private static string Outside(string name)
    {
        using var stream = typeof(FloodAgainTests).Assembly.GetManifestResourceStream("rule/outside/" + name);
        return stream == null ? "" : new System.IO.StreamReader(stream).ReadToEnd();
    }

    // B858
    private static void Sources()
    {
        string flood = Outside("Flood/FloodEvent.cs");
        int from = flood.IndexOf("private static void TakeOver()", StringComparison.Ordinal);
        int to = flood.IndexOf("private static void Started(", StringComparison.Ordinal);
        string body = from < 0 || to < from ? "" : flood.Substring(from, to - from);
        var called = new[] { "HighWater.Begin", "Guard.", "Floaters.Begin", "Mess.Begin" }.Where(body.Contains).ToList();
        var all = typeof(FloodAgainTests).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("rule/", StringComparison.Ordinal));
        int resumes = all.Sum(n => Regex.Matches(Outside(n.Substring("rule/outside/".Length)), @"HighWater\.Resume\(").Count);
        _check("B858 taking over begins nothing anew, and nothing else resumes the high water",
               body.Contains("HighWater.Resume()") && called.Count == 0 && resumes == 1, $"{resumes} calls; {string.Join(" ", called)}");
    }

    // B861: three floods in a row with hand-overs are one live stretch to the timer.
    private static void Timer()
    {
        var shares = new[] { 1.0, 1, 1 };
        var timer = new DisasterTimer(21, 1.0, 0.1);
        timer.NoRest();
        double average = DisasterTimer.Average(Pace.Sometimes), waited = timer.Waited, passed = 0;
        int came = 0;
        for (int flood = 0; flood < 3; flood++)
            for (int s = 0; s < 400; s++, passed++)
                if (timer.Tick(1, Pace.Sometimes, true, true, shares, _ => true) != null) came++;
        bool kept = Math.Abs(timer.Waited - waited - passed / average) < 1e-9 && timer.Resting == DisasterTimer.Rest;
        timer.Due();
        int after = 0;
        while (after < 1000 && timer.Tick(1, Pace.Sometimes, true, false, shares, _ => true) == null) after++;
        _check("B861 three floods in a row: the wait is as it was, 300 s of rest from the last end",
               came == 0 && kept && Math.Abs(after + 1 - DisasterTimer.Rest) <= 1, $"{came} came, rest {after + 1} s");
    }

    // B862
    private static void Shared()
    {
        var wrong = new List<string>();
        var none = new VortexEntry[0];
        var plan = TornadoPlan.Summon(3, TornadoKind.Normal, new Point2(0, 0), 0);
        var tornado = new[] { new VortexEntry { Plan = plan, Born = 0 } };
        foreach (double level in new[] { 60.0, 20 })
        {
            var old = new FloodRun(new FloodPlan(3, FloodSize.Big), 5);
            while (old.Phase < FloodPhase.Fall) old.Step(1);
            var next = new FloodRun(new FloodPlan(4, FloodSize.Beach, 1, 90, 2, new FloodStart(level, old.Speed)), 1);
            double after = FlyingPlan.BreakAge(plan) + 100;
            if (StormShare.Wanted(none, 0, old.StormWanted)) wrong.Add("wanted in the fall");
            if (!StormShare.Wanted(none, 0, next.StormWanted)) wrong.Add($"not wanted again at {level}");
            if (!StormShare.Wanted(tornado, after, next.StormWanted)) wrong.Add("not beside an old tornado");
            if (!StormShare.Wanted(tornado, 1, old.StormWanted) || !StormShare.Wanted(tornado, 1, next.StormWanted)) wrong.Add("not with a tornado");
        }
        _check("B862 a hand-over in the fall wants the storm at once", wrong.Count == 0, string.Join("; ", wrong.Distinct()));
    }

    // B864
    private static void Fits()
    {
        var long_ = new[] { FloodTexts.GoesOnHelp, FloodTexts.Already }.Where(t => t.Length > 40).ToList();
        _check("B864 the new help lines fit", long_.Count == 0, string.Join(" | ", long_));
    }

    // B855
    private static void StopSpeed()
    {
        double worst = 0;
        foreach (double from in new[] { 6.5, 12.0, 45, 63 })
            for (double share = 0.001; share < 1; share += 0.001)
            {
                double slope = (PutBackRules.Eased(from, share + 1e-6) - PutBackRules.Eased(from, share - 1e-6)) / 2e-6 / 30;
                worst = Math.Max(worst, Math.Abs(PutBackRules.EasedSpeed(from, share, 30) - slope));
            }
        bool outside = PutBackRules.EasedSpeed(63, -0.1, 30) == 0 && PutBackRules.EasedSpeed(63, 1.2, 30) == 0;
        _check("B855 the stop's speed is the slope of its level", worst < 1e-5 && outside, $"worst {worst:E1}");
    }

    // B856
    private static void Runs()
    {
        var wrong = new List<string>();
        var run = new FloodRun(new FloodPlan(3, FloodSize.Big), 1) { TestFast = 5 };
        for (int i = 0; i < 100000 && run.Phase != FloodPhase.After; i++)
        {
            run.Step(0.1);
            double level = run.Plan.LevelAt(run.Age);
            if (run.GoesDown != run.Phase >= FloodPhase.Fall) wrong.Add($"goes down in {run.Phase}");
            if (run.Need(level) < level || run.Need(level + 9) < level + 9) wrong.Add($"need under the level in {run.Phase}");
        }
        var stopped = new FloodRun(new FloodPlan(3, FloodSize.Big), 1);
        stopped.Step(1);
        stopped.Stop(FloodStop.Asked);
        if (!stopped.GoesDown || stopped.Need(20) != 20) wrong.Add("a stopped one");
        var lower = new FloodRun(new FloodPlan(3, FloodSize.Beach, 1, 90, 2, new FloodStart(60, -0.12)), 1);
        if (lower.WarningLevel != 1 || !lower.Plan.Lowers) wrong.Add($"without a warning {lower.WarningLevel}");
        if (lower.Need(60) != 60) wrong.Add($"lowering needs {lower.Need(60)}");
        var rise = new FloodRun(new FloodPlan(3, FloodSize.Big, 1, 90, 2, new FloodStart(45, -0.12)), 1) { TestWarn = 4 };
        rise.Step(2.5);
        if (Math.Abs(rise.Age - 10) > 1e-9 || rise.WarningLevel != LifeCurve.S(0, 1, 0.5)) wrong.Add($"hurried warning {rise.Age}");
        _check("B856 a run goes down from the fall on, and what it needs is never under the sea", wrong.Count == 0,
               string.Join("; ", wrong.Distinct().Take(4)));
    }

    // B859: the put-back as HighWater takes its steps, told "Enough" in each physics step in turn.
    private static void CutShort()
    {
        var wrong = new List<string>();
        for (int told = 0; told < 12; told++)
        {
            bool enough = false;
            var order = new List<PutBackRules.Step>();
            var back = new PutBackRules(step =>
            {
                if (order.Count == 0 || order[order.Count - 1] != step) order.Add(step);
                // Things are still out of place, and in view.
                return step != PutBackRules.Step.MoveBack || enough;
            }, (_, _) => { });
            int steps = 0, after = 0;
            while (!back.Done && steps++ < 100)
            {
                if (steps > told) enough = true;
                if (enough) after++;
                back.Run();
            }
            var want = Enum.GetValues<PutBackRules.Step>().Where(s => s != PutBackRules.Step.Exits);
            if (!back.Done || after > 6 || !order.SequenceEqual(want)) wrong.Add($"told at {told}: {after} steps, {string.Join(" ", order)}");
        }
        _check("B859 a put-back cut short is over within 6 steps, in its order", wrong.Count == 0, string.Join("; ", wrong.Take(3)));
    }

    // B860
    private static void Seas()
    {
        const double dt = 0.02;
        var wrong = new List<string>();
        double fastest = 0, quickest = 0;
        foreach (double waves in new[] { 1.0, 2, 3 })
            foreach (bool stop in new[] { false, true })
                foreach (double again in new[] { 5.0, 25, 200 })
                {
                    var strength = new SeaStrength();
                    var colour = new SeaColour();
                    double height = 0, share = 0;
                    void Run(double seconds)
                    {
                        for (double t = 0; t < seconds; t += dt)
                        {
                            strength.Tick(dt, true, 0, 0, 60, 1, 0.1, 2, 12, 16);
                            colour.Tick(dt, true, strength.Height, SeaColour.Hold(true, 45), false, strength.Hurried);
                            fastest = Math.Max(fastest, Math.Abs(strength.Height - height) / dt);
                            quickest = Math.Max(quickest, Math.Abs(colour.Share - share) / dt);
                            height = strength.Height;
                            share = colour.Share;
                        }
                    }
                    strength.Ask(waves);
                    Run(240);
                    strength.Ask(null);
                    strength.Settle(true, stop ? 30 : 0);
                    Run(again);
                    strength.Settle(false, 0);
                    strength.Ask(waves);
                    Run(120);
                }
        _check("B860 waves and colour ease through a fall, a stop and a new flood", fastest <= 1 + 1e-6 && quickest <= 0.1,
               $"waves {fastest:F2} m/s, colour {quickest:F3} a second");
    }

    // B863
    private static void Cleaned()
    {
        var rng = new Rng(863);
        var cleaned = new HashSet<(int, int)>();
        var at = new Dictionary<(int, int), float>();
        var stained = new HashSet<(int, int)>();
        var wrong = new List<string>();
        for (int flood = 0; flood < 10; flood++)
        {
            for (int i = 0; i < 500; i++)
            {
                var cell = ((int)(rng.Next01() * 40), (int)(rng.Next01() * 40));
                if (cleaned.Contains(cell)) continue;
                stained.Add(cell);
                cleaned.Add(cell);
                at[cell] = (float)rng.Range(10, 60);
            }
            double level = rng.Range(10, 60);
            var above = at.Where(p => p.Value >= level).Select(p => p.Key).ToList();
            DirtRules.Uncleaned(cleaned, at, level);
            if (above.Count != cleaned.Count || !above.All(cleaned.Contains) || at.Count != cleaned.Count) wrong.Add($"flood {flood}");
            if (cleaned.Count > stained.Count) wrong.Add("more than were stained");
        }
        _check("B863 a cleaned cell stays clean until water has been over it", wrong.Count == 0, string.Join("; ", wrong.Take(3)));
    }

    private static readonly FloodSize[] Sizes = { FloodSize.Small, FloodSize.Medium, FloodSize.Big, FloodSize.Beach };
    private static readonly double[] Lengths = { 0.5, 1, 2 }, Stays = { 90, 600 };

    private static FloodPlan Any(Rng rng, FloodStart? from = null) =>
        new FloodPlan((uint)(rng.Next01() * 100000), Sizes[(int)(rng.Next01() * 4)], Lengths[(int)(rng.Next01() * 3)],
                      Stays[(int)(rng.Next01() * 2)], 2, from);

    // "Stop all" from a level, a share of its 30 s in.
    private static FloodStart Stopping(double level, double share) =>
        new FloodStart(PutBackRules.Eased(level, share), -(level - FloodPlan.Flat) * 6 * share * (1 - share) / 30);

    // A sea that goes down: a flood's own fall, or "Stop all" at any moment of one.
    private static FloodStart Sea(Rng rng)
    {
        var old = Any(rng);
        if (rng.Next01() < 0.5)
        {
            double fall = old.Begins(FloodPhase.Fall);
            double at = rng.Range(fall, old.Begins(FloodPhase.After));
            return new FloodStart(old.LevelAt(at), old.RateAt(at));
        }
        return Stopping(old.LevelAt(rng.Range(0, old.Begins(FloodPhase.After))), rng.Next01());
    }

    // What is wrong with a plan that took over from this sea, or null: B851.
    private static string HandOver(FloodPlan plan, FloodStart from)
    {
        const double dt = 0.02;
        double v0 = Math.Min(0, from.Speed);
        if (Math.Abs(plan.LevelAt(0) - from.Level) > 0.001) return $"level {plan.LevelAt(0):F3} for {from.Level:F3}";
        // Within 0.1 m of the flat sea there is no room to brake in: the plan stops it at once, on a sea that is flat to see.
        if (from.Level - FloodPlan.Flat < 0.1) return null;
        double first = (plan.LevelAt(dt) - plan.LevelAt(0)) / dt;
        if (Math.Abs(first - v0) > 0.02) return $"speed {first:F3} for {v0:F3}";
        double end = plan.Begins(plan.Lowers ? FloodPhase.High : FloodPhase.Climb), was = v0;
        for (double t = dt; t < end; t += dt)
        {
            double level = plan.LevelAt(t), rate = plan.RateAt(t);
            if (level < FloodPlan.Flat - 1e-6) return $"level {level:F3} at {t:F1}";
            if (Math.Abs(rate - was) / dt > 1.5) return $"{(rate - was) / dt:F2} m/s2 at {t:F1}";
            was = rate;
        }
        return null;
    }

    // B851
    private static void HandOvers()
    {
        var rng = new Rng(851);
        var wrong = new List<string>();
        int lowers = 0;
        for (int i = 0; i < 3000; i++)
        {
            var from = Sea(rng);
            var plan = Any(rng, from);
            if (plan.Lowers) lowers++;
            var fault = HandOver(plan, from);
            if (fault != null) wrong.Add($"{i} {from.Level:F1}/{from.Speed:F2}: {fault}");
        }
        _check("B851 3,000 hand-overs go on from the sea as it is", wrong.Count == 0 && lowers > 100 && lowers < 2900,
               wrong.Count == 0 ? $"{lowers} lower, {3000 - lowers} rise" : $"{wrong.Count}: " + string.Join("; ", wrong.Take(3)));
    }

    // B852
    private static void Rising()
    {
        var rng = new Rng(852);
        var wrong = new List<string>();
        int seen = 0;
        double fastest = 0;
        while (seen < 500)
        {
            var from = Sea(rng);
            uint seed = (uint)(rng.Next01() * 100000);
            var size = Sizes[(int)(rng.Next01() * 4)];
            var plan = new FloodPlan(seed, size, Lengths[seen % 3], 90, 2, from);
            if (plan.Lowers) continue;
            seen++;
            var drawn = new FloodPlan(seed, size, Lengths[seen % 3]);
            double climb = plan.Begins(FloodPhase.Climb), top = plan.Begins(FloodPhase.High);
            if (plan.Peak != drawn.Peak || Math.Abs(plan.LevelAt(top) - plan.Peak) > 1e-6) wrong.Add($"top {plan.LevelAt(top):F2} of {drawn.Peak:F2}");
            if (plan.WarningTime != 20 || climb != 20) wrong.Add($"warning {climb:F1}");
            for (double t = climb + 0.1; t < top - 0.1; t += 0.5)
            {
                double rate = plan.RateAt(t), slope = (plan.LevelAt(t + 0.001) - plan.LevelAt(t - 0.001)) / 0.002;
                fastest = Math.Max(fastest, rate);
                bool edge = Math.Abs(t - plan.Begins(FloodPhase.Streets)) < 0.01;
                if (!edge && (rate < 0 || rate > 0.4 + 1e-9 || Math.Abs(rate - slope) > 0.001)) wrong.Add($"{rate:F3} for {slope:F3} at {t:F1}");
            }
        }
        _check("B852 rising: 20 s of warning, at most 0.4 m/s to the drawn peak", wrong.Count == 0,
               wrong.Count == 0 ? $"fastest {fastest:F3}" : $"{wrong.Count}: " + string.Join("; ", wrong.Take(3)));
    }

    // B853
    private static void Lowering()
    {
        var rng = new Rng(853);
        var wrong = new List<string>();
        int seen = 0;
        while (seen < 500)
        {
            var from = Sea(rng);
            var plan = Any(rng, from);
            if (!plan.Lowers) continue;
            seen++;
            double top = plan.Begins(FloodPhase.High), was = plan.LevelAt(0), most = Math.Max(0.8, -from.Speed);
            if (plan.Begins(FloodPhase.Streets) != 0 || Math.Abs(plan.LevelAt(top) - plan.Peak) > 1e-6 || Math.Abs(plan.RateAt(Math.Max(0, top - 1e-7))) > 1e-4)
                wrong.Add($"ends at {plan.LevelAt(top):F3} of {plan.Peak:F3}, {plan.RateAt(top - 1e-7):F4}");
            for (double t = 0.05; t <= top; t += 0.05)
            {
                double level = plan.LevelAt(t);
                if (level > was + 1e-9 || -plan.RateAt(t) > most + 1e-6) wrong.Add($"{from.Level:F1}/{from.Speed:F2} at {t:F1}: {level - was:F4}, {plan.RateAt(t):F2}");
                was = level;
            }
        }
        double farm = new FloodPlan(1, FloodSize.Beach, 1, 90, 2, new FloodStart(60, -0.12)).Begins(FloodPhase.High);
        double drawn = new FloodPlan(1, FloodSize.Big).Peak;
        var near = new FloodPlan(1, FloodSize.Big, 1, 90, 2, new FloodStart(drawn - 0.2, 0));
        bool stays = near.Lowers && near.Peak == drawn - 0.2 && near.Begins(FloodPhase.High) == 0 && near.LevelAt(0) == near.Peak;
        _check("B853 lowering: never up, at rest at its peak", wrong.Count == 0 && farm >= 70 && farm <= 90 && stays,
               $"Farm at 60 to Beach {farm:F0} s, within 0.3 m {(stays ? "stays" : "moves")}; {wrong.Count} " + string.Join("; ", wrong.Take(3)));
    }

    // B854
    private static void Again()
    {
        var rng = new Rng(854);
        var wrong = new List<string>();
        for (int run = 0; run < 200; run++)
        {
            var plan = Any(rng);
            for (int n = 0; n < 10; n++)
            {
                double at = rng.Range(0, plan.Begins(FloodPhase.After));
                var from = rng.Next01() < 0.5 ? Stopping(plan.LevelAt(at), rng.Next01()) : new FloodStart(plan.LevelAt(at), plan.RateAt(at));
                plan = Any(rng, from);
                var fault = HandOver(plan, from);
                if (fault != null) wrong.Add($"{run}.{n}: {fault}");
            }
        }
        _check("B854 ten hand-overs in a row, with stops between", wrong.Count == 0,
               wrong.Count == 0 ? "200 chains" : $"{wrong.Count}: " + string.Join("; ", wrong.Take(3)));
    }

    // 200 numbers of ten floods: where each phase begins, and the level and the rate at seven ages.
    private static IEnumerable<double> Numbers()
    {
        var lengths = new[] { 0.5, 1, 2 };
        int n = 0;
        foreach (var size in new[] { FloodSize.Random, FloodSize.Small, FloodSize.Medium, FloodSize.Big, FloodSize.Beach })
            foreach (var seed in new uint[] { 7, 4001 })
            {
                var plan = new FloodPlan(seed, size, lengths[n++ % 3]);
                for (var phase = FloodPhase.Warning; phase <= FloodPhase.After; phase++) yield return plan.Begins(phase);
                double end = plan.Begins(FloodPhase.After);
                foreach (double share in new[] { 0.03, 0.09, 0.19, 0.31, 0.47, 0.71, 0.93 })
                {
                    yield return plan.LevelAt(share * end);
                    yield return plan.RateAt(share * end);
                }
            }
    }

    // B850
    private static void Unchanged()
    {
        var got = Numbers().Select(v => v.ToString("R", CultureInfo.InvariantCulture)).ToArray();
        if (Environment.GetEnvironmentVariable("AGAINTABLE") != null) Console.WriteLine("TABLE " + string.Join(" ", got));
        var want = Table.Split(new[] { ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        int wrong = got.Zip(want, (a, b) => a == b ? 0 : 1).Sum();
        _check("B850 a flood from the flat sea is the same to the last digit", got.Length == 200 && want.Length == 200 && wrong == 0,
               $"{got.Length} values, {wrong} differ");
    }

    // Written by the code before FloodStart (AGAINTABLE=1 prints what the code gives now).
    private const string Table = @"
0 60 140.75 238.25
328.25 505.25 6.5 0
6.6368125 0.025 21.399 0.4
39.79239931459498 0.03444734453686165 43.761947385699585 0.07575290678383301
42.09466142730675 -0.05661772430611729 20.646999999999977 -0.4
0 60 165 360
450 750 6.5 0
9.307142857142857 0.30761904761904757 32.37857142857142 0.30761904761904757
42.794055615046936 0.03796123386288877 52.948323653559264 0.1032796743169211
47.15919852923745 -0.07874843137099959 22.4 -0.3028571428571428
0 60 270 660
750 1350 6.5125 0.025
16.459285714285713 0.15380952380952378 37.22357142857143 0.15380952380952378
40.478172838620694 0.009384974824089318 43.42219244449414 0.025882681987459376
40.86902924039007 -0.014154431076529323 20.81 -0.1514285714285714
0 60 140.75 238.25
328.25 505.25 6.5 0
6.6368125 0.025 21.399 0.4
39.80853029578873 0.03432219492790694 44.65311907489745 0.09986797321908601
42.72086515816359 -0.06596091100993833 20.646999999999977 -0.4
0 60 165 360
450 750 6.5 0
9.307142857142857 0.30761904761904757 32.37857142857142 0.30761904761904757
41.59096356811513 0.022949703532150253 48.7925656481003 0.033116286351017495
44.53142726878779 -0.055390464611447025 22.4 -0.3028571428571428
0 60 270 660
750 1350 6.5125 0.025
16.459285714285713 0.15380952380952378 37.22357142857143 0.15380952380952378
43.02197923343996 0.013415582519832409 51.90760969674213 0.06160394665659801
45.44642014691821 -0.03937421568549979 20.81 -0.1514285714285714
0 60 140.75 290.25
380.25 557.25 6.5 0
6.7538124999999996 0.025 25.351000000000003 0.4
43.02328921799874 0.1340799680342029 58.28668564837172 0.21355818132593807
60.02654508767651 -0.2646270830690479 22.10299999999997 -0.4
0 60 165 360
450 750 6.5 0
9.307142857142857 0.30761904761904757 32.37857142857142 0.30761904761904757
46.44486630344889 0.07762553620963289 67.20895695847993 0.21119282179720922
55.813044683083604 -0.1556715082940765 22.4 -0.3028571428571428
0 60 150 660
750 1350 6.5125 0.025
10.075 0.05 12.257776529906428 0.005940644280858855
13.749006302141392 0.006331026168625623 16.691287349051386 0.023871649219796367
13.605792871649072 -0.01711180645536679 8.3 -0.01904761904761905
0 60 82.5 210
300 450 6.5 0
6.5125 0.025 11.58685229157239 0.030613308071503992
14.282701316063452 0.07955855162001435 19.586011452247842 -0.002177246134895017
17.770120305754244 -0.09320667058659288 8.9 -0.0761904761904762
";
}
