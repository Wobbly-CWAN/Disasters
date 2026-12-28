using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Disasters.Flood;
using Disasters.Tsunami;
using Disasters.Weather;

namespace DisastersTests;

/// <summary>The tsunami's plan over the surge's own times on the game's ground: B923.</summary>
internal static class TsunamiPlanTests
{
    internal static void Run(Action<string, bool, string> check)
    {
        SeaDepth.Load();
        if (SeaDepth.Error != null)
        {
            check("B923 the bed map is there to run over", false, SeaDepth.Error);
            return;
        }
        var ground = new SurgeGround(SeaDepth.Bed);
        const int seeds = 2000;
        var wrong = new List<string>();
        var toShore = new double[seeds];
        var total = new double[seeds];
        var shore = new double[seeds];
        var covered = new double[seeds];
        var handOver = new double[seeds];
        Parallel.For(0, seeds, new ParallelOptions { MaxDegreeOfParallelism = 4 }, n =>
        {
            uint seed = (uint)n + 1;
            var size = (TsunamiSize)(n % 3);
            var plan = new TsunamiPlan(seed, size);
            var surge = new Surge(ground, Surge.Side(seed), plan.Peak, plan.SeaSpeed(SurgeMap.StandardSea), plan.LandSpeed(SurgeMap.StandardLand));
            plan.Set(surge.Shore, surge.Covered);
            shore[n] = surge.Shore;
            covered[n] = surge.Covered;
            toShore[n] = plan.Launch + surge.Shore;
            handOver[n] = plan.Covered - plan.Shore;
            total[n] = plan.Begins(FloodPhase.After);
            var fault = Fault(plan);
            if (fault != null)
                lock (wrong) wrong.Add($"seed {seed} {size}: {fault}");
        });
        string Range(IEnumerable<double> of) => $"{of.Min():F0} to {of.Max():F0}";
        string BySize(double[] of) => string.Join(", ", Enumerable.Range(0, 3)
            .Select(s => $"{(TsunamiSize)s} {Range(of.Where((_, n) => n % 3 == s))}"));
        check("B923 the phases come in order, the level without a jump", wrong.Count == 0,
              $"{seeds} seeds" + (wrong.Count == 0 ? "" : $", {wrong.Count} wrong: " + string.Join("; ", wrong.Take(4))));
        check("B923 from the siren to the shore 85 to 120 s", toShore.All(s => s >= 85 && s <= 120), BySize(toShore));
        check("B923 the hand-over at least 90 s after the shore", handOver.All(s => s >= 90 - 1e-9), $"{handOver.Min():F0} to {handOver.Max():F0} s");
        Draws(check);
        // A beach one creeps round the island at shallow depth and is only ever summoned: up to 7:00 for it.
        bool Late(double s, int n) => (TsunamiSize)(n % 3) == TsunamiSize.Beach ? s > 420 : s >= 390;
        check("B923 over in under 6:30, a beach one in up to 7:00", !total.Where(Late).Any(), $"{BySize(total)}; {total.Where(Late).Count()} of {seeds} are not; shore {BySize(shore)}; covered {BySize(covered)}");
    }

    // The sides and the paces of many seeds.
    private static void Draws(Action<string, bool, string> check)
    {
        const int seeds = 30000;
        var sides = new int[3];
        double off = 0;
        var paces = new List<double>[] { new(), new(), new() };
        bool same = true;
        for (uint seed = 1; seed <= seeds; seed++)
        {
            double side = Surge.Side(seed);
            int n = Math.Max(0, Math.Min(2, (int)Math.Round(side / 90) - 1));
            sides[n]++;
            off = Math.Max(off, Math.Abs(side - Surge.Sides[n]));
            var plan = new TsunamiPlan(seed, (TsunamiSize)(seed % 3));
            paces[n].Add(plan.Pace);
            same &= Surge.Side(seed) == side && new TsunamiPlan(seed, TsunamiSize.City).Pace == plan.Pace;
        }
        double Median(List<double> of) => of.OrderBy(v => v).ElementAt(of.Count / 2);
        check("B948 east, south and west come equally often, at most 20 degrees off", sides.All(s => Math.Abs(s - seeds / 3) < seeds / 60) && off <= Surge.Spread,
              $"{string.Join(", ", sides)} of {seeds}, {off:F1} degrees off at most");
        check("B948 the pace is 0.85 to 1.25, the settings its middle, whatever the side, and the same for a seed",
              same && paces.All(p => p.Min() >= TsunamiPlan.Slowest && p.Min() < 0.86 && p.Max() <= TsunamiPlan.Fastest && p.Max() > 1.24 && Math.Abs(Median(p) - 1) < 0.01),
              string.Join("; ", paces.Select(p => $"{p.Min():F3} to {p.Max():F3}, middle {Median(p):F3}")));
        var slowest = new TsunamiPlan(1, TsunamiSize.City);
        var fastest = slowest;
        for (uint seed = 2; seed < 2000; seed++)
        {
            var plan = new TsunamiPlan(seed, TsunamiSize.City);
            if (plan.Pace < slowest.Pace) slowest = plan;
            if (plan.Pace > fastest.Pace) fastest = plan;
        }
        check("B948 no pace leaves the settings' range", slowest.LandSpeed(20) == 20 && slowest.SeaSpeed(26) == 26 && fastest.LandSpeed(40) == 40 && fastest.SeaSpeed(80) == 80
              && slowest.LandSpeed(28) > 23.5 && fastest.LandSpeed(28) < 35.1, $"land at 28: {slowest.LandSpeed(28):F1} to {fastest.LandSpeed(28):F1}");
        var texts = new[] { 90.0, 180, 270 }.Select(TsunamiTexts.Warning).ToArray();
        check("B948 the warning names the side and is no longer than the flood's longest", texts[0].Contains("from the east!") && texts[1].Contains("from the south!") && texts[2].Contains("from the west!")
              && TsunamiTexts.Side(70) == "east" && TsunamiTexts.Side(110) == "east" && TsunamiTexts.Side(250) == "west" && TsunamiTexts.Side(290) == "west"
              && texts.All(t => t.Length <= FloodTexts.Failed.Length) && TsunamiTexts.Help.Length <= 40, texts[1]);
    }

    private static string Fault(TsunamiPlan plan)
    {
        if (plan.Launch < TsunamiPlan.LeastLaunch) return "launched too soon";
        for (var phase = FloodPhase.Climb; phase <= FloodPhase.After; phase++)
        {
            double at = plan.Begins(phase);
            if (!(at >= plan.Begins(phase - 1)) || plan.PhaseAt(at) < phase) return $"{phase} at {at:F1} after {plan.Begins(phase - 1):F1}";
        }
        double was = plan.LevelAt(0), most = 0;
        for (double age = 0.1; age < plan.Begins(FloodPhase.After) + 5; age += 0.1)
        {
            double level = plan.LevelAt(age), rate = plan.RateAt(age);
            most = Math.Max(most, Math.Abs(level - was));
            if (Math.Abs(level - was - rate * 0.1) > 0.05) return $"the rate at {age:F1} is {rate:F2}, the level moved {level - was:F3}";
            was = level;
        }
        // The fastest is the hand-over, 1.5 x its mean.
        if (most > 0.1 * 1.5 * (plan.Peak - TsunamiPlan.Low) / 12 + 0.01) return $"a step of {most:F2} m";
        if (plan.LevelAt(0) != 6.5 || plan.LevelAt(40) != TsunamiPlan.Low || plan.LevelAt(plan.Begins(FloodPhase.High)) != plan.Peak
            || plan.LevelAt(plan.Begins(FloodPhase.After)) != 6.5) return "a level of the table is off";
        if (plan.Storm(plan.Begins(FloodPhase.Streets) - 0.1) != 2 || plan.Storm(plan.Begins(FloodPhase.Streets)) != null) return "the storm";
        return null;
    }
}
