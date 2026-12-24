// Mode = flood23: the game run of the flood's slices 2 and 3. The section drives HighWater itself, nothing else does yet.
// Sections F1 to F11, chosen by Only. "DATA F*" lines carry the numbers. Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Object = UnityEngine.Object;
using Flood = Disasters.Water;
using Sky = Disasters.Storm;
using Tuning = Disasters.Weather.Tuning;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const float F23Flat = 6.5f, F23Peak = 41.5f, F23Top = 48f;
        private static readonly Vector3 F23Street = new Vector3(-283.6f, 39.4f, -212.5f);
        private static readonly string[] F23Hooks =
        {
            "player OnEnteredWater", "player OnExitedWater", "car OnEnteredWater", "car OnExitedWater", "loose OnEnteredWater",
            "loose OnExitedWater", "player OnExitedWaterMask", "guard DynamicObject OnEnteredWater", "GetPlayerRespawnPoint",
            "GetPlayerSpawnPoint",
        };

        private sealed class F23Thing
        {
            internal string Name;
            internal GameObject Object;
            internal Vector3 At;
        }

        private BoxCollider _f23Box;
        private readonly List<Transform> _f23Tiles = new List<Transform>();
        private Vector3 _f23Size, _f23Centre;
        private MeshFilter _f23Filter;
        private Mesh _f23Mesh;
        private List<F23Thing> _f23Before;
        private readonly List<Tracked> _f23Made = new List<Tracked>();
        private Tracked _f23Car, _f23Bag, _f23Barrel;
        private static readonly Dictionary<int, string> F23Watched = new Dictionary<int, string>();
        private static readonly Dictionary<string, int> F23Events = new Dictionary<string, int>();
        private PatchGroup _f23Ears;
        private double _f23Waves = -1, _f23Now;
        private bool? _f23Traffic;
        private float _f23Still99, _f23StillMedian;

        // ------------------------------------------------------------------ the run

        private IEnumerator Flood23()
        {
            yield return Wait(5f);
            Settings.Active.Value = true;
            _activated = true;
            _f23Waves = Tuning.Waves;
            _f23Now = Tuning.WaveNow;
            Tuning.Waves = 0;
            var sky = ReadWeathers();
            if (sky != null) sky.Set(sky.Storm, 1500f);
            Info($"DATA F0 version={GameInfo.Version} flavour={GameInfo.Flavour} storm set={sky != null}");
            yield return SetTimeAndWait(DayTime);
            var traffic = Object.FindObjectOfType<TrafficManager>();
            if (traffic) { _f23Traffic = traffic.bTrafficEnabled; traffic.bTrafficEnabled = false; }
            HookLog(null);
            float began = Time.realtimeSinceStartup;
            yield return Teleport(F23Street);
            if (!F23Find()) { Check("F0 the sea is nine tiles at 6.5 with a box", false, $"{_f23Tiles.Count} tiles"); yield break; }
            yield return F23Setup();
            var copies = new Dictionary<string, string>();
            bool full = SkipSection("F10 reload") == null;
            if (full)
            {
                yield return Snapshot("flood a", copies);
                yield return Wait(8f);
                yield return Snapshot("flood b", copies);
            }
            F23Ears();
            var sections = new (string Name, Func<IEnumerator> Run, float Limit)[]
            {
                ("F1 hooks", F23Hooked, 90f), ("F2 rise", F23Rise, 220f), ("F3 pictures", F23Pictures, 120f),
                ("F4 underground", F23Under, 90f), ("F5 respawn", F23Respawn, 130f), ("F6 away", F23Away, 100f),
                ("F7 players", F23Two, 120f), ("F8 stop all", F23StopAll, 90f), ("F9 mod off", F23ModOff, 90f),
                ("F11 safety", F23Safety, 420f),
                ("F10 reload", () => F23Reload(copies), 300f),
            };
            foreach (var section in sections)
            {
                Info($"DATA F0 {section.Name} at {Time.realtimeSinceStartup - began:F0} s, level {ModSeaLevel():F1}");
                yield return Guard(section.Name, section.Run(), section.Limit);
                Unpin();
                F23Cap(false);
            }
            var silent = F23Hooks.Where(h => Flood.Fired.Count(h) == 0).ToList();
            Info("DATA F0 hooks " + string.Join(", ", F23Hooks.Select(h => $"{h} x{Flood.Fired.Count(h)}")));
            if (full) Check("F0 every hook fired", silent.Count == 0, silent.Count == 0 ? "" : "silent: " + string.Join(", ", silent));
            else Info("DATA F0 silent hooks " + (silent.Count == 0 ? "none" : string.Join(", ", silent)));
            Check("F0 the guard gave nothing up as lost", Flood.Guard.Lost == 0, $"{Flood.Guard.Lost}");
            UnhookLog();
            CheckShaders("F0");
            Check("F0 no exception of the mod's or the test's", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? "");
            Info($"DATA F0 done in {Time.realtimeSinceStartup - began:F0} s, all exceptions {_allExceptions}");
        }

        private static double ModSeaLevel() => Sea.Level;

        // Safe to call any number of times.
        private void RestoreFlood23()
        {
            if (_f23Waves < 0) return;
            if (Flood.HighWater.On) Flood.HighWater.End(true);
            Tuning.Waves = _f23Waves;
            Tuning.WaveNow = _f23Now;
            _f23Waves = -1;
            var traffic = Object.FindObjectOfType<TrafficManager>();
            if (traffic && _f23Traffic != null) traffic.bTrafficEnabled = _f23Traffic.Value;
            _f23Ears?.Harmony.UnpatchSelf();
            _f23Ears = null;
            F23Cap(false);
            _skyBack?.Invoke();
            _skyBack = null;
            CleanSpawned();
        }

        private bool _f23Uncapped;
        private int _f23Vsync, _f23Target;

        private void F23Cap(bool off)
        {
            if (off)
            {
                if (!_f23Uncapped) { _f23Vsync = QualitySettings.vSyncCount; _f23Target = Application.targetFrameRate; }
                _f23Uncapped = true;
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
            }
            else if (_f23Uncapped)
            {
                _f23Uncapped = false;
                QualitySettings.vSyncCount = _f23Vsync;
                Application.targetFrameRate = _f23Target;
            }
        }

        // ------------------------------------------------------------------ the sea as the game has it

        private bool F23Find()
        {
            _f23Tiles.Clear();
            _f23Box = null;
            foreach (var water in Object.FindObjectsOfType<Water>())
            {
                var parent = water.transform.parent;
                if (!parent || parent.name != "WaterBounds") continue;
                _f23Tiles.Add(water.transform);
                var box = water.GetComponentInChildren<BoxCollider>();
                if (box && Mathf.Abs(box.bounds.center.x) <= box.bounds.extents.x && Mathf.Abs(box.bounds.center.z) <= box.bounds.extents.z)
                {
                    _f23Box = box;
                    _f23Filter = water.GetComponentInChildren<MeshFilter>();
                }
            }
            if (!_f23Box || _f23Tiles.Count != 9) return false;
            _f23Size = _f23Box.size;
            _f23Centre = _f23Box.center;
            _f23Mesh = _f23Filter ? _f23Filter.sharedMesh : null;
            Info($"DATA F0 sea box size={_f23Size:F2} centre={_f23Centre:F2} bottom={_f23Box.bounds.min.y:F2} mesh={(_f23Mesh ? _f23Mesh.name : "none")}");
            return _f23Tiles.All(t => Mathf.Abs(t.position.y - F23Flat) < 0.001f);
        }

        // The level, the tiles, the box, the mesh and the mask, all as read before the first Begin.
        private void F23Flatness(string id)
        {
            string now = $"level {Sea.Level:F3}, tiles {string.Join("/", _f23Tiles.Where(t => t).Select(t => t.position.y.ToString("F3")).Distinct())}, "
                         + (_f23Box ? $"box {_f23Box.size:F2} {_f23Box.center:F2}" : "no box")
                         + $", mesh {(_f23Filter && _f23Filter.sharedMesh ? _f23Filter.sharedMesh.name : "none")}, mask {(GameObject.Find("Disasters dry places") ? "there" : "none")}";
            Check($"{id} the sea is back at exactly 6.5 with box, mesh and mask as before",
                  Sea.Level == F23Flat && _f23Tiles.All(t => t && t.position.y == F23Flat) && _f23Box && _f23Box.size == _f23Size
                  && _f23Box.center == _f23Centre && _f23Filter && _f23Filter.sharedMesh == _f23Mesh && !GameObject.Find("Disasters dry places"), now);
        }

        // Begin when it isn't on, then the level at a rate.
        private IEnumerator F23To(string id, float level, float rate, Steps into = null)
        {
            yield return new WaitForFixedUpdate();
            if (!Flood.HighWater.On)
            {
                if (!Flood.HighWater.Begin(at => Sea.Depth(at.x, at.z) > 0.05, out var why))
                {
                    Check($"{id} high water begins", false, why);
                    yield break;
                }
            }
            Flood.SafeGround.Need = Math.Max(level, F23Peak);
            var holder = new GameObject("DisastersSelfTest step stamp");
            var stamp = holder.AddComponent<StepStamp23>();
            try
            {
                float now = (float)Sea.Level;
                while (now != level && Flood.HighWater.On)
                {
                    yield return new WaitForFixedUpdate();
                    if (into != null && stamp.Clock.IsRunning) into.Sim.Add((float)stamp.Clock.Elapsed.TotalMilliseconds);
                    now = Mathf.MoveTowards(now, level, rate * Time.fixedDeltaTime);
                    Flood.HighWater.Level(now);
                }
            }
            finally { Object.Destroy(holder); }
        }

        private sealed class StepStamp23 : MonoBehaviour
        {
            internal readonly System.Diagnostics.Stopwatch Clock = new System.Diagnostics.Stopwatch();
            private void FixedUpdate() => Clock.Restart();
        }

        private sealed class Steps
        {
            internal readonly List<float> Sim = new List<float>();
            private float At(float share) => Sim.Count == 0 ? 0f : Sim.OrderBy(x => x).ElementAt((int)(share * (Sim.Count - 1)));
            internal float P99 => At(0.99f);
            internal float Median => At(0.5f);
            public override string ToString() => $"{Sim.Count} steps, median {Median:F2} ms, p99 {P99:F2} ms, {Sim.Count(x => x > 5f)} over 5 ms";
        }

        private IEnumerator F23Steps(Steps into, float seconds)
        {
            var holder = new GameObject("DisastersSelfTest step stamp");
            var stamp = holder.AddComponent<StepStamp23>();
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                yield return new WaitForFixedUpdate();
                if (stamp.Clock.IsRunning) into.Sim.Add((float)stamp.Clock.Elapsed.TotalMilliseconds);
            }
            Object.Destroy(holder);
        }

        private float _f23Median;

        private IEnumerator F23Frames(string id, string what, float seconds = 5f)
        {
            F23Cap(true);
            var times = new List<float>();
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                times.Add(Time.unscaledDeltaTime * 1000f);
            }
            times.Sort();
            _f23Median = times.Count == 0 ? 0f : times[times.Count / 2];
            if (times.Count > 0)
                Info($"DATA {id} frame {what}: median {_f23Median:F2} ms, p95 {times[(int)(0.95 * (times.Count - 1))]:F2} ms, {times.Count} frames");
        }

        // ------------------------------------------------------------------ what there is

        private static List<PlayerVehicle> F23Vehicles() => ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
            .Where(v => v && v.gameObject.activeInHierarchy && !Candidates.TrafficDriver(v)).ToList();

        // Loose things over the flat sea, and vehicles, within 60 m of the street.
        private static List<F23Thing> F23Census()
        {
            var all = new List<F23Thing>();
            bool Near(Vector3 at) => at.y >= F23Flat && Vector3.Distance(at, F23Street) < 60f;
            foreach (var loose in Object.FindObjectsOfType<DynamicObject>())
                if (Near(loose.transform.position) && !loose.GetComponentInParent<PlayerVehicle>())
                    all.Add(new F23Thing { Name = loose.name, Object = loose.gameObject, At = loose.transform.position });
            foreach (var car in F23Vehicles())
                if (Near(car.transform.position)) all.Add(new F23Thing { Name = "vehicle " + car.name, Object = car.gameObject, At = car.transform.position });
            return all;
        }

        // By name: how many of each there are now against before; by place: how many have none of their name within 1.5 m.
        private void F23Count(string id)
        {
            if (_f23Before == null || _f23Before.Count == 0) { Skip(id + " nothing missing", "nothing was counted before"); return; }
            var own = new HashSet<string>(new[] { _f23Car, _f23Bag, _f23Barrel }.Where(t => t != null && t.Original).Select(t => t.Original.name));
            var now = F23Census();
            var missing = new List<string>();
            foreach (var group in _f23Before.GroupBy(t => t.Name))
            {
                int after = now.Count(t => t.Name == group.Key);
                if (after < group.Count()) missing.Add($"{group.Key} {group.Count()}->{after}");
            }
            var free = now.ToList();
            var off = new List<string>();
            foreach (var thing in _f23Before.Where(t => !own.Contains(t.Object ? t.Object.name : "")))
            {
                var same = free.Where(t => t.Name == thing.Name).OrderBy(t => (t.At - thing.At).sqrMagnitude).FirstOrDefault();
                if (same != null && (same.At - thing.At).magnitude <= 1.5f) free.Remove(same);
                else off.Add($"{thing.Name} from {thing.At:F0}" + (same == null ? "" : $" now {(same.At - thing.At).magnitude:F1} m off"));
            }
            Info($"DATA {id} counted before {_f23Before.Count}, now {now.Count}; names short: {missing.Count}; out of place: {off.Count}");
            foreach (var line in missing.Take(10)) Info($"DATA {id} missing {line}");
            foreach (var line in off.Take(10)) Info($"DATA {id} off {line}");
            Check($"{id} no loose thing or vehicle is missing by name", missing.Count == 0, string.Join(", ", missing.Take(6)));
            Check($"{id} nothing is over 1.5 m from its place", off.Count == 0, $"{off.Count} of {_f23Before.Count}: {string.Join("; ", off.Take(4))}");
            foreach (var (what, one) in new[] { ("own car", _f23Car), ("own bag", _f23Bag), ("own barrel", _f23Barrel) })
            {
                if (one == null) { Skip($"{id} the player's {what}", "it was never made"); continue; }
                var go = one.Now;
                Check($"{id} the player's {what} is there, over the flat sea", go && go.activeInHierarchy && go.transform.position.y >= F23Flat,
                      go ? $"at {go.transform.position:F1}, {Vector3.Distance(go.transform.position, one.From):F1} m from where it stood" : "gone");
            }
        }

        private IEnumerator F23Setup()
        {
            var character = Character();
            float feet = character.GetCenterFeetPosition().y;
            var street = new Vector3(F23Street.x, feet, F23Street.z);
            var way = new Vector3(10f, 0f, 4f).normalized;
            var side = new Vector3(-4f, 0f, 10f).normalized;
            var address = VehicleAddress(PlainCar);
            if (address != null)
            {
                yield return Spawn(address, street + way * 8f + Vector3.up * 0.3f, _f23Made, "own car", false);
                _f23Car = _f23Made.FirstOrDefault(t => t.Name == "own car");
                if (_f23Car != null) LocalPc(0).GetPlayerControllerEmployment().SetPersonalVehicle(_f23Car.Original.GetComponent<PlayerVehicle>());
                yield return Spawn(address, street - way * 10f + Vector3.up * 0.3f, _f23Made, "parked car", false);
            }
            else Skip("F0 the cars", "no plain car loaded to copy");
            yield return Spawn(Bag, street + side * 3f + Vector3.up * 0.5f, _f23Made, "own bag", false);
            yield return Spawn(Barrel, street - way * 4f + side * 2f + Vector3.up * 0.3f, _f23Made, "own barrel", false);
            _f23Bag = _f23Made.FirstOrDefault(t => t.Name == "own bag");
            _f23Barrel = _f23Made.FirstOrDefault(t => t.Name == "own barrel");
            yield return Settle(_f23Made);
            _f23Before = F23Census();
            Info($"DATA F0 counted {_f23Before.Count} within 60 m: "
                 + string.Join(", ", _f23Before.GroupBy(t => t.Name).Select(g => $"{g.Key} x{g.Count()}")));
            var still = new Steps();
            yield return F23Steps(still, 10f);
            _f23Still99 = still.P99;
            _f23StillMedian = still.Median;
            Info($"DATA F0 still sea: {still}");
            yield return F23Frames("F0", "still sea, one player", 4f);
            F23Cap(false);
        }

        // ------------------------------------------------------------------ who heard what

        private static void F23Heard(Component who, string what)
        {
            var root = who.transform;
            while (root && !F23Watched.ContainsKey(root.gameObject.GetInstanceID())) root = root.parent;
            if (!root) return;
            string key = $"{F23Watched[root.gameObject.GetInstanceID()]} {what}";
            F23Events[key] = F23Events.TryGetValue(key, out var n) ? n + 1 : 1;
        }

        private static void F23InPlayer(PlayerCharacterMovement __instance) => F23Heard(__instance, "entered");
        private static void F23OutPlayer(PlayerCharacterMovement __instance) => F23Heard(__instance, "exited");
        private static void F23InLoose(DynamicObject __instance) => F23Heard(__instance, "entered");
        private static void F23OutLoose(DynamicObject __instance) => F23Heard(__instance, "exited");
        private static void F23InCar(PlayerVehicleMovement __instance) => F23Heard(__instance, "entered");
        private static void F23OutCar(PlayerVehicleMovement __instance) => F23Heard(__instance, "exited");

        private void F23Ears()
        {
            _f23Ears = ModPatches.Group(this, "flood23 ears", g =>
            {
                void Hook(Type type, string method, string mine) =>
                    g.Patch(g.Method(type, method, typeof(Water), typeof(Collider)), postfix: new HarmonyMethod(typeof(SelfTest), mine));
                Hook(typeof(PlayerCharacterMovement), "OnEnteredWater", nameof(F23InPlayer));
                Hook(typeof(PlayerCharacterMovement), "OnExitedWater", nameof(F23OutPlayer));
                Hook(typeof(DynamicObject), "OnEnteredWater", nameof(F23InLoose));
                Hook(typeof(DynamicObject), "OnExitedWater", nameof(F23OutLoose));
                Hook(typeof(PlayerVehicleMovement), "OnEnteredWater", nameof(F23InCar));
                Hook(typeof(PlayerVehicleMovement), "OnExitedWater", nameof(F23OutCar));
            });
            Check("F0 the test's own water patches apply", _f23Ears.Active, _f23Ears.Error);
        }

        // ------------------------------------------------------------------ F1, F2

        private IEnumerator F23Hooked()
        {
            yield return F23To("F1", F23Flat, 1f);
            if (!Flood.HighWater.On) yield break;
            Check("F1 the mod's patch group is active and high water is on", Flood.HighWater.On);
            Info($"DATA F1 dry volumes {Flood.DryPlaces.Count}, guard remembers {Flood.Guard.Count}");
            yield return F23To("F1", F23Peak, 8f);
            yield return Wait(4f);
            yield return F23To("F1", F23Flat, 8f);
            yield return Wait(4f);
            foreach (var hook in F23Hooks.Take(6).Concat(new[] { "guard DynamicObject OnEnteredWater" }))
                Check($"F1 hook {hook}", Flood.Fired.Count(hook) > 0, $"x{Flood.Fired.Count(hook)}");
            yield return Teleport(F23Street);
        }

        private IEnumerator F23Rise()
        {
            F23Watched.Clear();
            F23Events.Clear();
            var watched = new List<(string, GameObject)> { ("player", Character().gameObject) };
            foreach (var one in _f23Made.Where(t => t.Now)) watched.Add((one.Name, one.Now));
            foreach (var (name, go) in watched) F23Watched[go.GetInstanceID()] = name;
            var up = new Steps();
            float t0 = Time.realtimeSinceStartup;
            yield return F23To("F2", F23Peak, 0.3f, up);
            if (!Flood.HighWater.On) yield break;
            yield return Wait(3f);
            Info($"DATA F2 rose in {Time.realtimeSinceStartup - t0:F0} s: {up}; events {string.Join(", ", F23Events.Select(e => $"{e.Key} x{e.Value}"))}");
            int Times(string what) => F23Events.TryGetValue(what, out var c) ? c : 0;
            Check("F2 one enter each while rising", watched.All(w => Times(w.Item1 + " entered") == 1),
                  string.Join(", ", watched.Select(w => $"{w.Item1} {Times(w.Item1 + " entered")}")));
            Check("F2 no exit while rising", !F23Events.Keys.Any(k => k.EndsWith("exited")),
                  string.Join(", ", watched.Select(w => $"{w.Item1} {Times(w.Item1 + " exited")}")));
            Check("F2 the sea stands at the peak", Math.Abs(Sea.Level - F23Peak) < 0.01 && _f23Tiles.All(t => Mathf.Abs(t.position.y - F23Peak) < 0.01f),
                  $"level {Sea.Level:F3}");
            Check("F2 physics steps as with the still sea (p99 at most 1 ms over)", up.Sim.Count > 0 && up.P99 <= _f23Still99 + 1f,
                  $"p99 {up.P99:F2} against {_f23Still99:F2} ms, median {up.Median:F2} against {_f23StillMedian:F2}");
            // No hole over the city: the middle tile is the one closed quad, and a ray-free look: its mesh spans the island.
            var mesh = _f23Filter ? _f23Filter.sharedMesh : null;
            Check("F2 the middle tile is closed over the city (the mod's one quad)", mesh && mesh != _f23Mesh && mesh.triangles.Length == 6,
                  mesh ? $"'{mesh.name}', {mesh.triangles.Length / 3} triangles, {mesh.bounds.size.x:F0} m wide" : "no mesh");
            Tuning.Waves = 1;
            Tuning.WaveNow = 2;
            var drawn = new Outcome();
            yield return Until(() => Sea.Drawn, 25f, drawn);
            yield return Wait(10f);
            var barrel = _f23Barrel?.Now;
            if (!drawn.Ok || !barrel || !barrel.activeInHierarchy) { Skip("F2 the barrel moves with the waves", drawn.Ok ? "no barrel" : "the waves didn't come up"); yield break; }
            float low = float.MaxValue, high = float.MinValue, until = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < until && barrel)
            {
                low = Mathf.Min(low, barrel.transform.position.y);
                high = Mathf.Max(high, barrel.transform.position.y);
                yield return null;
            }
            Check("F2 the barrel moves over 0.2 m up and down within 3 s", high - low > 0.2f, $"{high - low:F2} m at y {low:F1} to {high:F1}, level {Sea.Level:F1}");
        }

        // ------------------------------------------------------------------ F3 pictures

        private IEnumerator F23Shot(string name, Vector3 eye, Vector3 look)
        {
            if (!Ground.Terrain(look.x, look.z, out _)) { Skip("F3 picture " + name, $"no terrain loaded at {look:F0}"); yield break; }
            yield return Pin(eye, look);
            yield return Wait(1.5f);
            Info($"DATA F3 picture {name}: eye {eye:F0} looks at {look:F0}, level {Sea.Level:F1}, waves drawn {Sea.Drawn}");
            yield return Shot("F-" + name);
            Unpin();
        }

        private IEnumerator F23Pictures()
        {
            yield return F23To("F3", F23Peak, 8f);
            yield return SetTimeAndWait(DayTime);
            Tuning.Waves = 1;
            Tuning.WaveNow = 2;
            yield return Teleport(F23Street);
            yield return F23Shot("street-along", new Vector3(-283.6f, 45f, -212.5f), new Vector3(-263.6f, 40.5f, -204.5f));
            yield return F23Shot("street-across", new Vector3(-279f, 45f, -224f), new Vector3(-288f, 40.5f, -201f));
            yield return F23Shot("shore-beach", new Vector3(-100f, 46f, -500f), new Vector3(-100f, 41f, -420f));
            yield return F23Shot("shore-above", new Vector3(-100f, 190f, -620f), new Vector3(-100f, 41f, -440f));
            var village = new Vector3(332f, 40f, 132f);
            yield return Teleport(new Vector3(332f, F23Peak, 132f));
            yield return F23Shot("village", village + new Vector3(-30f, 14f, -30f), village);
        }

        // ------------------------------------------------------------------ F4 underground

        private IEnumerator F23Under()
        {
            yield return F23To("F4", F23Peak, 8f);
            yield return Teleport(new Vector3(-299f, F23Peak, -14.5f));
            var loaded = new Outcome();
            yield return Until(() => Enumerable.Range(0, UnityEngine.SceneManagement.SceneManager.sceneCount)
                .Select(UnityEngine.SceneManagement.SceneManager.GetSceneAt).Any(s => s.isLoaded && s.name.Contains("City_Underground")), 30f, loaded);
            if (!loaded.Ok) { Skip("F4 the underground", "its scene didn't load in 30 s"); yield break; }
            if (!Physics.Raycast(new Vector3(-299f, 34f, -14.5f), Vector3.down, out var hit, 6f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                || hit.point.y < 29f || hit.point.y > 32f)
            {
                Skip("F4 the underground", hit.collider ? $"floor at y {hit.point.y:F1}, not 29 to 32" : "no floor under (-299, 34, -14.5)");
                yield break;
            }
            var floor = hit.point;
            var character = Character();
            character.SetPlayerPositionAndRotation(floor + Vector3.up * 0.3f, character.GetPlayerRotation(), true);
            yield return Wait(4f);
            var movement = Character().GetPlayerCharacterMovement();
            var here = Character().GetPlayerPosition();
            if (Vector3.Distance(here, floor) > 3f) { Skip("F4 the underground", $"the player didn't stay down there: {here:F1}"); yield break; }
            Check("F4 underground: a dry volume holds the player, and they are not in water",
                  Flood.DryPlaces.Contains(here) && !movement.IsInWater() && !Character().IsDead(),
                  $"at {here:F1}, dry {Flood.DryPlaces.Contains(here)}, in water {movement.IsInWater()}, level {Sea.Level:F1}");
            int hidden = DryView.Hidden;
            yield return SetTimeAndWait(DayTime);
            yield return Pin(floor + Vector3.up * 1.6f, new Vector3(-296.9f, floor.y + 1f, -5f));
            yield return Wait(1.5f);
            yield return Shot("F-underground");
            Unpin();
            Check("F4 a camera down there sees no sea", DryView.Hidden > hidden, $"{DryView.Hidden - hidden} renders without the tiles");
            // Out again, into the water over the street above.
            yield return new WaitForFixedUpdate();
            var outside = new Vector3(-299f, F23Peak - 1f, -14.5f);
            Character().SetPlayerPositionAndRotation(outside, Character().GetPlayerRotation(), true);
            yield return Wait(2.5f);
            var there = Character().GetPlayerPosition();
            Check("F4 outside again: in water, alive after 2.5 s", Character().GetPlayerCharacterMovement().IsInWater() && !Character().IsDead(),
                  $"at {there:F1}, dead {Character().IsDead()}");
        }

        // ------------------------------------------------------------------ F5 respawn

        // Held under the surface until the game drowns them, then wherever the game brings them back.
        private IEnumerator F23Drown(string where, Vector3 spot, float level)
        {
            yield return F23To("F5", level, 8f);
            if (!Flood.HighWater.On) { Skip("F5 " + where, "high water didn't begin"); yield break; }
            yield return Teleport(new Vector3(spot.x, level, spot.z));
            if (!Ground.Terrain(spot.x, spot.z, out var h) || h > level - 2.5) { Skip("F5 " + where, "no flooded street there"); yield break; }
            float y = Mathf.Max((float)h + 0.8f, level - 3f);
            int stopBefore = Flood.SafeRespawn.Last, fired = Flood.Fired.Count("GetPlayerRespawnPoint");
            float t0 = Time.realtimeSinceStartup;
            while (!Character().IsDead() && Time.realtimeSinceStartup - t0 < 20f)
            {
                yield return new WaitForFixedUpdate();
                Character().SetPlayerPositionAndRotation(new Vector3(spot.x, y, spot.z), Character().GetPlayerRotation(), true);
            }
            if (!Character().IsDead()) { Skip("F5 " + where, "the player didn't drown in 20 s held under water"); yield break; }
            Info($"DATA F5 {where}: drowned after {Time.realtimeSinceStartup - t0:F1} s");
            var back = new Outcome();
            yield return Until(() => Character() && !Character().IsDead() && Vector3.Distance(Character().GetPlayerPosition(), new Vector3(spot.x, y, spot.z)) > 8f, 45f, back);
            if (!back.Ok) { Check($"F5 {where}: the drowned player comes back elsewhere", false, "45 s"); yield break; }
            yield return Wait(3f);
            var at = Character().GetPlayerPosition();
            var feet = Character().GetCenterFeetPosition();
            bool ground = Physics.Raycast(feet + Vector3.up, Vector3.down, out var hit, 3f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);
            bool wet = Character().GetPlayerCharacterMovement().IsInWater();
            Check($"F5 {where}: comes back on dry ground above the peak", ground && !wet && feet.y > level && !Character().IsDead(),
                  $"at {at:F1}, level {level:F1}, in water {wet}, ground {(ground ? hit.point.y.ToString("F1") : "none")}, stop {Flood.SafeRespawn.Last} "
                  + $"(before {stopBefore}), hook x{Flood.Fired.Count("GetPlayerRespawnPoint") - fired}");
        }

        private IEnumerator F23Respawn()
        {
            yield return F23Drown("village street at 42", new Vector3(332f, 0f, 132f), 42f);
            yield return F23Drown("city street at 48", F23Street, F23Top);
            yield return Teleport(F23Street);
        }

        // ------------------------------------------------------------------ F6 away

        private IEnumerator F23Away()
        {
            yield return F23To("F6", F23Peak, 8f);
            yield return Teleport(F23Street);
            int before = Flood.Guard.Count, lost = Flood.Guard.Lost;
            if (before == 0) { Skip("F6 away and back", "the guard remembers nothing"); yield break; }
            var here = F23Scenes();
            yield return Teleport(F23Street + new Vector3(600f, F23Peak - F23Street.y, 0f));
            yield return Wait(5f);
            int away = Flood.Guard.Count;
            var unloaded = here.Except(F23Scenes()).ToList();
            yield return Teleport(F23Street);
            // Longer than the 10 s after which a thing missing from a loaded scene is lost.
            yield return Wait(13f);
            if (unloaded.Count == 0) Skip("F6 a scene by the street unloads and loads again", "none unloaded 600 m away");
            else
            {
                var back = F23Scenes();
                Check("F6 a scene by the street unloads and loads again", unloaded.All(back.Contains), $"{unloaded.Count} unloaded, as {unloaded[0]}");
            }
            Info($"DATA F6 guard remembers {before}, away {away}, back {Flood.Guard.Count}, lost {Flood.Guard.Lost}");
            Check("F6 nothing is lost by going 600 m away and back", Flood.Guard.Lost == lost, $"{Flood.Guard.Lost - lost} lost of {before}");
        }

        private static HashSet<string> F23Scenes() => new HashSet<string>(Enumerable.Range(0, UnityEngine.SceneManagement.SceneManager.sceneCount)
            .Select(UnityEngine.SceneManagement.SceneManager.GetSceneAt).Where(s => s.isLoaded).Select(s => s.name));

        // ------------------------------------------------------------------ F7 two players

        private IEnumerator F23Two()
        {
            yield return F23To("F7", F23Peak, 8f);
            if (!Flood.HighWater.On) { Skip("F7 two players", "high water didn't begin"); yield break; }
            yield return Teleport(F23Street);
            var join = new Outcome();
            yield return JoinLocalPlayer(join);
            if (!join.Ok) { Skip("F7 two players", join.Detail ?? "the second player didn't join"); yield return DropJoinedPlayers(); yield break; }
            yield return Wait(10f);
            var medians = new float[3];
            var steps = new Steps[3];
            for (int i = 0; i < 3; i++)
            {
                Tuning.Waves = i == 1 ? 1 : 0;
                Tuning.WaveNow = i == 1 ? 2 : 0;
                yield return Wait(8f);
                if (i == 1 && !Sea.Drawn) { Skip("F7 frame times with our sea", "our sea isn't drawn"); break; }
                yield return F23Frames("F7", i == 1 ? "two players, our sea" : "two players, the game's tiles");
                medians[i] = _f23Median;
                steps[i] = new Steps();
                yield return F23Steps(steps[i], 5f);
                Info($"DATA F7 {(i == 1 ? "our sea" : "without")}: {steps[i]}; still one player p99 {_f23Still99:F2}");
            }
            if (steps[2] != null)
            {
                float without = (medians[0] + medians[2]) / 2f;
                Check("F7 our sea costs two players at most 0.5 ms a frame (median)", medians[1] - without <= 0.5f,
                      $"{medians[1]:F2} against {medians[0]:F2} and {medians[2]:F2} ms");
                Check("F7 p99 physics step at most 1 ms over", steps[1].P99 - (steps[0].P99 + steps[2].P99) / 2f <= 1f,
                      $"{steps[1].P99:F2} against {steps[0].P99:F2} and {steps[2].P99:F2} ms");
            }
            F23Cap(false);
            Tuning.Waves = 1;
            Tuning.WaveNow = 2;
            yield return DropJoinedPlayers();
        }

        // ------------------------------------------------------------------ F8, F9 the ways it ends

        private IEnumerator F23Ends(string id, Action how, Action undo)
        {
            yield return F23To(id, F23Peak, 8f);
            if (!Flood.HighWater.On) yield break;
            yield return Teleport(F23Street);
            yield return Wait(3f);
            float from = (float)Sea.Level, t0 = Time.realtimeSinceStartup;
            how();
            var flat = new Outcome();
            yield return Until(() => Sea.Level == F23Flat, 45f, flat);
            var over = new Outcome();
            yield return Until(() => !Flood.HighWater.On, 30f, over);
            undo?.Invoke();
            Info($"DATA {id} from {from:F1}: flat after {flat.Seconds:F1} s, everything back after {Time.realtimeSinceStartup - t0:F1} s, "
                 + $"putting {Flood.HighWater.Putting ?? "none"}, guard {Flood.Guard.Count}");
            Check($"{id} flat after about 30 s", flat.Ok && flat.Seconds > 25f && flat.Seconds < 36f, $"{flat.Seconds:F1} s from {from:F1}");
            Check($"{id} high water is over", over.Ok, $"putting {Flood.HighWater.Putting}, guard {Flood.Guard.Count}");
            yield return Teleport(F23Street);
            yield return Wait(3f);
            F23Flatness(id);
            F23Count(id);
        }

        private IEnumerator F23StopAll() => F23Ends("F8", Engine.StopAll, null);

        private IEnumerator F23ModOff() => F23Ends("F9", () => Settings.Active.Value = false, () => Settings.Active.Value = true);

        // ------------------------------------------------------------------ F11 what mustn't vanish

        private IEnumerator F23Safety()
        {
            var made = new List<Tracked>();
            Tuning.Waves = 0;
            if (Flood.HighWater.On)
            {
                Flood.HighWater.End(true);
                yield return Until(() => !Flood.HighWater.On, 30f, new Outcome());
            }
            yield return F23Thrown(made);
            yield return F23Surf(made);
            yield return F23Waiting();
            Remove(made);
            Tuning.Waves = 1;
            yield return Teleport(F23Street);
        }

        // Something that comes into the raised sea from above, over open water.
        private IEnumerator F23Thrown(List<Tracked> made)
        {
            // A stop with over 3 m of sea within 30 m: at (555.3, -1194.7) the nearest is 180 m off.
            var stop = new Vector3(819.9f, 9.2f, -227.3f);
            yield return Teleport(stop);
            Vector3? sea = null;
            for (float far = 30f; far <= 150f && sea == null; far += 10f)
                for (int turn = 0; turn < 16 && sea == null; turn++)
                {
                    float x = stop.x + far * Mathf.Cos(turn * Mathf.PI / 8f), z = stop.z + far * Mathf.Sin(turn * Mathf.PI / 8f);
                    if (Sea.Depth(x, z) > 3.0) sea = new Vector3(x, F23Peak + 3f, z);
                }
            if (sea == null) { Skip("F11 thrown into the raised sea", "no open sea within 150 m of the stop"); yield break; }
            yield return F23To("F11", F23Peak, 8f);
            if (!Flood.HighWater.On) yield break;
            int before = Flood.Guard.Count;
            yield return Spawn(Barrel, sea.Value, made, "thrown barrel", false);
            var thrown = made.FirstOrDefault(t => t.Name == "thrown barrel");
            if (thrown == null) yield break;
            yield return Wait(8f);
            Check("F11 the guard keeps what is thrown into the raised sea", Flood.Guard.Count > before && thrown.Now,
                  $"remembers {before}, then {Flood.Guard.Count}");
            Flood.HighWater.End(true);
            var over = new Outcome();
            yield return Until(() => !Flood.HighWater.On && Flood.Guard.Waits == 0, 40f, over);
            yield return Wait(8f);
            var go = thrown.Now;
            Check("F11 what was thrown into the raised sea is there afterwards, over the flat sea",
                  go && go.activeInHierarchy && go.transform.position.y >= F23Flat,
                  go ? $"at {go.transform.position:F1}, {Flood.Guard.Waits} waiting" : "gone");
        }

        // A car with its wheels in the surf as the water rises, with the player in it on the bed as it ends.
        private IEnumerator F23Surf(List<Tracked> made)
        {
            yield return Teleport(new Vector3(-100f, 45f, -430f));
            Vector3? beach = null;
            for (float x = -100f; x <= -20f && beach == null; x += 10f)
                for (float z = -540f; z <= -330f && beach == null; z += 2f)
                    if (Disasters.Ground.Terrain(x, z, out var h) && h > 5.5 && h < 6.0) beach = new Vector3(x, (float)h, z);
            var address = VehicleAddress(PlainCar);
            if (beach == null || address == null) { Skip("F11 the car in the surf", beach == null ? "no beach found" : "no plain car to copy"); yield break; }
            yield return Teleport(beach.Value + Vector3.up * 2f);
            yield return Spawn(address, beach.Value + Vector3.up * 0.8f, made, "surf car", false);
            var one = made.FirstOrDefault(t => t.Name == "surf car");
            if (one == null) yield break;
            yield return Wait(4f);
            if (!one.Original) { Skip("F11 the car in the surf", "the spawned car was gone after 4 s"); yield break; }
            var car = one.Original.GetComponent<PlayerVehicle>();
            var movement = car.GetVehicleMovementBase();
            if (!movement.IsInWater()) { Skip("F11 the car in the surf", $"it isn't in the water at {car.transform.position:F1}"); yield break; }
            float deep = movement.GetDeepInWater();
            Character().SetPlayerPositionAndRotation(car.transform.position + Vector3.up * 2.5f, car.transform.rotation, true);
            yield return Wait(2f);
            car.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            var seated = new Outcome();
            yield return Until(() => Presser.IsSeated == true, 10f, seated);
            yield return F23To("F11", F23Peak, 8f);
            if (!Flood.HighWater.On) yield break;
            yield return Wait(8f);
            Check("F11 the car that stood in the surf is there under the raised sea", car && car.gameObject.activeInHierarchy,
                  $"{deep:F1} m deep at the start, " + (car ? $"now at {car.transform.position:F1}" : "gone"));
            if (!car) yield break;
            bool occupied = Candidates.Occupied(car);
            float y = car.transform.position.y;
            Flood.HighWater.End(true);
            var over = new Outcome();
            yield return Until(() => !Flood.HighWater.On, 40f, over);
            yield return Wait(6f);
            if (!seated.Ok || !occupied || !car || car.transform.position.y >= 4f)
                Skip("F11 the occupied car on the bed", !seated.Ok || !occupied ? "the player didn't stay in it" : $"it wasn't on the bed (y {y:F1})");
            else
            {
                Check("F11 an occupied car on the bed at the end is kept and waits for its driver",
                      car.gameObject.activeInHierarchy && Flood.Guard.Waits > 0, $"at {car.transform.position:F1}, {Flood.Guard.Waits} waiting");
                car.GetActionEnterExitInteract().RequestExit(LocalPc(0));
            }
            var dry = new Outcome();
            yield return Until(() => car && car.transform.position.y >= 4f && Flood.Guard.Waits == 0, 45f, dry);
            yield return Wait(5f);
            Check("F11 the car is there afterwards, out of the deep", car && car.gameObject.activeInHierarchy && car.transform.position.y >= 4f,
                  car ? $"at {car.transform.position:F1}, {Flood.Guard.Waits} waiting" : "gone");
        }

        // "Stop all" while the put-back waits for what a camera sees.
        private IEnumerator F23Waiting()
        {
            var parked = _f23Made.FirstOrDefault(t => t.Name == "parked car")?.Now;
            yield return Teleport(F23Street);
            if (!parked || !parked.activeInHierarchy) { Skip("F11 Stop all while the put-back waits", "no parked car"); yield break; }
            var from = parked.transform.position;
            yield return F23To("F11", F23Peak, 8f);
            if (!Flood.HighWater.On) yield break;
            yield return Wait(3f);
            parked.transform.position = from + new Vector3(0f, 0.5f, 6f);
            yield return Pin(from + new Vector3(10f, 8f, 3f), from);
            Flood.HighWater.End(false);
            yield return Wait(3f);
            if (Flood.HighWater.Putting != "MoveBack")
                Skip("F11 Stop all while the put-back waits", $"it didn't wait: {Flood.HighWater.Putting ?? "over"}");
            else
            {
                Engine.StopAll();
                var over = new Outcome();
                yield return Until(() => !Flood.HighWater.On, 5f, over);
                Check("F11 Stop all ends a put-back that waits for a view", over.Ok, $"putting {Flood.HighWater.Putting ?? "none"}");
            }
            Unpin();
            Flood.HighWater.End(true);
            yield return Until(() => !Flood.HighWater.On && Flood.Guard.Waits == 0, 30f, new Outcome());
            Check("F11 the parked car is there", parked && parked.activeInHierarchy && parked.transform.position.y >= F23Flat,
                  parked ? $"at {parked.transform.position:F1}, {Vector3.Distance(parked.transform.position, from):F1} m from where it stood" : "gone");
            F23Flatness("F11");
        }

        // ------------------------------------------------------------------ F10 reload

        private IEnumerator F23Reload(Dictionary<string, string> copies)
        {
            yield return F23To("F10", 30f, 8f);
            if (!Flood.HighWater.On) yield break;
            var back = new Outcome();
            yield return ReloadWorld(back);
            Check("F10 the world loads again", back.Ok, back.Detail ?? "");
            if (!back.Ok) yield break;
            _f23Made.Clear();
            _spawned.Clear();
            _tracked.Clear();
            _f23Car = _f23Bag = _f23Barrel = null;
            yield return Wait(10f);
            if (!F23FindAgain()) { Check("F10 the new world's sea is nine tiles", false, $"{_f23Tiles.Count}"); yield break; }
            Check("F10 high water is off in the new world", !Flood.HighWater.On && double.IsNaN(Flood.SafeGround.Need));
            F23Flatness("F10");
            yield return new WaitForFixedUpdate();
            bool again = Flood.HighWater.Begin(at => Sea.Depth(at.x, at.z) > 0.05, out var why);
            Check("F10 high water can begin again", again, why ?? "");
            if (again)
            {
                Flood.HighWater.End(true);
                var over = new Outcome();
                yield return Until(() => !Flood.HighWater.On, 20f, over);
                Check("F10 and ends at once", over.Ok);
            }
            yield return Teleport(F23Street);
            yield return Snapshot("flood c", copies);
            if (copies.Count < 3 || copies.Values.Any(v => v == null)) { Check("F10 three copies of the save", false); yield break; }
            var control = SaveDiff.Folders(copies["flood a"], copies["flood b"]);
            var changed = SaveDiff.Folders(copies["flood b"], copies["flood c"]);
            foreach (var one in control) Info($"DATA F10 control {one.Key} {one.Value}");
            foreach (var one in changed) Info($"DATA F10 after {one.Key} {one.Value}");
            var bad = SaveDiff.Unexplained(changed, control);
            foreach (var one in bad.Take(20)) Info($"DATA F10 UNEXPLAINED {one}");
            Check("F10 the save differs only as it does without a flood", bad.Count == 0,
                  bad.Count == 0 ? $"{changed.Count} changes, all ordinary" : string.Join("; ", bad.Take(6)));
        }

        // A new world has new objects: the values to compare with stay those of the first one.
        private bool F23FindAgain()
        {
            var size = _f23Size;
            var centre = _f23Centre;
            var name = _f23Mesh ? _f23Mesh.name : null;
            if (!F23Find()) return false;
            Check("F10 the new world's box and mesh are as the first's", _f23Size == size && _f23Centre == centre && (_f23Mesh ? _f23Mesh.name : null) == name,
                  $"{_f23Size:F2} {_f23Centre:F2} {(_f23Mesh ? _f23Mesh.name : "none")}");
            return true;
        }
    }
}
