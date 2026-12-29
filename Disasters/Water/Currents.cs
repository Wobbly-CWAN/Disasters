using System;
using System.Threading.Tasks;

namespace Disasters.Water
{
    /// <summary>Which way the flood's water runs: up the bed's slope while it rises, down it while it falls. A map of the
    /// directions is made once, on a worker.</summary>
    internal static class Currents
    {
        private const int Side = 151;
        private const double Edge = 1500, Cell = 20, Round = 35, Sample = 5, FlatSlope = 0.005, Swirl = 0.15;
        /// <summary>The most the current can be, rising and falling: a turn from one to the other takes 10 s.</summary>
        private const double Turn = 10, Span = 1.2 + 1.2 * 1.4;

        private static double[] _x, _z;
        private static Func<double, double, double> _open;
        private static Task _made;
        private static double _speed, _time;

        /// <summary>The setting: how much of it there is.</summary>
        internal static double Strength = 1;
        /// <summary>More than the setting: while a tsunami's wave moves.</summary>
        internal static double Force = 1;

        internal static bool Ready => _x != null;

        /// <summary>Makes the map on a worker, once. No current until it is ready.</summary>
        internal static void Make(Func<double, double, double> bed, Func<double, double, double> open)
        {
            _open = open;
            if (_made == null) _made = Task.Run(() => Build(bed, open));
        }

        internal static void Build(Func<double, double, double> bed, Func<double, double, double> open)
        {
            _open = open;
            var mean = new double[Side * Side];
            int reach = (int)(Round / Sample);
            for (int ix = 0; ix < Side; ix++)
                for (int iz = 0; iz < Side; iz++)
                {
                    double x = ix * Cell - Edge, z = iz * Cell - Edge, sum = 0;
                    int count = 0;
                    for (int a = -reach; a <= reach; a++)
                        for (int b = -reach; b <= reach; b++)
                        {
                            if ((a * a + b * b) * Sample * Sample > Round * Round) continue;
                            sum += bed(x + a * Sample, z + b * Sample);
                            count++;
                        }
                    mean[ix * Side + iz] = sum / count;
                }
            var wx = new double[Side * Side];
            var wz = new double[Side * Side];
            for (int ix = 1; ix < Side - 1; ix++)
                for (int iz = 1; iz < Side - 1; iz++)
                {
                    int i = ix * Side + iz;
                    double gx = (mean[i + Side] - mean[i - Side]) / (2 * Cell), gz = (mean[i + 1] - mean[i - 1]) / (2 * Cell);
                    double slope = Math.Sqrt(gx * gx + gz * gz);
                    if (slope <= 0) continue;
                    double fade = Math.Min(1, slope / FlatSlope) / slope;
                    wx[i] = gx * fade;
                    wz[i] = gz * fade;
                }
            _z = wz;
            _x = wx;
        }

        /// <summary>The speed the current goes toward at this rate of the level, against the uphill way while it falls.</summary>
        internal static double Speed(double rate)
        {
            double speed = 0.3 + 0.9 * Math.Min(1, Math.Abs(rate) / 0.05);
            return rate < -0.001 ? -1.4 * speed : speed;
        }

        /// <summary>Once a physics step, before <see cref="At"/>.</summary>
        internal static void Step(double rate, double seconds, double time)
        {
            double to = Speed(rate), most = Span / Turn * seconds;
            _speed += Math.Max(-most, Math.Min(most, to - _speed));
            _time = time;
        }

        /// <summary>No current from before.</summary>
        internal static void Reset() => _speed = 0;

        /// <summary>The same as the sea asks for it.</summary>
        internal static void At(double x, double z, out double vx, out double vz)
        {
            var v = At(x, z);
            vx = v.X;
            vz = v.Z;
        }

        /// <summary>The current at a place, m/s: nothing at sea and near today's shore, so that nothing is swept out.</summary>
        internal static V3 At(double x, double z)
        {
            var wx = _x;
            var wz = _z;
            if (wx == null || _open == null) return default;
            double shore = Math.Max(0, Math.Min(1, (0.9 - _open(x, z)) / 0.15));
            if (shore <= 0) return default;
            double fx = Math.Max(0, Math.Min(Side - 1.001, (x + Edge) / Cell)), fz = Math.Max(0, Math.Min(Side - 1.001, (z + Edge) / Cell));
            int ix = (int)fx, iz = (int)fz, i = ix * Side + iz;
            double ax = fx - ix, az = fz - iz;
            double vx = (wx[i] * (1 - az) + wx[i + 1] * az) * (1 - ax) + (wx[i + Side] * (1 - az) + wx[i + Side + 1] * az) * ax;
            double vz = (wz[i] * (1 - az) + wz[i + 1] * az) * (1 - ax) + (wz[i + Side] * (1 - az) + wz[i + Side + 1] * az) * ax;
            double sx = Swirl * 0.7 * Math.Sin(z / 31 + _time / 17), sz = Swirl * 0.7 * Math.Sin(x / 41 - _time / 23);
            double share = shore * Strength * Force;
            return new V3((vx * _speed + sx) * share, 0, (vz * _speed + sz) * share);
        }
    }
}
