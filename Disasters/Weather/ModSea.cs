using ModdingToolkit;

namespace Disasters.Weather
{
    /// <summary>All that the rest of the mod asks of the weather. Only what is used today.</summary>
    internal static class ModSea
    {
        /// <summary>The storm sea's group on the mod's "All worlds" page.</summary>
        internal static void Page(SettingsPage page) => TuningConfig.Page(page);

        /// <summary>Another wind is blowing, 0 to 1: the storm's gives way. Every frame while it does.</summary>
        internal static void OtherWind(float share) => StormSound.OtherWind(share);

        /// <summary>The water's height in the world at a place and at a <c>Time.fixedTime</c>, as the boats have it; the
        /// game's flat level where there are no waves.</summary>
        internal static double Height(double x, double z, double t) => Sea.Met(x, z, t, Sea.Waves);
    }
}
