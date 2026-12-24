// Mode = joint1: the playtest version's short run. The sea plane riding, taking off and landing at 12 m, then a small city
// flood from the console's own lines to its normal end with a motorboat afloat on it, and Stop all on a second one.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Wet = Disasters.Water;
using Sky = Disasters.Storm;
using Settings = Disasters.Settings;
using Tuning = Disasters.Weather.Tuning;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private IEnumerator Joint1()
        {
            yield return Wait(5f);
            Settings.Active.Value = true;
            _activated = true;
            yield return Guard("J1 the sea plane at 12 m", JointPlane(), 420f);
            yield return Guard("J2 a flood from the console", JointFlood(), 330f);
            yield return Guard("J3 stop all", JointStop(), 200f);
            CheckShaders("J");
            Check("J no exception of the mod's or the test's", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? "");
        }

        private IEnumerator JointPlane()
        {
            yield return Ready();
            var w = ReadWeathers();
            Check("J1 the weathers can be read", w != null);
            if (w == null) yield break;
            HookLog(null);
            GuardOn();
            KeepTuning();
            _wavesBegan = Time.time;
            _wavesMost = 420f;
            _deck = HomeDeck;
            Tuning.WaveNow = 0;
            Tuning.WaveStorm = High;
            Tuning.Waves = 1;
            Platform();
            yield return SetTimeAndWait(DayTime);
            KeepSea();
            yield return OnDeck();
            BoatHitsOn();
            _planeShort = true;
            yield return PlaneSection(w);
            yield return ClearFleet();
            yield return Home();
            Unpin();
            BoatHitsOff();
            GuardOff();
            UnhookLog();
            AfterWaves();
        }

        private bool JointSetup()
        {
            bool floods = Settings.Floods.Value;
            var size = Settings.FloodSize.Value;
            float length = Settings.FloodLength.Value;
            double waves = Disasters.Weather.Tuning.Waves;
            _f4Restore = () =>
            {
                Settings.Floods.Value = floods;
                Settings.FloodSize.Value = size;
                Settings.FloodLength.Value = length;
                Disasters.Weather.Tuning.Waves = waves;
                Sky.Off = true;
            };
            Settings.Floods.Value = true;
            Sky.Off = false;
            _f4Sky = ReadWeathers();
            if (_f4Sky != null) _f4Sky.Set(_f4Sky.Calm, 3000f);
            return _f4Sky != null;
        }

        private IEnumerator JointFlood()
        {
            Check("J2 clear weather and no job", JointSetup() && Jobs.Now() == JobKind.None, Jobs.Debug());
            yield return Teleport(F23Street);
            if (!F23Find()) { Check("J2 the sea is nine tiles at 6.5 with a box", false, $"{_f23Tiles.Count} tiles"); yield break; }
            _f4Ears = ModPatches.Group(this, "joint1 ears", g => g.Patch(
                typeof(ModNotify).GetMethods().First(m => m.Name == "Show"), postfix: new HarmonyMethod(typeof(SelfTest), nameof(F4Ears))));
            if (!F4Roof()) { Check("J2 a roof over y 50 near the street", false, "none within 80 m"); yield break; }
            F4Stand(_f4Roof);
            F4Told.Clear();
            var replies = new List<string>();
            foreach (var line in new[] { "config disasters Flood.Length 0.5", "flood small city x5" })
            {
                ModConsole.Execute(this, Presser, line, (text, error) => replies.Add((error ? "ERROR " : "") + text));
                yield return Wait(1f);
                Info($"DATA J2 console '{line}': {string.Join(" | ", replies)}");
                replies.Clear();
            }
            Check("J2 the console sets the length", Mathf.Approximately(Settings.FloodLength.Value, 0.5f), $"{Settings.FloodLength.Value}");
            yield return Until(() => FloodEvent.Run != null, 5f, new Outcome());
            var run = FloodEvent.Run;
            Check("J2 the console starts the flood", run != null && run.Plan.Size == FloodSize.Small && !run.Plan.Village, FloodEvent.LastRefusal ?? "");
            if (run == null) yield break;
            float t0 = Time.realtimeSinceStartup;
            var phases = new List<FloodPhase> { FloodPhase.Warning };
            var made = new List<Tracked>();
            double highest = 0;
            bool floated = false;
            while (FloodEvent.Run != null && Time.realtimeSinceStartup - t0 < 280f)
            {
                if (run.Phase != phases[phases.Count - 1])
                {
                    phases.Add(run.Phase);
                    Info($"DATA J2 {run.Phase} after {Time.realtimeSinceStartup - t0:F0} s, level {ModSea.Level:F1}");
                }
                highest = Math.Max(highest, ModSea.Level);
                if (!floated && run.Phase >= FloodPhase.Streets && ModSea.Level >= 40)
                {
                    floated = true;
                    var at = new Vector3(F23Street.x, (float)ModSea.Level + 1.5f, F23Street.z);
                    yield return Spawn(MotorBoat, at, made, "flood boat", asSceneObject: false);
                    var boat = made.Count > 0 && made[0].Original ? made[0].Original.GetComponent<PlayerVehicle>() : null;
                    Check("J2 a motorboat is spawned on the flood", boat);
                    if (!boat) continue;
                    yield return Wait(12f);
                    float over = boat ? boat.transform.position.y - (float)ModSea.Level : -99f, up = boat ? boat.transform.up.y : 0f;
                    Check("J2 the boat floats on the raised water", boat && Mathf.Abs(over) <= 2f && up > 0.6f,
                          $"level {ModSea.Level:F1}, boat {over:F2} m over it, up {up:F2}");
                    if (boat)
                    {
                        var p = boat.transform.position;
                        yield return Pin(p + new Vector3(12f, 8f, -12f), p);
                        yield return Shot("J-boat-on-flood");
                        Unpin();
                    }
                    continue;
                }
                yield return null;
            }
            Info($"DATA J2 the flood took {Time.realtimeSinceStartup - t0:F0} s, highest {highest:F2}; told: {string.Join(" | ", F4Told)}");
            Check("J2 the flood ends by itself, phases in order", FloodEvent.Run == null && phases.SequenceEqual(new[] { FloodPhase.Warning,
                  FloodPhase.Climb, FloodPhase.Streets, FloodPhase.High, FloodPhase.Fall, FloodPhase.After }), string.Join(" ", phases));
            Check("J2 the peak is 41 to 42", highest > 40.8 && highest < 42.2, $"{highest:F2}");
            var off = new Outcome();
            yield return Until(() => !Wet.HighWater.On, 130f, off);
            Check("J2 high water is off and the sea is flat", off.Ok && Math.Abs(ModSea.Level - F23Flat) < 0.01, $"level {ModSea.Level:F2}");
            Check("J2 the weather is back", Sky.State == StormState.None && !F4Storming(_f4Sky), $"{Sky.State}");
            Check("J2 the guard says nothing is lost", Wet.Guard.Lost == 0, $"{Wet.Guard.Lost} lost");
            foreach (var one in made)
            {
                var behaviour = one.Original ? one.Original.GetComponent<HawkNetworking.HawkNetworkBehaviour>() : null;
                if (behaviour && behaviour.networkObject != null) behaviour.networkObject.Destroy();
            }
        }

        private IEnumerator JointStop()
        {
            if (!_f4Sky.System || !F23Find()) { Check("J3 the flat sea is there", false); yield break; }
            yield return Teleport(F23Street);
            F4Stand(_f4Roof);
            Settings.FloodSize.Value = FloodSize.Small;
            var started = new Outcome();
            yield return F4Button(started);
            if (!started.Ok) yield break;
            var run = FloodEvent.Run;
            AccessTools.Property(typeof(FloodRun), "Age").SetValue(run, 58.0);
            run.TestFast = 20;
            var reached = new Outcome();
            yield return F4Until(FloodPhase.Streets, 60f, reached);
            run.TestFast = null;
            if (!reached.Ok) { Check("J3 Streets is reached", false, FloodEvent.Debug()); yield break; }
            yield return Wait(5f);
            double from = ModSea.Level;
            float t0 = Time.realtimeSinceStartup;
            Engine.StopAll();
            var flat = new Outcome();
            yield return Until(() => Math.Abs(ModSea.Level - F23Flat) < 0.001, 32f, flat);
            var gone = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 60f - (Time.realtimeSinceStartup - t0), gone);
            Check("J3 Stop all: the sea is flat within 32 s", flat.Ok, $"from {from:F1}, level {ModSea.Level:F2}");
            Check("J3 Stop all: the flood is over", gone.Ok, FloodEvent.Debug());
            Check("J3 the weather is back", Sky.State == StormState.None && !F4Storming(_f4Sky), $"{Sky.State}");
        }
    }
}
