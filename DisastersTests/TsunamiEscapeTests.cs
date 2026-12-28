using System;
using System.Collections.Generic;
using System.Linq;
using Disasters.Tsunami;
using Disasters.Weather;
using DisastersTests.Weather;

namespace DisastersTests;

/// <summary>Everyone can get away on foot (B926), as scratch/disasters/tsunami/esc.c measures it: over the ground alone, no
/// stairs or roofs, a step no steeper than 1 in 1, each square left before the water is there.</summary>
internal static class TsunamiEscapeTests
{
    private const double Running = 6, Walkable = 5, HandOver = 12;
    /// <summary>Squares of 4 ha, and of 0.25 ha.</summary>
    private const int Large = 1600, Small = 100;
    private const int Side = SurgeGround.Side, Count = SurgeGround.Count;

    internal static void Run(Action<string, bool, string> check)
    {
        SeaDepth.Load();
        if (SeaDepth.Error != null)
        {
            check("B926 the bed map is there to run over", false, SeaDepth.Error);
            return;
        }
        var ground = new SurgeGround(SeaDepth.Bed);
        var height = ground.Height;
        var city = new List<int>();
        for (int i = 0; i < Side; i++)
            for (int j = 0; j < Side; j++)
            {
                double x = -SurgeGround.Edge + SurgeGround.Cell * i, z = -SurgeGround.Edge + SurgeGround.Cell * j;
                int k = i * Side + j;
                if (x > Surge.CityWest && x < Surge.CityEast && z > Surge.CitySouth && z < Surge.CityNorth
                    && height[k] >= Surge.CityLow && height[k] <= Surge.CityHigh) city.Add(k);
            }
        // Farm is only ever summoned and chosen on purpose: it can't be outrun from everywhere, so it is only told.
        var (low, high) = TsunamiPlan.Peaks(TsunamiSize.City);
        Sizes(check, ground, height, city, "City", new[] { low, (low + high) / 2, high }, Large, "4 ha");
        (low, high) = TsunamiPlan.Peaks(TsunamiSize.Farm);
        Sizes((name, ok, said) => Console.WriteLine($"DATA {name}: {(ok ? "yes" : "no")}; {said}"),
            ground, height, city, "Farm", new[] { low, (low + high) / 2, high }, Small, "0.25 ha");
    }

    private static void Sizes(Action<string, bool, string> check, SurgeGround ground, float[] height, List<int> city, string size,
                              double[] tops, int large, string area)
    {
        var rows = new List<string>();
        int stuck = 0, cases = 0;
        double tightest = double.MaxValue, spare = double.MaxValue;
        var where = "";
        foreach (double top in tops)
            foreach (double side in SurgeTests.EverySide)
            {
                cases++;
                // The fastest leaves the least time.
                var surge = new Surge(ground, side, top, TsunamiPlan.Fastest * SurgeMap.StandardSea, TsunamiPlan.Fastest * SurgeMap.StandardLand);
                double siren = -Math.Max(TsunamiPlan.LeastLaunch, TsunamiPlan.LeastToShore - surge.Shore);
                var latest = Latest(height, surge, top, large);
                double least = double.MaxValue;
                int at = -1, late = 0;
                foreach (int k in city)
                {
                    double margin = latest[k] - siren;
                    if (margin < 0) late++;
                    else spare = Math.Min(spare, margin);
                    if (margin < least) (least, at) = (margin, k);
                }
                stuck += late;
                string here = $"x {-SurgeGround.Edge + SurgeGround.Cell * (at / Side):F0} z {-SurgeGround.Edge + SurgeGround.Cell * (at % Side):F0}";
                if (least < tightest) (tightest, where) = (least, $"top {top} side {side} at {here}");
                if (late > 0) rows.Add($"top {top} side {side}: {late} can't, worst {here}");
            }
        check($"B926 {size}: from every city street, leaving at the siren at 6 m/s, dry ground of {area} is reached first",
            stuck == 0 && city.Count > 1000,
            $"{city.Count} squares, {cases} waves; {stuck} can't; the tightest of those that can has {spare:F0} s to spare; tightest {(tightest < -1e8 ? "no way at all" : $"{tightest:F0} s to spare")} ({where})" +
            (rows.Count == 0 ? "" : ": " + string.Join("; ", rows.Take(6))));
    }

    // For each square the latest moment, on the surge's clock, one can leave it and still get to dry ground.
    private static double[] Latest(float[] height, Surge surge, double top, int large)
    {
        var wet = new double[Count];
        for (int k = 0; k < Count; k++)
        {
            if (height[k] >= top) wet[k] = double.PositiveInfinity;
            else
            {
                float time = surge.Map.Time[k];
                // What the front never gets to is under the sea once the level has come up.
                wet[k] = time < 1e8f ? Surge.Lead + time : surge.Covered + HandOver;
            }
        }
        var latest = Enumerable.Repeat(double.NegativeInfinity, Count).ToArray();
        var open = new PriorityQueue<int, double>();
        var seen = new bool[Count];
        var patch = new List<int>();
        for (int first = 0; first < Count; first++)
        {
            if (seen[first] || height[first] < top) continue;
            patch.Clear();
            patch.Add(first);
            seen[first] = true;
            for (int n = 0; n < patch.Count; n++)
            {
                int i = patch[n] / Side, j = patch[n] % Side;
                for (int e = 0; e < 4; e++)
                {
                    int x = i + (e == 0 ? 1 : e == 1 ? -1 : 0), z = j + (e == 2 ? 1 : e == 3 ? -1 : 0);
                    if (x < 0 || z < 0 || x >= Side || z >= Side || seen[x * Side + z] || height[x * Side + z] < top) continue;
                    seen[x * Side + z] = true;
                    patch.Add(x * Side + z);
                }
            }
            if (patch.Count < large) continue;
            foreach (int k in patch)
            {
                latest[k] = double.PositiveInfinity;
                open.Enqueue(k, double.NegativeInfinity);
            }
        }
        var done = new bool[Count];
        while (open.TryDequeue(out int k, out _))
        {
            if (done[k]) continue;
            done[k] = true;
            int i = k / Side, j = k % Side;
            for (int a = -1; a < 2; a++)
                for (int b = -1; b < 2; b++)
                {
                    int x = i + a, z = j + b;
                    if ((a == 0 && b == 0) || x < 0 || z < 0 || x >= Side || z >= Side) continue;
                    int to = x * Side + z;
                    double length = a != 0 && b != 0 ? 1.414 * SurgeGround.Cell : SurgeGround.Cell;
                    if (done[to] || height[to] < Walkable || Math.Abs(height[to] - height[k]) > length) continue;
                    double by = Math.Min(latest[k], Math.Min(wet[to], wet[k])) - length / Running;
                    if (by <= latest[to]) continue;
                    latest[to] = by;
                    open.Enqueue(to, -by);
                }
        }
        return latest;
    }
}
