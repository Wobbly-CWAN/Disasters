using System.Collections.Generic;

namespace Disasters.Water
{
    /// <summary>Each hook says once that the game called it, so that a run shows which of them work on an edition.</summary>
    internal static class Fired
    {
        private static readonly Dictionary<string, int> Counts = new Dictionary<string, int>();

        internal static void Hook(string name)
        {
            Counts.TryGetValue(name, out int before);
            Counts[name] = before + 1;
            if (before == 0) Plugin.Write.LogInfo("high water: hook fired: " + name);
        }

        /// <summary>For the self-test: how often the game called it.</summary>
        internal static int Count(string name) => Counts.TryGetValue(name, out int count) ? count : 0;
    }
}
