using System;
using Disasters.Weather;
using V3 = Disasters.Weather.V3;

namespace DisastersTests.Weather;

/// <summary>A surge's current as everything meets it: B951 and B952. Part of the surge-sea unit.</summary>
internal static class CurrentTests
{
    internal static void Run(Action<string, bool, string> check, Surge surge)
    {
        // The setting doubles it, never past 30 m/s of the surge's own.
        const double now = 500;
        double was = Disasters.Weather.Tuning.SurgeCurrent;
        double[] most = new double[2];
        // Without the storm's waves, so that all the water's speed is the surge's own.
        WaveField.Set(0, 1);
        for (int n = 0; n < 2; n++)
        {
            Disasters.Weather.Tuning.SurgeCurrent = n + 1;
            foreach (var (x, z) in new[] { (0.0, -1200.0), (60.0, -425.0), (-283.6, -212.5) })
                for (double s = surge.Arrival(x, z) - 30; s < surge.Arrival(x, z) + 50; s += 0.1)
                {
                    Sea.SurgeTime(s, 1, now);
                    Sea.At(x, z, now, null, out var water);
                    most[n] = Math.Max(most[n], Math.Sqrt(water.Ux * water.Ux + water.Uz * water.Uz));
                }
        }
        Disasters.Weather.Tuning.SurgeCurrent = was;
        check("B946 at twice the current the sea never has the surge's water over 30 m/s", most[1] <= 30.01 && most[1] > most[0] * 1.2,
              $"{most[0]:F1} m/s at most at 1, {most[1]:F1} at 2");

        Sea.Drift = (double x, double z, out double vx, out double vz) => { vx = 1; vz = 2; };
        var still = Sea.Sweep(3, 4);
        Sea.Sweeps = true;
        var swept = Sea.Sweep(3, 4);
        Sea.Sweeps = false;
        Sea.Drift = null;
        check("B951 a slow flood's current leaves the boats alone, a tsunami's takes them", still.Length == 0 && swept.X == 1 && swept.Z == 2,
              $"{still.Length} then {swept.X},{swept.Z}");

        var fast = PeopleRules.Capped(new V3(30, -7, 40));
        var slow = PeopleRules.Capped(new V3(3, 9, 4));
        check("B952 a person is taken at most 21 m/s sideways, the water's rise as it is",
              Math.Abs(Math.Sqrt(fast.X * fast.X + fast.Z * fast.Z) - 21) < 1e-9 && Math.Abs(fast.Z / fast.X - 4.0 / 3) < 1e-9 && fast.Y == -7
              && slow.X == 3 && slow.Y == 9 && slow.Z == 4, $"{fast.X:F1},{fast.Y},{fast.Z:F1} and {slow.X},{slow.Y},{slow.Z}");
    }
}
