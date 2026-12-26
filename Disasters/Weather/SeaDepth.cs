using System;
using System.IO;
using System.IO.Compression;

namespace Disasters.Weather
{
    /// <summary>How deep the sea is, from a map of the bed baked out of game 1.2's terrain: points 5 m apart, the bed's height
    /// in tenths of a metre over y -25, up to the peak, and after it how open to the sea each point is.</summary>
    internal static class SeaDepth
    {
        /// <summary>The depth past the map at the flat level.</summary>
        internal const double Outside = 20;
        private const int Side = 601;
        private const double Edge = 1500, Cell = 5, Lowest = -25;
        // Ground this steep has the whole run-up; flatter has less, down to the least share.
        private const double FullSlope = 0.15, GentlestRun = 0.35;
        // In water this deep no run-up reaches: 2.5 of the highest.
        private const double ShoreDeep = 5;
        // y 80 in the map's tenths over Lowest.
        private const int PavedTo = 1050;
        private static ushort[] _bed;
        private static byte[] _open, _reach, _paving, _swell, _roof, _shade;
        private static ushort[] _way;
        private static float[] _steep;
        private static bool _tried;

        /// <summary>Why there is no map, or null.</summary>
        internal static string Error { get; private set; }

        /// <summary>Why there is no map of the ways into the streets, or null.</summary>
        internal static string WayError { get; private set; }

        /// <summary>Why there is no map of the roofs, or null.</summary>
        internal static string RoofError { get; private set; }

        /// <summary>The map of the ways is there.</summary>
        internal static bool Ways => _way != null;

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
                    _steep = Slopes(bed);
                    _open = open;
                    _bed = bed;
                }
            }
            catch (Exception e) { Error = e.Message; }
            LoadWays();
            LoadRoofs();
        }

        // How steep the ground is for the run-up, a factor per point: the bed's slope over 30 m, 0 at the map's rim, then the
        // mean over 5 by 5 points.
        private static float[] Slopes(ushort[] bed)
        {
            var slope = new float[Side * Side];
            for (int x = 3; x < Side - 3; x++)
                for (int z = 3, at = x * Side + 3; z < Side - 3; z++, at++)
                {
                    double dx = bed[at + 3 * Side] - bed[at - 3 * Side], dz = bed[at + 3] - bed[at - 3];
                    // Tenths of a metre over 30 m.
                    slope[at] = (float)(Math.Sqrt(dx * dx + dz * dz) / 300);
                }
            // Along x, then along z: the same mean over the square.
            var row = new float[Side * Side];
            for (int x = 0; x < Side; x++)
                for (int z = 0; z < Side; z++)
                {
                    float sum = 0;
                    for (int i = -2; i <= 2; i++) sum += slope[Math.Max(0, Math.Min(Side - 1, x + i)) * Side + z];
                    row[x * Side + z] = sum / 5;
                }
            for (int x = 0; x < Side; x++)
                for (int z = 0; z < Side; z++)
                {
                    float sum = 0;
                    for (int i = -2; i <= 2; i++) sum += row[x * Side + Math.Max(0, Math.Min(Side - 1, z + i))];
                    slope[x * Side + z] = (float)Math.Max(GentlestRun, Math.Min(1, sum / 5 / FullSlope));
                }
            return slope;
        }

        // Three planes: the path from today's sea round the houses (0.1 m), how much of the sea's waves gets there (x 255), and
        // the road or square over the bed map (cm).
        private static void LoadWays()
        {
            try
            {
                using (var packed = typeof(SeaDepth).Assembly.GetManifestResourceStream("way.bin.gz"))
                using (var stream = new GZipStream(packed, CompressionMode.Decompress))
                {
                    var map = new byte[Side * Side * 4];
                    for (int at = 0, read; at < map.Length; at += read)
                        if ((read = stream.Read(map, at, map.Length - at)) == 0) throw new InvalidDataException($"only {at} bytes");
                    var way = new ushort[Side * Side];
                    var reach = new byte[Side * Side];
                    var paving = new byte[Side * Side];
                    for (int i = 0; i < way.Length; i++) way[i] = (ushort)(map[2 * i] | map[2 * i + 1] << 8);
                    Array.Copy(map, 2 * way.Length, reach, 0, reach.Length);
                    Array.Copy(map, 3 * way.Length, paving, 0, paving.Length);
                    // The roads' map was baked with the ground cut off at y 80: over that it has nothing to say.
                    var bed = _bed;
                    for (int i = 0; bed != null && i < paving.Length; i++)
                        if (bed[i] > PavedTo) paving[i] = 0;
                    _reach = reach;
                    _paving = paving;
                    _way = way;
                }
            }
            catch (Exception e) { WayError = e.Message; }
        }

        // Three planes: how much of the sea's waves comes past the houses (x 255), the roof's top, and how high the houses
        // round about stand, both as 1 + 4 x (y - 6.5), 0 for none.
        private static void LoadRoofs()
        {
            try
            {
                using (var packed = typeof(SeaDepth).Assembly.GetManifestResourceStream("roof.bin.gz"))
                using (var stream = new GZipStream(packed, CompressionMode.Decompress))
                {
                    var map = new byte[Side * Side * 3];
                    for (int at = 0, read; at < map.Length; at += read)
                        if ((read = stream.Read(map, at, map.Length - at)) == 0) throw new InvalidDataException($"only {at} bytes");
                    var swell = new byte[Side * Side];
                    var roof = new byte[Side * Side];
                    var shade = new byte[Side * Side];
                    Array.Copy(map, 0, swell, 0, swell.Length);
                    Array.Copy(map, swell.Length, roof, 0, roof.Length);
                    Array.Copy(map, 2 * swell.Length, shade, 0, shade.Length);
                    _roof = roof;
                    _shade = shade;
                    _swell = swell;
                }
            }
            catch (Exception e) { RoofError = e.Message; }
        }

        /// <summary>How much of the sea's big waves comes to a place, houses left out, 0 to 1; without the map,
        /// <see cref="Reach"/>.</summary>
        internal static double Swell(double x, double z) => _swell == null ? Reach(x, z) : Plane(_swell, x, z, 1) / 255;

        /// <summary>How high the houses round about a place stand, y; 0 for none.</summary>
        internal static double Shade(double x, double z)
        {
            var shade = _shade;
            if (shade == null || !Find(x, z, out int at, out double ax, out double az)) return 0;
            return (RoofY(shade[at]) * (1 - az) + RoofY(shade[at + 1]) * az) * (1 - ax)
                   + (RoofY(shade[at + Side]) * (1 - az) + RoofY(shade[at + Side + 1]) * az) * ax;
        }

        /// <summary>How much of a place is under a roof, 0 to 1, and the roof's top there, y; both 0 where there is none.
        /// </summary>
        internal static void House(double x, double z, out double share, out double top)
        {
            share = top = 0;
            var roof = _roof;
            if (roof == null || !Find(x, z, out int at, out double ax, out double az)) return;
            Corner(roof[at], (1 - ax) * (1 - az), ref share, ref top);
            Corner(roof[at + 1], (1 - ax) * az, ref share, ref top);
            Corner(roof[at + Side], ax * (1 - az), ref share, ref top);
            Corner(roof[at + Side + 1], ax * az, ref share, ref top);
            top = share > 0 ? top / share : 0;
        }

        private static double RoofY(byte b) => b == 0 ? 0 : Sea.Flat + (b - 1) / 4.0;

        private static void Corner(byte b, double weight, ref double share, ref double top)
        {
            if (b == 0) return;
            share += weight;
            top += weight * RoofY(b);
        }

        /// <summary>The path from today's sea to a place, round the houses, in metres.</summary>
        internal static double Way(double x, double z)
        {
            var way = _way;
            if (way == null || !Find(x, z, out int at, out double ax, out double az)) return 0;
            return ((way[at] * (1 - az) + way[at + 1] * az) * (1 - ax) + (way[at + Side] * (1 - az) + way[at + Side + 1] * az) * ax) / 10;
        }

        /// <summary>How much of the sea's waves gets to a place, 0 to 1.</summary>
        internal static double Reach(double x, double z) => Plane(_reach, x, z, 1) / 255;

        /// <summary>Metres of road or square over the bed map at a place.</summary>
        internal static double Paving(double x, double z) => Plane(_paving, x, z, 0) / 100;

        // past: the plane's share past the map and without one.
        private static double Plane(byte[] plane, double x, double z, double past)
        {
            if (plane == null || !Find(x, z, out int at, out double ax, out double az)) return past * 255;
            return (plane[at] * (1 - az) + plane[at + 1] * az) * (1 - ax) + (plane[at + Side] * (1 - az) + plane[at + Side + 1] * az) * ax;
        }

        /// <summary>The share of the run-up a place's slope leaves; 1 past the map and without one.</summary>
        internal static double Steep(double x, double z)
        {
            var steep = _steep;
            if (steep == null || !Find(x, z, out int at, out double ax, out double az)) return 1;
            return (steep[at] * (1 - az) + steep[at + 1] * az) * (1 - ax) + (steep[at + Side] * (1 - az) + steep[at + Side + 1] * az) * ax;
        }

        /// <summary>For <see cref="ShoreMap"/>, by the map's points [ix * 601 + iz]: the ground's height, paving and all, and
        /// whether the point is all open to the sea. False without a map.</summary>
        internal static bool Points(float[] ground, bool[] open)
        {
            var bed = _bed;
            if (bed == null) return false;
            var paving = _paving;
            for (int i = 0; i < bed.Length; i++)
            {
                ground[i] = (float)(bed[i] / 10.0 + Lowest + (paving == null ? 0 : paving[i] / 100.0));
                open[i] = _open[i] == 255;
            }
            return true;
        }

        /// <summary>All the sea's shape needs of a place at a level. At the flat one the depth is today's; over it, the road
        /// or square over the bed map is taken off.</summary>
        internal static void Shore(double x, double z, double level, out ShorePoint s)
        {
            s = default;
            Refresh(x, z, level, ref s);
        }

        /// <summary>The same into a point that may hold this place's answer at another level: its way is kept.</summary>
        internal static void Refresh(double x, double z, double level, ref ShorePoint s)
        {
            bool raised = level > Sea.Flat;
            s.Level = level;
            s.Depth = At(x, z, level);
            s.Paving = raised ? Paving(x, z) : 0;
            if (raised) s.Depth = Math.Max(0, s.Depth - s.Paving);
            s.Open = Open(x, z, level);
            s.Off = ShoreMap.Off(x, z);
            // The bed's, so the same at every level; asked only where there can be a shore.
            if (s.Steep == 0 && s.Depth < ShoreDeep && (s.Depth > 0 || s.Off < ShoreMap.Far)) s.Steep = (float)Steep(x, z);
            if (s.Ways || !(s.Open < 1) || _way == null) return;
            s.Ways = true;
            s.Way = Way(x, z);
            s.Reach = Reach(x, z);
            s.Swell = Swell(x, z);
            s.Shade = Shade(x, z);
            House(x, z, out s.House, out s.Top);
            // How the path grows, not made one long: the chain rule.
            s.Wx = (Way(x + Cell, z) - Way(x - Cell, z)) / (2 * Cell);
            s.Wz = (Way(x, z + Cell) - Way(x, z - Cell)) / (2 * Cell);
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
