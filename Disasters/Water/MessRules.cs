using System;

namespace Disasters.Water
{
    /// <summary>What is cleaned up, in the order of their turns.</summary>
    internal enum MessKind { Bits, Dirt, Debris, Wreck, Thing, Car }

    /// <summary>When and in what order what the water left is cleaned up, without the game. Every wait is divided by the
    /// clean-up's speed.</summary>
    internal static class MessRules
    {
        /// <summary>Seconds a place is dry before anything there goes, and until it goes quicker.</summary>
        internal const double Stays = 60, Late = 300;
        /// <summary>A turn, a look, dirt and paper fading in view, the same after "Stop all", and what waits after that.</summary>
        internal const double Every = 1.5, Look = 0.5, Fade = 12, StopFade = 3, StoppedAfter = 20;
        /// <summary>Asked about in one look: stains, due things, groups of bits.</summary>
        internal const int Stains = 12, Due = 12, Groups = 4;
        /// <summary>Bits this near the first go in its turn.</summary>
        internal const float Together = 8;
        /// <summary>Moves after which a thing that still isn't at home is left where it is.</summary>
        internal const int Moves = 3;
        private const float Moved = 0.3f, Upright = 0.7f;
        private const double Early = 25, Soon = 10, EarlyFor = 5, SoonFor = 1;

        /// <summary>Why a due thing stays, in the order it is asked.</summary>
        internal enum Hold { NotDry, Held, AtHome, Unloaded, Doubled, HomeNotDry, NearPlayer, InView, NotClearLong, NoRoom }

        private static readonly string[] Holds =
        {
            "not dry long enough", "held", "at home", "part not loaded", "doubled", "home not dry long enough", "near a player",
            "in view", "not clear long enough", "no room",
        };

        /// <summary>The first that holds, or null. What comes after it isn't asked.</summary>
        internal static Hold? First(Func<Hold, bool> holds)
        {
            for (var hold = Hold.NotDry; hold <= Hold.NoRoom; hold++)
                if (holds(hold)) return hold;
            return null;
        }

        internal static string Said(Hold? hold) => hold == null ? "nothing, it goes at its turn" : Holds[(int)hold.Value];

        private static readonly int[] PerTurn = { 10, 2, 1, 1, 4, 1 };

        internal static int Most(MessKind kind) => PerTurn[(int)kind];

        /// <summary>The space a kind takes for "is it seen": across, and up.</summary>
        internal static (double Radius, double Tall) Size(MessKind kind)
        {
            switch (kind)
            {
                case MessKind.Bits:
                case MessKind.Dirt: return (3, 0);
                case MessKind.Debris: return (2, 0);
                case MessKind.Thing: return (1.5, 0.5);
                default: return (3.5, 1.2);
            }
        }

        /// <summary>What a place asks before something there goes.</summary>
        internal struct Wait
        {
            internal bool May;
            /// <summary>Dirt and paper also fade out in view.</summary>
            internal bool InView;
            /// <summary>Seconds nobody has seen it, and how far off every player is.</summary>
            internal double ClearFor;
            internal float Near;
        }

        internal static Wait At(double dryFor, double speed)
        {
            if (!(dryFor >= Stays / speed)) return new Wait { Near = (float)Early };
            bool late = dryFor > Late / speed;
            return new Wait { May = true, InView = late, ClearFor = (late ? SoonFor : EarlyFor) / speed, Near = (float)(late ? Soon : Early) };
        }

        /// <summary>One look: how long it has been clear without a look that found otherwise.</summary>
        internal static void Looked(ref float clearFor, ref float clearAt, float now, bool clear)
        {
            if (!clear)
            {
                clearFor = clearAt = 0f;
                return;
            }
            if (clearAt > 0f) clearFor += now - clearAt;
            clearAt = now;
        }

        internal static bool Ready(in Wait wait, float clearFor) => wait.May && clearFor >= wait.ClearFor - 0.01;

        /// <summary>One turn: the first kind that takes something has it.</summary>
        /// <param name="take">Takes up to so many of a kind, and says how many it took.</param>
        internal static MessKind? Turn(Func<MessKind, int, int> take)
        {
            for (var kind = MessKind.Bits; kind <= MessKind.Car; kind++)
                if (take(kind, Most(kind)) > 0) return kind;
            return null;
        }

        /// <summary>A thing that belongs somewhere else: one of the world's, or a player's that is wet or toppled.</summary>
        internal static bool Displaced(bool movable, bool present, bool put, bool owned, bool dry, bool car, double up, double away) =>
            movable && present && !put && !(owned && dry && (!car || up > Upright)) && away >= Moved;

        /// <summary>A car that didn't move: true at the third time, when every due car goes at once.</summary>
        internal static bool Stuck(ref int tried, bool moved)
        {
            if (moved) { tried = 0; return false; }
            if (++tried < Moves) return false;
            tried = 0;
            return true;
        }

        /// <summary>A thing that is due home keeps its flags.</summary>
        internal static GuardRules.Give Flags(GuardRules.Give give, bool due) =>
            due && give == GuardRules.Give.Back ? GuardRules.Give.Wait : give;
    }

    /// <summary>When each metre of height was last under water.</summary>
    internal sealed class LevelClock
    {
        internal const int Heights = 240;
        private readonly double[] _at = new double[Heights];

        internal LevelClock() => Begin();

        internal double Highest { get; private set; }

        internal void Begin()
        {
            for (int i = 0; i < Heights; i++) _at[i] = double.NegativeInfinity;
            Highest = double.NegativeInfinity;
        }

        internal void Step(double level, double now)
        {
            if (level > Highest) Highest = level;
            for (int i = 0; i < Heights && i <= level; i++) _at[i] = now;
        }

        internal bool WasWet(double y) => !double.IsNegativeInfinity(_at[Metre(y)]) && y < Heights;

        /// <summary>Seconds since the water was at this height; without end for what it never reached.</summary>
        internal double DryFor(double y, double now) => y >= Heights ? double.PositiveInfinity : now - _at[Metre(y)];

        /// <summary>For the self-test: the water was last at this height at that time.</summary>
        internal void Set(double y, double at) => _at[Metre(y)] = at;

        private static int Metre(double y) => (int)Math.Max(0, Math.Min(Heights - 1, Math.Floor(y)));
    }
}
