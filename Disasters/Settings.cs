using BepInEx.Configuration;
using Disasters.Flood;
using ModdingToolkit;

namespace Disasters
{
    internal enum FloatingThings { Normal, Few, None }

    /// <summary>The per-world settings.</summary>
    internal static class Settings
    {
        internal static readonly Disasters.Frequency[] Frequencies =
            { Disasters.Frequency.Off, Disasters.Frequency.Rare, Disasters.Frequency.Sometimes, Disasters.Frequency.Often };

        private static readonly Disasters.Flood.FloodSize[] FloodSizes =
            { Disasters.Flood.FloodSize.Random, Disasters.Flood.FloodSize.Small, Disasters.Flood.FloodSize.Medium, Disasters.Flood.FloodSize.Big };

        private static readonly FloatingThings[] FloatingChoices = { FloatingThings.Normal, FloatingThings.Few, FloatingThings.None };

        private static readonly int[] SwimTimes = { 20, 40, 60, 90, 120, 0 };

        internal static WorldConfigFile File { get; private set; }
        internal static WorldSetting<bool> Active { get; private set; }

        internal static WorldSetting<Frequency> Frequency { get; private set; }
        internal static WorldSetting<bool> Tornados { get; private set; }
        internal static WorldSetting<int> MostAtOnce { get; private set; }
        internal static WorldSetting<bool> Supertornados { get; private set; }
        internal static WorldSetting<bool> Sirens { get; private set; }
        internal static WorldSetting<bool> DuringJobs { get; private set; }

        internal static WorldSetting<bool> Floods { get; private set; }
        internal static WorldSetting<FloodSize> FloodSize { get; private set; }
        internal static WorldSetting<float> FloodLength { get; private set; }
        /// <summary>Seconds of swimming in a flood before one tires; 0 is never.</summary>
        internal static WorldSetting<int> FloodSwim { get; private set; }

        internal static WorldSetting<FloatingThings> Floating { get; private set; }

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
            const string sirensHelp = "Air raid sirens sound while a disaster's warning lasts, then pause for 5 minutes. Off: no sirens, the warning's wind and weather still come.";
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
            const string floodsHelp = "Off: no floods at all, not even from the button.";
            const string sizeHelp = "Small: over your head in the city's streets. Medium: over its first floors. Big: up to the farm. " +
                "The village lies lower and goes under in all of them. Random: mostly small.";
            const string lengthHelp = "1 is about 12 minutes from the sirens to dry land.";
            const string swimHelp = "How long you can swim before you tire. Holding on to something or standing rests you.";
            const string floatingHelp = "Cars, crates and other things that float in a flood. Fewer is lighter on a slow PC.";
            Floating = File.Bind("Flood", "FloatingThings", FloatingThings.Normal, floatingHelp);
            Floods = File.Bind("Flood", "Floods", true, floodsHelp);
            FloodSize = File.Bind("Flood", "Size", Disasters.Flood.FloodSize.Random, sizeHelp);
            // A new name: worlds that saved a length for the old times would otherwise keep it.
            FloodLength = File.Bind("Flood", "Duration", 1f, lengthHelp, new AcceptableValueRange<float>(0.5f, 2f));
            FloodSwim = File.Bind("Flood", "Swim", 40, swimHelp);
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
                page.Header("Flood");
                page.Toggle("Floods", Floods);
                page.Note(floodsHelp);
                page.Choice("Flood size", FloodSize, FloodSizes);
                page.Note(sizeHelp);
                page.Slider("Flood length", FloodLength, 0.5f, 2f);
                page.Note(lengthHelp);
                page.Choice("Swimming in a flood", FloodSwim, SwimTimes, s => s == 0 ? "Never tired" : s + " s");
                page.Note(swimHelp);
                page.Choice("Floating things", Floating, FloatingChoices);
                page.Note(floatingHelp);
            });
        }
    }
}
