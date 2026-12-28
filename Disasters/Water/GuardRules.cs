using System;
using System.Collections.Generic;
using System.Globalization;

namespace Disasters.Water
{
    /// <summary>What the guard does with a thing in the raised sea, from facts alone. Without the game.</summary>
    internal static class GuardRules
    {
        /// <summary>The ground a car takes: middle, flat unit way forward, half its length and width.</summary>
        internal struct Lot { internal double X, Y, Z, Fx, Fz, Long, Wide; }

        /// <summary>Each side of a car's ground is this much larger, and one this far up or down is another floor's.</summary>
        private const double Room = 0.1, Floor = 3, Between = 0.6;

        /// <summary>Two turned rectangles on the ground share a place: none of their four ways parts them.</summary>
        internal static bool Meets(in Lot a, in Lot b)
        {
            if (Math.Abs(a.Y - b.Y) > Floor) return false;
            return !Parts(a, b, a.Fx, a.Fz) && !Parts(a, b, a.Fz, -a.Fx) && !Parts(a, b, b.Fx, b.Fz) && !Parts(a, b, b.Fz, -b.Fx);
        }

        private static bool Parts(in Lot a, in Lot b, double x, double z) =>
            Math.Abs((b.X - a.X) * x + (b.Z - a.Z) * z) > Reaches(a, x, z) + Reaches(b, x, z);

        private static double Reaches(in Lot one, double x, double z) =>
            (one.Long + Room) * Math.Abs(one.Fx * x + one.Fz * z) + (one.Wide + Room) * Math.Abs(one.Fz * x - one.Fx * z);

        /// <summary>A place beside a car's own, 0 to 7: right, left, ahead, behind by its own size and a gap, then twice as far.
        /// </summary>
        internal static Lot Beside(in Lot home, int i)
        {
            int way = i % 4;
            double far = (i / 4 + 1) * (2 * (way < 2 ? home.Wide : home.Long) + Between) * (way % 2 == 0 ? 1 : -1);
            var at = home;
            at.X += (way < 2 ? home.Fz : home.Fx) * far;
            at.Z += (way < 2 ? -home.Fx : home.Fz) * far;
            return at;
        }

        /// <summary>A lot clear of all the others.</summary>
        internal static bool Free(in Lot lot, IReadOnlyList<Lot> taken)
        {
            for (int i = 0; i < taken.Count; i++)
                if (Meets(lot, taken[i])) return false;
            return true;
        }

        /// <summary>Where a car under water may be put, in the order they are tried: its spot and the eight places beside it, then
        /// the same at each bus stop over the flat sea, the nearest first.</summary>
        internal static IEnumerable<(Lot Lot, Berth Kind)> Berths(Lot home)
        {
            yield return (home, Berth.Home);
            for (int i = 0; i < 8; i++) yield return (Beside(home, i), Berth.BesideHome);
            var stops = new List<SafeGround.Stop>();
            foreach (var stop in SafeGround.Stops)
                if (stop.Y > Flat) stops.Add(stop);
            double Away(SafeGround.Stop s) => (s.X - home.X) * (s.X - home.X) + (s.Z - home.Z) * (s.Z - home.Z);
            stops.Sort((a, b) => Away(a).CompareTo(Away(b)));
            foreach (var stop in stops)
            {
                var at = home;
                at.X = stop.X;
                at.Y = stop.Y + Over;
                at.Z = stop.Z;
                yield return (at, Berth.Stop);
                for (int i = 0; i < 8; i++) yield return (Beside(at, i), Berth.BesideStop);
            }
        }

        internal enum Berth { Home, BesideHome, Stop, BesideStop }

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

        /// <summary>What to do with a thing that still has its flags on after the high water: nothing yet, move it to a place where
        /// it can stay, or give them back.</summary>
        internal enum Give { Wait, Place, Back }

        /// <summary>Why a remembered thing isn't there.</summary>
        internal enum Why { Comes, Used, Left, Lost }

        /// <param name="spawned">No scene file brings it back.</param>
        /// <param name="off">A loose thing the game had switched off before it went: smashed, sold, delivered.</param>
        /// <param name="placeLoaded">The chunk where it was last seen was loaded when it was first missed.</param>
        /// <param name="kept">Its keep switch was on.</param>
        internal static Why Missing(bool spawned, bool sceneLoaded, bool off, bool placeLoaded, bool kept)
        {
            // A scene's thing comes back unless it is gone from a place that is there and stays.
            if (!spawned && (!sceneLoaded || !placeLoaded)) return Why.Comes;
            if (off) return Why.Used;
            if (!spawned) return Why.Comes;
            return kept || placeLoaded ? Why.Lost : Why.Left;
        }

        /// <summary>A thing that isn't there is no loss: switched off and still there, or gone with what it was a part of.
        /// </summary>
        internal static bool Excused(bool exists, bool rides, bool carrierThere) => exists || rides && !carrierThere;

        /// <summary>Under this a thing isn't safe: the game deletes a car from <see cref="CarGoes"/> down.</summary>
        internal static double Low(bool car) => car ? Flat - 2.5 : Flat;

        /// <summary>A moved thing is set this far over the ground or the stop.</summary>
        private const double Over = 0.5;

        /// <param name="loaded">Its chunk is loaded.</param>
        /// <param name="calm">Seconds under 0.5 m/s, or asleep.</param>
        internal static Give Ready(bool loaded, bool held, bool boat, bool car, double y, double calm)
        {
            if (!loaded) return Give.Wait;
            if (boat) return Give.Back;
            if (y < Low(car)) return held ? Give.Wait : Give.Place;
            return held || calm >= 1 ? Give.Back : Give.Wait;
        }

        /// <summary>Where a thing is put back to: where it was first seen if it stood there, else on the ground under that,
        /// else by the bus stop. Never under <see cref="Low"/>.</summary>
        /// <param name="ground">The ground's height under the start; null for none.</param>
        /// <param name="stop">The stop <see cref="NearStop"/> gives for the start.</param>
        internal static SafeGround.Stop Spot(bool car, SafeGround.Stop start, bool stood, double? ground, SafeGround.Stop stop,
                                             bool pooled = false)
        {
            // A bumper boat's home is in its pool, whatever lies under it.
            if (pooled) return start;
            if (stood && start.Y >= Low(car)) return start;
            if (ground >= Low(car)) return new SafeGround.Stop(start.X, ground.Value + Over, start.Z);
            return new SafeGround.Stop(stop.X, stop.Y + Over, stop.Z);
        }

        /// <summary>The bus stop for what was first seen with nothing under it: the nearest over the flat sea, however low. A
        /// thing needs no height to spare, unlike a player in a flood.</summary>
        internal static SafeGround.Stop NearStop(double x, double z)
        {
            int best = 0;
            double nearest = double.MaxValue;
            for (int i = 0; i < SafeGround.Stops.Length; i++)
            {
                var stop = SafeGround.Stops[i];
                double dx = stop.X - x, dz = stop.Z - z, away = dx * dx + dz * dz;
                if (stop.Y > Flat && away < nearest) { nearest = away; best = i; }
            }
            return SafeGround.Stops[best];
        }

        /// <summary>The height a boat held up with its chunk is set down to before it is let go, so that it doesn't drop into
        /// view: just over the flat sea or the ground. It stays where it is if it is about there already.</summary>
        internal static double Down(double y, double ground)
        {
            double low = Math.Max(Flat, ground) + 1;
            return y > low + 1 ? low : y;
        }

        /// <summary>A scene is being taken apart: the game destroys one root object a frame and unloads it only after the last,
        /// and calls it loaded all that time.</summary>
        /// <param name="before">Its roots at the last look; under 0 for no look yet.</param>
        internal static bool Leaving(int before, int now) => now == 0 || before >= 0 && now < before;

        /// <summary>A car the sea looks after keeps at least this much health: two of the game's hardest hits.</summary>
        internal const short Least = 21;

        internal static short Unburnt(short health) => health < Least ? Least : health;

        /// <summary>Under this a thing that is nobody's has fallen through the world.</summary>
        internal const double Fallen = -100;

        /// <summary>The game's sea level.</summary>
        internal const double Flat = 6.5;

        /// <summary>Whether a surge's water has a thing: the game's own tile isn't up there to meet it.</summary>
        /// <param name="water">Metres of water over the ground there.</param>
        internal static bool UnderSurge(double water, double level, double y) => water > 0.3 && level > y;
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
            /// <summary>A tornado has had it.</summary>
            internal bool Thrown;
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

        /// <summary>Which of <paramref name="count"/> remembered things to look at in this physics step, so that all are looked
        /// at in turn within half a second.</summary>
        /// <param name="index">The next one, as the last step left it.</param>
        internal static int Slice(int count, int index, out int take)
        {
            int from = index >= 0 && index < count ? index : 0;
            take = Math.Min(count / 25 + 1, count - from);
            return from;
        }

        /// <summary>Which of the missing things with this scene and path a new object is: the one that started where it is, else,
        /// with <paramref name="nearest"/>, the one that started nearest: seen first after it had drifted, so this is its home.
        /// -1 for none.</summary>
        /// <param name="away">How far the start of one is from the new object.</param>
        internal static int Match(int count, Func<int, double> away, bool nearest, out bool there)
        {
            int best = -1;
            double least = double.MaxValue;
            for (int i = 0; i < count; i++)
            {
                double far = away(i);
                if (far < least) { least = far; best = i; }
            }
            there = best >= 0 && least < Same;
            return there || nearest ? best : -1;
        }

        /// <summary>The last part of each scene and path: the names an object must have to be a missing thing.</summary>
        internal static HashSet<string> Names(IEnumerable<string> homes)
        {
            var names = new HashSet<string>();
            foreach (var home in homes) names.Add(home.Substring(home.LastIndexOf('/') + 1));
            return names;
        }

        /// <summary>The same thing again after a load: by scene, path and start place, never by an instance id.</summary>
        internal static string Key(string scene, string path, double x, double y, double z) =>
            string.Format(CultureInfo.InvariantCulture, "{0}/{1}@{2:F1},{3:F1},{4:F1}", scene, path, x, y, z);

        /// <param name="loaded">Whether the chunk of a place (x, z) is loaded.</param>
        internal static bool AtEdge(double x, double z, Func<double, double, bool> loaded) =>
            !loaded(x + Edge, z) || !loaded(x - Edge, z) || !loaded(x, z + Edge) || !loaded(x, z - Edge);

        /// <summary>One look at a remembered thing.</summary>
        /// <param name="present">There is an object for it.</param>
        /// <param name="sceneLoaded">Its scene is loaded: its chunk or building is there, not only asked for.</param>
        /// <param name="held">Someone holds it or sits in it, or a tornado has it.</param>
        /// <param name="seconds">Since the last look.</param>
        /// <param name="touched">A player has had it in their hands at some time.</param>
        /// <param name="strayed">It is in another chunk than it started in.</param>
        /// <param name="carried">It is a tornado's hold and nobody's hands.</param>
        /// <param name="airborne"><see cref="Hanging"/> is letting it fall.</param>
        internal static Todo Look(Kept kept, bool present, bool sceneLoaded, bool asleep, bool atEdge, bool held, double seconds,
                                  bool touched = false, bool strayed = false,
                                  bool carried = false, bool airborne = false)
        {
            if (!present)
            {
                // Unloading isn't losing: it comes back with its chunk.
                kept.Away = !sceneLoaded;
                if (kept.Away) kept.Missing = 0;
                else kept.Missing += seconds;
                if (kept.Missing < LostAfter || kept.Lost) return Todo.Nothing;
                kept.Lost = true;
                return Todo.Lost;
            }
            kept.Away = kept.Lost = false;
            kept.Missing = 0;
            if (held && !carried || touched) kept.Owned = true;
            if (carried) kept.Thrown = true;
            var todo = Todo.Nothing;
            // What falls out of the air isn't stopped at the edge.
            if (!asleep && atEdge && !airborne)
            {
                kept.Stopped = true;
                todo |= Todo.Stop;
            }
            // A player's own is never left with the delete switch on: the game turns it on again when a driver leaves.
            // One that crossed into another chunk is a copy there, gone for good if that one unloads.
            if (kept.Owned || kept.Thrown || strayed) todo |= Todo.Hold;
            return todo;
        }
    }
}
