using System;

namespace Disasters.Goo
{
    /// <summary>The cover on walls (plan-goo-14 1): a wall is a tile stood on its side. A wall's frame goes by its flat
    /// normal's bin: N the bin's middle, level; W the world's up; U = N x W, so U x N = W. A point's local numbers are
    /// x along the wall, y out of it and z up it, which is what <see cref="MergeRules"/> cuts. No Unity types.</summary>
    internal static class WallRules
    {
        /// <summary>2.5 degrees each, so that walls along the axes and at 45 degrees are mid-bin.</summary>
        internal const int Bins = 144;
        internal const double BinDegrees = 360.0 / Bins, Side = 16;

        /// <summary>The wall's part of the ground's share, and of that what a wall facing away from the plant has.</summary>
        internal static double Wall = 1.1, FacingLeast = 0.6;
        /// <summary>A panel's pieces at most: its blobs, the drips under them and its curtains.</summary>
        internal const int MostPieces = 128;

        internal static int Bin(double nx, double nz)
        {
            int bin = (int)Math.Floor(Math.Atan2(nx, nz) * (180 / Math.PI) / BinDegrees + 0.5);
            return ((bin % Bins) + Bins) % Bins;
        }

        internal static void Normal(int bin, out double nx, out double nz)
        {
            double a = bin * BinDegrees * (Math.PI / 180);
            nx = Math.Sin(a);
            nz = Math.Cos(a);
        }

        internal static void Local(int bin, double x, double y, double z, out double lx, out double ly, out double lz)
        {
            Normal(bin, out var nx, out var nz);
            lx = -nz * x + nx * z;
            ly = nx * x + nz * z;
            lz = y;
        }

        internal static void World(int bin, double lx, double ly, double lz, out double x, out double y, out double z)
        {
            Normal(bin, out var nx, out var nz);
            x = -nz * lx + nx * ly;
            y = lz;
            z = nx * lx + nz * ly;
        }

        internal static int Index(double local) => (int)Math.Floor(local / Side);

        internal static long Key(int bin, int ix, int iz) => Key(bin, ix, iz, 0);

        /// <summary>With the wall's depth, in the same 16 m steps: walls one behind the other along a street are panels of
        /// their own (without it a third wall anywhere on the line found no room, more than half of all in the city).</summary>
        internal static long Key(int bin, int ix, int iz, int id) =>
            (long)bin << 56 | (long)(ix & 0xffff) << 40 | (long)(id & 0xffff) << 24 | (uint)(iz & 0xffffff);

        /// <param name="facing">The wall's flat normal dot the flat way to the plant.</param>
        internal static double WallBy(double facing) => Wall * (FacingLeast + (1 - FacingLeast) * Math.Max(0, Math.Min(1, facing)));

        // ------------------------------------------------------------------ drips and curtains (plan-goo-14 4)

        /// <summary>One ball of a drip or a curtain: along the wall and up from where it hangs, and its chain (a curtain's row is
        /// 0, each drip has its own). A chain is in order downwards, so a ball that can't be laid ends it.</summary>
        internal struct Ball
        {
            internal double X, Z, R;
            internal int Chain;
        }

        /// <summary>A drip's balls at most, its end drop with them, and a curtain's.</summary>
        internal const int MostDrip = 8, MostCurtain = 48;
        private const int MostChain = 11;
        // A ball's radius in parts of its blob's, from the top down; the next one's middle lies Overlap of both radii lower.
        private static readonly double[] Taper = { 0.42, 0.36, 0.31, 0.28, 0.26 };
        /// <summary>At level a half a ball is drawn 0.78 of its size while the middles stay, so a chain further apart than
        /// this beads. The sizes are for the look (run join1: tongues a metre wide and a metre or two long read as thin
        /// lines, and far off as nothing): a drip is 1.2 to 2 m wide and hangs 2 to 6 m under its blob.</summary>
        internal static double Overlap = 0.68, DripLeast = 0.6, CurtainLeast = 0.65, EndDrop = 1.25, CurtainTaper = 0.88;

        private static double Unit(uint bits, int k) => CoverRules.Hash(bits, k, 29) / 4294967296.0;

        /// <summary>The drips under a small blob: none for a quarter of them, else one or two.</summary>
        internal static int Drips(uint bits) => Unit(bits, 0) < 0.25 ? 0 : Unit(bits, 1) < 0.6 ? 1 : 2;

        /// <summary>Drip <paramref name="k"/> of a blob of radius <paramref name="r"/>, from the blob's middle: it starts to one
        /// side at the lower edge and tapers down to a drop. Returns the number of balls.</summary>
        internal static int Drip(uint bits, int k, double r, Ball[] balls)
        {
            double side = (Unit(bits, 2) < 0.5 ? -1 : 1) * (k == 0 ? 1 : -1), u = 0.3 + 0.5 * Unit(bits, 3 + k);
            double x = side * u * r, z = -0.7 * r * Math.Sqrt(1 - u * u);
            int chain = 3 + Math.Min(3, (int)(Unit(bits, 5 + k) * 4)), n = 0;
            double last = 0;
            for (int i = 0; i <= chain; i++)
            {
                double radius = i == chain ? EndDrop * last : Math.Max(DripLeast, r * Taper[Math.Min(i, Taper.Length - 1)]);
                if (i > 0) z -= Overlap * (last + radius);
                balls[n++] = new Ball { X = x, Z = z, R = radius, Chain = 1 + k };
                last = radius;
            }
            return n;
        }

        /// <summary>A curtain under a roof's edge for a roof piece of radius <paramref name="r"/>: a row of 3 to 5 balls (chain 0,
        /// at z 0) and 2 to 4 drips of uneven length, 2.5 to 8 m, under them. Returns the number of balls.</summary>
        internal static int Curtain(uint bits, double r, Ball[] balls)
        {
            double each = 0.75 + 0.35 * Unit(bits, 10);
            // Wide as 1.2 r, but never so wide that the row falls apart.
            int row = Math.Max(3, Math.Min(5, 1 + (int)Math.Ceiling(1.2 * r / (1.4 * each))));
            double wide = Math.Min(1.2 * r, (row - 1) * 1.4 * each);
            int n = 0;
            for (int i = 0; i < row; i++) balls[n++] = new Ball { X = wide * (i / (row - 1.0) - 0.5), R = each };
            int drips = Math.Min(row, 2 + Math.Min(2, (int)(Unit(bits, 11) * 3)));
            for (int d = 0; d < drips; d++)
            {
                // Spread over the row, each under a ball of its own.
                int under = (int)Math.Round(d * (row - 1.0) / (drips - 1));
                double x = balls[under].X, z = 0, last = each, length = 2.5 + 4.5 * Unit(bits, 12 + d);
                for (int i = 0; i < MostChain && -z < length && n < balls.Length - 1; i++)
                {
                    double radius = Math.Max(CurtainLeast, last * CurtainTaper);
                    z -= Overlap * (last + radius);
                    balls[n++] = new Ball { X = x, Z = z, R = radius, Chain = 1 + d };
                    last = radius;
                }
                if (n >= balls.Length) break;
                double drop = EndDrop * last;
                z -= Overlap * (last + drop);
                balls[n++] = new Ball { X = x, Z = z, R = drop, Chain = 1 + d };
            }
            return n;
        }
    }
}
