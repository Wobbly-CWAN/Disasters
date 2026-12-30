using System;
using System.Collections.Generic;
using Disasters;
using Disasters.Goo;

namespace DisastersTests
{
    /// <summary>When the cover's sites land and what a falling thing's fate is (plan-goo-15 5.1), offline.</summary>
    internal static class LandTests
    {
        private static Action<string, bool, string> _check;

        internal static void Run(Action<string, bool, string> check)
        {
            _check = check;
            Thrown();
            Flights();
            Order();
            End();
            Leak();
            Mist();
            Masked();
            Coming();
            Oldest();
            Landers();
            Balls();
            Flat();
        }

        private static void Thrown()
        {
            int wrong = 0, falls = 0, early = 0, outside = 0;
            double worst = 0, blow = 0;
            foreach (GooSize size in new[] { GooSize.Small, GooSize.Normal, GooSize.Big })
                for (uint seed = 1; seed <= 50; seed++)
                {
                    var plan = new GooPlan(seed, size);
                    var lands = new LandRules(plan);
                    var bursts = plan.Bursts;
                    if (lands.Thrown(-1) != 0 || lands.Thrown(0) != 0 || lands.Thrown(lands.End) != 1) wrong++;
                    double last = 0;
                    for (double t = 0; t <= lands.End; t += 0.1)
                    {
                        double u = lands.Thrown(t);
                        if (u < last - 1e-12) falls++;
                        // Where it rises, the way back is the same time.
                        if (u > lands.Thrown(t - 0.4) && u < lands.Thrown(t + 0.4) && u > last + 1e-9)
                            worst = Math.Max(worst, Math.Abs(lands.Launch(u, out _) - t));
                        last = u;
                    }
                    // At 6 s: the blow's share and what the bursts that began by then threw.
                    int later = 0;
                    for (int i = 1; i < bursts.Count; i++) later += bursts[i].Blobs;
                    double want = LandRules.BlowShare;
                    for (int i = 1; i < bursts.Count; i++)
                        want += (1 - LandRules.BlowShare) * bursts[i].Blobs / later
                                * Math.Max(0, Math.Min(1, (6 - (bursts[i].Time - bursts[0].Time)) / (2.6 + 0.25 * bursts[i].Blobs)));
                    blow = Math.Max(blow, Math.Abs(lands.Thrown(6) - want));
                    for (double u = 0.01; u < 1; u += 0.01)
                    {
                        double t = lands.Launch(u, out int burst);
                        double from = bursts[burst].Time - bursts[0].Time, run = burst == 0 ? LandRules.BlowSpread : 2.6 + 0.25 * bursts[burst].Blobs;
                        if (t < from - 0.4 || t > from + run + 0.4) outside++;
                        if (lands.Thrown(t) < u - 1e-9) early++;
                    }
                }
            _check("L1 what is thrown rises from nothing at the blow to all of it", wrong == 0 && falls == 0 && blow <= 0.01,
                   $"{wrong} wrong ends, falls {falls} times, {blow:F4} off at 6 s");
            _check("L2 the way back from a share is its time, in a burst that throws then", worst <= 0.4 && outside == 0 && early == 0,
                   $"worst {worst:F3} s, {outside} outside their burst, {early} early");
        }

        private static void Flights()
        {
            bool bounds = LandRules.Flight(0) == 6.5 && LandRules.Flight(1300) == 16 && LandRules.Flight(5000) == 16
                          && Math.Abs(LandRules.Flight(460) - (6.5 + 460 / 130.0)) < 1e-9;
            var rng = new Rng(3);
            double exact = 0, stepped = 0, over = 0;
            for (int i = 0; i < 2000; i++)
            {
                double height = rng.Range(75, 340), to = rng.Range(55, Math.Min(130, height - 1)), vy = rng.Range(-8, 0);
                double t = LandRules.Fall(height - to, vy);
                exact = Math.Max(exact, Math.Abs(height + vy * t - LandRules.Gravity * t * t / 2 - to));
                float dt = i % 2 == 0 ? 1f / 60 : 1f / 20;
                float y = (float)height, speed = (float)vy, x = 0;
                float across = (float)rng.Range(-20, 20);
                double gone = 0;
                while (gone + dt <= t)
                {
                    LandRules.Step(ref y, ref speed, dt);
                    x += (float)(across / t) * dt;
                    gone += dt;
                }
                double left = t - gone, at = y + speed * left - LandRules.Gravity * left * left / 2;
                stepped = Math.Max(stepped, Math.Abs(at - to));
                over = Math.Max(over, Math.Abs(x + across / t * left - across));
            }
            _check("L3 the flight's time, and a fall stepped at 60 and 20 frames a second ends where it was aimed",
                   bounds && exact < 1e-6 && stepped < 1.5, $"bounds {bounds}, analytic {exact:E1} m, stepped {stepped:F3} m");
            bool rising = LandRules.Fall(0, 5) > 0.5 && LandRules.Fall(10, 0) > 1 && LandRules.Fall(0, -3) <= 1e-9;
            _check("L4 a re-aimed thing is over its place when it is down", over < 0.05 && rising, $"{over:F4} m off, edges {rising}");
        }

        private static void Order()
        {
            var wrong = new List<string>();
            for (int bits = 0; bits < 128; bits++)
            {
                bool small = (bits & 1) != 0, unlanded = (bits & 2) != 0, lying = (bits & 4) != 0, tile = (bits & 8) != 0,
                     far = (bits & 16) != 0, water = (bits & 32) != 0, room = (bits & 64) != 0;
                var want = small && lying ? Fate.Goo : unlanded ? Fate.Claim : lying ? Fate.Goo
                    : !tile && far && !water ? Fate.Far : water && room ? Fate.Slick : Fate.None;
                var got = LandRules.Order(small, unlanded, lying, tile, far, water, room);
                if (got != want) wrong.Add($"{bits}: {got}");
            }
            _check("L5 the fate's order: its own site, goo that lies, the far green, a slick, spray", wrong.Count == 0, string.Join(" ", wrong));
        }

        // A tile's pieces as the survey makes them on flat ground: a big where wanted, else its quarters' smalls.
        private static BlobRules.Piece[] Stub(CoverRules rules, uint seed, int tx, int tz, out int count)
        {
            var pieces = new BlobRules.Piece[BlobRules.MostPieces];
            count = 0;
            for (int site = 0; site < BlobRules.Sites; site++)
            {
                bool big = (site & 3) != 3;
                for (int quarter = 0; quarter < (big ? 1 : 4); quarter++)
                {
                    BlobRules.Place(seed, tx, tz, site, big ? BlobRules.Big : BlobRules.Small, quarter, out var x, out var z, out var r, out var bits);
                    double noise = rules.Noise(x, z), far = CoverRules.Distance(x, z);
                    if (noise >= rules.Share(far)) continue;
                    pieces[count++] = new BlobRules.Piece
                    {
                        X = (float)x, Y = 71, Z = (float)z, Ny = 1, R = (float)r, Noise = (float)noise, Far = far, Bits = bits,
                        Kind = (byte)(big ? BlobRules.Big : BlobRules.Small), Slot = (byte)(site * 4 + quarter),
                    };
                }
            }
            return pieces;
        }

        private static void End()
        {
            int wrong = 0, early = 0, above = 0, sites = 0;
            var landAt = new float[BlobRules.Sites];
            for (uint seed = 1; seed <= 200; seed++)
            {
                var rules = new CoverRules(seed, GooSize.Normal);
                var lands = new LandRules(new GooPlan(seed, GooSize.Normal));
                var rng = new Rng(seed);
                int tx = (int)Math.Floor((GooPlan.PlantX + rng.Range(-600, 600)) / 16), tz = (int)Math.Floor((GooPlan.PlantZ + rng.Range(-600, 600)) / 16);
                var pieces = Stub(rules, seed, tx, tz, out int count);
                lands.Moments(pieces, count, rules, tx, tz, landAt);
                ushort landed = 0;
                LandRules.Due(landAt, 1000, ref landed, out float next);
                if (landed != LandRules.Held(pieces, count) || !float.IsPositiveInfinity(next)) wrong++;
                for (int i = 0; i < count; i++)
                    if (LandRules.Has(landed, LandRules.SiteOf(pieces[i])) != BlobRules.Shown(pieces[i], rules, 1)) wrong++;
                for (int s = 0; s < BlobRules.Sites; s++)
                {
                    if (float.IsPositiveInfinity(landAt[s])) continue;
                    sites++;
                    double d = CoverRules.Distance(tx * 16 + s % 4 * 4 + 2, tz * 16 + s / 4 * 4 + 2);
                    if (landAt[s] < LandRules.Flight(d) - 1e-4) early++;
                    foreach (double since in new[] { 0.0, 8, 20, 60, 200 })
                        if (lands.Level(since, d) > 1) above++;
                }
            }
            _check("L6 at the end every site has landed, which is the cover as it was; none before its flight",
                   wrong == 0 && early == 0 && above == 0 && sites > 500, $"{wrong} wrong, {early} early, {above} over 1, {sites} sites");
        }

        private sealed class Ground
        {
            internal BlobRules.Piece[] Pieces;
            internal int Count;
            internal readonly float[] LandAt = new float[BlobRules.Sites];
            internal ushort Landed, Promised;
            internal float Next;
        }

        private static void Leak()
        {
            var rules = new CoverRules(5, GooSize.Normal);
            var lands = new LandRules(new GooPlan(5, GooSize.Normal));
            int bx = (int)Math.Floor(GooPlan.PlantX / 16), bz = (int)Math.Floor(GooPlan.PlantZ / 16);
            var tiles = new List<Ground>();
            for (int i = -3; i <= 3; i++)
                for (int j = -3; j <= 3; j++)
                {
                    var g = new Ground { Pieces = Stub(rules, 5, bx + i, bz + j, out int n) };
                    g.Count = n;
                    lands.Moments(g.Pieces, n, rules, bx + i, bz + j, g.LandAt);
                    LandRules.Due(g.LandAt, 0, ref g.Landed, out g.Next);
                    tiles.Add(g);
                }
            var rng = new Rng(11);
            int claims = 0, into = 0, spray = 0, twice = 0, late = 0, lost = 0;
            var coming = new List<(Ground At, int Site, double Arrive)>();
            for (int n = 0; n < 5000; n++)
            {
                double now = n * 0.02;
                foreach (var g in tiles)
                {
                    int was = g.Landed;
                    if (now >= g.Next) LandRules.Due(g.LandAt, now, ref g.Landed, out g.Next);
                    if ((was & ~g.Landed) != 0) lost++;
                }
                for (int i = coming.Count - 1; i >= 0; i--)
                {
                    if (coming[i].Arrive > now) continue;
                    if (!LandRules.Has(coming[i].At.Landed, coming[i].Site)) late++;
                    coming.RemoveAt(i);
                }
                double x = GooPlan.PlantX + rng.Range(-70, 70), z = GooPlan.PlantZ + rng.Range(-70, 70), best = 100, lying = 100;
                Ground claim = null, goo = null;
                int piece = -1;
                foreach (var g in tiles)
                {
                    int found = LandRules.Unlanded(g.Pieces, g.Count, g.Landed | g.Promised, x, z, 200, false, ref best);
                    if (found >= 0) { claim = g; piece = found; }
                    if (LandRules.Lying(g.Pieces, g.Count, g.Landed, rules, 1, x, z, 200, ref lying) >= 0) goo = g;
                }
                var fate = LandRules.Order(false, claim != null, goo != null, true, false, false, false);
                if (fate == Fate.Claim)
                {
                    int site = LandRules.SiteOf(claim.Pieces[piece]);
                    if (LandRules.Has(claim.Promised, site)) twice++;
                    float arrive = (float)(now + rng.Range(1, 6));
                    LandRules.Promise(claim.LandAt, ref claim.Promised, ref claim.Next, site, arrive);
                    coming.Add((claim, site, arrive));
                    claims++;
                }
                else if (fate == Fate.Goo) into++;
                else if (fate == Fate.None) spray++;
            }
            _check("L7 a leak's falling things: each has a place or is spray, no site is taken twice, a taken one lands on time",
                   claims + into + spray == 5000 && claims > 100 && into > 100 && twice == 0 && late == 0 && lost == 0,
                   $"claim {claims}, into goo {into}, spray {spray}, twice {twice}, late {late}, lost {lost}");
        }

        // GooErupt.Soft's mist: from a mouth, a 30 degree cone at 10 to 25 m/s, 2.5 to 4 s, drag 0.8 and a sink of 4.
        private static void Mist()
        {
            double lowest = double.MaxValue;
            foreach (var chimney in GooPlan.Chimneys) lowest = Math.Min(lowest, chimney.Y);
            double y = lowest, vy = 10 * Math.Cos(30 * Math.PI / 180), least = y;
            for (double t = 0; t < 4; t += 0.05)
            {
                vy -= (0.8 * vy + 4) * 0.05;
                y += vy * 0.05;
                least = Math.Min(least, y);
            }
            _check("L8 mist stays well over the ground for all its life", least >= 71 + 14 + 12, $"lowest {least:F1} m");
        }

        private static void Coming()
        {
            var rules = new CoverRules(9, GooSize.Normal);
            int tx = (int)Math.Floor(GooPlan.PlantX / 16), tz = (int)Math.Floor(GooPlan.PlantZ / 16);
            var pieces = Stub(rules, 9, tx, tz, out int count);
            int site = LandRules.SiteOf(pieces[0]);
            var landAt = new float[BlobRules.Sites];
            for (int s = 0; s < landAt.Length; s++) landAt[s] = 100;
            ushort promised = 0;
            float next = 100;
            LandRules.Promise(landAt, ref promised, ref next, site, 12);
            double x = pieces[0].X, z = pieces[0].Z, top = 171, fall = LandRules.Fall(top - 71, 0);
            // A second thing for the same spot: after the goo it lands in it, before the goo it finds nothing.
            int Found(double since)
            {
                double best = 256;
                return LandRules.Lying(pieces, count, 0, rules, 1, x, z, top, ref best, 0xffff, landAt, since, 0);
            }
            int after = Found(12 - fall + 0.2), before = Found(12 - fall - 0.2);
            _check("L10 a second thing for a promised site lands in its goo if it gets there after it, else not",
                   after >= 0 && LandRules.SiteOf(pieces[after]) == site && before < 0, $"after {after}, before {before}");
            var fates = new[]
            {
                LandRules.Order(false, true, false, true, false, false, false) == Fate.Claim,
                LandRules.Order(false, true, true, true, false, false, false) == Fate.Claim,
                LandRules.Order(true, true, true, true, false, false, false) == Fate.Goo,
                LandRules.Order(false, false, true, true, false, false, false) == Fate.Goo,
                LandRules.Order(false, false, false, false, true, false, false) == Fate.Far,
                LandRules.Order(false, false, false, false, true, true, true) == Fate.Slick,
                LandRules.Order(false, false, false, true, false, true, true) == Fate.Slick,
                LandRules.Order(false, false, false, true, false, false, false) == Fate.None,
                LandRules.Order(false, false, false, false, false, true, false) == Fate.None,
            };
            _check("L11 the fate's order is as it was for the nine old cases", Array.TrueForAll(fates, f => f), string.Join(" ", fates));
        }

        private static void Oldest()
        {
            var since = new float[] { 5, 3, 9, 1, 7, 2 };
            var urgent = new[] { false, false, true, false, true, false };
            var into = new int[4];
            int n = LandRules.Oldest(since, urgent, since.Length, into);
            var few = new int[8];
            int m = LandRules.Oldest(since, urgent, 2, few);
            var led = new int[2];
            LandRules.Oldest(new float[] { 1f, 1.3f }, new[] { false, true }, 2, led);
            int near = led[0];
            LandRules.Oldest(new float[] { 1f, 1.5f }, new[] { false, true }, 2, led);
            _check("L12 the oldest are drawn first, an urgent one as if 0.4 s older",
                   n == 4 && into[0] == 3 && into[1] == 5 && into[2] == 1 && into[3] == 0 && m == 2 && few[0] == 1 && few[1] == 0
                   && near == 1 && led[0] == 0, $"{n}: {string.Join(" ", into)}; {m}: {few[0]} {few[1]}; lead {near} {led[0]}");
            var due = new[]
            {
                LandRules.EmitsDue(0, 0, 0.066), LandRules.EmitsDue(50, 0.3, 0.066), LandRules.EmitsDue(50, 0.3, 0.0167),
                LandRules.EmitsDue(50, 0.95, 0.066), LandRules.EmitsDue(3, 2.0, 0.066), LandRules.EmitsDue(1, 0, 0.001),
            };
            _check("L12b emits due keep the oldest near tile within its second",
                   due[0] == 0 && due[1] == 5 && due[2] == 2 && due[3] == 12 && due[4] == 3 && due[5] == 1, string.Join(" ", due));
            double ruled = Queue(true), old = Queue(false);
            // The plan expected the old rule over 2 s; its own model of it gives about 1.2 s.
            _check("L12c 50 near tiles hit over and over at 15 fps wait under 1.5 s, and less than by the old rule",
                   ruled < 1.5 && old > ruled + 0.2, $"worst {ruled:F2} s, old {old:F2} s");
        }

        /// The worst wait of 50 tiles at 15 fps, each landed on again 0.3 s after its draw, over 20 s.
        private static double Queue(bool ruled)
        {
            const double dt = 0.066;
            var since = new double[50];
            double worst = 0;
            for (int frame = 0; frame * dt < 20; frame++)
            {
                double now = frame * dt, longest = 0;
                int waiting = 0;
                foreach (var s in since)
                    if (now - s >= 0.3)
                    {
                        waiting++;
                        longest = Math.Max(longest, now - s);
                    }
                // 6 ms at 0.6 ms each; the old rule had 4, one in three of them the far round's.
                int draw = ruled ? Math.Min(LandRules.EmitsDue(waiting, longest, dt), 10) : frame % 3 == 0 ? 3 : 4;
                for (; draw > 0; draw--)
                {
                    int oldest = 0;
                    for (int i = 1; i < since.Length; i++)
                        if (since[i] < since[oldest]) oldest = i;
                    if (now - since[oldest] < 0.3) break;
                    worst = Math.Max(worst, now - since[oldest]);
                    // Drawn: its next landing is at once, so its wait starts now.
                    since[oldest] = now;
                }
            }
            return worst;
        }

        private static void Flat()
        {
            var sizes = new[] { LandRules.BallSize(3, 4), LandRules.BallSize(3, 20), LandRules.BallSize(3, 1), LandRules.BallSize(0.3, 1) };
            _check("L15b a ball is held to 2.2 m and to its share of the view from near",
                   Math.Abs(sizes[0] - 1.2) < 1e-9 && sizes[1] == 2.2 && sizes[2] == 0.7 && sizes[3] == 0.3, string.Join(" ", sizes));
            bool rising = true;
            for (int i = 1; i <= 100; i++) rising &= LandRules.Squash(i / 100.0) >= LandRules.Squash((i - 1) / 100.0);
            _check("L15c it goes flat from 0.6 of its way to the end",
                   rising && LandRules.Squash(0) == 0 && LandRules.Squash(0.6) == 0 && Math.Abs(LandRules.Squash(1) - 1) < 1e-9,
                   $"{LandRules.Squash(0.8):F2} at 0.8");
        }

        private static void Landers()
        {
            var from = new V3(-727, 130, -328);
            var to = new V3(-600, 71.5, -200);
            LandRules.Arc(from, to, 9, 0, out var start, out var first);
            LandRules.Arc(from, to, 9, 4.5, out var half, out var mid);
            LandRules.Arc(from, to, 9, 9, out var end, out _);
            // Stepped on from half way as the eruption moves it, it ends there too.
            float y = (float)half.Y, vy = (float)mid.Y;
            double x = half.X;
            for (int i = 0; i < 90; i++)
            {
                LandRules.Step(ref y, ref vy, 0.05f);
                x += mid.X * 0.05;
            }
            _check("L13 a thrown thing's arc starts at the mouth and ends on its site when it is due",
                   (start - from).Length < 1e-9 && (end - to).Length < 1e-9 && Math.Abs(y - to.Y) < 0.05 && Math.Abs(x - to.X) < 0.05
                   && half.Y > from.Y && first.Y > 0, $"end off {(end - to).Length:E1} m, stepped {y - to.Y:F3}, {x - to.X:F3}");
            int outside = 0, moved = 0, sites = 0;
            var landAt = new float[BlobRules.Sites];
            var plain = new float[BlobRules.Sites];
            var thrownAt = new float[BlobRules.Sites];
            var burst = new byte[BlobRules.Sites];
            for (uint seed = 1; seed <= 100; seed++)
            {
                var rules = new CoverRules(seed, GooSize.Normal);
                var lands = new LandRules(new GooPlan(seed, GooSize.Normal));
                int tx = (int)Math.Floor(GooPlan.PlantX / 16) + (int)(seed % 7) - 3, tz = (int)Math.Floor(GooPlan.PlantZ / 16);
                var pieces = Stub(rules, seed, tx, tz, out int count);
                lands.Moments(pieces, count, rules, tx, tz, plain);
                lands.Moments(pieces, count, rules, tx, tz, landAt, thrownAt, burst);
                for (int s = 0; s < BlobRules.Sites; s++)
                {
                    if (plain[s] != landAt[s]) moved++;
                    if (float.IsPositiveInfinity(landAt[s])) continue;
                    sites++;
                    lands.Span(burst[s], out var at, out var hold);
                    if (thrownAt[s] < at - 0.4 || thrownAt[s] > at + hold + 0.4 || thrownAt[s] > landAt[s] - 6) outside++;
                }
            }
            _check("L14 a site's thing leaves while its burst holds, and the site lands when it did", outside == 0 && moved == 0 && sites > 500,
                   $"{outside} outside, {moved} moved, {sites} sites");
        }

        private static void Balls()
        {
            LandRules.Pop(0, out var e0, out var hop0);
            LandRules.Pop(1, out var e1, out var hop1);
            int falls = 0;
            double last = 0;
            for (double u = 0; u <= 1.2; u += 0.01)
            {
                LandRules.Pop(u, out var e, out _);
                double size = LandRules.PopSize(e);
                if (size < last) falls++;
                last = size;
            }
            _check("L15 a ball starts small where the thing hit and ends whole on its piece, never shrinking",
                   e0 == 0 && e1 == 1 && hop0 == 0 && hop1 == 0 && Math.Abs(LandRules.PopSize(0) - 0.6) < 1e-9 && Math.Abs(LandRules.PopSize(1) - 1) < 1e-9
                   && falls == 0, $"{e0} to {e1}, size falls {falls} times");
            _check("L15d a ball hops 0.35 of its way, 0.6 to 1.4 m",
                   LandRules.Hop(1) == 0.6 && Math.Abs(LandRules.Hop(3) - 1.05) < 1e-9 && LandRules.Hop(10) == 1.4 && LandRules.BallsLeast == 5,
                   $"{LandRules.Hop(1):F2}, {LandRules.Hop(3):F2}, {LandRules.Hop(10):F2}");
        }

        private static void Masked()
        {
            var rules = new CoverRules(7, GooSize.Normal);
            int tx = (int)Math.Floor(GooPlan.PlantX / 16), tz = (int)Math.Floor(GooPlan.PlantZ / 16);
            var pieces = Stub(rules, 7, tx, tz, out int count);
            var points = new float[3 * MergeRules.MostVertices];
            var normals = new float[3 * MergeRules.MostVertices];
            var uv = new float[MergeRules.MostVertices];
            var triangles = new int[MergeRules.MostIndices];
            (int V, int I, double Sum) Cut(int? mask)
            {
                MergeRules.Start(MergeRules.Fine, tx * 16.0, tz * 16.0);
                if (mask == null) MergeRules.Add(pieces, count, rules, 1, null, tx * 16.0, tz * 16.0);
                else MergeRules.Add(pieces, count, rules, 1, null, tx * 16.0, tz * 16.0, mask.Value);
                MergeRules.Cut(points, normals, uv, triangles, out int v, out int i);
                double sum = 0;
                for (int k = 0; k < 3 * v; k++) sum += points[k];
                return (v, i, sum);
            }
            var whole = Cut(null);
            var all = Cut(0xffff);
            var none = Cut(0);
            var one = Cut(1);
            _check("L9 a site that has not landed is not in the field", whole == all && whole.V > 0 && none.V == 0 && one.V < whole.V,
                   $"{whole.V} vertices, all landed {all.V}, none {none.V}, one site {one.V}");
        }
    }
}
