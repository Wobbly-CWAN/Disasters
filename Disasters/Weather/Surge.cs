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
        /// <summary>The points of the city's shore that the clock goes by, the south one and the one of the east bank: the
        /// one the front reaches first counts. From the east it is over the bank's streets 15 s before it is at the south one.
        /// </summary>
        private static readonly double[] ShoreX = { 0, 500 }, ShoreZ = { -400, -160 };
        /// <summary>The city's street-level ground.</summary>
        internal const double CityWest = -250, CityEast = 500, CitySouth = -430, CityNorth = 100, CityLow = 38, CityHigh = 42;

        private const double Ahead = -20, Step = 0.02, Slope = 7.5, Rim = SurgeGround.Edge - 50;
        internal const double Tail = 100;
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

        /// <summary>The sides it can come from, east, south and west: the middle of each, and how far off it at most, degrees.
        /// Not from the north.</summary>
        internal static readonly double[] Sides = { 90, 180, 270 };
        internal const double Spread = 20;

        /// <summary>A side for a seed: each of <see cref="Sides"/> as often as the others, evenly within its spread.</summary>
        internal static double Side(uint seed)
        {
            uint s = seed + 0x9e3779b9u;
            s ^= s >> 16; s *= 0x85ebca6bu;
            s ^= s >> 13; s *= 0xc2b2ae35u;
            s ^= s >> 16;
            double at = Sides.Length * (s / 4294967296.0);
            int n = (int)at;
            return Sides[n] + Spread * (2 * (at - n) - 1);
        }

        // The front runs fast, what it pushes doesn't: the shares of the front's speed the water moves at.
        private readonly double _sweepSea, _sweepLand;

        internal Surge(SurgeGround ground, double from, double top, double open = SurgeMap.StandardSea,
                       double land = SurgeMap.StandardLand, double least = SurgeMap.StandardLeast)
        {
            _sweepSea = Math.Min(1, 26 / open);
            _sweepLand = Math.Min(1, 20 / land);
            Ground = ground;
            From = from;
            Top = top;
            Map = new SurgeMap(ground, from, top, open, land, least);
            Shore = FirstShore(ground);

            var covers = new float[SurgeGround.Count];
            int count = 0;
            for (int k = 0; k < SurgeGround.Count; k++)
            {
                double g = ground.Height[k];
                if (g > SurgeMap.Level && g < top - NearTop && Map.Time[k] < 1e8f) covers[count++] = Map.Time[k];
            }
            Array.Sort(covers, 0, count);
            // 2 s more, so that the last far places have the front well behind them at the hand-over.
            Covered = (count > 0 ? Lead + covers[(int)(Share * (count - 1))] : Lead) + 2;
        }

        // The march's own rule for what the water gets to: a time alone may be a dry square's next to a wet one.
        private bool Gets(SurgeGround ground, int k) => Map.Time[k] < 1e8f && !(Top < ground.Height[k] + NearTop);

        private double FirstShore(SurgeGround ground)
        {
            double city = double.MaxValue;
            for (int n = 0; n < ShoreX.Length; n++)
            {
                int k = (int)((ShoreX[n] + SurgeGround.Edge) / SurgeGround.Cell) * SurgeGround.Side
                        + (int)((ShoreZ[n] + SurgeGround.Edge) / SurgeGround.Cell);
                if (Gets(ground, k)) city = Math.Min(city, Arrival(ShoreX[n], ShoreZ[n]));
            }
            if (city < double.MaxValue) return city;
            float first = SurgeMap.Never;
            for (int k = 0; k < SurgeGround.Count; k++)
                if (ground.Height[k] >= SurgeMap.Level && Map.Time[k] < first && Gets(ground, k)) first = Map.Time[k];
            // A top over no shore at all.
            return first < 1e8f ? Lead + first : Lead;
        }

        /// <summary>When the front reaches a place, seconds since the launch; about 1e9 if never.</summary>
        internal double Arrival(double x, double z) =>
            Lead + (Math.Abs(x) < Rim && Math.Abs(z) < Rim ? ReadAt(Map.Time, x, z) : Map.Plane(x, z));

        /// <summary>The way along the front.</summary>
        internal double Ax => -Map.Dz;
        internal double Az => Map.Dx;
        /// <summary>How far along the front a place is, m.</summary>
        internal double Along(double x, double z) => x * Ax + z * Az;

        /// <summary>The surface, y; never under <paramref name="rest"/>.</summary>
        internal double Height(double x, double z, double t, double rest)
        {
            var place = new Place(this, x, z);
            return One(place, t, rest, out var wave) && wave.Y > rest ? wave.Y : rest;
        }

        /// <summary>What is left of the storm's waves at a place: they go calm in front of the surge, are gone on its face and
        /// come back to 0.3 behind it.</summary>
        internal double Calm(double x, double z, double t, double rest)
        {
            var place = new Place(this, x, z);
            return One(place, t, rest, out var wave) ? Behind(wave.Q) : Before(t - Arrival(x, z));
        }

        // The calm begins before the front is near enough to be worked out.
        private static double Before(double s) => (1 - 0.7 * SurgeMap.Smooth(-45, -15, s)) * (1 - SurgeMap.Smooth(-3, 0, s));

        private static double Behind(double q) => 0.3 * SurgeMap.Smooth(58, 150, q);

        /// <summary>Whether the front is passing: the water may change fast here.</summary>
        internal bool InFront(double x, double z, double t)
        {
            var place = new Place(this, x, z);
            return One(place, t, 0, out var wave) && wave.Q > 0 && wave.Q < Tail;
        }

        /// <summary><see cref="InFront"/>, and there the way the front runs and how fast, m/s, where in the wave's outline the
        /// place is and how near it is to land, 0 to 1.</summary>
        internal bool Front(double x, double z, double t, out double dx, out double dz, out double pace, out double q, out double near)
        {
            var place = new Place(this, x, z);
            dx = dz = pace = q = near = 0;
            if (!(One(place, t, 0, out var wave) && wave.Q > 0 && wave.Q < Tail)) return false;
            Way(x, z, out dx, out dz);
            pace = wave.Speed;
            q = wave.Q;
            near = Math.Max(place.Near, wave.Land);
            return true;
        }

        /// <summary>Everything a mesh's fill asks of one place, worked out once: the surface (never under
        /// <paramref name="rest"/>), where in the wave's outline the place is (under 0 before the front), the metres a unit of
        /// it is wide, the wave's size beside the wall at the beach, and what is left of the storm's waves.</summary>
        internal void Read(double x, double z, double t, double rest, out double y, out double q, out double wide, out double sc,
                           out double calm)
        {
            var place = new Place(this, x, z);
            if (One(place, t, rest, out var wave))
            {
                y = wave.Y > rest ? wave.Y : rest;
                q = wave.Q;
                wide = wave.Wide;
                sc = wave.Sc;
                calm = Behind(q);
                return;
            }
            y = rest;
            q = -1;
            wide = sc = 1;
            calm = Before(t - Arrival(x, z));
        }

        /// <summary>The wave's size at a place, whenever it gets there: the level it stands on, its height over that, the metres
        /// a unit of its outline is wide, its size beside the wall at the beach, and 0 at sea to 1 on land.</summary>
        internal void Sized(double x, double z, double rest, out double ground, out double high, out double wide, out double sc,
                            out double land)
        {
            var place = new Place(this, x, z);
            Size(place, rest, out var wave);
            ground = wave.Base;
            high = wave.Crest - wave.Base;
            wide = wave.Wide;
            sc = wave.Sc;
            land = wave.Land;
        }

        /// <summary>The surface, its slope, the water's speed and the white.</summary>
        internal SurgePoint At(double x, double z, double t, double rest)
        {
            var place = new Place(this, x, z);
            var point = new SurgePoint { Y = rest, Calm = Calm(x, z, t, rest) };
            bool there = One(place, t, rest, out var wave) && wave.Y > rest;
            if (there) point.Y = wave.Y;
            point.Uy = (Height(x, z, t + Step, rest) - point.Y) / Step;
            Gradient(x, z, t, rest, out point.Gx, out point.Gz);

            double h = point.Y - place.G;
            if (!there) Draws(x, z, t, rest, place, ref point);
            if (!there || h <= 0) return point;

            double s = wave.S, land = place.Land;
            point.White = Mix(place.Near, 1, land) * (1 - SurgeMap.Smooth(58, 100, wave.Q));

            Way(x, z, out double dx, out double dz);
            double before = Math.Max(0, rest - place.G);
            double speed = wave.Speed * Mix(_sweepSea, _sweepLand, land) * Math.Max(0, h - before) / h * Fades(s) * (1 - 0.3 * land);
            point.Ux = speed * dx;
            point.Uz = speed * dz;
            return point;
        }

        /// <summary>The share of its speed the water keeps <paramref name="s"/> seconds after the front has passed.</summary>
        internal static double Fades(double s) => 1 - 0.45 * SurgeMap.Smooth(8, 25, s) - 0.55 * SurgeMap.Smooth(30, 50, s);

        // Before the front the sea draws out toward it: a little at first, hard in the last 20 s. Only where water stands.
        private void Draws(double x, double z, double t, double rest, in Place place, ref SurgePoint point)
        {
            double s = t - Arrival(x, z), depth = rest - place.G;
            if (!(s > -75 && s < 0 && depth > 0.5)) return;
            double pull = (0.3 + 0.7 * place.Near) * (2.5 * SurgeMap.Smooth(-75, -45, s) + 2.5 * SurgeMap.Smooth(-20, -2, s))
                          * SurgeMap.Smooth(0.5, 2, depth);
            if (pull < 0.05) return;
            Way(x, z, out double dx, out double dz);
            point.Ux = -dx * pull;
            point.Uz = -dz * pull;
        }

        /// <summary>The surface's slope along x and z, from heights 1 m apart.</summary>
        internal void Gradient(double x, double z, double t, double rest, out double gx, out double gz)
        {
            gx = (Height(x + Apart, z, t, rest) - Height(x - Apart, z, t, rest)) / (2 * Apart);
            gz = (Height(x, z + Apart, t, rest) - Height(x, z - Apart, t, rest)) / (2 * Apart);
        }

        /// <summary>The way a front runs at a place: the slope of its arrival times over 3 squares.</summary>
        internal void Way(double x, double z, out double dx, out double dz)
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
            internal readonly double X, Z, G, Near, Land, Stand;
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
                    Stand = SurgeGround.Read(ground.Stand, At, Ax, Az);
                }
                else
                {
                    At = -1;
                    Ax = Az = 0;
                    G = ground.At(x, z);
                    Near = 0;
                    Stand = SurgeGround.Outside;
                }
                Land = SurgeMap.Smooth(3.5, 9.5, G);
            }
        }

        // The front at a place: its height, and where in it the place is.
        private struct Wave
        {
            internal double Y, S, Speed, Land, Q, Wide, Sc, Base, Crest;
        }

        // The body's outline: the share of the height by the outline's units behind the toe, a cubic through these, level at both
        // ends and elsewhere sloped as its neighbours lie.
        private static readonly double[] BodyAt = { 0, 10, 20, 28, 35, 41, 46, 52, 58 }, BodyShare = { 0, 0.04, 0.12, 0.24, 0.42, 0.62, 0.80, 0.94, 1 };
        private static readonly double[] BodySlope = Slopes();

        private static double[] Slopes()
        {
            var slope = new double[BodyAt.Length];
            for (int i = 1; i < slope.Length - 1; i++) slope[i] = (BodyShare[i + 1] - BodyShare[i - 1]) / (BodyAt[i + 1] - BodyAt[i - 1]);
            return slope;
        }

        internal static double Body(double q)
        {
            if (q <= 0) return 0;
            if (q >= 58) return 1;
            int i = 0;
            while (q > BodyAt[i + 1]) i++;
            double h = BodyAt[i + 1] - BodyAt[i], t = (q - BodyAt[i]) / h, t2 = t * t, t3 = t2 * t;
            return (2 * t3 - 3 * t2 + 1) * BodyShare[i] + (t3 - 2 * t2 + t) * h * BodySlope[i]
                   + (3 * t2 - 2 * t3) * BodyShare[i + 1] + (t3 - t2) * h * BodySlope[i + 1];
        }

        // The wave's size at a place: its base, its height's share over the top's and the width of a unit of its outline.
        private void Size(in Place place, double rest, out Wave wave)
        {
            wave = default;
            double land = SurgeMap.Smooth(3.5, 9.5, place.Stand), stand = Math.Min(Top, place.Stand), u = Along(place.X, place.Z);
            double n = 0.65 * Math.Sin(2 * Math.PI * u / 340 + 1) + 0.35 * Math.Sin(2 * Math.PI * u / 210 + 4);
            wave.Base = Math.Min(Top, Math.Max(rest, place.G));
            double c = (0.10 + 0.25 * place.Near) * (1 - 0.6 * land) * (1 + 0.5 * n);
            // The crest goes by the evened ground, so it has no steps where the ground has.
            // The extra height goes in the level's last 3 m, so no crest is left standing when the surge ends.
            wave.Crest = Top + c * (Top - stand) * Math.Min(1, (Top - wave.Base) / 4) * SurgeMap.Smooth(0, 3, Top - rest);
            wave.Sc = Math.Max(0.08, (wave.Crest - stand) / 42);
            wave.Wide = wave.Sc * Mix(1.8 - 0.8 * place.Near, 1.4, land);
            wave.Land = land;
        }

        private bool One(in Place place, double t, double rest, out Wave wave)
        {
            wave = default;
            double clock = t - Lead;
            // No front arrives before the clock's 0.
            if (clock < Ahead) return false;
            bool inside = place.At >= 0;
            double s = clock - (inside ? SurgeGround.Read(Map.Time, place.At, place.Ax, place.Az) : Map.Plane(place.X, place.Z));
            if (s <= 0) return false;
            double pace = inside ? SurgeGround.Read(Map.Pace, place.At, place.Ax, place.Az) : Map.Open;
            Size(place, rest, out wave);
            double q = s * pace / wave.Wide;
            wave.Y = q < 58 ? wave.Base + (wave.Crest - wave.Base) * Body(q) : Top + (wave.Crest - Top) * (1 - SurgeMap.Smooth(58, Tail, q));
            wave.S = s;
            wave.Q = q;
            wave.Speed = pace;
            return true;
        }
    }
}
