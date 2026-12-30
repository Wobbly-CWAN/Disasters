// The joint run (Mode = round): the parts named by Parts, in that order, in one launch. Each cleans up after itself, a part
// that fails or hangs leaves the others, and "DATA round" lines give each one's time of day and length for the load's figures.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Flood;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Wet = Disasters.Water;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private bool InRound => _mode.Value == "round";

        // Rows that the start test shares with the longer parts take fewer pictures in it.
        private bool _startRun;

        // Flat beach, street waves at 4 m, the last metre in the sun, a normal tornado close up, Stop all; the save before
        // and after.
        private IEnumerator StartSection()
        {
            var copies = new Dictionary<string, string>();
            yield return Snapshot("start a", copies);
            yield return Wait(8f);
            yield return Snapshot("start b", copies);
            _startRun = true;
            try
            {
                yield return Guard("start shore", ShoreSection("SH4", "ST1", "ST7"), 500f);
                yield return Guard("start spout", SpoutSection(true), 200f);
                yield return Guard("start stop all", BridgeSection("BR4+BR5"), 500f);
            }
            finally { _startRun = false; }
            yield return Snapshot("start c", copies);
            if (copies.Count < 3 || copies.Values.Any(v => v == null)) { Check("start: three copies of the save", false); yield break; }
            var control = SaveDiff.Folders(copies["start a"], copies["start b"]);
            var changed = SaveDiff.Folders(copies["start b"], copies["start c"]);
            foreach (var one in control) Info($"DATA start control {one.Key} {one.Value}");
            foreach (var one in changed) Info($"DATA start after {one.Key} {one.Value}");
            var bad = SaveDiff.Unexplained(changed, control);
            foreach (var one in bad.Take(20)) Info($"DATA start UNEXPLAINED {one}");
            Check("start: the save differs only by its clocks and weather", bad.Count == 0,
                  bad.Count == 0 ? $"{changed.Count} changes, all ordinary" : string.Join("; ", bad.Take(6)));
        }

        private IEnumerator Round()
        {
            var all = new Dictionary<string, (Func<IEnumerator> Run, float Limit)>
            {
                // The short start test before a playtest: what the last round of fixes changed.
                { "start", (() => StartSection(), 900f) },
                { "shore", (() => ShoreSection("SH1", "SH4", "SH5", "SH6", "ST1", "ST2", "ST3", "ST5"), 1300f) },
                { "spout", (() => SpoutSection(), 600f) },
                // About 19 minutes by the sums of its waits: the limit must not cut its last rows.
                { "bridge", (() => BridgeSection(), 1400f) },
                { "highwater", (HighWaterRun, 1100f) },
                { "shorecost", (() => ShoreSection("SH7"), 300f) },
                { "land", (LandSection, 1500f) },
                { "climbout", (ClimbSection, 1100f) },
                { "flood5", (Flood5, 1500f) },
                { "often", (() => OftenSection(), 330f) },
                { "tcars", (LostSection, 600f) },
                { "fplayer", (() => FloodPlayer(), 300f) },
                { "summon", (() => SummonSection(), 900f) },
                { "mess", (MessSection, 300f) },
                { "hang", (() => Hang(), 420f) },
                { "swim", (() => SwimSection(), 600f) },
                // About 7 minutes.
                { "mountain", (() => MountainSection(), 900f) },
                // The top of the mountain flood alone: about 6 minutes.
                { "top", (() => MountainTopSection(), 600f) },
                { "fairplay", (() => FairPlay(), 600f) },
                // Summon, hang and the floods summoned one after another: about 9 minutes.
                { "floods", (FloodsSection, 900f) },
                // Two tsunamis in split screen, the second for a boat ride: about 14 minutes.
                { "tsunami", (TsunamiSection, 1100f) },
                // One wave from the east for the boats alone: about 9 minutes.
                { "tsuboats", (TsuBoatsSection, 700f) },
                // A tsunami ended with "Stop all": about 4 minutes.
                { "tsustop", (TsunamiStopSection, 420f) },
                // The breaker's look: pictures and two slow-motion films, about 4 minutes a tsunami, three of them.
                { "tsufront", (TsunamiFrontSection, 1200f) },
                // The road tunnel under the sea, calm, flooded and after: about 9 minutes, up to 15.
                { "tunnel", (TunnelSection, 900f) },
                // The car in the tunnel alone: about 2 minutes.
                { "tunneldrive", (TunnelDriveSection, 400f) },
            };
#if !NET6_0_OR_GREATER
            // The goo leak's spike (plan-goo.md 2.2), about 12 minutes.
            all.Add("goospike", (GooSpikeSection, 850f));
            all.Add("goosplats", (GooSplatsSection, 300f));
            all.Add("goo", (GooSection, 900f));
            all.Add("gooplant", (GooPlantSection, 600f));
            all.Add("goocity", (GooCitySection, 300f));
            // The puddles drawn as pools (plan-goo-7a), about 9 minutes.
            all.Add("goopool", (GooPoolSection, 1000f));
            // The cover by distance (plan-goo-9), with the pictures that decide the amount; about 7 minutes.
            all.Add("goo9cover", (Goo9CoverSection, 900f));
            // Everything thrown lands as goo (plan-goo-15), three leaks; about 10 minutes.
            all.Add("goo15land", (Goo15LandSection, 1100f));
            // The cover on walls (plan-goo-14), and a mop and a hose on the cover; about 10 minutes.
            all.Add("goo14walls", (Goo14WallsSection, 1200f));
            // The green fog and the ground vapour (plan-goo-17), twelve pictures; about 9 minutes.
            all.Add("goo17fog", (Goo17FogSection, 1300f));
            // One goo (fix-5, Part A): its look, what it does and its bar; about 9 minutes.
            all.Add("goo18one", (Goo18OneSection, 900f));
            // The workers and the cars (fix-10): a street driven, a worker stepping aside and one hit.
            all.Add("goo20drive", (Goo20DriveSection, 800f));
            // Its first half alone: far workers in the picture.
            all.Add("goo20far", (Goo20FarSection, 800f));
            // The crews already at work round the island (plan-goo-16); about 9 minutes.
            all.Add("goo16crews", (Goo16CrewsSection, 1200f));
            // Their second half (fix-6 F5a): idle and wiped sites, costs, the end and what was made; about 14 minutes.
            all.Add("goo16b", (Goo16bSection, 1200f));
            // Crews for a leak begun far from the plant (fix-8). First in a fresh launch: nothing of the plant loaded yet.
            all.Add("goo19far", (Goo19FarSection, 1200f));
            // Puddles, mops, hoses, the bar (plan-goo-23); last of the three, it may join a second player.
            all.Add("goo23", (Goo23Section, 1200f));
            // The release page's pictures (part "shots040"), about 20 minutes.
            all.Add("shots040", (Shots040Section, 2400f));
            // The plant's fire engines and workers (plan-goo-trucks), about 7 minutes; it quits the world and loads it again.
            all.Add("gootrucks", (GooTrucksSection, 1450f));
#endif
            var parts = _parts.Value.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            var unknown = parts.Where(p => !all.ContainsKey(p)).ToList();
            Check("round every part is known", parts.Count > 0 && unknown.Count == 0, $"Parts = '{_parts.Value}', unknown: {string.Join(", ", unknown)}");
            if (parts.Count == 0 || unknown.Count > 0) yield break;

#if !NET6_0_OR_GREATER
            if (parts.Contains("goo19far")) Goo19Listen();
#endif
            yield return Wait(5f);
            var start = Character().GetPlayerPosition();
            Disasters.Weather.Tuning.WaveNow = 0;
            var graphics = SaveGameManager.Instance.GetGraphicsData();
            Check("round brightness and contrast are at 0", graphics.brightness == 0 && graphics.contrast == 0,
                  $"brightness={graphics.brightness} contrast={graphics.contrast}");
            Info($"DATA round disasters {Disasters.TuningConfig.Changed()}");
            Info($"DATA round weather {Disasters.Weather.TuningConfig.Changed()}");

            foreach (var name in parts)
            {
                var part = all[name];
                float began = Time.realtimeSinceStartup;
#if !NET6_0_OR_GREATER
                // The other goo parts run without the trucks: they would stand on their road and add mops.
                Disasters.Goo.GooTrucks.Off = name != "gootrucks" && name != "goo16crews" && name != "goo16b" && name != "goo19far" && name != "goo20drive" && name != "goo20far" && name.StartsWith("goo");
                // The trucks' part counts its trucks and workers: no crew sites beside them.
                Disasters.Goo.SiteRules.On = name != "gootrucks";
                // The older leak parts count and walk their own puddles: no cover under them.
                Disasters.Goo.GooCover.On = name == "goo9cover" || name == "goo14walls" || name == "goo15land" || name == "goo17fog" || name == "goo16crews" || name == "goo16b" || name == "goo19far" || name == "goo18one" || name == "goo20drive" || name == "goo20far" || name == "gooplant" || !name.StartsWith("goo");
#endif
                Info($"DATA round {name} start at {DateTime.Now:HH:mm:ss}, {began:F0} s");
                yield return Guard(name, part.Run(), part.Limit);
                Info($"DATA round {name} end at {DateTime.Now:HH:mm:ss}, {Time.realtimeSinceStartup - began:F0} s long");
                yield return Guard(name + " cleanup", CleanUp(start), 400f);
                // The cleanup sets the clock back, which starts a new day: what goes with that is after every row.
                Info($"DATA round lost after {name}: {Wet.Guard.Lost}");
                var still = new Outcome();
                yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 120f, still);
                Info($"DATA round wait after {name}: {(still.Ok ? "done" : "LIMIT")} after {still.Seconds:F1} of 120 s, flood {FloodEvent.Live}, raised {Wet.HighWater.On}");
            }
        }
    }
}
