using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Disasters.Weather;

namespace DisastersTests.Weather;

/// <summary>The storm sea's formula without the game (B400 to B405, B425).</summary>
internal static class SeaTests
{
    private const double Deep = 16.5;
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Heights();
        Slopes();
        Growing();
        Shallow();
        Speed();
        Drawn();
        Simulated();
        Cost();
    }

    // One place for 80 minutes, cut into waves where the water rises through the sea's level.
    private static List<(double Height, double Front, double Climb, double Seconds, double Over, double Rose)> Waves(SeaShape sea, double depth)
    {
        const double step = 0.1;
        var waves = new List<(double, double, double, double, double, double)>();
        double over = 0, rose = 0;
        double before = 0, low = 0, high = 0, front = 0, climb = 0, since = -1, was = 0;
        for (int i = 0; i < 80 * 60 * 10; i++)
        {
            double t = i * step;
            sea.At(-950, -950, t, depth, null, out var p);
            // As the eye sees them: the front over 3 m, the climb over a step.
            double seen = Math.Atan((sea.HeightAt(-950, -951.5, t, depth) - sea.HeightAt(-950, -948.5, t, depth)) / 3) * 180 / Math.PI;
            double climbed = i > 0 ? (p.Y - was) / step : 0;
            was = p.Y;
            if (i > 0 && before < 0 && p.Y >= 0)
            {
                if (since >= 0) waves.Add((high - low, front, climb, t - since, over, rose));
                since = t;
                low = high = front = climb = over = rose = 0;
            }
            low = Math.Min(low, p.Y);
            high = Math.Max(high, p.Y);
            front = Math.Max(front, Math.Atan(-p.Gz) * 180 / Math.PI);
            climb = Math.Max(climb, p.Uy);
            over = Math.Max(over, seen);
            rose = Math.Max(rose, climbed);
            before = p.Y;
        }
        return waves;
    }

    private static double Third(List<(double Height, double Front, double Climb, double Seconds, double Over, double Rose)> waves) =>
        waves.OrderByDescending(w => w.Height).Take(waves.Count / 3).Average(w => w.Height);

    private static void Heights()
    {
        foreach (double height in new[] { 2.0, 6, 12, 16 })
        {
            // In deep water the height is the one you meet; at the sea's usual depth the bed holds the troughs up.
            double deep = Third(Waves(new SeaShape(height, 1), 100));
            _check($"B400 the highest third of a {height} m sea in deep water is 0.95 to 1.0 of it",
                   deep >= 0.95 * height && deep <= height, $"{deep:F2} m");
        }
        var thirds = new Dictionary<double, double>();
        foreach (double height in new[] { 2.0, 6, 12, 16 })
        {
            var waves = Waves(new SeaShape(height, 1), Deep);
            double third = thirds[height] = Third(waves);
            var big = waves.OrderByDescending(w => w.Height).Take(waves.Count / 3).ToList();
            string Spread(Func<(double Height, double Front, double Climb, double Seconds, double Over, double Rose), double> of, string format)
            {
                var sorted = big.Select(of).OrderBy(v => v).ToList();
                return $"{sorted[sorted.Count / 2].ToString(format)} ({sorted[sorted.Count * 9 / 10].ToString(format)}, "
                       + $"{sorted[sorted.Count - 1].ToString(format)})";
            }
            string numbers = $"{height} m: highest third {third:F1}, typical {waves.Average(w => w.Height):F1}, tallest {waves.Max(w => w.Height):F1}, "
                             + $"{waves.Average(w => w.Seconds):F1} s apart ({big.Average(w => w.Seconds):F1} big), "
                             + $"front median (steepest tenth, most) {Spread(w => w.Front, "F0")} deg, climb {Spread(w => w.Climb, "F1")} m/s, "
                             + $"over 3 m {Spread(w => w.Over, "F1")} deg, over 0.1 s {Spread(w => w.Rose, "F1")} m/s";
            Console.WriteLine("B400 " + numbers);
            // So that nobody changes the steepness unseen.
            if (height < 12) continue;
            double front = Median(big.Select(w => w.Over)), climb = Median(big.Select(w => w.Rose));
            double wantFront = height == 12 ? 39 : 41, wantClimb = height == 12 ? 10.8 : 12.2;
            _check($"B400 the big fronts of a {height} m sea are as steep as planned", Math.Abs(front - wantFront) <= 3, $"{front:F1} of {wantFront} deg");
            _check($"B400 a {height} m sea rises as fast as planned", Math.Abs(climb - wantClimb) <= 1.5, $"{climb:F1} of {wantClimb} m/s");
        }
        _check("B400 a disaster's sea is clearly higher than a storm's", thirds[16] >= 1.2 * thirds[12],
               $"{thirds[16]:F1} and {thirds[12]:F1} m");
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        return sorted[sorted.Count / 2];
    }

    private static void Slopes()
    {
        var luck = new Random(11);
        double slope = 0, rise = 0;
        const double e = 1e-5;
        foreach (double depth in new[] { 3.0, 6.5, Deep })
            foreach (double height in new[] { 6.0, 12, 16 })
            {
                var sea = new SeaShape(height, 1);
                for (int i = 0; i < 2000; i++)
                {
                    double x = luck.NextDouble() * 3000 - 1500, z = luck.NextDouble() * 3000 - 1500, t = luck.NextDouble() * 1000;
                    sea.At(x, z, t, depth, null, out var p);
                    double Y(double dx, double dz, double dt)
                    {
                        sea.At(x + dx, z + dz, t + dt, depth, null, out var q);
                        return q.Y;
                    }
                    slope = Math.Max(slope, Math.Abs(p.Gx - (Y(e, 0, 0) - Y(-e, 0, 0)) / (2 * e)));
                    slope = Math.Max(slope, Math.Abs(p.Gz - (Y(0, e, 0) - Y(0, -e, 0)) / (2 * e)));
                    rise = Math.Max(rise, Math.Abs(p.Uy - (Y(0, 0, e) - Y(0, 0, -e)) / (2 * e)));
                }
            }
        _check("B401 the slopes are the water's", slope < 1e-3, $"off by {slope:E1}");
        _check("B401 the rising speed is the water's", rise < 1e-3, $"off by {rise:E1} m/s");
    }

    private static void Growing()
    {
        var luck = new Random(12);
        var places = Enumerable.Range(0, 200).Select(_ => (X: luck.NextDouble() * 1000 - 1500, Z: luck.NextDouble() * 1000 - 1500)).ToList();
        WaveField.Set(0, 1);
        double most = 0, height = 0, t = 0;
        while (height < 16)
        {
            height = Math.Min(16, height + 1.0 / 60);
            t += 1.0 / 60;
            var was = WaveField.Shape;
            WaveField.Set(height, 1);
            foreach (var (x, z) in places) most = Math.Max(most, Math.Abs(WaveField.Shape.HeightAt(x, z, t, Deep) - was.HeightAt(x, z, t, Deep)));
        }
        _check("B402 a growing sea never jumps", most <= 0.05, $"most {most:F3} m in a step");
        WaveField.Set(0, 1);
        _check("B402 the sea goes back to flat", WaveField.Shape.Height == 0 && WaveField.Height(-950, -950, 3) == 0, "");
    }

    private static void Shallow()
    {
        var luck = new Random(13);
        var sea = new SeaShape(16, 1);
        double worst = 0, land = 0;
        for (int i = 0; i < 100000; i++)
        {
            double x = luck.NextDouble() * 3000 - 1500, z = luck.NextDouble() * 3000 - 1500, t = luck.NextDouble() * 1000, depth = 0.1 + luck.NextDouble() * 16;
            worst = Math.Max(worst, -sea.HeightAt(x, z, t, depth) / depth);
            sea.At(x, z, t, 0, null, out var p);
            land = Math.Max(land, Math.Abs(sea.HeightAt(x, z, t, 0.04)) + Math.Abs(p.Y) + Math.Abs(p.Uz) + Math.Abs(p.Gz));
        }
        _check("B403 troughs never under 0.45 of the depth", worst <= 0.45 + 1e-9, $"{worst:F3}");
        _check("B403 nothing on land", land == 0, $"{land}");
        double third = Third(Waves(new SeaShape(12, 1), 6.5));
        _check("B403 a 12 m sea on the 6.5 m shelf stays high", third > 5.5, $"highest third {third:F1} m");
    }

    private static void Speed()
    {
        var luck = new Random(14);
        var sea = new SeaShape(12, 1);
        var low = new SeaShape(1.1, 1);
        double on = 0, under = 0, wrong = 0, lowWhite = 0;
        int crests = 0, troughs = 0, white = 0;
        for (int i = 0; i < 200000; i++)
        {
            double x = luck.NextDouble() * 3000 - 1500, z = luck.NextDouble() * 3000 - 1500, t = luck.NextDouble() * 1000;
            sea.At(x, z, t, Deep, null, out var p);
            double c = 2 * p.Y / 12;
            if (c > 0.6) { crests++; on += p.Uz; }
            if (c < -0.6) { troughs++; under += p.Uz; }
            if (p.White > 0) white++;
            if (p.Gz > 0.05 || c < 0.5) wrong = Math.Max(wrong, p.White);
            low.At(x, z, t, Deep, null, out var q);
            lowWhite = Math.Max(lowWhite, q.White);
        }
        _check("B404 the water runs forward on crests and back in troughs", crests > 100 && troughs > 100 && on > 0 && under < 0,
               $"{on / crests:F1} and {under / troughs:F1} m/s, a crest {sea.CrestSpeed:F1}");
        _check("B404 white only on the top and front of a high crest of a high sea", white > 0 && wrong == 0 && lowWhite == 0,
               $"{white} white points, {wrong}, {lowWhite}");
    }

    private static void Drawn()
    {
        var luck = new Random(15);
        double off = 0;
        foreach (double height in new[] { 2.0, 12, 16 })
        {
            var sea = new SeaShape(height, 1);
            for (int i = 0; i < 3000; i++)
            {
                double x = luck.NextDouble() * 3000 - 1500, z = luck.NextDouble() * 3000 - 1500, t = i % 2 == 0 ? 100000 : luck.NextDouble() * 1000;
                double depth = i % 3 == 0 ? 6.5 : Deep;
                double drawn = sea.Picture(x, z, t, depth, 0, out _, out _, out _);
                sea.At(x, z, t, depth, null, out var p);
                off = Math.Max(off, Math.Max(Math.Abs(drawn - p.Y), Math.Abs(sea.HeightAt(x, z, t, depth) - p.Y)));
            }
        }
        _check("B405 the drawn water is the boats' water", off < 0.001, $"off by {off:E1} m");
    }

    // boat.py's sea (scratch of the plan), which the tipping results come from, at a few places: the sea's height, the depth,
    // the boat's beam (0: the drawn sea), place and time; then height, both slopes and the three speeds. The rising speed is
    // that of boat.py's height over time.
    private static readonly double[][] FromSimulation =
    {
        new[] { 12.0, 16.5, 0.0, 375.29, 1191.64, 465.41, 7.382247, 0.133651, 0.103884, 0.831254, -2.810430, 7.587807 },
        new[] { 12.0, 16.5, 0.0, -1484.2, 963.69, 478.24, 4.262727, -0.175788, -0.241423, 1.196070, 0.650752, 6.214404 },
        new[] { 12.0, 16.5, 0.0, -735.39, -164.77, 302.73, -3.729723, 0.009658, 0.025876, 0.928124, -0.897438, -5.646474 },
        new[] { 12.0, 16.5, 0.0, 160.49, 1486.5, 475.6, 0.538770, -0.051502, -0.541422, 1.558933, 8.593549, -0.363992 },
        new[] { 16.0, 16.5, 0.0, 1035.22, 1334.84, 542.35, 7.546093, 0.164429, 0.461024, 1.798609, -5.946386, 9.160800 },
        new[] { 16.0, 16.5, 0.0, 1152.17, 424.72, 341.82, 6.625117, 0.417573, -0.172451, -0.067814, 1.682997, 5.751780 },
        new[] { 16.0, 16.5, 0.0, -1484.46, 758.93, 486.32, -5.156591, -0.007077, 0.169269, 0.339673, -2.452506, -9.544326 },
        new[] { 12.0, 6.5, 0.0, -1089.71, -243.29, 489.15, 6.449446, -0.102351, 0.057747, -0.410349, -2.334215, 9.743080 },
        new[] { 12.0, 6.5, 0.0, -166.57, 1441.18, 309.31, -2.680494, 0.006476, -0.018235, 1.028407, 0.234086, -7.816535 },
        new[] { 12.0, 16.5, 17.5, -210.01, 58.54, 570.56, 5.520494, -0.039494, -0.140470, 0.847455, 3.457188, 6.589977 },
        new[] { 12.0, 16.5, 3.1, -62.41, 284.05, 395.57, 5.917816, 0.208691, 0.291547, 1.471693, -4.867393, 6.386639 },
    };

    private static void Simulated()
    {
        double off = 0;
        foreach (var row in FromSimulation)
        {
            var sea = new SeaShape(row[0], 1);
            double[] less = null;
            if (row[2] > 0) less = SeaShape.K.Select(k => Math.Exp(-k * 0.25 * row[2])).ToArray();
            sea.At(row[3], row[4], row[5], row[1], less, out var p);
            double[] got = { p.Y, p.Gx, p.Gz, p.Ux, p.Uy, p.Uz };
            for (int i = 0; i < got.Length; i++) off = Math.Max(off, Math.Abs(got[i] - row[6 + i]));
        }
        _check("B425 the sea is the simulated one", FromSimulation.Length > 0 && off < 1e-3, $"{FromSimulation.Length} places, off by {off:E1}");
    }

    private static void Cost()
    {
        var luck = new Random(16);
        var sea = new SeaShape(12, 1);
        var at = Enumerable.Range(0, 100000).Select(_ => (X: luck.NextDouble() * 3000 - 1500, Z: luck.NextDouble() * 3000 - 1500)).ToArray();
        double sum = 0;
        var clock = new Stopwatch();
        for (int run = 0; run < 2; run++)
        {
            clock.Restart();
            foreach (var (x, z) in at)
            {
                sea.At(x, z, 123.4, Deep, null, out var p);
                sum += p.Y;
            }
        }
        double micro = clock.Elapsed.TotalMilliseconds * 1000 / at.Length;
        if (Environment.GetEnvironmentVariable("TIMING") != null) _check("B401 a point takes under 1.5 µs", micro < 1.5 && !double.IsNaN(sum), $"{micro:F2} µs");
        else
        {
            _check("B401 a point is a number", !double.IsNaN(sum), $"{sum}");
            Console.WriteLine($"B401 a point under 1.5 µs: not checked (TIMING=1), {micro:F2} µs");
        }
    }
}
