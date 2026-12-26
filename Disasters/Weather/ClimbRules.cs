using System;

namespace Disasters.Weather
{
    /// <summary>Getting out of the water at a ledge, without the game: how high it may be, which spot to land on, the speed
    /// wanted on the way there and the remembered jump press.</summary>
    internal static class ClimbRules
    {
        internal const double UpSpeed = 4.5, OnSpeed = 3, HipOverFeet = 0.55, Clear = 0.12, MostRise = 3.8, Remember = 2.5,
                              GiveUp = 1.8, StuckFor = 0.35, StuckBy = 0.08, Again = 0.4, Steady = 2, MostStep = 1.5,
                              Deep = 0.6, Rail = 0.25, Flat = 0.8;

        /// <summary>One look down ahead of the swimmer.</summary>
        internal struct Sample
        {
            internal bool Hit;
            /// <summary>The height found, and how level it is: the normal's y.</summary>
            internal double Top, Up;
            /// <summary>A person fits over it.</summary>
            internal bool Room;
        }

        /// <summary>The highest ledge reached: over the calm level or the water there now, whichever is higher, and never a
        /// longer rise than <see cref="MostRise"/>.</summary>
        internal static double Highest(double calm, double now, double reach, double hip) =>
            Math.Min(Math.Max(calm, now) + reach, hip - HipOverFeet + MostRise);

        /// <summary>The sample to land on, -1 for none: the first one wide enough to stand on, or else the first narrow one.
        /// </summary>
        /// <param name="s">Outward from the hip.</param>
        /// <param name="over">The height to get over on the way, a railing in front included.</param>
        internal static int Pick(Sample[] s, int count, double highest, double calm, out double over)
        {
            int narrow = -1, land = -1;
            for (int i = 0; i < count; i++)
            {
                if (!s[i].Hit) continue;
                if (s[i].Top > highest) break;
                if (s[i].Up < Flat || !s[i].Room || s[i].Top < calm - Deep) continue;
                if (i + 1 < count && s[i + 1].Hit && Math.Abs(s[i + 1].Top - s[i].Top) <= Rail)
                {
                    land = i;
                    break;
                }
                if (narrow < 0) narrow = i;
            }
            if (land < 0) land = narrow;
            over = 0;
            if (land < 0) return -1;
            over = s[land].Top;
            for (int i = 0; i < land; i++)
                if (s[i].Hit) over = Math.Max(over, s[i].Top);
            return land;
        }

        internal enum Phase { Up, On }

        /// <summary>One climb: up beside the edge, then onto it.</summary>
        internal struct Climbing
        {
            internal Phase Phase;
            internal double Since, Best, BestAt;

            internal static Climbing At(double now) => new Climbing { Since = now, Best = double.NegativeInfinity, BestAt = now };

            /// <summary>The speed the body should have now.</summary>
            /// <param name="to">Where to land; only its place on the map counts.</param>
            /// <param name="over">The height to get the feet over.</param>
            /// <param name="failed">Stuck, or too long about it.</param>
            internal V3 Want(V3 hip, V3 to, double over, double now, out bool done, out bool failed)
            {
                double feet = hip.Y - HipOverFeet, goal = over + Clear;
                var flat = new V3(to.X - hip.X, 0, to.Z - hip.Z);
                double away = flat.Length;
                if (Phase == Phase.Up && feet >= goal)
                {
                    Phase = Phase.On;
                    Best = double.NegativeInfinity;
                }
                double progress = Phase == Phase.Up ? feet : -away;
                if (progress >= Best + StuckBy)
                {
                    Best = progress;
                    BestAt = now;
                }
                done = Phase == Phase.On && away < 0.2;
                failed = !done && (now - BestAt > StuckFor || now - Since > GiveUp);
                if (Phase == Phase.Up) return new V3(0, Math.Min(UpSpeed, 1 + 6 * (goal - feet)), 0);
                var side = away > 1e-6 ? flat * (Math.Min(OnSpeed, 1 + 4 * away) / away) : default(V3);
                return new V3(side.X, BoatRules.Clamp(4 * (goal - feet), -1, 2), side.Z);
            }
        }

        /// <summary>What to add to every part of the body: toward the wanted speed, at most <see cref="MostStep"/>, and the step's
        /// gravity back. The same for all, so arms and legs go on moving.</summary>
        internal static V3 Change(V3 want, V3 mean, double gravity, double dt) =>
            (want - mean).Clamped(MostStep) + new V3(0, gravity * dt, 0);

        /// <summary>The jump button, remembered for <see cref="Remember"/> seconds.</summary>
        internal struct Press
        {
            private bool _any;
            private double _last;

            internal void Step(bool held, double now)
            {
                if (!held) return;
                _any = true;
                _last = now;
            }

            internal bool On(double now) => _any && now - _last < Remember;

            internal void Clear() => _any = false;
        }
    }
}
