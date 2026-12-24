using System;
using System.IO;
using System.IO.Compression;

namespace Disasters.Weather
{
    /// <summary>How deep the sea is, from a map of the bed baked out of game 1.2's terrain: points 5 m apart, the bed's height
    /// in tenths of a metre over y -25, capped at y 80, and after it how open to the sea each point is.</summary>
    internal static class SeaDepth
    {
        /// <summary>The depth past the map at the flat level.</summary>
        internal const double Outside = 20;
        private const int Side = 601;
        private const double Edge = 1500, Cell = 5, Lowest = -25;
        private static ushort[] _bed;
        private static byte[] _open;
        private static bool _tried;

        /// <summary>Why there is no map, or null.</summary>
        internal static string Error { get; private set; }

        /// <summary>Once, on the main thread, before anything asks.</summary>
        internal static void Load()
        {
            if (_tried) return;
            _tried = true;
            try
            {
                using (var packed = typeof(SeaDepth).Assembly.GetManifestResourceStream("bed.bin.gz"))
                using (var stream = new GZipStream(packed, CompressionMode.Decompress))
                {
                    var map = new byte[Side * Side * 3];
                    for (int at = 0, read; at < map.Length; at += read)
                        if ((read = stream.Read(map, at, map.Length - at)) == 0) throw new InvalidDataException($"only {at} bytes");
                    var bed = new ushort[Side * Side];
                    var open = new byte[Side * Side];
                    for (int i = 0; i < bed.Length; i++) bed[i] = (ushort)(map[2 * i] | map[2 * i + 1] << 8);
                    Array.Copy(map, 2 * bed.Length, open, 0, open.Length);
                    _open = open;
                    _bed = bed;
                }
            }
            catch (Exception e) { Error = e.Message; }
        }

        /// <summary>Metres of water at the sea's level, waves aside; 0 on dry land. Not for a job: see the other.</summary>
        internal static double At(double x, double z) => At(x, z, Sea.Level);

        /// <summary>Metres of water at a level. Each of the map's points is dry or not on its own, so that land beside the water
        /// takes nothing from the depth there.</summary>
        internal static double At(double x, double z, double level)
        {
            // Find written out, and nothing called: the storm sea's picture asks here thousands of times a frame.
            var bed = _bed;
            double fx = (x + Edge) / Cell, fz = (z + Edge) / Cell;
            if (bed == null || !(fx >= 0 && fz >= 0 && fx <= Side - 1 && fz <= Side - 1))
                return Math.Max(0, Outside + level - Sea.Flat);
            int ix = (int)fx, iz = (int)fz;
            if (ix > Side - 2) ix = Side - 2;
            if (iz > Side - 2) iz = Side - 2;
            double ax = fx - ix, az = fz - iz;
            int at = ix * Side + iz;
            // In tenths over Lowest, as the map is.
            double top = (level - Lowest) * 10;
            double a = top - bed[at], b = top - bed[at + 1], c = top - bed[at + Side], d = top - bed[at + Side + 1];
            if (a < 0) a = 0;
            if (b < 0) b = 0;
            if (c < 0) c = 0;
            if (d < 0) d = 0;
            return ((a * (1 - az) + b * az) * (1 - ax) + (c * (1 - az) + d * az) * ax) / 10;
        }

        /// <summary>The bed's height; past the map and without one, the depth there under the flat level.</summary>
        internal static double Bed(double x, double z)
        {
            var bed = _bed;
            if (bed == null || !Find(x, z, out int at, out double ax, out double az)) return Sea.Flat - Outside;
            return ((bed[at] * (1 - az) + bed[at + 1] * az) * (1 - ax) + (bed[at + Side] * (1 - az) + bed[at + Side + 1] * az) * ax) / 10
                   + Lowest;
        }

        /// <summary>How big waves may be: 1 over today's sea, down to 0.25 from 150 m inland of its shore.</summary>
        internal static double Open(double x, double z)
        {
            var open = _open;
            if (open == null || !Find(x, z, out int at, out double ax, out double az)) return 1;
            return ((open[at] * (1 - az) + open[at + 1] * az) * (1 - ax) + (open[at + Side] * (1 - az) + open[at + Side + 1] * az) * ax) / 255;
        }

        /// <summary>The same at a level: 1 everywhere at the flat one, so that today's sea stays as it is in the holes inland too,
        /// and the map's from 2 m over it.</summary>
        internal static double Open(double x, double z, double level) => level <= Sea.Flat ? 1 : Raised(Open(x, z), level);

        internal static double Raised(double open, double level) => 1 - (1 - open) * SeaShape.Smooth(Sea.Flat, Sea.Flat + 2, level);

        // The map's square a place is in and where in it; false past the map.
        private static bool Find(double x, double z, out int at, out double ax, out double az)
        {
            double fx = (x + Edge) / Cell, fz = (z + Edge) / Cell;
            at = 0;
            ax = az = 0;
            if (!(fx >= 0 && fz >= 0 && fx <= Side - 1 && fz <= Side - 1)) return false;
            int ix = Math.Min((int)fx, Side - 2), iz = Math.Min((int)fz, Side - 2);
            ax = fx - ix;
            az = fz - iz;
            at = ix * Side + iz;
            return true;
        }
    }
}
