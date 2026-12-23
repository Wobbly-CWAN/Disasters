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
        internal static WorldSetting<bool> Sirens { get; private set; }
        internal static WorldSetting<bool> DuringJobs { get; private set; }

        /// <summary>On in this world, and the player is in free roam.</summary>
        internal static bool ActiveHere => File.ActiveHere && Active.Value;

        internal static void Bind(ToolkitMod mod)
        {
            File = WorldConfig.For(mod);
            // On in every world until someone switches it off. The toolkit's own activation starts off, so this is an ordinary
            // setting under the same name: a world where it was switched off stays off.
            Active = File.Bind("Toolkit", "Active", true, "Whether Disasters is on in this world");
            // The page shows no descriptions, so each one is also a note under its row.
            const string activeHelp = "Off: nothing from this mod happens in this world.";
            const string tornadosHelp = "Off: no tornados at all, not even from the buttons.";
            const string frequencyHelp = "How often tornados come by themselves. " +
                "Rare: about every hour. Sometimes: every 25 minutes. Often: every 10. The time counts from when the last one is gone. Off: only when you summon one.";
            const string mostHelp = "How many tornados there can be together, supertornados included.";
            const string superHelp = "Huge ones: from the supertornado button, and now and then by themselves.";
            const string sirensHelp = "Air raid sirens sound while a tornado's warning lasts, then pause for 5 minutes. Off: no sirens, the warning's wind and weather still come.";
            const string jobsHelp = "On: they also come during pizza, jelly and furniture deliveries, the hospital and air rescue, taxi, races, " +
                "the fire brigade, plowing and seeding, and take vehicles and goods. Garbage, harvesting, wood cutting and building: too, but loose things stay. " +
                "All other jobs and story tasks: never. Off: none come during a job, and a summoned one takes only traffic and players.";
            Frequency = File.Bind("Tornados", "Frequency", Disasters.Frequency.Sometimes, frequencyHelp);
            Tornados = File.Bind("Tornados", "Tornados", true, tornadosHelp);
            Supertornados = File.Bind("Tornados", "Supertornados", true, superHelp);
            Sirens = File.Bind("Tornados", "AirRaidSirens", true, sirensHelp);
            DuringJobs = File.Bind("Tornados", "DuringJobs", true, jobsHelp);
            // A new name: worlds that saved the old range's 3 would otherwise keep it.
            MostAtOnce = File.Bind("Tornados", "MostTornados", 5, mostHelp, new AcceptableValueRange<int>(1, 5));
            ModSettings.AddWorldPage(mod, "Disasters", page =>
            {
                page.Toggle("Disasters on in this world", Active);
                page.Note(activeHelp);
                page.Toggle("Tornados", Tornados);
                page.Note(tornadosHelp);
                page.Choice("How often by themselves", Frequency, Frequencies);
                page.Note(frequencyHelp);
                page.Toggle("Tornados during jobs", DuringJobs);
                page.Note(jobsHelp);
                page.Slider("Most tornados at once", MostAtOnce, 1, 5);
                page.Note(mostHelp);
                page.Toggle("Supertornados", Supertornados);
                page.Note(superHelp);
                page.Toggle("Air raid sirens", Sirens);
                page.Note(sirensHelp);
            });
        }
    }
}
