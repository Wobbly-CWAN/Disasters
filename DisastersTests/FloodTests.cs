using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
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
        var old = OldMap();
        Bed(old);
        var roads = Roads();
        Shares(roads);
        Waves();
        Stops(roads);
    }

    private static void Plan()
    {
        var worst = new List<string>();
        double fastest = 0, firstLater = double.MaxValue, lastLater = 0, firstVillage = double.MaxValue, lastVillage = 0;
        double streets = double.MaxValue, streetsLast = 0;
        int plans = 0;
        var sizes = new int[4];
        for (uint seed = 1; seed <= 2000; seed++)
            foreach (bool village in new[] { false, true })
                foreach (var size in new[] { FloodSize.Random, FloodSize.Small, FloodSize.Medium, FloodSize.Big })
                {
                    double length = seed % 3 == 0 ? 0.5 : seed % 3 == 1 ? 1 : 1.5;
                    var plan = new FloodPlan(seed, size, village, length);
                    plans++;
                    if (size == FloodSize.Random && !village) sizes[(int)plan.Size]++;
                    double low = plan.Size == FloodSize.Big ? 58 : plan.Size == FloodSize.Medium ? 45 : plan.Village ? 25.3 : 41;
                    double top = plan.Size == FloodSize.Big ? 60 : plan.Size == FloodSize.Medium ? 48 : plan.Village ? 26.7 : 42;
                    if (plan.Peak < low || plan.Peak > top || plan.Village != (village && plan.Size == FloodSize.Small))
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
                    double climbed = plan.Begins(FloodPhase.Streets), reached = climbed;
                    while (plan.LevelAt(reached) < plan.Streets) reached += 0.5;
                    if (Math.Abs(plan.LevelAt(climbed) - (plan.Streets - 1)) > 1e-6) worst.Add($"{seed} {size}: climb's end");
                    if (plan.Village)
                    {
                        firstVillage = Math.Min(firstVillage, climbed);
                        lastVillage = Math.Max(lastVillage, climbed);
                    }
                    else
                    {
                        firstLater = Math.Min(firstLater, climbed);
                        lastLater = Math.Max(lastLater, climbed);
                        streets = Math.Min(streets, reached);
                        streetsLast = Math.Max(streetsLast, reached);
                    }
                }
        _check("B470 2,000 seeds: from exactly 6.5 and back to it, the peak inside its size, never falls while rising",
               worst.Count == 0, worst.Count == 0 ? $"{plans} plans, sizes {sizes[1]}/{sizes[2]}/{sizes[3]}" : string.Join("; ", worst.Take(5)));
        _check("B470 never over 0.25 m/s", fastest <= FloodPlan.MostSpeed + 1e-9, $"{fastest:F3}");
        _check("B470 the climb ends 1 m under the streets after 260 to 330 s, the village's after 200 to 270 s",
               firstLater >= 260 && lastLater <= 330 && firstVillage >= 200 && lastVillage <= 270,
               $"{firstLater:F0} to {lastLater:F0}, village {firstVillage:F0} to {lastVillage:F0} s; level 39.3 itself after {streets:F0} to {streetsLast:F0} s");

        var one = new FloodPlan(7, FloodSize.Big, false);
        var again = new FloodPlan(7, FloodSize.Big, false);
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
                if (was > 0) shut = Math.Max(shut, 1 - SeaDepth.Open(x, z));
                places++;
                if (was > 0) wet++;
            }
        _check("B471 the bed at 6.5 gives the old depth, everywhere", old.Length == Side * Side && off < 1e-9, $"{places} places, off {off:E1} m");
        _check("B475 the sea's output at 6.5 is today's: the same depth, and open 1 wherever there is water",
               off < 1e-9 && shut < 1e-9 && wet > 0 && Sea.Level == Sea.Flat, $"{wet} wet places, depth off {off:E1} m, open under 1 by {shut:E1}");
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

    private static List<(double X, double Y, double Z)> Roads()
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
                    double depth = SeaDepth.At(x, z, level), open = SeaDepth.Open(x, z);
                    if (depth <= 0 || SeaDepth.At(x, z, Sea.Flat) > 0) continue;
                    flooded++;
                    foreach (double height in new[] { 0.3, 2.5, 4.5, 12 })
                    {
                        worst = Math.Max(worst, height * WaveField.Fade(depth, height, open) - 0.8 * depth * open);
                        worst = Math.Max(worst, (WaveGrid.ChopStrength(height, depth, 1, open) - WaveGrid.ChopStrength(height, 1000, 1)
                                                 * Math.Min(1, 0.8 * depth * open / height)));
                    }
                }
        _check("B472 the small waves over flooded ground are never over 0.8 x depth x open", flooded > 0 && worst <= 1e-9,
               $"{flooded} places, over by {worst:E1} m");
        Console.WriteLine("SKIP B472 the drawn sea's and the boats' big waves: no such limit is built yet");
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
                     (At(160, 25, -20, 27), "(157, 40, -20)"), (At(270, 25, -315, 27), "(266, 40, -315)"),
                     (At(520, 25, -17, 27), "(518, 41, -17)"), (At(700, 12, -930, 27), "(699, 39, -928)"),
                     (At(700, 12, -930, 42), "(1081, 87, -1072)"), (At(700, 12, -930, 59), "(1081, 87, -1072)"),
                     // The city's: the western hill's stops.
                     (At(-300, 40, 0, 42), "(-405, 48, 77)"), (At(-300, 40, -110, 48), "(-498, 52, -110)"),
                     (At(-300, 40, -100, 59), "(-503, 67, -37)"), (At(0, 30.1, 0, 27), "kept"), (At(0, 30, 0, 100000), "kept"),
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
        int bad = 0, moved = 0;
        for (double peak = 25; peak <= 60; peak += 0.5)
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
