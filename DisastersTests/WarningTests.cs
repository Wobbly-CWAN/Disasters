using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;

/// <summary>The warning before a tornado forms (B200 to B209).</summary>
internal static class WarningTests
{
    private const double Dt = 1.0 / 30;

    internal static void Run(Action<string, bool, string> check)
    {
        Tuning.Warning = 1;
        check("B200 the warning per case",
              Warning.Seconds(true, false, true) == 15 && Warning.Seconds(false, false, true) == 40 && Warning.Seconds(true, true, true) == 3,
              "15 summoned, 40 by itself, 3 with the sirens already sounding");
        check("B201 none with the sirens off", Warning.Seconds(true, false, false) == 0 && Warning.Seconds(false, false, false) == 0, "");
        Tuning.Warning = 0;
        bool zero = Warning.Seconds(true, false, true) == 0;
        Tuning.Warning = 4;
        check("B201 warning 0 is none, 4 stretches it", zero && Warning.Seconds(true, false, true) == 60, "");
        Tuning.Warning = 1;

        bool nothing = true, rises = true, joins = true, unchanged = true;
        double jump = 0;
        foreach (var kind in new[] { TornadoKind.Normal, TornadoKind.Super })
            for (uint seed = 1; seed <= 50; seed++)
            {
                var plan = TornadoPlan.Summon(seed, kind, new Point2(0, 0), 0);
                foreach (double warning in new[] { 3.0, 15, 40 })
                {
                    var entry = new VortexEntry { Plan = plan, Born = warning, Warning = warning };
                    var gusts = new Gusts(plan.Seed, -plan.Buildup - warning, warning);
                    LifeState last = default;
                    double lastLevel = 0;
                    for (double now = 0; now < warning + plan.Buildup + plan.Growth + 5; now += Dt)
                    {
                        double age = entry.Age(now);
                        var life = Warning.Shape(LifeCurve.At(plan, age), plan, age, warning);
                        double level = Warning.Level(entry, now);
                        if (age < -plan.Buildup)
                            nothing &= (life.Unseen || life.Phase == TornadoPhase.Gone) && life.Power == 0 && life.Cloud == 0 && life.Length == 0 && life.Rings2 == 0
                                       && LifeCurve.PullRadius(plan, life) == 0 && !entry.Over(life, age);
                        if (now == 0) rises &= level == 0 && life.Wind == 0 && life.Breeze == 0;
                        else
                        {
                            rises &= level >= lastLevel;
                            // A 3 s warning is five times as steep as a 15 s one.
                            jump = Math.Max(jump, Math.Max(Math.Abs(life.Wind - last.Wind), Math.Abs(life.Breeze - last.Breeze)) * Math.Min(warning, 15) / 15);
                        }
                        last = life;
                        lastLevel = level;
                    }
                    // Without a warning, the life is as it was.
                    var plain = LifeCurve.At(plan, -plan.Buildup / 2);
                    var shaped = Warning.Shape(plain, plan, -plan.Buildup / 2, 0);
                    unchanged &= shaped.Wind == plain.Wind && shaped.Breeze == 0;
                    joins &= gusts.All[0].Start >= -plan.Buildup - warning;
                }
            }
        check("B202 nothing of it shows or pulls before the buildup, and it stays in the list", nothing, "both kinds, 50 seeds");
        check("B203 the level and the wind start at 0 and the level only rises", rises, "");
        check("B204 no jump into the buildup or out of it", jump < 0.02 && joins, $"{jump:F4} a frame at most");
        check("B204 without a warning nothing changes", unchanged, "");
        Cancel(check);
        Count(check);
        Wind(check);
        Times(check);
        Rise(check);
    }

    // Every warning has a real gust in its last 40%, and the list stays in order without overlaps.
    private static void Rise(Action<string, bool, string> check)
    {
        foreach (double warning in new[] { 3.0, 15, 40, 160 })
        {
            int without = 0, added = 0, broken = 0;
            for (uint seed = 1; seed <= 5000; seed++)
            {
                double from = -10 - warning, after = from + 0.6 * warning, end = from + warning;
                var gusts = new Gusts(seed, from, warning);
                var real = gusts.All.FirstOrDefault(g => g.Start >= after - 1e-9 && g.Start < end && g.Strength >= 0.85);
                if (real.Length <= 0 || gusts.Level(real.Start + 0.3 * real.Length) < 0.85 - 1e-9) without++;
                if (!new Gusts(seed, from).All.Any(g => g.Start == real.Start)) added++;
                for (int i = 1; i < gusts.All.Count; i++)
                    if (gusts.All[i].Start < gusts.All[i - 1].Start + gusts.All[i - 1].Length) broken++;
            }
            check($"B210 a real gust in the last 40% of a {warning:F0} s warning", without == 0 && broken == 0,
                  $"5000 seeds, {added} added, {without} without, {broken} overlaps");
        }
    }

    private static void Cancel(Action<string, bool, string> check)
    {
        var plan = TornadoPlan.Summon(7, TornadoKind.Normal, new Point2(0, 0), 0);
        var entry = new VortexEntry { Plan = plan, Born = 15, Warning = 15 };
        double age = entry.Age(10);
        entry.EndFrom = Warning.Shape(LifeCurve.At(plan, age), plan, age, 15);
        entry.EndedAt = 10;
        var half = LifeCurve.EndEarly(plan, entry.EndFrom, 4);
        var done = LifeCurve.EndEarly(plan, entry.EndFrom, LifeCurve.EndSeconds(plan));
        check("B205 Stop all in the warning: the wind dies down unseen, then it is gone",
              entry.EndFrom.Wind > 0 && half.Unseen && half.Wind > 0 && half.Wind < entry.EndFrom.Wind && half.Power == 0
              && done.Wind == 0 && done.Breeze == 0 && entry.Over(done, entry.Age(15)) && Warning.Level(new[] { entry }, 11) == 0,
              $"wind {entry.EndFrom.Wind:F2}, {half.Wind:F2} after 4 s");
    }

    private static void Count(Action<string, bool, string> check)
    {
        var list = new List<VortexEntry>();
        for (uint i = 0; i < 5; i++)
            list.Add(new VortexEntry { Id = (int)i, Order = (int)i, Target = 1, Plan = TornadoPlan.Summon(i + 1, TornadoKind.Normal, new Point2(0, 0), 0), Born = 15 + 20 * i, Warning = 15 });
        int live = list.Count(e =>
        {
            double age = e.Age(1);
            return !e.Over(Warning.Shape(LifeCurve.At(e.Plan, age), e.Plan, age, e.Warning), age);
        });
        check("B206 waiting ones count to the five", live == 5, $"{live} stay in the list");
        check("B206 the event's level: the first one forming makes it 1",
              Warning.Level(list, 7.5) == 0.5 && Warning.Level(list, 15) == 1 && Warning.Level(new List<VortexEntry>(), 1) == 0, "");
    }

    private static void Wind(Action<string, bool, string> check)
    {
        var plan = TornadoPlan.Summon(7, TornadoKind.Normal, new Point2(0, 0), 0, height: 78);
        var own = new Twister { Height = 0.6 * 78 };
        var ring = Warning.Ring(own, plan);
        var at = new V3(60, 0, 0);
        double none = Warning.Push(0, 1, 0, ring, at), full = Warning.Push(0, 1, 1, ring, at);
        check("B207 the wind on things rises from nothing to half a gust in the tornado's own ring",
              none == 0 && Math.Abs(full - 0.5) < 1e-6 && Warning.Push(0, 1, 1, ring, new V3(5000, 0, 0)) == 0
              && Catch.PullRadius(CatchKind.Prop, own) == 0 && Catch.LiftRadius(CatchKind.Player, own) == 0, $"{full:F2} at 60 m");
        var facts = new PlayerFacts { Position = at, Grounded = true };
        var push = PlayerRules.LightPush(new PlayerEntry(1), facts, ring, 1);
        facts.NoKnockout = true;
        check("B208 players get a light push at most, none with No knockout, and no lift or drag",
              push.Length > 1 && push.Length <= 3.01 && push.Y == 0 && PlayerRules.LightPush(new PlayerEntry(1), facts, ring, 1).Length == 0
              && PlayerRules.Step(new PlayerEntry(1), new PlayerFacts { Position = at }, new List<Pulling>(), 0, () => true).Act == PlayerAct.Nothing,
              $"{push.Length:F1} m/s2");
    }

    // From the press to the first cloud, touchdown and the closest point, with nothing else running.
    private static void Times(Action<string, bool, string> check)
    {
        foreach (var kind in new[] { TornadoKind.Normal, TornadoKind.Super })
        {
            var down = new List<double>();
            var close = new List<double>();
            for (uint seed = 1; seed <= 2000; seed++)
            {
                var plan = TornadoPlan.Summon(seed, kind, new Point2(0, 0), 0);
                double touchdown = Warning.Seconds(true, false, true) + plan.Buildup;
                down.Add(touchdown);
                close.Add(touchdown + plan.PlannedArrival);
            }
            down.Sort();
            close.Sort();
            check($"B209 {kind} arrival times", down[0] > 39 && close[0] > down[0],
                  $"first cloud 15 s; touchdown {down[0]:F0} to {down[1999]:F0} s (median {down[1000]:F0}); closest {close[0]:F0} to {close[1999]:F0} s (median {close[1000]:F0})");
        }
    }
}
