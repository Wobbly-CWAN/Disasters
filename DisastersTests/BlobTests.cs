using System;
using System.Linq;
using Disasters;
using Disasters.Goo;

namespace DisastersTests
{
    /// <summary>The cover's pieces (plan-goo-10 8, offline).</summary>
    internal static class BlobTests
    {
        internal static void Run(Action<string, bool, string> check)
        {
            Sites(check);
            Amount(check);
            Fit(check);
            Emit(check);
            Heights(check);
            Levels(check);
            Wipe(check);
            Holds(check);
            Kept(check);
            Joined(check);
            Union(check);
            MergeTests.Run(check);
        }

        // Light on the outline of a mass only: two bigs that overlap, a small inside a big, and the same pair across a border.
        private static void Union(Action<string, bool, string> check)
        {
            var rules = new CoverRules(1, GooSize.Normal);
            var points = new float[3 * BlobRules.MostVertices];
            var normals = new float[3 * BlobRules.MostVertices];
            var uv = new float[BlobRules.MostVertices];
            var triangles = new int[BlobRules.MostIndices];
            var said = "";
            bool ok = true;
            var a = new BlobRules.Piece { X = 14, Ny = 1, R = 4, Bits = 1 };
            var b = new BlobRules.Piece { X = 17, Ny = 1, R = 4, Bits = 2 };
            var inside = new BlobRules.Piece { X = 14.3f, Ny = 1, R = 1.5f, Bits = 3 };
            foreach (bool coarse in new[] { false, true })
            {
                int each = coarse ? 17 : 37, rim = coarse ? BlobRules.CoarseSpokes : BlobRules.Spokes;
                // Alone: dark edge, light next to it, dark from there in.
                BlobRules.Emit(new[] { a }, 1, rules, 1, null, coarse, 0, 0, points, normals, uv, triangles, out int v, out _);
                int lone = 0;
                for (int i = 0; i < v; i++)
                    if (Math.Abs(uv[i] - (i < rim ? 1 : i < 2 * rim ? (coarse ? 0.8 : 0.86) : BlobRules.BodyU)) > 1e-4) lone++;
                // Two: what lies deep in the other is dark, what lies outside it keeps its light.
                BlobRules.Emit(new[] { a, b }, 2, rules, 1, null, coarse, 0, 0, points, normals, uv, triangles, out v, out _);
                int deep = 0, deepLight = 0, edge = 0, edgeDark = 0;
                for (int i = 0; i < 2 * rim; i++)
                {
                    int at = i % each;
                    var other = i < each ? b : a;
                    double dx = points[3 * i] - other.X, dz = points[3 * i + 2] - other.Z, away = Math.Sqrt(dx * dx + dz * dz);
                    if (i >= each || at >= 2 * rim) continue;
                    if (away < 0.6 * 0.78 * other.R) { deep++; if (uv[i] > 0.3f) deepLight++; }
                    else if (away > other.R) { edge++; if (uv[i] < 0.75f) edgeDark++; }
                }
                var together = (float[])uv.Clone();
                // The small inside the big: no light at all.
                BlobRules.Emit(new[] { a, inside }, 2, rules, 1, null, coarse, 0, 0, points, normals, uv, triangles, out v, out _);
                int light = 0;
                for (int i = each; i < v; i++)
                    if (uv[i] > 0.3f) light++;
                // The other one in the next tile: the same ramp as in one tile.
                BlobRules.Beside(new[] { b }, 1, rules, 1, 0, 0);
                BlobRules.Emit(new[] { a }, 1, rules, 1, null, coarse, 0, 0, points, normals, uv, triangles, out v, out _);
                int across = 0;
                for (int i = 0; i < v; i++)
                    if (Math.Abs(uv[i] - together[i]) > 1e-4) across++;
                // And only for that one mesh.
                BlobRules.Emit(new[] { a }, 1, rules, 1, null, coarse, 0, 0, points, normals, uv, triangles, out v, out _);
                int kept = 0;
                for (int i = 0; i < v; i++)
                    if (Math.Abs(uv[i] - together[i]) > 1e-4) kept++;
                ok &= lone == 0 && deep >= 2 && deepLight == 0 && edge >= 4 && edgeDark == 0 && light == 0 && across == 0 && kept > 0;
                said += $" {lone} lone wrong, {deepLight} of {deep} deep light, {edgeDark} of {edge} edge dark, {light} light inside, " +
                        $"{across} differ across the border, {kept} without it;";
            }
            check("P10 light on the outline of the joined shape only", ok, said);
        }

        // The ramp of the first piece's rim points, with a second piece 3 m off on a plane so far above.
        private static void Joined(Action<string, bool, string> check)
        {
            var rules = new CoverRules(1, GooSize.Normal);
            var points = new float[3 * BlobRules.MostVertices];
            var normals = new float[3 * BlobRules.MostVertices];
            var uv = new float[BlobRules.MostVertices];
            var triangles = new int[BlobRules.MostIndices];
            var said = "";
            bool ok = true;
            foreach (bool coarse in new[] { false, true })
                foreach (float above in new[] { 0f, 1f })
                {
                    var two = new[]
                    {
                        new BlobRules.Piece { Ny = 1, R = 3, Bits = 1 },
                        new BlobRules.Piece { X = 3, Y = above, Ny = 1, R = 3, Bits = 2 },
                    };
                    BlobRules.Emit(two, 2, rules, 1, null, coarse, 0, 0, points, normals, uv, triangles, out int v, out _);
                    int rim = coarse ? BlobRules.CoarseSpokes : BlobRules.Spokes, inner = 0, outer = 0;
                    for (int i = 0; i < 2 * rim; i++)
                    {
                        int at = i < rim ? i : v / 2 + i - rim;
                        if (uv[at] < 0.999f) inner++;
                        else outer++;
                    }
                    ok &= above == 0 ? inner >= 4 && outer >= 8 : inner == 0;
                    said += $" {above} m above: {inner} of {inner + outer} rim points joined;";
                }
            check("P9 overlapping pieces on one plane show one rim", ok, said);
        }

        private static void Sites(Action<string, bool, string> check)
        {
            int moved = 0, all = 0, wrong = 0;
            double[] leastX = { 9, 9, 9 }, mostX = { -9, -9, -9 };
            for (int tx = -40; tx < -20; tx++)
                for (int tz = -10; tz < 10; tz++)
                    for (int site = 0; site < BlobRules.Sites; site++)
                        for (int kind = 0; kind < BlobRules.Kinds; kind++)
                            for (int quarter = 0; quarter < (kind == BlobRules.Big ? 1 : 4); quarter++)
                            {
                                BlobRules.Place(5, tx, tz, site, kind, quarter, out var x, out var z, out var r, out var bits);
                                BlobRules.Place(5, tx, tz, site, kind, quarter, out var x2, out var z2, out var r2, out var bits2);
                                BlobRules.Place(6, tx, tz, site, kind, quarter, out var x3, out var z3, out var r3, out _);
                                all++;
                                if (Math.Abs(x3 - x) + Math.Abs(z3 - z) > 0.02) moved++;
                                double cx = tx * 16 + (site % 4) * 4, cz = tz * 16 + (site / 4) * 4;
                                if (x != x2 || z != z2 || r != r2 || bits != bits2 || x < cx || x > cx + 4 || z < cz || z > cz + 4
                                    || r < BlobRules.RadiusLeast[kind] || r > BlobRules.RadiusMost[kind]) wrong++;
                                double off = x - (cx + (kind == BlobRules.Big ? 2 : (quarter & 1) == 0 ? 1 : 3));
                                leastX[kind] = Math.Min(leastX[kind], off);
                                mostX[kind] = Math.Max(mostX[kind], off);
                            }
            check("P1 the pieces' places and sizes come from the seed, each in its cell",
                  wrong == 0 && moved > 0.9 * all && mostX[0] - leastX[0] > 1.4 && mostX[1] - leastX[1] > 0.4,
                  $"{wrong} of {all} wrong, {moved} moved by another seed, a big's middle {leastX[0]:F2} to {mostX[0]:F2} m off its cell's");
        }

        // The wanted pieces of a flat tile: a big a site.
        private static void Flat(CoverRules rules, uint seed, int tx, int tz, BlobRules.Piece[] pieces, ref int count)
        {
            for (int site = 0; site < BlobRules.Sites; site++)
            {
                BlobRules.Place(seed, tx, tz, site, BlobRules.Big, 0, out var x, out var z, out var r, out var bits);
                double far = CoverRules.Distance(x, z), noise = rules.Noise(x, z);
                if (noise >= rules.Share(far)) continue;
                pieces[count++] = new BlobRules.Piece
                {
                    X = (float)x, Z = (float)z, Ny = 1, R = (float)r, Noise = (float)noise, Far = far, Bits = bits,
                    Slot = (byte)(site * 4), Deep = rules.Patch(x, z) < CoverRules.PatchUnder,
                };
            }
        }

        private static void Amount(Action<string, bool, string> check)
        {
            bool ok = true;
            var said = "";
            var pieces = new BlobRules.Piece[20000];
            // The mean over some leaks: one square is some twenty of the noise's large cells, a few in a hundred either way.
            const int seeds = 12;
            foreach (double away in new[] { 0.0, 300, 1000 })
            {
                double sum = 0, wanted = 0;
                for (uint seed = 317; seed <= 317 * seeds; seed += 317)
                {
                    var rules = new CoverRules(seed, GooSize.Normal);
                    // A 200 m square at so far west of the plant.
                    double ox = GooPlan.PlantX - away - 100, oz = GooPlan.PlantZ - 100;
                    int count = 0;
                    for (int tx = (int)Math.Floor(ox / 16) - 1; tx <= (int)Math.Floor((ox + 200) / 16) + 1; tx++)
                        for (int tz = (int)Math.Floor(oz / 16) - 1; tz <= (int)Math.Floor((oz + 200) / 16) + 1; tz++)
                            Flat(rules, seed, tx, tz, pieces, ref count);
                    var green = new bool[800 * 800];
                    for (int k = 0; k < count; k++)
                    {
                        double scale = BlobRules.Scale(pieces[k], 1, null), reach = pieces[k].R;
                        int i0 = Math.Max(0, (int)((pieces[k].X - reach - ox) * 4)), i1 = Math.Min(799, (int)((pieces[k].X + reach - ox) * 4) + 1);
                        int j0 = Math.Max(0, (int)((pieces[k].Z - reach - oz) * 4)), j1 = Math.Min(799, (int)((pieces[k].Z + reach - oz) * 4) + 1);
                        for (int j = j0; j <= j1; j++)
                            for (int i = i0; i <= i1; i++)
                                if (BlobRules.Holds(pieces[k], ox + (i + 0.5) / 4, 0, oz + (j + 0.5) / 4, scale)) green[j * 800 + i] = true;
                    }
                    int n = 0;
                    double want = 0;
                    foreach (bool one in green)
                        if (one) n++;
                    for (int i = 0; i < 100; i++)
                        for (int j = 0; j < 100; j++) want += rules.Share(CoverRules.Distance(ox + 2 * i + 1, oz + 2 * j + 1)) / 10000;
                    sum += (double)n / green.Length / seeds;
                    wanted += want / seeds;
                }
                // The curve is the share of sites; pieces reach past their sites, so the green is that and up to 12 points more.
                ok &= sum >= wanted - 0.03 && sum <= wanted + 0.12;
                said += $" {away:F0} m: {sum:F3} for {wanted:F3};";
            }
            check("P2 flat ground is as green under the pieces as the curve says, and no more than 12 points over", ok, said);
        }

        private static void Fit(Action<string, bool, string> check)
        {
            var hits = new double[27];
            void Plane(double degrees)
            {
                double slope = Math.Tan(degrees * Math.PI / 180);
                for (int i = 0; i < 9; i++)
                {
                    double a = 2 * Math.PI * (i - 1) / 8, x = i == 0 ? 0 : 3 * Math.Cos(a), z = i == 0 ? 0 : 3 * Math.Sin(a);
                    hits[3 * i] = 10 + x;
                    hits[3 * i + 1] = 5 + slope * x;
                    hits[3 * i + 2] = -7 + z;
                }
            }
            Plane(20);
            bool tilted = BlobRules.Fit(hits, 9, 0.12, out var nx, out var ny, out var nz, out _, out var py, out _);
            double off = Math.Acos(Math.Min(1, -nx * Math.Sin(20 * Math.PI / 180) + ny * Math.Cos(20 * Math.PI / 180))) * 180 / Math.PI;
            Plane(20);
            hits[3 * 3 + 1] += 0.2;
            bool bumped = BlobRules.Fit(hits, 9, 0.12, out _, out var bumpUp, out _, out _, out _, out _);
            Plane(65);
            bool steep = BlobRules.Fit(hits, 9, 0.12, out _, out var steepUp, out _, out _, out _, out _);
            check("P3 the plane under a piece",
                  tilted && off < 1 && Math.Abs(py - 5) < 1e-6 && Math.Abs(nz) < 1e-6 && !bumped && bumpUp >= BlobRules.LeastUp && !steep && steepUp < BlobRules.LeastUp,
                  $"20 degrees: {off:F3} degrees off; a point 0.2 m off {bumped}; 65 degrees {steep}");
        }

        private static BlobRules.Piece Tilted() => new BlobRules.Piece
        {
            X = 105, Y = 40, Z = -200, Nx = 0.3f, Ny = (float)Math.Sqrt(1 - 0.09 - 0.04), Nz = -0.2f, R = 3.3f, Noise = 0,
            Far = 0, Bits = 12345,
        };

        private static void Emit(Action<string, bool, string> check)
        {
            var rules = new CoverRules(1, GooSize.Normal);
            var points = new float[3 * BlobRules.MostVertices];
            var normals = new float[3 * BlobRules.MostVertices];
            var uv = new float[BlobRules.MostVertices];
            var triangles = new int[BlobRules.MostIndices];
            var pieces = new BlobRules.Piece[BlobRules.MostPieces];
            pieces[0] = Tilted();
            var said = "";
            bool ok = true;
            foreach (bool coarse in new[] { false, true })
            {
                var p = pieces[0];
                BlobRules.Emit(pieces, 1, rules, 1, null, coarse, 96, -208, points, normals, uv, triangles, out int v, out int n);
                int wrong = 0;
                double high = BlobRules.Height(p, null), lowest = 9, highest = -9;
                for (int i = 0; i < v; i++)
                {
                    double x = points[3 * i] + 96 - p.X, y = points[3 * i + 1] - p.Y, z = points[3 * i + 2] - 208 - p.Z;
                    double up = x * p.Nx + y * p.Ny + z * p.Nz;
                    lowest = Math.Min(lowest, up);
                    highest = Math.Max(highest, up);
                    if (x * x + y * y + z * z - up * up > p.R * p.R + 1e-4 || uv[i] < 0 || uv[i] > 1
                        || normals[3 * i] * p.Nx + normals[3 * i + 1] * p.Ny + normals[3 * i + 2] * p.Nz <= 0) wrong++;
                }
                for (int t = 0; t < n; t += 3)
                {
                    int a = 3 * triangles[t], b = 3 * triangles[t + 1], c = 3 * triangles[t + 2];
                    if (a >= 3 * v || b >= 3 * v || c >= 3 * v) { wrong++; continue; }
                    double e1x = points[b] - points[a], e1y = points[b + 1] - points[a + 1], e1z = points[b + 2] - points[a + 2];
                    double e2x = points[c] - points[a], e2y = points[c + 1] - points[a + 1], e2z = points[c + 2] - points[a + 2];
                    if ((e1y * e2z - e1z * e2y) * p.Nx + (e1z * e2x - e1x * e2z) * p.Ny + (e1x * e2y - e1y * e2x) * p.Nz <= 0) wrong++;
                }
                ok &= v == (coarse ? 17 : 37) && n / 3 == (coarse ? 24 : 60) && wrong == 0 && Math.Abs(lowest + 0.04) < 1e-4
                      && Math.Abs(highest - high) < 1e-4;
                said += $" {v} vertices, {n / 3} triangles, {wrong} wrong, {lowest:F3} to {highest:F3};";
            }
            for (int i = 0; i < pieces.Length; i++) pieces[i] = Tilted();
            BlobRules.Emit(pieces, pieces.Length, rules, 1, null, false, 96, -208, points, normals, uv, triangles, out int all, out int indices);
            check("P4 a piece's mesh", ok && all == 37 * BlobRules.MostPieces && indices == 180 * BlobRules.MostPieces, said + $" {BlobRules.MostPieces} pieces {all} and {indices / 3}");
        }

        private static void Heights(Action<string, bool, string> check)
        {
            var rules = new CoverRules(3, GooSize.Normal);
            var pieces = new BlobRules.Piece[20000];
            int count = 0;
            for (int tx = -50; tx < -34; tx++)
                for (int tz = -20; tz < -4; tz++) Flat(rules, 3, tx, tz, pieces, ref count);
            int pairs = 0, level = 0;
            for (int i = 0; i < count && pairs < 1000; i++)
                for (int j = i + 1; j < Math.Min(count, i + 6) && pairs < 1000; j++)
                {
                    double dx = pieces[i].X - pieces[j].X, dz = pieces[i].Z - pieces[j].Z, reach = pieces[i].R + pieces[j].R;
                    if (dx * dx + dz * dz > reach * reach) continue;
                    pairs++;
                    if (Math.Abs(BlobRules.Height(pieces[i], null) - BlobRules.Height(pieces[j], null)) <= 0.005) level++;
                }
            // Random heights over 0.08 m and more: a few pairs in a hundred fall within 5 mm, none within a tenth of a millimetre.
            check("P5 overlapping pieces are not as high as each other", pairs == 1000 && level <= 150, $"{level} of {pairs} within 5 mm");
        }

        private static void Levels(Action<string, bool, string> check)
        {
            var rules = new CoverRules(8, GooSize.Normal);
            var pieces = new BlobRules.Piece[20000];
            int count = 0;
            for (int tx = -46; tx < -38; tx++)
                for (int tz = -16; tz < -8; tz++) Flat(rules, 8, tx, tz, pieces, ref count);
            int last = -1, falls = 0, none = 0, deep = 0, all = 0;
            for (int step = 0; step <= 8; step++)
            {
                int shown = 0;
                for (int i = 0; i < count; i++)
                    if (BlobRules.Shown(pieces[i], rules, step / 8.0)) shown++;
                if (shown < last) falls++;
                if (step == 0) none = shown;
                last = shown;
            }
            for (int i = 0; i < count; i++)
            {
                all++;
                if (pieces[i].Deep) deep++;
            }
            var points = new float[3 * BlobRules.MostVertices];
            var normals = new float[3 * BlobRules.MostVertices];
            var uv = new float[BlobRules.MostVertices];
            var triangles = new int[BlobRules.MostIndices];
            var two = new[] { pieces[0], pieces[1] };
            two[0].Slot = 0;
            two[1].Slot = 4;
            two[0].Noise = two[1].Noise = 0;
            var left = new byte[64];
            left[4] = 255;
            BlobRules.Emit(two, 2, rules, 1, left, false, 0, 0, points, normals, uv, triangles, out int v, out _);
            double share = (double)deep / all;
            check("P6 more pieces with the level, none at 0; a mopped one is gone; a quarter are deep",
                  none == 0 && falls == 0 && last == count && v == 37 && share >= 0.2 && share <= 0.3,
                  $"{none} at level 0, {last} of {count} at 1, {v} vertices with one of two gone, deep {share:F3}");
        }

        private static void Wipe(Action<string, bool, string> check)
        {
            var pieces = new[]
            {
                new BlobRules.Piece { X = 0, Ny = 1, R = 1.5f, Slot = 0 },
                new BlobRules.Piece { X = 6, Ny = 1, R = 3.3f, Slot = 4 },
            };
            var left = new byte[64];
            left[0] = left[4] = 255;
            int amount = (int)Math.Ceiling(255 * 0.02 / 0.8), redraws = 0;
            for (int i = 0; i < 40; i++)
            {
                BlobRules.Take(pieces, 2, left, -0.5, 0, 0, 1.6, amount, out bool redraw);
                if (redraw) redraws++;
            }
            check("P7 a wipe empties the small piece under it and leaves the one further off",
                  left[0] == 0 && left[4] == 255 && redraws == 8, $"{left[0]} and {left[4]} left, {redraws} redraws");
        }

        // What the store keeps of a tile that leaves: its wiped bytes, copied out and back.
        private static void Kept(Action<string, bool, string> check)
        {
            var pieces = new BlobRules.Piece[BlobRules.MostPieces];
            for (int i = 0; i < pieces.Length; i++) pieces[i] = new BlobRules.Piece { X = i % 10 * 1.5f, Z = i / 10 * 1.5f, Ny = 1, R = 2, Slot = (byte)i };
            var left = new byte[BlobRules.MostPieces];
            BlobRules.Full(left);
            BlobRules.Take(pieces, pieces.Length, left, 4, 0, 4, 3, 200, out _);
            var kept = (byte[])left.Clone();
            var back = new byte[BlobRules.MostPieces];
            BlobRules.Full(back);
            Array.Copy(kept, back, kept.Length);
            check("P23 wiped pieces come back wiped, every slot at the size it had",
                  left.Any(b => b < 255) && pieces.All(p => BlobRules.Scale(p, 1, left) == BlobRules.Scale(p, 1, back)), "");
        }

        private static void Holds(Action<string, bool, string> check)
        {
            var p = new BlobRules.Piece { X = 1, Y = 2, Z = 3, Ny = 1, R = 3 };
            check("P8 what a piece holds",
                  BlobRules.Holds(p, 1, 2, 3, 1) && !BlobRules.Holds(p, 1, 2.7, 3, 1) && BlobRules.Holds(p, 3.5, 2, 3, 1)
                  && !BlobRules.Holds(p, 3.6, 2, 3, 1), "");
        }
    }
}
