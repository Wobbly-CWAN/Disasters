using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>What all the tornados hold between them: one set, so the limit counts them together (B38).</summary>
    internal sealed class HeldSet<T> : Dictionary<int, T>
    {
        internal static int Most => (int)Math.Round(100 * Tuning.Objects);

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
        internal double Pull = 1.2, SuperPull = 0.55, Lift = 0.50, SuperLift = 0.30, LeastLift = 5;
        /// <summary>From here in the drag beats someone running or driving away.</summary>
        internal double Win, SuperWin;
        internal double Up = 5, UpPerStrength = 2.5;
        internal double ThrowFrom, ThrowTo, SuperThrowFrom, SuperThrowTo;
        internal double SecondsFrom = 9, SecondsTo = 13;
        internal double Out = 9, OutPerStrength = 5, ThrowUp = 5;
        internal double Rest = 3;
        /// <summary>The share of its weight taken off in the outer ring, and that pull's limit.</summary>
        internal double OuterLift = 0.7, OuterBase = 10, OuterPerStrength = 18;
        /// <summary>A super throws at this height in metres instead of a share of its own; 0 is unused.</summary>
        internal double ThrowMetresFrom, ThrowMetresTo;
        /// <summary>A super throws what has someone in it far higher: from this height in metres to this, the higher the
        /// taller it is, climbing at <see cref="SuperUp"/> m/s. 0 is unused.</summary>
        internal double SuperThrowMetresFrom, SuperThrowMetresTo, SuperUp;
        /// <summary>The spin it is given when lifted, in rad/s.</summary>
        internal double SpinFrom = 1, SpinTo = 3;
    }

    /// <summary>What the forces need to know about one tornado this step.</summary>
    internal struct Twister
    {
        internal V3 Foot, Velocity;
        internal double Height, Width, Power, Strength;
        /// <summary>How high its funnel really stands, for what flies; 0 is as high as its size.</summary>
        internal double Tall;
        internal double Top => Tall > 0 ? Tall : Height;
        /// <summary>The share of the drag that is missing, and of the lift, while it forms or dies; 0 for a full one.</summary>
        internal double Weak, NoLift;
        /// <summary>For aircraft: how far over the foot the funnel's tip hangs.</summary>
        internal double Tip;
        internal bool Super;
    }

    /// <summary>How a tornado moves what it catches. Accelerations, so mass doesn't matter.</summary>
    internal static class Catch
    {
        internal const double HeavyMass = 1400;

        /// <summary>How many things one tornado may hold while this many run.</summary>
        internal static int Share(int tornados) => tornados <= 1 ? HeldSet<object>.Most * 4 / 5 : Math.Max(15, HeldSet<object>.Most / tornados);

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
            Pull = 1.5, SuperPull = 0.70, Win = 0.9, SuperWin = 0.45, Lift = 0.50, SuperLift = 0.30, LeastLift = 4, Up = 6, UpPerStrength = 3,
            ThrowFrom = 0.37, ThrowTo = 0.57, ThrowMetresFrom = 35, ThrowMetresTo = 45,
            Out = 9, OutPerStrength = 0, ThrowUp = 4, Rest = 10, OuterLift = 0,
            SuperThrowMetresFrom = 100, SuperThrowMetresTo = 140, SuperUp = 14,
        };

        // A vehicle with someone in it, whatever its mass: a tug at first, then more than an engine can hold against.
        private static readonly CatchRow Occupied = new CatchRow
        {
            Pull = 1.2, SuperPull = 0.60, Win = 0.75, SuperWin = 0.40, Lift = 0.45, SuperLift = 0.27, Up = 5, UpPerStrength = 2.5,
            ThrowFrom = 0.29, ThrowTo = 0.45, ThrowMetresFrom = 35, ThrowMetresTo = 45,
            Out = 8, OutPerStrength = 0, ThrowUp = 2, Rest = 8, OuterLift = 0.6, OuterBase = 10, OuterPerStrength = 8,
            SpinFrom = 0.5, SpinTo = 1,
            SuperThrowMetresFrom = 70, SuperThrowMetresTo = 100, SuperUp = 10,
        };

        internal static CatchRow Row(CatchKind kind) =>
            kind == CatchKind.Prop ? Prop : kind == CatchKind.Car ? Car : kind == CatchKind.Player ? Player
            : kind == CatchKind.Occupied ? Occupied : Heavy;

        // The supers the plan makes are this tall; the height within them says how high they throw.
        private const double SmallestSuper = 360, TallestSuper = 520;
        /// <summary>Nobody thrown by a super falls faster than this, m/s.</summary>
        internal const double FallMost = 35;
        /// <summary>The speed upward a falling body may keep: all of it once a pilot flies what it belongs to.</summary>
        internal static double Fall(double up, bool flown) => flown ? up : Math.Max(up, -FallMost);

        private static bool ThrowsHigh(CatchRow row, Twister t) => t.Super && row.SuperThrowMetresTo > 0;

        /// <summary>The height in metres a super throws at: mostly its own height, a little <paramref name="at"/>.</summary>
        internal static double SuperThrowHeight(CatchKind kind, double height, double at)
        {
            var row = Row(kind);
            double size = Math.Min(1, Math.Max(0, (height - SmallestSuper) / (TallestSuper - SmallestSuper)));
            return LifeCurve.Lerp(row.SuperThrowMetresFrom, row.SuperThrowMetresTo, 0.7 * size + 0.3 * at);
        }

        private const double LongestHold = 30;

        /// <summary>The seconds after which it is thrown, however high it is. Someone is lifted until they are high enough:
        /// for them it is only the way out when nothing else works.</summary>
        internal static double HoldFor(CatchKind kind, Twister t, double at)
        {
            if (kind == CatchKind.Player || kind == CatchKind.Occupied) return LongestHold;
            var row = Row(kind);
            return LifeCurve.Lerp(row.SecondsFrom, row.SecondsTo, at);
        }

        /// <summary>Whether what is lifted is high enough to be thrown; <paramref name="at"/> (0 to 1) is its own place in
        /// the row's range.</summary>
        internal static bool HighEnough(CatchKind kind, Twister t, V3 position, double at)
        {
            var row = Row(kind);
            bool high = ThrowsHigh(row, t);
            double metres = high ? row.SuperThrowMetresTo : row.ThrowMetresTo;
            // Not on the way in: from there a throw would only drop it.
            if (Distance(t, position) > Orbit(t, Math.Min(1, Math.Max(0, Share(t, position))), 4, 1.25) + FarOut
                && !(metres > 0 && position.Y - t.Foot.Y >= metres)) return false;
            if (high) return position.Y - t.Foot.Y >= SuperThrowHeight(kind, t.Height, at);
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
            return (t.Super ? row.SuperPull : row.Pull) * t.Height * t.Power * Tuning.Drag;
        }

        /// <summary>How far out a look round takes one, before the margin. A super takes loose things and parked cars only
        /// near its lift ring, but a car with someone in it from where its drag starts.</summary>
        internal static double FindReach(CatchKind kind, Twister t) =>
            t.Super && kind != CatchKind.Occupied ? LiftRadius(kind, t) : PullRadius(kind, t);

        /// <summary>The wide wind zone: it lifts nobody, but its gusts shove what stands loose.</summary>
        internal static double WindRadius(Twister t) => Math.Max(0, (t.Super ? 1.5 : 3.5) * t.Height * t.Power * Tuning.Wind);

        /// <summary>How far under the tornado's foot something may be and still be reached: down a slope of one in two.</summary>
        internal static double Below(double distance) => 3 + 0.5 * distance;

        /// <summary>Under this the wind moves nothing.</summary>
        internal const double LeastWind = 0.05;
        private const double WindSpeed = 8, WindPushFrom = 8, WindPushMore = 16, WindUnload = 0.5;

        /// <summary>A gust's share of its strength at a distance: all of it at the drag's edge, a little under half at the
        /// wind zone's.</summary>
        internal static double WindShare(Twister t, double distance)
        {
            double inner = PullRadius(CatchKind.Prop, t), wind = WindRadius(t);
            return distance > wind ? 0 : distance <= inner ? 1 : LifeCurve.Lerp(1, 0.45, (distance - inner) / Math.Max(1e-6, wind - inner));
        }

        /// <summary>The way the wind blows: in toward the tornado, and somewhat round it. Flat, length 1.</summary>
        internal static V3 WindWay(Twister t, V3 position)
        {
            Around(t, position, out _, out var inward, out var round);
            var way = inward + round * 0.35;
            return way * (1 / way.Length);
        }

        /// <summary>What a gust does to a light loose thing: enough to beat the ground's grip, up to a speed.</summary>
        /// <param name="level">The gust now, times its share here.</param>
        internal static V3 Blown(double wayX, double wayZ, V3 velocity, double level, double gravity)
        {
            if (level < LeastWind) return default;
            double along = velocity.X * wayX + velocity.Z * wayZ;
            double push = Math.Min(WindPushFrom + WindPushMore * level, Math.Max(0, (WindSpeed * level - along) * 8));
            return new V3(wayX * push, gravity * WindUnload * Math.Min(1, level / 0.3), wayZ * push);
        }

        internal static double WinRadius(CatchKind kind, Twister t)
        {
            var row = Row(kind);
            return Math.Max(LiftRadius(kind, t), (t.Super ? row.SuperWin : row.Win) * t.Height * t.Power * Tuning.Drag);
        }

        /// <summary>Which of several tornados has it: a lift before a drag, then the one it is deepest in. 0 for out of
        /// reach.</summary>
        internal static double Hold(double distance, double lift, double reach) =>
            lift > 0 && distance <= lift ? 2 - distance / lift : distance <= reach ? 1 - 0.999 * distance / reach : 0;

        internal static double LiftRadius(CatchKind kind, Twister t)
        {
            if (t.Power <= 0) return 0;
            var row = Row(kind);
            // The lift is where the funnel is, so a thin one's shrinks faster than its drag.
            return Math.Max(row.LeastLift, (t.Super ? row.SuperLift : row.Lift) * t.Height * t.Power * t.Power * Tuning.Lift) * (1 - t.NoLift);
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

        // A boat's engine gives 12 to 40 m/s², a car's far less than the drag.
        private const double Engine = 60;

        /// <summary>The outer pull, on what isn't lifted yet. Sideways only, so nothing falling or jumping is braked;
        /// part of its weight is taken off.</summary>
        internal static V3 Outer(CatchKind kind, Twister t, V3 position, V3 velocity, double gravity, double gust = 0,
                                 bool boat = false)
        {
            double reach = PullRadius(kind, t);
            if (kind == CatchKind.Player && gust > 0) reach = Math.Max(reach, WindRadius(t));
            Around(t, position, out var d, out var inward, out var round);
            if (d > reach || reach <= 0) return default;
            var row = Row(kind);
            if (kind == CatchKind.Player)
            {
                // Follows the pace closely, or the ground's grip would eat most of a gentle one.
                double pace = Pace(t, d, gust);
                return Borders.Hold(position, velocity, (((inward + round * 0.35) * pace - velocity.Flat) * (d > PullRadius(kind, t) ? 14 : 8)).Clamped(30));
            }
            double s = t.Strength * Tuning.Strength, k = 1 - d / reach;
            if (kind == CatchKind.Occupied)
            {
                double win = WinRadius(kind, t), near = reach > win ? Math.Min(1, Math.Max(0, (reach - d) / (reach - win))) : 1;
                s = Math.Min(1, s);
                var toward = inward * LifeCurve.Lerp(4, 14, near) + round * (4 * near);
                var drag = ((toward - velocity.Flat) * Gain).Clamped(LifeCurve.Lerp(3, row.OuterBase + row.OuterPerStrength * s, near));
                if (boat)
                {
                    // More the less it comes in, so near the funnel no engine holds against it; one that drifts in feels nothing of it.
                    double half = LifeCurve.Lerp(4, 14, near) / 2, comes = velocity.X * inward.X + velocity.Z * inward.Z;
                    drag += inward * (Engine * near * near * Math.Min(1, Math.Max(0, 1 - comes / half)));
                }
                drag.Y = gravity * row.OuterLift * near;
                return Borders.Hold(position, velocity, drag * (1 - t.Weak));
            }
            var wanted = inward * (6 + 8 * s) + round * (8 * s);
            var a = ((wanted - velocity.Flat) * Gain).Clamped(row.OuterBase + row.OuterPerStrength * s);
            a.Y = gravity * row.OuterLift * Math.Min(1, Math.Max(0, 1.5 * k));
            return Borders.Hold(position, velocity, a * (1 - t.Weak));
        }

        private const double EdgePace = 2.5, WinPace = 10, LiftPace = 14, WindPace = 4;

        /// <summary>How fast a player on foot is drawn in, m/s: a tug at the edge of the ring, faster than anyone runs (8,
        /// or 9.6 on low physics) from the win radius in. In the wind zone only gusts push, and never faster than a
        /// walk.</summary>
        internal static double Pace(Twister t, double distance, double gust)
        {
            double lift = LiftRadius(CatchKind.Player, t), win = WinRadius(CatchKind.Player, t);
            double reach = Math.Max(win, PullRadius(CatchKind.Player, t)), wind = WindRadius(t);
            double blown = WindPace * gust * (distance <= reach ? 1 : distance > wind ? 0 : LifeCurve.Lerp(1, 0.4, (distance - reach) / (wind - reach)));
            double pace = distance <= win ? LifeCurve.Lerp(LiftPace, WinPace, Math.Max(0, distance - lift) / Math.Max(1e-6, win - lift))
                : distance <= reach ? LifeCurve.Lerp(WinPace, EdgePace, (distance - win) / (reach - win))
                : 0;
            return Math.Max(pace * (1 - t.Weak), blown) * Tuning.Strength;
        }

        /// <summary>What is added to the speed of a player who walks or runs, every physics step, as the game's moving
        /// platforms do: the game sets a walker's speed itself, so a force on them is lost.</summary>
        internal static V3 Drift(Twister t, V3 position, double gust)
        {
            Around(t, position, out var d, out var inward, out var round);
            return Borders.Inward(position, (inward + round * 0.35) * Pace(t, d, gust));
        }

        private static double Orbit(Twister t, double f, double half, double spread) =>
            (1.1 * t.Width * t.Height * Funnel(f) + half + 1.5) * spread;

        private const double FarOut = 12, FarHeight = 15, ClosingIn = 16;

        /// <summary>The lift: round the funnel, up, and along with the tornado. <paramref name="half"/> is half the
        /// object's width, <paramref name="spread"/> (1 to 1.25) its own place in the whirl.</summary>
        internal static V3 Lifted(CatchKind kind, Twister t, V3 position, V3 velocity, double half, double spread, double gravity,
                                  Climb way = null, double now = 0, Feeler feel = null)
        {
            var row = Row(kind);
            Around(t, position, out var d, out var inward, out var round);
            double s = t.Strength, f = Math.Min(1, Math.Max(0, Share(t, position)));
            double climb = ThrowsHigh(row, t) ? row.SuperUp : row.Up + row.UpPerStrength * s;
            double orbit = Orbit(t, f, half, spread), up = climb * Tuning.Strength, turn = 1;
            // Picked up far out: over the houses first, then in toward the funnel, and only there all the way up.
            if (d > orbit + FarOut)
            {
                if (position.Y - t.Foot.Y > FarHeight) up *= ThrowsHigh(row, t) ? 0.5 : 0.25;
                turn = Math.Min(1, Math.Max(0.35, 1.5 * orbit / d));
            }
            var wanted = round * ((14 + 6 * s) * turn) + inward * Math.Min(ClosingIn, Math.Max(-12, 2 * (d - orbit)))
                         + new V3(0, up, 0) + t.Velocity;
            if (way != null) wanted = way.Steer(wanted, position, climb * Tuning.Strength, half, now, feel);
            var a = ((wanted - velocity) * Gain).Clamped(LiftLimit);
            a.Y += gravity;
            return Borders.Hold(position, velocity, a);
        }

        /// <summary>The change of velocity that throws it out along <paramref name="outward"/> (flat, length 1).</summary>
        internal static V3 Throw(CatchKind kind, double strength, V3 outward)
        {
            var row = Row(kind);
            return outward * (row.Out + row.OutPerStrength * strength) + new V3(0, row.ThrowUp, 0);
        }

        private const double Disc = 80;
        private const int Discs = 7;

        /// <summary>A wide ring is searched in turns, one disc of at most 80 m each: the middle, then seven round it.</summary>
        /// <returns>The disc's middle, from the foot, and its radius.</returns>
        internal static (double x, double z, double radius) Search(double reach, int turn)
        {
            if (reach <= Disc) return (0, 0, reach);
            int i = turn % (Discs + 1);
            if (i == 0) return (0, 0, Disc);
            double a = i * 2 * Math.PI / Discs, out_ = 0.75 * Math.Min(reach, 170);
            return (out_ * Math.Cos(a), out_ * Math.Sin(a), Disc);
        }

        internal static V3 Outward(Twister t, V3 position)
        {
            Around(t, position, out _, out var inward, out _);
            return inward * -1;
        }

        private const double DryBy = 0.5, Afloat = 1.5;

        /// <summary><paramref name="thrown"/> turned so that what is thrown comes down on land, or a boat on the water; kept as
        /// it is when none of the directions does. It never comes down past the walls. <paramref name="velocity"/> is what it
        /// has before the throw.</summary>
        internal static V3 Landing(V3 from, V3 velocity, V3 thrown, double gravity, TerrainProbe ground,
                                   double fastest = double.PositiveInfinity, bool boat = false)
        {
            double sea = PathBuilder.SeaLevel;
            double under = ground(from.X, from.Z, out var below) ? Math.Max(sea, below) : sea;
            double fall = FallFor(from.Y - under, velocity.Y + thrown.Y, gravity, fastest);
            V3? inside = null;
            foreach (int degrees in Turns)
            {
                var turned = Turned(thrown, degrees);
                var at = from + (velocity + turned).Flat * fall;
                if (Math.Max(Math.Abs(at.X), Math.Abs(at.Z)) > Borders.Line) continue;
                if (!inside.HasValue) inside = turned;
                bool known = ground(at.X, at.Z, out var h);
                if (boat ? !known || h <= sea - Afloat : known && h >= sea + DryBy) return Kept(turned);
            }
            return Kept(inside ?? thrown);

            V3 Kept(V3 v) => Borders.Keep(from, velocity, v, FallFor(from.Y - sea, velocity.Y + v.Y, gravity, Math.Min(fastest, FallMost)));
        }

        /// <summary>For what nobody is in: only so that it stays inside the walls.</summary>
        internal static V3 Inside(V3 from, V3 velocity, V3 thrown, double gravity) =>
            Borders.Keep(from, velocity, thrown, FallFor(from.Y - PathBuilder.SeaLevel, velocity.Y + thrown.Y, gravity, FallMost));

        // Seconds until it has come down that far.
        private static double FallFor(double height, double up, double gravity, double fastest)
        {
            height = Math.Max(0, height);
            double fall = (up + Math.Sqrt(up * up + 2 * gravity * height)) / gravity;
            // A slowed fall takes longer, so it carries farther.
            double apex = height + (up > 0 ? up * up / (2 * gravity) : 0), full = fastest * fastest / (2 * gravity);
            return apex > full ? Math.Max(0, up) / gravity + fastest / gravity + (apex - full) / fastest : fall;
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
