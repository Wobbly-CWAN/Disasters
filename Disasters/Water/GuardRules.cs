using System;
using System.Globalization;

namespace Disasters.Water
{
    /// <summary>What the guard does with a thing in the raised sea, from facts alone. Without the game.</summary>
    internal static class GuardRules
    {
        /// <summary>Left to the game; kept from being deleted; kept, and may be moved (back to its place).</summary>
        internal enum Care { Left, Guarded, Movable }

        /// <summary>What to do with a remembered thing now.</summary>
        [Flags]
        internal enum Todo
        {
            Nothing = 0,
            /// <summary>Hold it where it is: the loaded part of the world ends beside it.</summary>
            Stop = 1,
            /// <summary>The game's own switch for "keep it" on: it isn't deleted out of the loaded part.</summary>
            Hold = 2,
            /// <summary>Loaded for a while where it was, and not there.</summary>
            Lost = 4,
        }

        /// <summary>The game's sea level.</summary>
        internal const double Flat = 6.5;
        /// <summary>The game deletes a car from this deep.</summary>
        internal const float CarGoes = 3f;
        /// <summary>A floating thing this near an unloaded chunk stops.</summary>
        internal const double Edge = 10;
        /// <summary>Loaded this long without it, a thing is lost.</summary>
        internal const double LostAfter = 10;
        /// <summary>Two places this close are the same start.</summary>
        internal const double Same = 0.15;

        /// <summary>What is kept of a thing's story, whatever object it is at the moment.</summary>
        internal sealed class Kept
        {
            /// <summary>A player's: their own, or held or driven since the start.</summary>
            internal bool Owned;
            internal bool Stopped, Away, Lost;
            internal double Missing;
        }

        /// <param name="sunk">The game was already deleting it when the high water began.</param>
        /// <param name="y">Its height.</param>
        /// <param name="verdict">What the tornado's rules make of it.</param>
        /// <param name="jobs">A job owns it.</param>
        internal static Care Sort(bool sunk, double y, Verdict verdict, bool jobs)
        {
            if (sunk || verdict == Verdict.Player || verdict == Verdict.Traffic) return Care.Left;
            // Below the flat level but not being deleted, as a car with its wheels in the surf: kept, and never moved by a view.
            if (jobs || y < Flat) return Care.Guarded;
            // A vehicle someone sits in as it goes under is still a car: left low in the sea it would vanish at the end.
            return verdict == Verdict.Prop || verdict == Verdict.Car || verdict == Verdict.Driven ? Care.Movable : Care.Guarded;
        }

        /// <summary>The same thing again after a load: by scene, path and start place, never by an instance id.</summary>
        internal static string Key(string scene, string path, double x, double y, double z) =>
            string.Format(CultureInfo.InvariantCulture, "{0}/{1}@{2:F1},{3:F1},{4:F1}", scene, path, x, y, z);

        /// <param name="loaded">Whether the chunk of a place (x, z) is loaded.</param>
        internal static bool AtEdge(double x, double z, Func<double, double, bool> loaded) =>
            !loaded(x + Edge, z) || !loaded(x - Edge, z) || !loaded(x, z + Edge) || !loaded(x, z - Edge);

        /// <summary>One look at a remembered thing.</summary>
        /// <param name="present">There is an object for it.</param>
        /// <param name="chunkLoaded">The chunk where it was last is loaded.</param>
        /// <param name="held">Someone holds it or sits in it.</param>
        /// <param name="seconds">Since the last look.</param>
        /// <param name="touched">A player has had it in their hands at some time.</param>
        internal static Todo Look(Kept kept, bool present, bool chunkLoaded, bool asleep, bool atEdge, bool held, double seconds,
                                  bool touched = false)
        {
            if (!present)
            {
                // Unloading isn't losing: it comes back with its chunk.
                kept.Away = !chunkLoaded;
                if (kept.Away) kept.Missing = 0;
                else kept.Missing += seconds;
                if (kept.Missing < LostAfter || kept.Lost) return Todo.Nothing;
                kept.Lost = true;
                return Todo.Lost;
            }
            kept.Away = kept.Lost = false;
            kept.Missing = 0;
            if (held || touched) kept.Owned = true;
            var todo = Todo.Nothing;
            if (!asleep && atEdge)
            {
                kept.Stopped = true;
                todo |= Todo.Stop;
            }
            // A player's own is never left with the delete switch on: the game turns it on again when a driver leaves.
            if (kept.Owned) todo |= Todo.Hold;
            return todo;
        }
    }
}
