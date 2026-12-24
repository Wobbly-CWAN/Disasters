using System;
using System.IO;
using System.IO.Compression;

namespace Disasters.Weather
{
    /// <summary>How deep the sea is, from a map baked out of game 1.2's terrain: 5 m squares, in tenths of a metre.</summary>
    internal static class SeaDepth
    {
        internal const double Outside = 20;
        private const int Side = 601;
        private const double Edge = 1500, Cell = 5;
        private static byte[] _map;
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
                using (var packed = typeof(SeaDepth).Assembly.GetManifestResourceStream("depth.bin.gz"))
                using (var stream = new GZipStream(packed, CompressionMode.Decompress))
                {
                    var map = new byte[Side * Side];
                    for (int at = 0, read; at < map.Length; at += read)
                        if ((read = stream.Read(map, at, map.Length - at)) == 0) throw new InvalidDataException($"only {at} bytes");
                    _map = map;
                }
            }
            catch (Exception e) { Error = e.Message; }
        }

        /// <summary>Metres of water; 0 on land.</summary>
        internal static double At(double x, double z)
        {
            var map = _map;
            double fx = (x + Edge) / Cell, fz = (z + Edge) / Cell;
            if (map == null || !(fx >= 0 && fz >= 0 && fx <= Side - 1 && fz <= Side - 1)) return Outside;
            int ix = Math.Min((int)fx, Side - 2), iz = Math.Min((int)fz, Side - 2);
            double ax = fx - ix, az = fz - iz;
            int at = ix * Side + iz;
            return ((map[at] * (1 - az) + map[at + 1] * az) * (1 - ax) + (map[at + Side] * (1 - az) + map[at + Side + 1] * az) * ax) / 10;
        }
    }
}
