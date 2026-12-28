using System;
using Disasters.Weather;
using V3 = Disasters.Weather.V3;

namespace DisastersTests.Weather;

/// <summary>The surge in the sea everything asks, and in the drawn one: B920 on.</summary>
internal static class SurgeSeaTests
{
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        SeaDepth.Load();
        if (SeaDepth.Error != null)
        {
            _check("B920 the bed map is there to run over", false, SeaDepth.Error);
            return;
        }
        AsBefore();
        Drawn921();
        HandOver();
        Carried937();
        Spray938();
        Swims945();
        BoatRollTests.Run(_check, Order(Low), Low);
        Calm();
        CurrentTests.Run(_check, Order(Low));
        Calm();
    }

    // One upright person, five parts as one, standing or knocked down on the ground, as scratch/disasters/tsunami/speed/SpeedLook.cs
    // has it: the push of SeaPeople on a body at the hip.
    private static void Swims945()
    {
        const double step = 0.02;
        var surge = Order(Low);
        // The game's gravity, and the earth's, which the limits were first asked with.
        foreach (var (name, x, z, gravity) in new[]
                 {
                     ("open sea", 0.0, -1200.0, 19.62), ("street", -283.6, -212.5, 19.62), ("open sea", 0.0, -1200.0, 9.81), ("street", -283.6, -212.5, 9.81),
                 })
        {
            double arrives = surge.Arrival(x, z), y = Math.Max(surge.Ground.At(x, z) + 0.5, -1.7), px = x, pz = z;
            double deepest = 0, under = 0, afloat = -1;
            var speed = new V3(0, 0, 0);
            bool hit = false;
            for (double t = arrives - 1; t < arrives + 60; t += step)
            {
                var p = surge.At(px, pz, t, Low);
                double share = PeopleRules.Share(p.Y, y, 0.5);
                if (share > 0)
                {
                    bool front = surge.InFront(px, pz, t);
                    double bed = surge.Ground.At(px, pz), rise = p.Uy + speed.X * p.Gx + speed.Z * p.Gz + PeopleRules.Surfaces(front, bed, p.Y - y);
                    var push = PeopleRules.Push(share, new V3(p.Ux, 0, p.Uz), rise, speed, gravity, PeopleRules.Most(front, bed),
                                                PeopleRules.Hold(front, bed));
                    speed += push * step;
                }
                speed = new V3(speed.X, speed.Y - gravity * step, speed.Z);
                px += speed.X * step;
                y += speed.Y * step;
                pz += speed.Z * step;
                double ground = surge.Ground.At(px, pz);
                if (y < ground + 0.3)
                {
                    y = ground + 0.3;
                    if (speed.Y < 0) speed = new V3(speed.X, 0, speed.Z);
                }
                hit |= t > arrives + 0.1 && p.Y > ground + 0.8;
                if (!hit) continue;
                deepest = Math.Max(deepest, p.Y - y);
                if (p.Y - y > 1)
                {
                    under += step;
                    afloat = -1;
                }
                else if (afloat < 0) afloat = t - arrives;
            }
            bool sea = name == "open sea";
            _check($"B945 nobody is left deep under by the front, {name}, gravity {gravity}",
                   hit && (sea ? deepest <= 19 && under <= 10 : deepest <= 6 && afloat >= 0 && afloat <= 3),
                   $"{deepest:F1} m under at most, {under:F1} s over 1 m under, up for good after {afloat:F1} s");
        }
        Calm();
    }

    private const double Side = 195, Top = 50, Low = -1.5;

    // A surge of the city's size with its maps made, over a stormy sea.
    private static Surge Order(double level)
    {
        WaveField.Set(12, 1);
        Sea.SetLevel(level);
        Sea.SurgeBuild(Sea.SurgeOrder(), Side, Top);
        return Sea.Built;
    }

    private static void Calm()
    {
        Sea.SurgeDrop();
        Level(Sea.Flat);
        WaveField.Set(0, 1);
    }

    private static void Drawn921()
    {
        var surge = Order(Low);
        ShoreMap.Build(Sea.Flat);
        var sheet = new WaveSheet();
        var random = new Random(921);
        int places = 0, fronts = 0, centres = 0;
        double worst = 0, lifted = 0;
        const double now = 500;
        while (places < 500 && centres < 4000)
        {
            double cx = -600 + 1200 * random.NextDouble(), cz = -900 + 900 * random.NextDouble();
            double s = surge.Arrival(cx, cz) + 8 * random.NextDouble();
            centres++;
            if (s > surge.Covered || !surge.InFront(cx, cz, s)) continue;
            Sea.SurgeTime(s, 1, now);
            var look = new WaveLook
            {
                H = 12, Foam = 1, Dark = 1, Dt = 0.03, Focal = 935, Level = Sea.Level, Surge = Sea.Surging, Eye = new V3(cx, 80, cz),
            };
            WaveGrid.Fill(sheet, WaveField.Shape, cx, cz, now, look);
            for (int n = 0, taken = 0; n < 400 && taken < 25; n++)
            {
                int k = random.Next(WaveGrid.NearPoints);
                if (WaveGrid.StepOf(k) != WaveGrid.Cell || sheet.Hidden[k]) continue;
                double x = sheet.Wx[k], z = sheet.Wz[k];
                Sea.At(x, z, now, null, out var water);
                worst = Math.Max(worst, Math.Abs(sheet.Positions[k * 3 + 1] - water.Y));
                lifted = Math.Max(lifted, Sea.LevelAt(x, z, now) - Sea.Level);
                if (surge.InFront(x, z, s)) fronts++;
                taken++;
                places++;
            }
        }
        _check("B921 the drawn sea is where Sea.At has it, during a front", places >= 500 && fronts > 100 && worst <= 0.05,
               $"{places} places, {fronts} in the front, lifted up to {lifted:F1} m, off by {worst:F4} m at most");

        // And the strip, where its lip is nothing.
        var strip = new WaveStrip();
        int rows = 0, faces = 0;
        double off = 0;
        for (int tries = 0; rows < 500 && tries < 4000; tries++)
        {
            double cx = -600 + 1200 * random.NextDouble(), cz = -900 + 900 * random.NextDouble();
            double s = surge.Arrival(cx, cz) + 8 * random.NextDouble();
            if (s > surge.Covered) continue;
            Sea.SurgeTime(s, 1, now);
            var look = new WaveLook { Level = Sea.Level, Surge = Sea.Surging, Eye = new V3(cx, 80, cz), People = new[] { new V3(cx, 80, cz) }, PeopleCount = 1 };
            WaveFront.Fill(strip, WaveField.Shape, cx, cz, now, look);
            for (int n = 0, taken = 0; n < 200 && taken < 25 && strip.Count > 0; n++)
            {
                int c = random.Next(strip.Count), j = random.Next(WaveFront.Stride), r = j - WaveFront.Apron;
                if (r >= 0 && strip.Free[c] > 0) continue;
                // The fading rows are drawn over the sheet on purpose, and the sheet is exact there.
                if (r > WaveFront.Solid - 2) continue;
                // Only near the player: from 120 m on the strip leaves the formula for a clean outline, on purpose.
                if (Math.Pow(strip.Line.X[c] - cx, 2) + Math.Pow(strip.Line.Z[c] - cz, 2) > 120 * 120) continue;
                int k = (c * WaveFront.Stride + j) * 3;
                double x = cx + strip.Positions[k], z = cz + strip.Positions[k + 2];
                Sea.At(x, z, now, null, out var water);
                off = Math.Max(off, Math.Abs(strip.Positions[k + 1] - (Sea.Level + water.Y)));
                if (surge.InFront(x, z, s)) faces++;
                taken++;
                rows++;
            }
        }
        _check("B921 and the strip is, where its lip is nothing", rows >= 500 && faces > 100 && off <= 0.05,
               $"{rows} places, {faces} in the front, off by {off:F4} m at most");
        Calm();
    }

    // The spray off the front, from a real strip, for two cameras by the beach and the street.
    private static void Spray938()
    {
        const double now = 500;
        var surge = Order(Low);
        var strip = new WaveStrip();
        var edges = new[] { new FrontEdge(), new FrontEdge() };
        var field = new SprayField(938);
        var places = new[] { (60.0, -425.0), (-283.6, -212.5), (60.0, -785.0) };
        int most = 0, under = 0, odd = 0, seen = 0;
        foreach (var (x, z) in places)
        {
            double s = surge.Arrival(x, z) - 1;
            var eyes = new[] { new V3(x, 40, z), new V3(x + 30, 40, z) };
            field.Clear();
            for (int frame = 0; frame < 180; frame++)
            {
                double at = s + frame / 60.0;
                Sea.SurgeTime(at, 1, now);
                if (frame % 6 == 0)
                {
                    var look = new WaveLook { Level = Sea.Level, Surge = Sea.Surging, Eye = eyes[0] };
                    WaveFront.Fill(strip, WaveField.Shape, x, z, now, look);
                    foreach (var edge in edges) edge.Take(strip);
                }
                field.Move(1 / 60.0);
                field.Front(edges, eyes, 2, (px, pz) => surge.Front(px, pz, at, out _, out _, out double pace, out _, out _) ? pace : 0,
                            (px, pz) => Sea.Ground(px, pz));
                most = Math.Max(most, field.Count(SprayField.Fronts));
                foreach (var puff in field.Puffs)
                {
                    if (!puff.Alive) continue;
                    seen++;
                    if (double.IsNaN(puff.Place.X + puff.Place.Y + puff.Place.Z + puff.Velocity.Length + puff.Size)) odd++;
                    if (puff.Age == 0 && puff.Place.Y < Sea.Ground(puff.Place.X, puff.Place.Z) - 1e-6) under++;
                }
            }
        }
        _check("B938 the front's spray is never over its share, none starts under the ground, none is NaN",
               most > 20 && most <= SprayField.FrontMost && under == 0 && odd == 0,
               $"{most} at most, {under} under the ground, {odd} NaN, {seen} looks at puffs");
        Calm();
    }

    // A point boat: carried in the front as the boats are, else floating by their own lift on the spot.
    private static void Carried937()
    {
        const double gravity = 19.62, draft = 1, now = 500;
        var surge = Order(Low);
        foreach (var (name, x, z) in new[] { ("deep sea", 60.0, -900.0), ("beach", 60.0, -425.0), ("street", -283.6, -212.5) })
            foreach (var (step, upY) in new[] { (0.02, 1.0), (0.05, 1.0), (0.02, 0.0), (0.05, 0.0) })
            {
                double ground = Sea.Ground(x, z), arrives = surge.Arrival(x, z), from = arrives - 5;
                Sea.SurgeTime(from, 1, now);
                double y = Math.Max(ground, Sea.Surface(x, z, now)), vy = 0, off = 0, own = 0, passed = double.NaN;
                bool afloat = false;
                int carried = 0;
                for (double t = now; t < now + 40; t += step)
                {
                    Sea.At(x, z, t, null, out var water);
                    double surface = Sea.Level + water.Y, s = from + t - now;
                    if (surge.Front(x, z, s, out double dx, out double dz, out double pace, out _, out _)
                        && surface + 0.2 >= y - BoatRules.CarryReach(3, upY))
                    {
                        vy = BoatRules.Carry(new V3(0, vy, 0), y, surface, 0.2, water, dx, dz, pace).Y;
                        carried++;
                    }
                    else vy += 4 * BoatRules.Lift(surface - y, draft, vy, water.Uy, gravity) * step;
                    vy -= gravity * step;
                    y += vy * step;
                    if (y < ground)
                    {
                        y = ground;
                        vy = 0;
                    }
                    surge.Read(x, z, s + step, Sea.Level, out _, out double q, out _, out _, out _);
                    Sea.At(x, z, t + step, null, out water);
                    surface = Sea.Level + water.Y;
                    afloat |= surface > ground + 0.5 && y >= surface - 0.5;
                    if (double.IsNaN(passed) && q > 75) passed = t;
                    if (afloat) off = Math.Max(off, Math.Abs(y - surface));
                    if (t >= passed + 1 && t < passed + 4) own = Math.Max(own, Math.Abs(vy - water.Uy));
                }
                _check($"B937 a boat rides the front, {name}, steps of {step} s{(upY < 1 ? ", on its side" : "")}",
                       afloat && carried > 0 && off <= 1 && !double.IsNaN(passed) && own <= 2,
                       $"{carried} steps carried, {off:F2} m off the surface at most, {own:F2} m/s of its own after it, ground {ground:F1}");
            }
        Calm();
    }

    private static void HandOver()
    {
        const double step = 0.5, seconds = 12, now = 500;
        var surge = Order(Low);
        double begins = surge.Covered;
        Sea.SurgeTime(begins, 1, now);
        var random = new Random(922);
        var places = new System.Collections.Generic.List<(double X, double Z)>();
        while (places.Count < 6000)
        {
            // Half in the city and round it, half anywhere the sea is drawn.
            bool near = places.Count % 2 == 0;
            double x = near ? -600 + 1200 * random.NextDouble() : -2500 + 5000 * random.NextDouble();
            double z = near ? -700 + 900 * random.NextDouble() : -2500 + 5000 * random.NextDouble();
            if (Sea.LevelAt(x, z, now) > Sea.Ground(x, z)) places.Add((x, z));
        }
        var before = new double[places.Count];
        var moved = new double[places.Count];
        // The same with the waterline map left at the flat sea's: what moves without its switch to the top.
        var unswitched = new double[places.Count];
        for (double done = 0; done <= seconds + 1e-9; done += step)
        {
            double t = now + done;
            // What would be there had the hand-over not begun.
            Sea.SurgeDrop();
            Order(Low);
            Sea.SurgeTime(begins + done, 1, t);
            ShoreMap.Build(Sea.ShoreLevel);
            for (int n = 0; n < places.Count; n++)
            {
                Sea.At(places[n].X, places[n].Z, t, null, out var water);
                before[n] = Sea.Level + water.Y;
            }
            double level = Low + (Top - Low) * SurgeMap.Smooth(0, seconds, done);
            Sea.SetLevel(level);
            // The last step is the switch: the level is the top, and stands in the surge's place.
            if (done >= seconds) Sea.SurgeEnd(0);
            ShoreMap.Build(Sea.ShoreLevel);
            for (int n = 0; n < places.Count; n++)
            {
                Sea.At(places[n].X, places[n].Z, t, null, out var water);
                moved[n] = Math.Max(moved[n], Math.Abs(Sea.Level + water.Y - before[n]));
            }
            ShoreMap.Build(Sea.Flat);
            for (int n = 0; n < places.Count; n++)
            {
                Sea.At(places[n].X, places[n].Z, t, null, out var water);
                unswitched[n] = Math.Max(unswitched[n], Math.Abs(Sea.Level + water.Y - before[n]));
            }
        }
        int over = 0, passed = 0, passedOver = 0, unreached = 0, beyond = 0, switched = 0;
        double worst = 0, settled = 0, most = 0;
        for (int n = 0; n < places.Count; n++)
        {
            double since = begins - surge.Arrival(places[n].X, places[n].Z);
            // Beyond the map's rim the sea the front hasn't reached rises with the level: nobody is there.
            bool outside = Math.Abs(places[n].X) > 1450 || Math.Abs(places[n].Z) > 1450;
            if (outside)
            {
                if (moved[n] > 0.1) beyond++;
            }
            else
            {
                worst = Math.Max(worst, moved[n]);
                // Up to 0.3 m where only the waterline map's switch moves it.
                if (moved[n] > 0.1 && moved[n] <= 0.3 && unswitched[n] <= 0.1) { switched++; most = Math.Max(most, moved[n]); }
                else if (moved[n] > 0.1) over++;
            }
            if (since < 0) unreached++;
            if (since < 30) continue;
            passed++;
            settled = Math.Max(settled, moved[n]);
            if (moved[n] > 0.1) passedOver++;
        }
        _check("B922 over the hand-over no wet place inside the rim moves over 0.1 m, or 0.3 m by the waterline map alone", over == 0,
               $"{over} of {places.Count} do, {switched} more by the waterline map up to {most:F2} m, {worst:F2} m at most inside the rim ({beyond} beyond it); {unreached} not reached yet as it begins; " +
               $"where the front passed 30 s before: {passedOver} of {passed}, {settled:F2} m at most");

        // Then the waves come back over High, smoothly, and nothing of the surge is left.
        double first = Sea.Surging.Hush, last = first, biggest = 0;
        bool down = true;
        int steps = 0;
        for (; Sea.Surging != null && steps < 2000; steps++)
        {
            Sea.SurgeStep(0.02);
            double hush = Sea.Surging?.Hush ?? 0;
            down &= hush <= last;
            biggest = Math.Max(biggest, last - hush);
            last = hush;
        }
        _check("B922 the calm then lifts smoothly over 20 s", first == 1 && down && biggest < 0.002 && Math.Abs(steps * 0.02 - Sea.HushTime) < 0.1,
               $"from {first} in {steps * 0.02:F2} s, {biggest:F4} a step at most");
        Calm();
    }

    // The bits of the sea without a surge, as taken before the surge was put into it. A change of the storm's waves on purpose
    // gives new numbers.
    private const ulong Answers = 0x5B08FA8FD2A541AA, Picture = 0xB1ADA44791E9B0DF;

    private static void AsBefore()
    {
        ulong answers = Without(), picture = Drawn();
        _check("B920 without a surge the sea answers with the same bits as before", answers == Answers, $"0x{answers:X16}");
        _check("B920 and is drawn with them", picture == Picture, $"0x{picture:X16}");
    }

    private static void Add(ref ulong hash, double v) => hash = (hash ^ (ulong)BitConverter.DoubleToInt64Bits(v)) * 0x100000001b3UL;

    private static void Level(double level)
    {
        Sea.SetLevel(level);
        ShoreMap.Build(level);
    }

    // At, Surface, Depth, Met and the storm's own height, over sea, beach and city at the flat level and two raised ones.
    private static ulong Without()
    {
        ulong hash = 0xcbf29ce484222325UL;
        WaveField.Set(12, 1);
        foreach (double level in new[] { Sea.Flat, 11.5, 45, -1.5 })
        {
            Level(level);
            var random = new Random(920);
            for (int n = 0; n < 4000; n++)
            {
                double x = -900 + 1800 * random.NextDouble(), z = -900 + 1100 * random.NextDouble(), t = 100 * random.NextDouble();
                Sea.At(x, z, t, null, out var p);
                foreach (double v in new[] { p.Y, p.Gx, p.Gz, p.Ux, p.Uy, p.Uz, p.White, Sea.Surface(x, z, t), Sea.Depth(x, z),
                                             Sea.Met(x, z, t, true), Sea.Met(x, z, t, false), WaveField.Height(x, z, t) })
                    Add(ref hash, v);
            }
        }
        Level(Sea.Flat);
        WaveField.Set(0, 1);
        return hash;
    }

    private static ulong Drawn()
    {
        ulong hash = 0xcbf29ce484222325UL;
        var sea = new SeaShape(12, 1);
        foreach (double level in new[] { 0.0, 11.5, 45 })
        {
            Level(level > 0 ? level : Sea.Flat);
            var sheet = new WaveSheet();
            var look = new WaveLook { H = 12, Foam = 1, Ripples = 1, Dark = 1, Dt = 0.03, Focal = 935, Level = level, Eye = new V3(160, 8, -745) };
            WaveGrid.Fill(sheet, sea, 160, -745, 37.2, look);
            foreach (float v in sheet.Positions) Add(ref hash, v);
            foreach (float v in sheet.Normals) Add(ref hash, v);
            foreach (byte v in sheet.Colours) Add(ref hash, v);
            foreach (byte v in sheet.White) Add(ref hash, v);
        }
        Level(Sea.Flat);
        return hash;
    }
}
