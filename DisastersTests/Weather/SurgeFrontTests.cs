using System;
using System.Collections.Generic;
using System.Diagnostics;
using Disasters.Weather;
using V3 = Disasters.Weather.V3;

namespace DisastersTests.Weather;

/// <summary>The strip along a surge's front: B932 to B936.</summary>
internal static class SurgeFrontTests
{
    private static Action<string, bool, string> _check;
    private const double Top = 50, Low = -1.5, Now = 500;
    private static readonly (string Name, V3 Eye)[] Eyes =
        { ("beach", new V3(60, 21, -425)), ("plane", new V3(120, 130, -255)), ("street", new V3(-283.6, 45, -212.5)) };

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        SeaDepth.Load();
        if (SeaDepth.Error != null)
        {
            _check("B932 the bed map is there to run over", false, SeaDepth.Error);
            return;
        }
        ShoreMap.Build(Sea.Flat);
        // From the east two fronts meet off the south beach, and the crest has more kinks where they do.
        Sides(Surge.Sides, "", 1500, 350);
        Sides(new double[] { 150, 195, 240 }, ", at the sides of 0.3.0", 5000, 1500);
        Finite();
        Moving();
        Calm();
    }

    /// <summary>The checks that measure time, for a process that has the machine to itself.</summary>
    internal static void Timed(Action<string, bool, string> check)
    {
        _check = check;
        SeaDepth.Load();
        if (SeaDepth.Error != null) return;
        ShoreMap.Build(Sea.Flat);
        Cost();
        Calm();
    }

    private static Surge Order(double side)
    {
        WaveField.Set(0, 1);
        Sea.SetLevel(Low);
        Sea.SurgeBuild(Sea.SurgeOrder(), side, Top);
        return Sea.Built;
    }

    private static void Calm()
    {
        Sea.SurgeDrop();
        Sea.SetLevel(Sea.Flat);
        ShoreMap.Build(Sea.Flat);
        WaveField.Set(0, 1);
    }

    private static WaveLook Look(V3 eye) => new()
    {
        Dt = 0.03, Focal = 935, Level = Sea.Level, Surge = Sea.Surging,
        // The eye's height is over the level.
        Eye = new V3(eye.X, eye.Y - Sea.Level, eye.Z), People = new[] { eye }, PeopleCount = 1, Dark = 1, Foam = 1, Bare = false, Fog = new WaveFog { R = 0.4, G = 0.55, B = 0.65 },
    };

    private static WaveStrip Fill(WaveStrip strip, V3 eye)
    {
        WaveFront.Fill(strip, WaveField.Shape, Math.Round(eye.X / 10) * 10, Math.Round(eye.Z / 10) * 10, Now, Look(eye));
        return strip;
    }

    private static double Height(WaveStrip s, int column) => s.Positions[(column * WaveFront.Stride + WaveFront.Apron + WaveFront.Crest) * 3 + 1];

    // The chains of a strip, first and last column of each.
    private static List<(int From, int To)> Chains(WaveStrip s)
    {
        var chains = new List<(int, int)>();
        for (int i = 0, from = 0; i < s.Count; i++)
            if (s.Line.Break[i] || i == s.Count - 1)
            {
                chains.Add((from, i));
                from = i + 1;
            }
        return chains;
    }

    private static readonly Dictionary<string, int> Counts = new();
    private static void Count(string k) => Counts[k] = Counts.GetValueOrDefault(k) + 1;

    // One in so many columns may have a tooth, and one in so many differ between the two eyes.
    private static void Sides(double[] sides, string which, int teethShare, int popShare)
    {
        int teethChecked = 0, teeth = 0, sheets = 0, over = 0, bare = 0, popChecked = 0, pops = 0;
        int bareNear = 0, overNear = 0, inBand = 0, farChecked = 0, farPops = 0;
        double worstTooth = double.MinValue, worstOver = 0, worstPopNear = 0, worstPopFar = 0;
        string tooth = "", gap = "", jump = "";
        var strip = new WaveStrip();
        var other = new WaveStrip();
        var sheet = new WaveSheet();
        foreach (double side in sides)
        {
            var surge = Order(side);
            for (double s = Surge.Lead + 5; s < surge.Covered + 10; s += 2.7)
                foreach (var (name, eye) in Eyes)
                {
                    Sea.SurgeTime(s, 1, Now);
                    Fill(strip, eye);
                    foreach (var (from, to) in Chains(strip))
                        for (int i = from + 3; i <= to - 3; i++)
                        {
                            double off = Math.Abs(Height(strip, i) - (Height(strip, i - 1) + Height(strip, i + 1)) / 2)
                                         - (0.5 + 0.05 * strip.Line.Step[i]);
                            teethChecked++;
                            if (off > 0) teeth++;
                            if (off > worstTooth)
                            {
                                worstTooth = off;
                                tooth = $"side {side} s {s:F0} {name} at {strip.Line.X[i]:F0},{strip.Line.Z[i]:F0}";
                            }
                        }

                    // Two eyes 10 m apart.
                    Fill(other, new V3(eye.X + 8, eye.Y, eye.Z + 6));
                    for (int a = 0; a < strip.Count; a++)
                    {
                        double x = strip.Line.X[a], z = strip.Line.Z[a], best = 100, there = 0;
                        foreach (var (from, to) in Chains(other))
                            for (int b = from; b < to; b++)
                            {
                                double bx = other.Line.X[b], bz = other.Line.Z[b], dx = other.Line.X[b + 1] - bx, dz = other.Line.Z[b + 1] - bz;
                                double length = dx * dx + dz * dz, part = length > 0 ? Math.Clamp(((x - bx) * dx + (z - bz) * dz) / length, 0, 1) : 0;
                                double away = Math.Sqrt(Math.Pow(x - bx - part * dx, 2) + Math.Pow(z - bz - part * dz, 2));
                                if (away >= best) continue;
                                best = away;
                                there = Height(other, b) + (Height(other, b + 1) - Height(other, b)) * part;
                            }
                        if (best > 10) continue;
                        double far = Math.Sqrt((x - eye.X) * (x - eye.X) + (z - eye.Z) * (z - eye.Z)), differs = Math.Abs(Height(strip, a) - there);
                        // The fog ends there.
                        if (far > 1800) continue;
                        popChecked++;
                        if (far > 1000) farChecked++;
                        if (far < 300) worstPopNear = Math.Max(worstPopNear, differs);
                        else worstPopFar = Math.Max(worstPopFar, differs);
                        // From 120 m the strip goes from the formula to the clean outline as the eye moves, evenly and not as a pop: 2 m to
                        // 300 m. Far off the front's loose ends on hills may differ in a few columns, counted apart.
                        if (differs > (far < 120 ? 0.5 : far < 300 ? 2 : 3))
                        {
                            if (far > 1000) farPops++;
                            else pops++;
                            jump = $"side {side} s {s:F0} {name}, {far:F0} m off: {differs:F1} m";
                        }
                    }

                    // The sheet against the strip.
                    var seen = Look(eye);
                    seen.Strip = strip;
                    WaveGrid.Fill(sheet, WaveField.Shape, Math.Round(eye.X / 10) * 10, Math.Round(eye.Z / 10) * 10, Now, seen);
                    // Only the strip's solid rows count as cover: the rest of its back fades.
                    var plan = new Plan(strip, Math.Round(eye.X / 10) * 10, Math.Round(eye.Z / 10) * 10, WaveFront.Apron + WaveFront.Solid);
                    double at = Sea.Surging.At(Now);
                    var t = WaveGrid.Triangles;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        bool a = sheet.Hidden[t[i]], b = sheet.Hidden[t[i + 1]], c = sheet.Hidden[t[i + 2]], hidden = a || b || c;
                        double x0 = sheet.Wx[t[i]], z0 = sheet.Wz[t[i]];
                        // Out of reach of any strip.
                        if (Math.Abs(x0 - eye.X) > 1700 || Math.Abs(z0 - eye.Z) > 1700) continue;
                        foreach (var (u, v, w) in Samples)
                        {
                            double x = x0 * u + sheet.Wx[t[i + 1]] * v + sheet.Wx[t[i + 2]] * w,
                                   z = z0 * u + sheet.Wz[t[i + 1]] * v + sheet.Wz[t[i + 2]] * w;
                            bool covered = plan.At(x, z, out double under);
                            if (hidden)
                            {
                                sheets++;
                                if (!covered)
                                {
                                    bare++;
                                    if (Math.Pow(x - eye.X, 2) + Math.Pow(z - eye.Z, 2) < 300 * 300) bareNear++;
                                    double near = 1e9;
                                    for (int n = 0; n < strip.Count; n++) near = Math.Min(near, Math.Sqrt(Math.Pow(strip.Line.X[n] - x, 2) + Math.Pow(strip.Line.Z[n] - z, 2)));
                                    surge.Sized(x, z, Sea.Level, out double g0, out _, out double w0, out _, out _);
                                    surge.Read(x, z, at, Sea.Level, out _, out double q0, out double wd, out _, out _);
                                    double far0 = Math.Sqrt(Math.Pow(x - eye.X, 2) + Math.Pow(z - eye.Z, 2));
                                    Count($"ground {(g0 < 6 ? "sea" : "land")}"); Count($"eyefar {(int)(far0 / 500) * 500}"); Count($"nearestToe/behind {(near < q0 * wd * 0.7 ? "much closer" : near < q0 * wd + 30 ? "as expected" : near < q0 * wd + 200 ? "farther" : "no toe near")}");
                                    gap = $"side {side} s {s:F0} {name}: at {x:F0},{z:F0}";
                                }
                                continue;
                            }
                            if (!covered) continue;
                            surge.Read(x, z, at, Sea.Level, out _, out double q, out _, out _, out _);
                            if (!(q > 0 && q < 60)) continue;
                            inBand++;
                            double y = Sea.Level + sheet.Positions[t[i] * 3 + 1] * u + sheet.Positions[t[i + 1] * 3 + 1] * v
                                       + sheet.Positions[t[i + 2] * 3 + 1] * w;
                            if (y - under > 0.3)
                            {
                                over++;
                                if (Math.Pow(x - eye.X, 2) + Math.Pow(z - eye.Z, 2) < 300 * 300) overNear++;
                                worstOver = Math.Max(worstOver, y - under);
                            }
                        }
                    }
                }
        }
        foreach (var kv in Counts) Console.WriteLine($"DIAG {kv.Key}: {kv.Value}");
        _check("B932 no teeth in the crest line" + which, teethChecked > 1000 && teeth <= teethChecked / teethShare && worstTooth <= 1,
               $"{teeth} of {teethChecked} columns over the limit, worst {worstTooth:F2} m over it ({tooth})");
        // As shares: none at all was luck of the moments sampled. Within 300 m nearly none. Beyond, the front's loose ends on hills meet sheet cells of 10 to 80 m: under 0.1 % of the hidden samples.
        _check("B933 no sheet cell stands over the strip by 0.3 m, and what is hidden is under it" + which,
               bareNear <= sheets / 50000 && overNear <= inBand / 5000 && bare - bareNear < 0.001 * sheets && over - overNear < 0.001 * sheets && sheets > 1000,
               $"{bare} of {sheets} hidden samples not under the strip, {bareNear} within 300 m ({gap}); {over} of {inBand} samples over it, " +
               $"{overNear} within 300 m, by {worstOver:F1} m at most");
        _check("B934 the strip from two eyes 10 m apart has its crest at the same height" + which, popChecked > 1000 && pops <= popChecked / popShare && farPops <= 0.005 * farChecked,
               $"{pops} of {popChecked} columns differ and {farPops} of {farChecked} beyond 1000 m; most {worstPopNear:F2} m within 300 m, {worstPopFar:F2} m beyond ({jump})");
    }

    private static readonly (double, double, double)[] Samples =
        { (1, 0, 0), (0, 1, 0), (0, 0, 1), (0.5, 0.5, 0), (0, 0.5, 0.5), (0.5, 0, 0.5), (1.0 / 3, 1.0 / 3, 1.0 / 3) };

    // The strip's triangles seen from above, by 20 m squares.
    private sealed class Plan
    {
        private const double Square = 20;
        private readonly Dictionary<(int, int), List<int>> _squares = new();
        private readonly List<(double X, double Y, double Z)[]> _triangles = new();

        internal Plan(WaveStrip s, double cx, double cz, int rows)
        {
            (double, double, double) Point(int c, int j)
            {
                int k = (c * WaveFront.Stride + j) * 3;
                return (s.Positions[k] + cx, s.Positions[k + 1], s.Positions[k + 2] + cz);
            }
            for (int c = 0; c + 1 < s.Count; c++)
            {
                if (s.Line.Break[c]) continue;
                for (int j = 0; j < rows; j++)
                {
                    Add(new[] { Point(c, j), Point(c + 1, j), Point(c + 1, j + 1) });
                    Add(new[] { Point(c, j), Point(c + 1, j + 1), Point(c, j + 1) });
                }
            }
        }

        private void Add((double X, double Y, double Z)[] t)
        {
            int n = _triangles.Count;
            _triangles.Add(t);
            for (int i = (int)Math.Floor(Math.Min(t[0].X, Math.Min(t[1].X, t[2].X)) / Square);
                 i <= (int)Math.Floor(Math.Max(t[0].X, Math.Max(t[1].X, t[2].X)) / Square); i++)
                for (int j = (int)Math.Floor(Math.Min(t[0].Z, Math.Min(t[1].Z, t[2].Z)) / Square);
                     j <= (int)Math.Floor(Math.Max(t[0].Z, Math.Max(t[1].Z, t[2].Z)) / Square); j++)
                {
                    if (!_squares.TryGetValue((i, j), out var list)) _squares[(i, j)] = list = new List<int>();
                    list.Add(n);
                }
        }

        // Whether a place is under it, and the highest it is there.
        internal bool At(double x, double z, out double y)
        {
            y = double.MinValue;
            if (!_squares.TryGetValue(((int)Math.Floor(x / Square), (int)Math.Floor(z / Square)), out var list)) return false;
            bool found = false;
            foreach (int n in list)
            {
                var t = _triangles[n];
                double d = (t[1].Z - t[2].Z) * (t[0].X - t[2].X) + (t[2].X - t[1].X) * (t[0].Z - t[2].Z);
                if (Math.Abs(d) < 1e-9) continue;
                double a = ((t[1].Z - t[2].Z) * (x - t[2].X) + (t[2].X - t[1].X) * (z - t[2].Z)) / d,
                       b = ((t[2].Z - t[0].Z) * (x - t[2].X) + (t[0].X - t[2].X) * (z - t[2].Z)) / d, c = 1 - a - b;
                if (a < -1e-6 || b < -1e-6 || c < -1e-6) continue;
                found = true;
                y = Math.Max(y, a * t[0].Y + b * t[1].Y + c * t[2].Y);
            }
            return found;
        }
    }

    // What moves on the front: evenly in time, foam that starts again out of sight, never without a whole sheet.
    private static void Moving()
    {
        const double dt = 0.02;
        double fold = 0, heave = 0, least = 1, thrown = 0;
        int seams = 0, jumps = 0, looked = 0, big = 0;
        for (double u = -900; u < 900; u += 7.3)
            for (double t = 20; t < 200; t += 0.37)
            {
                looked++;
                double now = WaveLife.Fold(u, t, 0);
                fold = Math.Max(fold, Math.Abs(WaveLife.Fold(u, t + dt, 0) - now) / dt);
                heave = Math.Max(heave, Math.Abs(WaveLife.Heave(u, t + dt, 3) - WaveLife.Heave(u, t, 3)) / dt);
                thrown += now;
                if (now > 0.9) big++;
                foreach (double step in new[] { 2.0, 4, 6, 8, 12, 25, 40 })
                    foreach (double part in new[] { 1, 1.3, 1.7 })
                    {
                        double late = part * WaveLife.Late(u, step), beside = part * WaveLife.Late(u + step, step), whole = 0;
                        for (int which = 0; which < 2; which++)
                        {
                            var one = WaveLife.Turn(t, 2.6, which, late, 1);
                            var next = WaveLife.Turn(t, 2.6, which, beside, 1);
                            var later = WaveLife.Turn(t + dt, 2.6, which, late, 1);
                            bool seen = one.Shows > 0 && one.Gone < 1;
                            if (one.Turn != next.Turn && (seen || next.Shows > 0 && next.Gone < 1)) seams++;
                            if (one.Turn != later.Turn && (seen || later.Shows > 0 && later.Gone < 1)) jumps++;
                            whole = Math.Max(whole, one.Shows * (1 - one.Gone));
                        }
                        least = Math.Min(least, whole);
                    }
            }
        _check("B939 the front's foam starts again only where none of it shows, and one sheet is always near whole", seams == 0 && jumps == 0 && least > 0.7,
               $"{looked} places and times, {seams} seams, {jumps} jumps, {least:F2} of a sheet at least");
        _check("B939 the lip and the crest move without a jump", fold < 1.5 && heave < 0.15,
               $"the lip by {fold:F2} of itself a second at most, the crest by {heave:F3} of the height; the lip is out {thrown / looked:F2} on average, {big / (double)looked:F2} of it whole");
    }

    private static void Finite()
    {
        var surge = Order(195);
        var strip = new WaveStrip();
        var sheet = new WaveSheet();
        int bad = 0, looked = 0, columns = 0;
        foreach (double s in new[] { 0, Surge.Lead + 1, surge.Shore, surge.Covered, surge.Covered + 60 })
            foreach (double left in new[] { 1, 0.5, 0.01 })
                foreach (var (_, eye) in Eyes)
                {
                    var look = Look(eye);
                    look.Surge = new SurgeNow(surge, s, Now, 1, left, 1, false);
                    double cx = Math.Round(eye.X / 10) * 10, cz = Math.Round(eye.Z / 10) * 10;
                    WaveFront.Fill(strip, WaveField.Shape, cx, cz, Now, look);
                    WaveGrid.Fill(sheet, WaveField.Shape, cx, cz, Now, look);
                    columns += strip.Count;
                    for (int i = 0; i < strip.Count * WaveFront.Stride * 3; i++, looked++)
                        if (!float.IsFinite(strip.Positions[i])) bad++;
                    for (int q = 0; q < WaveStrip.Layers; q++)
                        for (int i = 0; i < strip.Count * WaveStrip.LayerRows[q] * 2; i++, looked++)
                            if (!float.IsFinite(strip.Uv[q][i])) bad++;
                    foreach (float v in sheet.Positions)
                    {
                        looked++;
                        if (!float.IsFinite(v)) bad++;
                    }
                }
        _check("B935 no NaN with a flat sea, before the front, as it passes, after it and as its water goes", bad == 0 && columns > 1000,
               $"{bad} of {looked} values; {columns} columns");
    }

    private static void Cost()
    {
        var surge = Order(195);
        WaveField.Set(12, 1);
        var strip = new WaveStrip();
        var line = new FrontLine();
        foreach (var (name, eye) in Eyes)
        {
            double s = surge.Arrival(eye.X, eye.Z) - 5;
            Sea.SurgeTime(s, 1, Now);
            Fill(strip, eye);
            var clock = new Stopwatch();
            double fill = double.MaxValue, mean = 0, worst = 0;
            for (int n = 0; n < 50; n++)
            {
                clock.Restart();
                Fill(strip, eye);
                double one = clock.Elapsed.TotalMilliseconds;
                fill = Math.Min(fill, one);
                worst = Math.Max(worst, one);
                mean += one / 50;
            }
            clock.Restart();
            for (int n = 0; n < 50; n++) SurgeLine.Trace(surge, s, eye, line);
            double trace = clock.Elapsed.TotalMilliseconds / 50;
            string took = $"{name}: a strip fill {fill:F2} ms at the fastest, {mean:F2} ms mean, {worst:F2} ms at worst ({strip.Count} columns), the trace of it {trace:F2} ms";
            Console.WriteLine($"B936 {took}");
            // The fastest of 50, as the mean measures the other programs too. It runs on a worker, so it costs no frame time directly.
            double most = name == "street" ? 4 : 3;
            _check($"B936 a strip fill under {most} ms and a trace under 1 ms, {name}", fill < most && trace < 1, took);
        }
    }
}
