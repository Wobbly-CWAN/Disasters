using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;

/// <summary>Where summoned tornados start and which way they go: spread out, never on top of each other (B100 to B103).</summary>
internal static class SpawnTests
{
    private const int Seeds = 2000;

    internal static void Run(Action<string, bool, string> check)
    {
        Around(check);
        Mixed(check);
        foreach (var land in new[] { "flat", "coast", "edge" }) Five(check, land);
    }

    private static double Degrees(double x, double z) => (Math.Atan2(x, z) * 180 / Math.PI + 360) % 360;

    private static void Around(Action<string, bool, string> check)
    {
        var p = new Point2(100, 0);
        int[] starts = new int[8], ways = new int[8];
        int left = 0, reached = 0;
        for (uint seed = 1; seed <= Seeds; seed++)
        {
            var plan = TornadoPlan.Summon(seed * 2654435761u, TornadoKind.Normal, p, 0);
            var s = plan.Path.Start;
            starts[(int)(Degrees(s.X - p.X, s.Z - p.Z) / 45) % 8]++;
            Point2 a = plan.Path.At(plan.Path.ArrivalAge - 1), b = plan.Path.At(plan.Path.ArrivalAge + 1);
            ways[(int)(Degrees(b.X - a.X, b.Z - a.Z) / 45) % 8]++;
            if ((b.X - a.X) * (p.Z - a.Z) - (b.Z - a.Z) * (p.X - a.X) > 0) left++;
            if (plan.Miss <= LifeCurve.PullRadius(plan, LifeCurve.At(plan, plan.Path.ArrivalAge))) reached++;
        }
        check("B100 starts all the way round", starts.All(n => n > Seeds / 8 * 0.75 && n < Seeds / 8 * 1.25), string.Join(",", starts));
        check("B101 travels every way", ways.All(n => n > Seeds / 8 * 0.75 && n < Seeds / 8 * 1.25), string.Join(",", ways));
        check("B101 passes on both sides", left > 0.45 * Seeds && left < 0.55 * Seeds, $"{left} of {Seeds} on one side");
        check("B102 every summoned one pulls at its player", reached == Seeds, $"{reached} of {Seeds}");
    }

    // Supers and normal ones by turns, for a player who stands still: their funnels' tops start clear of each other.
    private static void Mixed(Action<string, bool, string> check)
    {
        foreach (bool all in new[] { true, false })
        {
            int close = 0;
            var waits = new List<double>();
            for (uint s = 1; s <= 300; s++)
            {
                var plans = new List<TornadoPlan>();
                for (uint i = 0; i < 5; i++)
                {
                    var plan = TornadoPlan.Summon((s * 7919 + i) * 2654435761u, all || i % 2 == 0 ? TornadoKind.Super : TornadoKind.Normal,
                        new Point2(100, 0), 0, null, players: new[] { new Point2(100, 0) }, avoid: plans.Select(p => p.Path.Start).ToList(),
                        avoidHeights: plans.Select(p => p.Height).ToList());
                    foreach (var other in plans)
                        if (plan.Path.Start.DistanceTo(other.Path.Start) < PathBuilder.Apart(plan.Height, other.Height)) { close++; break; }
                    if (plan.Kind == TornadoKind.Super) waits.Add(plan.Buildup + plan.Path.ArrivalAge);
                    plans.Add(plan);
                }
            }
            waits.Sort();
            check($"B105 five {(all ? "supers" : "mixed")}: starts apart", close <= 75, $"{close} of 1500 nearer than wanted");
            check($"B105 five {(all ? "supers" : "mixed")}: a super takes about two and a half minutes", waits[0] > 120 && waits[waits.Count - 1] < 210,
                $"{waits[0]:F0} / {waits[waits.Count / 2]:F0} / {waits[waits.Count - 1]:F0} s");
        }
    }

    // Five in a row, six seconds apart, by someone who doesn't move.
    private static void Five(Action<string, bool, string> check, string land)
    {
        var p = land == "edge" ? new Point2(1150, 0) : new Point2(100, 0);
        TerrainProbe ground = (double x, double z, out double h) => { h = land == "coast" && x < 80 ? 0 : 20; return true; };
        var apart = new List<double>();
        var gaps = new List<double>();
        for (uint s = 1; s <= Seeds; s++)
        {
            var plans = new List<TornadoPlan>();
            var arrivals = new List<double>();
            for (uint i = 0; i < 5; i++)
            {
                double now = 6 * i;
                var avoid = plans.Select(o => o.Path.Start).Concat(plans.Select((o, k) => o.Path.At(now - 6 * k - o.Buildup))).ToList();
                var plan = TornadoPlan.Summon((s * 7919 + i) * 2654435761u, TornadoKind.Normal, p, 0, ground, avoid: avoid,
                                              arrivals: arrivals.Select(a => a - now).ToList());
                plans.Add(plan);
                arrivals.Add(now + plan.Buildup + plan.PlannedArrival);
            }
            double near = double.MaxValue, gap = double.MaxValue;
            for (int i = 0; i < 5; i++)
                for (int j = 0; j < i; j++)
                {
                    near = Math.Min(near, plans[i].Path.Start.DistanceTo(plans[j].Path.Start));
                    gap = Math.Min(gap, Math.Abs(arrivals[i] - arrivals[j]));
                }
            apart.Add(near);
            gaps.Add(gap);
        }
        // Hemmed in by the edge of the world, the best place may be a little nearer.
        double least = land == "edge" ? 50 : PathBuilder.StartApart;
        check($"B103 {land}: five starts apart", apart.Min() >= least - 1e-6, $"nearest {apart.Min():F0} m, median {apart.OrderBy(x => x).ElementAt(Seeds / 2):F0} m");
        check($"B103 {land}: five arrivals apart", gaps.Min() >= 3, $"least {gaps.Min():F1} s, median {gaps.OrderBy(x => x).ElementAt(Seeds / 2):F1} s");
    }
}
