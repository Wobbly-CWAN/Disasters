using System;
using System.Threading;

namespace Disasters.Weather
{
    /// <summary>How far each place on land is from the still waterline, on the depth map's points. Built on a worker from the
    /// maps alone, again whenever the sea's level has moved.</summary>
    internal static class ShoreMap
    {
        /// <summary>The answer far from the water and past the map.</summary>
        internal const double Far = 1000;
        private const int Side = 601, Cap = 40;
        private const double Edge = 1500, Cell = 5, Again = 0.1;
        private const float Straight = 5f, Slant = 7.07f;
        // Kept from build to build: a flood builds several a second. One build runs at a time, and the bed never changes.
        private static float[] _ground;
        private static bool[] _open, _wet;
        private static readonly float[][] Offs = new float[2][];
        private static volatile float[] _off;
        private static int _version;
        private static double _built = double.NaN;
        private static int _building;

        /// <summary>One more after each build; 0 before the first. The arrays take turns, so they can't tell a new map.</summary>
        internal static int Version => Volatile.Read(ref _version);

        /// <summary>A build on a worker if the level has moved since the last one; one at a time.</summary>
        internal static void Want(double level)
        {
            if (Math.Abs(level - Volatile.Read(ref _built)) <= Again || Interlocked.CompareExchange(ref _building, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { Build(level); }
                // Without it the waves end at the still waterline, and the next move of the level tries again.
                catch (Exception) { Volatile.Write(ref _built, level); }
                finally { Volatile.Write(ref _building, 0); }
            });
        }

        internal static void Build(double level)
        {
            if (_ground == null)
            {
                var heights = new float[Side * Side];
                var holes = new bool[Side * Side];
                if (!SeaDepth.Points(heights, holes))
                {
                    Volatile.Write(ref _built, level);
                    return;
                }
                _open = holes;
                _ground = heights;
            }
            float[] ground = _ground;
            bool[] open = _open;
            // At the flat level the holes inland hold water too, and their edges get no run-up.
            bool flat = level <= Sea.Flat + 0.05;
            if (Offs[0] == null) (Offs[0], Offs[1], _wet) = (new float[Side * Side], new float[Side * Side], new bool[Side * Side]);
            // The one that isn't being read, also after a build that failed.
            var off = ReferenceEquals(Offs[0], _off) ? Offs[1] : Offs[0];
            var wet = _wet;
            for (int i = 0; i < off.Length; i++)
            {
                wet[i] = ground[i] < level && (!flat || open[i]);
                off[i] = wet[i] ? 0 : Cap;
            }
            // The dry points beside a wet one: how far the water's edge is between the two.
            for (int ix = 0; ix < Side; ix++)
                for (int iz = 0; iz < Side; iz++)
                {
                    int i = ix * Side + iz;
                    if (ground[i] < level) continue;
                    if (ix > 0) Beside(i, i - Side);
                    if (ix < Side - 1) Beside(i, i + Side);
                    if (iz > 0) Beside(i, i - 1);
                    if (iz < Side - 1) Beside(i, i + 1);
                }
            // Two passes over the rest, to and fro.
            for (int ix = 0; ix < Side; ix++)
                for (int iz = 0; iz < Side; iz++)
                {
                    int i = ix * Side + iz;
                    if (ground[i] < level) continue;
                    if (iz > 0) From(i, i - 1, Straight);
                    if (ix == 0) continue;
                    From(i, i - Side, Straight);
                    if (iz > 0) From(i, i - Side - 1, Slant);
                    if (iz < Side - 1) From(i, i - Side + 1, Slant);
                }
            for (int ix = Side - 1; ix >= 0; ix--)
                for (int iz = Side - 1; iz >= 0; iz--)
                {
                    int i = ix * Side + iz;
                    if (ground[i] < level) continue;
                    if (iz < Side - 1) From(i, i + 1, Straight);
                    if (ix == Side - 1) continue;
                    From(i, i + Side, Straight);
                    if (iz > 0) From(i, i + Side - 1, Slant);
                    if (iz < Side - 1) From(i, i + Side + 1, Slant);
                }
            _off = off;
            Interlocked.Increment(ref _version);
            Volatile.Write(ref _built, level);

            void Beside(int dry, int by)
            {
                if (!wet[by]) return;
                float to = (float)(Cell * (ground[dry] - level) / (ground[dry] - ground[by]));
                if (to < off[dry]) off[dry] = to;
            }

            void From(int i, int by, float step)
            {
                if (off[by] + step < off[i]) off[i] = off[by] + step;
            }
        }

        /// <summary>Metres from the still waterline on land, 0 in the water, <see cref="Far"/> where far.</summary>
        internal static double Off(double x, double z)
        {
            var off = _off;
            double fx = (x + Edge) / Cell, fz = (z + Edge) / Cell;
            if (off == null || !(fx >= 0 && fz >= 0 && fx <= Side - 1 && fz <= Side - 1)) return Far;
            int ix = Math.Min((int)fx, Side - 2), iz = Math.Min((int)fz, Side - 2);
            double ax = fx - ix, az = fz - iz;
            int at = ix * Side + iz;
            double v = (off[at] * (1 - az) + off[at + 1] * az) * (1 - ax) + (off[at + Side] * (1 - az) + off[at + Side + 1] * az) * ax;
            return v >= Cap - 0.01 ? Far : v;
        }
    }
}
