using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using ModdingToolkit;

namespace Disasters
{
    /// <summary>The fine-tuning settings: mostly multipliers, in the mod's own config file on this PC, for the toolkit's
    /// <c>config disasters</c> command and the "All worlds" page. Never in a save.</summary>
    internal static class TuningConfig
    {
        private const string Section = "Fine-tuning", Live = " Works at once.", Next = " From the next tornado on.";
        private static readonly List<ConfigEntry<float>> All = new List<ConfigEntry<float>>();

        internal static void Bind(ToolkitMod mod)
        {
            Add(mod, "size", 0.3f, 2f, "Height of normal tornados. 1 is 145 to 325 m." + Next, v => Tuning.Size = v);
            Add(mod, "supersize", 0.3f, 1.5f, "Height of supertornados. 1 is 560 to 805 m." + Next, v => Tuning.SuperSize = v);
            Add(mod, "width", 0.3f, 2f, "Width of the funnel for its height. 1: a 78 m one is about 51 m wide at the top." + Live, v => Tuning.Width = v);
            Add(mod, "lift", 0.2f, 3f, "How far out it lifts you. 1 is 39 m for a 78 m one, 132 m for a 440 m super." + Live, v => Tuning.Lift = v);
            Add(mod, "drag", 0.2f, 3f, "How far out it drags you. 1 is 117 m for a 78 m one, 308 m for a 440 m super." + Live, v => Tuning.Drag = v);
            Add(mod, "wind", 0f, 3f, "How far its gusts shove loose things. 1 is 195 m for a 78 m one, 528 m for a 440 m super." + Live, v => Tuning.Wind = v);
            Add(mod, "strength", 0.2f, 3f, "How hard it drags and lifts. 1 beats a runner (8 m/s) from 0.9 heights in." + Live, v => Tuning.Strength = v);
            Add(mod, "aircraft", 0f, 2f, "How rough it is on planes and helicopters. 1: about one in three taken by a normal one blows up, half for a super, most planes whose pilot does nothing. 0 leaves them alone." + Live, v => Tuning.Aircraft = v);
            Add(mod, "sound", 0f, 1.4f, "How loud the wind is. Above 1.4 it would crackle." + Live, v => Tuning.Sound = v);
            Add(mod, "hearing", 0.2f, 5f, "How far the wind carries. 1: at 500 m a third of full level, for a super about two thirds." + Live, v => Tuning.Hearing = v);
            Add(mod, "rumble", 0f, 2f, "How loud the deep rumble under the wind is. 2 is 6 dB up; 0 is none." + Live, v => Tuning.Rumble = v);
            Add(mod, "sirens", 0f, 2f, "How loud the air raid sirens are. 2 is 6 dB up; 0 is none." + Live, v => Tuning.Sirens = v);
            Add(mod, "goosound", 0f, 2f, "How loud the goo's own sounds are (not the plant's alarm, which goes by sirens). 2 is 6 dB up; 0 is none." + Live, v => Tuning.GooSound = v);
            Add(mod, "warning", 0f, 4f, "How long the warning lasts, with wind and weather rising, before a tornado starts to form. The sirens sound only during it. 1 is 40 s; 0 is no warning and so no sirens." + Next, v => Tuning.Warning = v);
            Add(mod, "sirenpause", 0f, 4f, "How long the sirens stay quiet after they've sounded; a tornado warned of in that time comes without them. 1 is 5 minutes; 0 is sirens for every tornado." + Live, v => Tuning.SirenPause = v);
            Add(mod, "bangs", 0f, 3f, "How often it bangs and crashes. 1 is about every 5 s close by; 0 is never." + Live, v => Tuning.Bangs = v);
            Add(mod, "shake", 0f, 3f, "Strength of the camera shakes. 0 is none, and no rumble from them either." + Live, v => Tuning.Shake = v);
            Add(mod, "lifetime", 0.3f, 3f, "How long it stays. 1: about 4 to 6 1/2 minutes after touchdown, 5 to 7 1/2 for a super. After that it dies once nobody sees it, or out over the sea, and after 15 minutes at the latest." + Next, v => Tuning.Lifetime = v);
            Add(mod, "buildup", 0.2f, 4f, "Time it takes to form, after the warning. 1 is 51 to 75 s, half again for a super." + Next, v => Tuning.Buildup = v);
            Add(mod, "ending", 0.3f, 4f, "Time it takes to die. 1 is 60 s, 90 s for a super." + Next, v => Tuning.Ending = v);
            Add(mod, "speed", 0.3f, 3f, "How fast it travels. 1 is 3.5 to 5 m/s, 6.5 to 7.8 for a super." + Next, v => Tuning.Speed = v);
            Add(mod, "distance", 0.5f, 2f, "How far off a summoned one starts. 1 is 110 to 200 m, 420 to 500 for a super." + Next, v => Tuning.Distance = v);
            Add(mod, "props", 0f, 3f, "How much junk flies round it (look only). 1 is 18 to 30 pieces, 60 for a super." + Next, v => Tuning.Props = v);
            Add(mod, "debris", 0f, 3f, "How much dust and small bits, and dust along the ground. 1 is 180 puffs, 360 for a super, and 200 along the ground for all of them." + Next, v => Tuning.Debris = v);
            Add(mod, "spout", 0f, 2f, "Water torn up where a tornado stands on water. 0: none." + Live, v => Tuning.Spout = v);
            Add(mod, "rooms", 0f, 1f, "Keep the storm out of buildings. 0 shows it everywhere." + Live, v => Tuning.Rooms = v);
            Add(mod, "objects", 0.3f, 2f, "How many real things all tornados hold together. 1 is 100. More costs frame time." + Live, v => Tuning.Objects = v);
            Add(mod, "tsunamisea", Tuning.TsunamiSeaLeast, Tuning.TsunamiSeaMost, "How fast a tsunami runs over the open sea, in metres a second. Each one is a bit slower or faster than this, 0.85 to 1.25 times. It was 26 in 0.3.0. From the next tsunami on.", v => Tuning.TsunamiSea = v, 60f);
            Add(mod, "tsunamiland", Tuning.TsunamiLandLeast, Tuning.TsunamiLandMost, "The same over level land; uphill it slows down, but never under 14. It was 11 in 0.3.0. From the next tsunami on.", v => Tuning.TsunamiLand = v, 28f);
            Add(mod, "tsunamiroll", 0f, 2f, "How easily a tsunami rolls boats over. 0 is how it was in 0.3.0." + Live,
                v => Weather.ModSea.Roll = Tuning.TsunamiRoll = v);
            Add(mod, "tsunamicurrent", 0f, 2f, "How strongly a tsunami's water pulls everything along." + Live,
                v => Weather.ModSea.CurrentStrength = Tuning.TsunamiCurrent = v);
            // Not on the page: for tests and for trying things out.
            Hidden(mod, "floodtier", -1f, -1f, 3f, "How many things float in a flood: 0 to 3, or -1 by the frame times.", v => Tuning.FloatTier = v);
            Hidden(mod, "floodcurrent", 1f, 0f, 3f, "How strong the flood's current is.", v => Tuning.FloatCurrent = v);
            Hidden(mod, "floodlean", 1f, 0f, 1f, "How far floating cars lean and topple.", v => Tuning.FloatLean = v);
            Hidden(mod, "floodmess", 1f, 0f, 2f, "How many stains and how much paper a flood leaves.", v => Tuning.Mess = v);
            Hidden(mod, "floodclean", 1f, 0.2f, 20f, "How much faster what a flood leaves is cleaned up.", v => Tuning.Clean = v);
            ModSettings.AddPage(mod, "Disasters", page =>
            {
                page.Header("Fine-tuning");
                page.Note("Everything is 1 by default, but for the tsunami's two speeds. For all worlds on this PC. In the console: config disasters <name> <value>");
                foreach (var entry in All)
                {
                    var range = (AcceptableValueRange<float>)entry.Description.AcceptableValues;
                    page.Slider(entry.Definition.Key, entry, range.MinValue, range.MaxValue);
                }
                Weather.ModSea.Page(page);
            });
        }

        private static void Add(ToolkitMod mod, string name, float least, float most, string help, Action<double> set, float standard = 1f)
        {
            var entry = mod.Config.Bind(Section, name, standard, new ConfigDescription(help, new AcceptableValueRange<float>(least, most)));
            All.Add(entry);
            set(entry.Value);
            entry.SettingChanged += (_, __) =>
            {
                set(entry.Value);
                Plugin.Write.LogInfo(Changed());
            };
        }

        private static void Hidden(ToolkitMod mod, string name, float normal, float least, float most, string help, Action<double> set)
        {
            var entry = mod.Config.Bind(Section, name, normal, new ConfigDescription(help, new AcceptableValueRange<float>(least, most)));
            set(entry.Value);
            entry.SettingChanged += (_, __) => set(entry.Value);
        }

        /// <summary>The values that differ from the design, in one line.</summary>
        internal static string Changed()
        {
            var changed = All.Where(e => e.Value != (float)e.DefaultValue)
                .Select(e => e.Definition.Key + " " + e.Value.ToString("0.###", CultureInfo.InvariantCulture)).ToList();
            return "fine-tuning: " + (changed.Count == 0 ? "all as designed" : string.Join(", ", changed));
        }
    }
}
