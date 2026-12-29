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
        internal static double Wall = 0.7, FacingLeast = 0.6;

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

        internal static long Key(int bin, int ix, int iz) => (long)bin << 48 | (long)(ix & 0xffffff) << 24 | (uint)(iz & 0xffffff);

        /// <param name="facing">The wall's flat normal dot the flat way to the plant.</param>
        internal static double WallBy(double facing) => Wall * (FacingLeast + (1 - FacingLeast) * Math.Max(0, Math.Min(1, facing)));
    }
}
