using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using ModdingToolkit;

namespace Disasters.Weather
{
    /// <summary>The fine-tuning settings: numbers in the mod's own config file on this PC, for the toolkit's
    /// <c>config disasters</c> command and the "All worlds" page. Never in a save.</summary>
    internal static class TuningConfig
    {
        private const string Section = "Fine-tuning", Live = " Works at once.";
        private static readonly List<ConfigEntry<float>> All = new List<ConfigEntry<float>>();

        internal static void Bind(ToolkitMod mod)
        {
            Add(mod, "waves", 0f, 2f, "All waves' height. 0 is a flat sea as in the game." + Live, v => Tuning.Waves = v);
            Add(mod, "wavecalm", 0f, 2f, "Height in metres in calm weather, as really met. Under 0.2 you see the game's own sea." + Live, v => Tuning.WaveCalm = v, 0.1f);
            Add(mod, "waverain", 0f, 6f, "Height in metres of the bigger waves in rain." + Live, v => Tuning.WaveRain = v, 1.5f);
            Add(mod, "wavestorm", 0f, 20f, "The same in a storm." + Live, v => Tuning.WaveStorm = v, 12f);
            Add(mod, "wavedisaster", 0f, 20f, "The same in a disaster's storm." + Live, v => Tuning.WaveDisaster = v, 16f);
            Add(mod, "wavenow", 0f, 3f, "For trying out: 0 follows the weather, 1 rain, 2 storm, 3 disaster, in 10 seconds." + Live, v => Tuning.WaveNow = v, 0f);
            Add(mod, "wavetime", 5f, 600f, "Seconds from calm to a storm's waves. They take twice that to go down." + Live, v => Tuning.WaveTime = v, 90f);
            Add(mod, "wavelength", 0.5f, 2f, "How long the waves are. Longer ones are gentler." + Live, v => Tuning.WaveLength = v);
            Add(mod, "waveflip", 0f, 2f, "How hard breaking crests hit a boat. 0: they don't." + Live, v => Tuning.WaveFlip = v);
            Add(mod, "wavehighweight", 0f, 0.6f, "How much higher a boat's weight sits in high waves, in metres. Higher tips over more easily; calm water is never changed." + Live,
                v => Tuning.WaveHighWeight = v, (float)BoatRules.HighWeight);
            Add(mod, "waveacross", 0f, 2f, "How much a drifting boat turns its side to the waves in a high sea. 0: as the game has it." + Live, v => Tuning.WaveAcross = v);
            Add(mod, "waveanchor", 0f, 2f, "Empty boats lie at anchor in the waves: how hard the line pulls. 0: they drift off." + Live, v => Tuning.WaveAnchor = v);
            Add(mod, "waveswim", 0f, 1f, "People float in the waves; 0: they sink as in the game. Under 0.5 counts as 0." + Live, v => Tuning.WaveSwim = v);
            Add(mod, "waveclimb", 0f, 1f, "Swimmers climb out at ledges on jump or grab. Under 0.5 counts as 0, and waveswim 0 turns it off too." + Live, v => Tuning.WaveClimb = v);
            Add(mod, "climbreach", 0.5f, 2f, "How high over the water a ledge may be to climb out at, in metres." + Live, v => Tuning.ClimbReach = v, 1.25f);
            Add(mod, "swimpose", 0f, 1f, "Swimmers move their arms and legs; 0: they float as they stand. Under 0.5 counts as 0." + Live, v => Tuning.SwimPose = v);
            Add(mod, "swimlean", 0f, 75f, "How far a swimmer leans forward, in degrees." + Live, v => Tuning.SwimLean = v, 58f);
            Add(mod, "swimrate", 0.5f, 2f, "How fast the strokes are." + Live, v => Tuning.SwimRate = v);
            Add(mod, "swimarms", 40f, 78f, "How wide the arms circle, in degrees." + Live, v => Tuning.SwimArms = v, 72f);
            Add(mod, "wavesound", 0f, 2f, "How loud the storm's wind, sea and breaking crests are. 0: none of it." + Live, v => Tuning.WaveSound = v);
            Add(mod, "waveweight", 0f, 2f, "How much big boats ignore small waves." + Live, v => Tuning.WaveWeight = v);
            Add(mod, "waveright", 5f, 120f, "Seconds until an empty boat that lies upside down turns up again." + Live, v => Tuning.WaveRight = v, 20f);
            Add(mod, "waveshore", 0f, 2f, "How far waves run up the shore and back. 0: the edge stands still." + Live, v => Tuning.WaveShore = v);
            Add(mod, "wavestreets", 0f, 2f, "How high waves are in flooded streets. 0: flat water there." + Live, v => Tuning.WaveStreets = v);
            Add(mod, "wavestreethigh", 0f, 5f, "The highest waves in open streets in a storm, in metres." + Live, v => Tuning.WaveStreetHigh = v, 2.4f);
            Add(mod, "wavestreetdeep", 0.2f, 1f, "How high they may be for the water's depth." + Live, v => Tuning.WaveStreetDeep = v, 0.8f);
            Add(mod, "waveshelter", 0f, 2f, "How much houses hold waves back. 0: not at all." + Live, v => Tuning.WaveShelter = v);
            Add(mod, "waveland", 0f, 1.5f, "How much of the sea's big waves runs over flooded land. 0: only small ones." + Live, v => Tuning.WaveLand = v);
            Add(mod, "wavelanddeep", 0.4f, 1f, "How high they may be for the water's depth." + Live, v => Tuning.WaveLandDeep = v, 0.8f);
            Add(mod, "waveripples", 0f, 2f, "How strong the small waves and ripples are. Boats don't feel them." + Live, v => Tuning.WaveRipples = v);
            Add(mod, "wavefoam", 0f, 2f, "How much white: tops, foam and streaks." + Live, v => Tuning.WaveFoam = v, 1.4f);
            Add(mod, "wavespray", 0f, 2f, "How much spray flies off the waves and boats." + Live, v => Tuning.WaveSpray = v);
            Add(mod, "waveboatspray", 0f, 2f, "How much spray a boat throws up when it hits a wave." + Live, v => Tuning.WaveBoatSpray = v);
            Add(mod, "wavedark", 0f, 2f, "How dark high waves and the water look." + Live, v => Tuning.WaveDark = v);
            Add(mod, "wavefog", 0f, 1000f, "How far you see over a stormy sea, in metres. 0 keeps the game's own fog." + Live, v => Tuning.WaveFog = v, 400f);
            Add(mod, "wavelift", 0f, 1f, "What carries the boats: 0 the game's floats, 1 our own lift. Over 0.5 counts as 1." + Live, v => Tuning.WaveLift = v, 0f);
        }

        internal static void Page(SettingsPage page)
        {
            page.Header("Storm sea");
            page.Note("For all worlds on this PC. In the console: config disasters <name> <value>");
            foreach (var entry in All)
            {
                var range = (AcceptableValueRange<float>)entry.Description.AcceptableValues;
                page.Slider(entry.Definition.Key, entry, range.MinValue, range.MaxValue);
            }
        }

        private static void Add(ToolkitMod mod, string name, float least, float most, string help, Action<double> set, float standard = 1f)
        {
            var entry = mod.Config.Bind(Section, name, standard, new ConfigDescription(help, new AcceptableValueRange<float>(least, most)));
            All.Add(entry);
            set(entry.Value);
            entry.SettingChanged += (_, __) =>
            {
                set(entry.Value);
                WeatherModule.Write.LogInfo(Changed());
            };
        }

        /// <summary>The values that differ from the design, in one line.</summary>
        internal static string Changed()
        {
            var changed = All.Where(e => e.Value != (float)e.DefaultValue)
                .Select(e => e.Definition.Key + " " + e.Value.ToString("0.###", CultureInfo.InvariantCulture)).ToList();
            return "storm sea fine-tuning: " + (changed.Count == 0 ? "all as designed" : string.Join(", ", changed));
        }
    }
}
