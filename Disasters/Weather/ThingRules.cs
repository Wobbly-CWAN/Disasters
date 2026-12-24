using System;
using System.Collections.Generic;

namespace Disasters.Weather
{
    /// <summary>Which loose things get our water, without the game.</summary>
    internal static class ThingRules
    {
        internal const int Most = 16;
        /// <summary>Metres round each player, and over or under the surface.</summary>
        internal const float Reach = 60f;
        internal const double Window = 3;

        internal static bool Near(double y, double surface) => Math.Abs(y - surface) <= Window;

        /// <summary>The nearest of those found, one entry a thing.</summary>
        internal static void Choose(List<(float Distance, int Id)> found, HashSet<int> chosen)
        {
            found.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            chosen.Clear();
            foreach (var (_, id) in found)
                if (chosen.Count < Most) chosen.Add(id);
        }
    }
}
