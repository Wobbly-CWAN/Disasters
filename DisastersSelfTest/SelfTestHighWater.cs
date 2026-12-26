// Mode = highwater: the measuring rows for the slow frames at high water (perf-highwater.md section 4), one small flood and
// five blocks from the same roof and view. Every frame is kept and nothing is written while it measures. "DATA HW" lines
// carry the numbers: go for a cause when two thirds of the frames over 20 ms fall in one bucket or one block, and block 2
// agrees with block 5 within 1 ms. The other sections' frame times at high water are taken the same way.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Weather;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
#if !NET6_0_OR_GREATER
using UnityEngine.LowLevel;
#endif
using Wet = Disasters.Water;
using Sky = Disasters.Storm;
#if NET6_0_OR_GREATER
#pragma warning disable 649 // the parts of a frame are Mono only
#endif

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private struct HwFrame
        {
            internal float At, Ms, Ours, Fog;
            internal int Steps, Scenes, Collections;
            // Mono only: physics, scripts, drawing, waiting for the graphics card, the engine's other work.
            internal float Physics, Scripts, Drawing, Gpu, Other;
        }

        // 200 s at 200 frames a second; an older frame makes room.
        private const int HwMost = 40000;
        private const float HwSlow = 20f;
        private HwFrame[] _hw;
        private int _hwCount;
        private long _hwOurs, _hwScenes;
        private int _hwGcs;
        private float _hwFixed;
        private HwFrame _hwWork;

        private static long HwOurs() => Disasters.Cost.EverOf((int)Disasters.Cost.Slot.Frame) + Disasters.Cost.EverOf((int)Disasters.Cost.Slot.Step)
                                        + SeaCost.EverOf((int)SeaCost.Slot.WaveView);

        private void HwStart()
        {
            _hw ??= new HwFrame[HwMost];
            _hwCount = 0;
            F23Cap(true);
            HwStamps(true);
            _hwOurs = HwOurs();
            _hwScenes = SlowLog.ScenesLoaded;
            _hwGcs = Edition.Collections();
            _hwFixed = Time.fixedTime;
            _hwWork = default;
        }

        // After a "yield return null". The frame's length is the last frame's, so it goes with what was counted a call ago.
        private void HwSample()
        {
            long ours = HwOurs(), scenes = SlowLog.ScenesLoaded;
            int gcs = Edition.Collections();
            float now = Time.fixedTime;
            var row = _hwWork;
            row.At = Time.realtimeSinceStartup;
            row.Ms = Time.unscaledDeltaTime * 1000f;
            row.Fog = RenderSettings.fog ? RenderSettings.fogEndDistance : -1f;
            HwBuckets(ref row);
            _hw[_hwCount++ % HwMost] = row;
            _hwWork = new HwFrame
            {
                Steps = Mathf.RoundToInt((now - _hwFixed) / Time.fixedDeltaTime),
                Ours = (ours - _hwOurs) * 1000f / Stopwatch.Frequency,
                Scenes = (int)(scenes - _hwScenes),
                Collections = gcs - _hwGcs,
            };
            _hwOurs = ours;
            _hwScenes = scenes;
            _hwGcs = gcs;
            _hwFixed = now;
        }

        private void HwStop()
        {
            HwStamps(false);
            F23Cap(false);
        }

        // The frames between two times; times in the lines are from the first of them.
        private void HwReport(string id, string what, float from = 0f, float to = float.MaxValue)
        {
            var frames = new List<HwFrame>();
            for (int i = Math.Max(0, _hwCount - HwMost); i < _hwCount; i++)
            {
                var row = _hw[i % HwMost];
                if (row.At >= from && row.At <= to) frames.Add(row);
            }
            if (frames.Count == 0)
            {
                _f23Median = 0f;
                Skip($"{id} frames {what}", "no frame was taken");
                return;
            }
            var times = frames.Select(f => f.Ms).OrderBy(t => t).ToList();
            _f23Median = times[times.Count / 2];
            var steps = new int[4];
            foreach (var f in frames) steps[Math.Max(0, Math.Min(3, f.Steps))]++;
            var c = CultureInfo.InvariantCulture;
            Info(string.Format(c, "DATA HW {0} {1}: median {2:F2} ms, p95 {3:F2} ms, {4} frames, {5} over {6:F0} ms; steps 0/1/2/3+ {7}; ours {8:F2} ms, {9} scenes, {10} collections",
                id, what, _f23Median, times[(int)(0.95 * (times.Count - 1))], frames.Count, frames.Count(f => f.Ms > HwSlow), HwSlow,
                string.Join("/", steps), frames.Average(f => f.Ours), frames.Sum(f => f.Scenes), frames.Sum(f => f.Collections)));
            foreach (var f in frames.OrderByDescending(f => f.Ms).Take(12))
                Info(string.Format(c, "DATA HW {0} slow frame at {1:F2} s: {2:F1} ms, {3} steps, ours {4:F2}, {5} scenes, {6} collections, fog end {7:F0}{8}",
                    id, f.At - frames[0].At, f.Ms, f.Steps, f.Ours, f.Scenes, f.Collections, f.Fog, HwSplit(f)));
        }

        // In F23Frames' place at high water: it leaves the median there too, and the frame rate uncapped.
        private IEnumerator HighFrames(string id, string what, float seconds)
        {
            HwStart();
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                HwSample();
            }
            HwStamps(false);
            HwReport(id, what);
        }

#if NET6_0_OR_GREATER
        private static void HwStamps(bool on) { }
        private static void HwBuckets(ref HwFrame row) { }
        private static string HwSplit(HwFrame f) => "";
#else
        private const int HwBucketCount = 5;
        private static readonly long[] HwTicks = new long[HwBucketCount];
        private static readonly float[] HwLast = new float[HwBucketCount];
        private static long _hwFrom;
        private static PlayerLoopSystem _hwLoop;
        private static bool _hwStamped;

        private static int HwBucketOf(string name)
        {
            if (name == "PhysicsFixedUpdate") return 0;
            if (name.StartsWith("ScriptRun", StringComparison.Ordinal)) return 1;
            if (name == "FinishFrameRendering" || name == "UpdateAllRenderers" || name == "UpdateAllSkinnedMeshes"
                || name == "PlayerUpdateCanvases" || name == "PlayerEmitCanvasGeometry") return 2;
            if (name.Contains("WaitFor") || name.Contains("Present")) return 3;
            return 4;
        }

        private static PlayerLoopSystem HwStamp(Action act) => new PlayerLoopSystem { type = typeof(SelfTest), updateDelegate = () => act() };

        // A stamp after each part of the game's loop; the first of a frame closes the one before.
        private static void HwStamps(bool on)
        {
            if (on == _hwStamped) return;
            _hwStamped = on;
            if (!on) { PlayerLoop.SetPlayerLoop(_hwLoop); return; }
            _hwLoop = PlayerLoop.GetCurrentPlayerLoop();
            var timed = PlayerLoop.GetCurrentPlayerLoop();
            Array.Clear(HwTicks, 0, HwTicks.Length);
            Array.Clear(HwLast, 0, HwLast.Length);
            bool first = true;
            for (int i = 0; i < timed.subSystemList.Length; i++)
            {
                var phase = timed.subSystemList[i];
                if (phase.subSystemList == null) continue;
                var inner = new List<PlayerLoopSystem>
                {
                    first ? HwStamp(() =>
                    {
                        for (int b = 0; b < HwBucketCount; b++) HwLast[b] = HwTicks[b] * 1000f / Stopwatch.Frequency;
                        Array.Clear(HwTicks, 0, HwTicks.Length);
                        _hwFrom = Stopwatch.GetTimestamp();
                    }) : HwStamp(() => _hwFrom = Stopwatch.GetTimestamp()),
                };
                first = false;
                foreach (var system in phase.subSystemList)
                {
                    int bucket = HwBucketOf(system.type.Name);
                    inner.Add(system);
                    inner.Add(HwStamp(() =>
                    {
                        long now = Stopwatch.GetTimestamp();
                        HwTicks[bucket] += now - _hwFrom;
                        _hwFrom = now;
                    }));
                }
                timed.subSystemList[i].subSystemList = inner.ToArray();
            }
            PlayerLoop.SetPlayerLoop(timed);
        }

        private static void HwBuckets(ref HwFrame row)
        {
            row.Physics = HwLast[0];
            row.Scripts = HwLast[1];
            row.Drawing = HwLast[2];
            row.Gpu = HwLast[3];
            row.Other = HwLast[4];
        }

        private static string HwSplit(HwFrame f) => string.Format(CultureInfo.InvariantCulture,
            "; physics {0:F1}, scripts {1:F1}, drawing {2:F1}, waiting for the card {3:F1}, other {4:F1}", f.Physics, f.Scripts, f.Drawing, f.Gpu, f.Other);
#endif

        // ------------------------------------------------------------------ the five blocks

        private IEnumerator HighWaterRun()
        {
            yield return Wait(5f);
            Settings.Active.Value = true;
            _activated = true;
            bool floods = Settings.Floods.Value;
            var size = Settings.FloodSize.Value;
            float length = Settings.FloodLength.Value, warning = (float)Disasters.Tuning.Warning;
            int swim = Settings.FloodSwim.Value;
            double waveNow = Disasters.Weather.Tuning.WaveNow, ripples = Disasters.Weather.Tuning.WaveRipples, foam = Disasters.Weather.Tuning.WaveFoam;
            _f4Restore = () =>
            {
                HwStop();
                SeaMirror.KeepOn = false;
                Settings.Floods.Value = floods;
                Settings.FloodSize.Value = size;
                Settings.FloodLength.Value = length;
                Settings.FloodSwim.Value = swim;
                Disasters.Tuning.Warning = warning;
                Disasters.Weather.Tuning.WaveNow = waveNow;
                Disasters.Weather.Tuning.WaveRipples = ripples;
                Disasters.Weather.Tuning.WaveFoam = foam;
                Sky.Off = true;
                Unpin();
            };
            Settings.Floods.Value = true;
            Settings.FloodLength.Value = 0.5f;
            Settings.FloodSwim.Value = 0;
            Disasters.Tuning.Warning = 1;
            Sky.Off = false;
            yield return SetTimeAndWait(DayTime);
            _f4Sky = ReadWeathers();
            if (_f4Sky != null) _f4Sky.Set(_f4Sky.Calm, 3000f);
            HookLog(null);
            yield return Teleport(F23Street);
            yield return Wait(3f);
            if (!F4Roof()) { Skip("HW the five blocks", "no roof over y 50 near the street"); yield break; }
            yield return Guard("HW blocks", HwBlocks(), 900f);
            Check("HW no exception of the mod's or the test's", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? "");
        }

        // The same eye and look in every block.
        private IEnumerator HwView()
        {
            F4Stand(_f4Roof);
            yield return Pin(_f4Roof + Vector3.up * 2.5f, new Vector3(F23Street.x - 200f, 30f, F23Street.z - 200f));
        }

        private IEnumerator HwBlocks()
        {
            var started = new Outcome();
            yield return F4Summon("HW", FloodSize.Small, 5, started);
            if (!started.Ok) yield break;
            var run = FloodEvent.Run;
            // The storm ends with High, so the flood is run on to 8 s before the water falls.
            yield return Until(() => FloodEvent.Run != run || run.Phase >= FloodPhase.Climb, 90f, new Outcome());
            if (FloodEvent.Run == run) run.TestFast = 5;
            var near = new Outcome();
            yield return Until(() => FloodEvent.Run != run || run.Plan.Begins(FloodPhase.Fall) - run.Age <= 8, 400f, near);
            Info($"DATA HW wait for 8 s before the fall: {(near.Ok ? "done" : "LIMIT")} after {near.Seconds:F1} of 400 s, age {run.Age:F0}, phase {run.Phase}");
            if (FloodEvent.Run != run || run.Phase >= FloodPhase.Fall) { Skip("HW the five blocks", "the flood didn't get to high water"); yield break; }
            run.TestFast = 1;
            yield return HwView();

            // 1: from 2 s before the storm's end to 10 s after it, wherever in the flood that is.
            bool stormed = Sky.State == StormState.Ours;
            float ended = 0f, limit = Time.realtimeSinceStartup + 150f;
            HwStart();
            while (Time.realtimeSinceStartup < limit && (ended == 0f || Time.realtimeSinceStartup < ended + 10f))
            {
                yield return null;
                HwSample();
                if (stormed && ended == 0f && Sky.State != StormState.Ours) ended = Time.realtimeSinceStartup;
            }
            HwStamps(false);
            if (ended > 0f) HwReport("1", "the storm's end", ended - 2f, ended + 10f);
            else Skip("HW 1 frames the storm's end", stormed ? "the storm didn't end" : "no storm of the flood's was blowing");
            // The level holds from here.
            run.TestFast = 0;

            // 2: the same view, at least 20 s after the storm.
            yield return Shot("hw-high");
            yield return Wait(Mathf.Max(0f, ended + 20f - Time.realtimeSinceStartup));
            yield return HighFrames("2", "20 s after the storm", 8f);

            // 3: the mirror as the player has it, off, off, on; over waves it can't be used with.
            Disasters.Weather.Tuning.WaveNow = 2;
            yield return Wait(15f);
            SeaMirror.KeepOn = true;
            yield return Wait(1f);
            if (ModSea.WaveHeight < 1.5) Skip("HW 3 the mirror off over high waves", $"waves {ModSea.WaveHeight:F2} m only");
            else if (SeaMirror.Probe != true) Skip("HW 3 the mirror off over high waves", SeaMirror.Probe == null ? "no probe" : "the player's Reflections setting is off");
            else
            {
                var held = new List<string>();
                foreach (bool on in new[] { true, false, false, true })
                {
                    SeaMirror.KeepOn = on;
                    yield return Wait(2f);
                    if (SeaMirror.Probe != on) held.Add($"{(on ? "on" : "off")} row: probe {SeaMirror.Probe}");
                    yield return HighFrames("3", on ? "mirror on" : "mirror off", 6f);
                }
                Check("HW 3 the mirror off over high waves", held.Count == 0, string.Join(", ", held));
            }
            SeaMirror.KeepOn = false;

            // 4: our small waves and foam, A B B A.
            double ripples = Disasters.Weather.Tuning.WaveRipples, foam = Disasters.Weather.Tuning.WaveFoam;
            foreach (bool plain in new[] { false, true, true, false })
            {
                Disasters.Weather.Tuning.WaveRipples = plain ? 0 : ripples;
                Disasters.Weather.Tuning.WaveFoam = plain ? 0 : foam;
                yield return Wait(2f);
                yield return HighFrames("4", plain ? "no ripples or foam" : "ripples and foam", 6f);
            }
            F23Cap(false);

            // 5: the flood over, clear, the same roof.
            Disasters.Weather.Tuning.WaveNow = 0;
            Unpin();
            run.TestFast = 5;
            var over = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 300f, over);
            if (!over.Ok) { Skip("HW 5 frames the flood over", "the flood didn't end"); yield break; }
            yield return HwView();
            var calm = new Outcome();
            yield return Until(() => ModSea.WaveHeight < 1.4, 240f, calm);
            yield return Wait(3f);
            yield return HighFrames("5", $"the flood over, waves {ModSea.WaveHeight:F1} m", 8f);
            F23Cap(false);
            if (!calm.Ok) Skip("HW 5 the player's Reflections setting counts again", "the sea didn't calm");
            else if (SeaMirror.Probe == null) Skip("HW 5 the player's Reflections setting counts again", "no probe");
            else Check("HW 5 the player's Reflections setting counts again", !SeaMirror.Off, $"held off {SeaMirror.Off}, probe {SeaMirror.Probe}");
        }
    }
}
