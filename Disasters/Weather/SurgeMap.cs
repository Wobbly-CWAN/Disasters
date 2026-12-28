using System;

namespace Disasters.Weather
{
    /// <summary>The ground a surge runs over, read once from the heights handed in: 601 x 601 points, 5 m apart, the sea bed
    /// under the sea. Never changed once made, so every map and thread can share it.</summary>
    internal sealed class SurgeGround
    {
        internal const int Side = 601, Count = Side * Side;
        internal const double Edge = 1500, Cell = 5;
        /// <summary>The ground outside the map: 20 m under the resting sea.</summary>
        internal const double Outside = SurgeMap.Level - 20;
        // Ground above this steepens the wave; ground above the sea's level is its shore.
        private const double Shallow = SurgeMap.Level - 8;

        /// <summary>By x first: <c>ix * Side + iz</c>.</summary>
        internal readonly float[] Height = new float[Count];
        /// <summary>0 in open water to 1 by land.</summary>
        internal readonly float[] Near = new float[Count];
        /// <summary>Metres to the nearest ground above the sea's level.</summary>
        internal readonly float[] Shore;
        /// <summary>The ground evened over some 40 m, never under the drawn-back sea: what the wave's size goes by.</summary>
        internal readonly float[] Stand = new float[Count];

        internal SurgeGround(Func<double, double, double> at)
        {
            for (int i = 0; i < Side; i++)
                for (int j = 0; j < Side; j++) Height[i * Side + j] = (float)at(-Edge + Cell * i, -Edge + Cell * j);
            var shallow = Distance(Shallow);
            for (int k = 0; k < Count; k++) Near[k] = (float)(1 - SurgeMap.Smooth(60, 900, shallow[k]));
            Shore = Distance(SurgeMap.Level);
            for (int k = 0; k < Count; k++) Stand[k] = Math.Max(Height[k], (float)Shallow);
            for (int n = 0; n < 2; n++) Even(Stand, StandReach);
        }

        internal double At(double x, double z)
        {
            double fx = (x + Edge) / Cell, fz = (z + Edge) / Cell;
            if (!(fx >= 0 && fz >= 0 && fx <= Side - 1 && fz <= Side - 1)) return Outside;
            int ix = Math.Min((int)fx, Side - 2), iz = Math.Min((int)fz, Side - 2);
            return Read(Height, ix * Side + iz, fx - ix, fz - iz);
        }

        internal static double Read(float[] map, int at, double ax, double az) =>
            (map[at] * (1 - az) + map[at + 1] * az) * (1 - ax) + (map[at + Side] * (1 - az) + map[at + Side + 1] * az) * ax;

        private const int StandReach = 10;

        // A mean over a square of 2 * reach + 1 points, by running sums, first along z and then along x; at the edges over what is there.
        private static void Even(float[] map, int reach)
        {
            var line = new float[Count];
            for (int i = 0; i < Side; i++)
            {
                int at = i * Side;
                double sum = 0;
                for (int j = 0; j < reach; j++) sum += map[at + j];
                for (int j = 0; j < Side; j++)
                {
                    if (j + reach < Side) sum += map[at + j + reach];
                    if (j - reach - 1 >= 0) sum -= map[at + j - reach - 1];
                    line[at + j] = (float)(sum / (Math.Min(j + reach, Side - 1) - Math.Max(j - reach, 0) + 1));
                }
            }
            var sums = new double[Side];
            for (int i = 0; i < reach; i++) for (int j = 0; j < Side; j++) sums[j] += line[i * Side + j];
            for (int i = 0; i < Side; i++)
            {
                double by = 1.0 / (Math.Min(i + reach, Side - 1) - Math.Max(i - reach, 0) + 1);
                for (int j = 0; j < Side; j++)
                {
                    if (i + reach < Side) sums[j] += line[(i + reach) * Side + j];
                    if (i - reach - 1 >= 0) sums[j] -= line[(i - reach - 1) * Side + j];
                    map[i * Side + j] = (float)(sums[j] * by);
                }
            }
        }

        // Metres to the nearest point at or above a height, by two sweeps over the map.
        private float[] Distance(double above)
        {
            var d = new float[Count];
            for (int k = 0; k < Count; k++) d[k] = Height[k] >= above ? 0 : 1e6f;
            for (int s = 0; s < 2; s++)
                for (int a = 0; a < Side; a++)
                    for (int b = 0; b < Side; b++)
                    {
                        int i = s != 0 ? Side - 1 - a : a, j = s != 0 ? Side - 1 - b : b, q = s != 0 ? 1 : -1, k = i * Side + j;
                        if (i + q >= 0 && i + q < Side)
                        {
                            int n = k + q * Side;
                            d[k] = Math.Min(d[k], d[n] + 5);
                            if (j + q >= 0 && j + q < Side) d[k] = Math.Min(d[k], d[n + q] + 7.07f);
                            if (j - q >= 0 && j - q < Side) d[k] = Math.Min(d[k], d[n - q] + 7.07f);
                        }
                        if (j + q >= 0 && j + q < Side) d[k] = Math.Min(d[k], d[k + q] + 5);
                    }
            return d;
        }
    }

    /// <summary>When one wave's front reaches each place and how high its water gets there, worked out once by fast marching.
    /// No Unity types: a worker builds it.</summary>
    internal sealed class SurgeMap
    {
        internal const double Level = 6.5;
        /// <summary>The front's speed in the open sea and over land, m/s, unless the map is made with others.</summary>
        internal const double StandardSea = 60, StandardLand = 28;
        /// <summary>The slowest it gets over land, uphill too, until it stops: faster than anyone runs (8 m/s, 9.6 at the
        /// game's low physics precision, 11.3 at most).</summary>
        internal const double StandardLeast = 14;
        // The speeds the shape of the front line was drawn at: it stays the same at others.
        private const double OldSea = 26, OldLand = 11;
        /// <summary>This map's speeds in the open sea and over land, m/s.</summary>
        internal readonly double Open, Land;
        private readonly double _least;
        /// <summary>A time no front ever comes; anything near it is a place the wave never reaches.</summary>
        internal const float Never = 1e9f;
        private const float Reached = 1e8f;
        private const int Side = SurgeGround.Side, Count = SurgeGround.Count, DryRings = 4;
        private const double Edge = SurgeGround.Edge, Cell = SurgeGround.Cell;

        /// <summary>Seconds until the front arrives, on a clock where the straight front passes the map's first corner at 0.</summary>
        internal readonly float[] Time = new float[Count];
        /// <summary>The front's speed over each square, m/s, for this top.</summary>
        internal readonly float[] Pace = new float[Count];
        /// <summary>By block of 20 x 20 squares (by x first), the least and the most time at the corners of its squares that
        /// are all reached: where the front can't be.</summary>
        internal readonly float[] BlockLeast = new float[Blocks * Blocks], BlockMost = new float[Blocks * Blocks];
        internal const int Block = 20, Blocks = (SurgeGround.Side - 1) / Block;
        private const int Untouched = 4;
        /// <summary>The height the water reaches, y: the same everywhere.</summary>
        internal readonly double Top;
        /// <summary>The way the wave runs.</summary>
        internal readonly double Dx, Dz;
        private readonly double _start;

        /// <summary>When the straight front would pass, were there no land.</summary>
        internal double Plane(double x, double z) => (x * Dx + z * Dz - _start) / Open;

        /// <summary>The front's speed over ground <paramref name="g"/> where the water reaches <paramref name="top"/>.</summary>
        internal double Speed(double g, double top)
        {
            double d = Level - g;
            if (d > 0)
            {
                double f = Open / OldSea, c = 2 * f * Math.Sqrt(9.81 * d);
                return c < 12 * f ? 12 * f : c > Open ? Open : c;
            }
            double w = (top - g) / 12;
            w = w < 0 ? 0 : w > 1 ? 1 : w;
            return Math.Max(_least, Land * Math.Sqrt(w));
        }

        internal static double Smooth(double a, double b, double v)
        {
            double s = (v - a) / (b - a);
            s = s < 0 ? 0 : s > 1 ? 1 : s;
            return s * s * (3 - 2 * s);
        }

        /// <summary><paramref name="from"/> is the side the wave comes from, degrees: 0 from the north, 90 from the east.</summary>
        internal SurgeMap(SurgeGround ground, double from, double top, double open = StandardSea, double land = StandardLand,
                          double least = StandardLeast)
        {
            Open = open;
            Land = land;
            _least = least;
            double a = from * Math.PI / 180;
            Dx = -Math.Sin(a);
            Dz = -Math.Cos(a);
            _start = -Edge * (Math.Abs(Dx) + Math.Abs(Dz));
            Top = top;
            March(ground);
            Dry();
            for (int k = 0; k < Count; k++) Pace[k] = (float)Speed(ground.Height[k], top);
            // Takes the kinks out of the crest line.
            var reached = (float[])Time.Clone();
            Blur(Time, reached);
            Blur(Pace, reached);
            Bound();
        }

        // Two passes of a 5 x 5 mean, only over reached squares and counting only such neighbours, the outer squares left alone.
        // Summed along z first and then over the five lines, which is the same mean for a third of the reads.
        private static void Blur(float[] map, float[] reached)
        {
            var sum = new float[Count];
            var count = new byte[Count];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = Untouched - 2; i < Side - Untouched + 2; i++)
                {
                    int k = i * Side + Untouched, end = i * Side + Side - Untouched;
                    float s = 0;
                    int n = 0;
                    for (int q = k - 2; q < k + 2; q++) if (reached[q] < Reached) { s += map[q]; n++; }
                    for (; k < end; k++)
                    {
                        if (reached[k + 2] < Reached) { s += map[k + 2]; n++; }
                        sum[k] = s;
                        count[k] = (byte)n;
                        if (reached[k - 2] < Reached) { s -= map[k - 2]; n--; }
                    }
                }
                for (int i = Untouched; i < Side - Untouched; i++)
                    for (int k = i * Side + Untouched; k < i * Side + Side - Untouched; k++)
                        if (reached[k] < Reached)
                            map[k] = (sum[k - 2 * Side] + sum[k - Side] + sum[k] + sum[k + Side] + sum[k + 2 * Side])
                                     / (count[k - 2 * Side] + count[k - Side] + count[k] + count[k + Side] + count[k + 2 * Side]);
            }
        }

        private void Bound()
        {
            for (int b = 0; b < Blocks * Blocks; b++)
            {
                BlockLeast[b] = Never;
                BlockMost[b] = float.MinValue;
            }
            for (int i = 0; i < Side - 1; i++)
                for (int j = 0; j < Side - 1; j++)
                {
                    int k = i * Side + j, b = i / Block * Blocks + j / Block;
                    float a = Time[k], c = Time[k + 1], d = Time[k + Side], e = Time[k + Side + 1];
                    float most = Math.Max(Math.Max(a, c), Math.Max(d, e));
                    if (most > Reached) continue;
                    BlockLeast[b] = Math.Min(BlockLeast[b], Math.Min(Math.Min(a, c), Math.Min(d, e)));
                    BlockMost[b] = Math.Max(BlockMost[b], most);
                }
        }

        private void March(SurgeGround ground)
        {
            var heap = new Heap(Count * 4);
            var done = new bool[Count];
            var h = ground.Height;
            for (int k = 0; k < Count; k++) Time[k] = Never;
            for (int i = 0; i < Side; i++)
                for (int j = 0; j < Side; j++)
                    if (i == 0 || j == 0 || i == Side - 1 || j == Side - 1)
                    {
                        int k = i * Side + j;
                        Time[k] = (float)Plane(-Edge + Cell * i, -Edge + Cell * j);
                        heap.Push(Time[k], k);
                    }
            double top = Top;
            while (heap.Count > 0)
            {
                heap.Pop(out float at, out int k);
                if (done[k] || at > Time[k]) continue;
                done[k] = true;
                int i = k / Side, j = k % Side;
                for (int n = 0; n < 4; n++)
                {
                    int x = i + (n == 0 ? 1 : n == 1 ? -1 : 0), y = j + (n == 2 ? 1 : n == 3 ? -1 : 0);
                    if (x < 0 || y < 0 || x >= Side || y >= Side) continue;
                    int to = x * Side + y;
                    if (done[to] || top < h[to] + 0.5) continue;
                    float a1 = Never, b1 = Never;
                    if (x > 0 && done[to - Side]) a1 = Time[to - Side];
                    if (x < Side - 1 && done[to + Side]) a1 = Math.Min(a1, Time[to + Side]);
                    if (y > 0 && done[to - 1]) b1 = Time[to - 1];
                    if (y < Side - 1 && done[to + 1]) b1 = Math.Min(b1, Time[to + 1]);
                    double f = Cell / Speed(h[to], top);
                    float apart = a1 - b1, sum = a1 + b1;
                    double t = Math.Abs(apart) < f ? (sum + Math.Sqrt(2 * f * f - (float)(apart * apart))) / 2 : Math.Min(a1, b1) + f;
                    if (t < Time[to])
                    {
                        Time[to] = (float)t;
                        heap.Push(Time[to], to);
                    }
                }
            }
        }

        // Dry squares next to wet ones get a time, so that reading between squares doesn't end the water at the last wet one.
        private void Dry()
        {
            var time = new float[Count];
            for (int ring = 0; ring < DryRings; ring++)
            {
                Array.Copy(Time, time, Count);
                for (int i = 1; i < Side - 1; i++)
                    for (int j = 1; j < Side - 1; j++)
                    {
                        int k = i * Side + j;
                        if (!(Time[k] > Reached)) continue;
                        double a = 0;
                        int count = 0;
                        for (int n = 0; n < 4; n++)
                        {
                            int to = k + (n == 0 ? Side : n == 1 ? -Side : n == 2 ? 1 : -1);
                            if (!(Time[to] < Reached)) continue;
                            a += Time[to];
                            count++;
                        }
                        if (count > 0) time[k] = (float)(a / count + OldLand / Land);
                    }
                Array.Copy(time, Time, Count);
            }
        }

        private struct Heap
        {
            private readonly float[] _time;
            private readonly int[] _at;
            internal int Count;

            internal Heap(int size)
            {
                _time = new float[size];
                _at = new int[size];
                Count = 0;
            }

            internal void Push(float time, int at)
            {
                int i = Count++;
                while (i > 0 && _time[(i - 1) / 2] > time)
                {
                    _time[i] = _time[(i - 1) / 2];
                    _at[i] = _at[(i - 1) / 2];
                    i = (i - 1) / 2;
                }
                _time[i] = time;
                _at[i] = at;
            }

            internal void Pop(out float time, out int at)
            {
                time = _time[0];
                at = _at[0];
                float last = _time[--Count];
                int lastAt = _at[Count], i = 0;
                while (true)
                {
                    int c = 2 * i + 1;
                    if (c >= Count) break;
                    if (c + 1 < Count && _time[c + 1] < _time[c]) c++;
                    if (_time[c] >= last) break;
                    _time[i] = _time[c];
                    _at[i] = _at[c];
                    i = c;
                }
                _time[i] = last;
                _at[i] = lastAt;
            }
        }
    }
}
