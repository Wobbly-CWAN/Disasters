using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Goo;

namespace DisastersTests
{
    /// <summary>The cover on walls (plan-goo-14 6, offline).</summary>
    internal static class WallTests
    {
        private static readonly float[] Points = new float[3 * MergeRules.MostVertices], Normals = new float[3 * MergeRules.MostVertices];
        private static readonly float[] Uv = new float[MergeRules.MostVertices];
        private static readonly int[] Triangles = new int[MergeRules.MostIndices];
        private static readonly CoverRules Rules = new CoverRules(1, GooSize.Normal);

        private static BlobRules.Piece Piece(double x, double z, double r, double depth, uint bits, int slot = 0) =>
            new BlobRules.Piece { X = (float)x, Y = (float)depth, Z = (float)z, Ny = 1, R = (float)r, Bits = bits, Slot = (byte)slot };

        private static (int V, int N) Emit(BlobRules.Piece[] own, double ox, BlobRules.Piece[] beside = null)
        {
            if (beside != null) BlobRules.Beside(beside, beside.Length, Rules, 1, ox, 0);
            MergeRules.Emit(own, own.Length, Rules, 1, null, false, ox, 0, Points, Normals, Uv, Triangles, out int v, out int n);
            return (v, n);
        }

        internal static void Run(Action<string, bool, string> check)
        {
            Frame(check);
            Keys(check);
            By(check);
            Sketch(check);
            Seam(check);
            Drips(check);
            Curtains(check);
            Wipes(check);
        }

        // Pieces joined to the sheet: a flood through the vertices the triangles share.
        private static int Masses(BlobRules.Piece[] pieces, int count, double level)
        {
            MergeRules.Emit(pieces, count, Rules, level, null, false, 0, 0, Points, Normals, Uv, Triangles, out int v, out int n);
            var of = new int[v];
            var at = new Dictionary<(long, long, long), int>();
            for (int i = 0; i < v; i++) of[i] = i;
            int Root(int i)
            {
                while (of[i] != i) i = of[i] = of[of[i]];
                return i;
            }
            for (int i = 0; i < v; i++)
            {
                var key = ((long)Math.Round(Points[3 * i] * 1000), (long)Math.Round(Points[3 * i + 1] * 1000), (long)Math.Round(Points[3 * i + 2] * 1000));
                if (at.TryGetValue(key, out int other)) of[Root(i)] = Root(other);
                else at[key] = i;
            }
            for (int i = 0; i < n; i += 3)
            {
                of[Root(Triangles[i + 1])] = Root(Triangles[i]);
                of[Root(Triangles[i + 2])] = Root(Triangles[i]);
            }
            var roots = new HashSet<int>();
            for (int i = 0; i < n; i++) roots.Add(Root(Triangles[i]));
            return roots.Count;
        }

        private static BlobRules.Piece Hung(double x, double z, WallRules.Ball ball, uint bits, int slot) =>
            new BlobRules.Piece
            {
                X = (float)(x + ball.X), Y = 37, Z = (float)(z + ball.Z), Ny = 1, R = (float)ball.R, Bits = bits, Slot = (byte)slot,
                Kind = BlobRules.Dab,
            };

        private static void Drips(Action<string, bool, string> check)
        {
            var balls = new WallRules.Ball[WallRules.MostDrip];
            var pieces = new BlobRules.Piece[BlobRules.MostPieces];
            int blobs = 0, with = 0, one = 0, half = 0;
            bool shrink = true;
            double least = 99, most = 0;
            for (uint seed = 1; seed <= 400; seed++)
            {
                uint bits = CoverRules.Hash(seed, 3, 5);
                double r = 1.5 + 1.1 * (seed % 12) / 11.0;
                int drips = WallRules.Drips(bits);
                blobs++;
                if (drips == 0) continue;
                with++;
                int count = 1;
                pieces[0] = Piece(8, 12, r, 37, bits);
                for (int k = 0; k < drips; k++)
                {
                    int n = WallRules.Drip(bits, k, r, balls);
                    for (int i = 0; i < n; i++)
                    {
                        // The end drop is the one swelling.
                        if (i > 0 && i < n - 1) shrink &= balls[i].R <= balls[i - 1].R && balls[i].Z < balls[i - 1].Z;
                        pieces[count] = Hung(8, 12, balls[i], bits + (uint)count, count);
                        count++;
                    }
                    double length = -balls[n - 1].Z - r * Math.Sqrt(1 - Math.Pow(balls[0].X / r, 2));
                    least = Math.Min(least, length);
                    most = Math.Max(most, length);
                }
                if (Masses(pieces, count, 1) == 1) one++;
                if (Masses(pieces, count, 0.5) == 1) half++;
            }
            check("W6 a blob and its drips are one mass at levels 1 and a half, the balls shrinking",
                  one == with && half == with && shrink && with > blobs * 0.65 && with < blobs * 0.85 && least >= 1.5 && most <= 7.5,
                  FormattableString.Invariant($"{with} of {blobs} drip, one mass {one} at 1 and {half} at 0.5, shrinking {shrink}, {least:F1} to {most:F1} m under the blob"));
        }

        private static void Curtains(Action<string, bool, string> check)
        {
            var balls = new WallRules.Ball[WallRules.MostCurtain];
            var pieces = new BlobRules.Piece[BlobRules.MostPieces];
            int all = 0, row = 0, whole = 0, most = 0;
            double least = 99, longest = 0;
            for (uint seed = 1; seed <= 300; seed++)
            {
                uint bits = CoverRules.Hash(seed, 7, 9);
                double r = 0.8 + 4 * (seed % 20) / 19.0, low = 0;
                int n = WallRules.Curtain(bits, r, balls), across = 0;
                most = Math.Max(most, n);
                for (int i = 0; i < n; i++)
                {
                    pieces[i] = Hung(8, 14, balls[i], bits + (uint)i, i);
                    low = Math.Min(low, balls[i].Z);
                    if (balls[i].Chain == 0) across++;
                }
                all++;
                // The grid is one panel's: the longest reach stays on it.
                if (Masses(pieces, across, 1) == 1) row++;
                if (Masses(pieces, n, 1) == 1 && Masses(pieces, n, 0.5) == 1) whole++;
                least = Math.Min(least, -low);
                longest = Math.Max(longest, -low);
            }
            check("W7 a curtain's row is one mass, and with its drips too",
                  row == all && whole == all && least >= 2.5 && longest <= 10 && most <= WallRules.MostCurtain,
                  FormattableString.Invariant($"row one mass {row} of {all}, all of it {whole}, hangs {least:F1} to {longest:F1} m, {most} balls at most"));
        }

        // Mopping and hosing (CoverWipe's rule): a piece sinks as it goes, and a spot elsewhere keeps its own.
        private static void Wipes(Action<string, bool, string> check)
        {
            var pieces = new[] { Piece(8, 8, 2, 37, 1), Piece(14, 8, 2, 37, 2, 1) };
            var left = new byte[BlobRules.MostPieces];
            BlobRules.Full(left);
            double was = BlobRules.Scale(pieces[0], 1, left), high = BlobRules.Height(pieces[0], left);
            bool shrinking = true;
            int redraws = 0, ticks = 0;
            double lowest = high;
            // A tenth of a second of mopping is this much of a byte.
            int amount = (int)(255 * 0.1 / GooPlan.MopTakes);
            while (BlobRules.Scale(pieces[0], 1, left) > 0 && ticks < 1000)
            {
                BlobRules.Take(pieces, 2, left, 8, 37, 8, 1.2, amount, out bool redraw);
                ticks++;
                if (redraw) redraws++;
                double scale = BlobRules.Scale(pieces[0], 1, left), h = BlobRules.Height(pieces[0], left);
                shrinking &= scale <= was && h <= high;
                if (scale > 0) lowest = h;
                was = scale;
                high = h;
            }
            double full = BlobRules.Height(pieces[0], null);
            check("W8 mopping sinks a piece in eight steps and leaves the next one",
                  shrinking && redraws == 8 && lowest < 0.3 * full && left[1] == 255 && ticks * 0.1 >= 2 && ticks * 0.1 <= 15,
                  FormattableString.Invariant($"{ticks * 0.1:F1} s, {redraws} redraws, last seen {lowest / full:F2} of its height, the other {left[1]}"));
        }

        private static void Frame(Action<string, bool, string> check)
        {
            double worst = 0, turn = 0;
            for (int b = 0; b < WallRules.Bins; b++)
            {
                WallRules.Local(b, 123.4, 56.7, -890.1, out var lx, out var ly, out var lz);
                WallRules.World(b, lx, ly, lz, out var x, out var y, out var z);
                worst = Math.Max(worst, Math.Abs(x - 123.4) + Math.Abs(y - 56.7) + Math.Abs(z + 890.1));
                // U x N = W: the y part of the cross product of the two axes' world ways.
                WallRules.World(b, 1, 0, 0, out var ux, out _, out var uz);
                WallRules.World(b, 0, 1, 0, out var nx, out _, out var nz);
                turn = Math.Max(turn, Math.Abs(uz * nx - ux * nz - 1));
            }
            bool share = true, mid = true;
            for (int deg = 0; deg < 360; deg += 45)
            {
                double a = deg * Math.PI / 180, b = (deg + 0.3) * Math.PI / 180, c = (deg - 0.3) * Math.PI / 180;
                int bin = WallRules.Bin(Math.Sin(a), Math.Cos(a));
                share &= WallRules.Bin(Math.Sin(b), Math.Cos(b)) == bin && WallRules.Bin(Math.Sin(c), Math.Cos(c)) == bin;
                WallRules.Normal(bin, out var nx, out var nz);
                mid &= Math.Abs(nx - Math.Sin(a)) < 1e-9 && Math.Abs(nz - Math.Cos(a)) < 1e-9;
            }
            check("W1 the wall's frame", worst < 1e-9 && turn < 1e-9 && share && mid,
                  FormattableString.Invariant($"round trip {worst:E1}, U x N off W {turn:E1}, 0.3 degrees share a bin {share}, axes and 45s mid-bin {mid}"));
        }

        private static void Keys(Action<string, bool, string> check)
        {
            long Of(int bin, double x, double y, double z)
            {
                WallRules.Local(bin, x, y, z, out var lx, out _, out var lz);
                return WallRules.Key(bin, WallRules.Index(lx), WallRules.Index(lz));
            }
            // Bin 0 faces north: x of the wall runs west.
            bool line = Of(0, 16.01, 5, 3) != Of(0, 15.99, 5, 3) && Of(0, -0.01, 5, 3) != Of(0, 0.01, 5, 3) && Of(0, 3, 16.01, 3) != Of(0, 3, 15.99, 3);
            WallRules.Normal(21, out var nx, out var nz);
            bool off = Of(21, 100, 20, 200) == Of(21, 100 + 0.5 * nx, 20, 200 + 0.5 * nz);
            var keys = new HashSet<long>();
            for (int b = 0; b < WallRules.Bins; b++)
                for (int i = -3; i <= 3; i++)
                    for (int j = -3; j <= 3; j++)
                        for (int d = -3; d <= 3; d++) keys.Add(WallRules.Key(b, i, j, d));
            // Walls one behind the other have panels of their own.
            bool behind = WallRules.Key(36, 2, 1, WallRules.Index(40.0)) != WallRules.Key(36, 2, 1, WallRules.Index(120.0))
                          && WallRules.Key(36, 2, 1, WallRules.Index(40.0)) == WallRules.Key(36, 2, 1, WallRules.Index(40.4));
            check("W2 panel keys", line && off && behind && keys.Count == WallRules.Bins * 343,
                  $"lattice lines split {line}, 0.5 m off the wall the same {off}, 80 m behind another {behind}, {keys.Count} of {WallRules.Bins * 343} distinct");
        }

        private static void By(Action<string, bool, string> check)
        {
            double facing = WallRules.WallBy(1), side = WallRules.WallBy(0), back = WallRules.WallBy(-1);
            check("W3 the wall's share", Math.Abs(facing - 1.1) < 1e-9 && Math.Abs(side - 0.66) < 1e-9 && back == side && WallRules.WallBy(1.2) <= WallRules.Wall,
                  FormattableString.Invariant($"facing {facing:F3}, sideways {side:F3}, away {back:F3}"));
        }

        private static void Sketch(Action<string, bool, string> check)
        {
            bool ok = true;
            var said = "";
            int bin = 33;
            WallRules.Normal(bin, out var nx, out var nz);
            foreach (double apart in new[] { 8.4, 7.2, 6.66 })
            {
                var ground = Emit(new[] { Piece(8 - apart / 2, 8, 3, 0, 1), Piece(8 + apart / 2, 8, 3, 0, 2) }, 0);
                var pieces = new[] { Piece(8 - apart / 2, 8, 3, 37, 1), Piece(8 + apart / 2, 8, 3, 37, 2) };
                var wall = Emit(pieces, 0);
                double low = double.MaxValue, high = double.MinValue, least = 1;
                for (int i = 0; i < wall.V; i++)
                {
                    WallRules.World(bin, Points[3 * i], Points[3 * i + 1], Points[3 * i + 2], out var x, out _, out var z);
                    double off = x * nx + z * nz - 37;
                    low = Math.Min(low, off);
                    high = Math.Max(high, off);
                    WallRules.World(bin, Normals[3 * i], Normals[3 * i + 1], Normals[3 * i + 2], out var mx, out _, out var mz);
                    least = Math.Min(least, mx * nx + mz * nz);
                }
                // Under the plane by the outline's sinking only.
                double most = pieces.Max(p => BlobRules.Height(p, null));
                ok &= wall == ground && wall.V > 0 && low >= -0.05 && high <= most + 0.05 && least > 0;
                said += FormattableString.Invariant($" {apart}: {wall.V}/{ground.V} vertices, {wall.N}/{ground.N} indices, off the wall {low:F3} to {high:F3} (piece {most:F3}), normal . N at least {least:F2};");
            }
            check("W4 the sketch on a wall", ok, said);
        }

        private static void Seam(Action<string, bool, string> check)
        {
            var one = new[] { Piece(15, 8, 2, 37, 3) };
            var two = new[] { Piece(19.5, 8.5, 2, 37, 4, 1) };
            List<(double Y, double Z)> Line(BlobRules.Piece[] own, double ox, BlobRules.Piece[] beside)
            {
                var (v, _) = Emit(own, ox, beside);
                var at = new List<(double, double)>();
                for (int i = 0; i < v; i++)
                    if (Math.Abs(Points[3 * i] + ox - 16) < 1e-4) at.Add((Math.Round(Points[3 * i + 1], 4), Math.Round(Points[3 * i + 2], 4)));
                return at.OrderBy(p => p.Item2).ThenBy(p => p.Item1).ToList();
            }
            var left = Line(one, 0, two);
            var right = Line(two, 16, one);
            bool same = left.Count > 0 && left.Count == right.Count && left.Zip(right, (a, b) => Math.Abs(a.Y - b.Y) + Math.Abs(a.Z - b.Z)).Max() < 2e-4;
            check("W5 two panels' seam", same, $"{left.Count} and {right.Count} vertices on the line");
        }
    }
}
