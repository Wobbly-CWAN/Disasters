using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>The one storm that tornados and a flood share, without the game.</summary>
    internal static class StormShare
    {
        /// <summary>A flood wants it, or a tornado that isn't stopped and isn't yet past the point where it lifts anything.
        /// </summary>
        internal static bool Wanted(IEnumerable<VortexEntry> tornados, double now, bool flood)
        {
            if (flood) return true;
            foreach (var e in tornados)
                if (!e.EndedAt.HasValue && e.Age(now) < FlyingPlan.BreakAge(e.Plan)) return true;
            return false;
        }

        /// <summary>Seconds until the last of them is done with it.</summary>
        /// <param name="flood">Seconds the flood still wants it; 0 without one.</param>
        internal static double Needed(IEnumerable<VortexEntry> tornados, double now, double flood)
        {
            double latest = now;
            foreach (var e in tornados)
                if (!e.EndedAt.HasValue) latest = Math.Max(latest, e.Born + e.Plan.Buildup + e.Plan.Life);
            return Math.Max(latest - now, flood);
        }
    }

    /// <summary>A flood's storm that was taken away, as by sleeping, is asked for again: a few seconds later, and only so
    /// many times.</summary>
    internal struct StormAgain
    {
        internal const int Times = 3;
        internal const double Delay = 5;

        private int _asked;
        private double _at;
        private bool _waiting;

        internal void Lost(double now)
        {
            if (_asked >= Times) return;
            _at = now + Delay;
            _waiting = true;
        }

        /// <summary>True once when it is time to ask.</summary>
        internal bool Due(double now)
        {
            if (!_waiting || now < _at) return false;
            _waiting = false;
            _asked++;
            return true;
        }
    }
}
