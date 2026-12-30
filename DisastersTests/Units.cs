// The suite in units, each in a process of its own (Tuning and Settings are static), several at a time. What they print
// comes out in the order below, whichever ends first.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Disasters;

internal static partial class Tests
{
    // Others use this PC.
    private const int AtOnce = 8;
    private const string FailedMark = "##failed ", CountMark = "##props ";

    private sealed class Unit
    {
        internal string Name;
        // Roughly its seconds on one core: the long ones start first.
        internal int Cost;
        internal Action Run;
        // It measures times, so it runs when the others are done.
        internal bool Alone;
    }

    private static List<Unit> Units()
    {
        var units = new List<Unit>();
        void Add(string name, int cost, Action run) => units.Add(new Unit { Name = name, Cost = cost, Run = run });

        Add("spawn", 20, () => SpawnTests.Run(Check));
        Add("rolls", 2, () => { B4(); B43(); });
        Add("catch", 15, () => CatchTests.Run(Check));
        Add("player", 25, () => PlayerTests.Run(Check));
        Add("fairplay", 1, () => FairplayTests.Run(Check));
        Add("climb", 15, () => ClimbTests.Run(Check));
        Add("swim", 3, () => SwimTests.Run(Check));
        Add("flying", 20, () => FlyingTests.Run(Check));
        Add("b49", 3, B49);
        Add("props-normal", 32, () => B50B51Checks(false, B50B51(false, 1, 200)));
        // The longest single check: two halves of its seeds, added up by the first process.
        Add("props-super-1", 40, () => PrintCount(B50B51(true, 1, 100)));
        Add("props-super-2", 40, () => PrintCount(B50B51(true, 101, 200)));
        Add("props-rest", 10, () => { B52(); B11B12(); Spin(); });
        Add("event", 15, () => EventTests.Run(Check));
        Add("timer", 3, () => TimerTests.Run(Check));
        Add("dust", 10, () => DustTests.Run(Check));
        Add("room", 5, () => RoomTests.Run(Check));
        Add("storm", 2, () => StormTests.Run(Check));
        Add("warning", 10, () => WarningTests.Run(Check));
        Add("sirens", 35, () => SirenWarningTests.Check(Check));
        Add("tall", 5, () => TallTests.Run(Check));
        Add("coast", 30, () => CoastTests.Run(Check));
        Add("jobs", 2, () => JobTests.Run(Check));
        Add("backup", 1, () => BackupTests.Run(Check));
        Add("longer", 25, () => LongerTests.Run(Check));
        Add("sound", 2, () => { IconTests.Run(Check); Loudness(); });
        Add("flood", 6, () => DisastersTests.FloodTests.Run(Check));
        Add("summon", 8, () => DisastersTests.SummonTests.Run(Check));
        Add("flood-again", 8, () => DisastersTests.FloodAgainTests.Run(Check));
        Add("flood-event", 8, () => DisastersTests.FloodEventTests.Run(Check));
        Add("weather-rule", 1, () => DisastersTests.Weather.RuleTests.Run(Check));
        Add("surge", 45, () => DisastersTests.Weather.SurgeTests.Run(Check));
        Add("tsunami-plan", 50, () => DisastersTests.TsunamiPlanTests.Run(Check));
        Add("surge-front", 30, () => DisastersTests.Weather.SurgeFrontTests.Run(Check));
        Add("surge-sea", 20, () => DisastersTests.Weather.SurgeSeaTests.Run(Check));
        Add("tsunami-event", 30, () => DisastersTests.TsunamiEventTests.Run(Check));
        Add("tsunami-escape", 20, () => DisastersTests.TsunamiEscapeTests.Run(Check));
        Add("float", 15, () => DisastersTests.FloatTests.Run(Check));
        Add("climbout", 1, () => DisastersTests.Weather.ClimbOutTests.Run(Check));
        Add("mess", 5, () => DisastersTests.MessTests.Run(Check));
        Add("goo", 2, () => DisastersTests.GooTests.Run(Check));
        Add("cover", 2, () => DisastersTests.CoverTests.Run(Check));
        Add("blob", 4, () => DisastersTests.BlobTests.Run(Check));
        Add("walls", 1, () => DisastersTests.WallTests.Run(Check));
        Add("land", 2, () => DisastersTests.LandTests.Run(Check));
        Add("fog", 1, () => DisastersTests.FogTests.Run(Check));
        Add("goopool", 2, () => DisastersTests.PoolTests.Run(Check));
        Add("goo sounds", 1, () => DisastersTests.GooSoundTests.Run(Check));
        Add("goo trucks", 1, () => DisastersTests.TruckTests.Run(Check));
        Add("goo drive", 1, () => DisastersTests.DriveTests.Run(Check));
        Add("shore", 5, () => DisastersTests.Weather.ShoreTests.Run(Check));
        Add("spout", 5, () => SpoutTests.Run(Check));
        Add("perf", 1, () => PerfTests.Run(Check));
        Add("bridge", 5, () => DisastersTests.Weather.BridgeTests.Run(Check));
        Add("holes", 10, () => DisastersTests.Weather.HoleTests.Run(Check));
        foreach (var kind in new[] { TornadoKind.Normal, TornadoKind.Super })
        {
            var k = kind;
            bool super = k == TornadoKind.Super;
            Add($"plans-{k}", super ? 55 : 15, () => { Kind = k; Console.WriteLine($"--- {k}"); B1B2(); Summoned(); B3(); });
            Add($"rebuild-{k}", super ? 16 : 6, () => { Kind = k; Rebuild(); });
            Add($"reaim-{k}", super ? 63 : 20, () => { Kind = k; ReAim(); });
            Add($"frames-{k}", 50, () => { Kind = k; B5(); });
        }
        Add("terrain", 3, () => { Console.WriteLine("---"); Terrain(); });
        Add("start", 2, () => { Kind = TornadoKind.Super; StartRule(); });
        units.Add(new Unit
        {
            Name = "weather-sea", Alone = true, Run = () =>
            {
                DisastersTests.Weather.WaveTests.Run(Check);
                DisastersTests.Weather.SeaTests.Run(Check);
                DisastersTests.Weather.SprayTests.Run(Check);
                DisastersTests.Weather.TippingTests.Run(Check);
                DisastersTests.Weather.SeaPartsTests.Run(Check);
                DisastersTests.Weather.SurgeTests.Timed(Check);
                DisastersTests.Weather.SurgeFrontTests.Timed(Check);
                DisastersTests.Weather.PlaneTests.Run(Check);
            },
        });
        return units;
    }

    private static void PrintCount(PropCount c) => Console.WriteLine(CountMark + string.Join(" ",
        c.Worst.ToString("R", CultureInfo.InvariantCulture), c.Pops, c.Inside, c.Samples));

    private static PropCount ReadCount(string line)
    {
        var v = line.Substring(CountMark.Length).Split(' ');
        return new PropCount { Worst = double.Parse(v[0], CultureInfo.InvariantCulture), Pops = int.Parse(v[1]),
                               Inside = long.Parse(v[2]), Samples = long.Parse(v[3]) };
    }

    private static int RunUnit(string name)
    {
        Units().Single(u => u.Name == name).Run();
        Console.WriteLine(FailedMark + _failed);
        return 0;
    }

    private static int RunAll()
    {
        var units = Units();
        using var slots = new SemaphoreSlim(AtOnce);
        var running = new Dictionary<string, Task<(string Out, string Error, int Code)>>();
        foreach (var unit in units.Where(u => !u.Alone).OrderByDescending(u => u.Cost))
        {
            slots.Wait();
            running[unit.Name] = Task.Run(() =>
            {
                try { return Spawned(unit.Name); }
                finally { slots.Release(); }
            });
        }
        var halves = new List<PropCount>();
        foreach (var unit in units)
        {
            var (output, error, code) = unit.Alone ? Spawned(unit.Name) : running[unit.Name].Result;
            int? failed = null;
            foreach (var line in output.Split('\n'))
            {
                if (line.StartsWith(FailedMark)) failed = int.Parse(line.Substring(FailedMark.Length));
                else if (line.StartsWith(CountMark)) halves.Add(ReadCount(line.TrimEnd()));
                else if (line.Length > 0) Console.WriteLine(line.TrimEnd('\r'));
            }
            // A unit that stopped half way fails the run, whatever it had printed.
            if (failed == null || code != 0) Check($"unit {unit.Name} ran to its end", false, $"exit {code}: {error.Trim()}");
            else _failed += failed.Value;
            if (unit.Name == "props-super-2")
            {
                if (halves.Count == 2) B50B51Checks(true, halves[0].Add(halves[1]));
                else Check("B50 super: both halves of the seeds counted", false, $"{halves.Count} of 2");
            }
        }
        Console.WriteLine(_failed == 0 ? "RESULT PASS" : "RESULT FAIL " + _failed);
        return _failed == 0 ? 0 : 1;
    }

    private static (string, string, int) Spawned(string unit)
    {
        // Run as its own program or under the dotnet host.
        var host = Environment.ProcessPath;
        var start = new ProcessStartInfo(host) { RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
        if (System.IO.Path.GetFileNameWithoutExtension(host) == "dotnet") start.ArgumentList.Add(typeof(Tests).Assembly.Location);
        start.ArgumentList.Add("--unit");
        start.ArgumentList.Add(unit);
        using var process = Process.Start(start);
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (output, error.Result, process.ExitCode);
    }
}
