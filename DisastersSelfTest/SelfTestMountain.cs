// A mountain flood (Mode = round, part "mountain", about 7 minutes; plan-summon-screens section 9): the page's row, then from
// the console at x5 up to the top from the city, the cellars dry, a boat afloat, a swimmer drowned and back in the snow village,
// Stop all from the top, and the save and what stands about before and after. The numbers are B791 to B795 in DisastersTests; the
// pictures "mountain-*" are for an Opus to look at.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Weather;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Wet = Disasters.Water;
using Settings = Disasters.Settings;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static readonly Vector3 SnowStop = new Vector3(-321.9f, 229.4f, 764.7f), OtherSnowStop = new Vector3(-1.1f, 247.8f, 753.8f);
        // Peaks at 225.0, the top of the range: the case with the least room.
        private const string MountainSeed = "330";
        private float _mtLongest;
        private int _mtSlow;

        private IEnumerator MountainSection()
        {
            yield return Ready();
            HookLog(null);
            Disasters.Weather.Tuning.WaveNow = 0;
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On && Engine.Vortexes.Count == 0, 90f, new Outcome());
            SummonForget();
            int swim = Settings.FloodSwim.Value;
            var made = new List<Tracked>();
            try
            {
                yield return MountainRows(made);
                Check("mountain no exception of the mod's or the test's", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                Settings.FloodSwim.Value = swim;
                SummonForget();
                Unpin();
                ShowUi(true);
                if (ModMenu.IsOpen(Presser)) ModMenu.Close(Presser);
                FloodEvent.Stop(FloodStop.Asked);
                if (Wet.HighWater.On) Wet.HighWater.End(true);
                MountainRemove(made);
                _f4Restore?.Invoke();
                _f4Restore = null;
                UnhookLog();
            }
        }

        private static void MountainRemove(List<Tracked> made)
        {
            foreach (var one in made)
            {
                var behaviour = one.Original ? one.Original.GetComponent<HawkNetworking.HawkNetworkBehaviour>() : null;
                if (behaviour && behaviour.networkObject != null) behaviour.networkObject.Destroy();
            }
            made.Clear();
        }

        private static string Standing() =>
            $"{Object.FindObjectsOfType<PlayerVehicle>().Length} vehicles, {Object.FindObjectsOfType<DynamicObject>().Length} loose things";

        // The frames of some seconds: the longest and how many took over 50 ms, added to what was seen.
        private IEnumerator Frames(float seconds)
        {
            for (float until = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < until;)
            {
                yield return null;
                _mtLongest = Mathf.Max(_mtLongest, Time.unscaledDeltaTime);
                if (Time.unscaledDeltaTime > 0.05f) _mtSlow++;
            }
        }

        private IEnumerator MountainPicture(string name, Vector3 eye, Vector3 look)
        {
            yield return Pin(eye, look);
            yield return Wait(2f);
            Info($"DATA mountain picture {name}: eye {eye:F0} looks at {look:F0}, level {ModSea.Level:F1}");
            yield return Shot("mountain-" + name);
            Unpin();
        }

        private bool Wading() => Character().GetPlayerCharacterMovement().IsInWater();

        private IEnumerator MountainRows(List<Tracked> made)
        {
            Check("M0 clear weather and no job", JointSetup() && Jobs.Now() == JobKind.None, Jobs.Debug());
            Settings.FloodSwim.Value = 0;
            yield return Teleport(City);
            var copies = new Dictionary<string, string>();
            yield return Snapshot("mountain a", copies);
            yield return Wait(8f);
            yield return Snapshot("mountain b", copies);
            string before = Standing();

            // M1: the page's row.
            var opened = new Outcome();
            yield return SummonOpen(FloodTexts.Button, opened);
            yield return SummonPick(1, "Mountain (huge)", true);
            yield return SummonLook("mountain-page", "Start", "Mountain (huge)", "Waves", "Water rises", "Stays high", "Back to normal");
            ModMenu.Close(Presser);
            SummonForget();

            // M2: up, from the city.
            var replies = new List<string>();
            ModConsole.Execute(this, Presser, "flood mountain x5 " + MountainSeed, (text, error) => replies.Add((error ? "ERROR " : "") + text));
            yield return Until(() => FloodEvent.Run != null, 5f, new Outcome());
            var run = FloodEvent.Run;
            Check("M2 the console starts a mountain flood", run != null && run.Plan.Size == FloodSize.Mountain,
                  FloodEvent.LastRefusal ?? string.Join(" | ", replies));
            if (run == null) yield break;
            float t0 = Time.realtimeSinceStartup;
            _mtLongest = 0f;
            _mtSlow = 0;
            bool half = false;
            while (FloodEvent.Run == run && run.Phase < FloodPhase.High && Time.realtimeSinceStartup - t0 < 260f)
            {
                yield return Frames(1f);
                if (!half && ModSea.Level > 100)
                {
                    half = true;
                    yield return MountainPicture("rising", new Vector3(City.x, (float)ModSea.Level + 40f, City.z - 80f), new Vector3(City.x, (float)ModSea.Level, City.z));
                }
            }
            double level = ModSea.Level;
            Info($"DATA mountain the rise: {Time.realtimeSinceStartup - t0:F0} s, longest frame {_mtLongest * 1000f:F0} ms, {_mtSlow} over 50 ms");
            Check("M2 the sea reaches the top", run.Phase == FloodPhase.High && level >= 224.5 && level <= 225.01, $"{level:F2} m, peak {run.Plan.Peak:F2}");
            if (run.Phase < FloodPhase.High) yield break;
            run.TestFast = 0;

            // M3: at the top.
            yield return Teleport(SnowStop);
            yield return Wait(5f);
            Check("M3 the snow village's stop is dry", !Wading() && Character().GetPlayerPosition().y > level,
                  $"at {Character().GetPlayerPosition():F1}, level {level:F1}");
            _mtLongest = 0f;
            _mtSlow = 0;
            yield return Frames(10f);
            Info($"DATA mountain standing at the top: longest frame {_mtLongest * 1000f:F0} ms, {_mtSlow} over 50 ms, {Standing()}");
            yield return MountainPicture("village", SnowStop + new Vector3(30f, 25f, -45f), SnowStop);
            yield return MountainPicture("out", SnowStop + new Vector3(0f, 90f, 60f), new Vector3(-300f, 225f, 300f));
            yield return MountainPicture("peak", new Vector3(-100f, 330f, 450f), OtherSnowStop);

            // M4: a boat on it.
            Vector3? sea = null;
            for (int r = 40; r <= 300 && sea == null; r += 20)
                for (int a = 0; a < 360 && sea == null; a += 30)
                {
                    var at = SnowStop + Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, r);
                    if (ModSea.Depth(at.x, at.z) > 10 && ModSea.Depth(at.x + 10, at.z) > 5 && ModSea.Depth(at.x - 10, at.z) > 5)
                        sea = new Vector3(at.x, (float)ModSea.Level + 1.5f, at.z);
                }
            Check("M4 deep water near the village", sea.HasValue);
            if (sea.HasValue)
            {
                yield return Spawn(MotorBoat, sea.Value, made, "mountain boat", asSceneObject: false);
                var boat = made.Count > 0 && made[0].Original ? made[0].Original.GetComponent<PlayerVehicle>() : null;
                yield return Wait(12f);
                float over = boat ? boat.transform.position.y - (float)ModSea.Level : -99f, up = boat ? boat.transform.up.y : 0f;
                Check("M4 a motorboat floats on it", boat && Mathf.Abs(over) <= 2.5f && up > 0.5f, $"{over:F2} m over the level, up {up:F2}");
                if (boat)
                {
                    var p = boat.transform.position;
                    yield return MountainPicture("boat", p + new Vector3(14f, 9f, -14f), p);
                }
                MountainRemove(made);
            }

            // M5: the cellars.
            var cellars = new (string Name, Vector3 At)[]
            {
                ("the haunted house's basement", new Vector3(-737f, 75f, 730f)), ("the mine", new Vector3(-727f, 77f, 1036f)),
            };
            foreach (var cellar in cellars)
            {
                yield return Teleport(cellar.At);
                yield return Wait(6f);
                var at = Character().GetPlayerPosition();
                Check($"M5 {cellar.Name} is dry", at.y < ModSea.Level && Wet.DryPlaces.Contains(at) && !Wading(),
                      $"at {at:F1}, listed dry {Wet.DryPlaces.Contains(at)}, in water {Wading()}");
                yield return Shot("mountain-cellar-" + (cellar.At.z > 900f ? "mine" : "basement"));
            }

            // M6: drowned in the city, back in the snow village.
            yield return Teleport(City);
            Settings.FloodSwim.Value = 10;
            var spot = new Vector3(City.x, (float)ModSea.Level - 0.5f, City.z);
            F4Stand(spot);
            var died = new Outcome();
            yield return Until(() => Character().IsDead(), 60f, died);
            Check("M6 a swimmer drowns", died.Ok, $"{died.Seconds:F0} s");
            Settings.FloodSwim.Value = 0;
            var back = new Outcome();
            yield return Until(() => Character() && !Character().IsDead() && Vector3.Distance(Character().GetPlayerPosition(), spot) > 20f, 60f, back);
            yield return Wait(5f);
            var here = Character().GetPlayerPosition();
            float near = Mathf.Min(Vector3.Distance(here, SnowStop), Vector3.Distance(here, OtherSnowStop));
            Check("M6 and comes back in the snow village", back.Ok && near < 40f && here.y > ModSea.Level && !Wading(), $"at {here:F1}, {near:F0} m from a stop");

            // M7: Stop all from the top: 73 s down, not 30.
            double from = ModSea.Level;
            float stopped = Time.realtimeSinceStartup;
            _mtLongest = 0f;
            _mtSlow = 0;
            Engine.StopAll();
            double fastest = 0, was = from;
            while (ModSea.Level > F23Flat + 0.001 && Time.realtimeSinceStartup - stopped < 90f)
            {
                yield return Frames(2f);
                fastest = Math.Max(fastest, (was - ModSea.Level) / 2);
                was = ModSea.Level;
            }
            float took = Time.realtimeSinceStartup - stopped;
            Check("M7 Stop all: flat after about 73 s, never dropping like a stone", took > 60f && took < 85f && fastest < 6,
                  $"from {from:F1}: {took:F0} s, fastest {fastest:F1} m/s");
            var over_ = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 200f, over_);
            Check("M7 the flood is over", over_.Ok, $"{over_.Seconds:F0} s after flat, {Wet.Guard.Waits} still wait");
            Info($"DATA mountain the way down: longest frame {_mtLongest * 1000f:F0} ms, {_mtSlow} over 50 ms");

            // M8: all as before.
            yield return Teleport(City);
            yield return Wait(10f);
            Info($"DATA mountain in the city before: {before}; after: {Standing()}");
            Check("M8 nothing is lost", Wet.Guard.Lost == 0, $"{Wet.Guard.Lost} lost");
            yield return Snapshot("mountain c", copies);
            if (copies.Count < 3 || copies.Values.Any(v => v == null)) { Check("M8 three copies of the save", false); yield break; }
            var control = SaveDiff.Folders(copies["mountain a"], copies["mountain b"]);
            var changed = SaveDiff.Folders(copies["mountain b"], copies["mountain c"]);
            foreach (var one in changed) Info($"DATA mountain save {one.Key} {one.Value}");
            var bad = SaveDiff.Unexplained(changed, control);
            Check("M8 the save differs only by its clocks and weather", bad.Count == 0,
                  bad.Count == 0 ? $"{changed.Count} changes, all ordinary" : string.Join("; ", bad.Take(6)));
        }
    }
}
