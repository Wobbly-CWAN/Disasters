using System;
using System.Collections.Generic;

namespace Disasters.Water
{
    /// <summary>What high water does to townsfolk and traffic, without the game.</summary>
    internal static class WetRules
    {
        /// <summary>Metres of water over their feet: a talker stays longer.</summary>
        internal const double Under = 1, TalkerUnder = 2;
        /// <summary>Metres of water at a traffic car's place: taken when nobody sees it, or seen or not.</summary>
        internal const double CarWet = 0.5, CarDeep = 1.5;

        internal static bool Hide(double over, bool talking) => over > (talking ? TalkerUnder : Under);

        internal static bool Recycle(double depth, bool seen) => depth > CarDeep || depth > CarWet && !seen;

        /// <summary>Switches off the parts that are on, and only those.</summary>
        /// <returns>What was switched off, to be switched on again.</returns>
        internal static List<T> Off<T>(IEnumerable<T> parts, Func<T, bool> on, Action<T, bool> set)
        {
            var off = new List<T>();
            foreach (var part in parts)
            {
                if (!on(part)) continue;
                set(part, false);
                off.Add(part);
            }
            return off;
        }
    }
}
