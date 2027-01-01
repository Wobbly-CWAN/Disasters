using BepInEx.Configuration;
using Disasters.Flood;
using ModdingToolkit;

namespace Disasters
{
    internal enum FloatingThings { Normal, Few, None }

    /// <summary>The per-world settings.</summary>
    internal static class Settings
    {
        private static readonly Pace[] Paces = { Pace.Off, Pace.VeryRare, Pace.Rare, Pace.Sometimes, Pace.Often, Pace.VeryOften };

        private static readonly Disasters.Flood.FloodSize[] FloodSizes =
            { Disasters.Flood.FloodSize.Random, Disasters.Flood.FloodSize.Beach, Disasters.Flood.FloodSize.Medium, Disasters.Flood.FloodSize.Big };

        private static readonly FloatingThings[] FloatingChoices = { FloatingThings.Normal, FloatingThings.Few, FloatingThings.None };

        private static readonly int[] SwimTimes = { 20, 40, 60, 90, 120, 0 };

        internal static WorldConfigFile File { get; private set; }
        internal static WorldSetting<bool> Active { get; private set; }

        /// <summary>How often disasters come by themselves, all kinds together.</summary>
        internal static WorldSetting<Pace> HowOften { get; private set; }
        internal static WorldSetting<float> ChanceTornado { get; private set; }
        internal static WorldSetting<float> ChanceSupertornado { get; private set; }
        internal static WorldSetting<float> ChanceFlood { get; private set; }
        internal static WorldSetting<float> ChanceTsunami { get; private set; }
        /// <summary>Tsunamis that come by themselves have been looked at for this world.</summary>
        internal static WorldSetting<bool> TsunamiCarried { get; private set; }
        /// <summary>The setting from before <see cref="HowOften"/>. It keeps its value, so an older version finds it again.</summary>
        internal static WorldSetting<Frequency> Old { get; private set; }
        /// <summary><see cref="Old"/> has been carried over into <see cref="HowOften"/>.</summary>
        internal static WorldSetting<bool> Carried { get; private set; }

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

        internal static WorldSetting<bool> Tsunamis { get; private set; }

        /// <summary>On in this world, and the player is in free roam.</summary>
        internal static bool ActiveHere => File.ActiveHere && Active.Value;
        /// <summary>Why a game mode keeps it off, or null.</summary>
        internal static string WhyOff => ModGameMode.WhyOff("disasters");

        internal static void Bind(ToolkitMod mod)
        {
            File = WorldConfig.For(mod);
            File.StepBackInGameModes("disasters");
            // On in every world until someone switches it off. The toolkit's own activation starts off, so this is an ordinary
            // setting under the same name: a world where it was switched off stays off.
            Active = File.Bind("Toolkit", "Active", true, "Whether Disasters is on in this world");
            // The page shows no descriptions, so each one is also a note under its row.
            const string activeHelp = "Off: nothing from this mod happens in this world.";
            const string tornadosHelp = "Off: no tornados at all, not even from the buttons.";
            const string howOftenHelp = "Average play time from the start of one disaster to the next. Very often: 15 to 20 minutes. " +
                "Often: 45 minutes. Sometimes: 2 hours. Rare: 8 hours. Very rare: 36 hours. The real time is random. Off: only when you summon one.";
            const string chanceHelp = "A higher number comes up more often than a lower one. 0: never by itself, but its button still works. " +
                "These don't change how often disasters come.";
            const string mostHelp = "How many tornados there can be together, supertornados included.";
            const string superHelp = "Huge ones: from the supertornado button, and now and then by themselves.";
            const string sirensHelp = "Air raid sirens sound while a disaster's warning lasts, then pause for 5 minutes. Off: no sirens, the warning's wind and weather still come.";
            const string jobsHelp = "On: they also come during pizza, jelly and furniture deliveries, the hospital and air rescue, taxi, races, " +
                "the fire brigade, plowing and seeding, and take vehicles and goods. Garbage, harvesting, wood cutting and building: too, but loose things stay. " +
                "All other jobs and story tasks: never. Off: none come during a job, and a summoned one takes only traffic and players. " +
                "A flood or a tsunami never comes by itself during a job.";
            HowOften = File.Bind("Disasters", "HowOften", Pace.Often, howOftenHelp);
            var share = new AcceptableValueRange<float>(0f, 1f);
            ChanceTornado = File.Bind("Disasters", "ChanceTornado", 1f, chanceHelp, share);
            ChanceSupertornado = File.Bind("Disasters", "ChanceSupertornado", 0.1f, chanceHelp, share);
            ChanceFlood = File.Bind("Disasters", "ChanceFlood", 0.3f, chanceHelp, share);
            ChanceTsunami = File.Bind("Disasters", "ChanceTsunami", 0.1f, chanceHelp, share);
            TsunamiCarried = File.Bind("Disasters", "TsunamiCarried", false, "Tsunamis that come by themselves have been looked at for this world.");
            Old = File.Bind("Tornados", "Frequency", Frequency.Sometimes, "Only read from worlds saved before How often disasters come.");
            Carried = File.Bind("Disasters", "Carried", false, "The old Frequency setting has been carried over.");
            File.WorldChanged += CarryOver;
            Tornados = File.Bind("Tornados", "Tornados", true, tornadosHelp);
            Supertornados = File.Bind("Tornados", "Supertornados", true, superHelp);
            Sirens = File.Bind("Tornados", "AirRaidSirens", true, sirensHelp);
            DuringJobs = File.Bind("Tornados", "DuringJobs", true, jobsHelp);
            // A new name: worlds that saved the old range's 3 would otherwise keep it.
            MostAtOnce = File.Bind("Tornados", "MostTornados", 5, mostHelp, new AcceptableValueRange<int>(1, 5));
            const string floodsHelp = "Off: no floods at all, not even from the button. " +
                "To keep the button but never get one by itself, set Chance of a flood to 0.";
            const string sizeHelp = "Beach: the resort and the docks. City: over the first floors, the village goes under. " +
                "Farm: up to the farm, only towers stick out. Random: mostly the city's streets, never only the beach.";
            const string lengthHelp = "1 is about 12 minutes from the sirens to dry land.";
            const string swimHelp = "How long you can swim before you tire. Holding on to something or standing rests you.";
            const string floatingHelp = "Cars, crates, paper and other things that float in a flood. Fewer is lighter on a slow PC and leaves less behind.";
            Floating = File.Bind("Flood", "FloatingThings", FloatingThings.Normal, floatingHelp);
            Floods = File.Bind("Flood", "Floods", true, floodsHelp);
            FloodSize = File.Bind("Flood", "Size", Disasters.Flood.FloodSize.Random, sizeHelp);
            // A new name: worlds that saved a length for the old times would otherwise keep it.
            FloodLength = File.Bind("Flood", "Duration", 1f, lengthHelp, new AcceptableValueRange<float>(0.5f, 2f));
            FloodSwim = File.Bind("Flood", "Swim", 40, swimHelp);
            const string tsunamisHelp = "Off: no tsunamis at all, not even from the button. To keep the button but never get one by itself, " +
                "set Chance of a tsunami to 0. One that comes by itself reaches the city's streets; the farm and the mountain stay dry.";
            Tsunamis = File.Bind("Tsunami", "Tsunamis", true, tsunamisHelp);
            ModSettings.AddWorldPage(mod, "Disasters", page =>
            {
                page.Toggle("Disasters on in this world", Active);
                page.Note(activeHelp);
                page.Header("How often");
                page.Choice("How often disasters come", HowOften, Paces,
                            p => p == Pace.VeryRare ? "Very rare" : p == Pace.VeryOften ? "Very often" : p.ToString());
                page.Note(howOftenHelp);
                page.Slider("Chance of a tornado", ChanceTornado, 0f, 1f);
                page.Slider("Chance of a supertornado", ChanceSupertornado, 0f, 1f);
                page.Slider("Chance of a flood", ChanceFlood, 0f, 1f);
                page.Slider("Chance of a tsunami", ChanceTsunami, 0f, 1f);
                page.Note(chanceHelp);
                page.Header("Tornado");
                page.Toggle("Tornados", Tornados);
                page.Note(tornadosHelp);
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
                page.Choice("Flood size", FloodSize, FloodSizes, FloodTexts.SizeName);
                page.Note(sizeHelp);
                page.Slider("Flood length", FloodLength, 0.5f, 2f);
                page.Note(lengthHelp);
                page.Choice("Swimming in a flood", FloodSwim, SwimTimes, s => s == 0 ? "Never tired" : s + " s");
                page.Note(swimHelp);
                page.Choice("Floating things", Floating, FloatingChoices);
                page.Note(floatingHelp);
                page.Header("Tsunami");
                page.Toggle("Tsunamis", Tsunamis);
                page.Note(tsunamisHelp);
            });
        }

        /// <summary>A player's own choices from before become the nearest new ones: the flood size always, as Small can't be
        /// picked any more, and how often disasters come once per world. The default needs nothing. A world where nothing came
        /// by itself gets no tsunamis by themselves, once.</summary>
        internal static void CarryOver()
        {
            if (!File.IsLoaded || !File.CanEdit) return;
            if (FloodSize.Value == Disasters.Flood.FloodSize.Small) FloodSize.Value = FloodChoice.CarriedOver(FloodSize.Value);
            // A world where nothing came by itself, by its sliders or switches, gets no tsunamis by themselves either. Once.
            if (!TsunamiCarried.Value && ChanceTsunami.Value == 0.1f
                && (!Tornados.Value || ChanceTornado.Value <= 0 && (!Supertornados.Value || ChanceSupertornado.Value <= 0))
                && (!Floods.Value || ChanceFlood.Value <= 0))
            {
                ChanceTsunami.Value = 0f;
                TsunamiCarried.Value = true;
            }
            if (Carried.Value || Old.Value == Frequency.Sometimes) return;
            HowOften.Value = OldPace.From(Old.Value);
            Carried.Value = true;
        }
    }
}
