using System;
using System.Linq;
using Disasters;

/// <summary>The air raid sirens' plan: one after another, each its own way, down again, and heard all over the island
/// (B180 to B187); and the rumble (B188).</summary>
internal static class SirenTests
{
    private const double Dt = 1.0 / 60;

    internal static void Run(Action<string, bool, string> check)
    {
        int n = SirenPlan.Sites.Length;
        var all = Enumerable.Range(0, n).Select(i => new SirenPlan(i)).ToArray();
        foreach (var s in all) { var site = SirenPlan.Sites[s.Index]; s.Start(0, Math.Sqrt(site.X * site.X + site.Z * site.Z)); }
        // Five minutes, stopped at 240 s, listened to from the town.
        var first = new double[n];
        var silent = new double[n];
        double fewest = n, jump = 0, highest = 0;
        for (int k = 0; k < 300 * 60; k++)
        {
            double t = k * Dt;
            if (k == 240 * 60) foreach (var s in all) s.Stop(t);
            int sounding = 0;
            foreach (var s in all)
            {
                double before = s.Speed;
                s.Step(t, Lag(s, -230, -170), Dt);
                jump = Math.Max(jump, Math.Abs(s.Speed - before));
                highest = Math.Max(highest, s.Speed);
                double level = SirenPlan.Level(s.Speed);
                if (level > 0.5 && first[s.Index] == 0) first[s.Index] = t;
                if (level > 0.003) { sounding++; silent[s.Index] = t; }
            }
            if (t > 30 && t < 240) fewest = Math.Min(fewest, sounding);
        }
        var starts = first.OrderBy(x => x).ToArray();
        check("B180 they wind up one after another, all before the shortest buildup is over",
              starts[0] > 0.5 && starts[0] < 5 && starts[n - 1] < 26 && starts[n - 1] - starts[0] > 6, $"first {starts[0]:F1} s, last {starts[n - 1]:F1} s");
        check("B181 some always sound, though each rests", fewest >= n / 2, $"{fewest} of {n} at the fewest");
        check("B182 no jumps in pitch", jump < 0.03 && highest <= 1, $"{jump:F4} a frame at most");
        check("B183 all quiet within 45 s of the stop, one after another", silent.Max() < 285 && silent.Max() - silent.Min() > 5,
              $"{silent.Min() - 240:F0} to {silent.Max() - 240:F0} s after it");
        int close = 0;
        for (int i = 0; i < n; i++)
            for (int j = 0; j < i; j++)
                if (SirenPlan.Sites[i].Tone == SirenPlan.Sites[j].Tone && Math.Abs(all[i].Tune - all[j].Tune) < 1e-4) close++;
        check("B184 no two alike", close == 0 && all.All(s => Math.Abs(s.Tune - 1) <= 0.04), $"{close} pairs in the same tune");
        bool falls = true;
        for (int d = 0; d < 3200; d += 10) falls &= SirenPlan.Gain(d + 10) <= SirenPlan.Gain(d) + 1e-9;
        check("B185 quieter with distance, silent at 3 km", falls && SirenPlan.Gain(3000) == 0 && SirenPlan.Gain(10) == 1, "");
        double worst = 0;
        foreach (var a in SirenPlan.Sites)
            worst = Math.Max(worst, SirenPlan.Sites.Where(b => b.Name != a.Name).Min(b => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z))));
        check("B186 every siren has another in hearing", worst < 1000, $"{worst:F0} m to the next at most");
        // A new tornado while they run down.
        var again = new SirenPlan(0);
        again.Start(0, 100);
        for (double t = 0; t < 40; t += Dt) again.Step(t, 0, Dt);
        again.Stop(40);
        for (double t = 40; t < 60; t += Dt) again.Step(t, 0, Dt);
        double low = again.Speed;
        again.Start(60, 100);
        for (double t = 60; t < 69; t += Dt) again.Step(t, 0, Dt);
        check("B187 winds up again from where it was", low > 0.1 && low < 0.8 && again.Speed > 0.9, $"{low:F2} to {again.Speed:F2}");
        Rumble(check);
    }

    private static void Rumble(Action<string, bool, string> check)
    {
        bool ok = true;
        double carries = double.MaxValue;
        foreach (double h in new[] { 50.0, 78, 120, 440, 520 })
            for (int d = 0; d < 4000; d += 20)
            {
                ok &= TornadoSound.RumbleGain(d + 20, h, 1, 0) <= TornadoSound.RumbleGain(d, h, 1, 0) + 1e-9;
                // Against the wind events' own fall, from 500 m on.
                if (d == 1500) carries = Math.Min(carries, TornadoSound.RumbleGain(d, h, 1, 0) / TornadoSound.RumbleGain(500, h, 1, 0) / (TornadoSound.Gain(d, h, 1, h > 200) / TornadoSound.Gain(500, h, 1, h > 200)));
            }
        double near = TornadoSound.RumbleGain(100, 440, 1, 0) / TornadoSound.RumbleGain(100, 78, 1, 0);
        check("B188 the rumble falls with distance, more for a super, nothing with no wind",
              ok && near > 1.4 && carries > 1 && TornadoSound.RumbleGain(100, 440, 0, 1) == 0 && TornadoSound.RumbleGain(4000, 440, 1, 0) == 0,
              $"super {near:F2} times a normal one's; 1500 m against 500 m: {carries:F2} of the wind's own fall");
    }

    private static double Lag(SirenPlan s, double x, double z)
    {
        var site = SirenPlan.Sites[s.Index];
        return Math.Min(SirenPlan.MostLag, Math.Sqrt((site.X - x) * (site.X - x) + (site.Z - z) * (site.Z - z)) / SirenPlan.SoundSpeed);
    }
}
