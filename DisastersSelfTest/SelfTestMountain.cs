// A mountain flood (Mode = round, part "mountain", about 7 minutes; plan-summon-screens section 9): the page's row, then from
// the console at x5 up to the top from the city, a boat afloat, the cellars dry, a swimmer drowned and back in the snow village,
// Stop all from the top, and the save and what stands about before and after. Part "top" (about 6 minutes) is the top alone:
// fast up, the boat, the cellars and the swimmer, Stop all. The numbers are B791 to B795 in DisastersTests; the pictures
// "mountain-*" are for an Opus to look at.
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
        // The cellars' scenes that the test itself loaded.
        private readonly List<string> _mtScenes = new List<string>();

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
                MountainUnload();
                _f4Restore?.Invoke();
                _f4Restore = null;
                UnhookLog();
            }
        }

        private IEnumerator MountainTopSection()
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
                yield return MountainTopRows(made);
                Check("top no exception of the mod's or the test's", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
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
                MountainUnload();
                _f4Restore?.Invoke();
                _f4Restore = null;
                UnhookLog();
            }
        }

        private IEnumerator MountainTopRows(List<Tracked> made)
        {
            Check("top clear weather and no job", JointSetup() && Jobs.Now() == JobKind.None, Jobs.Debug());
            Settings.FloodSwim.Value = 0;
            yield return Teleport(City);
            var replies = new List<string>();
            ModConsole.Execute(this, Presser, "flood mountain x5 " + MountainSeed, (text, error) => replies.Add((error ? "ERROR " : "") + text));
            yield return Until(() => FloodEvent.Run != null, 5f, new Outcome());
            var run = FloodEvent.Run;
            Check("top the console starts a mountain flood", (run?.Plan as FloodPlan)?.Size == FloodSize.Mountain,
                  FloodEvent.LastRefusal ?? string.Join(" | ", replies));
            if (run == null) yield break;
            run.TestFast = 20;
            yield return Until(() => FloodEvent.Run != run || run.Phase >= FloodPhase.High, 120f, new Outcome());
            run.TestFast = 0;
            double level = ModSea.Level;
            Check("top the sea is at the top", run.Phase == FloodPhase.High && level >= 224.5 && level <= 225.01, $"{level:F2} m, phase {run.Phase}");
            if (run.Phase < FloodPhase.High) yield break;
            yield return Teleport(SnowStop);
            yield return MountainTop(made);
            Engine.StopAll();
            var over = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 120f, over);
            Check("top the flood is over", over.Ok, $"{over.Seconds:F0} s, {Wet.Guard.Waits} still wait");
            Check("top few props are lost", FewLost(), $"{Wet.Guard.Lost} lost");
        }

        // The dead body of one row must not be what the next row looks at.
        private IEnumerator MountainAlive(string row)
        {
            yield return Until(() => Character() && !Character().IsDead(), 150f, new Outcome());
            Check($"{row} the player is alive", Character() && !Character().IsDead());
        }

        // M4 to M6, with the sea at the top.
        private IEnumerator MountainTop(List<Tracked> made)
        {
            // M4: a boat on it, in a loaded part, where nothing stands: elsewhere the game deletes it at once.
            yield return MountainAlive("M4");
            Vector3? sea = null;
            for (int r = 50; r <= 200 && sea == null; r += 10)
                for (int a = 0; a < 360 && sea == null; a += 10)
                {
                    var at = SnowStop + Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, r);
                    if (MountainBerth(at)) sea = new Vector3(at.x, (float)ModSea.Level + 1.5f, at.z);
                }
            Check("M4 deep water near the village", sea.HasValue);
            if (sea.HasValue)
            {
                yield return Spawn(MotorBoat, sea.Value, made, "mountain boat", asSceneObject: false);
                var boat = made.Count > 0 && made[0].Original ? made[0].Original.GetComponent<PlayerVehicle>() : null;
                var samples = new List<string>();
                int gone = -1;
                bool goneLoaded = false, loaded = PartLoaded(sea.Value);
                for (int s = 1; s <= 12; s++)
                {
                    yield return Wait(1f);
                    if (boat) loaded = PartLoaded(boat.transform.position);
                    else if (gone < 0) { gone = s; goneLoaded = loaded; }
                    samples.Add(boat ? $"{s}: {boat.transform.position.y - ModSea.Level:F2}{(loaded ? "" : " unloaded")}" : $"{s}: gone");
                }
                Info($"DATA mountain boat made at {sea.Value:F0}, each second its height over the level: {string.Join(", ", samples)}");
                float over = boat ? boat.transform.position.y - (float)ModSea.Level : -99f, up = boat ? boat.transform.up.y : 0f;
                Check("M4 a motorboat floats on it", boat && Mathf.Abs(over) <= 2.5f && up > 0.5f,
                      boat ? $"{over:F2} m over the level, up {up:F2}" : $"gone after {gone} s, part loaded {goneLoaded}");
                if (boat)
                {
                    var p = boat.transform.position;
                    yield return MountainPicture("boat", p + new Vector3(14f, 9f, -14f), p);
                }
                MountainRemove(made);
            }

            yield return MountainCellars();

            // M6: drowned over the city, back in the snow village. Never by way of the street: he drowns there at once, and the
            // game's wait is 2 s and half the depth (90 s from down there).
            yield return MountainAlive("M6");
            Settings.FloodSwim.Value = 10;
            var spot = new Vector3(City.x, (float)ModSea.Level - 0.5f, City.z);
            F4Stand(spot);
            var died = new Outcome();
            yield return Until(() => Character().IsDead(), 60f, died);
            // Sooner than that he was dead or dying before the row began.
            Check("M6 a swimmer drowns", died.Ok && died.Seconds >= 5, $"{died.Seconds:F0} s, at {Character().GetPlayerPosition():F1}");
            Settings.FloodSwim.Value = 0;
            var back = new Outcome();
            yield return Until(() => Character() && !Character().IsDead() && Vector3.Distance(Character().GetPlayerPosition(), spot) > 20f, 60f, back);
            yield return Wait(5f);
            var here = Character().GetPlayerPosition();
            float near = Mathf.Min(Vector3.Distance(here, SnowStop), Vector3.Distance(here, OtherSnowStop));
            Check("M6 and comes back in the snow village", back.Ok && near < 40f && here.y > ModSea.Level && !Wading(),
                  $"after {back.Seconds:F0} s, at {here:F1}, {near:F0} m from a stop");
        }

        private static bool MountainBerth(Vector3 at)
        {
            if (ModSea.Depth(at.x, at.z) <= 8) return false;
            foreach (var (dx, dz) in new[] { (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1) })
            {
                var way = new Vector2(dx, dz).normalized * 12f;
                if (ModSea.Depth(at.x + way.x, at.z + way.y) <= 4) return false;
            }
            foreach (var (dx, dz) in new[] { (15f, 15f), (15f, -15f), (-15f, 15f), (-15f, -15f) })
                if (!PartLoaded(at + new Vector3(dx, 0f, dz))) return false;
            return !Physics.CheckSphere(new Vector3(at.x, (float)ModSea.Level + 3f, at.z), 6f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);
        }

        // M5: the cellars. Each is a scene that is loaded only when someone goes in: loaded first, or the place is open deep water.
        private IEnumerator MountainCellars()
        {
            var cellars = new (string Name, string Picture, string Scene, Vector3 At)[]
            {
                ("the haunted house's basement", "basement", "Special_HauntedHouse_Basement", new Vector3(-737f, 80f, 730f)),
                ("the mine", "mine", "Special_Mine", new Vector3(-727f, 80f, 1036f)),
                ("the mountain's water tap", "watertap", "Special_Sewer_Puzzle_MountainWaterTap", new Vector3(-418.8f, 130f, 577.8f)),
            };
            foreach (var cellar in cellars)
            {
                yield return MountainAlive("M5");
                var world = UnitySingleton<WorldManager>.Instance;
                var name = world.specialScenes.FirstOrDefault(s => s != null && s.EndsWith(cellar.Scene, StringComparison.Ordinal));
                if (name == null)
                {
                    Check($"M5 {cellar.Name} is dry", false, $"the world lists no scene {cellar.Scene}");
                    continue;
                }
                if (world.LoadSpecialScene(name)) _mtScenes.Add(name);
                var loaded = new Outcome();
                yield return Until(() => F23Scenes().Any(n => n.EndsWith(cellar.Scene, StringComparison.Ordinal)), 30f, loaded);
                yield return Wait(3f);
                if (!MountainFloor(cellar.At, out var stand, out var why))
                {
                    Check($"M5 {cellar.Name} is dry", false, $"no place to stand, scene loaded {loaded.Ok}: {why}");
                    continue;
                }
                yield return Teleport(stand);
                yield return Wait(6f);
                var at = Character().GetPlayerPosition();
                bool alive = !Character().IsDead(), dry = Wet.DryPlaces.Contains(at), wading = Wading();
                Check($"M5 {cellar.Name} is dry", alive && at.y < ModSea.Level - 20 && dry && !wading && Mathf.Abs(at.y - stand.y) <= 4f,
                      $"alive {alive}, at {at:F1}, floor {stand.y:F1}, listed dry {dry}, in water {wading}");
                yield return Shot("mountain-cellar-" + cellar.Picture);
            }
            yield return Teleport(SnowStop);
            yield return Wait(2f);
            MountainUnload();
        }

        // A floor with room to stand on, listed dry, near the point. None with a floor that isn't listed is the mod's fault,
        // no floor at all the test's.
        private static bool MountainFloor(Vector3 point, out Vector3 stand, out string why)
        {
            int none = 0, wet = 0;
            stand = default;
            for (int r = 0; r <= 20; r += 4)
                for (int a = 0; a < (r == 0 ? 1 : 8); a++)
                {
                    var from = point + Quaternion.Euler(0f, a * 45f, 0f) * new Vector3(0f, 0f, r);
                    if (Physics.CheckSphere(from, 0.4f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                        || !Physics.Raycast(from, Vector3.down, out var hit, 14f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                        || hit.normal.y <= 0.9f
                        || Physics.CheckSphere(hit.point + Vector3.up * 1.2f, 0.5f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                    {
                        none++;
                        continue;
                    }
                    if (!Wet.DryPlaces.Contains(hit.point + Vector3.up))
                    {
                        wet++;
                        continue;
                    }
                    stand = hit.point;
                    why = "";
                    return true;
                }
            why = $"no floor at {none} places, a floor but not listed dry at {wet}";
            return false;
        }

        private void MountainUnload()
        {
            var world = UnitySingleton<WorldManager>.GetRawInstance();
            if (world)
                foreach (var name in _mtScenes)
                    if (F23Scenes().Any(n => name.EndsWith(n, StringComparison.Ordinal))) world.UnloadSpecialScene(name);
            _mtScenes.Clear();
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
            Check("M2 the console starts a mountain flood", (run?.Plan as FloodPlan)?.Size == FloodSize.Mountain,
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

            yield return MountainTop(made);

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
            Check("M8 few props are lost", FewLost(), $"{Wet.Guard.Lost} lost");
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
