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
            // The page shows no descriptions, so each one is also a note under its row.
            const string activeHelp = "Nothing from this mod happens in this world until this is on.";
            const string tornadosHelp = "Off: no tornados at all, not even from the buttons.";
            const string frequencyHelp = "How often tornados come by themselves in free roam, never during a job. " +
                "Rare: about every hour. Sometimes: every 25 minutes. Often: every 10. Off: only when you summon one.";
            const string mostHelp = "How many tornados there can be together. A supertornado always comes alone.";
            const string superHelp = "Huge ones: from the supertornado button, and now and then by themselves.";
            Frequency = File.Bind("Tornados", "Frequency", Disasters.Frequency.Sometimes, frequencyHelp);
            Tornados = File.Bind("Tornados", "Tornados", true, tornadosHelp);
            Supertornados = File.Bind("Tornados", "Supertornados", true, superHelp);
            // A new name: worlds that saved the old range's 3 would otherwise keep it.
            MostAtOnce = File.Bind("Tornados", "MostTornados", 5, mostHelp, new AcceptableValueRange<int>(1, 5));
            ModSettings.AddWorldPage(mod, "Disasters", page =>
            {
                page.Note(activeHelp);
                page.Toggle("Tornados", Tornados);
                page.Note(tornadosHelp);
                page.Choice("How often by themselves", Frequency, Frequencies);
                page.Note(frequencyHelp);
                page.Slider("Most tornados at once", MostAtOnce, 1, 5);
                page.Note(mostHelp);
                page.Toggle("Supertornados", Supertornados);
                page.Note(superHelp);
            });
        }
    }
}
