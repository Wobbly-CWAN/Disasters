using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Disasters.Tsunami;
using Disasters.Weather;

namespace DisastersTests.Weather;

/// <summary>The surge's maps and formula on the game's own ground: B530 to B535.</summary>
internal static class SurgeTests
{
    private static Action<string, bool, string> _check;

    // Seconds after the launch from scratch/disasters/tsunami/uniform.py on the same bed map: the top, the side, the city's
    // shore (0, -400), the first city street reached and the last.
    private static readonly double[,] OldModel =
    {
        { 47, 150, 96, 93, 146 }, { 47, 180, 70, 66, 121 }, { 47, 195, 83, 79, 138 }, { 47, 210, 93, 87, 148 }, { 47, 240, 101, 94, 156 },
        { 53, 150, 94, 92, 138 }, { 53, 180, 68, 65, 116 }, { 53, 195, 81, 77, 131 }, { 53, 210, 91, 86, 141 }, { 53, 240, 99, 93, 149 },
        { 65, 150, 94, 92, 138 }, { 65, 180, 68, 65, 115 }, { 65, 195, 81, 77, 131 }, { 65, 210, 91, 86, 141 }, { 65, 240, 99, 93, 149 },
    };

    // The same at the standard speeds, from scratch/disasters/speed2/uniform-speed2.py.
    private static readonly double[,] Model =
    {
        { 47, 150, 52, 51, 73 }, { 47, 180, 41, 39, 62 }, { 47, 195, 46, 45, 69 }, { 47, 210, 51, 48, 73 }, { 47, 240, 54, 51, 77 },
        { 53, 150, 51, 50, 69 }, { 53, 180, 40, 39, 60 }, { 53, 195, 46, 44, 66 }, { 53, 210, 50, 48, 70 }, { 53, 240, 53, 51, 74 },
        { 65, 150, 51, 50, 69 }, { 65, 180, 40, 39, 60 }, { 65, 195, 46, 44, 66 }, { 65, 210, 50, 48, 70 }, { 65, 240, 53, 51, 74 },
        // From the east and the west, by scratch/disasters/tsunami-random/uniform-random.py: the shore is the earlier of its two points.
        { 47, 70, 54, 54, 85 }, { 47, 90, 45, 45, 75 }, { 47, 110, 51, 52, 80 }, { 47, 250, 54, 51, 76 }, { 47, 270, 51, 48, 73 }, { 47, 290, 63, 60, 86 },
        { 65, 70, 53, 53, 80 }, { 65, 90, 44, 44, 70 }, { 65, 110, 50, 50, 76 }, { 65, 250, 53, 50, 73 }, { 65, 270, 50, 47, 70 }, { 65, 290, 63, 60, 83 },
    };

    /// <summary>The sides a wave can come from: the middle and both ends of each.</summary>
    internal static readonly double[] EverySide = Surge.Sides.SelectMany(s => new[] { s - Surge.Spread, s, s + Surge.Spread }).ToArray();

    /// <summary>The checks of what the maps and the formula give.</summary>
    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        var ground = Ground();
        if (ground == null) return;
        AsTheModel(ground, Model, SurgeMap.StandardSea, SurgeMap.StandardLand, SurgeMap.StandardLeast, "");
        AsTheModel(ground, OldModel, 26, 11, 4.4, ", at 0.3.0's speeds");
        Sweeps(ground);
        Outruns(ground, SurgeMap.StandardLand, 0.002);
        Outruns(ground, 20, 0.01);
        CityWet(ground);
        Smoothness(ground);
        Bounds(ground);
    }

    /// <summary>The checks that measure time, for a process that has the machine to itself.</summary>
    internal static void Timed(Action<string, bool, string> check)
    {
        _check = check;
        var ground = Ground();
        if (ground == null) return;
        Cost(ground);
    }

    private static SurgeGround Ground()
    {
        SeaDepth.Load();
        if (SeaDepth.Error == null) return new SurgeGround(SeaDepth.Bed);
        _check("B530 the bed map is there to run over", false, SeaDepth.Error);
        return null;
    }

    private static int Node(double v) => (int)((v + SurgeGround.Edge) / SurgeGround.Cell);

    private static void AsTheModel(SurgeGround ground, double[,] model, double open, double land, double least, string which)
    {
        var city = City(ground).ToList();
        double worst = 0;
        var wrong = new List<string>();
        for (int row = 0; row < model.GetLength(0); row++)
        {
            var surge = new Surge(ground, model[row, 1], model[row, 0], open, land, least);
            var times = city.Where(c => surge.Map.Time[c.K] < 1e8).Select(c => Surge.Lead + surge.Map.Time[c.K]).ToList();
            double[] here = { surge.Shore, times.Min(), times.Max() };
            for (int n = 0; n < 3; n++)
            {
                double off = Math.Abs(here[n] - model[row, 2 + n]);
                worst = Math.Max(worst, off);
                if (off > 2) wrong.Add($"top {model[row, 0]} side {model[row, 1]} #{n}: {here[n]:F1}, model {model[row, 2 + n]}");
            }
        }
        _check("B530 the city's shore, first and last street are reached when the model says" + which, wrong.Count == 0,
            $"{model.GetLength(0)} cases, off by {worst:F2} s at most" + (wrong.Count == 0 ? "" : ": " + string.Join("; ", wrong)));
    }

    // On foot nobody outruns the front: its own speed over land, from the map's times, against the fastest run there is. The
    // rest are narrow ridges where two fronts' times are evened together.
    private static void Outruns(SurgeGround ground, double land, double share)
    {
        const double fastest = 11.3;
        const int side = SurgeGround.Side;
        int seen = 0, slow = 0;
        var h = ground.Height;
        foreach (double top in new[] { 47.0, 65 })
            foreach (double from in Surge.Sides)
            {
                var time = new SurgeMap(ground, from, top, SurgeMap.StandardSea, land).Time;
                for (int i = 1; i < side - 1; i++)
                    for (int j = 1; j < side - 1; j++)
                    {
                        int k = i * side + j;
                        if (h[k] < 7 || h[k] > top - 0.5 || time[k] >= 1e8) continue;
                        bool inside = true;
                        foreach (int d in new[] { 1, -1, side, -side }) inside &= time[k + d] < 1e8 && h[k + d] < top - 0.5;
                        if (!inside) continue;
                        double a = (time[k + side] - time[k - side]) / (2 * SurgeGround.Cell), b = (time[k + 1] - time[k - 1]) / (2 * SurgeGround.Cell);
                        seen++;
                        if (Math.Sqrt(a * a + b * b) * fastest > 1) slow++;
                    }
            }
        _check($"B947 on foot nobody outruns the front, at {land:F0} m/s over land", seen > 100000 && slow <= share * seen,
               $"{slow} of {seen} squares under {fastest} m/s ({100.0 * slow / seen:F2} %, {100 * share:F1} allowed)");
    }

    // The sea sweeps as it did; the street's current is twice as strong, lasts, and draws out before the front.
    private static void Sweeps(SurgeGround ground)
    {
        var now = new Surge(ground, 195, 50);
        var was = new Surge(ground, 195, 50, 26, 11, 4.4);
        double Flat(SurgePoint p) => Math.Sqrt(p.Ux * p.Ux + p.Uz * p.Uz);
        double Most(Surge surge, double x, double z, double from, double to)
        {
            double most = 0, arrives = surge.Arrival(x, z);
            for (double t = arrives + from; t < arrives + to; t += 0.02) most = Math.Max(most, Flat(surge.At(x, z, t, -1.5)));
            return most;
        }
        const double sx = -283.6, sz = -212.5;
        double sea = Most(now, 0, -1200, -1, 60), seaWas = Most(was, 0, -1200, -1, 60), street = Most(now, sx, sz, -1, 60);
        double later = Flat(now.At(sx, sz, now.Arrival(sx, sz) + 25, -1.5)), gone = Most(now, sx, sz, 47, 100);
        _check("B946 the settings start at the standard speeds, and the sea sweeps as fast as in 0.3.0",
               Disasters.Tuning.TsunamiSea == SurgeMap.StandardSea && Disasters.Tuning.TsunamiLand == SurgeMap.StandardLand
               && Math.Abs(sea - seaWas) <= 0.1 * seaWas, $"open sea {sea:F1} against {seaWas:F1} m/s at most");
        _check("B946 the street's current is 14 m/s at the front, 7.7 after 25 s and under 0.5 from 47 s on",
               Math.Abs(street - 14) <= 0.7 && Math.Abs(later - 7.7) <= 0.5 && gone < 0.5,
               $"{street:F2} at most, {later:F2} at 25 s, {gone:F2} at most from 47 s");

        double most = 0, back = 0, dry = 0;
        foreach (var (x, z) in new[] { (0.0, -1200.0), (60.0, -900.0) })
        {
            double arrives = now.Arrival(x, z);
            for (double t = arrives - 80; t < arrives - 0.01; t += 0.1)
            {
                var p = now.At(x, z, t, -1.5);
                now.Way(x, z, out double dx, out double dz);
                most = Math.Max(most, Flat(p));
                back = Math.Max(back, p.Ux * dx + p.Uz * dz);
            }
        }
        for (double t = now.Arrival(sx, sz) - 80; t < now.Arrival(sx, sz) - 0.01; t += 0.1) dry = Math.Max(dry, Flat(now.At(sx, sz, t, -1.5)));
        _check("B946 before the front the sea draws toward the wave, at most 5 m/s, and a dry street not at all",
               most > 1 && most <= 5 && back <= 0 && dry == 0, $"{most:F2} at most, {back:F2} with the wave, {dry:F2} in the street");

        var city = City(ground).ToList();
        double worst = 0;
        string where = "";
        foreach (double pace in new[] { TsunamiPlan.Slowest, TsunamiPlan.Fastest })
            foreach (double side in EverySide)
            {
                var surge = new Surge(ground, side, 50, SurgeMap.StandardSea * pace, SurgeMap.StandardLand * pace);
                // The hand-over, as TsunamiPlan has it: 90 s after the shore at the earliest.
                double over = Math.Max(surge.Shore + 90, surge.Covered);
                foreach (var c in city)
                {
                    double speed = Flat(surge.At(c.X, c.Z, over - 8, -1.5));
                    if (speed <= worst) continue;
                    worst = speed;
                    where = $"side {side}, pace {pace}, at {c.X:F0},{c.Z:F0}, {over - 8 - surge.Arrival(c.X, c.Z):F0} s after the front";
                }
            }
        _check("B946 in every city street the current is under 0.5 m/s 8 s before the hand-over", city.Count > 0 && worst < 0.5,
               $"{city.Count} squares, {worst:F2} m/s at most ({where})");
    }

    private static IEnumerable<(double X, double Z, int K)> City(SurgeGround ground)
    {
        for (int i = 0; i < SurgeGround.Side; i++)
            for (int j = 0; j < SurgeGround.Side; j++)
            {
                double x = -SurgeGround.Edge + SurgeGround.Cell * i, z = -SurgeGround.Edge + SurgeGround.Cell * j;
                int k = i * SurgeGround.Side + j;
                if (x > Surge.CityWest && x < Surge.CityEast && z > Surge.CitySouth && z < Surge.CityNorth
                    && ground.Height[k] >= Surge.CityLow && ground.Height[k] <= Surge.CityHigh) yield return (x, z, k);
            }
    }

    private static void CityWet(SurgeGround ground)
    {
        var city = City(ground).ToList();
        if (city.Count == 0) { Console.WriteLine("SKIP B531: no city ground in the map"); return; }
        var shares = new List<string>();
        double least = 1;
        foreach (double top in new[] { 47.0, 51, 65 })
            foreach (double side in EverySide)
            {
                var map = new SurgeMap(ground, side, top);
                double share = city.Count(c => map.Time[c.K] < 1e8 && top > ground.Height[c.K]) / (double)city.Count;
                least = Math.Min(least, share);
                shares.Add($"{top}/{side}: {share:P1}");
            }
        _check("B531 99.5 % of the city's street-level ground gets wet at 47, 51 and 65 from every side", least >= 0.995,
            $"{city.Count} squares, least {least:P2}; {string.Join(", ", shares)}");
    }

    private static void Smoothness(SurgeGround ground)
    {
        const int seeds = 500;
        const double step = 0.005;
        double outside = 0, inside = 0;
        long steps = 0;
        int unrested = 0;
        var gate = new object();
        Parallel.For(1, seeds + 1, new ParallelOptions { MaxDegreeOfParallelism = 4 }, seed =>
        {
            var surge = new Surge(ground, Surge.Side((uint)seed), 47 + 4 * (seed % 7) / 6.0);
            var random = new Random(seed);
            double out_ = 0, in_ = 0;
            long count = 0;
            int bad = 0;
            // Two places each in the city, at the beach and anywhere.
            for (int p = 0; p < 6; p++)
            {
                double x = p < 2 ? -250 + 750 * random.NextDouble() : p < 4 ? -600 + 1200 * random.NextDouble() : -1550 + 3100 * random.NextDouble();
                double z = p < 2 ? -430 + 530 * random.NextDouble() : p < 4 ? -650 + 250 * random.NextDouble() : -1550 + 3100 * random.NextDouble();
                double was = surge.Height(x, z, -40, SurgeMap.Level);
                for (double t = -40; t <= surge.Covered + 60; t += step, count++)
                {
                    double y = surge.Height(x, z, t, SurgeMap.Level), jump = Math.Abs(y - was);
                    was = y;
                    if (t <= -25 && y != SurgeMap.Level) bad++;
                    if (jump <= 0) continue;
                    if (jump > out_ || jump > in_)
                    {
                        if (surge.InFront(x, z, t)) in_ = Math.Max(in_, jump);
                        else out_ = Math.Max(out_, jump);
                    }
                }
            }
            lock (gate)
            {
                outside = Math.Max(outside, out_);
                inside = Math.Max(inside, in_);
                steps += count;
                unrested += bad;
            }
        });
        _check("B532 no jump over 0.3 m in 5 ms outside a front", outside <= 0.3 && steps > 0,
            $"{seeds} seeds, {steps} steps, largest {outside:F3} m outside, {inside:F3} m inside");
        _check("B532 exactly the resting level before", unrested == 0, $"{unrested} steps off");
    }

    private static void Bounds(SurgeGround ground)
    {
        // The city's highest; the crest at sea rears over it, so ground is what stays dry.
        const double Peak = 51;
        var high = new List<(double X, double Z)>();
        for (int i = 0; i < SurgeGround.Side - 1; i++)
            for (int j = 0; j < SurgeGround.Side - 1; j++)
                foreach (var at in new[] { (0.0, 0.0), (0.5, 0.5) })
                {
                    double x = -SurgeGround.Edge + SurgeGround.Cell * (i + at.Item1), z = -SurgeGround.Edge + SurgeGround.Cell * (j + at.Item2);
                    if (ground.At(x, z) > Peak) high.Add((x, z));
                }
        if (high.Count == 0) { Console.WriteLine("SKIP B533: no ground over 51 in the map"); return; }
        long wet = 0, under = 0, looked = 0;
        double highest = 0;
        foreach (double side in new[] { 70.0, 90, 180, 270, 290 })
        {
            var surge = new Surge(ground, side, Peak);
            var random = new Random((int)side);
            for (double t = 10; t < surge.Covered + 30; t += 2)
            {
                foreach (var (x, z) in high.Where((_, n) => n % 7 == (int)(t / 2) % 7))
                {
                    looked++;
                    double y = surge.Height(x, z, t, SurgeMap.Level);
                    if (y > ground.At(x, z)) wet++;
                }
                const double rest = SurgeMap.Level;
                for (int n = 0; n < 3000; n++)
                {
                    double x = -1600 + 3200 * random.NextDouble(), z = -1600 + 3200 * random.NextDouble();
                    double y = surge.Height(x, z, t, rest);
                    looked++;
                    highest = Math.Max(highest, y);
                    if (!(y >= rest)) under++;
                    if (ground.At(x, z) > Peak && y > ground.At(x, z)) wet++;
                }
            }
        }
        _check("B533 never under the resting sea, never wet on ground over the top", wet == 0 && under == 0,
            $"{looked} looks, {high.Count} places over {Peak}, {wet} wet, {under} under; highest water {highest:F1}");
    }

    private static void Cost(SurgeGround ground)
    {
        double slowest = 0;
        var each = new List<string>();
        foreach (var (side, top) in new[] { (180.0, 47.0), (180, 51), (180, 65), (90, 50), (270, 50) })
        {
            double fastest = double.MaxValue;
            for (int n = 0; n < 6; n++)
            {
                var clock = Stopwatch.StartNew();
                new SurgeMap(ground, side, top);
                fastest = Math.Min(fastest, clock.Elapsed.TotalMilliseconds);
            }
            slowest = Math.Max(slowest, fastest);
            each.Add($"{side}/{top}: {fastest:F0}");
        }
        _check("B535 a map is built in under 150 ms", slowest < 150, $"ms by side and top, {string.Join(", ", each)}");

        var surge = new Surge(ground, 195, 50);
        var random = new Random(1);
        var points = new (double X, double Z, double T)[200000];
        for (int n = 0; n < points.Length; n++)
            points[n] = (-700 + 1400 * random.NextDouble(), -900 + 1100 * random.NextDouble(), -30 + (surge.Covered + 70) * random.NextDouble());
        // As the meshes and bodies ask: many places at one moment, in the thick of it.
        var busy = points.Select((p, n) => (p.X, p.Z, T: surge.Shore + 40 * (n % 2))).ToArray();
        double Time((double X, double Z, double T)[] at, bool whole)
        {
            double fastest = double.MaxValue, sum = 0;
            for (int pass = 0; pass < 8; pass++)
            {
                var clock = Stopwatch.StartNew();
                if (whole) foreach (var p in at) sum += surge.At(p.X, p.Z, p.T, SurgeMap.Level).Uz;
                else foreach (var p in at) sum += surge.Height(p.X, p.Z, p.T, SurgeMap.Level);
                fastest = Math.Min(fastest, clock.Elapsed.TotalMilliseconds);
                Thread.Sleep(20);
            }
            if (double.IsNaN(sum)) return double.NaN;
            return fastest * 1000 / at.Length;
        }
        double any = Time(points, false), thick = Time(busy, false), full = Time(points, true);
        string took = $"height {any:F3} µs a point at any moment, {thick:F3} with the front in the city; with speed and white {full:F3}";
        Console.WriteLine($"B535 {took}");
        _check("B535 a height costs under 0.3 µs a point", any < 0.3 && thick < 0.3, took);
    }
}
