using System;

namespace Disasters.Weather
{
    /// <summary>The surge at one place and moment.</summary>
    internal struct SurgePoint
    {
        /// <summary>The surface, y, without the storm's waves.</summary>
        internal double Y;
        /// <summary>The water's speed, m/s.</summary>
        internal double Ux, Uy, Uz;
        /// <summary>White water as forces and knockouts see it, 0 to 1.</summary>
        internal double White;
        /// <summary>White water as drawn, 0 to 1.</summary>
        internal double Foam;
        /// <summary>What is left of the storm's waves here: they go calm in front of the surge.</summary>
        internal double Calm;
    }

    /// <summary>A surge of up to three fronts over one ground, as a formula of the place and the seconds since the launch.
    /// Never changed once made, so any thread can read it.
    /// <para>Everything that reads the water reads this, so nothing is pushed by something nobody sees.</para></summary>
    internal sealed class Surge
    {
        internal const int Most = 3;
        /// <summary>Seconds from the launch until the straight front reaches the map's first corner.</summary>
        internal const double Lead = 19;
        /// <summary>The resting sea while it is drawn back, y.</summary>
        internal const double Drawn = SurgeMap.Level - 8;
        /// <summary>The point of the city's shore that the clock goes by.</summary>
        internal const double ShoreX = 0, ShoreZ = -400;
        /// <summary>The city's ground: what has to be reached before the water falls.</summary>
        internal const double CityWest = -250, CityEast = 500, CitySouth = -430, CityNorth = 100, CityLow = 38, CityHigh = 42;

        private const double Ahead = -20, Step = 0.02, Slope = 7.5, Rim = SurgeGround.Edge - 50;
        private const double FirstFall = 60, Rested = 38, Gone = -8;
        private static readonly double[] Gain = { 1, 0.8, 0.45 };

        internal readonly SurgeGround Ground;
        /// <summary>The side it comes from, degrees: 0 from the north, 90 from the east.</summary>
        internal readonly double From;
        internal readonly SurgeMap[] Maps;
        /// <summary>When the last of the city's ground is reached, seconds since the launch.</summary>
        internal readonly double Full;
        /// <summary>When the first front reaches the city's shore.</summary>
        internal readonly double Shore;
        /// <summary>From here on all water is at its resting 6.5 again.</summary>
        internal readonly double End;
        // How much later each wave starts than the first, and when its water starts to fall.
        private readonly double[] _delay, _fall;

        /// <summary>A side for a seed, evenly between 150 and 240 degrees.</summary>
        internal static double Side(uint seed)
        {
            uint s = seed + 0x9e3779b9u;
            s ^= s >> 16; s *= 0x85ebca6bu;
            s ^= s >> 13; s *= 0xc2b2ae35u;
            s ^= s >> 16;
            return 150 + 90 * (s / 4294967296.0);
        }

        internal Surge(SurgeGround ground, double from, int waves = Most, double height = 1, double landSpeed = 1)
        {
            Ground = ground;
            From = from;
            waves = Math.Max(1, Math.Min(Most, waves));
            Maps = new SurgeMap[waves];
            for (int w = 0; w < waves; w++) Maps[w] = new SurgeMap(ground, from, Gain[w] * height, landSpeed);

            var first = Maps[0];
            double last = 0;
            for (int i = 0; i < SurgeGround.Side; i++)
                for (int j = 0; j < SurgeGround.Side; j++)
                {
                    double x = -SurgeGround.Edge + SurgeGround.Cell * i, z = -SurgeGround.Edge + SurgeGround.Cell * j;
                    int k = i * SurgeGround.Side + j;
                    double g = ground.Height[k];
                    if (x > CityWest && x < CityEast && z > CitySouth && z < CityNorth && g >= CityLow && g <= CityHigh
                        && first.Top[k] > g && first.Time[k] > last) last = first.Time[k];
                }
            Full = Lead + last;
            Shore = Arrival(0, ShoreX, ShoreZ);

            _delay = new double[waves];
            _fall = new double[waves];
            _fall[0] = Full + 10;
            for (int w = 1; w < waves; w++)
            {
                double reaches = Full + (w == 1 ? 70 : 105);
                _delay[w] = reaches - Shore;
                _fall[w] = reaches + 20;
            }
            // The water is back once the last limit and the resting level are.
            End = Full + 155;
            for (double t = _fall[waves - 1]; t < _fall[waves - 1] + 120; t += 0.1)
                if (Limit(waves - 1, t) <= SurgeMap.Level)
                {
                    End = Math.Max(End, t);
                    break;
                }
        }

        /// <summary>When wave <paramref name="wave"/>'s front reaches a place, seconds since the launch; about 1e9 if never.</summary>
        internal double Arrival(int wave, double x, double z)
        {
            var map = Maps[wave];
            double t = Math.Abs(x) < Rim && Math.Abs(z) < Rim ? ReadAt(map.Time, x, z) : map.Plane(x, z);
            return Lead + (_delay == null ? 0 : _delay[wave]) + t;
        }

        /// <summary>The resting sea level, y: drawn back before the launch, back again as the surge ends.</summary>
        internal double Rest(double t) =>
            SurgeMap.Level - (SurgeMap.Level - Drawn) * SurgeMap.Smooth(-25, 5, t) * (1 - SurgeMap.Smooth(Full + 95, Full + 155, t));

        // The height a wave's water may still have once it falls.
        private double Limit(int wave, double t)
        {
            double a = _fall[wave];
            return FirstFall - (FirstFall - Rested) * SurgeMap.Smooth(a, a + 40, t)
                   - (Rested - Gone) * SurgeMap.Smooth(a + 30, a + 85, t);
        }

        /// <summary>The surface, y.</summary>
        internal double Height(double x, double z, double t)
        {
            var place = new Place(this, x, z);
            double rest = Rest(t), y = rest;
            for (int w = 0; w < Maps.Length; w++)
                if (One(place, w, t, rest, out var wave) && wave.Y > y) y = wave.Y;
            return y;
        }

        /// <summary>Whether a front is passing: the water may change fast here.</summary>
        internal bool InFront(double x, double z, double t)
        {
            var place = new Place(this, x, z);
            double rest = Rest(t);
            for (int w = 0; w < Maps.Length; w++)
                if (One(place, w, t, rest, out var wave) && wave.S > -wave.Tau && wave.S < 2 * wave.Tau + 1) return true;
            return false;
        }

        /// <summary>The surface, the water's speed and the white.</summary>
        internal SurgePoint At(double x, double z, double t)
        {
            var place = new Place(this, x, z);
            double rest = Rest(t);
            var point = new SurgePoint { Y = rest, Calm = 1 };
            var top = default(Wave);
            int governs = -1;
            for (int w = 0; w < Maps.Length; w++)
            {
                if (!One(place, w, t, rest, out var wave)) continue;
                if (w == 0) point.Calm = 1 - 0.7 * SurgeMap.Smooth(-45, -15, wave.S);
                if (!(wave.Y > point.Y)) continue;
                point.Y = wave.Y;
                top = wave;
                governs = w;
            }
            // The calm begins before the front is near enough to be worked out.
            if (point.Calm == 1) point.Calm = 1 - 0.7 * SurgeMap.Smooth(-45, -15, t - Arrival(0, x, z));
            point.Uy = (Height(x, z, t + Step) - point.Y) / Step;

            double h = point.Y - place.G;
            if (governs < 0 || h <= 0) return point;

            double s = top.S, tau = top.Tau, land = top.Land;
            double foaming = SurgeMap.Smooth(0.05, 0.3, top.R), passed = 1 - SurgeMap.Smooth(tau, tau + 3, s);
            point.White = Mix(place.Near * foaming * passed, place.Near * foaming * (1 - SurgeMap.Smooth(6, 26, s)), land);
            point.Foam = Mix(SurgeMap.Smooth(0.45, 0.8, top.R) * passed,
                             foaming * (0.85 - 0.5 * SurgeMap.Smooth(1, 3, s)) * (1 - SurgeMap.Smooth(3, 20, s)), land);

            Way(governs, x, z, out double dx, out double dz);
            double speed;
            if (top.Falling)
            {
                double fall = Math.Max(0, (Limit(governs, t - Step / 2) - Limit(governs, t + Step / 2)) / Step);
                speed = -Math.Min(7, fall * place.Back(Maps[governs]) / h);
            }
            else
            {
                double before = Math.Max(0, rest - place.G);
                speed = top.Speed * Math.Max(0, h - before) / h * (1 - SurgeMap.Smooth(8, 25, s)) * (1 - 0.3 * land);
            }
            point.Ux = speed * dx;
            point.Uz = speed * dz;
            return point;
        }

        // The way a front runs at a place: the slope of its arrival times over 3 squares.
        private void Way(int wave, double x, double z, out double dx, out double dz)
        {
            var map = Maps[wave];
            dx = map.Dx;
            dz = map.Dz;
            if (!(Math.Abs(x) < Rim && Math.Abs(z) < Rim)) return;
            double gx = ReadAt(map.Time, x + Slope, z) - ReadAt(map.Time, x - Slope, z),
                   gz = ReadAt(map.Time, x, z + Slope) - ReadAt(map.Time, x, z - Slope);
            double length = Math.Sqrt(gx * gx + gz * gz);
            // A square the wave never reaches is no slope.
            if (!(length > 1e-6 && length < 1e3)) return;
            dx = gx / length;
            dz = gz / length;
        }

        private static double ReadAt(float[] map, double x, double z)
        {
            double fx = (x + SurgeGround.Edge) / SurgeGround.Cell, fz = (z + SurgeGround.Edge) / SurgeGround.Cell;
            int ix = Math.Max(0, Math.Min((int)fx, SurgeGround.Side - 2)), iz = Math.Max(0, Math.Min((int)fz, SurgeGround.Side - 2));
            return SurgeGround.Read(map, ix * SurgeGround.Side + iz, fx - ix, fz - iz);
        }

        private static double Mix(double water, double land, double by) => water + (land - water) * by;

        // A place in the maps, found once for all waves. By the rim and beyond it is open sea.
        private struct Place
        {
            internal readonly double X, Z, G, Near, Land;
            internal readonly int At;
            internal readonly double Ax, Az;

            internal Place(Surge surge, double x, double z)
            {
                X = x;
                Z = z;
                var ground = surge.Ground;
                if (Math.Abs(x) < Rim && Math.Abs(z) < Rim)
                {
                    double fx = (x + SurgeGround.Edge) / SurgeGround.Cell, fz = (z + SurgeGround.Edge) / SurgeGround.Cell;
                    int ix = (int)fx, iz = (int)fz;
                    At = ix * SurgeGround.Side + iz;
                    Ax = fx - ix;
                    Az = fz - iz;
                    G = SurgeGround.Read(ground.Height, At, Ax, Az);
                    Near = SurgeGround.Read(ground.Near, At, Ax, Az);
                }
                else
                {
                    At = -1;
                    Ax = Az = 0;
                    G = ground.At(x, z);
                    Near = 0;
                }
                Land = SurgeMap.Smooth(3.5, 9.5, G);
            }

            internal double Back(SurgeMap map) => At < 0 ? 0 : SurgeGround.Read(map.Back, At, Ax, Az);
        }

        // One wave at a place: its height, and where in its front the place is.
        private struct Wave
        {
            internal double Y, S, Tau, Speed, R, Land;
            internal bool Falling;
        }

        private bool One(in Place place, int w, double t, double rest, out Wave wave)
        {
            wave = default;
            var map = Maps[w];
            double clock = t - Lead - _delay[w];
            // No front arrives before the clock's 0.
            if (clock < Ahead) return false;
            bool inside = place.At >= 0;
            double s = clock - (inside ? SurgeGround.Read(map.Time, place.At, place.Ax, place.Az) : map.Plane(place.X, place.Z));
            if (s < Ahead) return false;
            double top = inside ? SurgeGround.Read(map.Top, place.At, place.Ax, place.Az) : map.OpenTop;
            double land = place.Land, c = map.Speed(place.G, top);
            double tau = Mix(220 - 175 * place.Near, 30, land) / c;

            double r = SurgeMap.Smooth(0, tau, s);
            if (land > 0)
                r = Mix(r, 0.35 * SurgeMap.Smooth(0, 0.15 * tau, s) + 0.65 * SurgeMap.Smooth(0.1 * tau, tau, s), land);
            double crest = 0;
            if (land < 1)
            {
                // The water rears up as the front's top arrives, more by the shore.
                double v = (s - tau) / (0.5 * tau + 0.3);
                if (v > -6 && v < 6) crest = (0.1 + 0.25 * place.Near) * Math.Exp(-v * v) * (1 - land);
            }
            double y = rest + (top - rest) * (r + crest);
            if (t > _fall[w])
            {
                double limit = Math.Max(Limit(w, t), rest);
                if (limit < y)
                {
                    y = limit;
                    wave.Falling = true;
                }
            }
            wave.Y = y;
            wave.S = s;
            wave.Tau = tau;
            wave.Speed = c;
            wave.R = r;
            wave.Land = land;
            return true;
        }
    }
}
