using System;

namespace Disasters
{
    /// <summary>What a tornado does to planes and helicopters, as plain sums. A flying plane sets its own speed anew after
    /// every physics step, so it is moved by a drift given afresh each step; a helicopter keeps its speed, so it takes
    /// forces like anything else. Lifted ones have their controls off and fly as a car would.</summary>
    internal static class Flying
    {
        private const double EdgeTug = 3, MostTug = 36;

        /// <summary>It flies over the funnel's top: nothing reaches it there.</summary>
        internal static bool Above(Twister t, V3 at) => at.Y > t.Foot.Y + t.Height;

        // 0 at the drag's edge, 1 from the radius inside which nobody drives away.
        internal static double Near(Twister t, double distance)
        {
            double reach = Catch.PullRadius(CatchKind.Occupied, t), win = Catch.WinRadius(CatchKind.Occupied, t);
            return reach > win ? Math.Min(1, Math.Max(0, (reach - distance) / (reach - win))) : 1;
        }

        /// <summary>Where the lift begins at its height: a tall funnel is wider at the top than the ring on the ground.</summary>
        internal static double LiftRadius(Twister t, V3 at) =>
            Math.Max(Catch.LiftRadius(CatchKind.Occupied, t), 1.1 * t.Width * t.Height * Catch.Funnel(Math.Min(1, Math.Max(0, Catch.Share(t, at)))) + 8);

        // In toward the funnel and round it, faster nearer in.
        private static V3 Stream(Twister t, V3 at, double edge, double most, double round, out double near)
        {
            double d = Catch.Distance(t, at);
            near = Near(t, d);
            if (d > Catch.PullRadius(CatchKind.Occupied, t) || Above(t, at)) return default;
            var inward = Catch.Outward(t, at) * -1;
            return (inward * LifeCurve.Lerp(edge, most, near) + new V3(inward.Z, 0, -inward.X) * (round * near)) * Tuning.Strength;
        }

        /// <summary>The pull on a flying helicopter. Its rotor gives 30 to 50 m/s²: at the edge that wins easily, further in
        /// only just, and the slowest one can't.</summary>
        internal static V3 Pull(Twister t, V3 at, V3 velocity)
        {
            var stream = Stream(t, at, 4, 14, 5, out double near);
            if (stream.Length <= 0) return default;
            return ((stream - velocity.Flat) * 3).Clamped(LifeCurve.Lerp(EdgeTug, MostTug * Math.Min(1, t.Strength), near) * Tuning.Strength);
        }

        /// <summary>The drift of a flying plane, m/s, added to the speed it gives itself.</summary>
        internal static V3 Drift(Twister t, V3 at) => Stream(t, at, 2, 18, 9, out _) * Math.Min(1, t.Strength);

        /// <summary>The turning that shakes it, rad/s²: roll and yaw. Its own steering answers with a spring, so this tilts it
        /// up to about 17 degrees for a plane, 7 for a helicopter.</summary>
        internal static (double Roll, double Yaw) Shake(bool plane, double level, double now, double phase)
        {
            double most = (plane ? 11 : 27) * Math.Min(1.2, level);
            return (most * (0.6 * Math.Sin(3.1 * now + phase) + 0.4 * Math.Sin(5.3 * now + 2 * phase)),
                    most * (0.6 * Math.Sin(2.3 * now + 3 * phase) + 0.4 * Math.Sin(4.1 * now + phase)));
        }

        private const double LeastWhirl = 4, WayIn = 8, LongestWhirl = 14, Higher = 20, NearTop = 0.95;

        /// <summary>Whether a lifted one is thrown now: at a driven car's height, or somewhat over where it came in if that
        /// was higher, and never before it has gone some way round.</summary>
        internal static bool ThrowNow(Twister t, V3 at, double cameInAt, double held, double draw)
        {
            if (held >= LongestWhirl) return true;
            double height = at.Y - t.Foot.Y;
            if (held < LeastWhirl || height < Math.Min(cameInAt + Higher, Math.Max(cameInAt, NearTop * t.Height))) return false;
            return Catch.HighEnough(CatchKind.Occupied, t, at, draw) || (held >= WayIn && height >= 35);
        }

        // ------------------------------------------------------------------ the way down

        /// <summary>How one throw goes, drawn when it is let go. Most turn level and glide down; some tumble, and those are
        /// wrecked unless the pilot gets them back in time.</summary>
        internal struct Descent { internal bool Plane, Tumbles; internal double ControlAfter; }

        internal static Descent Draw(bool plane, bool super, Rng luck)
        {
            var fall = new Descent { Plane = plane, Tumbles = luck.Next01() < (super ? 0.45 : 0.23) };
            double u = luck.Next01();
            // A plane needs speed under its wings first; a helicopter hovers at once, so a tumbling one gets its rotor back later.
            fall.ControlAfter = !fall.Tumbles ? 1.2 : plane ? LifeCurve.Lerp(0.7, 1.4, u) : LifeCurve.Lerp(1.5, 5.5, u);
            return fall;
        }

        /// <summary>The speed at which it stops falling faster. The game wrecks a plane that meets the ground at 20 m/s.</summary>
        internal static double Terminal(bool plane, bool tumbles, double level) =>
            plane ? tumbles ? 27 : LifeCurve.Lerp(19, 13, Math.Min(1, Math.Abs(level))) : tumbles ? 9 : 11;

        /// <summary>The air's hold on a falling one: a share of its weight that grows with the speed, and for a level one some of
        /// its speed along. A tumbling helicopter keeps that and skids off, which the game wrecks from 15 m/s.</summary>
        /// <param name="level">How level it is: 1 upright or upside down, 0 on its side or nose.</param>
        internal static V3 Air(Descent fall, V3 velocity, double level, double gravity)
        {
            double down = Math.Max(0, -velocity.Y), most = Terminal(fall.Plane, fall.Tumbles, level);
            var air = fall.Tumbles ? default : velocity.Flat * (fall.Plane ? -0.1 : -0.6);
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
