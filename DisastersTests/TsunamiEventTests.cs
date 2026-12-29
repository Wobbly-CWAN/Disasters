using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Tsunami;
using Disasters.Water;
using Disasters.Weather;

namespace DisastersTests;

/// <summary>The tsunami as an event, without the game: a stop at any time (B924) and the refusals (B925).</summary>
internal static class TsunamiEventTests
{
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Refusals();
        ByItself();
        OwnSize();
        EndsWithTheWave();
        AlwaysSirens();
        Covered();
        Sirens();
        SeaDepth.Load();
        if (SeaDepth.Error != null) check("B924 the bed map is there to run over", false, SeaDepth.Error);
        else
        {
            Stops();
            ClimbUnderTheSurge();
        }
    }

    private static void Covered()
    {
        _check("B929 a surge's water has what stands 9 m under it, and not what is over it or on damp ground",
            GuardRules.UnderSurge(9, 48, 39) && !GuardRules.UnderSurge(9, 48, 49) && !GuardRules.UnderSurge(0.2, 48, 39), "");
        // A moored boat at the flat sea over a bed at 0.8, drawn back; one riding at 48; land the drawn-back sea never had.
        double drawn = HangRules.SurgeWater(TsunamiPlan.Low, 0.8), riding = HangRules.SurgeWater(48, 0.8), land = HangRules.SurgeWater(-1.5, 39);
        _check("B930 during a surge a boat at the flat sea or on the wave has water under it, and dry land none",
            drawn == Sea.Flat && riding == 48 && double.IsNaN(land), $"{drawn:F1}, {riding:F1}, {land:F1}");
    }

    private static void Sirens()
    {
        var wrong = new List<string>();
        var sides = new HashSet<int>();
        foreach (TsunamiSize size in Enum.GetValues(typeof(TsunamiSize)))
            for (uint seed = 1; seed <= 24; seed++)
            {
                sides.Add((int)(Surge.Side(seed) / 30));
                var plan = new TsunamiPlan(seed, size);
                // The nominal times, and a shore so far out that the launch waits for nothing.
                foreach (var shore in new[] { TsunamiPlan.NominalShore, 150.0 })
                {
                    plan.Set(shore, shore + 100);
                    for (double age = 0; age < plan.Begins(FloodPhase.After) + 10; age += 0.5)
                        if (plan.SirensAt(age) != age < 30) { wrong.Add($"{size} seed {seed} at {age:F1}"); break; }
                    if (plan.Begins(FloodPhase.Climb) < TsunamiPlan.LeastToShore) wrong.Add($"{size} seed {seed}: warning too short");
                }
            }
        var flood = new FloodPlan(1, FloodSize.Big);
        double last = flood.Begins(FloodPhase.Climb) - 0.5;
        if (!flood.SirensAt(last) || flood.SirensAt(last + 1)) wrong.Add("the flood's don't last its warning");
        _check("B931 a tsunami's sirens sound from 0 to 30 s only, every size and side; a flood's as long as its warning",
            wrong.Count == 0 && sides.Count >= 3, $"{sides.Count} sides; " + string.Join(", ", wrong.Take(4)));
    }

    // A surge stands 48 m over a street while the level is still the drawn-back one.
    private static void ClimbUnderTheSurge()
    {
        const double street = 39, roof = 48.5, x = -284, z = -213, now = 1000;
        var plan = new TsunamiPlan(12, TsunamiSize.City);
        Sea.SurgeBuild(Sea.SurgeOrder(), Surge.Side(12), plan.Peak);
        Sea.SetLevel(TsunamiPlan.Low);
        Sea.SurgeTime(Sea.Built.Arrival(x, z) + 25, 1, now);
        double calm = Sea.LevelAt(x, z, now);
        var ledges = new[]
        {
            Ledge(street), Ledge(street), Ledge(roof), Ledge(roof),
        };
        int under = ClimbRules.Pick(ledges, ledges.Length, roof + 1, TsunamiPlan.Low, out _);
        int picked = ClimbRules.Pick(ledges, ledges.Length, roof + 1, calm, out _);
        Sea.SurgeDrop();
        Sea.SetLevel(Sea.Flat);
        _check("B928 under a surge a climb takes the roof at the water and never the street under it",
            calm > 45 && under == 0 && picked == 2,
            $"water {calm:F1} over a street at {street}: by the level it picks ledge {under}, by the water {picked}");
    }

    private static ClimbRules.Sample Ledge(double top) => new ClimbRules.Sample { Hit = true, Top = top, Up = 1, Room = true };

    private static string Outside(string name)
    {
        using var stream = typeof(TsunamiEventTests).Assembly.GetManifestResourceStream("rule/outside/" + name);
        return stream == null ? "" : new System.IO.StreamReader(stream).ReadToEnd();
    }

    private static void Refusals()
    {
        var wrong = new List<string>();
        var fine = new FloodFacts
        {
            Active = true, Island = true, Floods = true, Mapped = true, Asked = true, Player = new TargetPlayer { HasPosition = true },
        };
        void Want(string name, string text, FloodFacts f, bool tsunami)
        {
            f.Tsunami = tsunami;
            var got = FloodRefusals.Of(f);
            if (got != text) wrong.Add($"{(tsunami ? "tsunami" : "flood")} {name}: {got ?? "allowed"}");
        }
        var f = fine;
        Want("with nothing on", null, f, true);
        f.Live = f.HighWaterOn = true;
        Want("while one runs", FloodTexts.Already, f, true);
        Want("while one runs", FloodTexts.Already, f, false);
        f.GoingDown = true;
        Want("while one goes down", FloodTexts.Clearing, f, true);
        Want("while one goes down", null, f, false);
        f.SurgeLive = true;
        Want("while a stopped tsunami's water goes", FloodTexts.Already, f, false);
        Want("while a stopped tsunami's water goes", FloodTexts.Clearing, f, true);
        f.SurgeLive = false;
        f.PuttingBack = true;
        Want("in the put-back", FloodTexts.Clearing, f, true);
        f = fine;
        f.HighWaterOn = true;
        Want("with the water not put back", FloodTexts.Clearing, f, true);
        f = fine;
        f.Online = "not online";
        Want("online", "not online", f, true);
        f = fine;
        f.Island = false;
        Want("off the island", FloodTexts.NotIsland, f, true);
        f = fine;
        f.Player.Dead = true;
        Want("dead", FloodTexts.Dead, f, true);
        f = fine;
        f.Floods = false;
        Want("switched off", TsunamiTexts.Off, f, true);
        Want("switched off", FloodTexts.Off, f, false);
        string source = Outside("Flood/FloodEvent.cs");
        if (!source.Contains("Floods = kind == WaterKind.Tsunami ? Settings.Tsunamis.Value : Settings.Floods.Value,")) wrong.Add("Floods off refuses a tsunami");
        if (!source.Contains("SurgeLive = Weather.ModSea.SurgeLive,")) wrong.Add("the surge isn't asked about");
        if (!Outside("Tsunami/TsunamiFront.cs").Contains("Weather.ModSea.Dry?.Invoke(at) == true")) wrong.Add("a dry place knocks out");
        _check("B925 the tsunami's refusals are the table's", wrong.Count == 0, string.Join("; ", wrong));
    }

    private static void ByItself()
    {
        var f = new FloodFacts
        {
            Active = true, Island = true, Floods = true, Mapped = true, Tsunami = true, Player = new TargetPlayer { HasPosition = true },
        };
        var wrong = new List<string>();
        foreach (var job in new[] { JobKind.None, JobKind.Good, JobKind.Partly, JobKind.Alone })
            if (FloodRefusals.CanStart(f, job, out string why) != (job == JobKind.None)) wrong.Add($"job {job}: {why ?? "allowed"}");
        f.Live = f.HighWaterOn = true;
        if (FloodRefusals.CanStart(f, JobKind.None, out _)) wrong.Add("while one runs");
        f.GoingDown = true;
        if (FloodRefusals.CanStart(f, JobKind.None, out _)) wrong.Add("from water going down");
        _check("B957 a tsunami by itself: never on a job, never from water going down", wrong.Count == 0, string.Join("; ", wrong));
    }

    private static void OwnSize()
    {
        double least = double.MaxValue, most = 0;
        for (uint seed = 1; seed <= 2000; seed++)
        {
            double peak = new TsunamiPlan(seed, TsunamiPlan.Own).Peak;
            least = Math.Min(least, peak);
            most = Math.Max(most, peak);
        }
        bool asked = Outside("Flood/FloodEvent.cs").Contains("Size = TsunamiPlan.Own")
            && Outside("RandomEvents.cs").Contains("FloodEvent.StartTsunami(");
        _check("B958 one that comes by itself is a City one",
            TsunamiPlan.Own == TsunamiSize.City && least >= 47 && most <= 51 && asked, $"peaks {least:F2} to {most:F2}, asked for {asked}");
    }

    private static void EndsWithTheWave()
    {
        var wrong = new List<string>();
        foreach (var phase in new[] { FloodPhase.Warning, FloodPhase.Climb, FloodPhase.Streets })
            if (!TsunamiPlan.Sweeps(phase)) wrong.Add($"not in {phase}");
        foreach (var phase in new[] { FloodPhase.High, FloodPhase.Fall, FloodPhase.After })
            if (TsunamiPlan.Sweeps(phase)) wrong.Add($"still in {phase}");
        double drain = Math.Abs(Currents.Speed(-0.5));
        if (!Outside("Flood/FloodEvent.cs").Contains("TsunamiPlan.Sweeps(_run.Phase)")) wrong.Add("the event doesn't ask");
        _check("B959 the strong current ends with the wave", wrong.Count == 0 && Math.Abs(drain - 1.68) <= 0.001,
            $"drain {drain:F3} m/s; " + string.Join(", ", wrong));
    }

    private static void AlwaysSirens() => _check("B960 a tsunami always gets the sirens",
        Outside("Flood/FloodEvent.cs").Contains("_siren = plan.WarningTime > 0 && (wave != null || Sirens.Free);"), "");

    // The stop as the event and high water make it: the surge's water goes over 29 s while the level eases to the flat sea.
    private static void Stops()
    {
        const double step = 0.02, now = 500;
        string water = Outside("Water/HighWater.cs"), events = Outside("Flood/FloodEvent.cs");
        _check("B924 the stop is the one modelled here",
            water.Contains("StopAtLeast = 30f, StopPerMetre = 1f / 3f;") && events.Contains("if (surging) Weather.ModSea.SurgeEnd(TsunamiPlan.StopOver);")
            && events.Contains("else if (wave) HighWater.StopSoon(TsunamiPlan.StopOver);"), "");
        var random = new Random(924);
        var places = new (double X, double Z)[120];
        for (int n = 0; n < places.Length; n++)
            places[n] = n % 3 == 0 ? (-250 + 750 * random.NextDouble(), -430 + 530 * random.NextDouble())
                : n % 3 == 1 ? (-600 + 1200 * random.NextDouble(), -750 + 350 * random.NextDouble())
                : (-1400 + 2800 * random.NextDouble(), -1400 + 2800 * random.NextDouble());
        var was = new double[places.Length];
        var front = new bool[places.Length];
        var wrong = new List<string>();
        double most = 0, longest = 0;
        int stops = 0, live = 0;
        foreach (var (seed, size) in new[] { (7u, TsunamiSize.Beach), (8u, TsunamiSize.City), (9u, TsunamiSize.Farm) })
        {
            var plan = new TsunamiPlan(seed, size);
            Sea.SurgeBuild(Sea.SurgeOrder(), Surge.Side(seed), plan.Peak);
            var surge = Sea.Built;
            plan.Set(surge.Shore, surge.Covered);
            for (double age = 0; age < plan.Begins(FloodPhase.After); age += 5, stops++)
            {
                Sea.SurgeBuild(Sea.SurgeOrder(), Surge.Side(seed), plan.Peak);
                surge = Sea.Built;
                double from = plan.LevelAt(age);
                Sea.SetLevel(from);
                // From High on the level is the water, and the surge is gone.
                if (age < plan.Begins(FloodPhase.High)) Sea.SurgeTime(age - plan.Launch, 1, now);
                else Sea.SurgeDrop();
                for (int n = 0; n < places.Length; n++) (was[n], front[n]) = Read(surge, places[n], now);
                if (Sea.SurgeLive)
                {
                    live++;
                    Sea.SurgeEnd(TsunamiPlan.StopOver);
                }
                double over = Math.Max(TsunamiPlan.StopOver, (from - Sea.Flat) / 3);
                longest = Math.Max(longest, over);
                for (int k = 1; k <= 1501; k++)
                {
                    Sea.SetLevel(PutBackRules.Eased(from, k * step / over));
                    Sea.SurgeStep(step);
                    for (int n = 0; n < places.Length; n++)
                    {
                        var (y, passing) = Read(surge, places[n], now + k * step);
                        if (!passing && !front[n]) most = Math.Max(most, Math.Abs(y - was[n]));
                        (was[n], front[n]) = (y, passing);
                    }
                }
                if (Sea.Level != Sea.Flat || Sea.Surging != null || was.Any(y => y != Sea.Flat))
                    wrong.Add($"{size} at {age:F0} s: {Sea.Level:F2}{(Sea.Surging != null ? ", a surge is left" : "")}");
            }
        }
        Sea.SurgeDrop();
        Sea.SetLevel(Sea.Flat);
        _check("B924 a stop from every 5th second ends at the flat sea in 30 s, no step over 0.3 m outside the front",
            wrong.Count == 0 && longest <= 30 && most <= 0.3 && live > 50,
            $"{stops} stops, {live} with a surge, {most:F3} m a step at most, over {longest:F0} s" +
            (wrong.Count == 0 ? "" : ": " + string.Join("; ", wrong.Take(4))));
    }

    private static (double Y, bool Front) Read(Surge surge, (double X, double Z) at, double t)
    {
        var there = Sea.Surging;
        return (Sea.LevelAt(at.X, at.Z, t), there != null && surge.InFront(at.X, at.Z, there.At(t)));
    }
}
