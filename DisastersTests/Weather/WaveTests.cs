using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Disasters.Weather;

namespace DisastersTests.Weather;

/// <summary>The waves without the game: the depth map, the strength, the mesh and what
/// happens to a boat beyond the game's buoyancy.</summary>
internal static class WaveTests
{
    private const double G = 19.62, Dt = 0.02;
    private static Action<string, bool, string> _check;
    private static readonly WaveFog Clear = new WaveFog { Mode = WaveFog.Linear, End = 1000 };
    // A field of view of 60 degrees at 1080 lines.
    private const double Focal = 935;

    // One fill with the eye over the middle.
    private static void Fill(WaveSheet sheet, double height, double cx, double cz, double eyeOver, double t, WaveFog fog,
                             double dry = 0, double foam = 1) => WaveGrid.Fill(sheet, new SeaShape(height, 1), cx, cz, t,
        new WaveLook { H = height, Night = 0, Dt = Dt, Foam = foam, Ripples = 1, Dark = 1, Focal = Focal, Eye = new V3(cx, eyeOver, cz), Dry = dry, Fog = fog });

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        SeaDepth.Load();
        _check("B362 the depth map loads", SeaDepth.Error == null, SeaDepth.Error ?? "");
        Fade();
        Depth();
        Strength();
        Grid();
        Fill();
        Moved();
        Camera();
        Lift();
        Righted();
        Fog();
        Reflected();
        Heavy();
        Felt();
        Rise();
        Turning();
        Floating();
        Whitewater();
        HeavyRighted();
        Shading();
        Tops();
        Chop();
        Ripples();
        Repeats();
        Layers();
        Hits();
        MoreWhite();
        StormFog();
    }

    private static void StormFog()
    {
        bool never = true, calm = true, inside = true;
        foreach (double game in new[] { 90.0, 150, 420, 2000 })
            foreach (double height in new[] { 0.0, 2, 4, 6, 8, 10, 12, 16 })
                foreach (double want in new[] { 0.0, 100, 400, 1000 })
                    foreach (double far in new[] { 150.0, 450, 550, 3000 })
                    {
                        double end = WaveGrid.FogEnd(game, height, want, far);
                        never &= end >= game;
                        if (height <= 4 || want == 0) calm &= end == game;
                        inside &= end <= Math.Max(game, far - 50) + 1e-9;
                    }
        double twelve = WaveGrid.FogEnd(150, 12, 400, 550);
        _check("B432 the storm's fog is never nearer than the game's, unchanged in low waves, and inside the far plane",
               never && calm && inside && Math.Abs(twelve - 400) < 1e-9, $"at 12 m, far plane 550: {twelve:F0} m; never nearer {never}, calm {calm}, inside {inside}");
    }

    // Over 1, wavefoam whitens lower crests too; at 1 and under nothing moves.
    private static void MoreWhite()
    {
        var mids = new HashSet<int>(WaveGrid.Means.Select(m => m.Mid));
        var sheet = new WaveSheet();
        var counts = new List<int>();
        var hashes = new List<string>();
        foreach (double foam in new[] { 1.0, 1.4, 2 })
        {
            int count = 0;
            for (int m = 0; m < 8; m++)
            {
                Fill(sheet, 12, -940, -960, 8, 37.2 + 41.3 * m, new WaveFog(), 0, foam);
                for (int k = 0; k < WaveGrid.NearPoints; k++)
                {
                    double x = sheet.Positions[k * 3], z = sheet.Positions[k * 3 + 2];
                    if (!mids.Contains(k) && x * x + z * z <= 200 * 200 && sheet.White[k] > 0) count++;
                }
                if (foam == 1)
                    hashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(sheet.Colours.Concat(sheet.White).ToArray())).Substring(0, 12));
            }
            counts.Add(count);
        }
        Console.WriteLine("B435 sheets at wavefoam 1: " + string.Join(" ", hashes));
        _check("B435 wavefoam over 1 whitens lower crests, 1 and under leave them as they were",
               WaveGrid.Crest(0) == 0.85 && WaveGrid.Crest(1) == 0.85 && WaveGrid.Crest(2) == 0.45 && counts[1] > counts[0] && counts[2] > counts[1],
               $"white points within 200 m at 1, 1.4, 2: {string.Join(", ", counts)}; white tops from {WaveGrid.Crest(1.4):F2} at 1.4");
    }

    // The white tops and the dark fronts within 200 m, against the preview's own numbers (look.c, at the same eight moments).
    private static void Tops()
    {
        var mids = new HashSet<int>(WaveGrid.Means.Select(m => m.Mid));
        var sheet = new WaveSheet();
        foreach (var (height, fronts) in new[] { (1.0, double.NaN), (2.5, 0.347), (4.5, 0.499), (8, 0.631), (14, 0.654) })
        {
            double white = 0, all = 0, dark = 0, front = 0;
            for (int m = 0; m < 8; m++)
            {
                Fill(sheet, height, -940, -960, 8, 37.2 + 41.3 * m, new WaveFog(), 1);
                var p = sheet.Positions;
                var n = sheet.Normals;
                for (int k = 0; k < WaveGrid.NearPoints; k++)
                {
                    double x = p[k * 3], z = p[k * 3 + 2];
                    if (mids.Contains(k) || x * x + z * z > 200 * 200 || SeaDepth.At(x - 940, z - 960) < 16.4) continue;
                    // A point stands for its cell's area.
                    double area = WaveGrid.CellOf(k) * WaveGrid.CellOf(k);
                    white += area * sheet.White[k] / 255.0;
                    all += area;
                    // A front: the drawn slope falls clearly the way the waves run.
                    if ((n[k * 3] * 0.34 + n[k * 3 + 2] * 0.94) / n[k * 3 + 1] <= 0.1) continue;
                    dark += area * sheet.Colours[k * 4 + 3] / 255.0;
                    front += area;
                }
            }
            double cover = 100 * white / all, alpha = dark / front;
            string numbers = $"{height} m: fresh white {cover:F2} % of the water, the fronts' opacity {alpha:F3}";
            Console.WriteLine("B415 " + numbers);
            if (height < 1.2) _check("B415 no white tops on a 1 m sea", cover == 0, numbers);
            else
            {
                _check($"B415 white tops on a {height} m sea cover 0.5 to 5 %", cover >= 0.5 && cover <= 5, numbers);
                _check($"B415 the fronts of a {height} m sea are as dark as in the preview", Math.Abs(alpha - fronts) <= 0.08, numbers);
            }
        }
    }

    // Water that hits is never drawn without its white, at any setting.
    private static void Hits()
    {
        var mids = new HashSet<int>(WaveGrid.Means.Select(m => m.Mid));
        var turned = new double[SeaShape.Count];
        foreach (double foam in new[] { 0.0, 1, 2 })
        {
            var sheet = new WaveSheet();
            double white = 1, shade = 1, lines = 1;
            int hits = 0;
            foreach (double height in new[] { 4.5, 12, 16 })
                for (int m = 0; m < 6; m++)
                {
                    double t = 37.2 + 41.3 * m;
                    var sea = new SeaShape(height, 1);
                    WaveGrid.Fill(sheet, sea, -940, -960, t, new WaveLook { H = height, Dt = Dt, Foam = foam, Dark = 1, Focal = Focal, Eye = new V3(-940, 8, -960) });
                    SeaShape.Turns(t, turned);
                    for (int k = 0; k < WaveGrid.NearPoints; k++)
                    {
                        double x = sheet.Positions[k * 3], z = sheet.Positions[k * 3 + 2];
                        if (mids.Contains(k) || x * x + z * z > 120 * 120) continue;
                        double wx = x - 940, wz = z - 960;
                        double y = sea.Picture(wx, wz, turned, SeaDepth.At(wx, wz), WaveGrid.StepOf(k), out _, out double gz, out _);
                        // The sheet's place is a float: leave the very edge of the rule to it.
                        if (SeaShape.White(y, gz, height) <= 0.501) continue;
                        hits++;
                        white = Math.Min(white, sheet.White[k] / 255.0);
                        shade = Math.Min(shade, sheet.Colours[k * 4 + 3] / 255.0);
                        lines = Math.Min(lines, sheet.LaceAlpha[k] / 255.0);
                    }
                }
            string numbers = $"wavefoam {foam}: {hits} points, least drawn white {white:F2}, least opacity of the layer {shade:F2}, of the foam lines {lines:F2}";
            Console.WriteLine("B416 " + numbers);
            _check($"B416 white water is drawn white at wavefoam {foam}", hits > 100 && white >= 0.3, numbers);
        }
    }

    // The hulls of the plan's table: length, beam, how heavy it feels.
    private static readonly (string Name, double Length, double Beam, double Heavy)[] Hulls =
    {
        ("jet ski", 4.2, 2.0, 0), ("motorboat", 8.5, 3.1, 0), ("speedboat", 15.3, 4.8, 0), ("small fishing boat", 15.1, 7.1, 0.26),
        ("yacht", 17.4, 6.8, 0.31), ("transport", 23.4, 8.9, 0.59), ("fishing boat", 25.9, 8.8, 0.63), ("tug", 28.0, 12.2, 0.83),
        ("super yacht", 37.9, 17.5, 1),
    };

    private static void Heavy()
    {
        var got = Hulls.Select(h => BoatRules.Heavy(h.Length, h.Beam, 1)).ToList();
        bool light = got.Take(3).All(k => k == 0), table = true, rising = true;
        for (int i = 3; i < Hulls.Length; i++)
        {
            table &= Math.Abs(got[i] - Hulls[i].Heavy) <= 0.01;
            rising &= got[i] > got[i - 1];
        }
        string numbers = string.Join(", ", Hulls.Zip(got, (h, k) => $"{h.Name} {k:F2}"));
        _check("B372 the first three boats feel light", light, numbers);
        _check("B372 the others as the table, heavier with size", table && rising, numbers);
        _check("B372 none heavy at waveweight 0, none over 1 at 2",
               Hulls.All(h => BoatRules.Heavy(h.Length, h.Beam, 0) == 0 && BoatRules.Heavy(h.Length, h.Beam, 2) <= 1), "");
    }

    private static void Felt()
    {
        var k = SeaShape.K;
        bool falls = true, shorter = true, none = true;
        for (int i = 0; i < SeaShape.Count; i++)
        {
            falls &= BoatRules.Less(k[i], 17.5, 1) < BoatRules.Less(k[i], 3.1, 1) && BoatRules.Less(k[i], 3.1, 1) < 1;
            if (i > 0) shorter &= BoatRules.Less(k[i], 7, 1) < BoatRules.Less(k[i - 1], 7, 1);
            none &= BoatRules.Less(k[i], 17.5, 0) == 1;
        }
        _check("B406 a wider and deeper hull and a shorter wave feel less", falls && shorter,
               $"the shortest wave: {BoatRules.Less(k[SeaShape.Count - 1], 3.1, 1):F2} for a 3.1 m beam, {BoatRules.Less(k[SeaShape.Count - 1], 17.5, 1):F2} for 17.5");
        _check("B406 all of every wave at waveweight 0", none, "");
    }

    private static void Rise()
    {
        double rest = BoatRules.MostRise(3, 0, 0, 0, 0, 0, 0), up = BoatRules.MostRise(3, 0, 10, 0, 0, 0, 0.3),
               steep = BoatRules.MostRise(3, 0, 30, 0, -10, 0, 1), falling = BoatRules.MostRise(-4, 0, 0, 0, 0, 0, 0);
        _check("B407 the most a boat may rise",
               Math.Abs(rest - 4.5) < 1e-9 && Math.Abs(up - 7.5) < 1e-9 && Math.Abs(steep - 10.5) < 1e-9 && Math.Abs(falling - 1.5) < 1e-9,
               $"{rest:F1}, {up:F1}, {steep:F1}, {falling:F1} m/s");
    }

    private static void Turning()
    {
        double worst = 0;
        foreach (var axis in new[] { new V3(1, 0, 0), new V3(0, 0, -1), new V3(0.6, 0, 0.8) })
        {
            const double rate = 0.7;
            // The normal's path when it turns about a flat axis: straight up at time 0.
            V3 At(double t) => new V3(0, 1, 0) * Math.Cos(rate * t) + BoatRules.Cross(axis, new V3(0, 1, 0)) * Math.Sin(rate * t);
            for (double t = 0; t < 1; t += 0.1)
            {
                var got = BoatRules.SurfaceTurn(At(t), At(t + Dt), Dt);
                worst = Math.Max(worst, (got - axis * rate).Length / rate);
            }
        }
        _check("B408 the surface's turning", worst < 0.01, $"off by {worst:P2}");
    }

    // A flat box, side-on to the waves, as the corner lift carries it: heave, drift along +z and roll, in a 12 m sea.
    // Without the white water it heels with the slope; the white may throw it further for a moment, never over.
    private static void Floating()
    {
        foreach (double x in new[] { -950.0, -700, -400 })
        {
            Box(x, false);
            Box(x, true);
        }
    }

    private static void Box(double x, bool white)
    {
        const double beam = 3, draft = 0.5, drag = 3;
        const int points = 8;
        var sea = new SeaShape(12, 1);
        var less = new double[SeaShape.Count];
        for (int i = 0; i < SeaShape.Count; i++) less[i] = BoatRules.Less(SeaShape.K[i], beam, 1);
        double z = -950, y = 0, roll = 0, vz = 0, vy = 0, spin = 0, moved = 0, water = 0, size = 0, level = 0;
        var past = new List<double>();
        var mean = new V3(0, 0, 0);
        for (int step = 0; step < 300 / Dt; step++)
        {
            double t = step * Dt, az = drag * Math.Min(mean.Z, sea.CrestSpeed), ay = -G + drag * mean.Y, turn = 0;
            var sum = new V3(0, 0, 0);
            for (int i = 0; i < points; i++)
            {
                double s = beam * ((i + 0.5) / points - 0.5), pz = z + s * Math.Cos(roll), py = y + s * Math.Sin(roll);
                sea.At(x, pz, t, 16.5, less, out var w);
                if (!white) w.White = 0;
                double depth = w.Y - py;
                var flow = BoatRules.Flow(w, depth, sea.Height, sea.CrestSpeed, vz);
                sum += flow;
                var normal = BoatRules.Normal(w.Gx, w.Gz);
                double wz = vz - spin * s * Math.Sin(roll), wy = vy + spin * s * Math.Cos(roll);
                var rel = new V3(0, flow.Y - wy, flow.Z - wz);
                double into = BoatRules.Dot(rel, normal);
                double lift = BoatRules.Lift(depth, draft, -into, 0, G) * 4 / points;
                var force = normal * lift + (rel - normal * into) * (0.6 * BoatRules.Clamp(1 + depth / draft, 0, 1) / points);
                az += force.Z;
                ay += force.Y;
                turn += s * Math.Cos(roll) * force.Y - s * Math.Sin(roll) * force.Z;
            }
            mean = sum * (1.0 / points);
            sea.At(x, z, t, 16.5, less, out var centre);
            if (!white) centre.White = 0;
            var at = BoatRules.Flow(centre, centre.Y - y, sea.Height, sea.CrestSpeed, vz);
            vz = (vz + az * Dt) * (1 - drag * Dt);
            vy = (vy + ay * Dt) * (1 - drag * Dt);
            vy = Math.Min(vy, BoatRules.MostRise(at.Y, 0, vz, at.X, at.Z, centre.Gx, centre.Gz));
            spin = (spin + turn / (beam * beam / 12) * Dt) * (1 - BoatRules.LiftSpin * Dt);
            z += vz * Dt;
            y += vy * Dt;
            roll += spin * Dt;
            if (t < 20) continue;
            moved += vz;
            water += mean.Z;
            size += Math.Abs(mean.Z);
            past.Add(Math.Abs(roll - Math.Atan(centre.Gz)) * 180 / Math.PI);
            level = Math.Max(level, Math.Abs(roll) * 180 / Math.PI);
        }
        int n = past.Count;
        past.Sort();
        double most = past[n - 1], nearly = past[(int)(n * 0.99)];
        string numbers = $"x {x}, {(white ? "white" : "no white")}: {moved / n:F2} m/s, the water {water / n:F2} (usually {size / n:F2}), "
                         + $"off the slope 99 % {nearly:F1}, most {most:F1} degrees, most {level:F1} off the level";
        Console.WriteLine("B409 " + numbers);
        _check("B409 a flat box drifts with the water", Math.Abs(moved - water) <= 0.2 * size, numbers);
        if (!white) _check("B409 without white water it heels with the slope, never past it by much", most <= 15, numbers);
        else _check("B409 with white water it is past the slope only for moments, and never goes over", nearly <= 15 && level <= 90, numbers);
    }

    private static void Whitewater()
    {
        var p = new WavePoint { Uy = 1, Uz = 4, White = 1 };
        double slow = BoatRules.Flow(p, 0, 12, 15, 0).Z, fast = BoatRules.Flow(p, 0, 12, 15, 25).Z, deep = BoatRules.Flow(p, 1.8, 12, 15, 0).Z;
        _check("B409 white water moves with the crest, less below, and never brakes a faster boat",
               slow == 15 && fast == 25 && Math.Abs(deep - (4 + 11 * Math.Exp(-1))) < 1e-9, $"{slow}, {fast}, {deep:F2} m/s");
        // A front that falls along +z: water moving down it sinks.
        p.Gz = -1;
        double white = BoatRules.Flow(p, 0, 12, 15, 0).Y;
        p.White = 0;
        double dark = BoatRules.Flow(p, 0, 12, 15, 0).Y;
        _check("B409 the water flows along its surface", white == 1 - 15 && dark == 1 - 4, $"{white}, {dark} m/s");
    }

    private static void HeavyRighted()
    {
        var up = new V3(0, -1, 0);
        var forward = new V3(0, 0, 1);
        var right = new Righting();
        double tilt = 180, t = 0;
        for (; t < 10; t += Dt)
        {
            tilt = Math.Acos(BoatRules.Clamp(up.Y, -1, 1)) * 180 / Math.PI;
            if (!right.Step(Dt, tilt, false, 0.2, 20, 1)) break;
            var spin = BoatRules.RightingSpin(up, forward, 1);
            up += BoatRules.Cross(spin * Dt, up);
            up = up * (1 / up.Length);
        }
        _check("B377 a heavy boat is upright within 10 s", tilt < 25 && t <= 10, $"{tilt:F0}° after {t:F1} s");
    }

    private static void Shading()
    {
        var sheet = new WaveSheet();
        // The layer's mean opacity within 100 m.
        double Mean(double height)
        {
            Fill(sheet, height, -940, -960, 8, 37.2, Clear);
            double sum = 0;
            int n = 0;
            for (int k = 0; k < WaveGrid.Inner; k++)
            {
                double x = sheet.Positions[k * 3], z = sheet.Positions[k * 3 + 2];
                if (x * x + z * z > 100 * 100) continue;
                sum += sheet.Colours[k * 4 + 3] / 255.0;
                n++;
            }
            return sum / n;
        }
        double low = Mean(2.5), high = Mean(4.5);
        _check("B366 the slopes of a 4.5 m sea are shaded far more than of a 2.5 m one", high > 1.3 * low, $"{high:F3} and {low:F3}");
        Fill(sheet, 0.5, -940, -960, 60, 37.2, Clear);
        int red = 0;
        for (int k = 0; k < WaveGrid.Points; k++) red = Math.Max(red, sheet.Colours[k * 4]);
        // Without any white the reddest is a back's 0.38.
        _check("B366 no white at 0.5 m", red <= 97, $"most red {red}");
    }

    private static void Fade()
    {
        double worst = 0, land = 0;
        for (double height = 0.1; height <= 8; height += 0.1)
            for (double depth = 0; depth <= 25; depth += 0.25)
            {
                double trough = 0.5 * height * WaveField.Fade(depth, height, 1);
                if (depth == 0) land = Math.Max(land, trough);
                else worst = Math.Max(worst, trough / depth);
            }
        _check("B361 the trough never goes below 0.4 of the depth", worst <= 0.4 + 1e-9, $"{worst:F3}");
        _check("B361 nothing on land", land == 0, $"{land}");
    }

    private static void Depth()
    {
        double sea = SeaDepth.At(-950, -950), beach = SeaDepth.At(1330, 600), land = SeaDepth.At(977, 131), outside = SeaDepth.At(-3000, 0);
        _check("B362 depths at four places", Math.Abs(sea - 16.5) <= 0.3 && beach < 0.3 && land == 0 && outside == 20,
               $"{sea:F2}, {beach:F2}, {land:F2}, {outside:F0} m");
    }

    private static void Tick(SeaStrength s, double weather, double now = 0, bool allowed = true, double calm = 0.1, double rain = 0.5,
                             double storm = 2.5, double disaster = 4.5, double waves = 1) =>
        s.Tick(Dt, allowed, weather, now, 90, waves, calm, rain, storm, disaster);

    private static double Until(SeaStrength s, Func<bool> done, double weather, double now = 0)
    {
        double t = 0;
        while (!done() && t < 1000)
        {
            Tick(s, weather, now);
            t += Dt;
        }
        return t;
    }

    private static void Strength()
    {
        var s = new SeaStrength();
        double up = Until(s, () => s.Strength >= 2 && s.Height >= 2.5, 2);
        double down = Until(s, () => s.Strength <= 0 && s.Height <= 0.1, 0);
        _check("B363 calm to storm takes wavetime, back twice that", Math.Abs(up - 90) <= 1 && Math.Abs(down - 180) <= 1, $"{up:F1} s, {down:F1} s");

        s = new SeaStrength();
        var luck = new Random(2);
        double fastest = 0, was = 0, calm = 0.1, rain = 0.5, storm = 2.5, disaster = 4.5, waves = 1;
        for (int i = 0; i < 100000; i++)
        {
            if (i % 500 == 0)
            {
                calm = luck.NextDouble() * 2;
                rain = luck.NextDouble() * 4;
                storm = luck.NextDouble() * 8;
                disaster = luck.NextDouble() * 12;
                waves = luck.NextDouble() * 2;
            }
            Tick(s, luck.Next(3), i % 7000 < 1000 ? 3 : 0, i % 9000 < 8000, calm, rain, storm, disaster, waves);
            fastest = Math.Max(fastest, Math.Abs(s.Height - was) / Dt);
            was = s.Height;
        }
        _check("B363 the height never moves faster than 1 m/s", fastest <= 1 + 1e-9, $"{fastest:F3} m/s");

        s = new SeaStrength();
        double now = Until(s, () => s.Strength >= 3, 0, 3);
        _check("B363 wavenow 3 is reached within 10 s", now <= 10 + 2 * Dt, $"{now:F1} s, the height at {s.Height:F1} m");
        var ends = new List<double>();
        foreach (var (weather, ask) in new[] { (SeaStrength.FromWeather(false, 1), 0.0), (SeaStrength.FromWeather(true, 2), 0), (0.0, 3.0) })
        {
            s = new SeaStrength();
            s.Ask(ask);
            for (int i = 0; i < 20000; i++) Tick(s, weather);
            ends.Add(s.Height);
        }
        _check("B363 light rain, storm and a request for a disaster end at their heights",
               Math.Abs(ends[0] - 0.5) < 1e-9 && Math.Abs(ends[1] - 2.5) < 1e-9 && Math.Abs(ends[2] - 4.5) < 1e-9, string.Join(" / ", ends));
    }

    private static void Grid()
    {
        var edges = new Dictionary<(int, int), int>();
        var t = WaveGrid.Triangles;
        for (int i = 0; i < t.Length; i += 3)
            for (int k = 0; k < 3; k++)
            {
                int a = t[i + k], b = t[i + (k + 1) % 3];
                var edge = a < b ? (a, b) : (b, a);
                edges[edge] = edges.TryGetValue(edge, out int n) ? n + 1 : 1;
            }
        var sheet = new WaveSheet();
        int offRim = 0, open = 0, down = 0, order = 0;
        double cracked = 0, rim = 0;
        foreach (var pair in edges)
        {
            if (pair.Value == 2) continue;
            open++;
            if (pair.Value != 1 || pair.Key.Item1 < WaveGrid.Inner || pair.Key.Item2 < WaveGrid.Inner) offRim++;
        }
        foreach (var (cx, cz) in new[] { (0.0, 0.0), (-950, -950), (1330, 620), (1500, -1500), (-10, 730) })
        {
            Fill(sheet, 12, cx, cz, 10, 12.5, Clear);
            var p = sheet.Positions;
            for (int k = WaveGrid.Inner; k < WaveGrid.Points; k++)
                rim = Math.Max(rim, Math.Abs(Math.Max(Math.Abs(p[k * 3] + cx), Math.Abs(p[k * 3 + 2] + cz)) - WaveGrid.Rim));
            foreach (var (mid, a, b) in WaveGrid.Means)
                for (int c = 0; c < 3; c++)
                    cracked = Math.Max(cracked, Math.Abs(p[mid * 3 + c] - (p[a * 3 + c] + p[b * 3 + c]) / 2));
            for (int i = 0; i < t.Length; i += 3)
            {
                double ax = p[t[i] * 3], az = p[t[i] * 3 + 2];
                double up = (p[t[i + 1] * 3 + 2] - az) * (p[t[i + 2] * 3] - ax) - (p[t[i + 1] * 3] - ax) * (p[t[i + 2] * 3 + 2] - az);
                if (up <= 0) down++;
            }
        }
        // As sorted: round the middle.
        Fill(sheet, 0, 0, 0, 10, 0, Clear);
        double before = double.MaxValue;
        var q = sheet.Positions;
        for (int i = 0; i < t.Length; i += 3)
        {
            double x = ((double)q[t[i] * 3] + q[t[i + 1] * 3] + q[t[i + 2] * 3]) / 3, z = ((double)q[t[i] * 3 + 2] + q[t[i + 1] * 3 + 2] + q[t[i + 2] * 3 + 2]) / 3;
            double far = x * x + z * z;
            if (far > before + 0.1) order++;
            before = far;
        }
        _check("B364 every edge has two triangles but those of the rim", offRim == 0 && open > 0, $"{offRim} others, {open} open");
        _check("B364 no cracks, all face up", cracked < 1e-4 && down == 0, $"{cracked:E1} m, {down} face down");
        _check("B364 the rim is at 5000 m in the world", rim < 1e-3, $"off by {rim:E1}");
        _check("B364 the farther triangles come first", order == 0, $"{order} out of order; {WaveGrid.Points} points, {t.Length / 3} triangles");

        var mids = new HashSet<int>(WaveGrid.Means.Select(m => m.Mid));
        var luck = new Random(21);
        int folded = 0;
        var bad = new int[4];
        var all_ = new int[4];
        double off = 0;
        for (int i = 0; i < 50; i++)
        {
            double cx = 10 * Math.Round(luck.NextDouble() * 300 - 150), cz = 10 * Math.Round(luck.NextDouble() * 300 - 150);
            Fill(sheet, 12, cx, cz, 10, 3, Clear);
            var p = sheet.Positions;
            for (int k = 0; k < t.Length; k += 3)
            {
                double ax = p[t[k] * 3], az = p[t[k] * 3 + 2];
                if ((p[t[k + 1] * 3 + 2] - az) * (p[t[k + 2] * 3] - ax) - (p[t[k + 1] * 3] - ax) * (p[t[k + 2] * 3 + 2] - az) <= 0) folded++;
            }
            for (int k = 0; k < WaveGrid.Inner; k++)
            {
                if (mids.Contains(k)) continue;
                double cell = WaveGrid.CellOf(k), wx = cx + p[k * 3], wz = cz + p[k * 3 + 2];
                off = Math.Max(off, Math.Max(Math.Abs(wx - cell * Math.Round(wx / cell)), Math.Abs(wz - cell * Math.Round(wz / cell))));
            }
        }
        _check("B410 no triangle turned over round 50 centres", folded == 0, $"{folded}");
        _check("B410 a ring's points are on multiples of its cell in the world", off < 1e-2, $"off by {off:E1} m");
    }

    private static bool Timed => Environment.GetEnvironmentVariable("TIMING") != null;

    private static void Fill()
    {
        var sheet = new WaveSheet();
        var mids = new HashSet<int>(WaveGrid.Means.Select(m => m.Mid));
        double off = 0;
        int near = 0;
        const double cx = -940, cz = -960, t = 37.2;
        var sea = new SeaShape(12, 1);
        // Without ripples there is no chop, which the boats don't feel.
        var look = new WaveLook { H = 12, Foam = 1, Eye = new V3(cx, 8, cz), Fog = new WaveFog() };
        WaveGrid.Fill(sheet, sea, cx, cz, t, look);
        var p = sheet.Positions;
        for (int k = 0; k < WaveGrid.Inner; k++)
        {
            double x = p[k * 3], z = p[k * 3 + 2];
            // Within 9 m the cells are the finest, so every wave is drawn whole.
            if (mids.Contains(k) || Math.Abs(x) > 9 || Math.Abs(z) > 9) continue;
            near++;
            off = Math.Max(off, Math.Abs(p[k * 3 + 1] - sea.HeightAt(cx + x, cz + z, t, SeaDepth.At(cx + x, cz + z))));
        }
        _check("B411 the mesh near the middle is the boats' water", near > 100 && off < 1e-3, $"{off:E1} m at {near} points");
        // The finished look, as a camera with everything on fills it.
        look = new WaveLook { H = 12, Foam = 1, Ripples = 1, Dark = 1, Dt = Dt, Focal = Focal, Eye = new V3(cx, 8, cz), Fog = new WaveFog() };
        // Load only ever adds time, so the fastest of the fills counts.
        for (int i = 0; i < 100; i++) WaveGrid.Fill(sheet, sea, cx, cz, t + i, look);
        var each = new List<double>();
        for (int i = 0; i < 100; i++)
        {
            long from = Stopwatch.GetTimestamp();
            WaveGrid.Fill(sheet, sea, cx, cz, t + i, look);
            each.Add((Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency);
        }
        each.Sort();
        string took = $"fastest {each[0]:F2} ms, median {each[each.Count / 2]:F2} ms, mean {each.Average():F2} ms";
        Console.WriteLine($"B411 one fill of {WaveGrid.Points} points: {took}");
        // 4 ms in game is about 3.6 here; with the centre moved 5 is about 4.5.
        if (Timed) _check("B411 one fill of the finished look takes under 3.6 ms", each[0] < 3.6, took);
        else Console.WriteLine($"B411 one fill under 3.6 ms: not checked (TIMING=1), {took}");
        // As when the centre moves: the picture coordinates and patches are worked out again.
        double moved = double.MaxValue;
        for (int i = 0; i < 100; i++)
        {
            long from = Stopwatch.GetTimestamp();
            WaveGrid.Fill(sheet, sea, cx + 10 * ((i + 1) & 1), cz, t + i, look);
            moved = Math.Min(moved, (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency);
        }
        Console.WriteLine($"B411 with the centre moved: fastest {moved:F2} ms");
        if (Timed) _check("B411 a fill with the centre moved takes under 4.5 ms", moved < 4.5, $"fastest {moved:F2} ms");
        else Console.WriteLine($"B411 with the centre moved under 4.5 ms: not checked (TIMING=1), fastest {moved:F2} ms");
        // The city while the water climbs: the depths are worked out again in every fill.
        double rising = double.MaxValue;
        for (int i = 0; i < 100; i++)
        {
            look.Level = 60 + i * 1e-3;
            look.Eye = new V3(-200, 8, -200);
            long from = Stopwatch.GetTimestamp();
            WaveGrid.Fill(sheet, sea, -200, -200, t + i, look);
            rising = Math.Min(rising, (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency);
        }
        Console.WriteLine($"B411 the city at 60 with the level rising: fastest {rising:F2} ms");
        if (Timed) _check("B411 a fill with the level rising takes under 4.5 ms", rising < 4.5, $"fastest {rising:F2} ms");
        else Console.WriteLine($"B411 with the level rising under 4.5 ms: not checked (TIMING=1), fastest {rising:F2} ms");

        // The crest layer.
        int Most(double height, out int most)
        {
            Fill(sheet, height, cx, cz, 60, t, Clear);
            most = 0;
            int lit = 0;
            for (int k = 0; k < WaveGrid.Points; k++)
            {
                most = Math.Max(most, sheet.Colours[k * 4 + 3]);
                if (sheet.Colours[k * 4 + 3] > 0) lit++;
            }
            return lit;
        }
        int calm = Most(0, out _), rough = Most(2.5, out int crest);
        _check("B366 nothing at height 0, over 0.6 somewhere on a 2.5 m sea", calm == 0 && crest > 0.6 * 255, $"{calm} points, {crest / 255.0:F2} of {rough}");
        Fill(sheet, 2.5, 980, 130, 60, t, Clear);
        int onLand = 0, land = 0;
        for (int k = 0; k < WaveGrid.Inner; k++)
        {
            if (mids.Contains(k) || SeaDepth.At(980 + sheet.Positions[k * 3], 130 + sheet.Positions[k * 3 + 2]) != 0) continue;
            land++;
            if (sheet.Colours[k * 4 + 3] > 0) onLand++;
        }
        _check("B366 nothing on land", land > 0 && onLand == 0, $"{onLand} of {land} points");
    }

    // The drawn height at many fixed places, from whichever triangle of the sheet covers each.
    private static double[] Drawn(WaveSheet sheet, double cx, double cz, (double X, double Z)[] places)
    {
        const double bucket = 40;
        var near = new Dictionary<(int, int), List<int>>();
        for (int i = 0; i < places.Length; i++)
        {
            var key = ((int)Math.Floor(places[i].X / bucket), (int)Math.Floor(places[i].Z / bucket));
            if (!near.TryGetValue(key, out var list)) near[key] = list = new List<int>();
            list.Add(i);
        }
        var got = places.Select(_ => double.NaN).ToArray();
        var p = sheet.Positions;
        var t = WaveGrid.Triangles;
        for (int k = 0; k < t.Length; k += 3)
        {
            int a = t[k], b = t[k + 1], c = t[k + 2];
            if (a >= WaveGrid.Inner || b >= WaveGrid.Inner || c >= WaveGrid.Inner) continue;
            double ax = cx + p[a * 3], az = cz + p[a * 3 + 2], bx = cx + p[b * 3] - ax, bz = cz + p[b * 3 + 2] - az,
                   dx = cx + p[c * 3] - ax, dz = cz + p[c * 3 + 2] - az, area = bx * dz - bz * dx;
            if (area == 0) continue;
            int x0 = (int)Math.Floor((ax + Math.Min(0, Math.Min(bx, dx))) / bucket), x1 = (int)Math.Floor((ax + Math.Max(0, Math.Max(bx, dx))) / bucket),
                z0 = (int)Math.Floor((az + Math.Min(0, Math.Min(bz, dz))) / bucket), z1 = (int)Math.Floor((az + Math.Max(0, Math.Max(bz, dz))) / bucket);
            for (int i = x0; i <= x1; i++)
                for (int j = z0; j <= z1; j++)
                {
                    if (!near.TryGetValue((i, j), out var list)) continue;
                    foreach (int n in list)
                    {
                        double x = places[n].X - ax, z = places[n].Z - az, u = (x * dz - z * dx) / area, v = (bx * z - bz * x) / area;
                        if (u >= -1e-6 && v >= -1e-6 && u + v <= 1 + 1e-6) got[n] = p[a * 3 + 1] * (1 - u - v) + p[b * 3 + 1] * u + p[c * 3 + 1] * v;
                    }
                }
        }
        return got;
    }

    // A jump of the far sea, when the mesh moves 10 m, must be smaller than what the same water moves by itself in 0.1 s.
    private static void Moved()
    {
        const double cx = -940, cz = -960;
        var luck = new Random(22);
        var jumps = new List<double>();
        var own = new List<double>();
        var sheet = new WaveSheet();
        int asked = 0;
        for (int m = 0; m < 12; m++)
        {
            double t = 37.2 + 41.3 * m;
            var places = Enumerable.Range(0, 20000).Select(_ =>
            {
                double r = 100 + luck.NextDouble() * 1300, a = luck.NextDouble() * 2 * Math.PI;
                return (X: cx + r * Math.Sin(a), Z: cz + r * Math.Cos(a));
            }).ToArray();
            asked += places.Length;
            Fill(sheet, 14, cx, cz, 8, t, new WaveFog());
            var was = Drawn(sheet, cx, cz, places);
            Fill(sheet, 14, cx, cz, 8, t + 0.1, new WaveFog());
            var later = Drawn(sheet, cx, cz, places);
            Fill(sheet, 14, cx + 10, cz + 10, 8, t, new WaveFog());
            var now = Drawn(sheet, cx + 10, cz + 10, places);
            for (int i = 0; i < places.Length; i++)
            {
                double pixel = Focal / Math.Sqrt((places[i].X - cx) * (places[i].X - cx) + (places[i].Z - cz) * (places[i].Z - cz));
                double jump = Math.Abs(now[i] - was[i]) * pixel;
                if (double.IsNaN(jump)) continue;
                jumps.Add(jump);
                own.Add(Math.Abs(later[i] - was[i]) * pixel);
            }
        }
        jumps.Sort();
        own.Sort();
        double At(List<double> sorted, int percent) => sorted.Count > 0 ? sorted[(int)((long)sorted.Count * percent / 100)] : 0;
        string numbers = $"a jump 95 %: {At(jumps, 95):F2} px, 99 %: {At(jumps, 99):F2} px; the water's own in 0.1 s {At(own, 95):F2} and {At(own, 99):F2}; "
                         + $"{jumps.Count} places";
        Console.WriteLine("B412 " + numbers);
        _check("B412 the far sea jumps less than it moves when the centre moves",
               jumps.Count > 0.95 * asked && At(jumps, 95) <= At(own, 95) && At(jumps, 99) <= At(own, 99), numbers);
    }

    private static void Chop()
    {
        var turned = new double[4];
        var luck = new Random(5);
        double Most(double ripples)
        {
            double most = 0, strength = WaveGrid.ChopStrength(12, 16.5, ripples, 1);
            var places = new Random(5);
            for (int i = 0; i < 200000; i++)
            {
                double y = 0, gx = 0, gz = 0;
                WaveGrid.ChopTurns(places.NextDouble() * 1000, turned);
                WaveGrid.Chop(places.NextDouble() * 500, places.NextDouble() * 500, turned, null, 0, strength, ref y, ref gx, ref gz);
                most = Math.Max(most, Math.Abs(y));
            }
            return most;
        }
        double one = Most(1), two = Most(2), none = Most(0);
        _check("B417 the chop is never over 0.37 m, gone at waveripples 0 and no higher at 2", one > 0.2 && one <= 0.37 && two == one && none == 0,
               $"{one:F3} m, at 2 {two:F3}, at 0 {none}");
    }

    private static void Ripples()
    {
        const int n = WavePictures.RippleSize;
        for (int set = 0; set < 2; set++)
        {
            var ripples = new WavePictures.Ripples(set);
            byte[] first = ripples.Picture(0), again = ripples.Picture(WavePictures.RippleFrames);
            int off = 0;
            for (int i = 0; i < first.Length; i++) off = Math.Max(off, Math.Abs(first[i] - again[i]));
            // The step over the edge, against the steps inside.
            double Step(int a, int b, bool columns)
            {
                double sum = 0;
                for (int k = 0; k < n; k++)
                    sum += Math.Abs(first[(columns ? k * n + a : a * n + k) * 4 + 3] - first[(columns ? k * n + b : b * n + k) * 4 + 3]);
                return sum / n;
            }
            double inside = 0;
            for (int i = 0; i < n - 1; i++) inside = Math.Max(inside, Math.Max(Step(i, i + 1, true), Step(i, i + 1, false)));
            double over = Math.Max(Step(n - 1, 0, true), Step(n - 1, 0, false));
            _check($"B418 ripple set {set} has no seam in time or space", off <= 1 && inside > 0 && over <= inside,
                   $"picture {WavePictures.RippleFrames} off by {off}; over the edge {over:F1}, the most inside {inside:F1}");
        }
    }

    // Each picture alone on flat water, straight from above, 6 tiles a side: the hardest case for a repeat.
    private static void Repeats()
    {
        var pictures = new (string Name, int Layer, byte[] Pixels, int Size, double Across, double Along, double Turn)[]
        {
            ("near ripples", WaveLay.Near, new WavePictures.Ripples(0).Picture(0), WavePictures.RippleSize, 17.3, 17.3, 17),
            ("far ripples", WaveLay.Far, new WavePictures.Ripples(1).Picture(0), WavePictures.RippleSize, 71, 71, -11),
            ("streaks", WaveLay.Streak, WavePictures.Streaks(), WavePictures.Size, 61, 89, 4),
            ("foam lines", WaveLay.Lace, WavePictures.FoamLines(), WavePictures.Size, 41, 29, 8),
        };
        foreach (var picture in pictures)
        {
            // How each texel looks over blue water, averaged down to 64 a side.
            const int small = 64, n = 256;
            var tile = new double[small * small];
            int block = picture.Size / small;
            for (int y = 0; y < picture.Size; y++)
                for (int x = 0; x < picture.Size; x++)
                {
                    int p = (y * picture.Size + x) * 4;
                    double a = picture.Pixels[p + 3] / 255.0,
                           grey = (picture.Pixels[p] + picture.Pixels[p + 1] + picture.Pixels[p + 2]) / 765.0;
                    tile[y / block * small + x / block] += (0.313 + (grey - 0.313) * a) / (block * block);
                }
            double metres = 6 * Math.Max(picture.Across, picture.Along) / n, turn = picture.Turn * Math.PI / 180;
            double Likeness(bool bent)
            {
                var map = new double[n * n];
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                    {
                        double x = -940 + (i - n / 2) * metres, z = -960 + (j - n / 2) * metres, dx = 0, dz = 0;
                        if (bent && picture.Layer != WaveLay.Far) WaveLay.Bend(WaveLay.Near, x, z, out dx, out dz);
                        if (bent && picture.Layer != WaveLay.Near)
                        {
                            WaveLay.Bend(WaveLay.Far, x, z, out double fx, out double fz);
                            dx += fx;
                            dz += fz;
                        }
                        WaveLay.Lay(picture.Layer, x + dx, z + dz, out double u, out double v);
                        u = (u - Math.Floor(u)) * small;
                        v = (v - Math.Floor(v)) * small;
                        int a = (int)u % small, b = (int)v % small, c = (a + 1) % small, d = (b + 1) % small;
                        double fu = u - Math.Floor(u), fv = v - Math.Floor(v);
                        map[i * n + j] = (tile[b * small + a] * (1 - fu) + tile[b * small + c] * fu) * (1 - fv)
                                         + (tile[d * small + a] * (1 - fu) + tile[d * small + c] * fu) * fv;
                    }
                double mean = map.Average();
                for (int i = 0; i < map.Length; i++) map[i] -= mean;
                double most = -1;
                // One tile along the picture's width and along its length, in map points, searched within 0.15 tile.
                foreach (var (sx, sz) in new[] { (Math.Cos(turn) * picture.Across, -Math.Sin(turn) * picture.Across),
                                                 (Math.Sin(turn) * picture.Along, Math.Cos(turn) * picture.Along) })
                {
                    int reach = (int)(0.15 * Math.Min(picture.Across, picture.Along) / metres),
                        ox = (int)Math.Round(sx / metres), oz = (int)Math.Round(sz / metres);
                    for (int di = ox - reach; di <= ox + reach; di++)
                        for (int dj = oz - reach; dj <= oz + reach; dj++)
                        {
                            double both = 0, one = 0, other = 0;
                            for (int i = Math.Max(0, -di); i < Math.Min(n, n - di); i++)
                                for (int j = Math.Max(0, -dj); j < Math.Min(n, n - dj); j++)
                                {
                                    double p = map[i * n + j], q = map[(i + di) * n + j + dj];
                                    both += p * q;
                                    one += p * p;
                                    other += q * q;
                                }
                            most = Math.Max(most, both / Math.Sqrt(one * other + 1e-12));
                        }
                }
                return most;
            }
            double bentOne = Likeness(true), plain = Likeness(false);
            _check($"B423 the {picture.Name} don't repeat, and would without the bending", bentOne <= 0.15 && plain > 0.4,
                   $"likeness one tile off {bentOne:F2}, plain tiling {plain:F2}");
        }
    }

    private static void Layers()
    {
        var sheet = new WaveSheet();
        var luck = new Random(9);
        var tiles = new[] { (17.3, 17.3), (71.0, 71.0), (61.0, 89.0), (41.0, 29.0) };
        double least = double.MaxValue, most = 0;
        int folded = 0;
        var bad = new int[4];
        var all_ = new int[4];
        for (int m = 0; m < 50; m++)
        {
            double cx = 10 * Math.Round(luck.NextDouble() * 600 - 300), cz = 10 * Math.Round(luck.NextDouble() * 600 - 300);
            Fill(sheet, 0, cx, cz, 8, 3, new WaveFog());
            for (int q = 0; q < 4; q++)
            {
                var layer = WaveGrid.Layers[q];
                var (across, along) = tiles[q];
                float[] uv = sheet.Uv4[q];
                for (int t = 0; t < layer.Triangles.Length; t += 3)
                {
                    int a = layer.Points[layer.Triangles[t]], b = layer.Points[layer.Triangles[t + 1]], c = layer.Points[layer.Triangles[t + 2]];
                    double x1 = sheet.Wx[b] - sheet.Wx[a], z1 = sheet.Wz[b] - sheet.Wz[a], x2 = sheet.Wx[c] - sheet.Wx[a], z2 = sheet.Wz[c] - sheet.Wz[a],
                           u1 = (uv[b * 2] - uv[a * 2]) * across, v1 = (uv[b * 2 + 1] - uv[a * 2 + 1]) * along,
                           u2 = (uv[c * 2] - uv[a * 2]) * across, v2 = (uv[c * 2 + 1] - uv[a * 2 + 1]) * along,
                           area = x1 * z2 - x2 * z1;
                    if (area == 0) continue;
                    // The map from the water to the picture, in metres both, and its two stretches.
                    double j11 = (u1 * z2 - u2 * z1) / area, j12 = (u2 * x1 - u1 * x2) / area,
                           j21 = (v1 * z2 - v2 * z1) / area, j22 = (v2 * x1 - v1 * x2) / area,
                           det = j11 * j22 - j12 * j21, sum = j11 * j11 + j12 * j12 + j21 * j21 + j22 * j22,
                           big = Math.Sqrt((sum + Math.Sqrt(Math.Max(0, sum * sum - 4 * det * det))) / 2);
                    if (det <= 0) folded++;
                    all_[q]++;
                    if (det <= 0 || big > 2 || Math.Abs(det) / big < 0.5) bad[q]++;
                    least = Math.Min(least, Math.Abs(det) / big);
                    most = Math.Max(most, big);
                }
            }
        }
        _check("B424 no triangle of the near meshes is folded in its picture or stretched over twofold",
               folded == 0 && least >= 0.5 && most <= 2, $"{folded} folded, stretched {least:F2} to {most:F2}; over the limit, near, far, streaks, foam: " +
               string.Join(" ", bad.Zip(all_, (b_, n_) => $"{100.0 * b_ / n_:F2} %")));
        // Every triangle that shows a picture is in that picture's mesh, with the eye as far off the centre as it gets.
        var shown = new int[4];
        var missing = new int[4];
        WaveGrid.Fill(sheet, new SeaShape(12, 1), -940, -960, 3, new WaveLook
        { H = 12, Foam = 1, Ripples = 1, Dark = 1, Focal = Focal, Eye = new V3(-933, 3, -967), Fog = new WaveFog() });
        for (int q = 0; q < 4; q++)
        {
            var layer = WaveGrid.Layers[q];
            var has = new HashSet<(int, int, int)>();
            for (int t = 0; t < layer.Triangles.Length; t += 3)
                has.Add((layer.Points[layer.Triangles[t]], layer.Points[layer.Triangles[t + 1]], layer.Points[layer.Triangles[t + 2]]));
            var all = WaveGrid.Triangles;
            for (int t = 0; t < all.Length; t += 3)
            {
                int a = all[t], b = all[t + 1], c = all[t + 2];
                if (a >= WaveGrid.NearPoints || b >= WaveGrid.NearPoints || c >= WaveGrid.NearPoints) continue;
                if ((sheet.Alpha[q][a] | sheet.Alpha[q][b] | sheet.Alpha[q][c]) == 0) continue;
                shown[q]++;
                if (!has.Contains((a, b, c))) missing[q]++;
            }
        }
        _check("B424 each picture's mesh reaches as far as the picture shows", shown.All(v => v > 0) && missing.All(v => v == 0),
               $"near, far, streaks, foam: shown {string.Join("/", shown)}, missing {string.Join("/", missing)}; points " +
               string.Join("/", WaveGrid.Layers.Select(l => l.Points.Length)) + $" of {WaveGrid.NearPoints} near");
    }

    private static void Camera()
    {
        _check("B413 a dry eye: over the flat level, over our water, or in a boat; a diver is not",
               WaveGrid.Dry(1, -3, false) == 1 && WaveGrid.Dry(-5, 1, false) == 1 && WaveGrid.Dry(-5, -5, true) == 1 && WaveGrid.Dry(-2, -1, false) == 0, "");
        var sheet = new WaveSheet();
        var mids = new HashSet<int>(WaveGrid.Means.Select(m => m.Mid));
        const double cx = -940, cz = -960;
        double over = double.MinValue;
        foreach (double eye in new[] { 2.0, -5 })
            for (int i = 0; i < 5; i++)
            {
                Fill(sheet, 16, cx, cz, eye, 7.0 * i, new WaveFog(), 1);
                var p = sheet.Positions;
                for (int k = 0; k < WaveGrid.Inner; k++)
                {
                    if (mids.Contains(k)) continue;
                    double away = Math.Sqrt((double)p[k * 3] * p[k * 3] + (double)p[k * 3 + 2] * p[k * 3 + 2]);
                    over = Math.Max(over, p[k * 3 + 1] - WaveGrid.Lowered(eye, away));
                }
            }
        _check("B413 no water drawn over the limit before a dry eye", over < 1e-3, $"{over:E1} m");
    }

    private static void Fog()
    {
        var linear = new WaveFog { Mode = WaveFog.Linear, Start = 20, End = 120 };
        var exp = new WaveFog { Mode = WaveFog.Exponential, Density = 0.02 };
        var squared = new WaveFog { Mode = WaveFog.ExponentialSquared, Density = 0.02 };
        _check("B366 fog, linear", linear.Factor(0) == 1 && Math.Abs(linear.Factor(70) - 0.5) < 1e-9 && linear.Factor(200) == 0, $"{linear.Factor(70):F3}");
        _check("B366 fog, exponential and squared",
               Math.Abs(exp.Factor(50) - Math.Exp(-1)) < 1e-9 && Math.Abs(squared.Factor(100) - Math.Exp(-4)) < 1e-9 && new WaveFog().Factor(500) == 1,
               $"{exp.Factor(50):F3}, {squared.Factor(100):F3}");
        var sheet = new WaveSheet();
        int Sum(WaveFog fog)
        {
            Fill(sheet, 2.5, -940, -960, 8, 3, fog);
            int sum = 0;
            for (int k = 0; k < WaveGrid.Points; k++) sum += sheet.Colours[k * 4 + 3];
            return sum;
        }
        int clear = Sum(new WaveFog()), thick = Sum(new WaveFog { Mode = WaveFog.Exponential, Density = 0.05 });
        _check("B366 the crests thin out in fog", thick > 0 && thick < clear / 2, $"{thick} of {clear}");
        Fill(sheet, 12, -940, -960, 8, 3, new WaveFog { Mode = WaveFog.Linear, End = 1000 });
        int far = 0;
        for (int k = 0; k < WaveGrid.Inner; k++)
        {
            double x = sheet.Positions[k * 3], z = sheet.Positions[k * 3 + 2], away = Math.Sqrt(x * x + z * z);
            if (away > 450 && away < 550 && sheet.Colours[k * 4 + 3] > 0) far++;
        }
        _check("B414 with the fog pushed to 1000 m the shade still shows at 500 m", far > 0, $"{far} points");
    }

    private static void Reflected()
    {
        _check("B370 the mirror image goes as the sea grows, and under its plane",
               WaveGrid.Reflection(0.3, 3) == 1 && Math.Abs(WaveGrid.Reflection(1, 3) - 0.5) < 1e-9 && WaveGrid.Reflection(2, 3) == 0
               && WaveGrid.Reflection(0.3, 0.1) == 0, "");
    }

    private static (V3[], int[]) Box(double x, double y, double z)
    {
        var p = new V3[8];
        for (int i = 0; i < 8; i++) p[i] = new V3((i & 1) == 0 ? -x / 2 : x / 2, (i & 2) == 0 ? -y / 2 : y / 2, (i & 4) == 0 ? -z / 2 : z / 2);
        return (p, new[] { 0,1,3, 0,3,2, 4,6,7, 4,7,5, 0,4,5, 0,5,1, 2,3,7, 2,7,6, 0,2,6, 0,6,4, 1,5,7, 1,7,3 });
    }

    private static void Lift()
    {
        var (points, triangles) = Box(4, 2, 10);
        double line = BoatRules.Waterline(points, triangles, 1030 * 40 * 1.3, 1030);
        _check("B367 the waterline of a box", Math.Abs(line - 0.3) < 0.01, $"{line:F3} m, wanted 0.300");

        // Heave only: four corners under the same water, the air's drag as in the simulation.
        double draft = BoatRules.Clamp(line + 1, 0.4, 1.5);
        double Follow(double amplitude, out double rest)
        {
            double y = line, v = 0, was = 0, boat = 0, sea = 0, sum = 0;
            int n = 0;
            for (double t = 0; t < 120; t += Dt)
            {
                double water = amplitude * Math.Sin(2 * Math.PI * t / 6.2), speed = (water - was) / Dt;
                was = water;
                double a = 4 * BoatRules.Lift(water + line - y, draft, v, speed, G) - G;
                v = (v + a * Dt) * (1 - 0.5 * Dt);
                y += v * Dt;
                if (t < 30) continue;
                boat += (y - line) * (y - line);
                sea += water * water;
                sum += y;
                n++;
            }
            rest = sum / n;
            return sea > 0 ? Math.Sqrt(boat / sea) : 0;
        }
        Follow(0, out double still);
        _check("B367 the corner lift holds it there", Math.Abs(still - line) < 0.02, $"{still:F3} m");
        double follow = Follow(1.25, out _);
        _check("B367 it follows a 2.5 m, 6.2 s wave", follow >= 0.85 && follow <= 1.1, $"{follow:F2} of the height");
    }

    private static void Righted()
    {
        var results = new List<string>();
        bool upright = true, never = true;
        foreach (double start in new[] { 180.0, 120, -100.5 })
            foreach (bool aboard in new[] { false, true })
            {
                double r = start * Math.PI / 180;
                var up = new V3(-Math.Sin(r), Math.Cos(r), 0);
                var forward = new V3(0, 0, 1);
                var right = new Righting();
                double turning = 0, tilt = Math.Abs(start);
                for (double t = 0; t < 60; t += Dt)
                {
                    tilt = Math.Acos(BoatRules.Clamp(up.Y, -1, 1)) * 180 / Math.PI;
                    if (!right.Step(Dt, tilt, aboard, 2.5, 20)) continue;
                    if (aboard) never = false;
                    turning += Dt;
                    var spin = BoatRules.RightingSpin(up, forward);
                    up += BoatRules.Cross(spin * Dt, up);
                    up = up * (1 / up.Length);
                }
                if (aboard) continue;
                upright &= tilt < 25 && turning > 0 && turning <= 6;
                results.Add($"from {start:F0}°: {tilt:F0}° after {turning:F1} s");
            }
        _check("B369 an empty boat ends upright", upright, string.Join(", ", results));
        _check("B369 never with someone aboard", never, "");
        var calm = new Righting();
        _check("B369 at once on a calm sea, else after its wait", calm.Step(Dt, 170, false, 0.2, 20) && !new Righting().Step(Dt, 170, false, 2.5, 20), "");
    }
}
