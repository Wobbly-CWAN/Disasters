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
                    for (int j = -3; j <= 3; j++) keys.Add(WallRules.Key(b, i, j));
            check("W2 panel keys", line && off && keys.Count == WallRules.Bins * 49,
                  $"lattice lines split {line}, 0.5 m off the wall the same {off}, {keys.Count} of {WallRules.Bins * 49} distinct");
        }

        private static void By(Action<string, bool, string> check)
        {
            double facing = WallRules.WallBy(1), side = WallRules.WallBy(0), back = WallRules.WallBy(-1);
            check("W3 the wall's share", Math.Abs(facing - 0.7) < 1e-9 && Math.Abs(side - 0.42) < 1e-9 && back == side && WallRules.WallBy(1.2) <= WallRules.Wall,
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
