using System;
using System.Collections.Generic;
using System.Linq;
using StopCalm = Disasters.StopCalm;
using Disasters.Flood;
using Disasters.Water;
using Disasters.Weather;

namespace DisastersTests.Weather;

/// <summary>The softer change between the game's water and ours (plan-water-bridge-f1), without the game: when our sea is
/// given back and how long the water keeps the storm's colour.</summary>
internal static class BridgeTests
{
    private const double Dt = 0.02;
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        HandBack();
        Start();
        End();
        Flood();
        Grown();
        ByHand();
        StopAll();
        StopAfterTornado();
        Ignored();
        Wanted();
    }

    private static void StopAll()
    {
        var said = new List<string>();
        bool right = true;
        foreach (var phase in new[] { FloodPhase.Climb, FloodPhase.Streets, FloodPhase.High })
        {
            var plan = new FloodPlan(7, FloodSize.Medium, 1);
            var water = new Water();
            double at = phase == FloodPhase.High ? plan.Begins(phase) + 5 : (plan.Begins(phase) + plan.Begins(phase + 1)) / 2;
            for (double age = 0; age < at; age += Dt)
            {
                water.Sea.Settle(age >= plan.Begins(FloodPhase.High), 0);
                water.Step(2, raised: plan.LevelAt(age));
            }
            double from = plan.LevelAt(at), was = water.Sea.Height, began = was, fastest = 0, low = -1, clear = -1;
            for (int i = 1; i <= 50 * 60; i++)
            {
                double t = i * Dt;
                // As the flood asks each physics step; the sky may still be stormy.
                water.Sea.Settle(true, 30);
                water.Step(2, raised: t < 30 ? PutBackRules.Eased(from, t / 30) : (double?)null);
                fastest = Math.Max(fastest, Math.Abs(water.Sea.Height - was) / Dt);
                was = water.Sea.Height;
                if (low < 0 && was < 0.2) low = t;
                if (clear < 0 && !water.Colour.Any) clear = t;
            }
            right &= low >= 0 && low <= 32 && clear >= 0 && clear <= 45 && fastest <= 1 + 1e-9;
            said.Add($"{phase}: from {began:F1} m, under 0.2 at {low:F0} s, no colour at {clear:F0} s, {fastest:F2} m/s");
        }
        _check("B634 Stop all calms the waves in 30 s and takes the colour in 45, no faster than 1 m/s", right, string.Join("; ", said));
    }

    // "Stop all" on a tornado: the storm is gone from the sky at once, the weather the sea has read half a second later.
    private static void StopAfterTornado()
    {
        var said = new List<string>();
        bool right = true;
        foreach (bool stopped in new[] { true, false })
            foreach (double ours in stopped ? new[] { 0.0, 3 } : new[] { 0.0 })
            {
                var water = Stormy();
                var calm = new StopCalm();
                if (stopped) calm.Stopped(100);
                double low = -1, clear = -1;
                for (int i = 1; i <= 50 * 60; i++)
                {
                    double t = i * Dt;
                    if (calm.Step(100 + t, false) is bool hurry) water.Sea.Settle(hurry && t < ours, hurry ? StopCalm.Seconds : 0);
                    water.Step(t < ours + 0.5 ? 2 : 0);
                    if (low < 0 && water.Sea.Height < 0.2) low = t;
                    if (clear < 0 && !water.Colour.Any) clear = t;
                }
                right &= stopped ? low >= 0 && low <= 34 && clear >= 0 && clear <= 48 : low < 0;
                said.Add($"{(stopped ? "stopped" : "by itself")}, sky clear after {ours:F0} s: under 0.2 at {low:F0} s, no colour at {clear:F0} s");
            }
        var waits = new StopCalm();
        waits.Stopped(100);
        right &= waits.Step(101, false) == true && waits.Step(102, true) == false && waits.Step(103, false) == null;
        string engine = Outside("Engine.cs");
        right &= System.Text.RegularExpressions.Regex.IsMatch(engine, @"static void StopAll\(\)\s*\{[^}]*_calm\.Stopped\(")
                 && engine.Contains("CalmSea();") && engine.Contains("Weather.ModSea.Settle(");
        _check("B640 Stop all calms the sea after a tornado too; one that ends by itself leaves it the slow way", right, string.Join("; ", said));
    }

    private static string Outside(string name)
    {
        using var stream = typeof(BridgeTests).Assembly.GetManifestResourceStream("rule/outside/" + name);
        return stream == null ? "" : new System.IO.StreamReader(stream).ReadToEnd();
    }

    private static void Ignored()
    {
        var water = Stormy();
        water.Sea.Settle(true, 0);
        water.Run(178, 2);
        double before = water.Sea.Strength;
        water.Run(3, 2);
        double after = water.Sea.Strength;
        water.Sea.Settle(false, 0);
        water.Run(45, 2);
        _check("B636 a storm that is ignored lets the sea calm in 180 s, and counts again afterwards",
               before > 0 && after <= 0 && water.Sea.Strength > 0.9, $"{before:F3} at 178 s, {after:F3} at 181; {water.Sea.Strength:F2} 45 s after");
    }

    private static void Wanted()
    {
        var wrong = new List<string>();
        var seen = new List<FloodPhase>();
        var run = new FloodRun(new FloodPlan(3, FloodSize.Small, 1), 1);
        while (run.Phase != FloodPhase.After)
        {
            run.Step(0.5);
            if (!seen.Contains(run.Phase)) seen.Add(run.Phase);
            if (run.StormWanted != (run.Phase <= FloodPhase.High)) wrong.Add($"{run.Phase} at {run.Age:F0} s");
        }
        foreach (var phase in seen.Where(p => p != FloodPhase.After))
        {
            var stopped = new FloodRun(new FloodPlan(3, FloodSize.Small, 1), 1);
            while (stopped.Phase < phase) stopped.Step(0.5);
            stopped.Stop(FloodStop.Asked);
            if (stopped.StormWanted || stopped.WarningLevel > 0) wrong.Add($"still wanted stopped in {phase}");
        }
        _check("B638 a flood wants its storm from the warning through High, not in the fall and not once stopped",
               wrong.Count == 0 && seen.Count == 6, wrong.Count == 0 ? string.Join(" ", seen) : string.Join("; ", wrong.Take(3)));
    }

    // The sea's two clocks together, as Sea.Tick runs them.
    private sealed class Water
    {
        internal readonly SeaStrength Sea = new SeaStrength();
        internal readonly SeaColour Colour = new SeaColour();

        internal double Share => Colour.Share;

        internal void Step(double weather, double now = 0, bool allowed = true, double? raised = null, double dt = Dt)
        {
            Sea.Tick(dt, allowed, weather, now, Tuning.WaveTime, 1, Tuning.WaveCalm, Tuning.WaveRain, Tuning.WaveStorm, Tuning.WaveDisaster);
            Colour.Tick(dt, allowed, Sea.Height, SeaColour.Hold(raised.HasValue, raised ?? 6.5), now > 0, Sea.Hurried);
        }

        internal void Run(double seconds, double weather, double now = 0, bool allowed = true)
        {
            for (int i = (int)Math.Round(seconds / Dt); i > 0; i--) Step(weather, now, allowed);
        }
    }

    // A storm that has run until the sea and its colour are settled.
    private static Water Stormy()
    {
        var water = new Water();
        water.Run(200, 2);
        return water;
    }

    private static void Start()
    {
        var water = new Water();
        var at = new double[131];
        for (int second = 1; second <= 130; second++)
        {
            water.Run(1, 2);
            at[second] = water.Share;
        }
        double step = Enumerable.Range(5, 126).Max(i => at[i] - at[i - 5]);
        _check("B631 as a storm starts the colour comes slowly, about half at 75 s and all of it at 125 s",
               at[45] < 0.05 && at[75] >= 0.4 && at[75] <= 0.6 && at[125] >= 1 - 1e-9 && step <= 0.15,
               $"{at[45]:F2} at 45 s, {at[60]:F2} at 60, {at[75]:F2} at 75, {at[90]:F2} at 90, {at[125]:F2} at 125; most in 5 s {step:F2}");
    }

    private static void End()
    {
        var water = Stormy();
        var at = new double[176];
        for (int second = 1; second <= 175; second++)
        {
            water.Run(1, 0);
            at[second] = water.Share;
        }
        _check("B632 after a storm the colour stays long and is gone at 175 s",
               at[60] > 0.7 && at[90] >= 0.4 && at[90] <= 0.65 && at[175] <= 0,
               $"{at[60]:F2} at 60 s, {at[90]:F2} at 90, {at[120]:F2} at 120, {at[175]:F2} at 175");
    }

    private static void Flood()
    {
        const double step = 0.1;
        var wrong = new List<string>();
        int runs = 0;
        double least = 1;
        foreach (double length in new[] { 0.5, 1.0, 2.0 })
            foreach (var size in new[] { FloodSize.Small, FloodSize.Medium, FloodSize.Big })
                for (uint seed = 1; seed <= 20; seed++, runs++)
                {
                    var plan = new FloodPlan(seed, size, length);
                    var water = new Water();
                    double high = plan.Begins(FloodPhase.High), mine = 1, low = double.NaN;
                    for (double age = 0; age < plan.Begins(FloodPhase.After); age += step)
                    {
                        double level = plan.LevelAt(age);
                        // The storm stays in the sky through High, and the flood has the sea ignore it from then.
                        water.Sea.Settle(age >= high, 0);
                        water.Step(age < plan.Begins(FloodPhase.Fall) ? 2 : 0, raised: level, dt: step);
                        if (age < high) continue;
                        if (level < 20) { low = level; break; }
                        mine = Math.Min(mine, water.Share);
                    }
                    least = Math.Min(least, mine);
                    if (mine < 1 - 1e-9) wrong.Add($"{size} {seed} x{length}: down to {mine:F2}");
                    else if (double.IsNaN(low)) wrong.Add($"{size} {seed} x{length}: never under 20 m");
                }
        _check("B633 a flood's water has all of the colour from High until it is under 20 m", wrong.Count == 0,
               wrong.Count == 0 ? $"{runs} floods, least {least:F2}" : string.Join("; ", wrong.Take(3)) + $"; {wrong.Count} of {runs}");
    }

    // The mesh of one fill, with its colours and every layer's opacity.
    private static List<byte[]> Filled(double height, double keep)
    {
        var sheet = new WaveSheet();
        WaveGrid.Fill(sheet, new SeaShape(height, 1), -940, -960, 3, new WaveLook
        {
            H = height, Dt = Dt, Foam = 1.4, Ripples = 1, Dark = 1, Keep = keep, Focal = 935, Eye = new V3(-940, 8, -960), Fog = new WaveFog(),
        });
        var all = new List<byte[]> { (byte[])sheet.Colours.Clone() };
        all.AddRange(sheet.Alpha.Select(a => (byte[])a.Clone()));
        foreach (var floats in new[] { sheet.Positions, sheet.Normals, sheet.Uv })
        {
            var bytes = new byte[floats.Length * 4];
            Buffer.BlockCopy(floats, 0, bytes, 0, bytes.Length);
            all.Add(bytes);
        }
        return all;
    }

    // The ripples' and streaks' opacity, over all four layers.
    private static long Layered(List<byte[]> mesh) => mesh.Skip(1).Take(4).Sum(a => a.Sum(b => (long)b));

    private static void Grown()
    {
        SeaDepth.Load();
        var said = new List<string>();
        bool right = true;
        foreach (var (height, strength) in new[] { (10.0, 1.81), (12.0, 2.0), (16.0, 3.0) })
        {
            var water = new Water();
            water.Run(100, 0, now: strength);
            bool same = Filled(height, 0).Zip(Filled(height, 0.5)).All(p => p.First.SequenceEqual(p.Second));
            right &= water.Sea.Height >= height - 0.05 && water.Share == 1 && same;
            said.Add($"{water.Sea.Height:F1} m: colour {water.Share:F3}, the mesh {(same ? "the same" : "differs")}");
        }
        long none = Layered(Filled(0.1, 0)), soft = Layered(Filled(0.1, 0.5));
        _check("B635 a grown storm looks as before, and a low raised sea keeps soft ripples", right && soft > none,
               string.Join(", ", said) + $"; layers at 0.1 m {none} without, {soft} with");
    }

    private static void ByHand()
    {
        var water = new Water();
        water.Run(20, 0, now: 3);
        double up = water.Share;
        water.Run(20, 0, now: 1);
        double down = water.Share, want = SeaShape.Smooth(0, 1, (water.Sea.Height - 0.5) / 9.5);
        var off = Stormy();
        off.Run(15, 2, allowed: false);
        _check("B637 a height set by hand and the mod switched off take the colour along within 20 s and 15 s",
               up == 1 && Math.Abs(down - want) < 1e-6 && down < 0.05 && off.Sea.Height <= 0 && !off.Colour.Any,
               $"wavenow 3 after 20 s {up:F2}, then 1 after 20 s {down:F3} at {water.Sea.Height:F1} m; off: {off.Sea.Height:F1} m, {off.Share:F2}");
    }

    private static void Tick(SeaStrength s, double weather, double now = 0, bool allowed = true, double calm = 0.1) =>
        s.Tick(Dt, allowed, weather, now, Tuning.WaveTime, 1, calm, Tuning.WaveRain, Tuning.WaveStorm, Tuning.WaveDisaster);

    private static void HandBack()
    {
        var said = new List<string>();
        bool right = true;
        foreach (double calm in new[] { 0.1f, 0.0, 0.19f, 0.3 })
        {
            var sea = new SeaStrength();
            bool up = false;
            double back = -1;
            for (int i = 0; i < 25000; i++)
            {
                double t = (i + 1) * Dt;
                Tick(sea, t <= 200 ? 2 : 0, calm: calm);
                up = SeaStrength.Up(up, sea.Height, sea.Goal);
                if (t > 200 && !up && back < 0) back = t - 200;
            }
            said.Add($"wavecalm {calm:F2}: {(back < 0 ? "kept" : $"given back after {back:F0} s")}");
            right &= calm < 0.2 ? back >= 0 && back <= 185 && !up : back < 0 && up;
        }
        _check("B630 after a storm our sea is given back once it rests under 0.2 m", right, string.Join(", ", said));
    }
}
