using System;

namespace Disasters
{
    /// <summary>What a tornado does to planes and helicopters, as plain sums. A flying plane sets its own speed anew after
    /// every physics step, so it is moved by a drift given afresh each step; a helicopter keeps its speed, so it takes
    /// forces like anything else. In the funnel their controls are off, and they are
    /// whirled about until it flings them out.</summary>
    internal static class Flying
    {
        /// <summary>It flies over the funnel's top: nothing reaches it there.</summary>
        internal static bool Above(Twister t, V3 at) => at.Y > t.Foot.Y + t.Top;

        // So far under the tip of one still forming the lift already takes it.
        private const double TipReach = 6;

        /// <summary>It flies under the tip of a funnel that isn't down yet: blown about and drawn up, but not taken.</summary>
        internal static bool Under(Twister t, V3 at) => t.Tip > TipReach && at.Y - t.Foot.Y < t.Tip - TipReach;

        /// <summary>Where the lift begins at its height: a tall funnel is wider at the top than the ring on the ground.</summary>
        internal static double LiftRadius(Twister t, V3 at)
        {
            double body = BodyRadius(t, at);
            return body <= 0 ? 0 : Math.Max(Catch.LiftRadius(CatchKind.Occupied, t), body);
        }

        /// <summary>The funnel itself at its height, and a wing's length more.</summary>
        internal static double BodyRadius(Twister t, V3 at)
        {
            if (t.Power <= 0 || Under(t, at)) return 0;
            double share = Math.Min(1, Math.Max(0, (at.Y - t.Foot.Y - t.Tip) / Math.Max(1, t.Top - t.Tip)));
            return 1.1 * t.Width * t.Height * Catch.Funnel(share) + 8;
        }

        /// <summary>Where the drag begins at its height.</summary>
        internal static double Reach(Twister t, V3 at) =>
            t.Power <= 0 ? 0 : Math.Max(Catch.PullRadius(CatchKind.Occupied, t), LiftRadius(t, at) + 15);

        /// <summary>How deep it is in the drag: 0 at its edge, 1 where the lift begins.</summary>
        internal static double Deep(Twister t, V3 at)
        {
            double d = Catch.Distance(t, at), reach = Reach(t, at), lift = LiftRadius(t, at);
            if (d >= reach || Above(t, at)) return 0;
            return Math.Min(1, (reach - d) / (reach - lift));
        }

        private static double Rough(Twister t) => (1 - t.Weak) * Math.Min(1.5, Tuning.Strength) * Tuning.Aircraft;

        // In toward the funnel, round it and up, far faster nearer in.
        private static V3 Stream(Twister t, V3 at, double edge, double more, double round)
        {
            double deep = Deep(t, at);
            if (deep <= 0) return default;
            var inward = Catch.Outward(t, at) * -1;
            return inward * (edge + more * deep * deep * deep) + new V3(inward.Z, 0, -inward.X) * (round * deep * deep)
                   + new V3(0, Under(t, at) ? 12 * deep : 7 * deep * deep, 0);
        }

        /// <summary>The pull on a flying helicopter. Its rotor gives 30 to 50 m/s²: at the edge that wins easily, half way in
        /// the slowest one loses, and near the funnel all do. Its height is held by a stiff spring, so what goes up is
        /// asked for apart (<see cref="Rising"/>).</summary>
        internal static V3 Pull(Twister t, V3 at, V3 velocity)
        {
            double deep = Deep(t, at);
            if (deep <= 0) return default;
            var stream = Stream(t, at, 5, 25, 12).Flat * Rough(t);
            return Borders.Inward(at, ((stream - velocity.Flat) * 3).Clamped((3 + 52 * deep * deep) * Rough(t)), WallRoom);
        }

        /// <summary>How fast the air carries it up there, m/s.</summary>
        internal static double Rising(Twister t, V3 at) => Stream(t, at, 0, 0, 0).Y * Rough(t);

        /// <summary>The drift of a flying plane, m/s, added to the speed it gives itself.</summary>
        internal static V3 Drift(Twister t, V3 at) => Borders.Inward(at, Stream(t, at, 3, 42, 16) * Rough(t), WallRoom);

        // This near to a wall nothing draws a pilot on toward it.
        private const double WallRoom = 60;

        /// <summary>How hard the blows hit in the drag, 0 to 1 at most: hardly at the edge, all of it by the funnel.</summary>
        internal static double Blows(Twister t, V3 at)
        {
            double deep = Deep(t, at);
            return deep <= 0 ? 0 : (0.14 + 0.86 * Math.Pow(deep, 1.5)) * Rough(t);
        }

        /// <summary>The trembling between the blows, rad/s²: roll and yaw, a few degrees.</summary>
        internal static (double Roll, double Yaw) Shake(bool plane, double level, double now, double phase)
        {
            double most = (plane ? 11 : 27) * Math.Min(1.2, level);
            return (most * (0.6 * Math.Sin(3.1 * now + phase) + 0.4 * Math.Sin(5.3 * now + 2 * phase)),
                    most * (0.6 * Math.Sin(2.3 * now + 3 * phase) + 0.4 * Math.Sin(4.1 * now + phase)));
        }

        /// <summary>The blows of the air on one aircraft: short, never even, each another way. They drop it, throw it up or
        /// aside, roll it and tear its nose round; in between it flies as it wants.</summary>
        internal sealed class Knocks
        {
            private readonly Rng _luck;
            private double _next = double.NaN, _from, _until;
            private V3 _push, _turn;
            internal int Count;

            internal Knocks(uint seed) { _luck = new Rng(seed); }

            /// <param name="force">0 to 1, up to 2 when tuned up.</param>
            /// <param name="push">Its way, length 1 at most.</param>
            /// <param name="turn">About its own right, up and forward, each 1 at most.</param>
            internal bool Step(double now, double force, out V3 push, out V3 turn)
            {
                push = turn = default;
                if (force < 0.02) return false;
                bool begins = false;
                // New here, or back after a while: not at once.
                if (double.IsNaN(_next) || now - _next > 3) _next = now + _luck.Range(0.05, 0.4);
                if (now >= _next)
                {
                    begins = true;
                    Count++;
                    double hard = _luck.Range(0.55, 1), way = _luck.Range(0, 2 * Math.PI), up = _luck.Range(-1, 1);
                    double flat = Math.Sqrt(1 - up * up);
                    _push = new V3(flat * Math.Cos(way), up, flat * Math.Sin(way)) * hard;
                    // The nose down is the one that kills close to the ground.
                    _turn = new V3(_luck.Range(-0.6, 0.35), _luck.Sign() * _luck.Range(0.3, 1), _luck.Sign() * _luck.Range(0.5, 1)) * hard;
                    _from = now;
                    _until = now + _luck.Range(0.22, 0.45);
                    _next = _until + LifeCurve.Lerp(1.3, 0.15, Math.Min(1, force)) * _luck.Range(0.5, 1.7);
                }
                if (now < _until)
                {
                    double shape = Math.Sin(Math.PI * (now - _from) / (_until - _from)) * Math.Min(1.6, force);
                    push = _push * shape;
                    turn = _turn * shape;
                }
                return begins;
            }
        }

        /// <summary>What a blow at full force is: a plane's drift in m/s, a helicopter's push in m/s², and the turning in
        /// rad/s². The game's own steering answers with a spring, four times as stiff on a helicopter.</summary>
        internal const double PlaneBlow = 30, HeliBlow = 85, PlaneTwist = 170, HeliTwist = 450;

        // ------------------------------------------------------------------ in the funnel

        /// <summary>One ride round the middle: tight fast circles whose width and height keep changing, a new way to tumble
        /// every second, and blows from what flies about in there. Its controls are off.</summary>
        internal sealed class Ride
        {
            private const double Longest = 15, Hardest = 120;
            private readonly Rng _luck;
            private readonly bool _super;
            private double _nextTurn, _nextHit, _wide = 1, _fast = 1, _over;
            private readonly double _length, _rise;
            private V3 _spin;
            internal int Hits;
            /// <summary>The seconds of the ride after which it blows up, if it does.</summary>
            internal readonly double BurstsAt = double.PositiveInfinity;

            internal Ride(bool super, uint seed)
            {
                _super = super;
                _luck = new Rng(seed);
                _length = _luck.Range(5, 9.5);
                _rise = _luck.Next01();
                _nextHit = _luck.Range(0.5, 1.4);
                if (_luck.Next01() < (super ? 0.17 : 0.12) * Tuning.Aircraft) BurstsAt = _luck.Range(2.5, 0.9 * _length);
            }

            // The height it is carried to: under the top, over the tip, and not under where it came in.
            private double Goal(Twister t, double cameInAt)
            {
                double goal = _super ? LifeCurve.Lerp(65, 120, _rise) : LifeCurve.Lerp(0.36, 0.58, _rise) * t.Height;
                return Math.Min(0.92 * t.Top, Math.Max(Math.Max(goal, cameInAt), t.Tip + 12));
            }

            internal bool Over(Twister t, V3 at, double cameInAt, double held) =>
                held >= Longest || (held >= _length && at.Y - t.Foot.Y >= Goal(t, cameInAt) - 15);

            /// <summary>The acceleration that carries it, gravity made up for.</summary>
            /// <param name="spin">The turning it should have, rad/s.</param>
            /// <param name="hit">A blow in this step, as a change of speed; most steps none.</param>
            internal V3 Step(Twister t, V3 at, V3 velocity, double cameInAt, double held, double half, double gravity,
                             Climb way, double now, Feeler feel, out V3 spin, out V3 hit)
            {
                double wild = LifeCurve.Lerp(0.6, 1, Math.Min(1, Tuning.Aircraft)) * Math.Min(1, 0.75 + 0.25 * (1 - t.Weak));
                if (held >= _nextTurn)
                {
                    _nextTurn = held + _luck.Range(0.5, 1.3);
                    _wide = _luck.Range(0.45, 1.2);
                    _fast = _luck.Range(0.8, 1.25);
                    _over = _luck.Range(-12, 12);
                    var axis = new V3(_luck.Range(-1, 1), _luck.Range(-1, 1), _luck.Range(-1, 1));
                    _spin = axis * (_luck.Range(3, 6.5) * wild / Math.Max(0.2, axis.Length));
                }
                spin = _spin;
                double height = at.Y - t.Foot.Y, d = Catch.Distance(t, at), low = Math.Min(1, Math.Max(0, (height - 8) / 20));
                hit = default;
                // Not between the houses: there a blow is a wall.
                if (held >= _nextHit && low > 0.5)
                {
                    _nextHit = held + _luck.Range(0.9, 2.1);
                    double a = _luck.Range(0, 2 * Math.PI);
                    hit = new V3(Math.Cos(a), _luck.Range(-0.5, 0.8), Math.Sin(a)) * (_luck.Range(9, 16) * wild);
                    Hits++;
                }
                double body = 1.1 * t.Width * t.Height * Catch.Funnel(Math.Min(1, Math.Max(0, height / Math.Max(1, t.Top))));
                double orbit = Math.Max(half + 5, Math.Min(_super ? 42 : 27, body + half) * _wide);
                double speed = (_super ? 40 : 32) * wild * _fast * LifeCurve.Lerp(0.45, 1, low);
                // Taken far out: in toward the middle first.
                double turn = Math.Min(1, Math.Max(0.4, 1.8 * orbit / Math.Max(1, d)));
                var outward = Catch.Outward(t, at);
                double climb = Math.Max(-14, Math.Min(_super ? 22 : 17, 1.2 * (Goal(t, cameInAt) + _over * low - height)));
                var wanted = new V3(-outward.Z, 0, outward.X) * (speed * turn)
                             + outward * Math.Max(-34 * LifeCurve.Lerp(0.5, 1, low), Math.Min(20, 2.5 * (orbit - d)))
                             + new V3(0, climb, 0) + t.Velocity;
                if (way != null) wanted = way.Steer(wanted, at, 12, half, now, feel);
                var acceleration = ((wanted - velocity) * 4).Clamped(Hardest);
                acceleration.Y += gravity;
                return Borders.Hold(at, velocity, acceleration);
            }
        }

        /// <summary>What flings it out of the funnel, added to the speed it has.</summary>
        internal static V3 Fling(Twister t, V3 outward) =>
            (outward * (t.Super ? 34 : 24) + new V3(0, 9, 0)) * LifeCurve.Lerp(0.6, 1, Math.Min(1, Tuning.Aircraft));

        // How fast most fall once thrown, m/s, and the share of the way left that the air lets them go.
        private const double Falls = 13, Carries = 0.3;

        /// <summary><paramref name="thrown"/> turned so that it comes down on land, as <see cref="Catch.Landing"/> does it.</summary>
        internal static V3 Landing(V3 from, V3 velocity, V3 thrown, double gravity, TerrainProbe ground)
        {
            V3 Short(V3 v, double by) => new V3(v.X * by, v.Y, v.Z * by);
            return Short(Catch.Landing(from, Short(velocity, Carries), Short(thrown, Carries), gravity, ground, Falls), 1 / Carries);
        }

        /// <summary>After a throw: the seconds in which no drag touches it, longer after each, so that a pilot who does nothing
        /// is not kept there. The funnel's body takes one that flies back into it all the same, once it can fly.</summary>
        internal static double Rest(int throws) => Math.Min(60, 12 * Math.Pow(1.6, Math.Max(0, throws - 1)));
        internal static double BodyRest(int throws) => Math.Min(Rest(throws), 3 * Math.Pow(1.7, Math.Max(0, throws - 1)));

        // ------------------------------------------------------------------ the way down

        /// <summary>How one throw goes, drawn when it is let go. Most turn level and glide down; some tumble, and those are
        /// wrecked unless the pilot gets them back in time.</summary>
        internal struct Descent
        {
            internal bool Plane, Tumbles;
            internal double ControlAfter;
            /// <summary>The seconds after the throw at which it blows up, 0 for never.</summary>
            internal double BurstsAfter;
        }

        internal static Descent Draw(bool plane, bool super, Rng luck)
        {
            var fall = new Descent { Plane = plane, Tumbles = luck.Next01() < (super ? 0.28 : 0.17) * Tuning.Aircraft };
            double u = luck.Next01();
            // A plane needs speed under its wings first; a helicopter hovers at once, so a tumbling one gets its rotor back later.
            fall.ControlAfter = !fall.Tumbles ? LifeCurve.Lerp(1.5, 2.3, u) : plane ? LifeCurve.Lerp(0.7, 1.4, u) : LifeCurve.Lerp(1.5, 5.5, u);
            if (luck.Next01() < (super ? 0.13 : 0.08) * Tuning.Aircraft) fall.BurstsAfter = luck.Range(0.3, 1.3);
            return fall;
        }

        /// <summary>The speed at which it stops falling faster. The game wrecks a plane that meets the ground at 20 m/s.</summary>
        internal static double Terminal(bool plane, bool tumbles, double level) =>
            plane ? tumbles ? 27 : LifeCurve.Lerp(19, 13, Math.Min(1, Math.Abs(level))) : tumbles ? 9 : 11;

        /// <summary>The air's hold on a falling one: a share of its weight that grows with the speed, and for a level one some of
        /// its speed along. A tumbling helicopter keeps that and skids off, which the game wrecks from 15 m/s.</summary>
        /// <param name="level">How level it is: 1 upright or upside down, 0 on its side or nose.</param>
        /// <param name="since">Seconds since the throw: a plane first keeps the speed its pilot needs to catch it.</param>
        internal static V3 Air(Descent fall, V3 velocity, double level, double gravity, double since)
        {
            double down = Math.Max(0, -velocity.Y), most = Terminal(fall.Plane, fall.Tumbles, level);
            // Flung out faster than that, a tumbling one would skid on for a kilometre.
            var air = fall.Tumbles ? velocity.Flat * (velocity.Flat.Length > 26 ? -0.8 : 0) : velocity.Flat * (!fall.Plane ? -0.6 : since < 2.5 ? -0.1 : -0.6);
            air.Y = Math.Min(3 * gravity, gravity * (down / most) * (down / most));
            return air;
        }

        /// <summary>The speed along that a tumbling helicopter is thrown with at least.</summary>
        internal const double Skid = 19;

        internal static V3 Thrown(Descent fall, V3 velocity, V3 thrown)
        {
            var flat = (velocity + thrown).Flat;
            if (fall.Plane || !fall.Tumbles || flat.Length >= Skid || flat.Length < 0.1) return thrown;
            return thrown + flat * (Skid / flat.Length - 1);
        }

        /// <summary>The turning that levels a falling one and brings a plane's nose into its way, rad/s²: about two seconds.</summary>
        internal static V3 Righting(bool plane, V3 up, V3 nose, V3 velocity, V3 spin)
        {
            // Cross products: from its up to the sky, and from its nose to where it goes.
            var a = new V3(-up.Z, 0, up.X) * 7;
            if (up.Y < -0.9) a += nose * 4;
            var way = velocity.Flat;
            if (plane && way.Length > 3) a.Y = 5 * (nose.Z * way.X - nose.X * way.Z) / way.Length;
            return a - spin * 3.5;
        }
    }
}
