using System;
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

        /// <summary>The hooks stay in once patched, and do nothing while there is no high water.</summary>
        internal static bool On;

        /// <summary>Who hears of an error inside a hook: the game's call must go on.</summary>
        internal static Action<Exception> Broke;

        internal static void Failed(Exception e)
        {
            if (Broke != null) Broke(e);
            else Plugin.Write.LogError($"high water: {e}");
        }

        /// <summary>For the self-test: how often the game called it.</summary>
        internal static int Count(string name) => Counts.TryGetValue(name, out int count) ? count : 0;
    }
}
