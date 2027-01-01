using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Disasters.Water;
using Disasters.Weather;
using V3 = Disasters.V3;

namespace DisastersTests.Weather
{
    /// <summary>The sea's big waves over flooded land (plan-land-waves.md), without the game.</summary>
    internal static class LandWaveTests
    {
        private static Action<string, bool, string> _check;
        // Plan section 1: wide road, narrow street, square, village road, farm field, the pier beach.
        private static readonly (string Name, double X, double Z)[] Places =
        {
            ("wide road", 28, -292), ("narrow street", -108, -139), ("square", -157, -225), ("village road", 470, -1),
            ("farm", 785, 545), ("beach", 1340, 545),
        };
        private static readonly double[] Levels = { 44, 48.4, 59 };

        internal static void Run(Action<string, bool, string> check)
        {
            _check = check;
            var crests = Table();
            Grows(crests);
            Seam();
            Drowned();
            Bed();
            Houses();
            Flow();
            Slopes();
            Tossed();
            White();
            Dry();
            Cost();
            Surge();
            Sea.SetLevel(Sea.Flat);
            ShoreMap.Build(Sea.Flat);
        }

        private static void Raise(double level)
        {
            Sea.SetLevel(level);
            ShoreMap.Build(level);
        }

        // Section 1's new column: the highest crest and deepest trough in 300 s at 16 m. NaN: dry.
        private static double[,] Table()
        {
            var crests = new double[Places.Length, Levels.Length];
            double n = double.NaN;
            double[][] top =
            {
                new[] { 3.0, 7.5, 12.2 }, new[] { 4.0, 6.1, 8.5 }, new[] { 4.4, 7.0, 9.3 }, new[] { 5.8, 7.7, 11.9 },
                new[] { n, n, 3.8 }, new[] { 13.0, 13, 13 },
            };
            double[][] bottom =
            {
                new[] { -1.9, -3.7, -7.0 }, new[] { -2.4, -4.1, -6.3 }, new[] { -2.5, -4.2, -6.4 }, new[] { -3.8, -4.9, -7.6 },
                new[] { n, n, -2.3 }, new[] { -10.0, -10, -10 },
            };
            var sea = new SeaShape(16, 1);
            var wrong = new List<string>();
            var got = new List<string>();
            for (int l = 0; l < Levels.Length; l++)
            {
                Raise(Levels[l]);
                for (int i = 0; i < Places.Length; i++)
                {
                    var (name, x, z) = Places[i];
                    SeaDepth.Shore(x, z, Levels[l], out var place);
                    double most = 0, least = 0;
                    for (double t = 0; t < 300; t += 0.2)
                    {
                        double y = sea.HeightAt(x, z, t, place);
                        most = Math.Max(most, y);
                        least = Math.Min(least, y);
                    }
                    crests[i, l] = place.Depth > 0.05 ? most : double.NaN;
                    if (double.IsNaN(top[i][l]))
                    {
                        if (place.Depth > 0.05) wrong.Add($"{name} at {Levels[l]} is wet, {place.Depth:F1} m");
                        continue;
                    }
                    got.Add($"{name} {Levels[l]}: {most:F1}/{least:F1}");
                    if (Math.Abs(most / top[i][l] - 1) > 0.1 || Math.Abs(least / bottom[i][l] - 1) > 0.1)
                        wrong.Add($"{name} {Levels[l]}: {most:F2}/{least:F2} for {top[i][l]}/{bottom[i][l]}");
                }
            }
            _check("B605 the waves' highest crest and trough at the plan's places match its table within 10 %", wrong.Count == 0,
                   string.Join("; ", wrong) + " | got " + string.Join("; ", got));
            return crests;
        }

        private static void Grows(double[,] c)
        {
            var wrong = new List<string>();
            var said = new List<string>();
            for (int i = 0; i < 4; i++)
            {
                said.Add($"{Places[i].Name} {c[i, 0]:F1} {c[i, 1]:F1} {c[i, 2]:F1}");
                for (int l = 1; l < 3; l++)
                    if (!(c[i, l] >= (i == 1 || i == 2 ? 1.3 : 1) * c[i, l - 1])) wrong.Add($"{Places[i].Name} step {l}: {c[i, l] / c[i, l - 1]:F2}");
            }
            if (!double.IsNaN(c[4, 0]) || !double.IsNaN(c[4, 1]) || double.IsNaN(c[4, 2])) wrong.Add("the farm is not wet in the big flood alone");
            _check("B764 the highest crest grows from the small to the medium to the big flood, x 1.3 a step in the narrow street and square",
                   wrong.Count == 0, string.Join("; ", wrong) + " | " + string.Join("; ", said));
        }

        private static ShorePoint Made(double depth, double open, double swell = 0.8, double level = 44) => new ShorePoint
        {
            Depth = depth, Open = open, Off = 0, Way = 40, Reach = 0.7, Wz = 1, Ways = true, Level = level, Swell = swell,
        };

        private static void Seam()
        {
            var sea = new SeaShape(16, 1);
            var rnd = new Random(21);
            double step = 0;
            int lines = 0, points = 0, walls = 0;
            foreach (double level in Levels)
            {
                Raise(level);
                int here = 0;
                while (here < 34)
                {
                    // From today's sea, straight on for 300 m, ending well inland.
                    double x = rnd.NextDouble() * 2400 - 1200, z = rnd.NextDouble() * 2400 - 1200, a = rnd.NextDouble() * 2 * Math.PI;
                    double ex = x + 300 * Math.Sin(a), ez = z + 300 * Math.Cos(a);
                    if (SeaDepth.Open(x, z, level) < 1 || !(SeaDepth.At(x, z, level) > 0) || SeaDepth.Open(ex, ez, level) > 0.5) continue;
                    here++;
                    lines++;
                    double t = rnd.NextDouble() * 500;
                    double last = double.NaN;
                    bool lastHouse = false;
                    double lastDepth = 0;
                    for (int k = 0; k <= 1200; k++)
                    {
                        double px = x + 0.25 * k * Math.Sin(a), pz = z + 0.25 * k * Math.Cos(a);
                        SeaDepth.Shore(px, pz, level, out var place);
                        double y = sea.HeightAt(px, pz, t, place);
                        bool house = place.House > 0.2;
                        // Water over ground alone: a run-up's foot on a steep bank is B603's.
                        if (!(place.Depth > 0.05)) y = double.NaN;
                        // Where the ground itself steps by 0.25 m in 0.25 m, steeper than 45 degrees, a wall or a bank, the depth's cap steps with it.
                        if (!double.IsNaN(last) && !double.IsNaN(y) && Math.Abs(place.Depth - lastDepth) > 0.25) walls++;
                        else if (!double.IsNaN(last) && !double.IsNaN(y) && !house && !lastHouse)
                        {
                            step = Math.Max(step, Math.Abs(y - last));
                            points++;
                        }
                        last = y;
                        lastHouse = house;
                        lastDepth = place.Depth;
                    }
                }
            }
            var crest = new List<double>();
            foreach (double open in new[] { 0.95, 0.8, 0.65 })
            {
                double most = 0;
                for (double t = 0; t < 300; t += 0.1) most = Math.Max(most, sea.HeightAt(0, 0, t, Made(8, open)));
                crest.Add(most);
            }
            double off = Math.Abs(crest[1] / ((crest[0] + crest[2]) / 2) - 1);
            _check("B762 no seam from today's sea over the land: 0.25 m apart never over 0.6 m outside houses, and no dip where the two mix",
                   step <= 0.6 && off < 0.25 && points > 50000,
                   $"most step {step:F2} m at {points} points of {lines} lines, {walls} walls left out; crests at open 0.95/0.8/0.65: {crest[0]:F1} {crest[1]:F1} {crest[2]:F1}, off {off:P0}");
        }

        private static void Drowned()
        {
            var sea = new SeaShape(16, 1);
            Raise(59);
            var rnd = new Random(22);
            int places = 0, moments = 0, far = 0;
            double worst = 0;
            for (int i = 0; i < 4000000 && places < 100; i++)
            {
                double x = rnd.NextDouble() * 2400 - 1200, z = rnd.NextDouble() * 2400 - 1200;
                SeaDepth.Shore(x, z, 59, out var place);
                if (place.Open > 0.26 || place.Depth <= 18 || place.House > 0.2) continue;
                if (place.Swell + (1 - place.Swell) * SeaShape.Smooth(-2, 3, 59 - place.Shade) <= 0.95) continue;
                places++;
                for (double t = 0; t < 60; t += 0.2)
                {
                    double open = sea.HeightAt(x, z, t, 1000);
                    if (open <= 3) continue;
                    moments++;
                    double off = Math.Abs(sea.HeightAt(x, z, t, place) / open - 1);
                    worst = Math.Max(worst, off);
                    if (off > 0.15) far++;
                }
            }
            _check("B763 deep over drowned land the crests are the open sea's within 30 %", places >= 100 && moments > 1000 && worst <= 0.30,
                   $"worst {worst:P0}; {far} of {moments} moments past 15 %, {places} places");
        }

        private static void Bed()
        {
            var sea = new SeaShape(16, 1);
            var rnd = new Random(23);
            int bare = 0, bad = 0, deep = 0;
            foreach (double level in Levels)
            {
                Raise(level);
                for (int i = 0; i < 3000; i++)
                {
                    double x = rnd.NextDouble() * 2400 - 1200, z = rnd.NextDouble() * 2400 - 1200;
                    // The map's rim and past it too.
                    if (i % 20 == 0) x = i % 40 == 0 ? 1500 : -1502;
                    SeaDepth.Shore(x, z, level, out var place);
                    for (double t = 0; t < 60; t += 1.7)
                    {
                        sea.At(x, z, t, place, null, out var p);
                        if (!double.IsFinite(p.Y + p.Gx + p.Gz + p.Ux + p.Uy + p.Uz)) bad++;
                        if (place.Depth > 3) { deep++; if (p.Y <= -place.Depth) bare++; }
                    }
                }
                foreach (double d in new[] { 0, 0.05, 0.051, 3.1 })
                    for (double t = 0; t < 60; t += 0.3)
                    {
                        sea.At(3, 7, t, Made(d, 0.25, 0.8, level), null, out var p);
                        if (!double.IsFinite(p.Y + p.Gx + p.Gz + p.Ux + p.Uy + p.Uz)) bad++;
                        if (d > 3 && p.Y <= -d) bare++;
                    }
            }
            _check("B765 a trough never bares ground more than 3 m under water, and every number is finite", bare == 0 && bad == 0 && deep > 10000,
                   $"{bare} bare, {bad} not finite, {deep} deep moments");
        }

        private static void Houses()
        {
            var sea = new SeaShape(16, 1);
            double inside = 0, apart = 0, rise = 0;
            double openRise = 0;
            int over = 0;
            foreach (double d in new[] { 2.0, 4, 8, 18 })
            {
                var street = Made(d, 0.25);
                double crest = 0, big = 0, small = Tuning.WaveStreetHigh;
                for (double t = 0; t < 300; t += 0.1) crest = Math.Max(crest, sea.HeightAt(5, 9, t, street));
                // The big wave alone: the small ones of the street ride on it and a house damps them by 0.6.
                Tuning.WaveStreetHigh = 0;
                for (double t = 0; t < 300; t += 0.1) big = Math.Max(big, sea.HeightAt(5, 9, t, street));
                Tuning.WaveStreetHigh = small;
                var high = street;
                high.House = 1;
                high.Top = high.Level + crest + 2;
                var low = street;
                low.House = 1;
                low.Top = low.Level + big - 1.5;
                for (double t = 0; t < 300; t += 0.1)
                {
                    sea.At(5, 9, t, high, null, out var a);
                    sea.At(5, 9, t, low, null, out var b);
                    sea.At(5, 9, t, street, null, out var s);
                    inside = Math.Max(inside, Math.Abs(a.Y));
                    rise = Math.Max(rise, Math.Max(Math.Abs(a.Uy), Math.Abs(b.Uy)));
                    // Where the big wave stands a metre and more over the roof.
                    Tuning.WaveStreetHigh = 0;
                    double wave = sea.HeightAt(5, 9, t, street);
                    if (wave >= big - 0.5)
                    {
                        over++;
                        apart = Math.Max(apart, Math.Abs(sea.HeightAt(5, 9, t, low) - wave));
                    }
                    Tuning.WaveStreetHigh = small;
                }
            }
            var rnd = new Random(24);
            foreach (double level in Levels)
            {
                Raise(level);
                for (int i = 0; i < 4000; i++)
                {
                    double x = rnd.NextDouble() * 500 - 450, z = rnd.NextDouble() * 500 - 480;
                    SeaDepth.Shore(x, z, level, out var place);
                    for (double t = 0; t < 30; t += 0.9)
                    {
                        sea.At(x, z, t, place, null, out var p);
                        rise = Math.Max(rise, Math.Abs(p.Uy));
                        sea.At(x, z, t, 1000, null, out var o);
                        openRise = Math.Max(openRise, Math.Abs(o.Uy));
                    }
                }
            }
            _check("B766 a house with its roof 2 m over the crests stays calm inside, one with its roof 1.5 m under fills with the street's water, no faster rise than the open sea's",
                   inside < 0.40 && apart <= 0.5 && over > 20 && rise <= openRise,
                   $"inside {inside:F3} m, over the roof {apart:F2} m from the street at {over} moments, fastest rise {rise:F1} m/s against {openRise:F1} at sea");
        }

        private static void Flow()
        {
            var sea = new SeaShape(16, 1);
            var rnd = new Random(25);
            double past = 0;
            int places = 0, crests = 0, north = 0;
            foreach (double level in Levels)
            {
                Raise(level);
                int here = 0;
                for (int i = 0; i < 1000000 && here < 300; i++)
                {
                    double x = rnd.NextDouble() * 500 - 450, z = rnd.NextDouble() * 500 - 480;
                    SeaDepth.Shore(x, z, level, out var place);
                    // Today's sea's share is nothing here.
                    if (place.Open > 0.6 || place.Depth < 1) continue;
                    here++;
                    places++;
                    double fast = Math.Min(6, Math.Max(3, 1.5 * Math.Sqrt(place.Depth)));
                    for (double t = 0; t < 60; t += 0.3)
                    {
                        sea.At(x, z, t, place, null, out var p);
                        past = Math.Max(past, Math.Sqrt(p.Ux * p.Ux + p.Uz * p.Uz) - fast);
                        if (place.House < 0.2 && p.Y > 2)
                        {
                            crests++;
                            if (p.Uz > 0) north++;
                        }
                    }
                }
            }
            _check("B767 over land the water is never faster than its limit, and on a crest it runs the way the wave does",
                   past <= 1e-9 && crests > 1000 && north >= 0.9 * crests,
                   $"over by {past:E1} m/s at {places} places; north on {north} of {crests} crest moments");
        }

        private static void Slopes()
        {
            var sea = new SeaShape(16, 1);
            var rnd = new Random(26);
            double rise = 0, gx = 0, gz = 0;
            const double h = 0.02, m = 0.05;
            foreach (double d in new[] { 1.0, 2, 4, 8, 18 })
                for (int i = 0; i < 2000; i++)
                {
                    double x = rnd.NextDouble() * 500 - 250, z = rnd.NextDouble() * 500 - 250, t = rnd.NextDouble() * 500;
                    ShorePoint At(double px, double pz)
                    {
                        var s = Made(d, 0.25);
                        s.Wx = 0.6;
                        s.Wz = 0.8;
                        s.Way = 0.6 * px + 0.8 * pz;
                        return s;
                    }
                    sea.At(x, z, t, At(x, z), null, out var p);
                    double dt = (sea.HeightAt(x, z, t + h / 2, At(x, z)) - sea.HeightAt(x, z, t - h / 2, At(x, z))) / h;
                    double dx = (sea.HeightAt(x + m, z, t, At(x + m, z)) - sea.HeightAt(x - m, z, t, At(x - m, z))) / (2 * m);
                    double dz = (sea.HeightAt(x, z + m, t, At(x, z + m)) - sea.HeightAt(x, z - m, t, At(x, z - m))) / (2 * m);
                    rise = Math.Max(rise, Math.Abs(dt - p.Uy));
                    gx = Math.Max(gx, Math.Abs(dx - p.Gx));
                    gz = Math.Max(gz, Math.Abs(dz - p.Gz));
                }
            _check("B768 over flat flooded land the rising speed and the slopes are the height's own change",
                   rise < 0.5 && gx < 0.05 && gz < 0.05, $"rise off by {rise:F3} m/s, slopes by {gx:F3} and {gz:F3}");
        }

        private const double G = 19.62, Step = 0.02;

        // A crate or a car in the sea, on a floor that pushes its eight corners: flood/slice5's sim.
        private sealed class Body
        {
            internal Floating F;
            internal V3 At, V, W, I, Size;
            internal Q R = Q.Identity;
            internal double Share, Fastest, Out, Foot;
            internal SeaShape Sea1;
            internal double Level, Floor;

            private ModSea.Meeting Meet(V3 m, double t, double vz)
            {
                SeaDepth.Shore(m.X, m.Z, Level, out var place);
                Sea1.At(m.X, m.Z, t, place, null, out var w);
                double s = Level + w.Y;
                return new ModSea.Meeting { Surface = s, Gx = w.Gx, Gz = w.Gz, Uy = w.Uy,
                                            Flow = BoatRules.Flow(w, s - m.Y, Sea1.Height, Sea1.CrestSpeed, vz) };
            }

            internal void Put(double x, double z, double t) => At = new V3(x, Meet(new V3(x, Level, z), t, 0).Surface - F.Middle.Y, z);

            internal void Move(double t, V3 drift)
            {
                var mid = At + R.Rotate(F.Middle);
                var sea = Meet(mid, t, V.Z);
                var p = FloatRules.Step(F, At, R, V, W, sea, drift, G, t);
                Share = p.Share;
                V3 f = p.Force + new V3(0, -F.Mass * G, 0), q = p.Torque;
                for (int i = 0; i < 8; i++)
                {
                    var l = F.Middle + new V3((i & 1) == 0 ? -Size.X / 2 : Size.X / 2, (i & 2) == 0 ? -Size.Y / 2 - Foot : Size.Y / 2,
                                              (i & 4) == 0 ? -Size.Z / 2 : Size.Z / 2);
                    var a = R.Rotate(l);
                    double y = At.Y + a.Y - Floor;
                    if (y >= 0) continue;
                    var v = V + FloatRules.Cross(W, a);
                    double n = Math.Max(0, -y * 60 * F.Mass - v.Y * 4 * F.Mass);
                    var s = new V3(v.X, 0, v.Z);
                    var h = s * (-n * 0.6 / (s.Length + 0.05)) + new V3(0, n, 0);
                    f = f + h;
                    q = q + FloatRules.Cross(a, h);
                }
                V = V + f * (Step / F.Mass);
                At = At + V * Step;
                var back = new Q(-R.X, -R.Y, -R.Z, R.W);
                var w = back.Rotate(W);
                var m = back.Rotate(q);
                var g = FloatRules.Cross(w, new V3(I.X * w.X, I.Y * w.Y, I.Z * w.Z));
                w = w + new V3((m.X - g.X) / I.X, (m.Y - g.Y) / I.Y, (m.Z - g.Z) / I.Z) * Step;
                W = R.Rotate(w);
                var e = W * (Step / 2);
                var c = R;
                c = new Q(c.X + e.X * c.W + e.Y * c.Z - e.Z * c.Y, c.Y + e.Y * c.W + e.Z * c.X - e.X * c.Z,
                          c.Z + e.Z * c.W + e.X * c.Y - e.Y * c.X, c.W - e.X * c.X - e.Y * c.Y - e.Z * c.Z);
                double k = Math.Sqrt(c.X * c.X + c.Y * c.Y + c.Z * c.Z + c.W * c.W);
                R = new Q(c.X / k, c.Y / k, c.Z / k, c.W / k);
                Fastest = Math.Max(Fastest, V.Length);
                // In the air over the water, and not just standing on the ground where the water has left.
                if (Share <= 0 && At.Y - Floor > Size.Y) Out = Math.Max(Out, mid.Y - sea.Surface);
            }
        }

        private static readonly string[] Debris =
        {
            "plank", "crate", "barrel", "trash can", "picnic bench", "patio chair", "fence", "couch", "umbrella", "fridge",
        };

        private static Body Thing(string name)
        {
            double[] size;
            switch (name)
            {
                case "plank": size = new[] { 2.16, .108, .27 }; break;
                case "crate": size = new[] { .81, .81, .81 }; break;
                case "barrel": size = new[] { .7, .95, .7 }; break;
                case "trash can": size = new[] { .7, 1.1, .7 }; break;
                case "picnic bench": size = new[] { 2.2, 1.0, 2.0 }; break;
                case "patio chair": size = new[] { .7, 1.0, .7 }; break;
                case "fence": size = new[] { 2.5, 1.3, .15 }; break;
                case "couch": size = new[] { 3.3, 1.26, 1.44 }; break;
                case "umbrella": size = new[] { 2.2, 2.4, 2.2 }; break;
                case "fridge": size = new[] { 1.0, 1.7, .9 }; break;
                default: size = new[] { 3.07, 2.52, 6.15 }; break;
            }
            bool car = name == "car";
            double x = size[0], y = size[1], z = size[2];
            double mass = 1000, capacity = car ? 1000 * FloatRules.CarLift(y) : 0, middle = car ? 1.1 : 0.25 * y, right = 0;
            var half = new V3(x / 2, y / 2, z / 2);
            if (!car)
            {
                var k = DebrisKind.All.First(q => q.Name == name);
                mass = k.Mass;
                capacity = k.Mass + k.Extra;
                if (k.Rights) right = FloatRules.RightingPerMetre * FloatRules.ShorterSide(half, new V3(0, 1, 0));
            }
            return new Body
            {
                Size = new V3(x, y, z),
                F = new Floating { Middle = new V3(0, middle, 0), Half = half, Up = new V3(0, 1, 0), Mass = mass, Capacity = capacity,
                                   Righting = right, High = y },
                I = new V3(mass / 12 * (y * y + z * z), mass / 12 * (x * x + z * z), mass / 12 * (x * x + y * y)),
                Foot = car ? 0.25 : 0,
            };
        }

        // flood/slice5's sim: the road at (-283, -212), y 38.8, in 1 to 6.5 m of water, the sea at 16 m.
        private static void Tossed()
        {
            const double x0 = -283, z0 = -212, road = 38.8;
            var storm = new SeaShape(16, 1);
            double openThing = 0, openCar = 0, landThing = 0, landCar = 0, flood = 0, clear = 0, rest = 0;
            string thingAt = "", clearAt = "", restAt = "";
            double openClear = 0;
            // Debris put at the surface and pushed by the drift for 60 s.
            double Loose(string name, double level, double floor, double x, double z, out double fastest)
            {
                var kind = DebrisKind.All.First(q => q.Name == name);
                double out_ = 0;
                fastest = 0;
                for (int r = 0; r < 4; r++)
                {
                    var b = Thing(name);
                    b.Level = level;
                    b.Floor = floor;
                    b.Sea1 = storm;
                    double y = b.Size.Y, sunk = y * (0.5 - kind.Mass / (kind.Mass + kind.Extra));
                    SeaDepth.Shore(x + r * 9, z, level, out var place);
                    storm.At(x + r * 9, z, r * 70, place, null, out var w);
                    b.At = new V3(x + r * 9, level + w.Y + sunk - 0.25 * y, z);
                    for (double t = 0; t < 60; t += Step) b.Move(t + r * 70, new V3(0.8, 0, 0.3));
                    fastest = Math.Max(fastest, b.Fastest);
                    out_ = Math.Max(out_, b.Out);
                }
                return out_;
            }
            // The open sea, deep, at today's level.
            Raise(Sea.Flat);
            foreach (var name in Debris)
            {
                openClear = Math.Max(openClear, Loose(name, Sea.Flat, -100, -940, -960, out double v));
                openThing = Math.Max(openThing, v);
            }
            for (int n = 0; n < 8; n++)
            {
                var c = Thing("car");
                c.Level = Sea.Flat;
                c.Floor = -100;
                c.Sea1 = storm;
                c.Put(-940 + n * 9, -960, n * 20);
                for (double t = 0; t < 20; t += Step) c.Move(t + n * 20, default);
                openCar = Math.Max(openCar, c.Fastest);
                openClear = Math.Max(openClear, c.Out);
            }
            foreach (double depth in new[] { 1.0, 2.5, 6.5 })
            {
                double level = road + depth;
                Raise(level);
                foreach (var name in Debris)
                {
                    double out_ = Loose(name, level, road, x0, z0, out double v);
                    if (v > landThing) { landThing = v; thingAt = $"{name} in {depth} m"; }
                    if (out_ > clear) { clear = out_; clearAt = $"{name} in {depth} m"; }
                }
                // Cars let go on the bed.
                if (depth > 2)
                    for (int n = 0; n < 8; n++)
                    {
                        var c = Thing("car");
                        c.Level = level;
                        c.Floor = road;
                        c.Sea1 = storm;
                        c.At = new V3(x0, road + 0.25 + 1.26 - 1.1, z0);
                        for (double t = 0; t < 20; t += Step) c.Move(t + n * 20, default);
                        landCar = Math.Max(landCar, c.Fastest);
                        if (c.Out > clear) { clear = c.Out; clearAt = $"car let go in {depth} m"; }
                    }
            }
            // Cars through a whole flood: the water rises for 60 s, stands until 210 and is gone by 290.
            Raise(45.3);
            foreach (double com in new[] { 0.3, 1.1 })
                foreach (double depth in new[] { 1.6, 2.5, 4 })
                    for (int n = 0; n < 24; n++)
                    {
                        var c = Thing("car");
                        c.F.Middle = new V3(0, com, 0);
                        c.Floor = road;
                        c.Sea1 = storm;
                        c.At = new V3(x0 + n * 7, road + 0.25 + 1.26 - com, z0 + n * 3);
                        FloatRules.DrawLean(ref c.F, 123, n * 37 + 1000, 1);
                        for (double t = 0; t < 305; t += Step)
                        {
                            c.Level = road + (t < 60 ? depth * t / 60 : t < 210 ? depth : Math.Max(-1, depth * (1 - (t - 210) / 80)));
                            FloatRules.Leaning(ref c.F, c.Share, t, false, Step);
                            c.Move(t + n * 50, default);
                        }
                        flood = Math.Max(flood, c.Fastest);
                        if (c.Out > clear) { clear = c.Out; clearAt = $"car in a flood of {depth} m"; }
                    }
            // After the storm: 40 s of it, 40 s for the sea to go down, 60 s with none.
            Raise(road + 2.5);
            var sizes = new Dictionary<int, SeaShape>();
            foreach (var name in Debris.Append("car"))
            {
                var b = Thing(name);
                b.Level = road + 2.5;
                b.Floor = road;
                b.Sea1 = storm;
                b.Put(x0, z0, 0);
                double last = 0;
                for (double t = 0; t < 140; t += Step)
                {
                    int tenths = (int)Math.Ceiling(10 * (t < 40 ? 16 : t < 80 ? 16 * (1 - (t - 40) / 40) : 0));
                    if (!sizes.TryGetValue(tenths, out var now)) sizes[tenths] = now = new SeaShape(tenths / 10.0, 1);
                    b.Sea1 = now;
                    b.Move(t, default);
                    if (t > 120) last = Math.Max(last, b.V.Length);
                }
                if (last > rest) { rest = last; restAt = name; }
            }
            _check("B769 big waves toss cars and crates on land no harder than the open sea does in the same sim (the owner asked for big waves on land too, so their forces match the waves), thrown clear no further than at sea, all at rest after the storm",
                   landThing <= openThing && landCar <= openCar && flood <= openCar * 1.05 && clear <= openClear * 1.05 && rest < 0.3,
                   $"loose things {landThing:F1} m/s on land ({thingAt}) against {openThing:F1} at sea; cars {landCar:F1} let go and {flood:F1} through a flood against {openCar:F1}; clear {clear:F1} m ({clearAt}) against {openClear:F1} at sea; at the end {rest:F2} m/s ({restAt})");
        }

        private static void White()
        {
            var sea = new SeaShape(16, 1);
            var turned = new double[SeaShape.Turned];
            double front = 0, back = 0, deep = 0;
            foreach (double d in new[] { 4.0, 18 })
                for (double t = 0; t < 200; t += 0.25)
                {
                    SeaShape.Turns(t, turned);
                    var s = Made(d, 0.25);
                    sea.Picture(0, 0, turned, s, 0, true, out double gx, out double gz, out _, out var washed);
                    double white = SeaShape.LandWhite(washed, gx, gz, 1.4);
                    if (d > 4) deep = Math.Max(deep, white);
                    else if (gz < 0) front = Math.Max(front, white);
                    else back = Math.Max(back, white);
                }
            _check("B770 a big wave breaks white on its front in 4 m of water, not on its back and hardly in 18 m",
                   front > 0.5 && back < 0.1 && deep < 0.25, $"front {front:F2}, back {back:F2}, 18 m deep {deep:F2}");
        }

        private static WaveLook Look(double level, double x, double z) => new WaveLook
        {
            Level = level, H = 16, Foam = 1.4, Ripples = 1, Dark = 1, Dt = 0.03, Focal = 935, Eye = new Disasters.Weather.V3(x, level + 30, z - 20),
        };

        private static void Dry()
        {
            var sea = new SeaShape(16, 1);
            Raise(44);
            double was = Tuning.WaveStreets, most = 0;
            Tuning.WaveStreets = 0;
            int inland = 0;
            var sheet = new WaveSheet();
            WaveGrid.Fill(sheet, sea, -200, -200, 37.2, Look(44, -200, -200));
            for (int k = 0; k < WaveGrid.Points; k++)
            {
                SeaDepth.Shore(sheet.Wx[k], sheet.Wz[k], 44, out var place);
                // Well inland: a point between two of the mesh's rings is its neighbours' mean, which may be where the seas still mix.
                if (place.Open > 0.5) continue;
                double away = Math.Max(Math.Abs(sheet.Wx[k] + 200), Math.Abs(sheet.Wz[k] + 200));
                if (away > 300) continue;
                inland++;
                most = Math.Max(most, Math.Abs(sheet.Positions[k * 3 + 1]));
            }
            Tuning.WaveStreets = was;
            _check("B771 wavestreets 0: a whole Fill in the flooded city is flat inland", most == 0 && inland > 1000, $"{most:E1} m at {inland} points");
        }

        private static void Cost()
        {
            var sea = new SeaShape(16, 1);
            double Median(double level, double x, double z)
            {
                Raise(level);
                var sheet = new WaveSheet();
                var look = Look(level, x, z);
                var times = new List<double>();
                for (int i = 0; i < 60; i++)
                {
                    var clock = Stopwatch.StartNew();
                    WaveGrid.Fill(sheet, sea, x, z, 37.2 + 0.03 * i, look);
                    if (i >= 10) times.Add(clock.Elapsed.TotalMilliseconds);
                }
                times.Sort();
                return times[times.Count / 2];
            }
            double open = Median(44, -940, -960), city = Median(44, -200, -200);
            _check("B772 a fill in the flooded city takes at most 1.3 of one over the open sea", city <= 1.3 * open,
                   $"city {city:F2} ms, open sea {open:F2} ms, x {city / open:F2}");
        }

        private static void Surge()
        {
            var sea = new SeaShape(16, 1);
            int places = 0, differ = 0;
            var rnd = new Random(27);
            var at = new List<(double X, double Z)>();
            while (at.Count < 300) at.Add((rnd.NextDouble() * 500 - 450, rnd.NextDouble() * 500 - 480));
            Raise(51);
            var flood = at.Select(p =>
            {
                SeaDepth.Shore(p.X, p.Z, 51, out var place);
                sea.At(p.X, p.Z, 33.3, place, null, out var w);
                return (Place: place, Water: w);
            }).ToList();
            Raise(Sea.Flat);
            for (int i = 0; i < at.Count; i++)
            {
                var (x, z) = at[i];
                SeaDepth.Shore(x, z, Sea.Flat, out var mine);
                SeaDepth.Refresh(x, z, 51, ref mine);
                mine.Off = flood[i].Place.Off;
                sea.At(x, z, 33.3, mine, null, out var w);
                var f = flood[i].Water;
                if (flood[i].Place.Depth > 1) places++;
                if (w.Y != f.Y || w.Gx != f.Gx || w.Gz != f.Gz || w.Ux != f.Ux || w.Uy != f.Uy || w.Uz != f.Uz || w.White != f.White) differ++;
            }
            _check("B773 a place raised to 51 by hand, the sea's level at 6.5, has the water of a flood at 51",
                   differ == 0 && places > 100 && Sea.Level == Sea.Flat, $"{differ} of {at.Count} differ, {places} over 1 m deep");
        }
    }
}
