// The water at a tornado's foot, without the game (plan-shore-spout.md): B608 the sea's ring and dent, B609 the spray's
// numbers, and that the dust on the ground over land is as before.
using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Weather;
using V3 = Disasters.V3;

internal static class SpoutTests
{
    private const double Step = 1.0 / 60;

    internal static void Run(Action<string, bool, string> check)
    {
        SeaDepth.Load();
        Sea(check);
        Spray(check);
        Coast(check);
    }

    private static void Sea(Action<string, bool, string> check)
    {
        // Open sea, deep: the island's middle is far off.
        const double cx = -1400, cz = -1400, radius = 12, t = 7.3;
        WaveField.Set(1.5, 1);
        var luck = new Rng(11);
        var places = Enumerable.Range(0, 3000).Select(_ => (X: cx + luck.Range(-60, 60), Z: cz + luck.Range(-60, 60))).ToArray();

        (double H, WavePoint P) Ask((double X, double Z) a)
        {
            Disasters.Weather.Sea.At(a.X, a.Z, t, null, out var p);
            return (WaveField.Height(a.X, a.Z, t), p);
        }

        Stirs.Clear();
        var before = places.Select(Ask).ToArray();
        Stirs.Set(0, cx, cz, radius, 0, 1);
        bool none = Stirs.All == null && places.Select(Ask).Select((a, i) => (a, i)).All(x => x.a.H == before[x.i].H && x.a.P.Y == before[x.i].P.Y
                                                                                  && x.a.P.Gx == before[x.i].P.Gx && x.a.P.Gz == before[x.i].P.Gz);
        check("B608 nothing stirred, the sea has the same bytes", none, $"{places.Length} places");

        Stirs.Set(0, cx, cz, radius, 1, 1);
        var after = places.Select(Ask).ToArray();
        int outside = 0, changed = 0, wrong = 0;
        double apart = 0;
        for (int i = 0; i < places.Length; i++)
        {
            bool far = Math.Sqrt((places[i].X - cx) * (places[i].X - cx) + (places[i].Z - cz) * (places[i].Z - cz)) >= Stirs.Reach * radius;
            if (far) { outside++; if (after[i].H != before[i].H || after[i].P.Gx != before[i].P.Gx) wrong++; }
            else if (after[i].H != before[i].H) changed++;
            apart = Math.Max(apart, Math.Abs(after[i].H - after[i].P.Y));
        }
        check("B608 nothing outside 2.4 radii", outside > 100 && changed > 100 && wrong == 0, $"{wrong} of {outside} outside changed, {changed} inside");
        check("B608 what floats and what is asked are one water", apart < 1e-9, $"{apart:E1} m");

        // The added part alone, on deep water.
        var one = Stirs.All;
        double top = double.MinValue, bottom = double.MaxValue, foam = 0;
        bool finite = true;
        for (double d = 0; d < 2.6; d += 0.02)
            for (double a = 0; a < 6.3; a += 0.05)
                for (double when = 0; when < 2.6; when += 0.65)
                {
                    double y = 0, gx = 0, gz = 0;
                    double white = Stirs.Apply(one, cx + Math.Sin(a) * d * radius, cz + Math.Cos(a) * d * radius, when, Disasters.Weather.Sea.Flat, 0, ref y, ref gx, ref gz, out _);
                    finite &= double.IsFinite(y) && double.IsFinite(gx) && double.IsFinite(gz) && double.IsFinite(white);
                    top = Math.Max(top, y);
                    bottom = Math.Min(bottom, y);
                    foam = Math.Max(foam, white);
                }
        double my = 0, mx = 0, mz = 0;
        Stirs.Apply(one, cx, cz, 0, Disasters.Weather.Sea.Flat, 0, ref my, ref mx, ref mz, out _);
        check("B608 a ring of 0.5 to 1.8 m round a dent, white on it, no number lost at the middle",
              top > 0.5 && top < 1.8 && bottom < -0.3 && foam > 0.5 && foam <= 1 && finite && double.IsFinite(my + mx + mz) && my < -0.3,
              $"{bottom:F2} to {top:F2} m, white {foam:F2}, middle {my:F2} m");

        // Cells too coarse for the ring: calmed and white, not raised.
        double fy = 0, fgx = 0, fgz = 0;
        Stirs.Apply(one, cx + 1.15 * radius, cz, 0, Disasters.Weather.Sea.Flat, 20, ref fy, ref fgx, ref fgz, out _);
        check("B608 a mesh too coarse to draw it is not raised", fy == 0, $"{fy:F3} m at 20 m cells");

        // The places are apart, and the last one taken away leaves nothing.
        Stirs.Set(1, cx + 100, cz, radius, 0.5, 1);
        Stirs.Set(0, cx, cz, radius, 0, 1);
        bool kept = Stirs.All != null && Stirs.All[0].Strength == 0 && Stirs.All[1].Strength == 0.5;
        Stirs.Set(1, cx + 100, cz, radius, 0, 1);
        check("B608 each place by itself, and none left", kept && Stirs.All == null, "");
        Stirs.Clear();
        WaveField.Set(0, 1);
    }

    private static SpoutSource Tornado(int id, bool super, double x, double z, double power = 1) => new SpoutSource
    {
        Id = id, Foot = new V3(x, 0, z), Super = super, Radius = super ? 40 : 12, Funnel = super ? 280 : 50, Tall = super ? 800 : 200, Power = power,
    };

    private static DustEye Eye(double x, double y, double z) =>
        new DustEye { At = new V3(x, y, z), Yaw = 0, Tan = Math.Tan(Math.PI / 6), Aspect = 16.0 / 9 };

    private static readonly Func<double, double, double> Deep = (x, z) => 10, Dry = (x, z) => 0, Flat = (x, z) => 0;
    private static readonly Func<V3, bool> NoLake = _ => false;

    private static void Spray(Action<string, bool, string> check)
    {
        var five = Enumerable.Range(0, 5).Select(i => Tornado(i + 1, true, 60 * i, 40 * i)).ToArray();
        foreach (var (name, setting, slow, limit) in new[] { ("as it is", 1.0, false, 200), ("at spout 2", 2.0, false, 200), ("in slow frames", 1.0, true, 100) })
        {
            int most = 0, sum = 0, steps = 0;
            double cover = 0, mean = 0;
            var owners = new HashSet<int>();
            foreach (double distance in new[] { 30.0, 80, 200 })
            {
                var field = new SpoutField(3);
                var eyes = new[] { Eye(0, 3, -distance), Eye(30, 3, -distance) };
                for (double t = 0; t < 12; t += Step)
                {
                    field.Tick(Step, five, eyes, setting, slow, Deep, Flat, NoLake);
                    most = Math.Max(most, field.Live);
                    foreach (var p in field.Puffs)
                        if (p.Live) owners.Add(p.Tornado);
                    if (t < 3) continue;
                    steps++;
                    sum += field.Live;
                    cover = Math.Max(cover, field.Cover);
                    mean += field.Cover;
                }
            }
            mean /= steps;
            check($"B609 five supertornados {name}: the puffs and what they cover stay inside their limits",
                  most > 20 && most <= limit && cover < 1.5 * SpoutField.CoverCap && mean < SpoutField.CoverCap && owners.Count <= 4,
                  $"at most {most} puffs, {sum / steps} on average, {cover:F2} pictures at most, {mean:F2} on average, {owners.Count} tornados had some");
        }

        var alone = new SpoutField(5);
        var one = new[] { Tornado(1, false, 0, 0) };
        var eye = new[] { Eye(0, 3, -80) };
        for (double t = 0; t < 6; t += Step) alone.Tick(Step, one, eye, 1, false, Deep, Flat, NoLake);
        var parts = new int[3];
        foreach (var p in alone.Puffs)
            if (p.Live) parts[p.Part]++;
        check("B609 one tornado at sea has all three parts and a stir", parts[0] > 30 && parts[1] > 20 && parts[2] > 20 && alone.Wet(1) == 1
              && alone.Stirs[0].Strength > 0.99 && alone.Stirs[1].Strength == 0, $"ring {parts[0]}, drawn up {parts[1]}, drops {parts[2]}");
        one[0].Stopped = true;
        for (double t = 0; t < 3; t += Step) alone.Tick(Step, one, eye, 1, false, Deep, Flat, NoLake);
        check("B609 all gone 3 s after a stop", alone.Live == 0 && alone.Wet(1) == 0 && alone.Stirs.All(s => s.Strength == 0), $"{alone.Live} puffs left");

        for (double t = 0; t < 6; t += Step) alone.Tick(Step, one = new[] { Tornado(2, false, 0, 0) }, eye, 1, false, Deep, Flat, NoLake);
        alone.Tick(Step, new SpoutSource[0], eye, 1, false, Deep, Flat, NoLake);
        check("B609 a tornado that is gone leaves nothing", alone.Live == 0 && alone.Wet(2) == 0 && alone.Stirs.All(s => s.Strength == 0), $"{alone.Live} puffs left");

        var off = new SpoutField(5);
        for (double t = 0; t < 3; t += Step) off.Tick(Step, one, eye, 0, false, Deep, Flat, NoLake);
        check("B609 at spout 0 there is none, and no stir", off.Live == 0 && off.Wet(2) == 0 && off.Stirs.All(s => s.Strength == 0), $"{off.Live} puffs");

        var lake = new SpoutField(5);
        for (double t = 0; t < 4; t += Step) lake.Tick(Step, one, eye, 1, false, Dry, Flat, _ => true);
        check("B609 on a lake there is spray and no stir", lake.Live > 40 && lake.Wet(2) == 1 && lake.Stirs.All(s => s.Strength == 0), $"{lake.Live} puffs");
    }

    private static void Coast(Action<string, bool, string> check)
    {
        var field = new SpoutField(7);
        var one = new[] { Tornado(1, false, 0, 0) };
        var eye = new[] { Eye(0, 3, -80) };
        Func<double, double, double> shore = (x, z) => x < 0 ? 5 : 0;
        for (double t = 0; t < 3; t += Step) field.Tick(Step, one, eye, 1, false, Dry, Flat, NoLake);
        check("B609 over land there is nothing", field.Live == 0 && field.Wet(1) == 0, $"{field.Live} puffs");
        double step = 0, last = 0;
        for (double x = -40; x < 40; x += 5 * Step)
        {
            one[0].Foot = new V3(x, 0, 0);
            field.Tick(Step, one, eye, 1, false, shore, Flat, NoLake);
            if (x > -40) step = Math.Max(step, Math.Abs(field.Wet(1) - last));
            else step = 0;
            last = field.Wet(1);
        }
        check("B609 across the coast the change is eased", step <= Step / SpoutField.EaseSeconds + 1e-9, $"{step:F4} a step at most");
        for (double t = 0; t < 3; t += Step) field.Tick(Step, one, eye, 1, false, shore, Flat, NoLake);
        check("B609 nothing alive on land after 3 s", field.Live == 0 && field.Wet(1) == 0, $"{field.Live} puffs");

        var ring = new[] { new DustSource { Id = 1, Power = 1, Drag = 117, Inner = 12 } };
        int land = DustField.Wanted(ring, 1, 1);
        ring[0].Wet = 1;
        check("B609 less dust over water, the same over land", land == DustField.Most && DustField.Wanted(ring, 1, 1) == (int)Math.Round(0.6 * DustField.Most),
              $"{land} over land, {DustField.Wanted(ring, 1, 1)} on water");
    }
}
