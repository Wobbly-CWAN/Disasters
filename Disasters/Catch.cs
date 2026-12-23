using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>What all the tornados hold between them: one set, so the limit counts them together (B38).</summary>
    internal sealed class HeldSet<T> : Dictionary<int, T>
    {
        internal const int Most = 75;

        internal bool Full => Count >= Most;

        internal bool TryHold(int id, T held)
        {
            if (Full || ContainsKey(id)) return false;
            Add(id, held);
            return true;
        }
    }

    /// <summary>A plain vector, so the forces run in the tests without the game.</summary>
    internal struct V3
    {
        internal double X, Y, Z;

        internal V3(double x, double y, double z) { X = x; Y = y; Z = z; }

        internal double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        internal V3 Flat => new V3(X, 0, Z);
        internal V3 Clamped(double most)
        {
            double length = Length;
            return length > most ? this * (most / length) : this;
        }

        public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V3 operator *(V3 a, double s) => new V3(a.X * s, a.Y * s, a.Z * s);
    }

    internal enum CatchKind { Prop, Car, Heavy, Player,
        /// <summary>A road vehicle or boat with someone in it.</summary>
        Occupied }

    /// <summary>One column of the strength table. Factors are shares of the tornado's height.</summary>
    internal sealed class CatchRow
    {
        internal double Pull = 0.89, SuperPull = 0.60, Lift = 0.33, SuperLift = 0.23, LeastLift = 5;
        internal double Up = 5, UpPerStrength = 2.5;
        internal double ThrowFrom, ThrowTo, SuperThrowFrom, SuperThrowTo;
        internal double SecondsFrom = 7, SecondsTo = 11;
        internal double Out = 9, OutPerStrength = 5, ThrowUp = 5;
        internal double Rest = 3;
        /// <summary>The share of its weight taken off in the outer ring, and that pull's limit.</summary>
        internal double OuterLift = 0.7, OuterBase = 10, OuterPerStrength = 18;
        /// <summary>A super throws at this height in metres instead of a share of its own; 0 is unused.</summary>
        internal double ThrowMetresFrom, ThrowMetresTo;
        /// <summary>The spin it is given when lifted, in rad/s.</summary>
        internal double SpinFrom = 1, SpinTo = 3;
    }

    /// <summary>What the forces need to know about one tornado this step.</summary>
    internal struct Twister
    {
        internal V3 Foot, Velocity;
        internal double Height, Width, Power, Strength;
        internal bool Super;
    }

    /// <summary>How a tornado moves what it catches. Accelerations, so mass doesn't matter.</summary>
    internal static class Catch
    {
        internal const double HeavyMass = 1400;

        /// <summary>How many things one tornado may hold while this many run.</summary>
        internal static int Share(int tornados) => tornados <= 1 ? 60 : Math.Max(15, HeldSet<object>.Most / tornados);

        /// <summary>Whether a tornado holding this many takes one more. Things not yet near enough to lift may use only two
        /// thirds of the share, so the nearest always fit.</summary>
        internal static bool Takes(int holding, int share, bool inLift) => holding < (inLift ? share : share * 2 / 3);
        private const double Gain = 3, LiftLimit = 60;

        private static readonly CatchRow Prop = new CatchRow { ThrowFrom = 0.45, ThrowTo = 0.72, SuperThrowFrom = 0.28, SuperThrowTo = 0.55 };
        private static readonly CatchRow Car = new CatchRow { ThrowFrom = 0.37, ThrowTo = 0.60, SuperThrowFrom = 0.20, SuperThrowTo = 0.36 };
        private static readonly CatchRow Heavy = new CatchRow
        {
            ThrowFrom = 0.20, ThrowTo = 0.36, SuperThrowFrom = 0.14, SuperThrowTo = 0.24, Out = 7, OutPerStrength = 4, ThrowUp = 4,
        };

        // A player on foot: nothing of their weight is taken off outside, so a jump feels normal.
        private static readonly CatchRow Player = new CatchRow
        {
            Pull = 0.74, SuperPull = 0.60, Lift = 0.27, SuperLift = 0.20, LeastLift = 4, Up = 6, UpPerStrength = 3,
            ThrowFrom = 0.37, ThrowTo = 0.57, ThrowMetresFrom = 35, ThrowMetresTo = 45, SecondsFrom = 4, SecondsTo = 6,
            Out = 9, OutPerStrength = 0, ThrowUp = 4, Rest = 8, OuterLift = 0,
        };

        // A vehicle with someone in it, whatever its mass: a weak outer pull, so a driver who keeps going gets away.
        private static readonly CatchRow Occupied = new CatchRow
        {
            Pull = 0.63, SuperPull = 0.46, Lift = 0.32, SuperLift = 0.23, Up = 5, UpPerStrength = 2.5,
            ThrowFrom = 0.29, ThrowTo = 0.45, ThrowMetresFrom = 35, ThrowMetresTo = 45, SecondsFrom = 6, SecondsTo = 8,
            Out = 8, OutPerStrength = 0, ThrowUp = 2, Rest = 8, OuterLift = 0.3, OuterBase = 3, OuterPerStrength = 2,
            SpinFrom = 0.5, SpinTo = 1,
        };

        internal static CatchRow Row(CatchKind kind) =>
            kind == CatchKind.Prop ? Prop : kind == CatchKind.Car ? Car : kind == CatchKind.Player ? Player
            : kind == CatchKind.Occupied ? Occupied : Heavy;

        /// <summary>Whether what is lifted is high enough to be thrown; <paramref name="at"/> (0 to 1) is its own place in
        /// the row's range.</summary>
        internal static bool HighEnough(CatchKind kind, Twister t, V3 position, double at)
        {
            var row = Row(kind);
            // Someone aboard is thrown at a height in metres by a super, whose own height is far too much.
            if (row.ThrowMetresFrom > 0 && position.Y - t.Foot.Y >= LifeCurve.Lerp(row.ThrowMetresFrom, row.ThrowMetresTo, at)) return true;
            if (t.Super && row.ThrowMetresFrom > 0) return false;
            double from = t.Super ? row.SuperThrowFrom : row.ThrowFrom, to = t.Super ? row.SuperThrowTo : row.ThrowTo;
            return Share(t, position) >= LifeCurve.Lerp(from, to, at);
        }

        internal static double PullRadius(CatchKind kind, Twister t)
        {
            if (t.Power <= 0) return 0;
            var row = Row(kind);
            return (t.Super ? row.SuperPull : row.Pull) * t.Height * t.Power;
        }

        internal static double LiftRadius(CatchKind kind, Twister t)
        {
            if (t.Power <= 0) return 0;
            var row = Row(kind);
            return Math.Max(row.LeastLift, (t.Super ? row.SuperLift : row.Lift) * t.Height * t.Power);
        }

        private static readonly double[] FunnelAt = { 0, 0.2, 0.5, 0.6, 0.8, 1 };
        private static readonly double[] FunnelRadius = { 0.104, 0.15, 0.195, 0.26, 0.32, 0.40 };

        /// <summary>The funnel's own radius as a share of the height, at height share <paramref name="f"/>.</summary>
        internal static double Funnel(double f)
        {
            if (f <= 0) return FunnelRadius[0];
            for (int i = 1; i < FunnelAt.Length; i++)
                if (f <= FunnelAt[i])
                    return FunnelRadius[i - 1] + (FunnelRadius[i] - FunnelRadius[i - 1]) * (f - FunnelAt[i - 1]) / (FunnelAt[i] - FunnelAt[i - 1]);
            return FunnelRadius[FunnelRadius.Length - 1];
        }

        /// <summary>Horizontal distance from the axis.</summary>
        internal static double Distance(Twister t, V3 position) => (position - t.Foot).Flat.Length;

        /// <summary>The height share of <paramref name="position"/> over the foot.</summary>
        internal static double Share(Twister t, V3 position) => t.Height > 0 ? (position.Y - t.Foot.Y) / t.Height : 0;

        // Toward the axis, and round it: the way the rings turn.
        private static void Around(Twister t, V3 position, out double d, out V3 inward, out V3 round)
        {
            var to = (t.Foot - position).Flat;
            d = to.Length;
            inward = d > 1e-6 ? to * (1 / d) : new V3(1, 0, 0);
            round = new V3(inward.Z, 0, -inward.X);
        }

        /// <summary>The outer pull, on what isn't lifted yet. Sideways only, so nothing falling or jumping is braked;
        /// part of its weight is taken off.</summary>
        internal static V3 Outer(CatchKind kind, Twister t, V3 position, V3 velocity, double gravity)
        {
            double reach = PullRadius(kind, t);
            Around(t, position, out var d, out var inward, out var round);
            if (d > reach || reach <= 0) return default;
            var row = Row(kind);
            double s = t.Strength, k = 1 - d / reach;
            // Nobody is pushed harder than by a 70 m tornado, so a runner or a driver still gets away.
            if (kind == CatchKind.Player || kind == CatchKind.Occupied) s = Math.Min(1, s);
            var wanted = inward * (6 + 8 * s) + round * (8 * s);
            var a = ((wanted - velocity.Flat) * Gain).Clamped(row.OuterBase + row.OuterPerStrength * s);
            a.Y = gravity * row.OuterLift * Math.Min(1, Math.Max(0, 1.5 * k));
            return a;
        }

        /// <summary>The lift: round the funnel, up, and along with the tornado. <paramref name="half"/> is half the
        /// object's width, <paramref name="spread"/> (1 to 1.25) its own place in the whirl.</summary>
        internal static V3 Lifted(CatchKind kind, Twister t, V3 position, V3 velocity, double half, double spread, double gravity)
        {
            var row = Row(kind);
            Around(t, position, out var d, out var inward, out var round);
            double s = t.Strength, f = Math.Min(1, Math.Max(0, Share(t, position)));
            double orbit = (1.1 * t.Width * t.Height * Funnel(f) + half + 1.5) * spread;
            var wanted = round * (14 + 6 * s) + inward * Math.Min(12, Math.Max(-12, 2 * (d - orbit)))
                         + new V3(0, row.Up + row.UpPerStrength * s, 0) + t.Velocity;
            var a = ((wanted - velocity) * Gain).Clamped(LiftLimit);
            a.Y += gravity;
            return a;
        }

        /// <summary>The change of velocity that throws it out along <paramref name="outward"/> (flat, length 1).</summary>
        internal static V3 Throw(CatchKind kind, double strength, V3 outward)
        {
            var row = Row(kind);
            return outward * (row.Out + row.OutPerStrength * strength) + new V3(0, row.ThrowUp, 0);
        }

        internal static V3 Outward(Twister t, V3 position)
        {
            Around(t, position, out _, out var inward, out _);
            return inward * -1;
        }

        private const double LandReach = 1250, DryBy = 0.5;

        /// <summary>Past here nothing of a player is thrown, and nobody is carried on.</summary>
        internal static bool NearEdge(V3 position) => Math.Abs(position.X) > LandReach || Math.Abs(position.Z) > LandReach;

        /// <summary><paramref name="thrown"/> turned so that what is thrown comes down on land inside the world; kept as it
        /// is when none of the directions does. <paramref name="velocity"/> is what it has before the throw.</summary>
        internal static V3 Landing(V3 from, V3 velocity, V3 thrown, double gravity, TerrainProbe ground)
        {
            double sea = PathBuilder.SeaLevel;
            double under = ground(from.X, from.Z, out var below) ? Math.Max(sea, below) : sea;
            double height = Math.Max(0, from.Y - under), up = velocity.Y + thrown.Y;
            double fall = (up + Math.Sqrt(up * up + 2 * gravity * height)) / gravity;
            foreach (int degrees in Turns)
            {
                var turned = Turned(thrown, degrees);
                var at = from + (velocity + turned).Flat * fall;
                if (!NearEdge(at) && ground(at.X, at.Z, out var h) && h >= sea + DryBy) return turned;
            }
            return thrown;
        }

        private static readonly int[] Turns = { 0, 30, -30, 60, -60, 90, -90, 180 };

        private static V3 Turned(V3 v, int degrees)
        {
            double a = degrees * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a);
            return new V3(v.X * cos - v.Z * sin, v.Y, v.X * sin + v.Z * cos);
        }

        private const double ShelterMiss = 6, ShelterReach = 80;

        /// <summary>The throw's direction, turned by 30, 60 or 90 degrees when the straight line out passes near someone
        /// under cover. Keeps the first direction when none is clear.</summary>
        internal static V3 Clear(V3 from, V3 outward, IReadOnlyList<V3> sheltered)
        {
            foreach (int degrees in new[] { 0, 30, -30, 60, -60, 90, -90 })
            {
                double a = degrees * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a);
                var turned = new V3(outward.X * cos - outward.Z * sin, 0, outward.X * sin + outward.Z * cos);
                bool hits = false;
                foreach (var p in sheltered)
                {
                    var to = (p - from).Flat;
                    double along = to.X * turned.X + to.Z * turned.Z;
                    if (along <= 0 || along > ShelterReach) continue;
                    if ((to - turned * along).Length < ShelterMiss) { hits = true; break; }
                }
                if (!hits) return turned;
            }
            return outward;
        }
    }
}
