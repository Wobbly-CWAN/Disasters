using System;
using System.Collections.Generic;
using Disasters;

// The storm's own lightning and darkness, without the game.
internal static class StormTests
{
    internal static void Run(Action<string, bool, string> check)
    {
        var rng = new Rng(5);
        double shortest = double.MaxValue, longest = 0;
        for (int i = 0; i < 20000; i++)
        {
            double gap = BoltPlan.Gap(rng);
            shortest = Math.Min(shortest, gap);
            longest = Math.Max(longest, gap);
        }
        check("bolt schedule: 7 to 14 s apart", shortest >= 7 && longest <= 14, $"{shortest:F2} to {longest:F2} s");

        // One to four players, up to 600 m apart.
        double closest = double.MaxValue, farthest = 0;
        int missed = 0;
        for (int i = 0; i < 20000; i++)
        {
            var players = new List<Point2>();
            for (int n = 0; n <= i % 4; n++) players.Add(new Point2(rng.Range(-300, 300), rng.Range(-300, 300)));
            if (!BoltPlan.Place(rng, players, out var at, out var told)) { missed++; continue; }
            double nearest = double.MaxValue;
            foreach (var p in players) nearest = Math.Min(nearest, p.DistanceTo(at));
            if (Math.Abs(nearest - told) > 1e-6) nearest = -1;
            closest = Math.Min(closest, nearest);
            farthest = Math.Max(farthest, nearest);
        }
        check("bolts are 120 to 300 m from the nearest player", closest >= 120 - 1e-6 && farthest <= 300 + 1e-6 && missed == 0,
              $"{closest:F1} to {farthest:F1} m, {missed} without a spot");
        check("no bolt with no player", !BoltPlan.Place(rng, new List<Point2>(), out _, out _), "");

        // On for 0.12 s, off 0.08, on 0.08: two lights per strike at most.
        int lights = 0;
        bool was = false;
        for (int ms = 0; ms < 1000; ms++)
        {
            bool lit = BoltPlan.Lit(ms / 1000.0);
            if (lit && !was) lights++;
            was = lit;
        }
        check("a bolt lights twice, done by 0.28 s", lights == 2 && !BoltPlan.Lit(0.15) && !BoltPlan.Lit(0.281), $"{lights} lights");

        check("storm tint: full by day, 0.3 at night and in a flash",
              BoltPlan.StormWeight(1, 0, false) == 1f && Math.Abs(BoltPlan.StormWeight(1, 1, false) - 0.3f) < 1e-6
              && BoltPlan.StormWeight(1, 0, true) == 0.3f && BoltPlan.StormWeight(0, 0, false) == 0f
              && BoltPlan.StormWeight(0.1f, 0, true) == 0.1f, "");
    }
}
