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

        internal SurgeGround(Func<double, double, double> at)
        {
            for (int i = 0; i < Side; i++)
                for (int j = 0; j < Side; j++) Height[i * Side + j] = (float)at(-Edge + Cell * i, -Edge + Cell * j);
            var shallow = Distance(Shallow);
            for (int k = 0; k < Count; k++) Near[k] = (float)(1 - SurgeMap.Smooth(60, 900, shallow[k]));
            Shore = Distance(SurgeMap.Level);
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
        /// <summary>The front's speed in the open sea, m/s.</summary>
        internal const double Open = 26;
        /// <summary>The open sea's wave over the sea's level, metres, at gain 1.</summary>
        internal const double Rise = 45.5;
        /// <summary>A time no front ever comes; anything near it is a place the wave never reaches.</summary>
        internal const float Never = 1e9f;
        private const float Reached = 1e8f;
        private const int Side = SurgeGround.Side, Count = SurgeGround.Count, DryRings = 4, Smoothings = 3;
        private const double Edge = SurgeGround.Edge, Cell = SurgeGround.Cell, MostBack = 400, SeaBack = 150;

        /// <summary>Seconds until the front arrives, on a clock where the straight front passes the map's first corner at 0.</summary>
        internal readonly float[] Time = new float[Count];
        /// <summary>The height the water reaches, y. In a dry square next to wet ones, 0.3 m under its ground.</summary>
        internal readonly float[] Top = new float[Count];
        /// <summary>Metres of flooded land behind a place that drain through it.</summary>
        internal readonly float[] Back = new float[Count];
        /// <summary>The way the wave runs.</summary>
        internal readonly double Dx, Dz;
        /// <summary>The open sea's height, y.</summary>
        internal readonly double OpenTop;
        private readonly double _start, _landSpeed;

        /// <summary>When the straight front would pass, were there no land.</summary>
        internal double Plane(double x, double z) => (x * Dx + z * Dz - _start) / Open;

        /// <summary>The front's speed over ground <paramref name="g"/> where the water reaches <paramref name="top"/>.</summary>
        internal double Speed(double g, double top)
        {
            double d = Level - g;
            if (d > 0)
            {
                double c = 2 * Math.Sqrt(9.81 * d);
                return c < 12 ? 12 : c > Open ? Open : c;
            }
            double w = (top - g) / 12;
            w = w < 0 ? 0 : w > 1 ? 1 : w;
            double land = 11 * _landSpeed * Math.Sqrt(w);
            return land < 3 ? 3 : land;
        }

        internal static double Smooth(double a, double b, double v)
        {
            double s = (v - a) / (b - a);
            s = s < 0 ? 0 : s > 1 ? 1 : s;
            return s * s * (3 - 2 * s);
        }

        /// <summary><paramref name="from"/> is the side the wave comes from, degrees: 0 from the north, 90 from the east.</summary>
        internal SurgeMap(SurgeGround ground, double from, double gain, double landSpeed = 1)
        {
            double a = from * Math.PI / 180;
            Dx = -Math.Sin(a);
            Dz = -Math.Cos(a);
            _start = -Edge * (Math.Abs(Dx) + Math.Abs(Dz));
            _landSpeed = landSpeed;
            OpenTop = Level + gain * Rise;

            var order = new int[Count];
            var parent = new int[Count];
            int reached = March(ground, gain, order, parent);
            Drain(ground, order, parent, reached);
            Dry(ground);
        }

        private int March(SurgeGround ground, double gain, int[] order, int[] parent)
        {
            var heap = new Heap(Count * 4);
            var done = new bool[Count];
            var h = ground.Height;
            for (int k = 0; k < Count; k++)
            {
                Time[k] = Never;
                parent[k] = -1;
            }
            for (int i = 0; i < Side; i++)
                for (int j = 0; j < Side; j++)
                    if (i == 0 || j == 0 || i == Side - 1 || j == Side - 1)
                    {
                        int k = i * Side + j;
                        Time[k] = (float)Plane(-Edge + Cell * i, -Edge + Cell * j);
                        heap.Push(Time[k], k);
                    }
            int reached = 0;
            while (heap.Count > 0)
            {
                heap.Pop(out float at, out int k);
                if (done[k] || at > Time[k]) continue;
                done[k] = true;
                order[reached++] = k;
                int i = k / Side, j = k % Side;
                double lag = (float)Math.Max(0, Time[k] - Plane(-Edge + Cell * i, -Edge + Cell * j));
                Top[k] = (float)(Level + gain * Rise * (1 - 0.45 * Smooth(0, 90, lag)));
                double top = Top[k];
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
                        parent[to] = k;
                        heap.Push(Time[to], to);
                    }
                }
            }
            return reached;
        }

        // Each square passes what lies behind it, and itself, to the one it was reached from, the last reached first.
        private void Drain(SurgeGround ground, int[] order, int[] parent, int reached)
        {
            for (int n = reached - 1; n >= 0; n--)
            {
                int k = order[n], to = parent[k];
                if (to >= 0) Back[to] = Math.Max(Back[to], Math.Min((float)MostBack, Back[k] + (float)Cell));
            }
            var was = new float[Count];
            for (int pass = 0; pass < Smoothings; pass++)
            {
                Array.Copy(Back, was, Count);
                for (int i = 0; i < Side; i++)
                    for (int j = 0; j < Side; j++)
                    {
                        float sum = 0;
                        int count = 0;
                        for (int x = Math.Max(0, i - 1); x <= Math.Min(Side - 1, i + 1); x++)
                            for (int y = Math.Max(0, j - 1); y <= Math.Min(Side - 1, j + 1); y++, count++) sum += was[x * Side + y];
                        Back[i * Side + j] = sum / count;
                    }
            }
            for (int k = 0; k < Count; k++)
                if (ground.Shore[k] > 0) Back[k] *= (float)(1 - Smooth(0, SeaBack, ground.Shore[k]));
        }

        // Dry squares next to wet ones get a time and a top under their ground, so that reading between squares never invents water.
        private void Dry(SurgeGround ground)
        {
            var time = new float[Count];
            var top = new float[Count];
            for (int ring = 0; ring < DryRings; ring++)
            {
                Array.Copy(Time, time, Count);
                Array.Copy(Top, top, Count);
                for (int i = 1; i < Side - 1; i++)
                    for (int j = 1; j < Side - 1; j++)
                    {
                        int k = i * Side + j;
                        if (!(Time[k] > Reached)) continue;
                        double a = 0, b = 0;
                        int count = 0;
                        for (int n = 0; n < 4; n++)
                        {
                            int to = k + (n == 0 ? Side : n == 1 ? -Side : n == 2 ? 1 : -1);
                            if (!(Time[to] < Reached)) continue;
                            a += Time[to];
                            b += Top[to];
                            count++;
                        }
                        if (count == 0) continue;
                        time[k] = (float)(a / count + 1);
                        top[k] = (float)Math.Min(b / count, ground.Height[k] - 0.3);
                    }
                Array.Copy(time, Time, Count);
                Array.Copy(top, Top, Count);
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
