using System;

namespace Disasters
{
    /// <summary>The world's walls, and how to keep what a tornado moves inside them.</summary>
    internal static class Borders
    {
        internal const double GameWalls = 1495;
        /// <summary>Nothing is carried or thrown nearer to a wall than this.</summary>
        private const double Clear = 20;

        /// <summary>From the middle to the walls' inner faces. Another mod can have moved them (<see cref="Walls"/>).</summary>
        internal static double At = GameWalls;

        /// <summary>From the middle to where a tornado stops carrying things outward.</summary>
        internal static double Line => At - Clear;

        private static double Far(V3 p) => Math.Max(Math.Abs(p.X), Math.Abs(p.Z));

        /// <summary>Behind a wall: nothing moves what is there, or it would be pressed against the wall from outside.</summary>
        internal static bool Outside(V3 p) => Far(p) > At;

        /// <summary>The tornado itself is on its way out: it lets go of all it has, and takes nothing more.</summary>
        internal static bool Leaving(Twister t) => Far(t.Foot) > Line;

        /// <summary>An acceleration that lets nothing cross the line: what comes near it is slowed, and slides along it.
        /// Farther in it changes nothing.</summary>
        internal static V3 Hold(V3 at, V3 velocity, V3 acceleration)
        {
            if (Outside(at)) return acceleration;
            return new V3(Hold(at.X, velocity.X, acceleration.X), acceleration.Y, Hold(at.Z, velocity.Z, acceleration.Z));
        }

        private const double Slowing = 0.8, Firm = 6, Hardest = 80;

        private static double Hold(double at, double speed, double push)
        {
            double side = at < 0 ? -1 : 1, room = Line - Math.Abs(at);
            double allowed = Math.Max(-4, room * Slowing);
            double most = Math.Max(-Hardest, (allowed - speed * side) * Firm);
            return push * side > most ? most * side : push;
        }

        /// <summary>A drift or a pull without what points outward, close to a wall.</summary>
        internal static V3 Inward(V3 at, V3 push, double within = 0)
        {
            if (Line - Math.Abs(at.X) < within && push.X * at.X > 0) push.X = 0;
            if (Line - Math.Abs(at.Z) < within && push.Z * at.Z > 0) push.Z = 0;
            return push;
        }

        /// <summary><paramref name="thrown"/> changed as little as it takes to come down inside the line.</summary>
        /// <param name="fall">Seconds in the air.</param>
        internal static V3 Keep(V3 from, V3 velocity, V3 thrown, double fall)
        {
            if (fall <= 0 || Outside(from)) return thrown;
            thrown.X = Keep(from.X, velocity.X, thrown.X, fall);
            thrown.Z = Keep(from.Z, velocity.Z, thrown.Z, fall);
            return thrown;
        }

        private static double Keep(double from, double speed, double thrown, double fall)
        {
            double lands = from + (speed + thrown) * fall, line = Math.Max(Line, 0);
            return Math.Abs(lands) <= line ? thrown : (Math.Sign(lands) * line - from) / fall - speed;
        }
    }
}
