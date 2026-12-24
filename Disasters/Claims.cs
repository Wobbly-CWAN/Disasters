using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>Tells other mods what a tornado holds (the toolkit's ModPhysics claims). Whoever opens one closes it; the list
    /// here is the net under that, emptied when the storm's scope ends.</summary>
    internal static class Claims
    {
        private const string Reason = "tornado";
        private static readonly HashSet<ModClaim> All = new HashSet<ModClaim>();

        /// <summary>For the self-test: how many are open, and how many the net ever had to close.</summary>
        internal static int Count => All.Count;
        internal static int Forgotten { get; private set; }

        /// <summary>Null when the toolkit refused; the ride goes on without one.</summary>
        internal static ModClaim Open(Rigidbody body) => Keep(ModPhysics.Claim(Plugin.Instance, body, Reason));
        internal static ModClaim Open(ModPlayer player) => Keep(ModPhysics.Claim(Plugin.Instance, player, Reason));

        private static ModClaim Keep(ModClaim claim)
        {
            if (!claim.Open) return null;
            All.Add(claim);
            return claim;
        }

        /// <summary>Safe to call with none, and for one the toolkit has ended itself.</summary>
        internal static void Close(ref ModClaim claim)
        {
            if (claim == null) return;
            var ended = claim;
            claim = null;
            All.Remove(ended);
            ended.Dispose();
        }

        /// <summary>Another mod holds it. While our own claim is the older one, ours counts.</summary>
        internal static bool Foreign(Rigidbody body, out string mod)
        {
            mod = null;
            if (!ModPhysics.IsClaimed(body, out var by, out _) || ReferenceEquals(by, Plugin.Instance)) return false;
            mod = by.Info.Metadata.Name;
            return true;
        }

        /// <summary>The net: after everything was let go there should be none.</summary>
        internal static void EndAll()
        {
            if (All.Count == 0) return;
            Forgotten += All.Count;
            Plugin.Write.LogWarning($"{All.Count} claims were still open when the tornado ended");
            foreach (var claim in new List<ModClaim>(All)) claim.Dispose();
            All.Clear();
        }
    }
}
