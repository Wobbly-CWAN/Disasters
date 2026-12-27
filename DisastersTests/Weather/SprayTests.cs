using System;
using System.Diagnostics;
using Disasters.Weather;

namespace DisastersTests.Weather;

internal static class SprayTests
{
    internal static void Run(Action<string, bool, string> check)
    {
        var sea = new SeaShape(12, 1);
        var field = new SprayField(3);
        double t = 0;
        Func<double, double, double> height = (x, z) => sea.HeightAt(x, z, t, 16.5);
        int most = 0, moment = 0;
        double sum = 0, took = 0;
        var clock = new Stopwatch();
        for (int frame = 0; frame < 1200; frame++)
        {
            t = frame / 60.0;
            field.Move(1 / 60.0);
            clock.Restart();
            for (int camera = 0; camera < 2; camera++)
                field.Crests(camera, 12, height, (x, z) => 0, -950 + 40 * camera, -950, 0.3, 1 / 60.0, 2);
            took += clock.Elapsed.TotalMilliseconds;
            // Hits on top of the crests, far more than there is room for.
            if (frame % 10 == 0) field.Burst(new V3(0, 1, 0), 1, 0, 24, 6, 3.1);
            most = Math.Max(most, field.Total);
            for (int camera = 0; camera < 2; camera++) moment = Math.Max(moment, field.Count(camera));
            sum += field.Count(0);
        }
        check("B419 spray flies off the crests and is never over its limit",
              sum / 1200 > 20 && moment <= SprayField.PerCamera && most <= SprayField.Most,
              $"a camera {sum / 1200:F0} on average, {moment} at most; {most} of {SprayField.Most} in all");
        Console.WriteLine($"B419 the crests' spray: {took / 2400:F3} ms a camera a frame");

        var calm = new SprayField(3);
        sea = new SeaShape(2.4, 1);
        for (int frame = 0; frame < 600; frame++)
        {
            t = frame / 60.0;
            calm.Move(1 / 60.0);
            calm.Crests(0, 2.4, height, (x, z) => 0, -950, -950, 0, 1 / 60.0, 2);
        }
        var point = new HullPoint();
        SprayField.Hit(ref point, false, 5, 0, 2.4, 1);
        int calmHit = SprayField.Hit(ref point, true, 5, 0.1, 2.4, 1);
        check("B419 no spray under 2.5 m", calm.Total == 0 && calmHit == 0, $"{calm.Total} puffs, a hit throws {calmHit}");

        int Struck(double closing, out int again)
        {
            var p = new HullPoint();
            SprayField.Hit(ref p, false, closing, 0, 12, 1);
            int first = SprayField.Hit(ref p, true, closing, 0.1, 12, 1);
            SprayField.Hit(ref p, false, closing, 0.2, 12, 1);
            again = SprayField.Hit(ref p, true, closing, 0.3, 12, 1);
            SprayField.Hit(ref p, false, closing, 0.8, 12, 1);
            again = again * 1000 + SprayField.Hit(ref p, true, closing, 0.9, 12, 1);
            return first;
        }
        int slow = Struck(2.4, out _), fair = Struck(4.5, out int later), hard = Struck(30, out _);
        var under = new HullPoint();
        int born = SprayField.Hit(ref under, true, 6, 0, 12, 1) + SprayField.Hit(ref under, true, 6, 1, 12, 1);
        check("B419 a hull point throws spray only when it goes under at over 2.5 m/s, then rests 0.6 s",
              slow == 0 && fair == 10 && hard == 16 && later == 10 && born == 0, $"2.4: {slow}, 4.5: {fair}, 30: {hard}, again and later {later}, already under {born}");

        // B433: the strip faces the camera.
        var luck = new Random(5);
        double off = 0, least = double.MaxValue;
        for (int i = 0; i < 2000; i++)
        {
            V3 Any(double most) => new V3(most * (luck.NextDouble() - 0.5), most * (luck.NextDouble() - 0.5), most * (luck.NextDouble() - 0.5));
            V3 sight = Any(200), across = SprayField.Across(i % 5 == 0 ? sight * 0.1 : Any(40), sight);
            off = Math.Max(off, Math.Abs(BoatRules.Dot(across, sight)) / sight.Length);
            least = Math.Min(least, across.Length);
        }
        double head = SprayField.Across(new V3(0, 0, -20), new V3(0, 0, 30)).Length, up = SprayField.Across(new V3(0, 3, 0), new V3(0, 9, 0)).Length,
               side = SprayField.Across(new V3(7, 0, 0), new V3(0, 0, 30)).Length;
        check("B433 a puff's strip is square to the line of sight and never under 0.5 m/s",
              off < 1e-6 && least >= 0.5 - 1e-9 && Math.Abs(head - 0.5) < 1e-9 && Math.Abs(up - 0.5) < 1e-9 && Math.Abs(side - 7) < 1e-9,
              $"off {off:E1}, least {least:F3}, at the eye {head:F2}, straight up {up:F2}, across {side:F2}");

        // B434: the bow shows through its own spray, seen from the driving camera (10 m back, 20 degrees down, 2 m over the boat).
        double tilt = 20 * Math.PI / 180;
        V3 eye = new V3(0, 2 + 10 * Math.Sin(tilt), -10 * Math.Cos(tilt)), ahead = new V3(0, -Math.Sin(tilt), Math.Cos(tilt)),
           top = new V3(0, Math.Cos(tilt), Math.Sin(tilt));
        const int Wide = 240, High = 180;
        var clear = new double[Wide * High];
        bool shows = true;
        string told = "";
        foreach (double closing in new[] { 4.0, 7, 11 })
            foreach (double after in new[] { 0.1, 0.25, 0.45 })
            {
                double hidden = 0, covered = 0;
                for (int seed = 0; seed < 20; seed++)
                {
                    var burst = new SprayField(seed);
                    var fresh = new HullPoint();
                    SprayField.Hit(ref fresh, false, closing, 0, 12, 1);
                    int count = SprayField.Hit(ref fresh, true, closing, 0.1, 12, 1);
                    var bow = new V3(0, 1, 4.2);
                    burst.Burst(bow, 0.9, 0.45, count - count / 2, closing, 3.1);
                    burst.Burst(bow, -0.9, 0.45, count / 2, closing, 3.1);
                    burst.Burst(new V3(-1.55, 1, 4.2), -1, 0, count, closing, 3.1);
                    burst.Burst(new V3(1.55, 1, 4.2), 1, 0, count, closing, 3.1);
                    for (double done = 0; done < after - 1e-9; done += 0.005) burst.Move(0.005);
                    for (int i = 0; i < clear.Length; i++) clear[i] = 1;
                    foreach (var puff in burst.Puffs)
                    {
                        if (!puff.Alive) continue;
                        var d = puff.Place - eye;
                        double z = BoatRules.Dot(d, ahead);
                        SprayField.Look(puff, d.Length, out double size, out double alpha);
                        double px = d.X / z, py = BoatRules.Dot(d, top) / z, w = size / 2 / z;
                        for (int y = 0; y < High; y++)
                            for (int x = 0; x < Wide; x++)
                            {
                                double gx = -0.8 + 1.6 * x / (Wide - 1) - px, gy = -0.577 + 1.154 * y / (High - 1) - py, q = (gx * gx + gy * gy) / (w * w);
                                if (q < 1) clear[y * Wide + x] *= 1 - alpha * (1 - q) * (1 - q);
                            }
                    }
                    double seen = 0;
                    for (int a = 0; a < 13; a++)
                        for (int b = 0; b < 12; b++)
                        {
                            var d = new V3(-1.5 + 0.25 * a, 1.35, 1.5 + 2.9 * b / 11) - eye;
                            double z = BoatRules.Dot(d, ahead);
                            int x = (int)((d.X / z + 0.8) / 1.6 * (Wide - 1)), y = (int)((BoatRules.Dot(d, top) / z + 0.577) / 1.154 * (High - 1));
                            seen += 1 - clear[y * Wide + x];
                        }
                    hidden += seen / 156 / 20;
                    int quarter = 0;
                    foreach (double c in clear) if (c < 0.75) quarter++;
                    covered += (double)quarter / clear.Length / 20;
                }
                shows &= hidden <= 0.30 && covered > 0.004;
                told += $"{closing} m/s {after} s: {100 * hidden:F0} % / {100 * covered:F1} %; ";
            }
        check("B434 a hit leaves the bow in sight and still shows", shows, "bow hidden / view covered: " + told);

        // The spray's nearest camera, distance and alpha as they were worked out before the eyes and fogs were kept a frame: in
        // floats, as Unity's Vector3.Distance does.
        var draw = new Random(5);
        float Spot() => (float)(-1000 + 200 * draw.NextDouble());
        var eyes = new V3[SprayField.Cameras];
        var floats = new (float X, float Y, float Z)[SprayField.Cameras];
        var fogs = new[] { new WaveFog { Mode = WaveFog.Linear, Start = 20, End = 180 }, new WaveFog { Mode = WaveFog.Exponential, Density = 0.01 } };
        int other = 0, two = 0;
        double awayMost = 0, alphaMost = 0;
        for (int n = 0; n < 1000; n++)
        {
            for (int i = 0; i < eyes.Length; i++)
            {
                floats[i] = (Spot(), (float)(2 + 20 * draw.NextDouble()), Spot());
                eyes[i] = new V3(floats[i].X, floats[i].Y, floats[i].Z);
            }
            float x = Spot(), y = (float)(10 * draw.NextDouble()), z = Spot();
            var one = new Puff
            {
                Age = draw.NextDouble(), Life = 1.2, Size = 0.5 + 3 * draw.NextDouble(), Strength = 0.1 + 0.2 * draw.NextDouble(), Grow = 1.5,
            };
            float away = float.MaxValue;
            int before = 0;
            for (int i = 0; i < eyes.Length; i++)
            {
                float dx = x - floats[i].X, dy = y - floats[i].Y, dz = z - floats[i].Z, d = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (d >= away) continue;
                away = d;
                before = i;
            }
            SprayField.Look(one, away, out _, out double was);
            was *= fogs[before].Factor(away);
            int after = SprayField.Nearest(eyes, eyes.Length, new V3(x, y, z), out double far);
            SprayField.Look(one, far, out _, out double now);
            now *= fogs[after].Factor(far);
            if (after != before) other++;
            if (after == 1) two++;
            awayMost = Math.Max(awayMost, Math.Abs(far - away));
            alphaMost = Math.Max(alphaMost, Math.Abs(now - was));
        }
        check("B565 spray's nearest camera, distance and alpha are as before the eyes were kept a frame",
              other == 0 && two > 200 && two < 800 && awayMost < 1e-3 && alphaMost < 1e-4,
              $"1000 puffs, 2 cameras: {other} other camera, {two} nearest the second; distance off {awayMost:E1} m, alpha {alphaMost:E1}");
    }
}
