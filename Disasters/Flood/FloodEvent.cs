using ModdingToolkit;
using UnityEngine;

namespace Disasters.Flood
{
    /// <summary>The flood on the game's side. Nothing starts one yet.</summary>
    internal static class FloodEvent
    {
        internal static bool Live => false;
        internal static bool StormWanted => false;
        internal static bool Warned => false;
        internal static double WarningLevel => 0;
        /// <summary>Seconds it still wants the storm.</summary>
        internal static double StormNeeded => 0;
        /// <summary>Its warning has the sirens, and from where they start.</summary>
        internal static bool Siren => false;
        internal static Vector3 From => Vector3.zero;

        internal static string Refusal(ModPlayer presser) => null;
        internal static void Stop(FloodStop why) { }
        internal static void StormLost() { }
        internal static void Tick() { }
        internal static string Debug() => "flood: none";
    }
}
