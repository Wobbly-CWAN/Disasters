using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Disasters;

/// <summary>Lifted beside walls, under ledges and in the open (B250), and what five tornados' sums cost (B251). A ball with
/// grip against triangles, under the shipped rules and forces. With TRIS=file (float32, 9 a triangle) and AT=x,y,z the same
/// runs in the game's own collision.</summary>
internal static class ClimbTests
{
    private const double G = 19.62, Dt = 0.02, Ball = 0.7, Grip = 0.6;

    internal sealed class World
    {
        private const double Cell = 4;
        private readonly List<V3[]> _all = new List<V3[]>();
        private readonly Dictionary<(int, int), List<int>> _grid = new Dictionary<(int, int), List<int>>();
        private int[] _seen = new int[0];
        private int _mark;

        internal void Add(V3 a, V3 b, V3 c)
        {
            if (Cross(b - a, c - a).Length < 1e-6) return;
            int id = _all.Count;
            _all.Add(new[] { a, b, c });
            for (int x = At(Math.Min(a.X, Math.Min(b.X, c.X))); x <= At(Math.Max(a.X, Math.Max(b.X, c.X))); x++)
                for (int z = At(Math.Min(a.Z, Math.Min(b.Z, c.Z))); z <= At(Math.Max(a.Z, Math.Max(b.Z, c.Z))); z++)
                {
                    if (!_grid.TryGetValue((x, z), out var list)) _grid[(x, z)] = list = new List<int>();
                    list.Add(id);
                }
        }

        internal void Box(double x0, double x1, double y0, double y1, double z0, double z1)
        {
            V3 P(int i) => new V3((i & 1) == 0 ? x0 : x1, (i & 2) == 0 ? y0 : y1, (i & 4) == 0 ? z0 : z1);
            foreach (var q in new[] { (0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5) })
            {
                Add(P(q.Item1), P(q.Item2), P(q.Item3));
                Add(P(q.Item1), P(q.Item3), P(q.Item4));
            }
        }

        private static int At(double v) => (int)Math.Floor(v / Cell);
        private static double Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        private static V3 Cross(V3 a, V3 b) => new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        private IEnumerable<V3[]> Near(double x0, double x1, double z0, double z1)
        {
            if (_seen.Length < _all.Count) _seen = new int[_all.Count];
            int mark = ++_mark;
            for (int x = At(x0); x <= At(x1); x++)
                for (int z = At(z0); z <= At(z1); z++)
                {
                    if (!_grid.TryGetValue((x, z), out var list)) continue;
                    foreach (int id in list)
                    {
                        if (_seen[id] == mark) continue;
                        _seen[id] = mark;
                        yield return _all[id];
                    }
                }
        }

        internal bool Feel(V3 from, V3 way, double reach, out double distance, out V3 normal)
        {
            distance = reach;
            normal = default;
            bool any = false;
            var to = from + way * reach;
            foreach (var t in Near(Math.Min(from.X, to.X), Math.Max(from.X, to.X), Math.Min(from.Z, to.Z), Math.Max(from.Z, to.Z)))
            {
                V3 e1 = t[1] - t[0], e2 = t[2] - t[0], h = Cross(way, e2);
                double det = Dot(e1, h);
                if (Math.Abs(det) < 1e-10) continue;
                var s = from - t[0];
                double u = Dot(s, h) / det;
                if (u < 0 || u > 1) continue;
                var q = Cross(s, e1);
                double v = Dot(way, q) / det, far = Dot(e2, q) / det;
                if (v < 0 || u + v > 1 || far <= 0 || far >= distance) continue;
                distance = far;
                normal = Cross(e1, e2);
                normal = normal * (1 / normal.Length);
                if (Dot(normal, way) > 0) normal = normal * -1;
                any = true;
            }
            return any;
        }

        // Out of what it overlaps, with the speed into it gone and its grip on the rest.
        internal void Collide(ref V3 p, ref V3 v, Action<V3, V3> hit = null, double ball = Ball)
        {
            for (int pass = 0; pass < 3; pass++)
                foreach (var t in Near(p.X - ball, p.X + ball, p.Z - ball, p.Z + ball))
                {
                    var off = p - Closest(p, t[0], t[1], t[2]);
                    double d = off.Length;
                    if (d >= ball || d < 1e-9) continue;
                    var n = off * (1 / d);
                    p += n * (ball - d);
                    double into = Dot(v, n);
                    if (into >= 0) continue;
                    hit?.Invoke(n, v);
                    v -= n * into;
                    double slide = v.Length;
                    if (slide > 1e-9) v = v * (Math.Max(0, slide + Grip * into) / slide);
                }
        }

        private static V3 Closest(V3 p, V3 a, V3 b, V3 c)
        {
            V3 ab = b - a, ac = c - a, ap = p - a;
            double d1 = Dot(ab, ap), d2 = Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return a;
            var bp = p - b;
            double d3 = Dot(ab, bp), d4 = Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return b;
            double vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
            var cp = p - c;
            double d5 = Dot(ab, cp), d6 = Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return c;
            double vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
            double va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return b + (c - b) * ((d4 - d3) / (d4 - d3 + d5 - d6));
            double k = 1 / (va + vb + vc);
            return a + ab * (vb * k) + ac * (vc * k);
        }
    }

    private struct Result { internal double Thrown, After, Landed; internal bool Through; }

    // Dragged, lifted, carried and thrown by a tornado passing at 7 m/s, then down.
    private static Result One(World world, V3 start, CatchKind kind, double height, uint seed, bool steers)
    {
        var rng = new Rng(seed);
        bool super = height > 200;
        double angle = rng.Range(0, 2 * Math.PI), miss = rng.Range(-0.15, 0.15) * height, speed = rng.Range(super ? 5 : 3, super ? 9 : 7);
        double at = rng.Next01(), spread = rng.Range(1, 1.25), oldHold = rng.Range(super ? 9 : 7, super ? 14 : 10), since = -1;
        V3 dir = new V3(Math.Cos(angle), 0, Math.Sin(angle)), side = new V3(-dir.Z, 0, dir.X), p = start, v = default;
        var t = new Twister { Height = height, Width = super ? 1.05 : 0.82, Power = 1, Super = super, Velocity = dir * speed,
                              Strength = Math.Sqrt((super ? 0.84 : 0.82) * height / 70) };
        double reach = Catch.PullRadius(kind, t);
        var foot = start + side * miss - dir * reach;
        foot.Y = start.Y - 1;
        var way = steers ? new Climb() : null;
        var result = new Result { Thrown = -1, Landed = -1 };
        for (double now = 0; now < 200; now += Dt)
        {
            foot += t.Velocity * Dt;
            t.Foot = foot;
            var a = default(V3);
            if (result.Thrown < 0)
            {
                if (since < 0 && Catch.Distance(t, p) <= Catch.LiftRadius(kind, t)) since = now;
                a = since < 0 ? Catch.Outer(kind, t, p, v, G) : Catch.Lifted(kind, t, p, v, 1, spread, G, way, now, world.Feel);
                double hold = steers ? Catch.HoldFor(kind, t, 0) : oldHold;
                if (since >= 0 && (Catch.HighEnough(kind, t, p, at) || now - since >= hold))
                {
                    result.Thrown = p.Y - foot.Y;
                    result.After = now - since;
                    v += Catch.Throw(kind, t.Strength, Catch.Outward(t, p));
                }
            }
            v += (a - new V3(0, G, 0)) * Dt;
            if (super) v.Y = Math.Max(v.Y, -Catch.FallMost);
            var before = p;
            for (int i = 0; i < 4; i++) { p += v * (Dt / 4); world.Collide(ref p, ref v); }
            var moved = p - before;
            if (moved.Length > 1e-6 && world.Feel(before, moved * (1 / moved.Length), moved.Length, out _, out _)) result.Through = true;
            if (p.Y < start.Y - 60) { result.Landed = now; break; }
            if (result.Thrown >= 0 && v.Length < 0.5) { result.Landed = now; break; }
        }
        return result;
    }

    internal static World Flat()
    {
        var w = new World();
        w.Box(-900, 900, -3, 0, -900, 900);
        return w;
    }

    internal static void Run(Action<string, bool, string> check)
    {
        var places = new List<(string Name, World World, V3 At)>();
        var file = Environment.GetEnvironmentVariable("TRIS");
        if (file != null)
        {
            var world = new World();
            var at = Environment.GetEnvironmentVariable("AT").Split(',').Select(double.Parse).ToArray();
            var raw = File.ReadAllBytes(file);
            V3 P(int i) => new V3(BitConverter.ToSingle(raw, i * 12), BitConverter.ToSingle(raw, i * 12 + 4), BitConverter.ToSingle(raw, i * 12 + 8));
            for (int i = 0; i + 2 < raw.Length / 12; i += 3) world.Add(P(i), P(i + 1), P(i + 2));
            double floor = at[1] - 1;
            world.Box(-1400, 1400, floor - 3, floor, -1400, 1400);
            places.Add(("the game's own", world, new V3(at[0], at[1], at[2])));
        }
        else
        {
            places.Add(("open", Flat(), new V3(0, 1, 0)));
            var wall = Flat(); wall.Box(-30, 30, 0, 25, 0.8, 30);
            places.Add(("wall", wall, new V3(0, 1, 0)));
            var ledge = Flat(); ledge.Box(-30, 30, 0, 25, 0.8, 30); ledge.Box(-30, 30, 4, 5, -1.6, 0.8);
            places.Add(("ledge", ledge, new V3(0, 1, 0)));
            var alley = Flat(); alley.Box(-30, 30, 0, 40, 2, 30); alley.Box(-30, 30, 0, 30, -30, -2.5); alley.Box(-30, 30, 5, 6, 0.4, 2);
            places.Add(("alley", alley, new V3(0, 1, 0)));
            var corner = Flat(); corner.Box(-30, 30, 0, 25, 1, 30); corner.Box(1, 30, 0, 25, -30, 1); corner.Box(-1.8, 1, 4, 5, -1.8, 1);
            places.Add(("corner", corner, new V3(0, 1, 0)));
            var canopy = Flat(); canopy.Box(-6, 6, 6, 7, -1.8, 14);
            places.Add(("canopy", canopy, new V3(0, 1, 0)));
        }
        int seeds = file != null ? 200 : 60;
        foreach (var (name, world, at) in places)
            foreach (var (kind, height, least) in new[] { (CatchKind.Player, 440.0, 100.0), (CatchKind.Occupied, 440, 70), (CatchKind.Player, 78, 25), (CatchKind.Occupied, 78, 20) })
            {
                var old = Enumerable.Range(1, seeds).Select(i => One(world, at, kind, height, (uint)i, false)).ToList();
                var now = Enumerable.Range(1, seeds).Select(i => One(world, at, kind, height, (uint)i, true)).ToList();
                int good = now.Count(r => r.Thrown >= least), stuck = now.Count(r => r.Thrown < 0 || r.Landed < 0);
                check($"B250 {name}, {height} m {kind}: thrown from {least} m or higher, nearly always", good >= 0.95 * seeds && stuck == 0 && !now.Any(r => r.Through),
                      $"{good} of {seeds}; heights {Spread(now.Select(r => r.Thrown))}, after {Spread(now.Select(r => r.After))} s; before {old.Count(r => r.Thrown >= least)}, " +
                      $"{Spread(old.Select(r => r.Thrown))}; never down {stuck}, through {now.Count(r => r.Through)}");
            }
        if (file == null) Cost(check);
    }

    private static string Spread(IEnumerable<double> all)
    {
        var s = all.OrderBy(x => x).ToList();
        return string.Join("/", new[] { 0, 0.05, 0.5, 0.95, 1 }.Select(q => s[(int)(q * (s.Count - 1))].ToString("F0")));
    }

    // Every held thing asks every tornado where it is, 50 times a second: with one answer a tornado a step, and with one each.
    private static void Cost(Action<string, bool, string> check)
    {
        double Time(int tornados, int things, bool once)
        {
            var plans = Enumerable.Range(1, tornados).Select(i => TornadoPlan.Summon((uint)i, TornadoKind.Super, new Point2(0, 0), 0, null, null, 440)).ToArray();
            var known = new Twister[tornados];
            double sum = 0;
            var best = double.MaxValue;
            for (int round = 0; round < 40; round++)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (int step = 0; step < 50; step++)
                {
                    for (int k = 0; once && k < tornados; k++) known[k] = Of(plans[k], 60 + step * Dt);
                    for (int i = 0; i < things; i++)
                        for (int k = 0; k < tornados; k++)
                        {
                            var t = once ? known[k] : Of(plans[k], 60 + step * Dt);
                            sum += Catch.Hold(Catch.Distance(t, new V3(i, 0, k)), Catch.LiftRadius(CatchKind.Prop, t), Catch.PullRadius(CatchKind.Prop, t));
                        }
                }
                best = Math.Min(best, clock.Elapsed.TotalMilliseconds / 50);
            }
            return sum < 0 ? 0 : best;
        }
        Time(5, 100, true); Time(5, 100, false);
        double one = Time(1, 100, false), five = Time(5, 100, false), oneNow = Time(1, 100, true), fiveNow = Time(5, 100, true);
        check("B251 one answer a tornado a step: five cost under a third of asking anew", fiveNow < five / 3,
              $"100 things, a step: one tornado {one * 1000:F0} to {oneNow * 1000:F0} us, five {five * 1000:F0} to {fiveNow * 1000:F0} us (.NET, the game's Mono is slower)");
    }

    private static Twister Of(TornadoPlan plan, double age)
    {
        var s = LifeCurve.At(plan, age);
        Point2 a = plan.Path.At(age), b = plan.Path.At(age + 0.1);
        return new Twister
        {
            Foot = new V3(a.X, 0, a.Z), Velocity = new V3((b.X - a.X) * 10, 0, (b.Z - a.Z) * 10), Height = s.Height, Width = s.Width,
            Power = s.Power, Strength = LifeCurve.Strength(s), Super = true,
        };
    }
}
