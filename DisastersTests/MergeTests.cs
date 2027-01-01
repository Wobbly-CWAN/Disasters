using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Disasters;
using Disasters.Goo;

namespace DisastersTests
{
    /// <summary>The cover's merge (plan-goo-13 5, offline). MERGE_CSV=folder: also writes the outlines of the owner's sketch
    /// and of a random patch as CSV, for a drawing.</summary>
    internal static class MergeTests
    {
        private struct V
        {
            internal double X, Y, Z, U;
        }

        private sealed class Mesh
        {
            internal V[] Points;
            internal int[] Triangles;
            internal float[] Raw;

            // Sides of one triangle only that are not the tile's: the outline.
            internal List<(V A, V B)> Outline(double ox = 0, double oz = 0, double side = 16)
            {
                var sides = new Dictionary<(int, int), int>();
                for (int t = 0; t < Triangles.Length; t += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int a = Triangles[t + k], b = Triangles[t + (k + 1) % 3];
                        var key = a < b ? (a, b) : (b, a);
                        sides[key] = sides.TryGetValue(key, out int n) ? n + 1 : 1;
                    }
                bool On(double p, double q, double at) => Math.Abs(p - at) < 1e-4 && Math.Abs(q - at) < 1e-4;
                var outline = new List<(V, V)>();
                foreach (var side_ in sides)
                {
                    if (side_.Value != 1) continue;
                    V a = Points[side_.Key.Item1], b = Points[side_.Key.Item2];
                    if (On(a.X, b.X, ox) || On(a.X, b.X, ox + side) || On(a.Z, b.Z, oz) || On(a.Z, b.Z, oz + side)) continue;
                    outline.Add((a, b));
                }
                return outline;
            }

            // Groups of triangles joined by shared vertices, as the vertices of each.
            internal List<List<V>> Parts()
            {
                var root = Enumerable.Range(0, Points.Length).ToArray();
                int Find(int i) => root[i] == i ? i : root[i] = Find(root[i]);
                for (int t = 0; t < Triangles.Length; t += 3)
                {
                    root[Find(Triangles[t + 1])] = Find(Triangles[t]);
                    root[Find(Triangles[t + 2])] = Find(Triangles[t]);
                }
                return Triangles.Distinct().GroupBy(Find).Select(g => g.Select(i => Points[i]).ToList()).ToList();
            }
        }

        private static readonly float[] Points = new float[3 * MergeRules.MostVertices], Normals = new float[3 * MergeRules.MostVertices];
        private static readonly float[] Uv = new float[MergeRules.MostVertices];
        private static readonly int[] Triangles = new int[MergeRules.MostIndices];
        private static readonly CoverRules Rules = new CoverRules(1, GooSize.Normal);

        private static BlobRules.Piece Piece(double x, double z, double r, double y = 0, uint bits = 1, double nx = 0, int slot = 0) =>
            new BlobRules.Piece
            {
                X = (float)x, Y = (float)y, Z = (float)z, Nx = (float)nx, Ny = (float)Math.Sqrt(1 - nx * nx), R = (float)r, Bits = bits,
                Slot = (byte)slot,
            };

        private static Mesh Emit(BlobRules.Piece[] own, bool coarse = false, double ox = 0, double oz = 0, BlobRules.Piece[] beside = null)
        {
            if (beside != null) BlobRules.Beside(beside, beside.Length, Rules, 1, ox, oz);
            MergeRules.Emit(own, own.Length, Rules, 1, null, coarse, ox, oz, Points, Normals, Uv, Triangles, out int v, out int n);
            var mesh = new Mesh { Points = new V[v], Triangles = new int[n], Raw = new float[7 * v + n] };
            for (int i = 0; i < v; i++)
                mesh.Points[i] = new V { X = Points[3 * i] + ox, Y = Points[3 * i + 1], Z = Points[3 * i + 2] + oz, U = Uv[i] };
            Array.Copy(Triangles, mesh.Triangles, n);
            Array.Copy(Points, 0, mesh.Raw, 0, 3 * v);
            Array.Copy(Normals, 0, mesh.Raw, 3 * v, 3 * v);
            Array.Copy(Uv, 0, mesh.Raw, 6 * v, v);
            for (int i = 0; i < n; i++) mesh.Raw[7 * v + i] = Triangles[i];
            return mesh;
        }

        // Half the outline's width across z = 8 at x.
        private static double HalfWidth(List<(V A, V B)> outline, double x)
        {
            double most = 0;
            foreach (var (a, b) in outline)
                if ((a.X - x) * (b.X - x) <= 0 && a.X != b.X)
                    most = Math.Max(most, Math.Abs(a.Z + (b.Z - a.Z) * (x - a.X) / (b.X - a.X) - 8));
            return most;
        }

        private static double Off(V a, BlobRules.Piece p) => Math.Abs(Math.Sqrt((a.X - p.X) * (a.X - p.X) + (a.Z - p.Z) * (a.Z - p.Z)) - p.R);

        internal static void Run(Action<string, bool, string> check)
        {
            MergeRules.Lobed = false;
            try
            {
                Sketch(check);
                Lone(check);
                Heights(check);
                Band(check);
                Border(check);
            }
            finally
            {
                MergeRules.Lobed = true;
            }
            Again(check);
            Limits(check);
            Timing(check);
            Necks(check);
            Area(check);
            Detail(check);
            Puddle(check);
            Capped(check);
            var folder = Environment.GetEnvironmentVariable("MERGE_CSV");
            if (folder != null) Draw(folder);
        }

        // The pairs of plan 13 1.2: two pieces of 3 m with their middles so far apart, round x = 8, z = 8.
        private static BlobRules.Piece[] Pair(double apart) => new[] { Piece(8 - apart / 2, 8, 3), Piece(8 + apart / 2, 8, 3, bits: 2) };

        private static void Sketch(Action<string, bool, string> check)
        {
            bool ok = true;
            var said = "";
            foreach (var (name, apart, parts) in new[] { ("gap 2.4", 8.4, 2), ("gap 1.2", 7.2, 2), ("gap 0.66", 6.66, 1), ("middles 4.5", 4.5, 1) })
            {
                var pieces = Pair(apart);
                var mesh = Emit(pieces);
                var outline = mesh.Outline();
                int found = mesh.Parts().Count;
                double middle = HalfWidth(outline, 8), worst = 0;
                if (apart == 8.4)
                    foreach (var (a, _) in outline) worst = Math.Max(worst, Math.Min(Off(a, pieces[0]), Off(a, pieces[1])));
                ok &= found == parts && worst <= 0.05;
                if (apart == 6.66) ok &= Math.Abs(middle - 1.16) <= 0.5;
                if (apart == 4.5) ok &= Math.Abs(middle - 2.72) <= 0.5;
                said += FormattableString.Invariant($" {name}: {found} outlines, half-width at the middle {middle:F2}, off the circles {worst:F3};");
            }
            check("P11 the sketch's three states", ok, said);
        }

        private static void Lone(Action<string, bool, string> check)
        {
            bool ok = true;
            var said = "";
            foreach (bool coarse in new[] { false, true })
            {
                // A long edge: 40 m round a middle far to the left, and one of 3 m.
                var big = Piece(-32, 8, 40);
                var small = Piece(8.3, 7.9, 3);
                var mesh = Emit(new[] { big }, coarse);
                double straight = mesh.Outline().Max(s => Off(s.A, big));
                var other = Emit(new[] { small }, coarse);
                double round = other.Outline().Max(s => Off(s.A, small));
                ok &= straight <= 0.03 && round <= 0.1 && other.Parts().Count == 1;
                said += FormattableString.Invariant($" {(coarse ? 1 : 0.5)} m: straight {straight:F4}, round {round:F3} off;");
            }
            check("P12 a lone piece's edge", ok, said);
        }

        private static void Heights(Action<string, bool, string> check)
        {
            var above = Emit(new[] { Piece(6.5, 8, 3), Piece(9.5, 8, 3, y: 3, bits: 2) });
            var parts = above.Parts();
            bool apart = parts.Count == 2 && parts.All(p => p.All(v => v.Y < 1) || p.All(v => v.Y > 2));
            // 50 degrees apart, the same height in the middle.
            double tilt = Math.Sin(50 * Math.PI / 180);
            int turned = Emit(new[] { Piece(7, 8, 3), Piece(9, 8, 3, bits: 2, nx: tilt) }).Parts().Count;
            var close = Emit(new[] { Piece(6.5, 8, 3), Piece(9.5, 8, 3, y: 0.3, bits: 2) });
            var rim = close.Outline().Select(s => s.A.Y + 0.04).ToList();
            int one = close.Parts().Count;
            check("P13 no join across planes", apart && turned == 2 && one == 1 && rim.Min() >= -1e-4 && rim.Max() <= 0.3 + 1e-4,
                  FormattableString.Invariant($"3 m apart {parts.Count} outlines, unmixed {apart}; 50 degrees apart {turned}; 0.3 m apart {one}, outline {rim.Min():F3} to {rim.Max():F3}"));
        }

        private static double Away(V v, List<(V A, V B)> outline)
        {
            double least = double.MaxValue;
            foreach (var (a, b) in outline)
            {
                double x = b.X - a.X, z = b.Z - a.Z, t = Math.Max(0, Math.Min(1, ((v.X - a.X) * x + (v.Z - a.Z) * z) / (x * x + z * z + 1e-12)));
                x = a.X + x * t - v.X;
                z = a.Z + z * t - v.Z;
                least = Math.Min(least, Math.Sqrt(x * x + z * z));
            }
            return least;
        }

        private static void Band(Action<string, bool, string> check)
        {
            var pair = new[] { Piece(5.5, 8, 3), Piece(9.5, 8, 3, bits: 2) };
            var mesh = Emit(pair);
            var outline = mesh.Outline();
            int rimNot = outline.Count(s => s.A.U != 1 || s.B.U != 1), deepLight = 0, far = 0;
            foreach (var v in mesh.Points)
            {
                // The field at the vertex, worked out again: round pieces on one flat plane.
                double f = 0;
                foreach (var p in pair)
                {
                    double u = Math.Min(1.6, 1 - (Math.Sqrt((v.X - p.X) * (v.X - p.X) + (v.Z - p.Z) * (v.Z - p.Z)) - p.R) / 1.8);
                    if (u > 0) f += u * u;
                }
                if (Math.Sqrt(f) >= 1.5 && v.U > 0) deepLight++;
                if (v.U > 0 && Away(v, outline) > MergeRules.BandBy * 1.8 + 0.5) far++;
            }
            // A small one wholly inside a big one: no light round it.
            var big = Piece(8, 8, 6);
            int lone = Emit(new[] { big }).Points.Count(v => v.U > 0);
            var both = Emit(new[] { big, Piece(8.4, 8, 1.5, bits: 3) });
            int with = both.Points.Count(v => v.U > 0), inside = both.Points.Count(v => v.U > 0 && Math.Sqrt((v.X - 8.4) * (v.X - 8.4) + (v.Z - 8) * (v.Z - 8)) < 2);
            check("P14 the light band is along the outline of the mass only", rimNot == 0 && deepLight == 0 && far == 0 && with == lone && inside == 0,
                  $"{rimNot} outline sides not light, {deepLight} deep light, {far} light far from the outline; lone big {lone} light, with a small in it {with}, {inside} at the small");
        }

        private static void Border(Action<string, bool, string> check)
        {
            var west = new[] { Piece(13, 6, 3), Piece(15.2, 9, 2, y: 0.2, bits: 2, slot: 1), Piece(14, 12, 1.2, bits: 3, slot: 2), Piece(15, 3, 3, y: 3, bits: 4, slot: 3) };
            var east = new[] { Piece(18, 7, 4, bits: 5), Piece(17, 11.5, 2.5, y: 0.1, bits: 6, slot: 1), Piece(17.5, 3, 2, y: 3.2, bits: 7, slot: 2) };
            bool ok = true;
            var said = "";
            foreach (bool coarse in new[] { false, true })
            {
                List<(double, double, double)> Edge(Mesh m) => m.Points.Where(v => Math.Abs(v.X - 16) < 1e-4)
                    .Select(v => (v.Z, v.Y, v.U)).OrderBy(v => v).ToList();
                var a = Edge(Emit(west, coarse, 0, 0, east));
                foreach (bool turned in new[] { false, true })
                {
                    var e = turned ? east.Reverse().ToArray() : east;
                    var w = turned ? west.Reverse().ToArray() : west;
                    var b = Edge(Emit(e, coarse, 16, 0, w));
                    int differ = a.Count != b.Count ? -1 : Enumerable.Range(0, a.Count).Count(i =>
                        Math.Abs(a[i].Item1 - b[i].Item1) > 1e-4 || Math.Abs(a[i].Item2 - b[i].Item2) > 1e-4 || Math.Abs(a[i].Item3 - b[i].Item3) > 1e-4);
                    ok &= a.Count > 4 && differ == 0;
                    said += $" {a.Count} and {b.Count} on the edge, {differ} differ;";
                }
            }
            check("P15 two tiles meet on their border", ok, said);
        }

        // About a plant tile's pieces: 16 bigs, 20 smalls, 10 dabs over the tile and a bit past it.
        private static BlobRules.Piece[] Patch(int seed, int bigs, int smalls, int dabs, double from, double side)
        {
            var random = new Random(seed);
            var pieces = new BlobRules.Piece[bigs + smalls + dabs];
            for (int i = 0; i < pieces.Length; i++)
            {
                int kind = i < bigs ? BlobRules.Big : i < bigs + smalls ? BlobRules.Small : BlobRules.Dab;
                double r = BlobRules.RadiusLeast[kind] + (BlobRules.RadiusMost[kind] - BlobRules.RadiusLeast[kind]) * random.NextDouble();
                pieces[i] = Piece(from + side * random.NextDouble(), from + side * random.NextDouble(), r, bits: (uint)random.Next(), slot: i);
            }
            return pieces;
        }

        private static void Again(Action<string, bool, string> check)
        {
            var pieces = Patch(7, 8, 10, 6, -2, 20);
            var a = Emit(pieces).Raw;
            var b = Emit(pieces).Raw;
            bool same = a.Length == b.Length && a.SequenceEqual(b);
            long before = GC.GetAllocatedBytesForCurrentThread();
            MergeRules.Emit(pieces, pieces.Length, Rules, 1, null, false, 0, 0, Points, Normals, Uv, Triangles, out int v, out _);
            long made = GC.GetAllocatedBytesForCurrentThread() - before;
            check("P16 the same pieces give the same mesh, and nothing is made", same && made == 0 && v > 100, $"same {same}, {made} bytes, {v} vertices");
        }

        private static void Limits(Action<string, bool, string> check)
        {
            MergeRules.Dropped = MergeRules.Overruns = 0;
            var own = Patch(9, 16, 40, 24, 0, 16);
            var around = Patch(10, 100, 200, 100, -5, 26);
            var mesh = Emit(own, false, 0, 0, around);
            int overruns = MergeRules.Overruns;
            MergeRules.Dropped = 0;
            var three = Emit(new[] { Piece(8, 8, 3), Piece(8, 8, 3, y: 3, bits: 2), Piece(8, 8, 3, y: 6, bits: 3) });
            int parts = three.Parts().Count, dropped = MergeRules.Dropped;
            check("P17 the limits", overruns == 0 && mesh.Points.Length > 0 && parts == 2 && dropped > 0,
                  $"{own.Length} pieces and {around.Length} beside: {overruns} overruns, {mesh.Points.Length} vertices; three layers: {parts} drawn, {dropped} samples dropped");
            MergeRules.Dropped = 0;
        }

        // Not on a limit's edge: offline timing of a plant tile, against the plan's stop at 3 ms.
        private static void Timing(Action<string, bool, string> check)
        {
            var pieces = Patch(11, 16, 20, 10, 0, 16);
            var around = Patch(12, 100, 120, 60, -10, 36).Where(p => p.X < 0 || p.X > 16 || p.Z < 0 || p.Z > 16).ToArray();
            var said = "";
            bool ok = true;
            foreach (bool coarse in new[] { false, true })
            {
                var times = new double[60];
                int v = 0, n = 0;
                for (int i = 0; i < times.Length; i++)
                {
                    long began = Stopwatch.GetTimestamp();
                    BlobRules.Beside(around, around.Length, Rules, 1, 0, 0);
                    MergeRules.Emit(pieces, pieces.Length, Rules, 1, null, coarse, 0, 0, Points, Normals, Uv, Triangles, out v, out n);
                    times[i] = (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
                }
                Array.Sort(times);
                ok &= times[30] <= 3;
                said += FormattableString.Invariant($" {(coarse ? "coarse" : "fine")}: median {times[30]:F2} ms, {v} vertices, {n / 3} triangles;");
            }
            if (Environment.GetEnvironmentVariable("TIMING") != null) check("P18 a plant tile's emit offline", ok, said);
            else Console.WriteLine("P18 a plant tile's emit offline: not checked (TIMING=1)," + said);
        }

        // How often the sketch's middle pair (gap 0.66 m between the circles of R) is one shape once the pieces are lobed.
        private static void Necks(Action<string, bool, string> check)
        {
            var random = new Random(31);
            const int seeds = 1000;
            var said = "";
            foreach (double apart in new[] { 6.66, 6.0 })
            {
                int joined = 0;
                for (int i = 0; i < seeds; i++)
                    if (Emit(new[] { Piece(8 - apart / 2, 8, 3, bits: (uint)random.Next()), Piece(8 + apart / 2, 8, 3, bits: (uint)random.Next()) }).Parts().Count == 1)
                        joined++;
                said += FormattableString.Invariant($" R 3, middles {apart} m: {joined} of {seeds} joined;");
            }
            check("P19 necks between lobed pieces (a count, no limit)", true, said);
        }

        private const double Dot = 0.1;

        // The points of a grid from the origin that a mesh's triangles cover, seen from above.
        private static void Fill(bool[] grid, int side, int vertices, int indices, double ox, double oz)
        {
            for (int t = 0; t < indices; t += 3)
            {
                int a = 3 * Triangles[t], b = 3 * Triangles[t + 1], c = 3 * Triangles[t + 2];
                double ax = Points[a] + ox, az = Points[a + 2] + oz, bx = Points[b] + ox, bz = Points[b + 2] + oz, cx = Points[c] + ox, cz = Points[c + 2] + oz;
                double d = (bz - cz) * (ax - cx) + (cx - bx) * (az - cz);
                if (Math.Abs(d) < 1e-12) continue;
                int i0 = Math.Max(0, (int)(Math.Min(ax, Math.Min(bx, cx)) / Dot)), i1 = Math.Min(side - 1, (int)(Math.Max(ax, Math.Max(bx, cx)) / Dot));
                int j0 = Math.Max(0, (int)(Math.Min(az, Math.Min(bz, cz)) / Dot)), j1 = Math.Min(side - 1, (int)(Math.Max(az, Math.Max(bz, cz)) / Dot));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        double x = (i + 0.5) * Dot, z = (j + 0.5) * Dot, l = ((bz - cz) * (x - cx) + (cx - bx) * (z - cz)) / d,
                            m = ((cz - az) * (x - cx) + (ax - cx) * (z - cz)) / d;
                        if (l >= -1e-9 && m >= -1e-9 && l + m <= 1 + 1e-9) grid[j * side + i] = true;
                    }
            }
        }

        // Metres square covered by the pieces over tiles x tiles tiles from the origin: merged, or each its own dome.
        private static double Covered(BlobRules.Piece[] pieces, int tiles, bool merged, bool coarse)
        {
            int side = (int)(16 * tiles / Dot);
            var grid = new bool[side * side];
            var points = new float[3 * BlobRules.MostVertices];
            var normals = new float[3 * BlobRules.MostVertices];
            var uv = new float[BlobRules.MostVertices];
            var triangles = new int[BlobRules.MostIndices];
            for (int tx = 0; tx < tiles; tx++)
                for (int tz = 0; tz < tiles; tz++)
                {
                    var own = pieces.Where(p => (int)(p.X / 16) == tx && (int)(p.Z / 16) == tz).ToArray();
                    int v, n;
                    if (merged)
                    {
                        BlobRules.Beside(pieces.Except(own).ToArray(), pieces.Length - own.Length, Rules, 1, 16 * tx, 16 * tz);
                        MergeRules.Emit(own, own.Length, Rules, 1, null, coarse, 16 * tx, 16 * tz, Points, Normals, Uv, Triangles, out v, out n);
                    }
                    else
                    {
                        BlobRules.Emit(own, own.Length, Rules, 1, null, coarse, 16 * tx, 16 * tz, points, normals, uv, triangles, out v, out n);
                        Array.Copy(points, Points, 3 * v);
                        Array.Copy(triangles, Triangles, n);
                    }
                    Fill(grid, side, v, n, 16 * tx, 16 * tz);
                }
            return grid.Count(g => g) * Dot * Dot;
        }

        private static void Area(Action<string, bool, string> check)
        {
            var said = "";
            double least = double.MaxValue;
            foreach (bool coarse in new[] { false, true })
            {
                // Lone pieces of each kind, one to a tile.
                string lone = "";
                for (int kind = 0; kind < BlobRules.Kinds; kind++)
                {
                    var random = new Random(41 + kind);
                    double merged = 0, plain = 0, circle = 0;
                    for (int i = 0; i < 60; i++)
                    {
                        double r = BlobRules.RadiusLeast[kind] + (BlobRules.RadiusMost[kind] - BlobRules.RadiusLeast[kind]) * random.NextDouble();
                        var one = new[] { Piece(7 + 2 * random.NextDouble(), 7 + 2 * random.NextDouble(), r, bits: (uint)random.Next()) };
                        merged += Covered(one, 1, true, coarse);
                        plain += Covered(one, 1, false, coarse);
                        circle += Math.PI * r * r;
                    }
                    least = Math.Min(least, merged / plain);
                    lone += FormattableString.Invariant($" {new[] { "big", "small", "dab" }[kind]} {merged / plain:F3} ({merged / circle:F2} of R's circle)");
                }
                // Patches over 3 x 3 tiles, sparse to dense.
                string patches = "";
                foreach (var (bigs, smalls, dabs) in new[] { (8, 14, 8), (20, 30, 20), (50, 60, 30) })
                {
                    double merged = 0, plain = 0;
                    for (int seed = 0; seed < 5; seed++)
                    {
                        var patch = Patch(100 + seed, bigs, smalls, dabs, 6, 36);
                        merged += Covered(patch, 3, true, coarse);
                        plain += Covered(patch, 3, false, coarse);
                    }
                    least = Math.Min(least, merged / plain);
                    patches += FormattableString.Invariant($" {bigs + smalls + dabs} pieces {merged / plain:F3}");
                }
                said += $" {(coarse ? "coarse" : "fine")}: lone{lone}; patches{patches};";
            }
            check("P20 the merged sheet covers no less than the pieces did (0.97)", least >= 0.97, said + FormattableString.Invariant($" least {least:F3}"));
        }

        // A puddle as the game hands it to the merge: a piece of its own with noise -1, its wiped byte its amount.
        private static Mesh WithPuddle(BlobRules.Piece[] cover, BlobRules.Piece? puddle, byte left)
        {
            MergeRules.Start(MergeRules.Fine, false, 0, 0);
            MergeRules.Add(cover, cover.Length, Rules, 1, null, 0, 0);
            if (puddle.HasValue) MergeRules.Add(new[] { puddle.Value }, 1, Rules, 1, new[] { left }, 0, 0);
            MergeRules.Cut(Points, Normals, Uv, Triangles, out int v, out int n);
            var mesh = new Mesh { Points = new V[v], Triangles = new int[n] };
            for (int i = 0; i < v; i++) mesh.Points[i] = new V { X = Points[3 * i], Y = Points[3 * i + 1], Z = Points[3 * i + 2], U = Uv[i] };
            Array.Copy(Triangles, mesh.Triangles, n);
            return mesh;
        }

        private static double Flat(Mesh mesh)
        {
            double sum = 0;
            for (int t = 0; t < mesh.Triangles.Length; t += 3)
            {
                V a = mesh.Points[mesh.Triangles[t]], b = mesh.Points[mesh.Triangles[t + 1]], c = mesh.Points[mesh.Triangles[t + 2]];
                sum += Math.Abs((b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X)) / 2;
            }
            return sum;
        }

        private static void Puddle(Action<string, bool, string> check)
        {
            var cover = new[] { Piece(6, 7, 3), Piece(9.5, 7, 3, bits: 2), Piece(8, 10, 3, bits: 3) };
            var puddle = Piece(10, 9, 2, bits: 4);
            puddle.Noise = -1;
            var joined = WithPuddle(cover, puddle, 255);
            var outline = joined.Outline();
            int parts = joined.Parts().Count;
            int rimNot = outline.Count(s => s.A.U != 1 || s.B.U != 1), far = joined.Points.Count(v => v.U > 0 && Away(v, outline) > MergeRules.BandBy * 1.8 + 0.5);
            double without = Flat(WithPuddle(cover, null, 0)), nearlyGone = Flat(WithPuddle(cover, puddle, 1));
            check("P22 a puddle is one outline with the cover it lies in, a nearly dry one adds under 5 %",
                  parts == 1 && rimNot == 0 && far == 0 && nearlyGone <= without * 1.05 && Flat(joined) >= without,
                  FormattableString.Invariant($"{parts} outlines, rim sides not light {rimNot}, light inside {far}; {without:F1}, {Flat(joined):F1}, {nearlyGone:F1} m2"));
        }

        // fix-6 F1.1: a wide puddle is drawn as a big cover piece, and one mopped dry not at all.
        private static void Capped(Action<string, bool, string> check)
        {
            var cover = new[] { Piece(6, 7, 3), Piece(9.5, 7, 3, bits: 2), Piece(8, 10, 3, bits: 3) };
            var wide = Piece(10, 11, PuddleRules.Acting(4.5, true), bits: 4);
            var small = Piece(10, 11, 2.2, bits: 4);
            wide.Noise = small.Noise = -1;
            double a = Flat(WithPuddle(cover, wide, 255)), b = Flat(WithPuddle(cover, small, 255)), without = Flat(WithPuddle(cover, null, 0)),
                   dry = Flat(WithPuddle(cover, wide, 0));
            check("N-cap a puddle of 4.5 m adds no more than one of 2.2 m, a dry one nothing, and with the cover off it keeps its width",
                  Math.Abs(a - b) <= b * 0.02 && Math.Abs(dry - without) < 0.01 && PuddleRules.Acting(4.5, false) == 4.5 && PuddleRules.Acting(1.5, true) == 1.5,
                  FormattableString.Invariant($"4.5 m {a:F1}, 2.2 m {b:F1}, none {without:F1}, dry {dry:F1} m2"));
        }

        // A tile of 3 x 3 at a detail, each tile's pieces added as the game does.
        private static Mesh EmitAt(BlobRules.Piece[][] tiles, int tx, int tz, int detail)
        {
            MergeRules.Start(detail, 16 * tx, 16 * tz);
            MergeRules.Add(tiles[3 * tz + tx], tiles[3 * tz + tx].Length, Rules, 1, null, 16 * tx, 16 * tz);
            for (int i = 0; i < 9; i++)
                if (i != 3 * tz + tx) MergeRules.Add(tiles[i], tiles[i].Length, Rules, 1, null, 16 * (i % 3), 16 * (i / 3));
            MergeRules.Cut(Points, Normals, Uv, Triangles, out int v, out int n);
            var mesh = new Mesh { Points = new V[v], Triangles = new int[n] };
            for (int i = 0; i < v; i++)
                mesh.Points[i] = new V { X = Points[3 * i] + 16 * tx, Y = Points[3 * i + 1], Z = Points[3 * i + 2] + 16 * tz, U = Uv[i] };
            Array.Copy(Triangles, mesh.Triangles, n);
            return mesh;
        }

        private static BlobRules.Piece[][] Tiles(BlobRules.Piece[] patch) =>
            Enumerable.Range(0, 9).Select(i => patch.Where(p => Math.Min(2, (int)(p.X / 16)) == i % 3 && Math.Min(2, (int)(p.Z / 16)) == i / 3).ToArray()).ToArray();

        // Detail by distance (brief-lod): what the ovals cover against every piece its own, and what a tile costs.
        private static void Detail(Action<string, bool, string> check)
        {
            var said = "";
            double least = double.MaxValue, most = 0;
            foreach (var (bigs, smalls, dabs) in new[] { (8, 14, 8), (20, 30, 20), (50, 60, 30), (144, 180, 90) })
            {
                var area = new double[3];
                var balls = new int[3];
                var vertices = new int[3];
                var ms = new double[3];
                for (int seed = 0; seed < 4; seed++)
                {
                    var tiles = Tiles(Patch(300 + seed, bigs, smalls, dabs, 0, 48));
                    for (int detail = 0; detail < 3; detail++)
                    {
                        int side = (int)(48 / Dot);
                        var grid = new bool[side * side];
                        for (int t = 0; t < 9; t++)
                        {
                            MergeRules.Given = MergeRules.Balls = 0;
                            var mesh = EmitAt(tiles, t % 3, t / 3, detail);
                            if (t == 4)
                            {
                                balls[detail] += MergeRules.Balls;
                                vertices[detail] += mesh.Points.Length;
                            }
                            for (int i = 0; i < mesh.Points.Length; i++)
                            {
                                Points[3 * i] = (float)(mesh.Points[i].X - 16 * (t % 3));
                                Points[3 * i + 2] = (float)(mesh.Points[i].Z - 16 * (t / 3));
                            }
                            Array.Copy(mesh.Triangles, Triangles, mesh.Triangles.Length);
                            Fill(grid, side, mesh.Points.Length, mesh.Triangles.Length, 16 * (t % 3), 16 * (t / 3));
                        }
                        area[detail] += grid.Count(g => g) * Dot * Dot;
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        for (int i = 0; i < 50; i++) EmitAt(tiles, 1, 1, detail);
                        ms[detail] += watch.Elapsed.TotalMilliseconds / 50 / 4;
                    }
                }
                for (int detail = 1; detail < 3; detail++)
                {
                    least = Math.Min(least, area[detail] / area[0]);
                    most = Math.Max(most, area[detail] / area[0]);
                }
                said += FormattableString.Invariant($" {bigs + smalls + dabs} pieces: green {area[0] / 4 / 2304:P0}, middle {area[1] / area[0]:F3}, far {area[2] / area[0]:F3} of fine;") +
                        FormattableString.Invariant($" middle tile balls {balls[0] / 4} / {balls[1] / 4} / {balls[2] / 4}, vertices {vertices[0] / 4} / {vertices[1] / 4} / {vertices[2] / 4},") +
                        FormattableString.Invariant($" ms {ms[0]:F2} / {ms[1]:F2} / {ms[2]:F2};");
            }
            check("P21 detail by distance covers what every piece did, within a tenth", least >= 0.95 && most <= 1.10,
                  said + FormattableString.Invariant($" least {least:F3}, most {most:F3}"));
        }

        // Rows for a drawing: "scene,x1,z1,x2,z2" for each side of an outline.
        private static void Draw(string folder)
        {
            var text = new StringBuilder("scene,x1,z1,x2,z2\n");
            void Rows(string scene, IEnumerable<(V A, V B)> sides)
            {
                foreach (var (a, b) in sides) text.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1:F4},{2:F4},{3:F4},{4:F4}", scene, a.X, a.Z, b.X, b.Z));
            }
            foreach (bool lobed in new[] { false, true })
            {
                MergeRules.Lobed = lobed;
                string how = lobed ? "lobed" : "round";
                // The sketch's three distances, one tile each.
                Rows($"{how}-1", Emit(Pair(8.4)).Outline());
                Rows($"{how}-2", Emit(Pair(6.66)).Outline());
                Rows($"{how}-3", Emit(Pair(4.5)).Outline());
            }
            MergeRules.Lobed = true;
            // A patch over 3 x 3 tiles, each with its neighbours' pieces, as in the game; and the pieces' own circles.
            var patch = Patch(20261229, 8, 14, 8, 4, 40);
            for (int tx = 0; tx < 3; tx++)
                for (int tz = 0; tz < 3; tz++)
                {
                    bool Mine(BlobRules.Piece p) => (int)(p.X / 16) == tx && (int)(p.Z / 16) == tz;
                    var mesh = Emit(patch.Where(Mine).ToArray(), false, 16 * tx, 16 * tz, patch.Where(p => !Mine(p)).ToArray());
                    Rows("patch", mesh.Outline(16 * tx, 16 * tz));
                    for (int t = 0; t < mesh.Triangles.Length; t += 3)
                    {
                        V a = mesh.Points[mesh.Triangles[t]], b = mesh.Points[mesh.Triangles[t + 1]], c = mesh.Points[mesh.Triangles[t + 2]];
                        text.AppendLine(string.Format(CultureInfo.InvariantCulture, "tri,{0:F4},{1:F4},{2:F4},{3:F4},{4:F4},{5:F4},{6:F3},{7:F3},{8:F3}",
                                                      a.X, a.Z, b.X, b.Z, c.X, c.Z, a.U, b.U, c.U));
                    }
                }
            foreach (var (name, bigs, smalls, dabs) in new[] { ("sparse", 8, 14, 8), ("half", 20, 30, 20), ("dense", 50, 60, 30) })
            {
                var lod = Patch(20261229, bigs, smalls, dabs, 0, 48);
                var tiles = Tiles(lod);
                for (int detail = 0; detail < 3; detail++)
                    for (int t = 0; t < 9; t++) Rows($"lod-{name}-{detail}", EmitAt(tiles, t % 3, t / 3, detail).Outline(16 * (t % 3), 16 * (t / 3)));
            }
            foreach (var p in patch) text.AppendLine(string.Format(CultureInfo.InvariantCulture, "circle,{0:F4},{1:F4},{2:F4}", p.X, p.Z, p.R));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "meta-outlines.csv"), text.ToString());
        }
    }
}
