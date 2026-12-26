using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Water;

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
39.78933926743268 0.034233269302038453 43.73421832712614 0.07528213547979432
42.0753512153584 -0.056329608942644716 20.646999999999977 -0.4
0 60 165 360
450 750 6.5 0
9.307142857142857 0.30761904761904757 32.37857142857142 0.30761904761904757
41.67499106928149 0.025803135764356142 48.57708381294073 0.0702016027119516
44.506578812185815 -0.055169589441651734 22.4 -0.3028571428571428
0 60 270 660
750 1350 6.5125 0.025
16.459285714285713 0.15380952380952378 37.22357142857143 0.15380952380952378
40.470851007853156 0.009326651295344547 43.396574814821776 0.025721832398069685
40.8559560057725 -0.014082402235661179 20.81 -0.1514285714285714
0 60 140.75 238.25
328.25 505.25 6.5 0
6.6368125 0.025 21.399 0.4
39.7717822276334 0.031841960477971054 44.26628512176428 0.09265118571049188
42.45107345387251 -0.06193552096493733 20.646999999999977 -0.4
0 60 165 360
450 750 6.5 0
9.307142857142857 0.30761904761904757 32.37857142857142 0.30761904761904757
41.3892571142433 0.020929111244561673 47.956798645223344 0.03020058364049226
44.033579985304875 -0.05096515542493227 22.4 -0.3028571428571428
0 60 270 660
750 1350 6.5125 0.025
16.459285714285713 0.15380952380952378 37.22357142857143 0.15380952380952378
41.82991606699206 0.009118884237732107 47.86968627110621 0.04187363890598757
43.30664024182989 -0.027584794720825867 20.81 -0.1514285714285714
0 60 140.75 273.25
363.25 540.25 6.5 0
6.7155625 0.025 24.059000000000005 0.4
42.41913899368106 0.12073869383709283 57.54739764358369 0.1763374479641107
56.916562098244604 -0.2412331089215019 21.626999999999995 -0.4
0 60 165 360
450 750 6.5 0
9.307142857142857 0.30761904761904757 32.37857142857142 0.30761904761904757
45.00285563991233 0.06195878385584837 61.57623944732312 0.16856888900969913
52.39491662892441 -0.12528814781266145 22.4 -0.3028571428571428
0 60 150 660
750 1350 6.5125 0.025
10.075 0.05 12.450314679400815 0.007450061122763715
14.32044061625111 0.007939632419677293 18.010305318377256 0.029937029955098764
14.2766757764464 -0.02080813099970468 8.3 -0.01904761904761905
0 60 82.5 210
300 450 6.5 0
6.5125 0.025 11.583745976959998 0.029518408161845915
14.183176644882968 0.07671310117807517 19.296752687656774 -0.002177246134895017
17.53871329408139 -0.09023991402668449 8.9 -0.0761904761904762";
}
