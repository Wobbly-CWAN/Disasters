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
        private const string F23Ball = "699aa1bdd52eb604c8d90e10550c36ec", F23Cellar = "City_Underground";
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
        // The mesh itself goes with its world.
        private string _f23MeshName;
        private List<F23Thing> _f23Before;
        private readonly List<Tracked> _f23Made = new List<Tracked>();
        private Tracked _f23Car, _f23Bag, _f23Barrel, _f23Parked, _f23Stray;
        private string _f23CarAddress;
        /// <summary>Names whose number the game changes by itself: the control trip without a flood finds them.</summary>
        private HashSet<string> _f23Dice;
        private GameObject _f23Hold;
        private string _f23Loaded;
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
                ("F1 hooks", F23Hooked, 90f), ("F2 rise", F23Rise, 220f), ("F3 pictures", F23Pictures, 170f),
                ("F4 underground", F23Under, 120f), ("F5 respawn", F23Respawn, 150f), ("F6 away", F23Away, 100f),
                ("F7 players", F23Two, 120f), ("F8 stop all", F23StopAll, 320f), ("F9 mod off", F23ModOff, 320f),
                ("F11 safety", F23Safety, 440f),
                ("F10 reload", () => F23Reload(copies), 300f),
            };
            foreach (var section in sections)
            {
                Info($"DATA F0 {section.Name} at {Time.realtimeSinceStartup - began:F0} s, level {ModSeaLevel():F1}");
                yield return Guard(section.Name, section.Run(), section.Limit);
                Unpin();
                F23Cap(false);
                F23Release();
            }
            var silent = F23Hooks.Where(h => Flood.Fired.Count(h) == 0).ToList();
            Info("DATA F0 hooks " + string.Join(", ", F23Hooks.Select(h => $"{h} x{Flood.Fired.Count(h)}")));
            if (full) Check("F0 every hook fired", silent.Count == 0, silent.Count == 0 ? "" : "silent: " + string.Join(", ", silent));
            else Info("DATA F0 silent hooks " + (silent.Count == 0 ? "none" : string.Join(", ", silent)));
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
            F23Release();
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
            _f23MeshName = _f23Mesh ? _f23Mesh.name : null;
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

        // Loose things and vehicles within 60 m of the street, from a height up. The stray barrel is never counted: it may go.
        private List<F23Thing> F23Census(float over = F23Flat, Tracked skip = null)
        {
            var all = new List<F23Thing>();
            var stray = _f23Stray?.Now;
            var skipped = skip?.Now;
            bool Counts(GameObject go) => go.transform.position.y >= over && Vector3.Distance(go.transform.position, F23Street) < 60f
                                          && go != stray && go != skipped;
            foreach (var loose in Object.FindObjectsOfType<DynamicObject>())
                if (Counts(loose.gameObject) && !loose.GetComponentInParent<PlayerVehicle>())
                    all.Add(new F23Thing { Name = loose.name, Object = loose.gameObject, At = loose.transform.position });
            foreach (var car in F23Vehicles())
                if (Counts(car.gameObject)) all.Add(new F23Thing { Name = "vehicle " + car.name, Object = car.gameObject, At = car.transform.position });
            return all;
        }

        private IEnumerable<(string What, Tracked One)> F23Owned() =>
            new[] { ("own car", _f23Car), ("own bag", _f23Bag), ("own barrel", _f23Barrel) };

        // By name: as many of each as before; by place: how many have none of their name within 1.5 m.
        private void F23Count(string id, List<F23Thing> before, float over = F23Flat, bool places = true, Tracked skip = null,
                              GameObject ignorePlace = null, bool swaps = false)
        {
            if (before == null || before.Count == 0) { Skip(id + " every name's count is as before", "nothing was counted before"); return; }
            var now = F23Census(over, skip);
            if (swaps) before = F23Swaps(id, before, now);
            var differ = new List<string>();
            foreach (var name in before.Concat(now).Select(t => t.Name).Distinct().OrderBy(n => n))
            {
                int n = before.Count(t => t.Name == name), m = now.Count(t => t.Name == name);
                Info($"DATA {id} name {name} before {n} after {m}{(_f23Dice.Contains(name) ? " (the game's own dice)" : "")}");
                if (n != m && !_f23Dice.Contains(name)) differ.Add($"{name} {n}->{m}");
                // A scene thing the game swapped for a copy changes its name: where the new ones are tells.
                if (m > n)
                    foreach (var t in now.Where(t => t.Name == name)) Info($"DATA {id} more {name} at {t.At:F1}");
            }
            Check($"{id} every name's count is as before", differ.Count == 0, string.Join(", ", differ.Take(8)));
            if (!places) return;
            var own = new HashSet<string>(F23Owned().Where(o => o.One != null && o.One.Original).Select(o => o.One.Original.name));
            var free = now.ToList();
            var off = new List<string>();
            var looked = before.Where(t => !_f23Dice.Contains(t.Name) && !own.Contains(t.Object ? t.Object.name : "")
                                           && !(ignorePlace && t.Object == ignorePlace)).ToList();
            foreach (var thing in looked)
            {
                var same = free.Where(t => t.Name == thing.Name).OrderBy(t => (t.At - thing.At).sqrMagnitude).FirstOrDefault();
                if (same != null && (same.At - thing.At).magnitude <= 1.5f) free.Remove(same);
                else off.Add($"{thing.Name} from {thing.At:F0}" + (same == null ? "" : $" now {(same.At - thing.At).magnitude:F1} m off"));
            }
            foreach (var line in off.Take(10)) Info($"DATA {id} off {line}");
            if (looked.Count == 0) Skip($"{id} nothing is over 1.5 m from its place", "nothing but own things and the dice");
            else Check($"{id} nothing is over 1.5 m from its place", off.Count == 0, $"{off.Count} of {looked.Count}: {string.Join("; ", off.Take(4))}");
        }

        // The game swaps a scene's thing for a "(Clone)" when it crosses a chunk border: a missing one with an extra clone
        // at its old place is that thing. Both are taken out of what is counted; what is left of before is returned.
        private List<F23Thing> F23Swaps(string id, List<F23Thing> before, List<F23Thing> now)
        {
            var left = before.ToList();
            foreach (var thing in before)
            {
                if (left.Count(t => t.Name == thing.Name) <= now.Count(t => t.Name == thing.Name)) continue;
                var clone = now.Where(t => t.Name.EndsWith("(Clone)", StringComparison.Ordinal) && (t.At - thing.At).magnitude <= 1.5f
                                           && now.Count(n => n.Name == t.Name) > left.Count(b => b.Name == t.Name))
                    .OrderBy(t => (t.At - thing.At).sqrMagnitude).FirstOrDefault();
                if (clone == null) continue;
                Info($"DATA {id} swapped {thing.Name} from {thing.At:F1} is {clone.Name} at {clone.At:F1}");
                left.Remove(thing);
                now.Remove(clone);
            }
            return left;
        }

        // The player's own things, each by its object.
        private void F23Own(string id)
        {
            foreach (var (what, one) in F23Owned())
            {
                if (one == null) { Skip($"{id} the player's {what}", "it was never made"); continue; }
                var go = one.Now;
                Check($"{id} the player's {what} is there, over the flat sea", go && go.activeInHierarchy && go.transform.position.y >= F23Flat,
                      go ? $"at {go.transform.position:F1}, {Vector3.Distance(go.transform.position, one.From):F1} m from where it stood" : "gone");
            }
        }

        private static bool F23There(Tracked one) => one != null && one.Now && one.Now.activeInHierarchy;

        // Makes what of the player's things and the parked car isn't there, at its old spot by the street.
        private IEnumerator F23Replace(string id)
        {
            var character = Character();
            var street = new Vector3(F23Street.x, character.GetCenterFeetPosition().y, F23Street.z);
            var way = new Vector3(10f, 0f, 4f).normalized;
            var side = new Vector3(-4f, 0f, 10f).normalized;
            if (_f23CarAddress != null)
            {
                if (!F23There(_f23Car))
                {
                    yield return F23Make(id, _f23CarAddress, street + way * 8f + Vector3.up * 0.3f, "own car", t => _f23Car = t);
                    if (F23There(_f23Car)) LocalPc(0).GetPlayerControllerEmployment().SetPersonalVehicle(_f23Car.Original.GetComponent<PlayerVehicle>());
                }
                if (!F23There(_f23Parked))
                    yield return F23Make(id, _f23CarAddress, street - way * 10f + Vector3.up * 0.3f, "parked car", t => _f23Parked = t);
            }
            if (!F23There(_f23Bag))
            {
                yield return F23Make(id, Bag, street + side * 3f + Vector3.up * 0.5f, "own bag", t => _f23Bag = t);
                F23Touch(_f23Bag);
            }
            if (!F23There(_f23Barrel))
            {
                yield return F23Make(id, Barrel, street - way * 4f + side * 2f + Vector3.up * 0.3f, "own barrel", t => _f23Barrel = t);
                F23Touch(_f23Barrel);
            }
        }

        private IEnumerator F23Make(string id, string address, Vector3 at, string name, Action<Tracked> to)
        {
            Info($"DATA {id} makes the {name}");
            _f23Made.RemoveAll(t => t.Name == name);
            int before = _f23Made.Count;
            yield return Spawn(address, at, _f23Made, name, false);
            to(_f23Made.Count > before ? _f23Made[_f23Made.Count - 1] : null);
        }

        // Had in the player's hands: the player's from then on.
        private void F23Touch(Tracked one)
        {
            if (!F23There(one)) return;
            var loose = one.Now.GetComponent<DynamicObject>();
            if (loose) loose.SetLastGrabber(LocalPc(0));
            else Check($"{one.Name} can be touched", false, "no DynamicObject");
        }

        private IEnumerator F23Setup()
        {
            _f23Dice = new HashSet<string> { "CandyCane(Clone)" };
            _f23Made.Clear();
            _f23Car = _f23Bag = _f23Barrel = _f23Parked = _f23Stray = null;
            _f23CarAddress = VehicleAddress(PlainCar);
            if (_f23CarAddress == null) Skip("F0 the cars", "no plain car loaded to copy");
            yield return F23Replace("F0");
            yield return Settle(_f23Made);
            yield return F23Control();
            yield return F23Replace("F0");
            var feet = Character().GetCenterFeetPosition().y;
            yield return Spawn(Barrel, new Vector3(F23Street.x - 3f, feet + 0.3f, F23Street.z - 7f), _f23Made, "stray barrel", false);
            _f23Stray = _f23Made.FirstOrDefault(t => t.Name == "stray barrel");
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

        // The same trip as F6 without a flood: what changes in number here is the game's own doing.
        private IEnumerator F23Control()
        {
            var own = new HashSet<GameObject>(_f23Made.Where(t => t.Now).Select(t => t.Now));
            var before = F23Census().Where(t => !own.Contains(t.Object)).ToList();
            yield return Teleport(F23Street + new Vector3(600f, F23Peak - F23Street.y, 0f));
            yield return Wait(5f);
            yield return Teleport(F23Street);
            yield return Wait(13f);
            own.UnionWith(_f23Made.Where(t => t.Now).Select(t => t.Now));
            var after = F23Census().Where(t => !own.Contains(t.Object)).ToList();
            foreach (var name in before.Concat(after).Select(t => t.Name).Distinct().OrderBy(n => n))
            {
                int n = before.Count(t => t.Name == name), m = after.Count(t => t.Name == name);
                Info($"DATA F0 control name {name} before {n} after {m}");
                if (n != m) _f23Dice.Add(name);
            }
            foreach (var one in _f23Made) Info($"DATA F0 control {one.Name}: {(F23There(one) ? "there" : "gone, without a flood")}");
            Info($"DATA F0 control, {before.Count} then {after.Count} things; left out from here on: {string.Join(", ", _f23Dice)}");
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
            if (barrel)
            {
                // It has no float part: where it lies is told, not judged.
                var body = barrel.GetComponentInChildren<Rigidbody>();
                Info($"DATA F2 barrel y {barrel.transform.position.y:F2}, asleep {body && body.IsSleeping()}, kinematic {body && body.isKinematic}, level {Sea.Level:F1}");
            }
            if (!drawn.Ok) { Skip("F2 a beach ball moves with the waves", "the waves didn't come up"); yield break; }
            var balls = new List<Tracked>();
            yield return Spawn(F23Ball, new Vector3(F23Street.x + 3f, 42.5f, F23Street.z + 1f), balls, "beach ball", false);
            yield return Wait(5f);
            var ball = balls.Count > 0 ? balls[0].Now : null;
            if (!ball || !ball.activeInHierarchy) Skip("F2 a beach ball moves with the waves", "no ball");
            else
            {
                float low = float.MaxValue, high = float.MinValue, off = 0f, until = Time.realtimeSinceStartup + 3f;
                while (Time.realtimeSinceStartup < until && ball)
                {
                    float y = ball.transform.position.y;
                    low = Mathf.Min(low, y);
                    high = Mathf.Max(high, y);
                    off = Mathf.Max(off, Mathf.Abs(y - (float)Sea.Level));
                    yield return null;
                }
                Check("F2 a beach ball moves over 0.2 m up and down within 3 s, within 1.5 m of the level",
                      high - low > 0.2f && off <= 1.5f, $"{high - low:F2} m at y {low:F2} to {high:F2}, at most {off:F2} m off the level {Sea.Level:F1}");
            }
            Remove(balls);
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
            var eye = new Vector3(-140f, 47f, -500f);
            if (Physics.CheckSphere(eye, 6f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                Skip("F3 picture shore-beach", "something solid within 6 m of the eye");
            else yield return F23Shot("shore-beach", eye, new Vector3(-140f, 41f, -420f));
            yield return F23Shot("shore-above", new Vector3(-100f, 190f, -620f), new Vector3(-100f, 41f, -440f));
            var village = new Vector3(332f, 40f, 132f);
            yield return Teleport(new Vector3(332f, F23Peak, 132f));
            yield return F23Shot("village", village + new Vector3(-30f, 14f, -30f), village);
            yield return F23Shot("village-street", new Vector3(285f, 48f, 125f), new Vector3(267f, 41f, 144f));
            yield return Teleport(new Vector3(-175f, 39.5f, -100f));
            var inside = Character().GetPlayerPosition();
            float height = 42.2f;
            if (Physics.Raycast(new Vector3(inside.x, 41.1f, inside.z), Vector3.up, out var ceiling, 2f, Disasters.Ground.Solid,
                                QueryTriggerInteraction.Ignore) && ceiling.point.y < 42.45f)
                height = ceiling.point.y - 0.25f;
            var indoors = new Vector3(inside.x, height, inside.z);
            yield return F23Shot("shop", indoors, indoors + new Vector3(6f, -0.8f, 2f));
        }

        // ------------------------------------------------------------------ F4 underground

        private IEnumerator F23Under()
        {
            yield return F23To("F4", F23Peak, 8f);
            yield return Teleport(new Vector3(-299f, F23Peak, -14.5f));
            // The game's own way to hold a part of the world without a player in it: the box at the stairs of the underground.
            _f23Hold = new GameObject("DisastersSelfTest hold");
            _f23Hold.transform.position = new Vector3(-274.5f, 35f, -11.6f);
            _f23Hold.AddComponent<WorldKeepChunkLoadedLock>();
            var loaded = new Outcome();
            yield return Until(F23CellarThere, 15f, loaded);
            if (loaded.Ok) Info($"DATA F4 the lock loaded the underground after {loaded.Seconds:F1} s");
            else
            {
                var names = Object.FindObjectsOfType<SpecialSceneArea>().Where(a => a.specialScenes != null).SelectMany(a => a.specialScenes)
                    .Where(n => n != null && n.Contains(F23Cellar)).Distinct().ToList();
                if (names.Count > 0 && UnitySingleton<WorldManager>.Instance.LoadSpecialScene(names[0])) _f23Loaded = names[0];
                Info($"DATA F4 the lock didn't load it in 15 s; LoadSpecialScene of {names.FirstOrDefault() ?? "no area found"}: {_f23Loaded != null}");
                yield return Until(F23CellarThere, 30f, loaded);
            }
            if (!loaded.Ok) { Skip("F4 the underground", "its scene didn't load"); F23Release(); yield break; }
            yield return F23Cellared();
            F23Release();
        }

        private static bool F23CellarThere() => F23Scenes().Any(n => n.Contains(F23Cellar));

        private void F23Release()
        {
            if (_f23Hold) Object.Destroy(_f23Hold);
            _f23Hold = null;
            var world = UnitySingleton<WorldManager>.GetRawInstance();
            if (_f23Loaded != null && world) world.UnloadSpecialScene(_f23Loaded);
            _f23Loaded = null;
        }

        private IEnumerator F23Cellared()
        {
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
            int stop = Flood.SafeRespawn.Last;
            string far = "no stop";
            if (stop >= 0)
            {
                var place = Flood.SafeGround.Stops[stop];
                far = $"{Vector3.Distance(at, new Vector3((float)place.X, (float)place.Y, (float)place.Z)):F1} m from the stop";
            }
            bool up = Flood.HighWater.On && Math.Abs(Sea.Level - level) < 0.1;
            Check($"F5 {where}: comes back by a stop on dry ground above the peak, the sea still up",
                  up && stop >= 0 && ground && !wet && feet.y > level && !Character().IsDead(),
                  $"at {at:F1}, level {Sea.Level:F1} of {level:F1}, high water {Flood.HighWater.On}, in water {wet}, "
                  + $"ground {(ground ? hit.point.y.ToString("F1") : "none")}, stop {stop} (before {stopBefore}), {far}, "
                  + $"hook x{Flood.Fired.Count("GetPlayerRespawnPoint") - fired}");
        }

        private IEnumerator F23Respawn()
        {
            yield return F23Drown("village street at 42", new Vector3(332f, 0f, 132f), 42f);
            yield return F23Drown("city street at 48", F23Street, F23Top);
            yield return Teleport(F23Street);
            yield return Wait(3f);
            F23Own("F5");
        }

        // ------------------------------------------------------------------ F6 away

        private IEnumerator F23Away()
        {
            yield return F23To("F6", F23Peak, 8f);
            if (!Flood.HighWater.On) { Skip("F6 away and back", "high water didn't begin"); yield break; }
            yield return Teleport(F23Street);
            yield return F23Replace("F6");
            yield return Wait(3f);
            // Under a raised sea a height says nothing: from the bed up. The parked car may go on a trip, flood or not.
            var counted = F23Census(-10f, _f23Parked);
            int before = Flood.Guard.Count, lost = Flood.Guard.Lost;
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
                Check("F6 a scene by the street unloads and loads again", unloaded.Any(back.Contains), $"{unloaded.Count} unloaded, as {unloaded[0]}");
            }
            Info($"DATA F6 guard remembers {before}, away {away}, back {Flood.Guard.Count}, lost {Flood.Guard.Lost}; parked car "
                 + (F23There(_f23Parked) ? "there" : "gone") + ", stray barrel " + (F23There(_f23Stray) ? "there" : "gone"));
            F23Count("F6", counted, -10f, false, _f23Parked);
            F23Own("F6");
            if (before == 0) Skip("F6 the guard gives nothing up", "it remembers nothing");
            else Check("F6 nothing is lost by going 600 m away and back", Flood.Guard.Lost == lost, $"{Flood.Guard.Lost - lost} lost of {before}");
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
            // Its own start: nothing of the sections before counts.
            if (Flood.HighWater.On)
            {
                Flood.HighWater.End(true);
                yield return Until(() => !Flood.HighWater.On, 30f, new Outcome());
            }
            yield return Teleport(F23Street);
            var empty = new Outcome();
            yield return Until(() => Flood.Guard.WaitsNear(F23Street, 100f) == 0, 60f, empty);
            Info($"DATA {id} before the flood, waiting {Flood.Guard.Waits} after {empty.Seconds:F1} s");
            yield return F23Replace(id);
            yield return Settle(_f23Made);
            var counted = F23Census();
            yield return F23To(id, F23Peak, 8f);
            if (!Flood.HighWater.On) { Skip(id + " ends", "high water didn't begin"); yield break; }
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
            var done = new Outcome();
            yield return Until(() => Flood.Guard.WaitsNear(F23Street, 100f) == 0, 60f, done);
            Check($"{id} nothing by the street waits", over.Ok && done.Ok,
                  $"{Flood.Guard.WaitsNear(F23Street, 100f)} of {Flood.Guard.Waits} waiting after {done.Seconds:F1} s");
            yield return Teleport(F23Street);
            yield return Wait(3f);
            F23Flatness(id);
            F23Count(id, counted);
            F23Own(id);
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
            yield return Until(() => !Flood.HighWater.On && F23Rests(thrown.Now), 40f, over);
            yield return Wait(8f);
            var go = thrown.Now;
            Check("F11 what was thrown into the raised sea is there afterwards, over the flat sea",
                  go && go.activeInHierarchy && go.transform.position.y >= F23Flat,
                  go ? $"at {go.transform.position:F1}, {Flood.Guard.Waits} waiting" : "gone");
            if (!go) yield break;
            var at = go.transform.position;
            float off = new Vector2(at.x - stop.x, at.z - stop.z).magnitude;
            Check("F11 what sank is put by the nearest stop, at (819.9, -227.3)", off < 8f, $"{off:F1} m from it, at {at:F1}");
        }

        private static bool F23Rests(GameObject go) => !go || Flood.Guard.WaitsNear(go.transform.position, 50f) == 0;

        private IEnumerator F23Unseat(PlayerVehicle car)
        {
            if (!car || Presser.IsSeated != true) yield break;
            car.GetActionEnterExitInteract().RequestExit(LocalPc(0));
            yield return Until(() => Presser.IsSeated != true, 5f, new Outcome());
        }

        // A car with its wheels in the surf as the water rises, with the player in it on the bed as it ends.
        private IEnumerator F23Surf(List<Tracked> made)
        {
            // A flat beach, 57 m from the stop at (1330.8, 7.5, 601.3): within 5 m the ground is 5.1 m or higher.
            yield return Teleport(new Vector3(1340f, 7f, 545f));
            Vector3? beach = null;
            if (Disasters.Ground.Terrain(1340f, 545f, out var sand)) beach = new Vector3(1340f, (float)sand, 545f);
            var address = _f23CarAddress;
            if (beach == null || address == null) { Skip("F11 the car in the surf", beach == null ? "no beach found" : "no plain car to copy"); yield break; }
            Info($"DATA F11 beach at {beach.Value:F1}");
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
            if (!Flood.HighWater.On) { yield return F23Unseat(car); yield break; }
            yield return Wait(8f);
            Check("F11 the car that stood in the surf is there under the raised sea", car && car.gameObject.activeInHierarchy,
                  $"{deep:F1} m deep at the start, " + (car ? $"now at {car.transform.position:F1}" : "gone"));
            if (!car) yield break;
            bool occupied = Candidates.Occupied(car);
            if (seated.Ok && occupied)
            {
                // From the beach itself it can never be under y 4: down to the bed with its driver, then the end at once.
                var deeper = F23Bed(car.transform.position);
                if (deeper == null) Info("DATA F11 no bed under 2 within 60 m of the car");
                else
                {
                    car.transform.position = deeper.Value;
                    // Or the bodies put it straight back where they were.
                    Physics.SyncTransforms();
                    foreach (var body in car.GetComponentsInChildren<Rigidbody>())
                        if (!body.isKinematic) body.velocity = body.angularVelocity = Vector3.zero;
                    yield return new WaitForFixedUpdate();
                    yield return new WaitForFixedUpdate();
                    occupied = Candidates.Occupied(car);
                    Info($"DATA F11 the car put to {car.transform.position:F1}, occupied {occupied}");
                }
            }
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
                      car.gameObject.activeInHierarchy && Flood.Guard.WaitsNear(car.transform.position, 50f) > 0,
                      $"at {car.transform.position:F1}, {Flood.Guard.Waits} waiting");
            }
            // A seated player doesn't teleport, and what is spawned elsewhere is deleted at once.
            yield return F23Unseat(car);
            var dry = new Outcome();
            yield return Until(() => car && car.transform.position.y >= 4f && F23Rests(car.gameObject), 45f, dry);
            yield return Wait(5f);
            Check("F11 the car is there afterwards, out of the deep", car && car.gameObject.activeInHierarchy && car.transform.position.y >= 4f,
                  car ? $"at {car.transform.position:F1}, {Flood.Guard.Waits} waiting" : "gone");
        }

        // The nearest spot whose ground is under 2, a metre over it.
        private static Vector3? F23Bed(Vector3 from)
        {
            for (float far = 5f; far <= 60f; far += 5f)
                for (int turn = 0; turn < 16; turn++)
                {
                    float x = from.x + far * Mathf.Cos(turn * Mathf.PI / 8f), z = from.z + far * Mathf.Sin(turn * Mathf.PI / 8f);
                    if (Disasters.Ground.Terrain(x, z, out var h) && h < 2.0) return new Vector3(x, (float)h + 1f, z);
                }
            return null;
        }

        // "Stop all" while the put-back waits for what a camera sees.
        private IEnumerator F23Waiting()
        {
            // After the car on the bed the player may still be on the way back: a teleport then doesn't hold.
            yield return Until(() => Character() && !Character().IsDead(), 30f, new Outcome());
            yield return Wait(3f);
            yield return Teleport(F23Street);
            var here = Character().GetPlayerPosition();
            if (new Vector2(here.x - F23Street.x, here.z - F23Street.z).magnitude > 20f)
            {
                Skip("F11 Stop all while the put-back waits", $"the player isn't by the street: {here:F1}");
                yield break;
            }
            yield return F23Replace("F11");
            yield return Settle(_f23Made);
            var parked = _f23Parked?.Now;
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
            yield return Until(() => !Flood.HighWater.On && F23Rests(parked), 30f, new Outcome());
            Check("F11 the parked car is there", parked && parked.activeInHierarchy && parked.transform.position.y >= F23Flat,
                  parked ? $"at {parked.transform.position:F1}, {Vector3.Distance(parked.transform.position, from):F1} m from where it stood" : "gone");
            F23Flatness("F11");
        }

        // What a player leaves behind under the flood and finds again: the flood ends while they are away, so what is there
        // waits for its chunk and is worked off when they come back.
        private IEnumerator F23Return()
        {
            yield return F23Dry();
            yield return Teleport(F23Street);
            yield return F23Replace("F12");
            yield return Settle(_f23Made);
            yield return F23To("F12", F23Peak, 8f);
            if (!Flood.HighWater.On) yield break;
            yield return Wait(3f);
            yield return Teleport(F23Street + new Vector3(600f, F23Peak - F23Street.y, 0f));
            Flood.HighWater.End(true);
            yield return Wait(5f);
            int away = Flood.Guard.WaitsNear(F23Street, 100f);
            Info($"DATA F12 waiting by the street with the player away: {away} of {Flood.Guard.Waits}, high water {Flood.HighWater.On}");
            yield return Teleport(F23Street);
            yield return Wait(5f);
            if (away == 0) Skip("F12 what waits is worked off when its chunk loads", "nothing waited by the street");
            else Check("F12 what waits is worked off when its chunk loads", Flood.Guard.WaitsNear(F23Street, 100f) == 0,
                       $"{away} waited, {Flood.Guard.WaitsNear(F23Street, 100f)} still");
            F23Own("F12");
            Check("F12 the guard says nothing is lost", Flood.Guard.Lost == 0, $"{Flood.Guard.Lost} lost");
        }

        private IEnumerator F23Dry()
        {
            if (!Flood.HighWater.On) yield break;
            Flood.HighWater.End(true);
            yield return Until(() => !Flood.HighWater.On, 30f, new Outcome());
        }

        // A car that isn't the player's, driven in the flood and left before the water comes: then its driver drowns and is
        // brought back far off. The car stays theirs.
        private IEnumerator F23Borrowed()
        {
            const string name = "F13 a borrowed car whose driver drowned";
            yield return F23Dry();
            yield return Teleport(F23Street);
            if (_f23CarAddress == null) { Skip(name, "no plain car to copy"); yield break; }
            var made = new List<Tracked>();
            var side = new Vector3(-4f, 0f, 10f).normalized;
            var street = new Vector3(F23Street.x, Character().GetCenterFeetPosition().y, F23Street.z);
            yield return Spawn(_f23CarAddress, street - side * 9f + Vector3.up * 0.3f, made, "borrowed car", false);
            yield return Wait(4f);
            var car = made.Count > 0 && F23There(made[0]) ? made[0].Now.GetComponent<PlayerVehicle>() : null;
            if (!car) { Skip(name, "no car"); yield break; }
            var from = car.transform.position;
            // High water on and the sea still flat: the car is driven before it is in any water.
            yield return F23To("F13", F23Flat, 1f);
            if (!Flood.HighWater.On) { Remove(made); yield break; }
            Character().SetPlayerPositionAndRotation(from + Vector3.up * 2.5f, car.transform.rotation, true);
            yield return Wait(2f);
            car.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            var seated = new Outcome();
            yield return Until(() => Presser.IsSeated == true, 10f, seated);
            yield return Wait(2f);
            yield return F23Unseat(car);
            if (!seated.Ok || Presser.IsSeated == true) { Skip(name, seated.Ok ? "the player didn't get out" : "the player didn't get in"); Remove(made); yield break; }
            yield return F23Drown("borrowed car", from, F23Top);
            yield return Teleport(F23Street + new Vector3(600f, F23Top - F23Street.y, 0f));
            yield return Wait(5f);
            Check("F13 the borrowed car is kept while its driver is away", car && car.gameObject.activeInHierarchy,
                  car ? $"at {car.transform.position:F1}, {Flood.Guard.Lost} lost" : "gone");
            Flood.HighWater.End(true);
            yield return Wait(5f);
            yield return Teleport(F23Street);
            yield return Wait(8f);
            Check("F13 the borrowed car is there afterwards, out of the deep",
                  car && car.gameObject.activeInHierarchy && car.transform.position.y >= F23Flat,
                  car ? $"at {car.transform.position:F1}, {Vector3.Distance(car.transform.position, from):F1} m from where it stood" : "gone");
            Check("F13 the guard says nothing is lost", Flood.Guard.Lost == 0, $"{Flood.Guard.Lost} lost");
            Remove(made);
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
            _f23Car = _f23Bag = _f23Barrel = _f23Parked = _f23Stray = null;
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
            var name = _f23MeshName;
            if (!F23Find()) return false;
            Check("F10 the new world's box and mesh are as the first's", _f23Size == size && _f23Centre == centre && (_f23Mesh ? _f23Mesh.name : null) == name,
                  $"{_f23Size:F2} {_f23Centre:F2} {(_f23Mesh ? _f23Mesh.name : "none")}");
            return true;
        }
    }
}
