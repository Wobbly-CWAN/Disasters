using System;
using System.Collections.Generic;

namespace Disasters.Water
{
    /// <summary>The order in which a world is put back after high water, without the game. Each step is tried until it says
    /// it is done; one that fails is told of and passed by, so the ones after it still run.</summary>
    internal sealed class PutBackRules
    {
        internal enum Step
        {
            /// <summary>The level at 6.5.</summary>
            Flat,
            /// <summary>Moved things back to their places, out of view.</summary>
            MoveBack,
            /// <summary>What lies under 6.5 moved now, seen or not.</summary>
            MoveSunk,
            /// <summary>Two physics steps, so that the exits arrive.</summary>
            Exits,
            /// <summary>Flags back to their old values.</summary>
            Flags,
            DryPlaces,
            /// <summary>The hooks quiet.</summary>
            Over,
        }

        private const int ExitSteps = 2;

        private readonly Func<Step, bool> _take;
        private readonly Action<Step, Exception> _failed;
        private int _waited;

        /// <param name="take">Does a step's work; false to be asked again in the next physics step. Not asked about
        /// <see cref="Step.Exits"/>.</param>
        internal PutBackRules(Func<Step, bool> take, Action<Step, Exception> failed)
        {
            _take = take;
            _failed = failed;
        }

        internal Step Now { get; private set; }
        internal bool Done { get; private set; }

        /// <summary>Once a physics step; harmless once done.</summary>
        internal void Run()
        {
            while (!Done)
            {
                bool over;
                if (Now == Step.Exits) over = _waited++ >= ExitSteps;
                else
                {
                    try { over = _take(Now); }
                    catch (Exception e)
                    {
                        _failed(Now, e);
                        over = true;
                    }
                }
                if (!over) return;
                if (Now == Step.Over) Done = true;
                else Now++;
            }
        }

        /// <summary>The action on each, last first so that it may take its own out; one that fails is told of and passed by.
        /// </summary>
        internal static void Each<T>(IList<T> list, Action<T> action, Action<T, Exception> failed)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (i >= list.Count) continue;
                var item = list[i];
                try { action(item); }
                catch (Exception e) { failed(item, e); }
            }
        }

        /// <summary>Metres a second of <see cref="Eased"/> over so many seconds: under 0, and 0 outside 0 to 1.</summary>
        internal static double EasedSpeed(double from, double share, double over) =>
            share <= 0 || share >= 1 ? 0 : (GuardRules.Flat - from) * 6 * share * (1 - share) / over;

        /// <summary>The level a share (0 to 1) of the way from where it was down to the flat sea, eased at both ends.</summary>
        internal static double Eased(double from, double share)
        {
            double s = share < 0 ? 0 : share > 1 ? 1 : share;
            return s >= 1 ? GuardRules.Flat : from + (GuardRules.Flat - from) * s * s * (3 - 2 * s);
        }
    }
}
