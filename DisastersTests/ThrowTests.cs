using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;

/// <summary>A supertornado's high throws (B153 to B156): how high, how fast they come down, and where.</summary>
internal static class ThrowTests
{
    private const double G = 19.62, Dt = 1.0 / 60;
    private static readonly double[] Supers = { 360, 440, 520 };

    internal static void Run(Action<string, bool, string> check)
    {
        Heights(check);
        foreach (var kind in new[] { CatchKind.Player, CatchKind.Occupied })
            foreach (double height in Supers) Flights(check, kind, height);
        Edge(check);
        Normal(check);
    }

    private static Twister Still(double height, bool super = true) => new Twister
    {
        Height = height, Width = super ? 1.05 : 0.82, Power = 1, Super = super, Strength = Math.Sqrt((super ? 0.84 : 0.82) * height / 70),
    };

    // The lowest height over the foot that throws.
    private static double From(CatchKind kind, Twister t, double at)
    {
        for (double y = 0; y < 600; y += 0.5)
            if (Catch.HighEnough(kind, t, new V3(0, y, 0), at)) return y;
        return -1;
    }

    private static void Heights(Action<string, bool, string> check)
    {
        foreach (var (kind, low, high) in new[] { (CatchKind.Player, 100.0, 140.0), (CatchKind.Occupied, 70.0, 100.0) })
        {
            var from = Supers.Select(h => From(kind, Still(h), 0)).ToList();
            var to = Supers.Select(h => From(kind, Still(h), 1)).ToList();
            check($"B153 {kind}: a super throws at {low} to {high} m, the taller the higher",
                from.Concat(to).All(y => y >= low && y <= high + 0.5) && from[0] < from[1] && from[1] < from[2]
                && to[0] < to[1] && to[1] < to[2] && from[0] <= low + 0.5 && to[2] >= high - 0.5,
                $"360, 440, 520 m: {string.Join(", ", Enumerable.Range(0, 3).Select(i => $"{from[i]:F0} to {to[i]:F0}"))}");
        }
    }

    private static Twister At(TornadoPlan plan, double age)
    {
        var s = LifeCurve.At(plan, age);
        Point2 a = plan.Path.At(age), b = plan.Path.At(age + 0.1);
        return new Twister
        {
            Foot = new V3(a.X, 0, a.Z), Velocity = new V3((b.X - a.X) * 10, 0, (b.Z - a.Z) * 10), Height = s.Height, Width = s.Width,
            Power = s.Power, Strength = LifeCurve.Strength(s), Super = true,
        };
    }

    // Lifted from where the tornado first reaches someone standing there, thrown, and down on flat ground.
    private static void Flights(Action<string, bool, string> check, CatchKind kind, double height)
    {
        var row = Catch.Row(kind);
        List<double> thrownAt = new List<double>(), peaks = new List<double>(), speeds = new List<double>(), held = new List<double>();
        const int Seeds = 60;
        for (uint seed = 1; seed <= Seeds; seed++)
        {
            var plan = TornadoPlan.Summon(seed, TornadoKind.Super, new Point2(0, 0), 0, null, null, height);
            var rng = new Rng(seed);
            double at = rng.Next01(), after = rng.Next01(), spread = rng.Range(1, 1.25), since = -1, peak = 0, fastest = 0;
            bool thrown = false;
            V3 p = new V3(0, 1, 0), v = default;
            for (double age = 0; age < plan.Life; age += Dt)
            {
                var t = At(plan, age);
                if (since < 0)
                {
                    if (Catch.Distance(t, p) > Catch.LiftRadius(kind, t)) continue;
                    since = age;
                }
                var a = default(V3);
                if (!thrown)
                {
                    a = Catch.Lifted(kind, t, p, v, 1, spread, G);
                    if (Catch.HighEnough(kind, t, p, at) || age - since >= Catch.HoldFor(kind, t, after))
                    {
                        thrown = true;
                        thrownAt.Add(p.Y);
                        held.Add(age - since);
                        var throwing = Catch.Throw(kind, t.Strength, Catch.Outward(t, p));
                        v += Catch.Landing(p, v, throwing, G, (double x, double z, out double h) => { h = 20; return true; }, Catch.FallMost);
                    }
                }
                v += (a - new V3(0, G, 0)) * Dt;
                if (thrown) v.Y = Math.Max(v.Y, -Catch.FallMost);
                p += v * Dt;
                if (p.Y <= 1 && !thrown) { p.Y = 1; v.Y = Math.Max(0, v.Y); }
                peak = Math.Max(peak, p.Y);
                fastest = Math.Max(fastest, -v.Y);
                if (thrown && p.Y <= 1) break;
            }
            if (!thrown) continue;
            peaks.Add(peak);
            speeds.Add(fastest);
        }
        double want = kind == CatchKind.Player ? 100 : 70;
        check($"B154 {height} m {kind}: thrown {want} m up or higher", thrownAt.Count >= Seeds / 2 && Mid(thrownAt) >= want,
              $"{thrownAt.Count} thrown, at {Mid(thrownAt):F0} m (lowest {thrownAt.DefaultIfEmpty(-1).Min():F0}, highest {thrownAt.DefaultIfEmpty(-1).Max():F0}), " +
              $"peak {Mid(peaks):F0} m, after {Mid(held):F1} s");
        check($"B155 {height} m {kind}: comes down no faster than 35 m/s", speeds.Count > 0 && speeds.Max() <= Catch.FallMost + 1e-9,
              $"{speeds.DefaultIfEmpty(-1).Max():F1} m/s");
    }

    private static double Mid(List<double> all) => all.Count == 0 ? -1 : all.OrderBy(x => x).ElementAt(all.Count / 2);

    // Thrown toward the map's edge from 140 m: turned so that the slower, longer fall still ends inside.
    private static void Edge(Action<string, bool, string> check)
    {
        bool inside = true;
        var said = new List<string>();
        var from = new V3(1150, 160, 0);
        foreach (var velocity in new[] { new V3(0, 0, 0), new V3(10, 8, 5), new V3(0, 14, 14) })
        {
            var thrown = Catch.Throw(CatchKind.Player, 2, new V3(1, 0, 0));
            var turned = Catch.Landing(from, velocity, thrown, G, (double x, double z, out double h) => { h = 20; return true; }, Catch.FallMost);
            V3 p = from, v = velocity + turned;
            for (int i = 0; i < 3000 && p.Y > 20; i++)
            {
                v.Y = Math.Max(v.Y - G * Dt, -Catch.FallMost);
                p += v * Dt;
                inside &= !Catch.NearEdge(p);
            }
            said.Add($"({p.X:F0}, {p.Z:F0})");
        }
        check("B156 thrown high by the edge: lands inside the map", inside, "from (1150, 0) 160 m up: " + string.Join(", ", said));
    }

    private static void Normal(Action<string, bool, string> check)
    {
        var t = Still(120, false);
        double player = From(CatchKind.Player, t, 1), car = From(CatchKind.Occupied, t, 1);
        check("B156 a normal one throws as before", player == 45 && car == 45
            && Catch.HoldFor(CatchKind.Player, t, 0) == 7 && Catch.HoldFor(CatchKind.Player, t, 1) == 10
            && Catch.HoldFor(CatchKind.Occupied, t, 0) == 8 && Catch.HoldFor(CatchKind.Occupied, t, 1) == 11,
            $"player {player}, car {car} m");
    }
}
