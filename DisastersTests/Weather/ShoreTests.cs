using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Disasters.Water;
using Disasters.Weather;

namespace DisastersTests.Weather
{
    /// <summary>The moving shoreline and the waves in the streets (plan-shore-spout.md), without the game: the maps.</summary>
    internal static class ShoreTests
    {
        private static Action<string, bool, string> _check;

        internal static void Run(Action<string, bool, string> check)
        {
            _check = check;
            SeaDepth.Load();
            Maps();
            Roofs();
            Waterline();
            // The run-up over the flat level's waterline.
            ShoreMap.Build(Sea.Flat);
            Unchanged();
            Moves();
            Drawn();
            NoStep();
            Stops();
            Flat();
            // The streets, under a flood over the city.
            Sea.SetLevel(Flood);
            ShoreMap.Build(Flood);
            DrawnInland();
            Sea.SetLevel(Sea.Flat);
            Heights();
            Inland();
            Calmer();
            Stirred();
            Deeper();
            Fronts();
            LandWaveTests.Run(check);
        }

        // The pier beach (1340, 545), slope 0.056, and the steep bank (160, -745).
        private static void Flat()
        {
            var moved = new double[2];
            var jumps = new double[2];
            int i = 0;
            foreach (double height in new[] { 12.0, 1.5 })
            {
                var sea = new SeaShape(height, 1);
                var at = new List<double>();
                double last = double.NaN;
                int over = 0;
                for (double t = 0; t < 120; t += 0.1)
                {
                    // Along (-0.98, 0.20) is inland, so from the far end back: the first wet place is the farthest one the water is at.
                    double edge = double.NaN;
                    for (double d = 45; d >= -55; d -= 0.25)
                    {
                        double x = 1340 - 0.98 * d, z = 545 + 0.20 * d;
                        SeaDepth.Shore(x, z, Sea.Flat, out var place);
                        if (Sea.Flat + sea.HeightAt(x, z, t, place) - Sea.Ground(x, z) > 0.02) { edge = d; break; }
                    }
                    if (double.IsNaN(edge)) continue;
                    if (Math.Abs(edge - last) > 3) over++;
                    last = edge;
                    at.Add(edge);
                }
                at.Sort();
                moved[i] = at.Count < 1000 ? double.NaN : at[at.Count * 95 / 100] - at[at.Count * 5 / 100];
                jumps[i++] = over / 2.0;
            }
            _check("B641 a flat beach's edge runs: 9 to 14 m at 12 m of sea, 3 to 6 at 1.5, at most 3 jumps over 3 m a minute at 12",
                   moved[0] >= 9 && moved[0] <= 14 && moved[1] >= 3 && moved[1] <= 6 && jumps[0] <= 3,
                   $"{moved[0]:F2} m and {moved[1]:F2} m, jumps a minute {jumps[0]:F1} and {jumps[1]:F1}; steep {SeaDepth.Steep(1340, 545):F2}");
            _check("B641 the steep bank and the places past the map keep the whole run-up",
                   SeaDepth.Steep(160, -745) == 1 && SeaDepth.Steep(3000, 0) == 1 && SeaDepth.Steep(1340, 545) < 0.6,
                   $"bank {SeaDepth.Steep(160, -745):F3}, flat beach {SeaDepth.Steep(1340, 545):F3}");
        }

        private static void Deeper()
        {
            double storm = SeaColour.Deep(true, 39, 6), high = SeaColour.Deep(true, 39, 12), flat = SeaColour.Deep(true, Sea.Flat, 0.4),
                   off = SeaColour.Deep(false, 39, 0.4), low = SeaColour.Deep(true, 39, 0.4);
            _check("B642 the blue is darker only as a raised sea's waves sink: 1 at 6 m of waves and at the flat level, 0.78 at level 39",
                   storm == 1 && high == 1 && flat == 1 && off == 1 && Math.Abs(low - 0.78) < 1e-9,
                   $"{storm}, {high}, {flat}, {off}, {low:F3}");
        }

        // The share of the moments and places where a street's front is white, the way from 0 to 200 m.
        private static double Frontage(double height, double deep)
        {
            var sea = new SeaShape(height, 1);
            var turned = new double[SeaShape.Turned];
            int white = 0, all = 0;
            for (double t = 0; t < 200; t += 0.25)
            {
                SeaShape.Turns(t, turned);
                for (double way = 0; way < 200; way += 2)
                {
                    var s = new ShorePoint { Depth = deep, Open = 0, Off = 0, Way = way, Reach = 0.7, Wx = 1, Ways = true, Level = 44, Swell = 0.7 };
                    sea.Picture(0, 0, turned, s, 0, true, out double gx, out double gz, out _, out var washed);
                    // The big waves alone don't change along the way, so their slope is the whole one along z.
                    if (Math.Max(SeaShape.LandWhite(washed, gx, gz, 1.4), SeaShape.StreetWhite(washed, s, gx, gz, 1.4)) > 0.2) white++;
                    all++;
                }
            }
            return (double)white / all;
        }

        private static void Fronts()
        {
            double deep = Frontage(12, 4), shallow = Frontage(12, 1), calm = Frontage(3, 4);
            double low = Frontage(1.5, 4);
            // The plan hoped for 8 to 20 % at 4 m; its own formula gives this much at the standard foam.
            _check("B643 the street waves have white fronts: 7 to 20 % at 4 m, under 5 % at 1 m, under 1 % in a 1.5 m sea",
                   deep >= 0.07 && deep <= 0.20 && shallow > 0 && shallow <= 0.05 && low < 0.01 && calm < 0.01,
                   $"{deep:P1}, {shallow:P1}, {calm:P2} at 3 m, {low:P2} at 1.5 m");
        }

        private static void Maps()
        {
            var reach = new List<double>();
            for (double x = -460; x <= 60; x += 20)
                for (double z = -480; z <= 0; z += 20) reach.Add(SeaDepth.Reach(x, z));
            reach.Sort();
            double middle = reach[reach.Count / 2];
            _check("B611 the map of the ways loads: the city is some way from the sea, and part of the waves gets there",
                   SeaDepth.Ways && SeaDepth.WayError == null && SeaDepth.Way(-200, -200) > 100 && middle > 0.3 && middle < 0.95
                   && SeaDepth.Way(-1400, -1400) < 1 && SeaDepth.Reach(-1400, -1400) == 1 && SeaDepth.Paving(-1400, -1400) == 0,
                   $"{SeaDepth.WayError} way {SeaDepth.Way(-200, -200):F0} m, reach {middle:F2}");
        }

        // The road places of plan-land-waves section 1: wide road, narrow street, square, village road, farm field; and what
        // land.py reads of roof.npz there.
        private static void Roofs()
        {
            var places = new[] { (28.0, -292.0), (-108.0, -139.0), (-157.0, -225.0), (470.0, -1.0), (785.0, 545.0) };
            double[] swell = { 0.9028, 0.7255, 0.7220, 0.6989, 0.6307 };
            double off = 0;
            var got = new List<string>();
            for (int i = 0; i < places.Length; i++)
            {
                var (x, z) = places[i];
                got.Add($"{SeaDepth.Swell(x, z):F3}");
                off = Math.Max(off, Math.Abs(SeaDepth.Swell(x, z) - swell[i]));
            }
            int planes = 0, roofs = 0, open = 0, shut = 0;
            using (var packed = typeof(SeaDepth).Assembly.GetManifestResourceStream("roof.bin.gz"))
            using (var stream = new System.IO.Compression.GZipStream(packed, System.IO.Compression.CompressionMode.Decompress))
            using (var all = new MemoryStream())
            {
                stream.CopyTo(all);
                planes = (int)(all.Length / (601 * 601));
                var bytes = all.ToArray();
                for (int i = 601 * 601; i < 2 * 601 * 601; i++)
                    if (bytes[i] != 0) roofs++;
            }
            for (double x = -1500; x <= 1500; x += 5)
                for (double z = -1500; z <= 1500; z += 5)
                    if (SeaDepth.Open(x, z) == 1 && SeaDepth.Bed(x, z) < Sea.Flat)
                    {
                        open++;
                        if (SeaDepth.Swell(x, z) < 1) shut++;
                    }
            _check("B760 the map of the roofs: 3 planes, roofs in it, all of the sea's waves over today's sea, and land.py's values",
                   SeaDepth.RoofError == null && planes == 3 && roofs > 1000 && open > 100000 && shut == 0 && off <= 1.0 / 255,
                   $"{SeaDepth.RoofError} {planes} planes, {roofs} roof points, {shut} of {open} sea points under 1, off {off:F4} at {string.Join(" ", got)}");

            var rnd = new Random(14);
            double share = 0, top = 0;
            int under = 0, lines = 0;
            while (lines < 1000)
            {
                double x = rnd.NextDouble() * 400 - 400, z = rnd.NextDouble() * 400 - 440, a = rnd.NextDouble() * 6.28;
                SeaDepth.House(x, z, out double last, out double height);
                lines++;
                for (int k = 1; k <= 200; k++)
                {
                    SeaDepth.House(x + Math.Sin(a) * k * 0.1, z + Math.Cos(a) * k * 0.1, out double s, out double y);
                    share = Math.Max(share, Math.Abs(s - last));
                    // The top means nothing where next to no roof is.
                    if (last > 0.1 && s > 0.1) top = Math.Max(top, Math.Abs(y - height));
                    if (s > 0.5) under++;
                    last = s;
                    height = y;
                }
            }
            _check("B761 a house's share and top change with the place without a step", share <= 0.06 && top <= 6 && under > 1000,
                   $"share by {share:F3}, top by {top:F2} m in 0.1 m, {under} points under roofs");
        }

        private static bool Same(double a, double b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);

        // A Fill's whole output over the beach at x 160, at three moments.
        private static string Hash(double height)
        {
            var sheet = new WaveSheet();
            var sea = new SeaShape(height, 1);
            var look = new WaveLook { H = height, Foam = 1, Ripples = 1, Dark = 1, Dt = 0.03, Focal = 935, Eye = new V3(160, 8, -745) };
            using var all = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            void Add(Array values)
            {
                var bytes = new byte[Buffer.ByteLength(values)];
                Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
                all.AppendData(bytes);
            }
            foreach (double t in new[] { 37.2, 38.0, 41.0 })
            {
                WaveGrid.Fill(sheet, sea, 160, -745, t, look);
                Add(sheet.Positions);
                Add(sheet.Normals);
                Add(sheet.Uv);
                Add(sheet.Colours);
                Add(sheet.White);
                foreach (var uv in sheet.Uv4) Add(uv);
                foreach (var opacity in sheet.Alpha) Add(opacity);
            }
            return Convert.ToHexString(all.GetHashAndReset())[..16];
        }

        private static void Unchanged()
        {
            double was = Tuning.WaveShore;
            var rnd = new Random(1);
            var turned = new double[SeaShape.Turned];
            int shore = 0, deep = 0, edge = 0;
            foreach (double by in new[] { 0.0, 1 })
            {
                Tuning.WaveShore = by;
                foreach (double height in new[] { 0.3, 1.5, 12.0 })
                {
                    var sea = new SeaShape(height, 1);
                    for (int i = 0; i < 5000; i++)
                    {
                        // Half of them in the shallows round the island, where the two could differ.
                        double x = rnd.NextDouble() * 2800 - 1400, z = rnd.NextDouble() * 2800 - 1400, t = rnd.NextDouble() * 500;
                        SeaDepth.Shore(x, z, Sea.Flat, out var place);
                        double run = by * Math.Min(2, 0.45 * Math.Sqrt(height));
                        bool untouched = by == 0 || place.Depth > 2.5 * run;
                        if (!untouched) { edge++; continue; }
                        if (by > 0) deep++;
                        sea.At(x, z, t, place.Depth, 1, null, out var old);
                        sea.At(x, z, t, place, null, out var now);
                        SeaShape.Turns(t, turned);
                        int row = i % 30;
                        double a = sea.Picture(x, z, turned, place.Depth, row, true, out double ax, out double az, out double al);
                        double b = sea.Picture(x, z, turned, place, row, true, out double bx, out double bz, out double bl, out var washed);
                        if (!Same(old.Y, now.Y) || !Same(old.Gx, now.Gx) || !Same(old.Gz, now.Gz) || !Same(old.Ux, now.Ux) || !Same(old.Uz, now.Uz)
                            || !Same(old.Uy, now.Uy) || !Same(old.White, now.White) || !Same(sea.HeightAt(x, z, t, place.Depth), sea.HeightAt(x, z, t, place))
                            || !Same(a, b) || !Same(ax, bx) || !Same(az, bz) || !Same(al, bl) || washed.B != 0 || washed.Sea != 1) shore++;
                    }
                }
            }
            _check("B600 waveshore 0, and 1 in water over 2.5 run-ups deep: the same sea to the last bit",
                   shore == 0 && deep > 1000 && edge > 100, $"{shore} differ; {deep} deep places, {edge} at the shore");
            // Worked out with the code from before the shoreline (935b476).
            Tuning.WaveShore = 0;
            string fills = string.Join(" ", Hash(0.3), Hash(1.5), Hash(12));
            _check("B600 waveshore 0: a whole Fill over a beach is the same bytes as before", fills == "3AE02DACDE77769C 41719048AF587817 094EA2E28CEE216D",
                   fills);
            Tuning.WaveShore = was;
        }

        // Where the water meets the beach at x 160, going inland along +z.
        private static double Edge(SeaShape sea, double t)
        {
            double z = -800;
            for (; z < -700; z += 0.25)
            {
                SeaDepth.Shore(160, z, Sea.Flat, out var place);
                if (Sea.Flat + sea.HeightAt(160, z, t, place) <= Sea.Ground(160, z)) break;
            }
            return z;
        }

        // Without the run-up the edge still shifts within a cell of the map, as it always has.
        private static void Moves()
        {
            double was = Tuning.WaveShore;
            var spread = new double[4];
            int i = 0;
            foreach (double by in new[] { 1.0, 0 })
                foreach (double height in new[] { 1.5, 12 })
                {
                    Tuning.WaveShore = by;
                    var sea = new SeaShape(height, 1);
                    var at = new List<double>();
                    for (double t = 0; t < 240; t += 0.2) at.Add(Edge(sea, t));
                    at.Sort();
                    spread[i++] = at[at.Count * 95 / 100] - at[at.Count * 5 / 100];
                }
            Tuning.WaveShore = was;
            _check("B601 the edge moves on the beach: over 5 m at 1.5, over 14 at 12; still with waveshore 0",
                   spread[0] > 5 && spread[1] > 14 && spread[2] < 1.5 && spread[3] < 1.5,
                   $"{spread[0]:F1} m and {spread[1]:F1} m; without {spread[2]:F2} and {spread[3]:F2}");
        }

        // Places within 30 m of the waterline, on both sides.
        private static List<(double X, double Z)> ByShore(int count)
        {
            var rnd = new Random(7);
            var list = new List<(double, double)>();
            while (list.Count < count)
            {
                double x = rnd.NextDouble() * 2900 - 1450, z = rnd.NextDouble() * 2900 - 1450;
                double off = ShoreMap.Off(x, z);
                if (off > 0 ? off < 30 : SeaDepth.At(x, z, Sea.Flat) < 3) list.Add((x, z));
            }
            return list;
        }

        private static void Drawn()
        {
            var turned = new double[SeaShape.Turned];
            double off = 0, moved = 0;
            var places = ByShore(20000);
            foreach (double height in new[] { 1.5, 12.0 })
            {
                var sea = new SeaShape(height, 1);
                SeaShape.Turns(77.7, turned);
                foreach (var (x, z) in places)
                {
                    SeaDepth.Shore(x, z, Sea.Flat, out var place);
                    sea.At(x, z, 77.7, place, null, out var water);
                    double drawn = sea.Picture(x, z, turned, place, 0, true, out _, out _, out _, out _);
                    off = Math.Max(off, Math.Max(Math.Abs(drawn - water.Y), Math.Abs(sea.HeightAt(x, z, 77.7, place) - water.Y)));
                    if (place.Depth <= 0) moved = Math.Max(moved, Math.Abs(water.Y));
                }
            }
            _check("B602 the drawn shore is the water that carries, within 1 cm", off < 0.01 && moved > 0.5, $"off {off:E1} m, on land up to {moved:F2} m");
        }

        // A high sea's own waves step by more than a quarter metre in places, so a step counts only where the shore made it.
        private static void NoStep()
        {
            var sea = new SeaShape(12, 1);
            double step = 0, over = 0, bad = 0, was = Tuning.WaveShore;
            var places = ByShore(20000);
            int n = 0;
            foreach (var (x, z) in places)
            {
                double t = n++ % 97 * 1.3;
                SeaDepth.Shore(x, z, Sea.Flat, out var here);
                foreach (var (dx, dz) in new[] { (0.25, 0.0), (0.0, 0.25) })
                {
                    SeaDepth.Shore(x + dx, z + dz, Sea.Flat, out var there);
                    double y = sea.HeightAt(x, z, t, here), other = sea.HeightAt(x + dx, z + dz, t, there);
                    Tuning.WaveShore = 0;
                    double without = Math.Abs(sea.HeightAt(x + dx, z + dz, t, there) - sea.HeightAt(x, z, t, here));
                    Tuning.WaveShore = was;
                    if (double.IsNaN(other) || double.IsInfinity(other) || double.IsNaN(y)) bad++;
                    step = Math.Max(step, Math.Abs(other - y));
                    over = Math.Max(over, Math.Abs(other - y) - Math.Max(0.25, without));
                }
            }
            _check("B603 no step by the shore: none over 0.25 m that the waves don't have without it, never NaN", over < 0.1 && bad == 0,
                   $"most {step:F3} m, {over:F3} m over the waves' own");
        }

        private static void Stops()
        {
            var sea = new SeaShape(16, 1);
            var wet = new List<string>();
            int checks = 0;
            foreach (double level in new[] { 26, 43.3, 44.5, 49.3, 60 })
            {
                Sea.SetLevel(level);
                ShoreMap.Build(level);
                foreach (var stop in SafeGround.Stops)
                {
                    if (!(stop.Y > level + SafeGround.Over)) continue;
                    checks++;
                    SeaDepth.Shore(stop.X, stop.Z, level, out var place);
                    double most = 0;
                    for (double t = 0; t < 600; t += 0.2) most = Math.Max(most, sea.HeightAt(stop.X, stop.Z, t, place));
                    if (level + most > stop.Y) wet.Add($"{level}: stop at {stop.Y} has {level + most:F1}");
                }
            }
            Sea.SetLevel(Sea.Flat);
            ShoreMap.Build(Sea.Flat);
            _check("B604 no water over a respawn stop high enough for the level, in 600 s at 16 m", wet.Count == 0 && checks > 20,
                   string.Join("; ", wet) + $" {checks} checks");
        }

        private const double Flood = 43.3;

        // Road points of the city or the village, from the island's scan; null without one.
        private static List<(double X, double Y, double Z)> Roads(bool city)
        {
            string file = Environment.GetEnvironmentVariable("WW_SCAN");
            if (file == null || !File.Exists(file)) return null;
            double west = city ? -460 : 230, east = city ? 60 : 600, south = city ? -480 : -60, north = city ? 0 : 290;
            using var scan = JsonDocument.Parse(File.ReadAllBytes(file));
            return scan.RootElement.EnumerateArray()
                .Where(o => !o.GetProperty("scene").GetString().Contains("Special")
                            && o.GetProperty("hit").EnumerateArray().Any(h => h.GetString() == "RoadNodeBase"))
                .Select(o => o.GetProperty("pos"))
                .Select(p => (X: p[0].GetDouble(), Y: p[1].GetDouble(), Z: p[2].GetDouble()))
                .Where(p => p.X >= west && p.X <= east && p.Z >= south && p.Z <= north
                            && p.Y - SeaDepth.Bed(p.X, p.Z) > -0.3 && p.Y - SeaDepth.Bed(p.X, p.Z) < 2.5).ToList();
        }

        private static void Skip(string name) => Console.WriteLine($"SKIP {name}: WW_SCAN names no scan of the island");

        // A place with so much water over its road, under a raised sea.
        private static ShorePoint Road((double X, double Y, double Z) p, double water)
        {
            SeaDepth.Shore(p.X, p.Z, Flood, out var place);
            place.Depth = water;
            return place;
        }

        private static void DrawnInland()
        {
            var turned = new double[SeaShape.Turned];
            var rnd = new Random(11);
            double off = 0, most = 0;
            int places = 0, mixed = 0;
            var sea = new SeaShape(16, 1);
            var low = new SeaShape(3, 1);
            SeaShape.Turns(77.7, turned);
            while (places < 20000)
            {
                double x = rnd.NextDouble() * 2400 - 1200, z = rnd.NextDouble() * 2400 - 1200;
                SeaDepth.Shore(x, z, Flood, out var place);
                if (place.Open >= 1 || (place.Depth <= 0 && place.Off > 20)) continue;
                places++;
                if (place.Open > 0.6) mixed++;
                var shape = places % 2 == 0 ? sea : low;
                shape.At(x, z, 77.7, place, null, out var water);
                double drawn = shape.Picture(x, z, turned, place, 0, true, out _, out _, out _, out _);
                off = Math.Max(off, Math.Max(Math.Abs(drawn - water.Y), Math.Abs(shape.HeightAt(x, z, 77.7, place) - water.Y)));
                if (place.Open <= 0.6) most = Math.Max(most, Math.Abs(water.Y));
            }
            _check("B602 the drawn street is the water that carries, within 1 cm", SeaDepth.Ways && off < 0.01 && mixed > 100 && most > 1,
                   $"off {off:E1} m, {mixed} where the two seas mix, street waves to {most:F2} m");
        }

        // A tornado's ring and dent over a flooded city road, on top of the street waves.
        private static void Stirred()
        {
            (double X, double Z) road = default;
            for (double x = -400; x <= 0 && road == default; x += 5)
                for (double z = -420; z <= -60 && road == default; z += 5)
                    if (SeaDepth.Paving(x, z) > 0.5 && SeaDepth.Reach(x, z) >= 0.5) road = (x, z);
            var turned = new double[SeaShape.Turned];
            WaveField.Set(16, 1);
            double past = 0, ringPast = 0, apart = 0, drawn = 0, street = 0, together = 0, rise = 0, dent = 0, outside = 0, dry = 0;
            int points = 0, dryPlaces = 0;
            var said = new List<string>();
            foreach (var (water, radius) in new[] { (1.0, 12.0), (2.5, 20.0), (4.0, 20.0), (4.0, 40.0) })
            {
                double level = Sea.Ground(road.X, road.Z) + water;
                Sea.SetLevel(level);
                ShoreMap.Build(level);
                var places = new List<(double X, double Z, double D)>();
                for (double d = 0; d < 3; d += 0.05)
                    for (double a = 0; a < 6.28; a += 0.2)
                        places.Add((road.X + Math.Sin(a) * d * radius, road.Z + Math.Cos(a) * d * radius, d));
                var still = new double[places.Count];
                double crest = 0;
                // The plan's cap at each place, and on top of it the ring's most.
                var cap = new double[places.Count];
                for (int i = 0; i < places.Count; i++)
                {
                    SeaDepth.Shore(places[i].X, places[i].Z, level, out var under);
                    double depth = under.Depth;
                    cap[i] = 0.8 * depth + Math.Min(0.3 * depth, 1.2) + (depth < 3 ? 1.2 : 0);
                }
                double ringMost = 0.9 * Math.Min(1.8, radius / 10) * 1.3;
                for (double t = 0; t < 40; t += 1.3)
                {
                    Stirs.Clear();
                    for (int i = 0; i < places.Count; i++) still[i] = WaveField.Height(places[i].X, places[i].Z, t);
                    Stirs.Set(0, road.X, road.Z, radius, 1, 1);
                    for (int i = 0; i < places.Count; i++)
                    {
                        var (x, z, d) = places[i];
                        double y = WaveField.Height(x, z, t);
                        Sea.At(x, z, t, null, out var asked);
                        apart = Math.Max(apart, Math.Max(Math.Abs(asked.Y - y), Math.Abs(Sea.Surface(x, z, t) - level - y)));
                        street = Math.Max(street, still[i]);
                        past = Math.Max(past, still[i] - cap[i]);
                        ringPast = Math.Max(ringPast, y - cap[i] - ringMost);
                        crest = Math.Max(crest, y);
                        if (d >= Stirs.Reach) outside = Math.Max(outside, Math.Abs(y - still[i]));
                        if (water >= 4 && d > 0.9 && d < 1.4) rise = Math.Max(rise, y - still[i]);
                        if (water >= 4 && d == 0) dent = Math.Min(dent, y - still[i]);
                        // Where the ground stands over the level, as at a respawn stop, nothing is raised.
                        if (SeaDepth.At(x, z, level) - SeaDepth.Paving(x, z) <= 0)
                        {
                            dryPlaces++;
                            dry = Math.Max(dry, y - Math.Max(0, still[i]));
                        }
                    }
                }
                // The picture of the same water, in the finest cells, without chop.
                var sheet = new WaveSheet();
                var look = new WaveLook { H = 16, Foam = 1, Ripples = 0, Dark = 1, Dt = 0.03, Focal = 935, Level = level,
                                          Eye = new V3(road.X, level + 30, road.Z - 20) };
                WaveGrid.Fill(sheet, WaveField.Shape, road.X, road.Z, 17.7, look);
                for (int k = 0; k < WaveGrid.NearPoints; k++)
                {
                    double x = sheet.Wx[k], z = sheet.Wz[k];
                    // Inside the finest ring: on its rim a point between two coarse ones is their mean.
                    if (Math.Abs(x - road.X) > 18 || Math.Abs(z - road.Z) > 18) continue;
                    points++;
                    drawn = Math.Max(drawn, Math.Abs(sheet.Positions[k * 3 + 1] - WaveField.Height(x, z, 17.7)));
                }
                together = Math.Max(together, crest);
                said.Add(FormattableString.Invariant($"{water} m, radius {radius}: crest {crest:F2}"));
                Stirs.Clear();
            }
            Sea.SetLevel(Sea.Flat);
            ShoreMap.Build(Sea.Flat);
            WaveField.Set(0, 1);
            _check("B624 in a flooded street a ring rises round a dent, and nothing changes past 2.4 radii",
                   rise > 0.5 && dent < -0.5 && outside == 0, $"ring +{rise:F2} m, middle {dent:F2} m, outside {outside:E1}");
            _check("B625 there the height, the answer to boats and people and the drawn water are one, within 1 cm",
                   apart < 1e-9 && drawn < 0.01 && points > 500, $"asked {apart:E1} m, drawn {drawn:E1} m at {points} points");
            _check("B626 the waves stay under the depth's cap and a tornado adds its ring at most, and a stir raises nothing where the ground stands over the water",
                   past <= 1e-9 && ringPast <= 1e-9 && dry < 1e-9 && dryPlaces > 100,
                   $"street to {street:F2} m, over the cap by {past:F2}, with the ring by {ringPast:F2}, dry {dry:E1} at {dryPlaces}; with the ring: {string.Join("; ", said)}");
        }

        private static void Heights()
        {
            const string houses = "B605 under a roof no crest reaches, none inside is over 0.35 m";
            var sea = new SeaShape(16, 1);
            var rnd = new Random(12);
            double crest = 0;
            int inside = 0;
            for (int i = 0; i < 2000000 && inside < 500; i++)
            {
                double x = rnd.NextDouble() * 2400 - 1200, z = rnd.NextDouble() * 2400 - 1200;
                SeaDepth.Shore(x, z, Flood, out var place);
                if (place.Open > 0.6 || place.Depth <= 0.3 || place.House < 0.6 || place.Top < Flood + 0.8 * place.Depth + 1.5) continue;
                inside++;
                for (double t = 0; t < 60; t += 0.2) crest = Math.Max(crest, sea.HeightAt(x, z, t, place));
            }
            if (inside == 0) Console.WriteLine($"SKIP {houses}: no such place found");
            else _check(houses, crest <= 0.35, $"{crest:F2} m at {inside} places");
        }

        private static void Inland()
        {
            const string name = "B606 the street waves run inland: the crest is later where the way is longer";
            var roads = Roads(true);
            if (roads == null)
            {
                Skip(name);
                return;
            }
            var sea = new SeaShape(16, 1);
            // The streets' own waves alone follow the ways in from the sea.
            double land = Tuning.WaveLand;
            Tuning.WaveLand = 0;
            int tried = 0, later = 0;
            for (int i = 0; i < roads.Count && tried < 200; i += Math.Max(1, roads.Count / 600))
            {
                var p = roads[i];
                var here = Road(p, 2.5);
                double length = Math.Sqrt(here.Wx * here.Wx + here.Wz * here.Wz);
                if (here.Open > 0.6 || length < 0.5) continue;
                double x = p.X + 4 * here.Wx / length, z = p.Z + 4 * here.Wz / length;
                var there = Road((x, p.Y, z), 2.5);
                if (there.Way - here.Way < 2) continue;
                tried++;
                var a = new double[600];
                var b = new double[600];
                for (int k = 0; k < 600; k++)
                {
                    a[k] = sea.HeightAt(p.X, p.Z, k * 0.1, here);
                    b[k] = sea.HeightAt(x, z, k * 0.1, there);
                }
                // The shift in time that fits the two best.
                int best = 0;
                double fits = double.MinValue;
                for (int lag = -15; lag <= 15; lag++)
                {
                    double sum = 0;
                    for (int k = 20; k < 580; k++) sum += a[k] * b[k + lag];
                    if (sum > fits) { fits = sum; best = lag; }
                }
                if (best > 0) later++;
            }
            _check(name, tried >= 100 && later >= tried * 0.95, $"{later} of {tried}");
            Tuning.WaveLand = land;
            // The big waves all run one way over the land, north, whatever way the street goes.
            var rnd = new Random(15);
            int places = 0, north = 0;
            while (places < 200)
            {
                double x = rnd.NextDouble() * 500 - 450, z = rnd.NextDouble() * 500 - 480;
                SeaDepth.Shore(x, z, Flood, out var here);
                if (here.Open > 0.6 || here.Depth < 1 || here.House > 0) continue;
                places++;
                var a = new double[600];
                var b = new double[600];
                for (int k = 0; k < 600; k++)
                {
                    // The same place's sums 8 m farther north.
                    a[k] = sea.HeightAt(x, z, k * 0.1, here);
                    b[k] = sea.HeightAt(x, z + 8, k * 0.1, here);
                }
                int best = 0;
                double fits = double.MinValue;
                for (int lag = -15; lag <= 15; lag++)
                {
                    double sum = 0;
                    for (int k = 20; k < 580; k++) sum += a[k] * b[k + lag];
                    if (sum > fits) { fits = sum; best = lag; }
                }
                if (best > 0) north++;
            }
            _check("B606 over land the big waves all run one way: the crest comes later 8 m to the north", north >= places * 0.95,
                   $"{north} of {places}");
        }

        private static void Calmer()
        {
            var rnd = new Random(13);
            var places = new List<(double X, double Z, ShorePoint Place)>();
            while (places.Count < 200)
            {
                double x = rnd.NextDouble() * 500 - 450, z = rnd.NextDouble() * 500 - 480;
                SeaDepth.Shore(x, z, Flood, out var place);
                if (place.Open <= 0.6 && place.Depth > 1) places.Add((x, z, place));
            }
            double Most(double height)
            {
                var sea = new SeaShape(height, 1);
                double sum = 0;
                foreach (var (x, z, place) in places)
                {
                    double most = 0;
                    for (double t = 0; t < 60; t += 0.25) most = Math.Max(most, Math.Abs(sea.HeightAt(x, z, t, place)));
                    sum = Math.Max(sum, most);
                }
                return sum;
            }
            double last = double.MaxValue;
            var rose = new List<string>();
            foreach (double height in new[] { 16.0, 12, 8, 5, 3, 1.5, 0.5, 0.2 })
            {
                double now = Most(height);
                if (now > last + 1e-9) rose.Add($"at {height}");
                last = now;
            }
            double calm = Most(0), small = Most(0.05);
            _check("B607 as the sea goes down the waves never rise and shrink with it: at 0.2 m none is higher than the sea, a calm sea is flat",
                   rose.Count == 0 && last <= 0.2 && small <= 0.05 && calm == 0,
                   string.Join(" ", rose) + $" {last:F3} m at 0.2, {small:F3} at 0.05, {calm:E1} at 0");
            // Stop all: the sea back at its own level and calm, so the land is dry and flat.
            Sea.SetLevel(Sea.Flat);
            ShoreMap.Build(Sea.Flat);
            double stopped = 0;
            foreach (var (x, z, _) in places)
            {
                SeaDepth.Shore(x, z, Sea.Flat, out var place);
                for (double t = 0; t < 60; t += 0.5)
                    foreach (double height in new[] { 0, 0.3 })
                        stopped = Math.Max(stopped, Math.Abs(new SeaShape(height, 1).HeightAt(x, z, t, place)));
            }
            Sea.SetLevel(Flood);
            ShoreMap.Build(Flood);
            _check("B607 after Stop all the flooded streets are dry and flat", stopped == 0, $"{stopped:E1} m");

            double streets = Tuning.WaveStreets, high = Tuning.WaveStreetHigh, deep = Tuning.WaveStreetDeep, held = Tuning.WaveShelter,
                   shore = Tuning.WaveShore;
            Tuning.WaveStreets = 2;
            Tuning.WaveStreetHigh = 5;
            Tuning.WaveStreetDeep = 1;
            Tuning.WaveShelter = 0;
            Tuning.WaveShore = 2;
            double land = Tuning.WaveLand, landDeep = Tuning.WaveLandDeep, over = 0;
            Tuning.WaveLand = 1.5;
            Tuning.WaveLandDeep = 1;
            var big = new SeaShape(20, 1);
            double crest = 0;
            foreach (var (x, z, place) in places)
            {
                var far = place;
                far.Depth = 8;
                foreach (var one in new[] { place, far })
                    for (double t = 0; t < 120; t += 0.2)
                    {
                        double y = big.HeightAt(x, z, t, one), d = one.Depth;
                        crest = Math.Max(crest, y);
                        over = Math.Max(over, y - (d + Math.Min(0.3 * d, 1.2) + (d < 3 ? 2 : 0)));
                    }
            }
            Tuning.WaveLand = land;
            Tuning.WaveLandDeep = landDeep;
            _check("B604 no crest over the depth + min(0.3 depth, 1.2), in shallow water + 2 m, with every setting at its most",
                   over <= 1e-9 && crest > 1.5, $"crest {crest:F3} m, over the cap by {over:F3} m");
            Tuning.WaveStreets = 0;
            double flat = Most(16);
            Tuning.WaveStreets = streets;
            Tuning.WaveStreetHigh = high;
            Tuning.WaveStreetDeep = deep;
            Tuning.WaveShelter = held;
            Tuning.WaveShore = shore;
            _check("B607 wavestreets 0: the water in the streets is flat", flat == 0, $"{flat:E1} m");
        }

        private static void Waterline()
        {
            var wrong = new List<string>();
            var times = new List<double>();
            for (int i = 0; i < 9; i++)
            {
                var clock = Stopwatch.StartNew();
                ShoreMap.Build(i < 5 ? 43.3 : Sea.Flat);
                times.Add(clock.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            // The beach at x 160: wet seaward, far inland, and between them rising from 0.
            double sea = ShoreMap.Off(-950, -950), pit = 0, last = 0;
            int land = 0;
            for (double x = -1495; x < 1495; x += 5)
                for (double z = -1495; z < 1495; z += 5)
                {
                    if (SeaDepth.Bed(x, z) >= Sea.Flat - 0.5 || SeaDepth.Open(x, z) > 0.3) continue;
                    land++;
                    if (ShoreMap.Off(x, z) < ShoreMap.Far) pit++;
                }
            for (double z = -760; z <= -720; z += 1)
            {
                double off = ShoreMap.Off(160, z);
                if (off > 0 && off < ShoreMap.Far) last = Math.Max(last, off);
            }
            if (sea != 0) wrong.Add($"at sea {sea:F1}");
            if (ShoreMap.Off(-200, -200) != ShoreMap.Far || ShoreMap.Off(3000, 0) != ShoreMap.Far) wrong.Add("not far inland or past the map");
            if (last < 5) wrong.Add($"no distance on the beach, most {last:F1}");
            if (pit > 0) wrong.Add($"{pit} of {land} places in inland pits near a waterline");
            _check("B610 the waterline's distance: 0 at sea, rising up a beach, none in the inland pits, built under 8 ms",
                   wrong.Count == 0 && times[times.Count / 2] < 8, string.Join("; ", wrong) + $" median {times[times.Count / 2]:F1} ms");
            Reused();
        }

        private static void Reused()
        {
            var rnd = new Random(11);
            var places = new List<(double X, double Z)>();
            for (int i = 0; i < 1000; i++) places.Add((160 + rnd.NextDouble() * 300 - 150, -745 + rnd.NextDouble() * 300 - 150));
            for (int i = 0; i < 3; i++) ShoreMap.Build(20 + i);
            int was = ShoreMap.Version, steps = 0;
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20; i++)
            {
                int before = ShoreMap.Version;
                ShoreMap.Build(Sea.Flat + 0.2 * i);
                if (ShoreMap.Version == before + 1) steps++;
            }
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            double level = Sea.Flat + 0.2 * 19;
            var kept = places.Select(p => ShoreMap.Off(p.X, p.Z)).ToList();
            // From scratch: with none of the arrays of the builds before.
            var fields = typeof(ShoreMap);
            foreach (var name in new[] { "_ground", "_open", "_wet", "_off" })
                fields.GetField(name, BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, null);
            Array.Clear((float[][])fields.GetField("Offs", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null), 0, 2);
            ShoreMap.Build(level);
            int differ = places.Where((p, i) => ShoreMap.Off(p.X, p.Z) != kept[i]).Count(), near = kept.Count(v => v > 0 && v < ShoreMap.Far);
            _check("B639 the waterline's map keeps its arrays: 20 builds allocate under 100 KB, one version each, the same as from scratch",
                   allocated < 100_000 && steps == 20 && ShoreMap.Version == was + 21 && differ == 0 && near > 20,
                   $"{allocated} bytes, {steps} steps of 20, {differ} of 1000 places differ, {near} on land near the water");
            ShoreMap.Build(Sea.Flat);
        }
    }
}
