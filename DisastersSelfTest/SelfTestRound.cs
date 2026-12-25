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

        private IEnumerator Round()
        {
            var all = new Dictionary<string, (Func<IEnumerator> Run, float Limit)>
            {
                { "shore", (() => ShoreSection("SH1", "SH3", "SH5", "SH6", "ST1", "ST2", "ST3", "ST5"), 1300f) },
                { "spout", (SpoutSection, 600f) },
                // About 19 minutes by the sums of its waits: the limit must not cut its last rows.
                { "bridge", (BridgeSection, 1400f) },
                { "highwater", (HighWaterRun, 1100f) },
                { "shorecost", (() => ShoreSection("SH7"), 300f) },
                { "flood5", (Flood5, 1500f) },
            };
            var parts = _parts.Value.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            var unknown = parts.Where(p => !all.ContainsKey(p)).ToList();
            Check("round every part is known", parts.Count > 0 && unknown.Count == 0, $"Parts = '{_parts.Value}', unknown: {string.Join(", ", unknown)}");
            if (parts.Count == 0 || unknown.Count > 0) yield break;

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
                Info($"DATA round {name} start at {DateTime.Now:HH:mm:ss}, {began:F0} s");
                yield return Guard(name, part.Run(), part.Limit);
                Info($"DATA round {name} end at {DateTime.Now:HH:mm:ss}, {Time.realtimeSinceStartup - began:F0} s long");
                yield return Guard(name + " cleanup", CleanUp(start), 400f);
                var still = new Outcome();
                yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 120f, still);
                Info($"DATA round wait after {name}: {(still.Ok ? "done" : "LIMIT")} after {still.Seconds:F1} of 120 s, flood {FloodEvent.Live}, raised {Wet.HighWater.On}");
            }
        }
    }
}
