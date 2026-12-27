using System;

namespace Disasters.Weather
{
    /// <summary>The surge at one place and moment.</summary>
    internal struct SurgePoint
    {
        /// <summary>The surface, y, without the storm's waves.</summary>
        internal double Y;
        /// <summary>The surface's slope along x and z.</summary>
        internal double Gx, Gz;
        /// <summary>The water's speed, m/s.</summary>
        internal double Ux, Uy, Uz;
        /// <summary>White water as forces and knockouts see it, 0 to 1.</summary>
        internal double White;
        /// <summary>White water as drawn, 0 to 1.</summary>
        internal double Foam;
        /// <summary>What is left of the storm's waves here: they go calm in front of the surge.</summary>
        internal double Calm;
    }

    /// <summary>One front over one ground, the water behind it level at one height, as a formula of the place, the seconds
    /// since the launch and the sea's resting level, which the caller has. Never changed once made, so any thread can read
    /// it.
    /// <para>Everything that reads the water reads this, so nothing is pushed by something nobody sees.</para></summary>
    internal sealed class Surge
    {
        /// <summary>Seconds from the launch until the straight front reaches the map's first corner.</summary>
        internal const double Lead = 19;
        /// <summary>The point of the city's shore that the clock goes by.</summary>
        internal const double ShoreX = 0, ShoreZ = -400;
        /// <summary>The city's street-level ground.</summary>
        internal const double CityWest = -250, CityEast = 500, CitySouth = -430, CityNorth = 100, CityLow = 38, CityHigh = 42;

        private const double Ahead = -20, Step = 0.02, Slope = 7.5, Rim = SurgeGround.Edge - 50;
        private const double Share = 0.99, NearTop = 0.5, Apart = 0.5;

        internal readonly SurgeGround Ground;
        /// <summary>The side it comes from, degrees: 0 from the north, 90 from the east.</summary>
        internal readonly double From;
        /// <summary>The water's height behind the front, y.</summary>
        internal readonly double Top;
        internal readonly SurgeMap Map;
        /// <summary>When the front reaches the city's shore, seconds since the launch; where its water never gets there, when
        /// it first reaches any shore.</summary>
        internal readonly double Shore;
        /// <summary>When the front has reached 99 % of the land it gets to under its top.</summary>
        internal readonly double Covered;

        /// <summary>A side for a seed, evenly between 150 and 240 degrees.</summary>
        internal static double Side(uint seed)
        {
            uint s = seed + 0x9e3779b9u;
            s ^= s >> 16; s *= 0x85ebca6bu;
            s ^= s >> 13; s *= 0xc2b2ae35u;
            s ^= s >> 16;
            return 150 + 90 * (s / 4294967296.0);
        }

        internal Surge(SurgeGround ground, double from, double top)
        {
            Ground = ground;
            From = from;
            Top = top;
            Map = new SurgeMap(ground, from, top);
            Shore = FirstShore(ground);

            var land = new float[SurgeGround.Count];
            int count = 0;
            for (int k = 0; k < SurgeGround.Count; k++)
            {
                double g = ground.Height[k];
                if (g > SurgeMap.Level && g < top - NearTop && Map.Time[k] < 1e8f) land[count++] = Map.Time[k];
            }
            Array.Sort(land, 0, count);
            Covered = count > 0 ? Lead + land[(int)(Share * (count - 1))] : Lead;
        }

        // The march's own rule for what the water gets to: a time alone may be a dry square's next to a wet one.
        private bool Gets(SurgeGround ground, int k) => Map.Time[k] < 1e8f && !(Top < ground.Height[k] + NearTop);

        private double FirstShore(SurgeGround ground)
        {
            int city = (int)((ShoreX + SurgeGround.Edge) / SurgeGround.Cell) * SurgeGround.Side
                       + (int)((ShoreZ + SurgeGround.Edge) / SurgeGround.Cell);
            if (Gets(ground, city)) return Arrival(ShoreX, ShoreZ);
            float first = SurgeMap.Never;
            for (int k = 0; k < SurgeGround.Count; k++)
                if (ground.Height[k] >= SurgeMap.Level && Map.Time[k] < first && Gets(ground, k)) first = Map.Time[k];
            // A top over no shore at all.
            return first < 1e8f ? Lead + first : Lead;
        }

        /// <summary>When the front reaches a place, seconds since the launch; about 1e9 if never.</summary>
        internal double Arrival(double x, double z) =>
            Lead + (Math.Abs(x) < Rim && Math.Abs(z) < Rim ? ReadAt(Map.Time, x, z) : Map.Plane(x, z));

        /// <summary>The surface, y; never under <paramref name="rest"/>.</summary>
        internal double Height(double x, double z, double t, double rest)
        {
            var place = new Place(this, x, z);
            return One(place, t, rest, out var wave) && wave.Y > rest ? wave.Y : rest;
        }

        /// <summary>What is left of the storm's waves at a place: they go calm in front of the surge and stay so behind it.
        /// </summary>
        internal double Calm(double x, double z, double t)
        {
            var place = new Place(this, x, z);
            // The calm begins before the front is near enough to be worked out.
            double s = One(place, t, 0, out var wave) ? wave.S : t - Arrival(x, z);
            return 1 - 0.7 * SurgeMap.Smooth(-45, -15, s);
        }

        /// <summary>Whether the front is passing: the water may change fast here.</summary>
        internal bool InFront(double x, double z, double t)
        {
            var place = new Place(this, x, z);
            return One(place, t, 0, out var wave) && wave.S > -wave.Tau && wave.S < 2 * wave.Tau + 1;
        }

        /// <summary>The surface, its slope, the water's speed and the white.</summary>
        internal SurgePoint At(double x, double z, double t, double rest)
        {
            var place = new Place(this, x, z);
            var point = new SurgePoint { Y = rest, Calm = Calm(x, z, t) };
            bool there = One(place, t, rest, out var wave) && wave.Y > rest;
            if (there) point.Y = wave.Y;
            point.Uy = (Height(x, z, t + Step, rest) - point.Y) / Step;
            Gradient(x, z, t, rest, out point.Gx, out point.Gz);

            double h = point.Y - place.G;
            if (!there || h <= 0) return point;

            double s = wave.S, tau = wave.Tau, land = wave.Land;
            double foaming = SurgeMap.Smooth(0.05, 0.3, wave.R), passed = 1 - SurgeMap.Smooth(tau, tau + 3, s);
            point.White = Mix(place.Near * foaming * passed, place.Near * foaming * (1 - SurgeMap.Smooth(6, 26, s)), land);
            point.Foam = Mix(SurgeMap.Smooth(0.45, 0.8, wave.R) * passed,
                             foaming * (0.85 - 0.5 * SurgeMap.Smooth(1, 3, s)) * (1 - SurgeMap.Smooth(3, 20, s)), land);

            Way(x, z, out double dx, out double dz);
            double before = Math.Max(0, rest - place.G);
            double speed = wave.Speed * Math.Max(0, h - before) / h * (1 - SurgeMap.Smooth(8, 25, s)) * (1 - 0.3 * land);
            point.Ux = speed * dx;
            point.Uz = speed * dz;
            return point;
        }

        /// <summary>The surface's slope along x and z, from heights 1 m apart.</summary>
        internal void Gradient(double x, double z, double t, double rest, out double gx, out double gz)
        {
            gx = (Height(x + Apart, z, t, rest) - Height(x - Apart, z, t, rest)) / (2 * Apart);
            gz = (Height(x, z + Apart, t, rest) - Height(x, z - Apart, t, rest)) / (2 * Apart);
        }

        // The way a front runs at a place: the slope of its arrival times over 3 squares.
        private void Way(double x, double z, out double dx, out double dz)
        {
            var map = Map;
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

        // A place in the map. By the rim and beyond it is open sea.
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
        }

        // The front at a place: its height, and where in it the place is.
        private struct Wave
        {
            internal double Y, S, Tau, Speed, R, Land;
        }

        private bool One(in Place place, double t, double rest, out Wave wave)
        {
            wave = default;
            double clock = t - Lead;
            // No front arrives before the clock's 0.
            if (clock < Ahead) return false;
            bool inside = place.At >= 0;
            double s = clock - (inside ? SurgeGround.Read(Map.Time, place.At, place.Ax, place.Az) : Map.Plane(place.X, place.Z));
            if (s < Ahead) return false;
            double land = place.Land, c = Map.Speed(place.G, Top);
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
            wave.Y = rest + (Top - rest) * (r + crest);
            wave.S = s;
            wave.Tau = tau;
            wave.Speed = c;
            wave.R = r;
            wave.Land = land;
            return true;
        }
    }
}
