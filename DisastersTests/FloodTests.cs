using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Disasters.Flood;
using Disasters.Water;
using Disasters.Weather;

namespace DisastersTests;

/// <summary>The flood's numbers: its level over time, the map of the bed, the waves over flooded ground and the respawn stops
/// (B470 to B475). The road points are the game's own data and not in the repo: WW_SCAN names the scan of the island's
/// objects, without it what needs them is a skip.</summary>
internal static class FloodTests
{
    private const int Side = 601;
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        SeaDepth.Load();
        _check("B471 the map of the bed loads", SeaDepth.Error == null, SeaDepth.Error ?? "");
        Plan();
        Real();
        var old = OldMap();
        Bed(old);
        var roads = Roads();
        Shares(roads);
        Waves();
        OverLand();
        Shore();
        SameDigits();
        Picture();
        Box();
        Stops(roads);
        WaterTests.Run(check);
    }

    private static void Plan()
    {
        var worst = new List<string>();
        double fastest = 0, firstLater = double.MaxValue, lastLater = 0;
        int plans = 0;
        var sizes = new int[5];
        for (uint seed = 1; seed <= 2000; seed++)
                foreach (var size in new[] { FloodSize.Random, FloodSize.Small, FloodSize.Medium, FloodSize.Big, FloodSize.Beach })
                {
                    double length = seed % 3 == 0 ? 0.5 : seed % 3 == 1 ? 1 : 2;
                    var plan = new FloodPlan(seed, size, length);
                    plans++;
                    if (size == FloodSize.Random) sizes[(int)plan.Size]++;
                    double low = plan.Size == FloodSize.Big ? 61 : plan.Size == FloodSize.Medium ? 47.5 : plan.Size == FloodSize.Beach ? 18 : 43.3;
                    double top = plan.Size == FloodSize.Big ? 63 : plan.Size == FloodSize.Medium ? 49.3 : plan.Size == FloodSize.Beach ? 19.5 : 44.5;
                    if (plan.Peak < low || plan.Peak > top)
                        worst.Add($"{seed} {size}: peak {plan.Peak:F2}");
                    double over = plan.Begins(FloodPhase.After), before = plan.LevelAt(0), highest = 0;
                    if (before != 6.5 || plan.LevelAt(over) != 6.5 || plan.LevelAt(over + 1000) != 6.5) worst.Add($"{seed} {size}: ends");
                    for (double t = 0.5; t <= over + 1; t += 0.5)
                    {
                        double level = plan.LevelAt(t), speed = Math.Abs(level - before) / 0.5;
                        fastest = Math.Max(fastest, speed);
                        if (t <= plan.Begins(FloodPhase.High) && level < before - 1e-9) worst.Add($"{seed} {size}: falls at {t}");
                        highest = Math.Max(highest, level);
                        before = level;
                    }
                    if (Math.Abs(highest - plan.Peak) > 0.01 || highest > FloodPlan.Highest) worst.Add($"{seed} {size}: top {highest:F2}");
                    if (length != 1) continue;
                    double climbed = plan.Begins(FloodPhase.Streets), reached = 0;
                    while (plan.LevelAt(reached) < plan.Streets - 1e-6 && reached < over) reached += 0.5;
                    if (Math.Abs(plan.LevelAt(climbed) - plan.Streets) > 1e-6) worst.Add($"{seed} {size}: climb's end");
                    if (plan.Size == FloodSize.Beach) continue;
                    firstLater = Math.Min(firstLater, reached);
                    lastLater = Math.Max(lastLater, reached);
                }
        _check("B470 2,000 seeds: from exactly 6.5 and back to it, the peak inside its size, never falls while rising",
               worst.Count == 0, worst.Count == 0 ? $"{plans} plans, sizes {sizes[1]}/{sizes[2]}/{sizes[3]}" : string.Join("; ", worst.Take(5)));
        _check("B470 never over 0.4 m/s", fastest <= FloodPlan.MostSpeed + 1e-9, $"{fastest:F3}");
        _check("B470 the climb ends at the streets' level, reached after 160 to 170 s",
               firstLater >= 160 && lastLater <= 170, $"{firstLater:F0} to {lastLater:F0} s");
        double wholeAtOne = new FloodPlan(7, FloodSize.Small).Begins(FloodPhase.After), wholeAtTwo = new FloodPlan(7, FloodSize.Small, 2).Begins(FloodPhase.After);
        _check("B470 the whole flood takes 750 s at length 1 and 1350 s at 2", wholeAtOne >= 749 && wholeAtOne <= 751 && wholeAtTwo >= 1349 && wholeAtTwo <= 1351,
               $"{wholeAtOne:F0} and {wholeAtTwo:F0} s");

        var one = new FloodPlan(7, FloodSize.Big);
        var again = new FloodPlan(7, FloodSize.Big);
        double rate = 0;
        for (double t = 1; t < one.Begins(FloodPhase.After); t += 7)
        {
            bool edge = Enum.GetValues<FloodPhase>().Any(p => Math.Abs(t - one.Begins(p)) < 1) || Math.Abs(t - 40) < 1
                        || Math.Abs(one.RateAt(t + 0.01) - one.RateAt(t - 0.01)) > 0.001;
            if (!edge) rate = Math.Max(rate, Math.Abs((one.LevelAt(t + 0.01) - one.LevelAt(t - 0.01)) / 0.02 - one.RateAt(t)));
        }
        _check("B470 the level is the seed's and the age's alone, and the rate is its slope",
               rate < 1e-4 && one.LevelAt(555) == again.LevelAt(555), $"off by {rate:E1}");
        _check("B470 the storm is asked for until the top",
               one.Storm(0) == 2 && one.Storm(one.Begins(FloodPhase.High) - 1) == 2 && one.Storm(one.Begins(FloodPhase.High)) == null, "");

        bool ended = true;
        foreach (double at in new[] { 10.0, 50, 200, 500, 700, 900 })
        {
            var stop = one.Fall(at, 30);
            double from = one.LevelAt(at), last = from;
            ended &= stop.LevelAt(at) == from && stop.LevelAt(at + 30) == 6.5 && stop.PhaseAt(at + 30) == FloodPhase.After;
            for (double t = at; t <= at + 30; t += 0.5)
            {
                ended &= stop.LevelAt(t) <= last + 1e-9;
                last = stop.LevelAt(t);
            }
            var twice = stop.Fall(at + 10, 180);
            ended &= twice.LevelAt(at + 10) == stop.LevelAt(at + 10) && twice.LevelAt(at + 190) == 6.5;
        }
        _check("B470 ended early from any phase: down to 6.5 in the time given, twice too", ended, "");
    }

    // B581 and B582: every flood is a real one in the city, and every peak has a respawn stop near over it.
    private static void Real()
    {
        const double street = 40.0;
        var wrong = new List<string>();
        double lowest = double.MaxValue, shortest = double.MaxValue, last = double.MaxValue;
        double highSmall = 0, highMedium = 0;
        for (uint seed = 1; seed <= 2000; seed++)
        {
            foreach (var size in new[] { FloodSize.Random, FloodSize.Small, FloodSize.Medium })
            {
                var plan = new FloodPlan(seed, size);
                if (plan.Size == FloodSize.Small) highSmall = Math.Max(highSmall, plan.Peak);
                if (plan.Size == FloodSize.Medium) highMedium = Math.Max(highMedium, plan.Peak);
                lowest = Math.Min(lowest, plan.Peak);
                double deep = 0;
                for (double t = plan.Begins(FloodPhase.Climb); t < plan.Begins(FloodPhase.Fall); t += 0.5)
                    if (plan.LevelAt(t) - street >= 1.2) deep += 0.5;
                shortest = Math.Min(shortest, deep);
                if (plan.Size != FloodSize.Small) continue;
                double top = plan.Begins(FloodPhase.High);
                last = Math.Min(last, plan.LevelAt(top) - plan.LevelAt(top - 60));
            }
        }
        _check("B581 2,000 seeds: every peak at least 43.3, 3.3 m over a street, 1.2 m there for 150 s before the fall, a small rise ends with 1.2 m in 60 s",
               lowest >= 43.3 && lowest - street >= 3.3 - 1e-9 && shortest >= 150 && last >= 1.2,
               $"lowest peak {lowest:F2}, {lowest - street:F1} m over the street, {shortest:F0} s, last minute {last:F2} m");
        _check("B582 every small peak has 3 m to the stop at 48.4, every medium one to the stop at 52.5",
               highSmall + 3 < 48.4 && highMedium + 3 < 52.5 && SafeGround.Stops.Any(s => Math.Abs(s.Y - 48.4) < 0.2)
               && SafeGround.Stops.Any(s => Math.Abs(s.Y - 52.5) < 0.2), $"small {highSmall:F2}, medium {highMedium:F2}");
    }

    private static byte[] OldMap()
    {
        using var packed = typeof(FloodTests).Assembly.GetManifestResourceStream("depth-1.2.bin.gz");
        using var stream = new GZipStream(packed, CompressionMode.Decompress);
        var all = new MemoryStream();
        stream.CopyTo(all);
        return all.ToArray();
    }

    private static double Old(byte[] map, double x, double z)
    {
        double fx = (x + 1500) / 5, fz = (z + 1500) / 5;
        if (!(fx >= 0 && fz >= 0 && fx <= Side - 1 && fz <= Side - 1)) return 20;
        int ix = Math.Min((int)fx, Side - 2), iz = Math.Min((int)fz, Side - 2);
        double ax = fx - ix, az = fz - iz;
        int at = ix * Side + iz;
        return ((map[at] * (1 - az) + map[at + 1] * az) * (1 - ax) + (map[at + Side] * (1 - az) + map[at + Side + 1] * az) * ax) / 10;
    }

    private static void Bed(byte[] old)
    {
        double off = 0, shut = 0;
        int places = 0, wet = 0;
        // 1.25 m apart: four to a square each way, and past the map.
        for (double x = -1510; x <= 1510; x += 1.25)
            for (double z = -1510; z <= 1510; z += 1.25)
            {
                double was = Old(old, x, z), now = SeaDepth.At(x, z, Sea.Flat);
                off = Math.Max(off, Math.Abs(now - was));
                shut = Math.Max(shut, Math.Abs(1 - SeaDepth.Open(x, z, Sea.Flat)));
                places++;
                if (was > 0) wet++;
            }
        _check("B471 the bed at 6.5 gives the old depth, everywhere", old.Length == Side * Side && off < 1e-9, $"{places} places, off {off:E1} m");
        _check("B475 the sea's output at 6.5 is today's: the same depth, and open exactly 1 everywhere",
               off < 1e-9 && shut == 0 && wet > 0 && Sea.Level == Sea.Flat, $"{wet} wet places, depth off {off:E1} m, open off 1 by {shut:E1}");
        _check("B471 past the map the depth rises with the level",
               SeaDepth.At(-3000, 0, Sea.Flat) == 20 && SeaDepth.At(-3000, 0, 58) == 71.5 && SeaDepth.Bed(-3000, 0) == -13.5,
               $"{SeaDepth.At(-3000, 0, 58):F1} m at 58");
        // Flat land of the town at 40 m: dry under a small village flood, deep under a big one.
        double bed = SeaDepth.Bed(-200, -200);
        _check("B471 a raised sea covers the land under it", SeaDepth.At(-200, -200, 26) == 0 && Math.Abs(SeaDepth.At(-200, -200, 58) - (58 - bed)) < 0.2,
               $"bed {bed:F1}");
        _check("B472 open is 0.25 far inland and 1 at sea", Math.Abs(SeaDepth.Open(-200, -200) - 0.25) < 0.01 && SeaDepth.Open(-950, -950) == 1,
               $"{SeaDepth.Open(-200, -200):F3}, {SeaDepth.Open(-950, -950):F3}");
    }

    internal static List<(double X, double Y, double Z)> Roads()
    {
        string file = Environment.GetEnvironmentVariable("WW_SCAN");
        if (file == null || !File.Exists(file)) return null;
        using var scan = JsonDocument.Parse(File.ReadAllBytes(file));
        return scan.RootElement.EnumerateArray()
            .Where(o => !o.GetProperty("scene").GetString().Contains("Special")
                        && o.GetProperty("hit").EnumerateArray().Any(h => h.GetString() == "RoadNodeBase"))
            .Select(o => o.GetProperty("pos"))
            .Select(p => (p[0].GetDouble(), p[1].GetDouble(), p[2].GetDouble())).ToList();
    }

    // Plan-flood section 1: share of an area's road points under each level, in percent.
    private static void Shares(List<(double X, double Y, double Z)> roads)
    {
        const string name = "B471 the road shares under water match the plan's within 2 %";
        if (roads == null)
        {
            Console.WriteLine($"SKIP {name}: WW_SCAN names no scan of the island");
            return;
        }
        var levels = new[] { 24, 28, 31, 41.5, 46, 50, 58, 60 };
        var areas = new (string Name, double X0, double X1, double Z0, double Z1, double[] Share)[]
        {
            ("city", -460, 60, -480, 0, new double[] { 0, 0, 0, 95, 98, 100, 100, 100 }),
            ("east bank", 130, 300, -420, 40, new double[] { 11, 11, 13, 97, 100, 100, 100, 100 }),
            ("village", 230, 600, -60, 290, new double[] { 18, 47, 61, 99, 100, 100, 100, 100 }),
            ("resort", 330, 720, -1330, -880, new double[] { 96, 96, 96, 99, 100, 100, 100, 100 }),
            ("farm", -1260, -940, -160, 480, new double[] { 0, 0, 0, 0, 0, 0, 62, 71 }),
        };
        var wrong = new List<string>();
        var bed = 0.0;
        foreach (var area in areas)
        {
            var points = roads.Where(p => p.X >= area.X0 && p.X <= area.X1 && p.Z >= area.Z0 && p.Z <= area.Z1).ToList();
            if (points.Count == 0)
            {
                wrong.Add(area.Name + " has no road points");
                continue;
            }
            for (int i = 0; i < levels.Length; i++)
            {
                double share = 100.0 * points.Count(p => p.Y < levels[i]) / points.Count;
                double map = 100.0 * points.Count(p => SeaDepth.At(p.X, p.Z, levels[i]) > 0) / points.Count;
                bed = Math.Max(bed, Math.Abs(map - area.Share[i]));
                if (Math.Abs(share - area.Share[i]) > 2) wrong.Add($"{area.Name} at {levels[i]}: {share:F1} for {area.Share[i]}");
            }
        }
        _check(name, wrong.Count == 0,
               (wrong.Count == 0 ? $"{roads.Count} road points" : string.Join("; ", wrong.Take(6))) + $"; by the bed under them off by {bed:F0} at most");
    }

    private static void Waves()
    {
        double worst = 0;
        int flooded = 0;
        foreach (double level in new[] { 26, 41.5, 48, 60 })
            for (double x = -1400; x <= 1400; x += 20)
                for (double z = -1400; z <= 1400; z += 20)
                {
                    double depth = SeaDepth.At(x, z, level), open = SeaDepth.Open(x, z, level);
                    if (depth <= 0 || SeaDepth.At(x, z, Sea.Flat) > 0) continue;
                    flooded++;
                    foreach (double height in new[] { 0.3, 2.5, 4.5, 12 })
                    {
                        worst = Math.Max(worst, height * WaveField.Fade(depth, height, open) - 0.8 * depth * open);
                        worst = Math.Max(worst, (WaveGrid.ChopStrength(height, depth, 1, open) - WaveGrid.ChopStrength(height, 1000, 1, 1)
                                                 * Math.Min(1, 0.8 * depth * open / height)));
                    }
                }
        _check("B472 the small waves over flooded ground are never over 0.8 x depth x open", flooded > 0 && worst <= 1e-9,
               $"{flooded} places, over by {worst:E1} m");
    }

    // A place in a street the plan calls a median one, with the sea's waves running along +z.
    private static Disasters.Weather.ShorePoint Street(double depth, double open, double way) => new Disasters.Weather.ShorePoint
    {
        Depth = depth, Open = open, Off = ShoreMap.Far, Way = way, Reach = 0.7, Wz = 1, Ways = true, Level = 44, Swell = 0.7,
    };

    // The waves over flooded land, the drawn sea's and the boats': plan-shore-spout 3.2.
    private static void OverLand()
    {
        var wrong = new List<string>();
        double crest = 0;
        foreach (double height in new[] { 2.5, 5.0, 12 })
        {
            var sea = new SeaShape(height, 1);
            foreach (double open in new[] { 0.25, 0.6 })
                foreach (double depth in new[] { 0.3, 1.0, 2, 7, 18 })
                {
                    var places = new Random(1);
                    double top = double.MinValue;
                    const int Samples = 20000;
                    for (int i = 0; i < Samples; i++)
                    {
                        sea.At(places.NextDouble() * 2000 - 1000, places.NextDouble() * 2000 - 1000, places.NextDouble() * 2000,
                               Street(depth, open, places.NextDouble() * 1000), null, out var p);
                        top = Math.Max(top, p.Y);
                    }
                    // Plan-land-waves' cap, with the run-up in water under 3 m.
                    double cap = 0.8 * depth + Math.Min(0.3 * depth, 1.2) + (depth < 3 ? 1.2 : 0);
                    crest = Math.Max(crest, top / cap);
                    if (!(top > 0 && top <= cap)) wrong.Add($"H {height} open {open} depth {depth}: crest {top:F2} for {cap:F2}");
                }
        }
        _check("B472 the waves over flooded ground keep to 0.8 x depth, the street's own share and the run-up", wrong.Count == 0,
               wrong.Count == 0 ? $"crests to {crest:F2} of the cap" : string.Join("; ", wrong.Take(5)));

        var twelve = new SeaShape(12, 1);
        var rnd = new Random(2);
        double steep = 0, crests = 0, troughs = 0;
        var moved = new List<double>();
        for (int place = 0; place < 400; place++)
        {
            double x = rnd.NextDouble() * 2000 - 1000, z = rnd.NextDouble() * 2000 - 1000, from = rnd.NextDouble() * 2000;
            double low = double.MaxValue, top = double.MinValue, slope = 0;
            for (int step = 0; step <= 60; step++)
            {
                twelve.At(x, z, from + 0.05 * step, Street(2, 0.25, x), null, out var p);
                slope = Math.Max(slope, Math.Sqrt(p.Gx * p.Gx + p.Gz * p.Gz));
                low = Math.Min(low, p.Y);
                top = Math.Max(top, p.Y);
            }
            steep += Math.Atan(slope) * 180 / Math.PI;
            crests = Math.Max(crests, top);
            troughs = Math.Min(troughs, low);
            moved.Add(top - low);
        }
        moved.Sort();
        steep /= moved.Count;
        // The heights at the plan's square, (-157, -225), with the level set for 2 m of water there.
        Disasters.Weather.SeaDepth.Shore(-157, -225, 59, out var square);
        double at = 59 - square.Depth + 2;
        Sea.SetLevel(at);
        ShoreMap.Build(at);
        Disasters.Weather.SeaDepth.Shore(-157, -225, at, out square);
        var sixteen = new SeaShape(16, 1);
        crests = troughs = 0;
        for (double t = 0; t < 300; t += 0.2)
        {
            double y = sixteen.HeightAt(-157, -225, t, square);
            crests = Math.Max(crests, y);
            troughs = Math.Min(troughs, y);
        }
        Sea.SetLevel(Sea.Flat);
        ShoreMap.Build(Sea.Flat);
        _check("B487 waves in 2 m of water in a street: crest 2.05 and trough -1.1 m, over 3 degrees steep within 3 s, a crate moves over 0.25 m",
               Math.Abs(crests / 2.05 - 1) <= 0.1 && Math.Abs(troughs / -1.1 - 1) <= 0.1 && steep > 3 && moved[moved.Count / 2] > 0.25,
               $"{square.Depth:F2} m deep: crest {crests:F2}, trough {troughs:F2} m, {steep:F1} degrees, moves {moved[moved.Count / 2]:F2} m");
    }

    private static void Shore()
    {
        // The map's own points, 5 m apart, with the water high enough for the map to hold.
        double jump = 0;
        for (int i = 0; i < Side; i++)
            for (int j = 0; j < Side; j++)
            {
                double x = -1500 + 5 * i, z = -1500 + 5 * j, here = SeaDepth.Open(x, z, 60);
                if (i + 1 < Side) jump = Math.Max(jump, Math.Abs(here - SeaDepth.Open(x + 5, z, 60)));
                if (j + 1 < Side) jump = Math.Max(jump, Math.Abs(here - SeaDepth.Open(x, z + 5, 60)));
            }
        var sea = new SeaShape(12, 1);
        double step = 0;
        int places = 0;
        foreach (double level in new[] { 26, 41.5, 60 })
            for (double x = -1400; x <= 1400; x += 4)
                for (double z = -1400; z <= 1400; z += 4)
                {
                    double open = SeaDepth.Open(x, z, level);
                    if (open < 0.97 || open >= 1) continue;
                    double depth = SeaDepth.At(x, z, level);
                    if (depth <= 0) continue;
                    places++;
                    double t = places % 97 * 1.3;
                    step = Math.Max(step, Math.Abs(sea.HeightAt(x, z, t, depth, open) - sea.HeightAt(x, z, t, depth, 1)) / 12);
                }
        _check("B490 open changes by 0.07 at most between neighbouring points, and the old shore is no step",
               jump <= 0.07 && places > 0 && step < 0.02, $"jump {jump:F3}; {places} places by the shore, {100 * step:F2} % of the height");
    }

    // The game's box: 25 m high, its centre 12.5 m under the tile.
    private static void Box()
    {
        var wrong = new List<string>();
        foreach (double level in new[] { -1.5, 6.5, 25, 41.5, 60 })
        {
            RaisedSea.Box(level, 25, -12.5, out double size, out double centre);
            if (Math.Abs(level + centre - size / 2 + 18.5) > 1e-9 || Math.Abs(level + centre + size / 2 - level) > 1e-9 || !(size > 0))
                wrong.Add($"{level}: {size:F2} at {centre:F2}");
        }
        RaisedSea.Box(Sea.Flat, 25, -12.5, out double first, out double middle);
        _check("B474 the sea box's bottom stays at -18.5 at every level and its top at the level; at 6.5 it is the game's own",
               wrong.Count == 0 && first == 25 && middle == -12.5, wrong.Count == 0 ? "-1.5 to 60" : string.Join("; ", wrong));
    }

    // Four fills at the flat level, hashed before the sea could be raised (B475): the centre, and the sea's height there.
    private static readonly (double X, double Z, double H, string Hash)[] Fills =
    {
        (-940, -960, 12, "17C693C741AFC9B7"), (-100, -500, 12, "2867C2ADE06776C6"), (-200, -200, 12, "03C43F32A5FF8814"),
        (-940, -960, 4, "3090464CD4673FDB"),
    };

    private static void SameDigits()
    {
        // These are about the sea being raisable; the shore's run-up at the flat level is B600's.
        double shore = Disasters.Weather.Tuning.WaveShore;
        Disasters.Weather.Tuning.WaveShore = 0;
        var shape = WaveField.Shape;
        WaveField.Set(12, 1);
        var sea = WaveField.Shape;
        var places = new Random(3);
        int differ = 0, wet = 0;
        for (int i = 0; i < 100000; i++)
        {
            double x = places.NextDouble() * 3100 - 1550, z = places.NextDouble() * 3100 - 1550, t = places.NextDouble() * 2000;
            Sea.At(x, z, t, null, out var a);
            sea.At(x, z, t, SeaDepth.At(x, z, Sea.Flat), null, out var b);
            if (!Same(a.Y, b.Y) || !Same(a.Gx, b.Gx) || !Same(a.Gz, b.Gz) || !Same(a.Ux, b.Ux) || !Same(a.Uy, b.Uy) || !Same(a.Uz, b.Uz)
                || !Same(a.White, b.White)) differ++;
            if (a.Y != 0) wet++;
        }
        WaveField.Set(shape.Height, shape.Stretch);
        _check("B475 at 6.5 the water of a place is the open sea's, bit for bit", differ == 0 && wet > 10000, $"{differ} differ, {wet} wet");

        var got = Fills.Select(f => Hash(f.X, f.Z, f.H)).ToList();
        _check("B475 a fill at level 6.5 is the fill from before the sea could be raised", got.SequenceEqual(Fills.Select(f => f.Hash)),
               string.Join(" ", got));

        var grid = Source("rule/inside/WaveGrid.cs");
        var view = Source("rule/inside/WaveView.cs");
        int from = view.IndexOf("Action Job(", StringComparison.Ordinal);
        from = from < 0 ? -1 : view.IndexOf("return () =>", from, StringComparison.Ordinal);
        int to = from < 0 ? -1 : view.IndexOf("private ", from, StringComparison.Ordinal);
        _check("B475 the sea's level is never read in a job", grid.Length > 0 && from > 0 && to > from && !grid.Contains("Sea.Level")
               && !view.Substring(from, to - from).Contains("Sea.Level"), $"{grid.Length} and {to - from} characters read");
        Disasters.Weather.Tuning.WaveShore = shore;
    }

    private static bool Same(double a, double b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);

    private static string Source(string name)
    {
        using var stream = typeof(FloodTests).Assembly.GetManifestResourceStream(name);
        return stream == null ? "" : new StreamReader(stream).ReadToEnd();
    }

    private static string Hash(double cx, double cz, double height)
    {
        var sheet = new WaveSheet();
        var look = new WaveLook
        {
            Level = Sea.Flat, H = height, Foam = 1, Ripples = 1, Dark = 1, Dt = 0.03, Focal = 935, Eye = new V3(cx, 8, cz), Fog = new WaveFog(),
        };
        WaveGrid.Fill(sheet, new SeaShape(height, 1), cx, cz, 37.2, look);
        using var all = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Add(Array values)
        {
            var bytes = new byte[Buffer.ByteLength(values)];
            Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
            all.AppendData(bytes);
        }
        Add(sheet.Positions);
        Add(sheet.Normals);
        Add(sheet.Uv);
        Add(sheet.Colours);
        foreach (var uv in sheet.Uv4) Add(uv);
        foreach (var opacity in sheet.Alpha) Add(opacity);
        return Convert.ToHexString(all.GetHashAndReset())[..16];
    }

    // The drawn sea against the water of a place (B491), on the finest cells, where every wave is drawn whole.
    private static void Picture()
    {
        var shape = WaveField.Shape;
        WaveField.Set(12, 1);
        var mids = new HashSet<int>(WaveGrid.Means.Select(m => m.Mid));
        var sheet = new WaveSheet();
        double off = 0, last = 0;
        int near = 0, land = 0;
        var centres = new List<(double X, double Z)> { (-200, -200), (400, 100) };
        var levels = new[] { 26, 41.5, 46, 60 };
        // One on each raised level's new shore.
        foreach (double level in levels) centres.Add(NewShore(level));
        double t = 37.2;
        void Compare(double cx, double cz, double level)
        {
            Sea.SetLevel(level);
            WaveGrid.Fill(sheet, WaveField.Shape, cx, cz, t,
                          new WaveLook { Level = level, H = 12, Foam = 1, Eye = new V3(cx, 8, cz), Fog = new WaveFog() });
            var p = sheet.Positions;
            for (int k = 0; k < WaveGrid.Inner; k++)
            {
                double x = p[k * 3], z = p[k * 3 + 2];
                if (mids.Contains(k) || Math.Abs(x) > 9 || Math.Abs(z) > 9) continue;
                near++;
                if (SeaDepth.At(cx + x, cz + z, Sea.Flat) <= 0 && SeaDepth.At(cx + x, cz + z, level) > 0.05) land++;
                Sea.At(cx + x, cz + z, t, null, out var water);
                off = Math.Max(off, Math.Abs(p[k * 3 + 1] - water.Y));
                last = Math.Max(last, Math.Abs(water.Y));
            }
        }
        foreach (var (cx, cz) in centres)
        {
            foreach (double level in levels) Compare(cx, cz, level);
            // The level changes and the centre stays.
            Compare(cx, cz, 41.5);
            Compare(cx, cz, 41.7);
        }
        Sea.SetLevel(Sea.Flat);
        WaveField.Set(shape.Height, shape.Stretch);
        _check("B491 the picture of a raised sea is the water of each place, within 1 mm", near > 1000 && land > 100 && last > 0.1 && off < 1e-3,
               $"off by {off:E1} m at {near} points, {land} on flooded land");
    }

    // A place where the water at a level ends on what is land today.
    private static (double X, double Z) NewShore(double level)
    {
        for (double x = -400; x <= 1400; x += 2.5)
            for (double z = -400; z <= 1400; z += 2.5)
                if (SeaDepth.At(x, z, Sea.Flat) <= 0 && SeaDepth.At(x - 5, z, Sea.Flat) <= 0 && SeaDepth.At(x, z, level) <= 0
                    && SeaDepth.At(x + 5, z, level) > 0.3) return (x, z);
        return (400, 100);
    }

    private static void Stops(List<(double X, double Y, double Z)> roads)
    {
        var all = SafeGround.Stops;
        var wrong = new List<string>();
        // Plan-flood 3.6: the peak, the stops left, the lowest of them.
        foreach (var (peak, left, lowest) in new[] { (27.0, 21, 38.7), (42, 13, 46.5), (48, 11, 52.5), (59, 9, 66.3) })
        {
            var over = all.Where(s => s.Y > peak + SafeGround.Over).ToList();
            if (over.Count != left || Math.Abs(over.Min(s => s.Y) - lowest) > 0.05) wrong.Add($"{peak}: {over.Count} from {over.Min(s => s.Y):F1}");
        }
        string At(double x, double y, double z, double peak)
        {
            int i = SafeGround.Choose(x, y, z, peak);
            return i < 0 ? "kept" : $"({all[i].X:F0}, {all[i].Y:F0}, {all[i].Z:F0})";
        }
        foreach (var (got, want) in new[]
                 {
                     (At(160, 25, -20, 26), "(157, 40, -20)"), (At(520, 25, -17, 26), "(518, 41, -17)"),
                     (At(700, 12, -930, 26), "(699, 39, -928)"), (At(700, 12, -930, 42), "(1081, 87, -1072)"),
                     (At(700, 12, -930, 48), "(1081, 87, -1072)"), (At(700, 12, -930, 60), "(1081, 87, -1072)"),
                     // The city's: the western hill's stops.
                     (At(-450, 40, -100, 42), "(-498, 52, -110)"), (At(-400, 40, 60, 42), "(-405, 48, 77)"),
                     (At(-300, 40, -110, 48), "(-498, 52, -110)"), (At(400, 25, 100, 48), "(-498, 52, -110)"),
                     (At(-300, 40, -100, 60), "(-503, 67, -37)"), (At(400, 25, 100, 60), "(-503, 67, -37)"),
                     (At(0, 30.1, 0, 27), "kept"), (At(0, 30, 0, 100000), "kept"),
                 })
            if (got != want) wrong.Add($"{got} for {want}");
        _check("B473 29 stops; the counts and the choices of the plan's table", all.Length == 29 && wrong.Count == 0,
               wrong.Count == 0 ? "21, 13, 11, 9 left" : string.Join("; ", wrong));

        const string name = "B473 for every road point and peak a stop over peak + 3";
        if (roads == null || roads.Count == 0)
        {
            Console.WriteLine($"SKIP {name}: WW_SCAN names no scan of the island");
            return;
        }
        var village = roads.Where(p => p.X >= 230 && p.X <= 600 && p.Z >= -60 && p.Z <= 290).ToList();
        int high = village.Count == 0 ? -1 : 0;
        var at42 = new Dictionary<string, int>();
        for (double peak = 25; peak <= 63; peak += 0.5)
            foreach (var p in village)
            {
                int i = SafeGround.Choose(p.X, p.Y, p.Z, peak);
                if (i < 0) continue;
                if (all[i].Y > 100) high++;
                if (peak != 42) continue;
                string stop = $"({all[i].X:F0}, {all[i].Y:F0}, {all[i].Z:F0})";
                at42[stop] = at42.GetValueOrDefault(stop) + 1;
            }
        string counts = string.Join(", ", at42.OrderByDescending(a => a.Value).Select(a => $"{a.Value} to {a.Key}"));
        _check("B473 no village road point is sent over y 100, and at 42 they go as the plan says", high == 0
               && at42.Count == 2 && at42.GetValueOrDefault("(-405, 48, 77)") == 121 && at42.GetValueOrDefault("(945, 46, 657)") == 94,
               $"{village.Count} points, {high} over y 100; at 42: {counts}");

        int bad = 0, moved = 0;
        for (double peak = 25; peak <= 63; peak += 0.5)
            foreach (var p in roads)
            {
                int i = SafeGround.Choose(p.X, p.Y, p.Z, peak);
                if (p.Y >= peak + 3) bad += i < 0 ? 0 : 1;
                else
                {
                    moved++;
                    if (i < 0 || !(all[i].Y > peak + 3)) bad++;
                }
            }
        _check(name, bad == 0 && moved > 0, $"{roads.Count} road points, {moved} moved, {bad} wrong");
    }
}
