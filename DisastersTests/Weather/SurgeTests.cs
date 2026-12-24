using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Disasters.Weather;

namespace DisastersTests.Weather;

/// <summary>The surge's maps and formula on the game's own ground: B530 to B535.</summary>
internal static class SurgeTests
{
    private static Action<string, bool, string> _check;

    // Arrival (the maps' clock) and top at the places below, from the offline model in C, by side: 0, 30, ... 330
    // degrees; -1 where it stays dry.
    private static readonly double[,] Places =
        { { 0, -400 }, { -49, -232 }, { 272, -226 }, { 50, 60 }, { 543, 47 }, { -700, -300 }, { 464, -846 }, { 1051, -700 }, { 1188, 202 } };
    private static readonly double[][] Table =
    {
        new[] { -1, -1, -1, -1, -1, -1, 100.06, 41.87, 89.53, 45.58, -1, -1, 126.58, 44.73, -1, -1, 64.92, 50.50 },
        new[] { -1, -1, -1, -1, -1, -1, 118.58, 42.54, 109.22, 42.68, -1, -1, 121.09, 48.72, -1, -1, 60.25, 51.17 },
        new[] { 132.84, 41.31, -1, -1, -1, -1, 135.48, 36.99, 90.74, 46.45, -1, -1, 100.16, 49.34, -1, -1, 44.38, 51.44 },
        new[] { 95.62, 44.16, -1, -1, 87.04, 43.55, 113.53, 37.52, 60.36, 48.56, -1, -1, 65.18, 48.09, -1, -1, 19.87, 51.57 },
        new[] { 91.23, 49.39, 109.32, 45.65, 111.44, 41.41, 120.58, 42.69, 83.10, 49.07, -1, -1, 79.00, 46.12, -1, -1, 50.78, 51.59 },
        new[] { 75.49, 51.30, 91.15, 49.60, 98.98, 45.75, 105.27, 48.02, 94.25, 48.32, -1, -1, 64.10, 48.81, -1, -1, 71.15, 51.49 },
        new[] { 48.81, 51.69, 64.15, 50.39, 70.83, 48.93, 78.63, 49.73, 94.98, 44.94, -1, -1, 41.52, 50.18, -1, -1, 76.07, 51.20 },
        new[] { 72.03, 51.69, 86.78, 50.14, 93.79, 49.99, 101.94, 49.38, 133.60, 42.48, -1, -1, 73.18, 50.70, -1, -1, 128.84, 49.28 },
        new[] { 79.98, 51.44, 93.89, 49.11, 101.96, 49.74, 110.01, 47.18, 143.61, 41.44, -1, -1, 92.05, 50.62, -1, -1, 150.70, 47.12 },
        new[] { 72.55, 50.51, 88.18, 45.95, 95.31, 47.51, 102.41, 42.51, -1, -1, -1, -1, 93.13, 49.93, -1, -1, 135.25, 46.08 },
        new[] { 114.75, 47.22, -1, -1, -1, -1, 132.21, 39.10, 150.67, 38.49, -1, -1, 136.28, 47.92, -1, -1, 144.31, 46.73 },
        new[] { -1, -1, -1, -1, -1, -1, 139.62, 36.28, 125.03, 44.35, -1, -1, 159.45, 42.28, -1, -1, 117.95, 48.67 },
    };

    /// <summary>The checks of what the maps and the formula give.</summary>
    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        var ground = Ground();
        if (ground == null) return;
        AsTheModel(ground);
        CityWet(ground);
        Smoothness(ground);
        Bounds(ground);
        Volume(ground);
    }

    /// <summary>The checks that measure time, for a process that has the machine to itself.</summary>
    internal static void Timed(Action<string, bool, string> check)
    {
        _check = check;
        var ground = Ground();
        if (ground == null) return;
        Cost(ground);
        DryBeforeSecond(ground);
    }

    private static SurgeGround Ground()
    {
        SeaDepth.Load();
        if (SeaDepth.Error == null) return new SurgeGround(SeaDepth.Bed);
        _check("B530 the bed map is there to run over", false, SeaDepth.Error);
        return null;
    }

    private static int Node(double v) => (int)((v + SurgeGround.Edge) / SurgeGround.Cell);

    private static void AsTheModel(SurgeGround ground)
    {
        double worstTime = 0, worstTop = 0;
        var wrong = new List<string>();
        int compared = 0;
        for (int side = 0; side < 12; side++)
        {
            var map = new SurgeMap(ground, side * 30, 1);
            for (int p = 0; p < 9; p++)
            {
                int k = Node(Places[p, 0]) * SurgeGround.Side + Node(Places[p, 1]);
                double time = Table[side][2 * p], top = Table[side][2 * p + 1];
                bool wet = map.Time[k] < 1e8 && map.Top[k] >= ground.Height[k] - 0.29;
                if (time < 0)
                {
                    if (wet) wrong.Add($"{side * 30} deg place {p} is wet");
                    continue;
                }
                if (!(map.Time[k] < 1e8)) { wrong.Add($"{side * 30} deg place {p} is dry"); continue; }
                compared++;
                double dt = Math.Abs(map.Time[k] - time), dy = Math.Abs(map.Top[k] - top);
                worstTime = Math.Max(worstTime, dt);
                worstTop = Math.Max(worstTop, dy);
                if (dt > 1 || dy > 0.5) wrong.Add($"{side * 30} deg place {p}: {map.Time[k]:F2} s {map.Top[k]:F2}, C {time:F2} s {top:F2}");
            }
        }
        _check("B530 arrival and top are the C model's at 9 places, 12 sides", wrong.Count == 0 && compared > 0,
            $"{compared} wet places, off by {worstTime:F2} s and {worstTop:F2} m at most" + (wrong.Count == 0 ? "" : ": " + string.Join("; ", wrong)));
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
        for (int side = 150; side <= 240; side += 15)
        {
            var map = new SurgeMap(ground, side, 1);
            double share = city.Count(c => map.Time[c.K] < 1e8 && map.Top[c.K] > ground.Height[c.K]) / (double)city.Count;
            least = Math.Min(least, share);
            shares.Add($"{side}: {share:P1}");
        }
        _check("B531 98 % of the city's street-level ground gets wet from 150 to 240 degrees", least >= 0.98,
            $"{city.Count} squares, {string.Join(", ", shares)}");
    }

    private static void Smoothness(SurgeGround ground)
    {
        const int seeds = 500;
        const double step = 0.005;
        double outside = 0, inside = 0, latest = 0, last = 0;
        long steps = 0;
        int unrested = 0;
        var gate = new object();
        Parallel.For(1, seeds + 1, new ParallelOptions { MaxDegreeOfParallelism = 4 }, seed =>
        {
            var surge = new Surge(ground, Surge.Side((uint)seed));
            var random = new Random(seed);
            double out_ = 0, in_ = 0;
            long count = 0;
            int bad = 0;
            // Two places each in the city, at the beach and anywhere.
            for (int p = 0; p < 6; p++)
            {
                double x = p < 2 ? -250 + 750 * random.NextDouble() : p < 4 ? -600 + 1200 * random.NextDouble() : -1550 + 3100 * random.NextDouble();
                double z = p < 2 ? -430 + 530 * random.NextDouble() : p < 4 ? -650 + 250 * random.NextDouble() : -1550 + 3100 * random.NextDouble();
                double was = surge.Height(x, z, -40);
                for (double t = -40; t <= surge.End + 20; t += step, count++)
                {
                    double y = surge.Height(x, z, t), jump = Math.Abs(y - was);
                    was = y;
                    if ((t <= -25 || t >= surge.End) && y != SurgeMap.Level) bad++;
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
                latest = Math.Max(latest, surge.End - surge.Full);
                last = Math.Max(last, surge.End);
                steps += count;
                unrested += bad;
            }
        });
        _check("B532 no jump over 0.3 m in 5 ms outside a front", outside <= 0.3 && steps > 0,
            $"{seeds} seeds, {steps} steps, largest {outside:F3} m outside, {inside:F3} m inside");
        _check("B532 exactly 6.5 before and after", unrested == 0,
            $"{unrested} steps off; over at most {latest:F0} s after the city is full, {last:F0} s after the launch");
    }

    private static void Bounds(SurgeGround ground)
    {
        var high = new List<(double X, double Z)>();
        for (int i = 0; i < SurgeGround.Side - 1; i++)
            for (int j = 0; j < SurgeGround.Side - 1; j++)
                foreach (var at in new[] { (0.0, 0.0), (0.5, 0.5) })
                {
                    double x = -SurgeGround.Edge + SurgeGround.Cell * (i + at.Item1), z = -SurgeGround.Edge + SurgeGround.Cell * (j + at.Item2);
                    if (ground.At(x, z) > 52) high.Add((x, z));
                }
        if (high.Count == 0) { Console.WriteLine("SKIP B533: no ground over 52 in the map"); return; }
        long wet = 0, under = 0, looked = 0;
        double highest = 0;
        foreach (int side in new[] { 150, 180, 195, 210, 240 })
        {
            var surge = new Surge(ground, side);
            var random = new Random(side);
            for (double t = 10; t < surge.End; t += 2)
            {
                foreach (var (x, z) in high.Where((_, n) => n % 7 == (int)(t / 2) % 7))
                {
                    looked++;
                    double y = surge.Height(x, z, t);
                    if (y > ground.At(x, z)) wet++;
                }
                double rest = surge.Rest(t);
                for (int n = 0; n < 3000; n++)
                {
                    double x = -1600 + 3200 * random.NextDouble(), z = -1600 + 3200 * random.NextDouble();
                    double y = surge.Height(x, z, t);
                    looked++;
                    highest = Math.Max(highest, y);
                    if (!(y >= rest)) under++;
                    if (ground.At(x, z) > 52 && y > ground.At(x, z)) wet++;
                }
            }
        }
        _check("B533 never under the resting sea, never wet over 52", wet == 0 && under == 0,
            $"{looked} looks, {high.Count} places over 52, {wet} wet, {under} under; highest water {highest:F1}");
    }

    // The water in a 1 m wide strip along the front's way, against what flows in at one end and out at the other, until 6 s
    // after the front has passed the far end: from 8 s the speed fades, as the land behind fills up.
    private static (double Gained, double Flowed) Strip(Surge surge, double x, double z, double length)
    {
        const double step = 1, dt = 0.02, reach = 30;
        var map = surge.Maps[0];
        int i = Node(x), j = Node(z), cells = (int)(reach / SurgeGround.Cell);
        double gx = map.Time[(i + cells) * SurgeGround.Side + j] - map.Time[(i - cells) * SurgeGround.Side + j],
               gz = map.Time[i * SurgeGround.Side + j + cells] - map.Time[i * SurgeGround.Side + j - cells],
               l = Math.Sqrt(gx * gx + gz * gz);
        gx /= l;
        gz /= l;
        double X(double a) => x + gx * a;
        double Z(double a) => z + gz * a;
        double start = surge.Arrival(0, X(0), Z(0)) - 1, end = surge.Arrival(0, X(length), Z(length)) + 6;
        double Volume(double t)
        {
            double v = 0;
            for (double a = step / 2; a < length; a += step) v += Math.Max(0, surge.Height(X(a), Z(a), t) - surge.Ground.At(X(a), Z(a))) * step;
            return v;
        }
        double Flux(double a, double t)
        {
            var p = surge.At(X(a), Z(a), t);
            return Math.Max(0, p.Y - surge.Ground.At(X(a), Z(a))) * (p.Ux * gx + p.Uz * gz);
        }
        double flowed = 0, last = start;
        for (double t = start; t < end; t += dt, last = t) flowed += (Flux(0, t + dt / 2) - Flux(length, t + dt / 2)) * dt;
        return (Volume(last) - Volume(start), flowed);
    }

    private static void Volume(SurgeGround ground)
    {
        var surge = new Surge(ground, 180, 1);
        bool all = true;
        var found = new List<string>();
        // Two places in open water, then the city's shore, the fire station's street and the mall's. On land the speed is 0.7 of
        // what would carry the water, so those sit near the limit.
        foreach (var (x, z, length) in new[] { (0.0, -1300.0, 100.0), (-200, -1100, 100), (0, -400, 40), (-49, -232, 40), (272, -226, 40) })
        {
            var (gained, flowed) = Strip(surge, x, z, length);
            all &= gained > 0 && Math.Abs(flowed - gained) <= 0.3 * gained;
            found.Add($"({x}, {z}): {gained:F0} m3 gained, {flowed:F0} flowed ({flowed / gained:P0})");
        }
        _check("B534 a strip's water and the flow through its ends agree within 30 %", all, string.Join("; ", found));
    }

    private static void Cost(SurgeGround ground)
    {
        double slowest = 0;
        var each = new List<string>();
        foreach (var (side, gain) in new[] { (180.0, 1.0), (180, 0.8), (180, 0.45), (150, 1), (240, 1) })
        {
            double fastest = double.MaxValue;
            for (int n = 0; n < 6; n++)
            {
                var clock = Stopwatch.StartNew();
                new SurgeMap(ground, side, gain);
                fastest = Math.Min(fastest, clock.Elapsed.TotalMilliseconds);
            }
            slowest = Math.Max(slowest, fastest);
            each.Add($"{side}/{gain}: {fastest:F0}");
        }
        _check("B535 a map is built in under 150 ms", slowest < 150, $"ms by side and gain, {string.Join(", ", each)}");

        var surge = new Surge(ground, 195);
        var random = new Random(1);
        var points = new (double X, double Z, double T)[200000];
        for (int n = 0; n < points.Length; n++)
            points[n] = (-700 + 1400 * random.NextDouble(), -900 + 1100 * random.NextDouble(), -30 + (surge.End + 40) * random.NextDouble());
        // As the meshes and bodies ask: many places at one moment, in the thick of it.
        var busy = points.Select((p, n) => (p.X, p.Z, T: surge.Full + 75 + 40 * (n % 2))).ToArray();
        double Time((double X, double Z, double T)[] at, bool whole)
        {
            double fastest = double.MaxValue, sum = 0;
            for (int pass = 0; pass < 8; pass++)
            {
                var clock = Stopwatch.StartNew();
                if (whole) foreach (var p in at) sum += surge.At(p.X, p.Z, p.T).Uz;
                else foreach (var p in at) sum += surge.Height(p.X, p.Z, p.T);
                fastest = Math.Min(fastest, clock.Elapsed.TotalMilliseconds);
                Thread.Sleep(20);
            }
            if (double.IsNaN(sum)) return double.NaN;
            return fastest * 1000 / at.Length;
        }
        double any = Time(points, false), thick = Time(busy, false), full = Time(points, true);
        string took = $"height {any:F3} µs a point at any moment, {thick:F3} with all waves under way; with speed and white {full:F3}";
        Console.WriteLine($"B535 {took}");
        _check("B535 a height costs under 0.3 µs a point", any < 0.3 && thick < 0.3, took);
    }

    private static void DryBeforeSecond(SurgeGround ground)
    {
        int looked = 0, wet = 0;
        foreach (int side in new[] { 150, 180, 195, 210, 240 })
        {
            var surge = new Surge(ground, side);
            foreach (var (x, z, k) in City(ground))
            {
                double g = ground.Height[k];
                if (g < 38.5 || g > 39.5 || !(surge.Maps[1].Top[k] > g)) continue;
                looked++;
                if (surge.Height(x, z, surge.Arrival(1, x, z) - 0.5) > g + 0.05) wet++;
            }
        }
        if (looked == 0) { Console.WriteLine("SKIP B535 streets dry: no street at y 39 that the second wave reaches"); return; }
        _check("B535 streets at y 39 are dry when the second front gets there", wet == 0, $"{wet} of {looked} wet");
    }
}
