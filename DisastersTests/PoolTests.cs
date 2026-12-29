using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Goo;

namespace DisastersTests
{
    /// <summary>The followers and the pools' rules (plan-goo-7a 8, offline).</summary>
    internal static class PoolTests
    {
        internal static void Run(Action<string, bool, string> check)
        {
            Followers(check);
            // The outline, area and melting checks are about whole discs: holes are checked by themselves.
            double holes = PoolRules.HoleChance;
            PoolRules.HoleChance = 0;
            Discs(check);
            OneDisc(check);
            Melting(check);
            Border(check);
            Shrinking(check);
            PoolRules.HoleChance = holes;
            Holes(check);
            Crowd(check);
            Spots(check);
            Rules(check);
        }

        private static void Followers(Action<string, bool, string> check)
        {
            int changed = 0, counts = 0, order = 0, late = 0, near = 0, stray = 0, group = 0;
            int leadersAll = 0, bunched = 0, inside = 0, outside = 0, nearAll = 0;
            foreach (uint seed in new uint[] { 1, 77, 4242 })
                foreach (GooSize size in new[] { GooSize.Small, GooSize.Normal, GooSize.Big })
                {
                    var with = new GooPlan(seed, size);
                    GooPlan.Followers = false;
                    var without = new GooPlan(seed, size);
                    GooPlan.Followers = true;
                    var all = with.Blobs;
                    int n = new[] { 24, 42, 60 }[(int)size];
                    int nears = PoolRules.NearEach[(int)size];
                    if (with.Nears != nears || all.Count != (nears + 2) * n || without.Blobs.Count != n || all.Count(b => b.Kind == PoolRules.Near) != nears * n
                        || all.Count(b => b.Kind == PoolRules.Stray) != n) counts++;
                    for (int i = 1; i < all.Count; i++)
                        if (all[i].Launch < all[i - 1].Launch || all[i].Launch == all[i - 1].Launch && all[i].Index < all[i - 1].Index) order++;
                    var leaders = all.Where(b => b.Kind == PoolRules.Leader).ToList();
                    if (!leaders.SequenceEqual(without.Blobs) || !with.Bursts.SequenceEqual(without.Bursts)
                        || !with.Coughs.SequenceEqual(without.Coughs)) changed++;
                    var by = leaders.ToDictionary(b => b.Index);
                    foreach (var b in all.Where(b => b.Kind != PoolRules.Leader))
                    {
                        var l = by[b.Leader];
                        if (b.Chimney != l.Chimney || b.Burst != l.Burst || b.Site != l.Site || b.Aim != l.Aim || b.Deep
                            || b.Size < (b.Kind == PoolRules.Near ? 1.4 : 2) || b.Size > (b.Kind == PoolRules.Near ? 3.0 : 2.6) || b.Launch - l.Launch < 0.15 - 1e-9 || b.Launch - l.Launch > 0.4 + 1e-9) late++;
                        if (b.Kind == PoolRules.Near)
                        {
                            double share = Math.Sqrt(Sq(b.OffX - l.OffX) + Sq(b.OffZ - l.OffZ)) / (PoolRules.Wide(l.Size) + PoolRules.Wide(b.Size));
                            if (share < 0.5 - 1e-9 || share > 1.6 + 1e-9) near++;
                            nearAll++;
                            if (share < 0.8) inside++;
                            if (share > 1.3) outside++;
                        }
                        else
                        {
                            double far = Math.Sqrt(Sq(b.OffX) + Sq(b.OffZ));
                            if (far < GooPlan.StrayLeast - 1e-9 || far > GooPlan.StrayMost + 1e-9) stray++;
                        }
                    }
                    foreach (var l in leaders)
                    {
                        var round = all.Where(b => b.Leader == l.Index && b.Kind == PoolRules.Near)
                            .Select(b => Math.Atan2(b.OffZ - l.OffZ, b.OffX - l.OffX)).OrderBy(a => a).ToList();
                        double gap = 2 * Math.PI;
                        for (int i = 0; i < round.Count; i++)
                            gap = Math.Min(gap, (i + 1 < round.Count ? round[i + 1] : round[0] + 2 * Math.PI) - round[i]);
                        leadersAll++;
                        // Under 0.4 of an even step: what even spacing with its sway never does.
                        if (gap < 0.4 * 2 * Math.PI / round.Count) bunched++;
                    }
                    double sum = all.Sum(b => PoolRules.Weight(b.Kind, nears));
                    if (Math.Abs(sum - n) > 1e-9 || leaders.Any(l => Math.Abs(all.Where(b => b.Leader == l.Index).Sum(b => PoolRules.Weight(b.Kind, nears)) - 1) > 1e-9)
                        || PoolRules.Weight(PoolRules.Leader, 0) != 1) group++;
                }
            check("N70 followers: the leaders, bursts and coughs are as without them", changed == 0, $"{changed} plans differ");
            check("N70 followers: 120, 210, 240: three near ones a leader, two in a big leak, and a stray", counts == 0, $"{counts} wrong");
            check("N70 followers: in order of launch, then index", order == 0, $"{order} wrong");
            check("N70 followers: as their leader, 0.15 to 0.4 s after it", late == 0, $"{late} wrong");
            check("N70 followers: near ones land 0.5 to 1.6 of the two radii from their leader", near == 0, $"{near} wrong");
            check("N70 followers: not evenly round their leader, some close in and some far out",
                bunched > 0.25 * leadersAll && inside > 0.15 * nearAll && outside > 0.15 * nearAll,
                $"{bunched} of {leadersAll} bunched, {inside} close and {outside} far of {nearAll}");
            check("N70 followers: strays 25 to 90 m from the aim", stray == 0, $"{stray} wrong");
            check("N71 weights: a group is one, a plan its leaders", group == 0, $"{group} wrong");
        }

        private static double Sq(double v) => v * v;

        private static void Discs(Action<string, bool, string> check)
        {
            double least = 9, most = 0, off = 0;
            for (uint seed = 1; seed <= 1000; seed++)
            {
                var part = PoolRules.Make(seed, 0, 0, 2.7);
                var rng = new Rng(seed ^ 0x9001u);
                double two = rng.Range(0, 2 * Math.PI), three = rng.Range(0, 2 * Math.PI), five = rng.Range(0, 2 * Math.PI);
                for (int k = 0; k < 64; k++)
                {
                    double a = k * 2 * Math.PI / 64, rim = PoolRules.Rim(part, Math.Cos(a), Math.Sin(a));
                    least = Math.Min(least, rim);
                    most = Math.Max(most, rim);
                    off = Math.Max(off, Math.Abs(rim - (1 + 0.16 * Math.Sin(2 * a + two) + 0.11 * Math.Sin(3 * a + three) + 0.08 * Math.Sin(5 * a + five))));
                }
            }
            check("N72 pool rim: between 0.65 and 1.35, as the waves", least >= 0.65 && most <= 1.35 && off <= 1e-9, $"{least:F3} {most:F3} {off:G3}");
            bool falls = true;
            for (double d = -2; d < 2; d += 0.01) falls &= PoolRules.Soft(d + 0.01) <= PoolRules.Soft(d);
            check("N73 pool disc: a half at its rim, one 1.2 m inside, none 1.2 m outside, never rising",
                falls && Math.Abs(PoolRules.Soft(0) - 0.5) < 1e-12 && PoolRules.Soft(-1.2) == 1 && PoolRules.Soft(1.2) == 0, "");
            bool grows = PoolRules.Grow(0) == 0;
            for (double a = 0.25; a <= 1; a += 0.05) grows &= Math.Abs(PoolRules.Grow(a) - SplatShape.Scale(a)) < 1e-12;
            check("N73 pool disc: grows as the body from a quarter up, nothing at none", grows, "");
        }

        private static readonly PoolScratch Scratch = new PoolScratch();

        // The ground the tests lie on: a gentle slope, the same for every tile.
        private static double Ground(double x, double z) => 3 + 0.05 * x - 0.03 * z;

        private static void Build(PoolPart[] parts, int tx, int tz, bool coarse = false)
        {
            double ox = tx * PoolRules.Tile, oz = tz * PoolRules.Tile, cell = PoolRules.Cell(coarse);
            int cells = PoolRules.Cells(coarse);
            for (int j = -1; j <= cells + 1; j++)
                for (int i = -1; i <= cells + 1; i++) Scratch.G[PoolRules.Node(i, j)] = Ground(ox + i * cell, oz + j * cell);
            PoolRules.Fill(Scratch, parts, parts.Length, ox, oz, coarse);
            PoolRules.Cut(Scratch, parts, parts.Length, ox, oz, coarse);
        }

        private static V3 Point(int v) => new V3(Scratch.Points[3 * v], Scratch.Points[3 * v + 1], Scratch.Points[3 * v + 2]);

        // A skirt's triangle has a vertex a quarter metre under the ground.
        private static bool Low(int v, double ox, double oz) => Point(v).Y < Ground(ox + Point(v).X, oz + Point(v).Z) - 0.2;

        private static IEnumerable<(int A, int B, int C)> Triangles(int from, int to)
        {
            for (int i = from; i < to; i += 3) yield return (Scratch.Triangles[i], Scratch.Triangles[i + 1], Scratch.Triangles[i + 2]);
        }

        private static List<(int A, int B, int C)> Top(double ox = 0, double oz = 0) =>
            Triangles(0, Scratch.Sheet).Where(t => !Low(t.A, ox, oz) && !Low(t.B, ox, oz) && !Low(t.C, ox, oz)).ToList();

        private static double Area(List<(int A, int B, int C)> top) => top.Sum(t =>
        {
            V3 a = Point(t.A), b = Point(t.B), c = Point(t.C);
            return ((b.Z - a.Z) * (c.X - a.X) - (b.X - a.X) * (c.Z - a.Z)) / 2;
        });

        private static int Pieces(List<(int A, int B, int C)> top)
        {
            var group = new Dictionary<int, int>();
            int Root(int i)
            {
                if (!group.ContainsKey(i)) group[i] = i;
                return group[i] == i ? i : group[i] = Root(group[i]);
            }
            foreach (var t in top)
            {
                group[Root(t.A)] = Root(t.B);
                group[Root(t.C)] = Root(t.B);
            }
            return group.Keys.ToList().Select(Root).Distinct().Count();
        }

        // The top's edges with a triangle on one side only, those along the tile's own border left out.
        private static List<(int A, int B)> Outline(List<(int A, int B, int C)> top)
        {
            var edges = new HashSet<(int, int)>();
            foreach (var (a, b, c) in top) { edges.Add((a, b)); edges.Add((b, c)); edges.Add((c, a)); }
            bool Border(int a, int b)
            {
                V3 p = Point(a), q = Point(b);
                return p.X == q.X && (p.X == 0 || p.X == PoolRules.Tile) || p.Z == q.Z && (p.Z == 0 || p.Z == PoolRules.Tile);
            }
            return edges.Where(e => !edges.Contains((e.Item2, e.Item1)) && !Border(e.Item1, e.Item2)).ToList();
        }

        private static int Bare(List<(int A, int B, int C)> top, double ox = 0, double oz = 0)
        {
            var skirt = new HashSet<(int, int)>();
            foreach (var t in Triangles(0, Scratch.Sheet))
                if (Low(t.A, ox, oz) || Low(t.B, ox, oz) || Low(t.C, ox, oz))
                { skirt.Add((t.A, t.B)); skirt.Add((t.B, t.C)); skirt.Add((t.C, t.A)); }
            return Outline(top).Count(e => !skirt.Contains((e.B, e.A)));
        }

        private static void OneDisc(Action<string, bool, string> check)
        {
            foreach (var coarse in new[] { false, true })
            {
                int down = 0, bare = 0, over = 0;
                double corner = 9, crossing = 9, area = 0;
                for (uint seed = 1; seed <= 20; seed++)
                {
                    var parts = new[] { PoolRules.Make(seed, 8, 8, 2.7) };
                    Build(parts, 0, 0, coarse);
                    var top = Top();
                    foreach (var (a, b, c) in top)
                    {
                        V3 p = Point(a), q = Point(b), r = Point(c);
                        if ((q.Z - p.Z) * (r.X - p.X) - (q.X - p.X) * (r.Z - p.Z) < -1e-9) down++;
                    }
                    double cell = PoolRules.Cell(coarse);
                    foreach (var v in top.SelectMany(t => new[] { t.A, t.B, t.C }).Distinct())
                    {
                        var p = Point(v);
                        double f = PoolRules.Field(parts, 1, p.X, p.Z);
                        bool node = p.X % cell == 0 && p.Z % cell == 0;
                        if (node) corner = Math.Min(corner, f);
                        else crossing = Math.Min(crossing, f);
                    }
                    double outline = 0;
                    for (int k = 0; k < 720; k++)
                    {
                        double a = k * Math.PI / 360;
                        outline += Sq(2.7 * PoolRules.Rim(parts[0], Math.Cos(a), Math.Sin(a))) * Math.PI / 720;
                    }
                    area = Math.Max(area, Math.Abs(Area(top) / outline - 1));
                    bare += Bare(top);
                    if (Scratch.Overrun || Scratch.Vertices > PoolScratch.MostVertices || Scratch.Indices > PoolScratch.MostIndices) over++;
                }
                var name = coarse ? "N74 pool cut, 1 m cells" : "N74 pool cut";
                check($"{name}: every top triangle faces up", down == 0, $"{down} down");
                check($"{name}: no node of the sheet outside the goo", corner >= 0.5 - 1e-6, $"{corner:F6}");
                // A crossing is mixed straight from its two nodes (no Newton step), so the true field there is only near a half.
                if (!coarse) check($"{name}: the outline's points within 0.02 of the goo's edge", crossing >= 0.48, $"lowest {crossing:F4}");
                if (!coarse) check($"{name}: its area within 6 % of the outline's", area <= 0.06, $"{area * 100:F2} %");
                check($"{name}: every outline edge has a skirt", bare == 0, $"{bare} bare");
                check($"{name}: within the arrays", over == 0, $"{over} over");
            }
        }

        // A disc with a round rim, so that the gap between two is the number said.
        private static PoolPart Round(double x, double z, double r)
        {
            var part = PoolRules.Make(1, x, z, r);
            part.A2 = part.B2 = part.A3 = part.B3 = part.A5 = part.B5 = 0;
            part.Bubbles = part.Drops = 0;
            return part;
        }

        private static void Melting(Action<string, bool, string> check)
        {
            Build(new[] { Round(4.7, 8, 2.5), Round(10.3, 8, 2.5) }, 0, 0);
            int close = Pieces(Top());
            Build(new[] { Round(4.3, 8, 2.5), Round(10.7, 8, 2.5) }, 0, 0);
            int apart = Pieces(Top());
            check("N75 pools: rims 0.6 m apart are one outline, 1.4 m apart two", close == 1 && apart == 2, $"{close}, {apart}");
            var ring = Enumerable.Range(0, 6).Select(k => Round(8 + 4 * Math.Cos(k * Math.PI / 3), 8 + 4 * Math.Sin(k * Math.PI / 3), 2)).ToArray();
            Build(ring, 0, 0);
            var top = Top();
            var inner = Outline(top).Where(e => Sq(Point(e.A).X - 8) + Sq(Point(e.A).Z - 8) < 9).ToList();
            check("N75 pools: a ring of six leaves a hole with a skirt",
                PoolRules.Field(ring, 6, 8, 8) < 0.5 && Pieces(top) == 1 && inner.Count > 8 && Bare(top) == 0, $"{inner.Count} edges round the hole");
        }

        private static void Border(Action<string, bool, string> check)
        {
            int wrong = 0, shared = 0;
            foreach (var coarse in new[] { false, true })
                for (uint seed = 1; seed <= 20; seed++)
                    foreach (var along in new[] { true, false })
                    {
                        var parts = new[]
                        {
                            along ? PoolRules.Make(seed, 15.3, 7, 2.7) : PoolRules.Make(seed, 7, 15.3, 2.7),
                            along ? PoolRules.Make(seed + 100, 17, 9.5, 2.2) : PoolRules.Make(seed + 100, 9.5, 17, 2.2),
                        };
                        var sets = new List<List<float[]>>();
                        for (int side = 0; side < 2; side++)
                        {
                            Build(parts, along ? side : 0, along ? 0 : side, coarse);
                            double at = side == 0 ? PoolRules.Tile : 0;
                            var set = Triangles(0, Scratch.Sheet).SelectMany(t => new[] { t.A, t.B, t.C }).Distinct()
                                .Where(v => (along ? Point(v).X : Point(v).Z) == at)
                                .Select(v => new[]
                                {
                                    along ? Scratch.Points[3 * v + 2] : Scratch.Points[3 * v], Scratch.Points[3 * v + 1], Scratch.Uv[v],
                                    Scratch.Normals[3 * v], Scratch.Normals[3 * v + 1], Scratch.Normals[3 * v + 2],
                                })
                                .OrderBy(a => a[0]).ThenBy(a => a[1]).ToList();
                            sets.Add(set);
                        }
                        shared += sets[0].Count;
                        if (sets[0].Count != sets[1].Count) wrong++;
                        else wrong += sets[0].Where((a, i) => a.Where((v, k) => Math.Abs(v - sets[1][i][k]) > 1e-5).Any()).Count();
                    }
            check("N76 pools: two tiles meet in the same points, heights, colours and normals", wrong == 0 && shared > 200, $"{wrong} wrong of {shared}");
        }

        private static void Shrinking(Action<string, bool, string> check)
        {
            var parts = new[] { Round(5, 8, 2.7), Round(11.5, 8, 2.7) };
            var areas = new List<double>();
            bool stays = true;
            foreach (var shown in new[] { 1.0, 0.5, 0.1, 0 })
            {
                parts[0].Shown = shown;
                Build(parts, 0, 0);
                areas.Add(Area(Top()));
                stays &= PoolRules.Field(parts, 2, 11.5, 8) >= 0.5;
            }
            Build(new[] { parts[0] }, 0, 0);
            double gone = Area(Top());
            check("N77 pools: a mopped disc's sheet shrinks to nothing and its neighbour's stays",
                areas[0] > areas[1] && areas[1] > areas[2] && areas[2] > areas[3] && areas[3] > 15 && gone == 0 && stays,
                $"{string.Join(" ", areas.Select(a => a.ToString("F1")))}, alone {gone:F1}");
        }

        // A hole is bare at its middle, the disc's own middle stays goo, and another disc over a hole fills it.
        private static void Holes(Action<string, bool, string> check)
        {
            int with = 0, bare = 0, middle = 0, filled = 0, small = 0;
            for (uint seed = 1; seed <= 300; seed++)
            {
                var part = PoolRules.Make(seed, 8, 8, 2 + seed % 5 * 0.6);
                if (PoolRules.Make(seed, 8, 8, 2.1).Holes != 0) small++;
                var one = new[] { part };
                if (PoolRules.Field(one, 1, 8, 8) < 0.99) middle++;
                for (int h = 0; h < part.Holes; h++)
                {
                    with++;
                    double x = 8 + part.HoleX[h], z = 8 + part.HoleZ[h];
                    if (PoolRules.Field(one, 1, x, z) < 0.5) bare++;
                    var over = PoolRules.Make(seed + 5000, x, z, 2.1);
                    if (PoolRules.Field(new[] { part, over }, 2, x, z) >= 0.99) filled++;
                }
            }
            check("N82 pool holes: bare at their middle, filled by a disc on top, the disc's middle stays goo, none in a disc under 2.2 m",
                with > 100 && bare == with && filled == with && middle == 0 && small == 0, $"{with} holes, {bare} bare, {filled} filled, {middle} middles open, {small} in small discs");
        }

        private static void Crowd(Action<string, bool, string> check)
        {
            bool fits = true;
            int vertices = 0, indices = 0;
            for (uint seed = 1; seed <= 20; seed++)
            {
                var rng = new Rng(seed);
                var parts = Enumerable.Range(0, PoolRules.MostInTile)
                    .Select(k => PoolRules.Make(seed * 100 + (uint)k, rng.Range(0, 16), rng.Range(0, 16), PoolRules.Wide(4.5))).ToArray();
                Build(parts, 0, 0);
                fits &= !Scratch.Overrun;
                vertices = Math.Max(vertices, Scratch.Vertices);
                indices = Math.Max(indices, Scratch.Indices);
            }
            check("N78 pools: 32 deep discs in a tile fit the arrays", fits && PoolRules.MostInTile == 32, $"{vertices} vertices, {indices} indices");
        }

        private static void Spots(Action<string, bool, string> check)
        {
            int wrong = 0, far = 0, bubbles = 0, drops = 0;
            for (uint seed = 1; seed <= 200; seed++)
            {
                var rng = new Rng(seed ^ 0x55u);
                var parts = new[]
                {
                    PoolRules.Make(seed, 6, 8, rng.Range(1.9, 4.4)), PoolRules.Make(seed + 1000, rng.Range(9, 13), 8, rng.Range(1.9, 3)),
                };
                foreach (var p in parts)
                    for (int n = 0; n < p.Drops; n++)
                        if (Math.Sqrt(Sq(p.DropX[n]) + Sq(p.DropZ[n])) + p.DropR[n] > p.Radius + 0.8) far++;
                Build(parts, 0, 0);
                // Each is two rings of eight and its top, 72 indices; the third triangle begins with the top.
                for (int i = Scratch.Sheet; i < Scratch.Indices; i += 72)
                {
                    int v = Scratch.Triangles[i + 6];
                    var p = Point(v);
                    double f = PoolRules.Field(parts, 2, p.X, p.Z);
                    bool bubble = Math.Abs(Scratch.Uv[v] - 0.88f) < 1e-6;
                    if (bubble) bubbles++;
                    else drops++;
                    // A place kept in floats is a hair off the one the rule was asked about.
                    if (bubble ? f < 0.95 - 1e-4 : f >= 0.2 + 1e-4) wrong++;
                }
            }
            check("N79 pools: bubbles only where the goo is deep, drops only beside it", wrong == 0 && bubbles > 100 && drops > 100,
                $"{wrong} wrong of {bubbles} bubbles, {drops} drops");
            check("N79 pools: every drop within a mop's reach of its puddle", far == 0, $"{far} too far");
        }

        private static void Rules(Action<string, bool, string> check)
        {
            var tx = new int[PoolRules.MostTiles];
            var tz = new int[PoolRules.MostTiles];
            int most = 0, refused = 0, deep = 0, missed = 0;
            var rng = new Rng(9);
            for (int i = 0; i < 4000; i++)
            {
                bool big = i % 2 == 0;
                double x = rng.Range(-900, 900), z = rng.Range(-900, 900), r = PoolRules.Wide(big ? 4.5 : rng.Range(2, 3.2));
                int n = PoolRules.TilesOf(x, z, r, tx, tz);
                if (n < 0) { if (big) deep++; else refused++; continue; }
                most = Math.Max(most, n);
                // The tile under any point of the disc is among them.
                double a = rng.Range(0, 2 * Math.PI), reach = PoolRules.RimMost * r + PoolRules.Melt;
                int ux = (int)Math.Floor((x + reach * Math.Cos(a)) / 16), uz = (int)Math.Floor((z + reach * Math.Sin(a)) / 16);
                if (!Enumerable.Range(0, n).Any(k => tx[k] == ux && tz[k] == uz)) missed++;
            }
            check("N80 pools: every blob's disc pools, in at most nine tiles, none missed", refused == 0 && deep == 0 && most <= 9 && most > 4 && missed == 0,
                $"{refused} refused, most {most}, {missed} missed; deep ones refused {deep} of 2000");
            check("N80 pools: a disc wider than three tiles is refused", PoolRules.TilesOf(8, 8, 20, tx, tz) == -1, "");
            check("N80 pools: what is pooled", PoolRules.Poolable(0.8, false, true, false) && !PoolRules.Poolable(0.79, false, true, false)
                && !PoolRules.Poolable(1, true, true, false) && !PoolRules.Poolable(1, false, false, false) && !PoolRules.Poolable(1, false, true, true)
                && PoolRules.OnPlane(10.45, 10) && !PoolRules.OnPlane(9.5, 10) && PoolRules.GroundEnough(3, 10) && !PoolRules.GroundEnough(4, 10), "");
            check("N80 pools: redrawn by steps of 0.04, 0.08 coarse, and when it is gone",
                !PoolRules.Redraw(1, 0.97, false) && PoolRules.Redraw(1, 0.96, false) && !PoolRules.Redraw(1, 0.93, true)
                && PoolRules.Redraw(1, 0.92, true) && PoolRules.Redraw(0.05, 0.02, false) && !PoolRules.Redraw(0.02, 0.02, false), "");
            // Owed goo counts on the bar at once and dries first, being parked.
            var ledger = new Ledger();
            ledger.Add(PoolRules.Weight(PoolRules.Stray, 3), false);
            check("N81 owed goo: a landing where nothing is loaded, laid and counted at once, dried first",
                PoolRules.Owed(true, false, true) && PoolRules.Owed(false, true, false) && !PoolRules.Owed(false, true, true)
                && !PoolRules.Owed(false, false, false) && ledger.Laid == 0.2 && ledger.Left == 0.2
                && CleanRules.NextToDry(new[] { false, true }, new[] { 500.0, 0 }, 2) == 1, "");
        }
    }
}
