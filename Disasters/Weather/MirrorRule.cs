namespace Disasters.Weather
{
    /// <summary>When the sea's mirror picture can't be used: over high waves our picture of the sea shows none of it, and over
    /// a raised sea it mirrors at the flat level. Without the game.</summary>
    internal static class MirrorRule
    {
        private const double Waves = 1.5, Level = 7.5, Gap = 0.05;

        /// <param name="off">It is off now: it comes back only a little further down, so it can't flicker.</param>
        /// <param name="active">The mod is on in this world; where it isn't, the player's setting holds.</param>
        internal static bool Off(bool off, bool active, bool waves, double height, bool raised, double level)
        {
            double gap = off ? Gap : 0;
            return active && (waves && height >= Waves - gap || raised && level > Level - gap);
        }
    }
}
