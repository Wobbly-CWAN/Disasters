using ModdingToolkit;

namespace Disasters.Weather
{
    /// <summary>All that the rest of the mod asks of the weather. Only what is used today.</summary>
    internal static class ModSea
    {
        /// <summary>The storm sea's group on the mod's "All worlds" page.</summary>
        internal static void Page(SettingsPage page) => TuningConfig.Page(page);
    }
}
