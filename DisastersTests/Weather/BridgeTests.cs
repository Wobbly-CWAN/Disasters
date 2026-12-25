using System;
using System.Collections.Generic;
using System.Linq;
using Disasters.Weather;

namespace DisastersTests.Weather;

/// <summary>The softer change between the game's water and ours (plan-water-bridge-f1), without the game: when our sea is
/// given back.</summary>
internal static class BridgeTests
{
    private const double Dt = 0.02;
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        HandBack();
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
