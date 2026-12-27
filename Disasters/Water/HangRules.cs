using System;

namespace Disasters.Water
{
    /// <summary>When a thing the mod has had in its hands hangs over nothing, and when it is down again. No Unity.</summary>
    internal static class HangRules
    {
        /// <summary>This far over what is under it, it hangs: in a loaded part, and in one that isn't, where less is known.</summary>
        internal const double Gap = 1.5, FarGap = 6;
        /// <summary>Over open water in an unloaded part: the support is the sea's own level and exact.</summary>
        internal const double OverWater = 2;
        internal const double After = 2, StillSpeed = 0.3, SettledFor = 2, SettledSpeed = 1;
        internal const double LandMargin = 3, WaterMargin = 0.5, AtMost = 60, UnlockFor = 3;
        internal const int MostFalling = 16;

        internal enum End { No, Pin, Free }

        /// <summary>A boat this far over what is under it for so long, and not moving this much between two looks, is put back.
        /// </summary>
        internal const double StuckGap = 3, StuckFor = 5, StuckMoved = 0.5;

        /// <param name="taken">Someone is aboard or has it, a tornado, another mod or the traffic too.</param>
        /// <param name="moved">Metres since the last look.</param>
        internal static bool Stuck(double bottom, double support, double speed, double moved, bool taken) =>
            !taken && speed < StillSpeed && moved < StuckMoved && bottom - support > StuckGap;

        /// <summary>True once it has been stuck for <see cref="StuckFor"/> seconds without a break.</summary>
        /// <param name="since">When it was first found stuck, under 0 while it isn't.</param>
        internal static bool StuckLong(ref double since, bool stuck, double now)
        {
            if (!stuck) since = -1;
            else if (since < 0) since = now;
            return stuck && now - since >= StuckFor - 1e-9;
        }

        /// <summary>Whether it goes home, or else straight down. Only the world's own that no player has had has a home, and it
        /// is sent there once.</summary>
        internal static bool GoesHome(bool worldsOwn, bool playersOwn, bool homeLoaded, bool homeFree, bool sent) =>
            worldsOwn && !playersOwn && homeLoaded && homeFree && !sent;

        /// <summary>A freed thing that is down on the water. It stays free until the sea is flat, but it isn't falling any
        /// more. One that lies still on anything else is given back instead (<see cref="Settled"/>).</summary>
        internal static bool Floats(bool supported, bool onWater) => supported && onWater;

        /// <summary>Whether one more may be let go: only those still on their way down count.</summary>
        internal static bool Room(int kept, int afloat) => kept - afloat < MostFalling;

        /// <summary>Held still by someone else than our stop at the edge.</summary>
        internal static bool Foreign(bool kinematic, bool ours) => kinematic && !ours;

        /// <param name="boat">A boat or a sea plane.</param>
        /// <param name="stilled">Its body is kinematic, and not by our stop.</param>
        /// <param name="support">The highest thing under it.</param>
        internal static bool Hangs(bool loaded, bool boat, bool stilled, double bottom, double support, double speed, bool busy,
                                   bool onWater = false)
        {
            if (busy || speed >= StillSpeed) return false;
            if (loaded) return bottom - support > Gap;
            // A car on a bridge has no deck under it in an unloaded part: only boats are judged there.
            return boat && !stilled && bottom - support > (onWater ? OverWater : FarGap);
        }

        /// <summary>A boat of the world's own that hangs when first looked at: built that way.</summary>
        internal static bool Exhibit(bool worldsOwn, bool hangs) => worldsOwn && hangs;

        /// <summary>True once it has hung for <see cref="After"/> seconds without a break.</summary>
        internal static bool Due(ref double hung, bool hangs, double seconds)
        {
            hung = hangs ? hung + seconds : 0;
            return hung >= After - 1e-9;
        }

        /// <summary>The highest of the three; NaN is left out, and three of them give NaN.</summary>
        internal static double Highest(double a, double b, double c) => Larger(Larger(a, b), c);

        /// <summary>The water under a thing while a surge is live, NaN for none: what floated on the flat sea isn't hanging,
        /// for the drawn-back sea comes again.</summary>
        internal static double SurgeWater(double levelAt, double bed)
        {
            double y = Math.Max(GuardRules.Flat, levelAt);
            return y - bed > 0.1 ? y : double.NaN;
        }

        private static double Larger(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Max(a, b);

        /// <summary>Where a thing falling over an unloaded part is stopped.</summary>
        internal static double Rest(double ground, double roof, double water) =>
            Highest(ground + LandMargin, roof + LandMargin, water + WaterMargin);

        /// <summary>Whether a falling thing is given back: freed where it rests, or pinned by the game where it is.</summary>
        /// <param name="supported">Within <see cref="Gap"/> of what is under it.</param>
        /// <param name="falling">Seconds since it was let go.</param>
        /// <param name="seaMoves">The sea isn't flat yet.</param>
        /// <param name="onWater">Water is what is under it.</param>
        internal static End Settled(bool loaded, double bottom, double rest, bool supported, ref double calm, double speed,
                                    double seconds, double falling, bool seaMoves, bool onWater)
        {
            // Nothing is pinned on NaN.
            if (!loaded) return bottom <= rest ? End.Pin : End.No;
            calm = supported && speed < SettledSpeed ? calm + seconds : 0;
            // A boat we freed stays free until the sea is flat again, or the game would pin it and the sea go on without it.
            if (onWater && seaMoves) return End.No;
            return calm >= SettledFor - 1e-9 || falling >= AtMost ? End.Free : End.No;
        }
    }
}
