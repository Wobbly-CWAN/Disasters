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
        private static volatile float[] _off;
        private static double _built = double.NaN;
        private static int _building;

        /// <summary>The map as it is now, another array after each build; null before the first.</summary>
        internal static float[] Current => _off;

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
            var ground = new float[Side * Side];
            var open = new bool[Side * Side];
            if (!SeaDepth.Points(ground, open))
            {
                Volatile.Write(ref _built, level);
                return;
            }
            // At the flat level the holes inland hold water too, and their edges get no run-up.
            bool flat = level <= Sea.Flat + 0.05;
            var off = new float[Side * Side];
            var wet = new bool[Side * Side];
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
