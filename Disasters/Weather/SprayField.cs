using System;

namespace Disasters.Weather
{
    /// <summary>One puff of spray; its height is the world's.</summary>
    internal struct Puff
    {
        internal V3 Place, Velocity;
        internal double Age, Life, Size, Strength;
        /// <summary>How many times its size it has grown by at its end.</summary>
        internal double Grow;
        /// <summary>The camera (0 or 1) it was thrown for, or <see cref="SprayField.Boats"/> or
        /// <see cref="SprayField.Fronts"/>.</summary>
        internal int Owner;
        internal bool Alive => Age < Life;
    }

    /// <summary>What one hull point remembers between two looks.</summary>
    internal struct HullPoint
    {
        internal bool Seen, Under;
        internal double Next;
    }

    /// <summary>The toe and crest of a drawn strip's columns in the world, copied on the main thread: the worker refills the
    /// strip.</summary>
    internal sealed class FrontEdge
    {
        internal int Count;
        internal readonly V3[] Toe = new V3[FrontLine.Columns], Crest = new V3[FrontLine.Columns];
        internal readonly double[] Sc = new double[FrontLine.Columns], Step = new double[FrontLine.Columns],
            Nx = new double[FrontLine.Columns], Nz = new double[FrontLine.Columns],
            // How likely a column throws a puff.
            Wild = new double[FrontLine.Columns];
        internal readonly double[] Hit = new double[FrontLine.Columns];

        internal void Take(WaveStrip strip)
        {
            Count = strip.Count;
            var line = strip.Line;
            float[] p = strip.Positions;
            V3 At(int k) => new V3(strip.CentreX + p[k * 3], p[k * 3 + 1], strip.CentreZ + p[k * 3 + 2]);
            for (int c = 0; c < Count; c++)
            {
                int toe = c * WaveFront.Stride + WaveFront.Apron;
                Toe[c] = At(toe);
                Crest[c] = At(toe + WaveFront.Crest);
                Sc[c] = strip.Sc[c];
                Step[c] = line.Step[c];
                Nx[c] = line.Nx[c];
                Nz[c] = line.Nz[c];
                Hit[c] = strip.Hit[c];
                Wild[c] = line.Step[c] * (0.3 + 0.7 * strip.Lip[c] + 3 * strip.Hit[c]);
            }
        }
    }

    /// <summary>The rules of the spray, without Unity: torn off the crests downwind, thrown where a boat hits a wave, and off
    /// a surge's front.</summary>
    internal sealed class SprayField
    {
        internal const int PerCamera = 260, Cameras = 2, Most = PerCamera * Cameras, Boats = Cameras, Fronts = Cameras + 1;
        /// <summary>A surge's front has at most so many puffs, thrown within so far of a camera.</summary>
        internal const int FrontMost = 170;
        private const double FrontNear = 300, FrontGrow = 1.6;
        /// <summary>Random spots a camera looks at, a second.</summary>
        private const double Tries = 2400;
        private const double Near = 8, Far = 118, Spread = 0.8, Fall = 6, Above = 0.4, Crest = 0.95, Broken = 0.3, LongestStep = 0.1;
        /// <summary>No spray at all up to this sea height, all of it from the second.</summary>
        private const double Calm = 2.5, Full = 8;
        private const double HitSpeed = 2.5, HitPause = 0.6, CrestGrow = 1.6, HullGrow = 1.2, LeastAcross = 0.5;
        private const int HitMost = 16;

        internal readonly Puff[] Puffs = new Puff[Most];
        private readonly int[] _count = new int[Fronts + 1];
        private readonly double[] _tries = new double[Cameras];
        private readonly Random _luck;
        // The near columns of one call of Front: camera * FrontLine.Columns + column, and the running sum of their Wild.
        private readonly int[] _near = new int[Cameras * FrontLine.Columns];
        private readonly double[] _wild = new double[Cameras * FrontLine.Columns];
        private const int StillMost = 8;

        internal SprayField(int seed) => _luck = new Random(seed);

        internal int Count(int owner) => _count[owner];
        internal int Total => _count[0] + _count[1] + _count[2] + _count[3];

        /// <summary>0 to 1: how much spray a sea of this height has at this setting.</summary>
        internal static double Share(double height, double setting) => Math.Min(1, Math.Max(0, setting) * SeaShape.Smooth(Calm, Full, height));

        internal void Clear()
        {
            Array.Clear(Puffs, 0, Puffs.Length);
            Array.Clear(_count, 0, _count.Length);
            Array.Clear(_tries, 0, _tries.Length);
        }

        /// <summary>Every puff one step on; the dead ones free their places.</summary>
        internal void Move(double seconds)
        {
            Array.Clear(_count, 0, _count.Length);
            for (int i = 0; i < Puffs.Length; i++)
            {
                if (!Puffs[i].Alive) continue;
                Puffs[i].Age += seconds;
                Puffs[i].Place.X += Puffs[i].Velocity.X * seconds;
                Puffs[i].Place.Y += Puffs[i].Velocity.Y * seconds;
                Puffs[i].Place.Z += Puffs[i].Velocity.Z * seconds;
                Puffs[i].Velocity.Y -= Fall * seconds;
                if (Puffs[i].Alive) _count[Puffs[i].Owner]++;
            }
        }

        /// <summary>Spray off the crests in front of one camera.</summary>
        /// <param name="height">The water over the sea's level at a place.</param>
        /// <param name="level">The sea's level at a place, a surge's lift and all.</param>
        /// <param name="yaw">The view's direction, radians from +z toward +x.</param>
        internal void Crests(int camera, double sea, Func<double, double, double> height, Func<double, double, double> level, double x, double z, double yaw, double seconds, double setting)
        {
            double want = PerCamera * Share(sea, setting);
            _tries[camera] += Tries * Math.Min(LongestStep, Math.Max(0, seconds));
            int tries = (int)_tries[camera];
            _tries[camera] -= tries;
            for (int i = 0; i < tries && _count[camera] < want; i++)
            {
                double angle = yaw + (_luck.NextDouble() * 2 - 1) * Spread, away = Near + (Far - Near) * Math.Sqrt(_luck.NextDouble()),
                       px = x + Math.Sin(angle) * away, pz = z + Math.Cos(angle) * away, h = height(px, pz);
                if (h / (sea / 2) < Crest)
                {
                    // Too low to be white however steep: no need for the slope.
                    if (SeaShape.White(h, -1, sea) < Broken) continue;
                    if (SeaShape.White(h, height(px, pz + 0.5) - height(px, pz - 0.5), sea) < Broken) continue;
                }
                // Downwind, which is toward +z.
                var velocity = new V3((_luck.NextDouble() - 0.5) * 3, 2 + 2.5 * _luck.NextDouble(), (9 + sea) * (0.8 + 0.4 * _luck.NextDouble()));
                if (!Add(camera, new V3(px, level(px, pz) + h + Above, pz), velocity, 0.8 + 0.9 * _luck.NextDouble(), 1.4 + 2.6 * _luck.NextDouble(),
                         0.12 + 0.16 * _luck.NextDouble(), CrestGrow)) return;
            }
        }

        /// <summary>Spray off a surge's front: from columns near a camera, the longer the more often, two thirds on the crest
        /// and one third ahead of the toe, flying with the front.</summary>
        /// <param name="edges">By camera, the strip it draws; null where it has none.</param>
        /// <param name="pace">How fast the front runs at a place, m/s; 0 where it isn't passing.</param>
        /// <param name="ground">The ground's height at a place: no puff starts under it.</param>
        internal void Front(FrontEdge[] edges, V3[] eyes, int cameras, Func<double, double, double> pace, Func<double, double, double> ground)
        {
            int want = FrontMost - _count[Fronts];
            if (want <= 0) return;
            double total = 0;
            int near = 0;
            for (int i = 0; i < cameras; i++)
                for (int c = 0; edges[i] != null && c < edges[i].Count; c++)
                    if (Close(edges[i].Toe[c], eyes[i]))
                    {
                        total += edges[i].Wild[c];
                        _near[near] = i * FrontLine.Columns + c;
                        _wild[near++] = total;
                    }
            if (!(total > 0)) return;
            int still = 0;
            for (int n = 0; n < want; n++)
            {
                int found = Array.BinarySearch(_wild, 0, near, _luck.NextDouble() * total);
                if (found < 0) found = ~found;
                int which = _near[Math.Min(found, near - 1)], column = which % FrontLine.Columns;
                FrontEdge edge = edges[which / FrontLine.Columns];
                V3 crest = edge.Crest[column], toe = edge.Toe[column];
                double speed = pace(crest.X, crest.Z), sc = edge.Sc[column], nx = edge.Nx[column], nz = edge.Nz[column];
                if (!(speed > 0))
                {
                    // Hardly any of it is passing: not worth drawing on.
                    if (++still >= StillMost) return;
                    continue;
                }
                double hit = edge.Hit[column], big = Math.Max(0.4, sc);
                bool top = _luck.NextDouble() < 0.75 - 0.4 * hit;
                // The foot's come out of its foam, not out of the ground ahead of it.
                double inside = (top ? -4 + 10 * _luck.NextDouble() : 2 + 5 * _luck.NextDouble()) * sc;
                var place = top ? new V3(crest.X + inside * nx, crest.Y, crest.Z + inside * nz)
                                : new V3(toe.X + inside * nx, toe.Y + 2 * sc, toe.Z + inside * nz);
                place.Y = Math.Max(place.Y, ground(place.X, place.Z));
                double up = (top ? 4 + 6 * _luck.NextDouble() : 3 + (4 + 10 * hit) * _luck.NextDouble()) * big,
                       with = top ? 0.55 + 0.3 * _luck.NextDouble() : 0.8 + 0.15 * _luck.NextDouble();
                // The column's way back from the front, turned round.
                var velocity = new V3(-with * speed * nx, up, -with * speed * nz);
                if (!Add(Fronts, place, velocity, (top ? 0.8 : 0.5) + (top ? 1.1 : 0.6) * _luck.NextDouble(), Math.Max(0.8, (2 + 5 * _luck.NextDouble()) * sc), 0.3 + 0.2 * _luck.NextDouble(),
                         FrontGrow)) return;
            }
        }

        private static bool Close(V3 at, V3 eye) => (at.X - eye.X) * (at.X - eye.X) + (at.Z - eye.Z) * (at.Z - eye.Z) < FrontNear * FrontNear;

        /// <summary>A look at one hull point: how many puffs it throws now.</summary>
        /// <param name="closing">How fast the water and the point come together, m/s.</param>
        internal static int Hit(ref HullPoint point, bool under, double closing, double now, double sea, double setting)
        {
            bool entered = point.Seen && under && !point.Under;
            point.Seen = true;
            point.Under = under;
            if (!entered || closing <= HitSpeed || now < point.Next || Share(sea, setting) <= 0) return 0;
            point.Next = now + HitPause;
            return (int)Math.Min(HitMost, (6 + 2 * (closing - HitSpeed)) * Math.Min(1, setting));
        }

        /// <summary>A boat's hit: sideways (the direction given, along the water) and up, at about half the closing speed. Small
        /// and short-lived puffs, so the boat shows through.</summary>
        /// <param name="beam">The boat's width: a wider one throws bigger puffs.</param>
        internal void Burst(V3 at, double outX, double outZ, int count, double closing, double beam)
        {
            double length = Math.Sqrt(outX * outX + outZ * outZ), half = closing / 2, wide = Math.Max(0.8, Math.Min(1.6, beam / 5));
            if (length > 1e-6)
            {
                outX /= length;
                outZ /= length;
            }
            for (int i = 0; i < count; i++)
            {
                var velocity = new V3(outX * half * (0.7 + 0.9 * _luck.NextDouble()) + _luck.NextDouble() - 0.5, half * (0.5 + 0.6 * _luck.NextDouble()),
                                      outZ * half * (0.7 + 0.9 * _luck.NextDouble()) + _luck.NextDouble() - 0.5);
                if (!Add(Boats, at, velocity, 0.5 + 0.5 * _luck.NextDouble(), (0.5 + 0.9 * _luck.NextDouble()) * wide,
                         0.18 + 0.14 * _luck.NextDouble(), HullGrow)) return;
            }
        }

        private bool Add(int owner, V3 place, V3 velocity, double life, double size, double strength, double grow)
        {
            for (int i = 0; i < Puffs.Length; i++)
            {
                if (Puffs[i].Alive) continue;
                Puffs[i] = new Puff
                {
                    Place = place, Velocity = velocity, Life = life, Size = size, Strength = strength, Grow = grow, Owner = owner,
                };
                _count[owner]++;
                return true;
            }
            return false;
        }

        /// <summary>A puff's speed without its part along the line of sight, so that the strip drawn along it faces the camera:
        /// seen from its end it is nearly nothing. Never under 0.5 m/s.</summary>
        /// <param name="sight">From the eye to the puff.</param>
        internal static V3 Across(V3 velocity, V3 sight)
        {
            double far = sight.Length;
            var toward = far > 1e-9 ? sight * (1 / far) : new V3(0, 0, 1);
            var across = velocity - toward * BoatRules.Dot(velocity, toward);
            double speed = across.Length;
            if (speed >= LeastAcross) return across;
            if (speed > 1e-9) return across * (LeastAcross / speed);
            var square = BoatRules.Cross(toward, new V3(0, 1, 0));
            if (square.Length < 0.001) square = BoatRules.Cross(toward, new V3(1, 0, 0));
            return square * (LeastAcross / square.Length);
        }

        /// <summary>Which of the eyes is nearest to a place, and how far it is.</summary>
        internal static int Nearest(V3[] eyes, int count, V3 at, out double away)
        {
            int nearest = 0;
            away = double.MaxValue;
            for (int i = 0; i < count; i++)
            {
                double d = (at - eyes[i]).Length;
                if (d >= away) continue;
                away = d;
                nearest = i;
            }
            return nearest;
        }

        /// <summary>How wide a puff is now and how much it shows from this far; fog not counted.</summary>
        internal static void Look(in Puff puff, double away, out double size, out double alpha)
        {
            double u = puff.Life > 0 ? Math.Min(1, puff.Age / puff.Life) : 1;
            size = puff.Size * (1 + puff.Grow * u);
            alpha = Math.Min(1, 2 * puff.Strength * SeaShape.Smooth(0, 0.15, u) * (1 - u) * SeaShape.Smooth(4, 18, away));
        }
    }
}
