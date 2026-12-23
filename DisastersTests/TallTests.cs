// How tall a tornado stands (KindSpec.Stretch), where its foot is over water, and that nothing but aircraft notices the stretch.
using System;
using System.Linq;
using Disasters;

internal static class TallTests
{
    private static readonly TornadoKind[] Kinds = { TornadoKind.Normal, TornadoKind.Super };

    internal static void Run(Action<string, bool, string> check)
    {
        Heights(check);
        Water(check);
        Coast(check);
        Valley(check);
        Forces(check);
        Aircraft(check);
        Cloud(check);
    }

    private static TornadoPlan Plan(uint seed, TornadoKind kind, double? height = null) =>
        TornadoPlan.Summon(seed * 7919, kind, new Point2(0, 0), seed * 37 % 360, null, null, height);

    private static void Heights(Action<string, bool, string> check)
    {
        foreach (var kind in Kinds)
        {
            var tall = Enumerable.Range(1, 2000).Select(s => Plan((uint)s, kind).Tall).OrderBy(t => t).ToArray();
            double least = kind == TornadoKind.Super ? 540 : 140, most = kind == TornadoKind.Super ? 830 : 330;
            check($"B320 {kind}: how tall they stand", tall[0] >= least && tall[1999] <= most, $"{tall[0]:F0} to {tall[1999]:F0} m, half of them over {tall[1000]:F0}");
        }
        double was = Tuning.Size;
        double one = Plan(5, TornadoKind.Normal).Tall;
        Tuning.Size = 1.5;
        check("B320 the size setting still makes them taller", Math.Abs(Plan(5, TornadoKind.Normal).Tall - 1.5 * one) < 1e-9, $"{one:F0} m times 1.5");
        Tuning.Size = was;
    }

    private static void Water(Action<string, bool, string> check)
    {
        double none = double.NaN, sea = PathBuilder.SeaLevel;
        check("B321 over the sea it stands on the water", Footing.On(-20, none) == sea && Footing.On(-20, sea) == sea && Footing.On(6.4, none) == sea, "beds at -20 and 6.4 m");
        check("B321 over a lake it stands on the water", Footing.On(34.8, 38.9) == 38.9 && Footing.On(177.8, 180.6) == 180.6 && Footing.On(15.9, 21.6) == 21.6, "the island's lakes, 3 to 6 m deep");
        check("B321 on the shore and on land it stands on the ground", Footing.On(40, 38.9) == 40 && Footing.On(40, none) == 40, "");
        check("B321 not in the air over a slope beside a lake", Footing.On(60, 100.7) == 60, "40 m under the lake's level");
        double at = 50, seconds = 0;
        while (at > sea && seconds < 10) { at = Footing.Step(at, sea, 0.02); seconds += 0.02; }
        check("B321 off a cliff it is down on the water in seconds", at == sea && seconds < 3.2, $"{seconds:F1} s for 43 m");
    }

    // One travelling the coarse map from land out over the sea, its foot eased as in the game.
    private static void Coast(Action<string, bool, string> check)
    {
        double shorter = 0, sinks = 0, cliffs = 0;
        int crossings = 0;
        for (double x = -1300; x <= 1300; x += 50)
            for (double z = -1300; z <= 1300; z += 50)
            {
                var from = new Point2(x, z);
                if (!Island.Land(from) || Island.Height(x, z) < 26) continue;
                for (int way = 0; way < 8; way++)
                {
                    double dx = Math.Sin(way * Math.PI / 4), dz = Math.Cos(way * Math.PI / 4);
                    // Down to the sea within 150 m, and sea for 150 m from there.
                    if (Enumerable.Range(3, 4).Any(i => Island.Height(x + dx * i * 50, z + dz * i * 50) > PathBuilder.SeaLevel)) continue;
                    crossings++;
                    const double tall = 200, speed = 5, dt = 0.1;
                    double foot = Island.Height(x, z), top = foot + tall + Footing.Raise(x, z, foot, tall);
                    bool high = Enumerable.Range(0, 11).Max(i => Island.Height(x + dx * i * 10, z + dz * i * 10)) - PathBuilder.SeaLevel > 80;
                    for (double s = 0; s <= 300; s += speed * dt)
                    {
                        double px = x + dx * s, pz = z + dz * s;
                        foot = Footing.Step(foot, Math.Max(Island.Height(px, pz), PathBuilder.SeaLevel), dt);
                        double stands = tall + Footing.Raise(px, pz, foot, tall), now = foot + stands;
                        shorter = Math.Max(shorter, tall - stands);
                        if (high) cliffs = Math.Max(cliffs, (top - now) / dt);
                        else sinks = Math.Max(sinks, (top - now) / dt);
                        top = now;
                    }
                }
            }
        check("B322 from land out over the sea it never gets shorter than it is", crossings > 50 && shorter <= 1e-9, $"{crossings} crossings");
        check("B322 its top sinks at a walk at most, however steep the coast", sinks <= 0.4 * 5 * 1.5 + 1e-6,
              $"{sinks:F1} m/s at 5 m/s; its foot goes down at up to 14. Off mountains over 80 m: {cliffs:F1}");
    }

    private static void Valley(Action<string, bool, string> check)
    {
        // By the mountains: at the foot of the second highest ridge, (-35, 610) at 285 m, 450 m south of it.
        double foot = Island.Height(-35, 160), tall = 216, stands = tall + Footing.Raise(-35, 160, foot, tall);
        check("B323 in a valley its top is raised, by 0.6 of it at most", stands > 1.15 * tall && stands <= 1.601 * tall, $"foot {foot:F0} m, {tall:F0} m stands {stands:F0} m");
        bool bounded = true, steady = true;
        for (double x = -1700; x <= 1700; x += 10)
            for (double z = -1700; z <= 1700; z += 50)
            {
                double r = Footing.Raise(x, z, Island.Height(x, z), tall);
                bounded &= r >= 0 && r <= 0.6 * tall + 1e-9;
                steady &= Math.Abs(Island.Around(x, z) - Island.Around(x + 10, z)) <= 0.4 * 10 * 1.5;
            }
        check("B323 everywhere on the map it is raised by 0 to 0.6 of it, and no step anywhere", bounded && steady, "every 10 m from -1700 to 1700");
    }

    // The same plans with and without the stretch: every number and every force is the same but how tall it stands.
    private static void Forces(Action<string, bool, string> check)
    {
        foreach (var kind in Kinds)
        {
            var spec = KindSpec.Of(kind);
            double stretch = spec.Stretch;
            bool plans = true, reach = true, moves = true, throws = true;
            int looks = 0;
            try
            {
                for (uint seed = 1; seed <= 40; seed++)
                {
                    spec.Stretch = stretch;
                    var tall = Plan(seed, kind);
                    var a = tall.Values();
                    var s = LifeCurve.At(tall, tall.PlannedArrival + 5);
                    var early = LifeCurve.At(tall, -0.2 * tall.Buildup);
                    spec.Stretch = 1;
                    var plain = Plan(seed, kind);
                    var b = plain.Values();
                    var s1 = LifeCurve.At(plain, plain.PlannedArrival + 5);
                    var early1 = LifeCurve.At(plain, -0.2 * plain.Buildup);
                    plans &= a.Height == b.Height && a.Life == b.Life && a.Growth == b.Growth && a.Buildup == b.Buildup && a.Speed == b.Speed && a.Arrival == b.Arrival
                             && tall.Path.Start.X == plain.Path.Start.X && tall.Path.Start.Z == plain.Path.Start.Z && tall.Miss == plain.Miss;
                    foreach (var (now, before) in new[] { (s, s1), (early, early1) })
                    {
                        Twister t = LifeCurve.Forces(now, default, default, kind == TornadoKind.Super), t1 = LifeCurve.Forces(before, default, default, kind == TornadoKind.Super);
                        reach &= Catch.WindRadius(t) == Catch.WindRadius(t1);
                        foreach (CatchKind what in Enum.GetValues(typeof(CatchKind)))
                        {
                            reach &= Catch.PullRadius(what, t) == Catch.PullRadius(what, t1) && Catch.LiftRadius(what, t) == Catch.LiftRadius(what, t1)
                                     && Catch.WinRadius(what, t) == Catch.WinRadius(what, t1);
                            for (double y = 0; y <= t.Height; y += t.Height / 12)
                                foreach (double x in new[] { 3.0, 20, 60, 150 })
                                {
                                    looks++;
                                    var at = new V3(x, y, 5);
                                    var v = new V3(1, 2, 3);
                                    V3 one = Catch.Outer(what, t, at, v, 19.62), two = Catch.Outer(what, t1, at, v, 19.62);
                                    moves &= one.X == two.X && one.Y == two.Y && one.Z == two.Z;
                                    one = Catch.Lifted(what, t, at, v, 1, 1, 19.62);
                                    two = Catch.Lifted(what, t1, at, v, 1, 1, 19.62);
                                    moves &= one.X == two.X && one.Y == two.Y && one.Z == two.Z;
                                    throws &= Catch.HighEnough(what, t, at, 0.5) == Catch.HighEnough(what, t1, at, 0.5);
                                }
                        }
                    }
                }
            }
            finally { spec.Stretch = stretch; }
            check($"B324 {kind}: the stretch changes no start, speed or time", plans, "40 seeds");
            check($"B324 {kind}: nor any radius", reach, "forming and at full size");
            check($"B324 {kind}: nor what it does to people, cars and things, nor when it throws them", moves && throws, $"{looks} places");
        }
    }

    private static void Aircraft(Action<string, bool, string> check)
    {
        foreach (var kind in Kinds)
        {
            var plan = Plan(3, kind);
            var s = LifeCurve.At(plan, plan.PlannedArrival + 5);
            s.Tall *= 1.2;   // as in a valley
            var t = LifeCurve.AirForces(s, default, default, kind == TornadoKind.Super);
            V3 high = new V3(10, 0.97 * s.Tall, 0), over = new V3(10, 1.03 * s.Tall, 0);
            check($"B325 {kind}: aircraft are taken right up to the new top, and not over it",
                  s.Tall > 1.5 * s.Height && !Flying.Above(t, high) && Flying.Deep(t, high) >= 1 && Flying.Above(t, over) && Flying.Deep(t, over) == 0, $"top at {s.Tall:F0} m, size {s.Height:F0}");
            double low = Flying.BodyRadius(t, new V3(0, 0, 0)) - 8, top = Flying.BodyRadius(t, high) - 8;
            check($"B325 {kind}: as wide as before at the ground, wider at the top", Math.Abs(low - 1.1 * s.Width * s.Height * Catch.Funnel(0)) < 1e-9 && top > 3 * low, $"{low:F0} and {top:F0} m");
        }
    }

    // The puffs before and now: as many, and hardly more of the picture under them: the cloud is wider, but farther up.
    private static void Cloud(Action<string, bool, string> check)
    {
        foreach (var kind in Kinds)
        {
            var spec = KindSpec.Of(kind);
            double stretch = spec.Stretch, wider = spec.CloudWider, bigger = spec.PuffsBigger, size = kind == TornadoKind.Super ? 430 : 120;
            foreach (double distance in new[] { 100.0, 250, 500 })
            {
                double Cover(bool old, out int puffs, out double gap)
                {
                    spec.Stretch = old ? 1 : stretch;
                    spec.CloudWider = old ? 1 : wider;
                    spec.PuffsBigger = old ? 1 : bigger;
                    var plan = Plan(9, kind, size);
                    var sky = new SkyPlan(plan);
                    double age = plan.PlannedArrival + 5, cover = 0;
                    var foot = plan.Path.At(age);
                    var life = LifeCurve.At(plan, age);
                    puffs = sky.Clouds + sky.Dusts + sky.Debris;
                    gap = 0;
                    void Add(Speck s)
                    {
                        // Seen level from 3 m up, 60 degrees high and 16:9: what lies outside the picture costs nothing.
                        double z = s.Z - foot.Z + distance, x = s.X - foot.X, y = s.Y - 3, half = s.Size / 2;
                        if (z < 0.5 || s.Alpha <= 0) return;
                        double k = 1 / (z * Math.Tan(Math.PI / 6)), wide = 16.0 / 9;
                        double w = Math.Min(wide, (x + half) * k) - Math.Max(-wide, (x - half) * k), h = Math.Min(1, (y + half) * k) - Math.Max(-1, (y - half) * k);
                        if (w > 0 && h > 0) cover += w * h / (4 * wide);
                    }
                    for (int i = 0; i < sky.Clouds; i++)
                    {
                        var s = sky.Cloud(i, age);
                        gap = Math.Max(gap, Math.Abs(s.Y - life.Tall) / life.Height);
                        Add(s);
                    }
                    for (int i = 0; i < sky.Dusts; i++) Add(sky.Dust(i, age));
                    for (int i = 0; i < sky.Debris; i++) Add(sky.Bit(i, age));
                    return cover;
                }
                double was = Cover(true, out int before, out _), now = Cover(false, out int after, out double off);
                check($"B326 {kind} from {distance:F0} m: no more puffs, and no more of the picture under them than before or than a third of one", after == before && now <= Math.Max(was * 1.05, 0.33),
                      $"{before} and {after} puffs, {was:F2} and {now:F2} pictures");
                check($"B326 {kind} from {distance:F0} m: the cloud sits on the top", off <= 0.12, $"{off:P0} of its size off at most");
            }
        }
    }
}
