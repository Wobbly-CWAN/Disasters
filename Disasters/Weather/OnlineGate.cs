using ModdingToolkit;

namespace Disasters.Weather
{
    /// <summary>Whether the weather mod may run: only in a game with nobody but this PC's own players.</summary>
    internal static class OnlineGate
    {
        /// <summary>For the self-test: stands for a friend joining.</summary>
        internal static string Forced;

        internal static bool Allows(out string reason)
        {
            reason = Forced;
            if (reason != null) return false;
            if (!Net.IsAuthority) { reason = "Only the host's game can have wild weather"; return false; }
            var players = Net.Players;
            for (int i = 0; i < players.Count; i++)
                if (!players[i].IsLocal) { reason = "Not in online games yet"; return false; }
            return true;
        }
    }
}
