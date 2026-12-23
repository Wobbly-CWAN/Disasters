using BepInEx.Configuration;
using ModdingToolkit;

namespace Disasters
{
    /// <summary>The per-world settings.</summary>
    internal static class Settings
    {
        internal static readonly Disasters.Frequency[] Frequencies =
            { Disasters.Frequency.Off, Disasters.Frequency.Rare, Disasters.Frequency.Sometimes, Disasters.Frequency.Often };

        internal static WorldConfigFile File { get; private set; }
        internal static WorldSetting<bool> Active { get; private set; }

        internal static WorldSetting<Frequency> Frequency { get; private set; }
        internal static WorldSetting<bool> Tornados { get; private set; }
        internal static WorldSetting<int> MostAtOnce { get; private set; }
        internal static WorldSetting<bool> Supertornados { get; private set; }

        internal static void Bind(ToolkitMod mod)
        {
            File = WorldConfig.For(mod);
            Active = File.UseActivation("Disasters on in this world");
            Frequency = File.Bind("Tornados", "Frequency", Disasters.Frequency.Sometimes,
                "How often tornados come by themselves in free roam: Rare about every hour, Sometimes every 25 minutes, Often every 10.");
            Tornados = File.Bind("Tornados", "Tornados", true, "Whether there are tornados at all.");
            Supertornados = File.Bind("Tornados", "Supertornados", true, "Whether a tornado is now and then a supertornado.");
            // A new name: worlds that saved the old range's 3 would otherwise keep it.
            MostAtOnce = File.Bind("Tornados", "MostTornados", 5, "How many tornados there can be at once.",
                new AcceptableValueRange<int>(1, 5));
            ModSettings.AddWorldPage(mod, "Disasters", page =>
            {
                page.Choice("How often by themselves", Frequency, Frequencies);
                page.Toggle("Tornados", Tornados);
                page.Toggle("Supertornados", Supertornados);
                page.Slider("Most at once", MostAtOnce, 1, 5);
            });
        }
    }
}
