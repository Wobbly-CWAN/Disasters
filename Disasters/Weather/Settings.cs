using ModdingToolkit;

namespace Disasters.Weather
{
    /// <summary>The per-world settings.</summary>
    internal static class Settings
    {
        internal static WorldConfigFile File { get; private set; }
        internal static WorldSetting<bool> Active { get; private set; }

        /// <summary>On in this world, and the player is in free roam.</summary>
        internal static bool ActiveHere => File.ActiveHere && Active.Value;

        internal static void Bind(ToolkitMod mod)
        {
            File = WorldConfig.For(mod);
            // On in every world until someone switches it off. The toolkit's own activation starts off, so this is an ordinary
            // setting under the same name: a world where it was switched off stays off.
            Active = File.Bind("Toolkit", "Active", true, "Whether Wild Weather is on in this world");
            ModSettings.AddWorldPage(mod, "Wild Weather", page =>
            {
                page.Toggle("Wild Weather on in this world", Active);
                page.Note("Off: nothing from this mod happens in this world.");
            });
        }
    }
}
