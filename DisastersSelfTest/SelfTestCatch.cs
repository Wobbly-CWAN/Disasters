// Slice 4a's runs. Mode = catch: things are really lifted, what must stay stays, traffic goes back, and every way out lets
// go (B56 to B61, B63, M9, M13, M14, M16, M17). Mode = saves: every field of every save file compared (B62, M15).
// Both only ever on a test copy; saves runs on a copy of the player's own save (the runner's --seed <archive>).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using HarmonyLib;
using HawkNetworking;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const string Barrel = "7a470d58bac632146ad99d46a9a2e84a", Bag = "Game/Prefabs/Props/MoneyBag.prefab";
        private static readonly Vector3 City = new Vector3(-315.3f, 41.94f, -166.42f);

        private sealed class Tracked
        {
            internal string Name;
            internal GameObject Original;
            internal Vector3 From, Last;
            internal float Up, Air, Below, Moved;
            internal bool Held, Lifted, Pushed;
            /// <summary>Where it first was under the ground.</summary>
            internal string Deep;
            /// <summary>Its chunk wasn't loaded when it was last seen: the game deletes it 0.2 s later. Asked then, because the
            /// chunk can be loaded again by the end.</summary>
            internal bool Unloaded;
            private GameObject _copy;

            // Kept once seen: the game destroys the original five seconds after replacing it, and the mod forgets its
            // copies when the tornado ends.
            internal GameObject Now
            {
                get
                {
                    if (!_copy && Original && ObjectCatch.Copies.TryGetValue(IdOf(Original), out var copy)) _copy = copy;
                    return _copy ? _copy : Original;
                }
            }

            internal GameObject Copy => _copy;

            private static int IdOf(GameObject go)
            {
                var owner = go.GetComponent<WorldDynamicObject>();
                return owner ? owner.GetInstanceID() : 0;
            }

            internal void Look()
            {
                var now = Now;
                if (!now) return;
                var body = now.GetComponentInChildren<Rigidbody>();
                // Replaced or being deleted: switched off, and its place reads as nothing useful.
                if (!body) return;
                var at = body.position;
                Last = at;
                Unloaded = !UnitySingleton<WorldManager>.Instance.IsChunkLoaded(WorldManager.WorldToChunkSpace(at));
                Moved = Mathf.Max(Moved, Vector3.Distance(at, From));
                bool land = Ground.Terrain(at.x, at.z, out var h);
                float ground = land ? (float)h : From.y;
                float over = at.y - ground;
                Up = Mathf.Max(Up, at.y - From.y);
                // Where no ground is loaded there is none to fall through: the game deletes it there.
                if (land && over < -3f && Below >= -3f) Deep = $"{Name} at {at}, {-body.velocity.y:F0} m/s down, ground {ground:F1}, {Time.time:F0} s";
                if (land) Below = Mathf.Min(Below, over);
                if (over > 2f) Air += Time.deltaTime;
                var wdo = now.GetComponent<WorldDynamicObject>();
                if (!wdo || !ObjectCatch.Entries.TryGetValue(wdo.GetInstanceID(), out var entry)) return;
                Held = true;
                Lifted |= entry.Lifted;
                Pushed |= entry.Pushed;
            }
        }

        private readonly List<GameObject> _spawned = new List<GameObject>();
        private readonly List<Tracked> _tracked = new List<Tracked>();

        private IEnumerator Spawn(string address, Vector3 at, List<Tracked> into, string name, bool asSceneObject = true)
        {
            GameObject made = null;
            var method = ModInterop.Method(typeof(NetworkPrefab), "SpawnNetworkPrefab", typeof(string));
            // Not marked as replaced, so it stands for a thing the world came with (M14's swap).
            ModInterop.Call(method, null, address, (Action<HawkNetworkBehaviour>)(b => { if (b) made = b.gameObject; }),
                            (Vector3?)at, (Quaternion?)Quaternion.identity, null, true, false, false, !asSceneObject);
            var done = new Outcome();
            yield return Until(() => made, 15f, done);
            Check($"spawn {name}", done.Ok);
            if (!made) yield break;
            _spawned.Add(made);
            var tracked = new Tracked { Name = name, Original = made };
            into.Add(tracked);
            _tracked.Add(tracked);
        }

        private static Vector3 OnGround(Vector3 at, float lift)
        {
            if (Ground.Terrain(at.x, at.z, out var h)) at.y = (float)h;
            if (Physics.Raycast(at + Vector3.up * 20f, Vector3.down, out var hit, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                at.y = hit.point.y;
            return at + Vector3.up * lift;
        }

        private IEnumerator Teleport(Vector3 at)
        {
            var character = Character();
            character.SetPlayerPositionAndRotation(at + Vector3.up * 1.5f, character.GetPlayerRotation(), true);
            yield return Wait(10f);
        }

        // The address of a vehicle prefab, taken from one the world already has.
        private static string VehicleAddress(Func<PlayerVehicle, bool> pick)
        {
            foreach (var v in ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles()))
            {
                if (!v || !pick(v)) continue;
                var reference = HawkNetworkManager.DefaultInstance.GetNetworkAssetReference(v.GetAssetId());
                if (reference != null) return reference.AssetGUID;
            }
            return null;
        }

        private static float Mass(PlayerVehicle v) => v.GetComponentsInChildren<Rigidbody>().Where(b => !b.isKinematic).Sum(b => b.mass);

        private static bool PlainCar(PlayerVehicle v) => !Candidates.Occupied(v) && !Candidates.TrafficDriver(v)
            && ModInterop.As<PlayerVehicleRoad>(v) != null && Mass(v) < Catch.HeavyMass;

        /// <summary>A tornado that reaches <paramref name="point"/> shortly: already grown, and past its re-aim.</summary>
        private static TornadoPlan Aim(Vector3 point, double height, uint seed, double lead, out Vector3 meets)
        {
            var plan = TornadoPlan.Summon(seed, _aimKind, new Point2(point.x, point.z), 0, Ground.Terrain, null, height,
                                          new List<Point2>());
            var at = plan.Path.At(plan.Path.ArrivalAge);
            meets = new Vector3((float)at.X, point.y, (float)at.Z);
            _lead = Math.Max(0, plan.Path.ArrivalAge - lead);
            return plan;
        }

        private static double _lead;
        private static TornadoKind _aimKind = TornadoKind.Normal;

        /// <summary><see cref="Aim"/> with the first of 40 seeds whose meeting point, and every spot the section puts a
        /// thing on, has nothing over the ground. False, and a failed check, when none has.</summary>
        private bool AimOpen(string id, Vector3 point, double height, uint seed, double lead, Vector3[] spots,
                             out TornadoPlan plan, out Vector3 meets)
        {
            plan = null;
            meets = default;
            for (uint go = 0; go < 40; go++)
            {
                plan = Aim(point, height, seed + go, lead, out meets);
                var at = meets;
                if (!Uncovered(at) || !spots.All(spot => Uncovered(at + spot))) continue;
                Info($"DATA {id} open ground with seed {seed + go}");
                return true;
            }
            Check($"{id} open ground on a path", false, $"none with seeds {seed} to {seed + 39}");
            return false;
        }

        private static bool Uncovered(Vector3 at) =>
            Ground.Terrain(at.x, at.z, out var h)
            && Physics.Raycast(new Vector3(at.x, (float)h + 60f, at.z), Vector3.down, out var hit, 100f,
                               Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            && Mathf.Abs(hit.point.y - (float)h) < 2.5f;

        private static IEnumerator Watch(List<Tracked> all, float seconds, Func<bool> enough = null)
        {
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                foreach (var one in all) one.Look();
                if (enough != null && enough()) yield break;
                yield return null;
            }
        }

        private IEnumerator Settle(List<Tracked> all)
        {
            yield return Wait(4f);
            foreach (var one in all)
                if (one.Now) one.From = one.Now.transform.position;
        }

        private static void Despawn(GameObject made)
        {
            if (!made) return;
            var behaviour = made.GetComponent<HawkNetworkBehaviour>();
            if (behaviour && behaviour.networkObject != null) behaviour.networkObject.Destroy();
        }

        // Some spawned things only: the thing itself and the copy the tornado had made of it.
        private void Remove(IEnumerable<Tracked> these)
        {
            foreach (var one in these.ToList())
            {
                Despawn(one.Copy);
                Despawn(one.Original);
                _spawned.Remove(one.Original);
                _tracked.Remove(one);
            }
        }

        private void CleanSpawned()
        {
            Remove(_tracked);
            foreach (var made in _spawned) Despawn(made);
            _spawned.Clear();
        }

        // A barrel put in the player's hand, as a grab puts it there.
        private RagdollHandJoint _hand;
        private Tracked _held;

        private IEnumerator Hold()
        {
            _held = null;
            var character = Character();
            var here = character.GetPlayerPosition();
            _hand = Object.FindObjectsOfType<RagdollHandJoint>().OrderBy(h => (h.transform.position - here).sqrMagnitude).FirstOrDefault();
            var made = new List<Tracked>();
            if (_hand) yield return Spawn(Barrel, _hand.transform.position + character.GetPlayerRotation() * Vector3.forward * 0.8f, made, "held prop", false);
            if (made.Count > 0)
            {
                ModInterop.Call(ModInterop.Method(typeof(RagdollHandJoint), "ForceGrab", typeof(GameObject)), _hand, made[0].Original, null, true);
                yield return Wait(2f);
                _held = made[0];
            }
            Check("a player holds a prop", _held != null && IsHeld(), _hand ? "" : "no hand found");
        }

        private bool IsHeld()
        {
            if (_held == null || !_held.Original || !_hand) return false;
            var loose = _held.Original.GetComponentInChildren<DynamicObject>();
            return _hand.IsGrabbing() && loose && loose.HasGrabbers();
        }

        private void CheckStillHeld(string id)
        {
            bool taken = _held != null && _held.Original && ObjectCatch.Copies.ContainsKey(_held.Original.GetComponent<WorldDynamicObject>().GetInstanceID());
            Check($"{id} a prop a player holds stays held", IsHeld() && !_held.Held && !taken,
                  _held == null || !_held.Original ? "the prop is gone" : $"held by the hand {IsHeld()}, taken by the tornado {_held.Held}, replaced {taken}, " +
                  $"{Vector3.Distance(_held.Original.transform.position, _hand ? _hand.transform.position : Vector3.zero):F1} m from the hand");
            if (_hand) _hand.ForceUngrab();
        }

        private IEnumerator LetGo(string what, float limit)
        {
            var done = new Outcome();
            yield return Until(() => !ObjectCatch.Busy, limit, done);
            Check($"{what}: everything is let go", done.Ok && ObjectCatch.HoldCount == 0,
                  $"entries {ObjectCatch.Entries.Count}, holds {ObjectCatch.HoldCount}, in care {TrafficCare.Count}");
        }

        private IEnumerator Ready()
        {
            Check("D0 the world is the island", ModWorld.Kind == WorldKind.Island, ModWorld.Kind.ToString());
            Settings.Active.Value = true;
            _activated = true;
            var ready = new Outcome();
            yield return Until(() => Settings.ActiveHere && TornadoModel.Prefab, 60f, ready);
            Check("D0 active here and the model loaded", ready.Ok);
        }

        private IEnumerator Catching()
        {
            yield return Ready();
            HookLog(null);
            yield return Guard("B56 lifts", Lifts(45, "B56", 4, 2, 8f), 180f);
            yield return Guard("B58 a small one", Lifts(25, "B58", 3, 1, 5f), 180f);
            yield return Guard("B150 wind zone", WindZone(), 120f);
            yield return Guard("B59 M13 M17 left alone", LeftAlone(), 180f);
            yield return Guard("B57 traffic", Traffic(), 420f);
            yield return Guard("B60 bus", Bus(), 180f);
            yield return Guard("B61 ways out", WaysOut(), 420f);
            // What the setting keeps when it is off. Mode = jobs has the rest.
            Settings.DuringJobs.Value = false;
            yield return Guard("M16 job", OnJob(), 240f);
            Settings.DuringJobs.Value = true;
            UnhookLog();
            Check("D no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
        }

        // Five barrels and two parked cars on a 45 or 25 m tornado's path.
        private static readonly Vector3[] BarrelSpots =
            Enumerable.Range(0, 5).Select(i => new Vector3((i - 2) * 3f, 0, (i % 2) * 3f)).ToArray();
        private static readonly Vector3[] CarSpots = { new Vector3(-7f, 0, -6f), new Vector3(7f, 0, -6f) };
        private static readonly Vector3[] PlaceSpots = BarrelSpots.Concat(CarSpots).ToArray();

        private IEnumerator Place(List<Tracked> props, List<Tracked> cars, Vector3 meets)
        {
            for (int i = 0; i < 5; i++)
                yield return Spawn(Barrel, OnGround(meets + BarrelSpots[i], 1f), props, "barrel " + i);
            var car = VehicleAddress(PlainCar);
            Check("a car to copy", car != null);
            for (int i = 0; car != null && i < 2; i++)
                yield return Spawn(car, OnGround(meets + CarSpots[i], 1f), cars, "car " + i);
        }

        // A tornado passing 100 m away: too far to lift or take, near enough for its gusts to shove what stands loose.
        private IEnumerator WindZone()
        {
            yield return Teleport(City);
            var at = Character().GetPlayerPosition();
            var props = new List<Tracked>();
            var cars = new List<Tracked>();
            yield return Place(props, cars, at + Vector3.forward * 10f);
            var plan = Aim(at + Vector3.right * 100f, 78, 4242, 25, out _);
            int before = WindPush.Shoved;
            WindPush.LongestMs = 0;
            Engine.Start(plan, _lead);
            yield return Watching(40f, () => { }, () => WindPush.Shoved > before);
            yield return Wait(2f);
            Info($"DATA B150 shoved {WindPush.Shoved - before}, longest {WindPush.LongestMs:F2} ms");
            Check("B150 the wind shoves loose things", WindPush.Shoved > before, $"{WindPush.Shoved - before}");
            Check("B150 a wind step under 2 ms", WindPush.LongestMs < 2, $"{WindPush.LongestMs:F2} ms");
            Engine.End();
            CleanSpawned();
            yield return Wait(3f);
        }

        private IEnumerator Lifts(double height, string id, int wantProps, int wantCars, float up)
        {
            yield return Teleport(City);
            if (!AimOpen(id, Character().GetPlayerPosition(), height, 4242, 12, PlaceSpots, out var plan, out var meets)) yield break;
            var props = new List<Tracked>();
            var cars = new List<Tracked>();
            yield return Place(props, cars, meets);
            // Far enough away for the cars to be pinned (B24), still near enough for the street to stay loaded.
            yield return Teleport(meets + new Vector3(0, 2f, 75f));
            var all = props.Concat(cars).ToList();
            yield return Settle(all);
            var calm = new List<float>();
            for (float t = 0; t < 2f; t += Time.unscaledDeltaTime) { yield return null; calm.Add(Time.unscaledDeltaTime * 1000f); }
            yield return Pin(meets + new Vector3(10f, 16f, 50f), meets + Vector3.up * 12f);
            Engine.Start(plan, _lead);
            yield return WatchAndShoot(all, id, calm);
            Unpin();
            foreach (var one in all) Info($"DATA {id} {one.Name}: lifted {one.Lifted}, up {one.Up:F1} m, air {one.Air:F1} s, lowest {one.Below:F1} m");
            Check($"{id} props are lifted", props.Count(p => p.Lifted && p.Up > up && p.Air >= 2f) >= wantProps,
                  $"{props.Count(p => p.Lifted && p.Up > up)} of {props.Count} lifted over {up} m");
            Check($"{id} parked cars are lifted", cars.Count(c => c.Lifted && c.Up > up) >= wantCars,
                  $"{cars.Count(c => c.Lifted && c.Up > up)} of {cars.Count} lifted over {up} m");
            Check($"{id} M14 replaced before lifting", ObjectCatch.Swapped > 0, $"{ObjectCatch.Swapped} replaced");
            Check($"{id} M14 no copy is replaced again", all.All(o => !o.Now || o.Now == o.Original
                  || !o.Now.GetComponent<WorldDynamicObject>().IsAllowedToBeReplaced()));
            Check($"{id} B29 nothing falls through", all.All(o => o.Below > -3f), $"lowest {all.Min(o => o.Below):F1} m");
            Info($"DATA {id} B63 step {ObjectCatch.StepMs / Math.Max(1, ObjectCatch.Steps):F3} ms, longest scan {ObjectCatch.LongestScan:F1} ms");
            Check($"{id} B63 cost", ObjectCatch.StepMs / Math.Max(1, ObjectCatch.Steps) < 1.0 && ObjectCatch.LongestScan < 3f);
            Engine.StopAll();
            // Landed means slow with something under it, a roof as good as the ground.
            yield return Watch(all, 20f, () => all.All(o => !o.Now || Landed(o, out _)));
            AllLanded(id, all);
            Check($"{id} B29 nothing falls through after landing", all.All(o => o.Below > -3f), $"lowest {all.Min(o => o.Below):F1} m");
            yield return LetGo(id, 100f);
            CleanSpawned();
        }

        // Each thing lies on something, or the game deleted it in a part of the map nobody has loaded.
        private void AllLanded(string id, List<Tracked> all)
        {
            var aloft = new List<string>();
            foreach (var one in all)
            {
                if (!one.Now)
                {
                    if (InSea(one.Last)) { Info($"DATA {id} {one.Name} went in the sea at {one.Last}"); continue; }
                    // The game deletes ordinary things that land in a chunk nobody has loaded.
                    if (!one.Unloaded)
                        aloft.Add($"{one.Name} is gone, last at {one.Last}");
                    else Info($"DATA {id} {one.Name} went with an unloaded chunk, last at {one.Last}");
                }
                else if (InSea(At(one.Now))) Info($"DATA {id} {one.Name} landed in the sea at {At(one.Now)}");
                else if (!Landed(one, out var how)) aloft.Add($"{one.Name} {how}");
            }
            Check($"{id} everything lands", aloft.Count == 0, string.Join("; ", aloft));
        }

        private static Vector3 At(GameObject thing)
        {
            var body = thing.GetComponentInChildren<Rigidbody>();
            return body ? body.position : thing.transform.position;
        }

        // In the sea, or slower than 1 m/s with something solid that isn't itself within 1 m under its bounds.
        private static bool Landed(Tracked one, out string how)
        {
            var now = one.Now;
            var body = now.GetComponentInChildren<Rigidbody>();
            var at = body ? body.position : now.transform.position;
            if (InSea(at)) { how = "in the sea"; return true; }
            var bounds = new Bounds(at, Vector3.zero);
            bool any = false;
            foreach (var c in now.GetComponentsInChildren<Collider>())
            {
                if (!c || !c.enabled || c.isTrigger) continue;
                if (any) bounds.Encapsulate(c.bounds);
                else bounds = c.bounds;
                any = true;
            }
            var under = Physics.RaycastAll(bounds.center, Vector3.down, bounds.extents.y + 1f, ~0, QueryTriggerInteraction.Ignore)
                .Where(h => !h.collider.transform.IsChildOf(now.transform)).OrderBy(h => h.distance).FirstOrDefault().collider;
            float speed = body ? body.velocity.magnitude : 0f;
            string over = Ground.Terrain(at.x, at.z, out var ground) ? $"{at.y - ground:F1} m" : "an unknown height";
            how = $"{over} over the terrain, {speed:F1} m/s, under it: {(under ? under.name : "nothing")}";
            return speed < 1f && under;
        }

        // 30 s of watching with a picture at four moments. The frames a picture takes are left out of the frame time.
        private IEnumerator WatchAndShoot(List<Tracked> all, string id, List<float> calm)
        {
            var moments = new Queue<float>(new[] { 10f, 14f, 18f, 23f });
            var frames = new List<float>();
            int skip = 0;
            for (float t = 0; t < 30f; t += Time.deltaTime)
            {
                foreach (var one in all) one.Look();
                if (moments.Count > 0 && t >= moments.Peek())
                {
                    moments.Dequeue();
                    yield return Shot($"lift-{id}-{4 - moments.Count}");
                    skip = 3;
                }
                yield return null;
                if (skip > 0) skip--;
                else frames.Add(Time.unscaledDeltaTime * 1000f);
            }
            calm.Sort();
            frames.Sort();
            if (calm.Count > 0 && frames.Count > 0)
                Info($"DATA {id} frame time median {calm[calm.Count / 2]:F1} ms before, {frames[frames.Count / 2]:F1} ms with the tornado, " +
                     $"95th percentile {calm[calm.Count * 95 / 100]:F1} and {frames[frames.Count * 95 / 100]:F1} ms");
        }

        private IEnumerator LeftAlone()
        {
            yield return Teleport(City);
            var spots = new[]
            {
                Vector3.right * 2f, Vector3.left * 2f, Vector3.forward * 3f, Vector3.back * 3f, Vector3.right * 8f,
                new Vector3(-4f, 0, 3f),
            };
            if (!AimOpen("M13 M17", Character().GetPlayerPosition(), 45, 77, 12, spots, out var plan, out var meets)) yield break;
            var kept = new List<Tracked>();
            var cars = new List<Tracked>();
            yield return Spawn(Bag, OnGround(meets + Vector3.right * 2f, 1f), kept, "money bag");
            yield return Spawn(Barrel, OnGround(meets + Vector3.left * 2f, 1f), kept, "mission item");
            yield return Spawn(Barrel, OnGround(meets + Vector3.forward * 3f, 1f), kept, "protected prop");
            yield return Spawn(Barrel, OnGround(meets + Vector3.back * 3f, 1f), kept, "key in a keyhole");
            var car = VehicleAddress(PlainCar);
            if (car != null) yield return Spawn(car, OnGround(meets + Vector3.right * 8f, 1f), cars, "locked car");
            // The one that must go, so that the rest staying means something.
            var plain = new List<Tracked>();
            yield return Spawn(Barrel, OnGround(meets + spots[5], 1f), plain, "plain barrel");
            yield return Wait(2f);

            GameObject lockHandle = new GameObject("self-test lock"), keyhole = new GameObject("self-test keyhole");
            if (kept.Count == 4)
            {
                // A real mission item carries only a loose prop's scripts; the game knows it by its prefab, we by its name.
                kept[1].Original.name = "Mayor_Key";
                kept[2].Original.GetComponent<WorldDynamicObject>().SetAllowedSceneChanged(false);
                // A joint on something else that holds it, as a keyhole holds its key.
                keyhole.transform.position = kept[3].Original.transform.position;
                keyhole.AddComponent<Rigidbody>().isKinematic = true;
                keyhole.AddComponent<FixedJoint>().connectedBody = kept[3].Original.GetComponent<Rigidbody>();
            }
            foreach (var one in cars) one.Original.GetComponent<PlayerVehicle>().SetLockMovement(lockHandle, true);
            var all = kept.Concat(cars).Concat(plain).ToList();
            yield return Settle(all);
            Engine.Start(plan, _lead);
            var player = Character().GetPlayerPosition();
            yield return Watch(all, 25f);
            Check("M13 M17 the plain barrel beside them lifts", plain.Count == 1 && plain[0].Lifted && plain[0].Up > 2f,
                  plain.Count == 1 ? $"lifted {plain[0].Lifted}, up {plain[0].Up:F1} m" : "not spawned");
            foreach (var one in kept) Check($"M13 M17 {one.Name} stays", !one.Held && one.Up < 2f && one.Moved < 3f,
                                           $"held {one.Held}, up {one.Up:F1} m, moved {one.Moved:F1} m");
            // A lock shows only after our own hold has taken the parking pin off, so the car is held for a frame: what
            // counts is that nothing moved it and that the lock was what let it go.
            foreach (var one in cars)
                Check($"M13 M17 {one.Name} stays", !one.Lifted && !one.Pushed && one.Up < 0.5f && one.Moved < 0.5f
                      && Candidates.Refused.ContainsKey("Locked after our hold"),
                      $"lifted {one.Lifted}, pushed {one.Pushed}, up {one.Up:F1} m, moved {one.Moved:F1} m, refused for the lock " +
                      $"{(Candidates.Refused.TryGetValue("Locked after our hold", out var locks) ? locks : 0)}");
            Check("M9 the player is not an entry", ObjectCatch.Entries.Values.All(e => !e.Owner || !e.Owner.GetComponentInParent<PlayerCharacter>()),
                  $"player moved {Vector3.Distance(player, Character().GetPlayerPosition()):F1} m");
            Engine.StopAll();
            yield return LetGo("M17", 100f);
            foreach (var one in cars) one.Original.GetComponent<PlayerVehicle>().SetLockMovement(lockHandle, false);
            Object.Destroy(lockHandle);
            Object.Destroy(keyhole);
            CleanSpawned();
        }

        private IEnumerator Traffic()
        {
            yield return Teleport(City);
            var traffic = UnitySingleton<TrafficManager>.Instance;
            var found = new Outcome();
            yield return Until(() => traffic.GetTrafficCount() >= 1, 60f, found);
            if (!found.Ok) { Skip("B57 traffic", "no traffic here"); yield break; }
            int before = traffic.GetTrafficCount();
            Tracked car = null;
            for (uint go = 0; go < 4 && (car == null || !car.Lifted || car.Up < 8f); go++)
            {
                var near = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                    .Where(v => v && v.gameObject.activeInHierarchy && Candidates.TrafficDriver(v))
                    .OrderBy(v => Vector3.Distance(v.transform.position, Character().GetPlayerPosition())).FirstOrDefault();
                if (!near) break;
                car = new Tracked { Name = "traffic car", Original = near.gameObject, From = near.transform.position };
                var speed = near.GetComponent<Rigidbody>().velocity;
                var plan = Aim(near.transform.position + speed * 3f, 45, 900 + go, 3, out _);
                Engine.Start(plan, _lead);
                float began0 = Time.time;
                yield return Watch(new List<Tracked> { car }, 20f, () => car.Lifted && car.Up > 6f);
                if (car.Lifted && car.Up > 6f && car.Now)
                {
                    var at = car.Now.transform.position;
                    yield return Pin(at + new Vector3(8f, 4f, 30f), at);
                    yield return Shot("lift-traffic");
                    Unpin();
                }
                yield return Watch(new List<Tracked> { car }, 20f - (Time.time - began0));
                Engine.StopAll();
                yield return Wait(1f);
            }
            Check("B57 a traffic car is lifted", car != null && car.Lifted && car.Up >= 8f,
                  car == null ? "none seen" : $"lifted {car.Lifted}, up {car.Up:F1} m");
            float began = Time.time;
            yield return LetGo("B23", 100f);
            var back = new Outcome();
            yield return Until(() => traffic.GetTrafficCount() >= before, 60f, back);
            Check("B23 traffic is back", back.Ok, $"{traffic.GetTrafficCount()} of {before}, after {Time.time - began:F0} s");
        }

        private IEnumerator Bus()
        {
            yield return Teleport(City);
            var bus = VehicleAddress(v => !Candidates.TrafficDriver(v) && Mass(v) > Catch.HeavyMass);
            var car = VehicleAddress(PlainCar);
            if (bus == null || car == null) { Skip("B60 bus", "no heavy vehicle or car to copy"); yield break; }
            var spots = new[] { Vector3.left * 7f, Vector3.right * 7f };
            if (!AimOpen("B60", Character().GetPlayerPosition(), 45, 5150, 12, spots, out var plan, out var meets)) yield break;
            var all = new List<Tracked>();
            yield return Spawn(bus, OnGround(meets + Vector3.left * 7f, 1f), all, "bus");
            yield return Spawn(car, OnGround(meets + Vector3.right * 7f, 1f), all, "car");
            yield return Settle(all);
            Engine.Start(plan, _lead);
            yield return Watch(all, 30f);
            Check("B60 the bus is lifted, lower than the car", all.Count == 2 && all[0].Lifted && all[1].Lifted && all[0].Up > 3f && all[0].Up < all[1].Up,
                  all.Count == 2 ? $"bus lifted {all[0].Lifted} {all[0].Up:F1} m, car lifted {all[1].Lifted} {all[1].Up:F1} m" : "not spawned");
            Engine.StopAll();
            yield return LetGo("B60", 100f);
            CleanSpawned();
        }

        // Each way out, taken while something is in the air.
        private IEnumerator WaysOut()
        {
            var ways = new (string Name, Action Out, Action Back)[]
            {
                ("stop all", () => Engine.StopAll(), () => { }),
                ("mod off", () => Settings.Active.Value = false, () => Settings.Active.Value = true),
                ("a friend joins", () => OnlineGate.Forced = "self-test friend", () => OnlineGate.Forced = null),
                ("its own end", () => { }, () => { }),
                ("leaving", null, () => { }),
            };
            foreach (var way in ways)
            {
                // It ends through the same StopAll as "mod off", so the claims run leaves it out.
                if (_mode.Value.StartsWith("claims") && way.Name == "a friend joins") continue;
                yield return Teleport(City);
                if (!AimOpen("B61 " + way.Name, Character().GetPlayerPosition(), 45, 31337, 10, PlaceSpots, out var plan, out var meets))
                    continue;
                var props = new List<Tracked>();
                var cars = new List<Tracked>();
                yield return Place(props, cars, meets);
                var all = props.Concat(cars).ToList();
                yield return Settle(all);
                Engine.Start(plan, way.Name == "its own end" ? plan.Life - 40 : _lead);
                var lifted = new Outcome();
                yield return Until(() => ObjectCatch.Entries.Values.Any(e => e.Lifted), 30f, lifted);
                if (!lifted.Ok && way.Name != "its own end") Check($"B61 {way.Name}: something was in the air", false);
                if (way.Out != null)
                {
                    way.Out();
                    yield return Wait(way.Name == "mod off" ? 2f : 1f);
                    if (way.Name != "its own end") Check($"B61 {way.Name}: nothing is pulled", ObjectCatch.Entries.Count == 0,
                                                         $"{ObjectCatch.Entries.Count}");
                    yield return LetGo("B61 " + way.Name, way.Name == "its own end" ? 200f : 100f);
                }
                else
                {
                    var reloaded = new Outcome();
                    yield return ReloadWorld(reloaded);
                    Check("B61 leaving: back in the world", reloaded.Ok, reloaded.Detail);
                    Check("B61 leaving: nothing is held", !ObjectCatch.Busy && ObjectCatch.HoldCount == 0);
                    _spawned.Clear();
                    _tracked.Clear();
                }
                way.Back();
                Check($"B31 {way.Name}: no handle left", !GameObject.Find("Disasters tornado handle") || ObjectCatch.HoldCount == 0);
                Engine.End();
                CleanSpawned();
                yield return Wait(2f);
            }
        }

        private IEnumerator StartAJob()
        {
            yield return Teleport(new Vector3(-11.84f, 41.63f, -336.25f));
            var controller = LocalPc(0);
            var employment = controller.GetPlayerControllerEmployment();
            var here = Character().GetPlayerPosition();
            foreach (var dispenser in Object.FindObjectsOfType<JobDispensorBehaviour>()
                         .OrderBy(d => (d.transform.position - here).sqrMagnitude).Take(4).ToList())
            {
                dispenser.StartJob(controller, null);
                var started = new Outcome();
                yield return Until(() => employment.GetActiveJob(), 10f, started);
                if (started.Ok) break;
            }
            yield return Wait(5f);
        }

        private IEnumerator OnJob()
        {
            yield return StartAJob();
            var employment = LocalPc(0).GetPlayerControllerEmployment();
            if (!employment.GetActiveJob()) { Check("M16 a job is active", false, "none started"); yield break; }
            var spots = new[] { Vector3.right * 6f };
            if (!AimOpen("M16", Character().GetPlayerPosition(), 45, 616, 12, spots, out var plan, out var meets))
            {
                employment.RequestQuitJob(false);
                yield break;
            }
            var all = new List<Tracked>();
            var car = VehicleAddress(PlainCar);
            if (car != null) yield return Spawn(car, OnGround(meets + Vector3.right * 6f, 1f), all, "empty vehicle");
            yield return Spawn(Barrel, OnGround(meets, 1f), all, "prop");
            yield return Settle(all);
            Engine.Start(plan, _lead);
            yield return Watch(all, 25f);
            foreach (var one in all) Check($"M16 on a job: {one.Name} stays", !one.Held && one.Up < 2f, $"held {one.Held}, up {one.Up:F1} m");
            Engine.StopAll();
            yield return LetGo("M16", 100f);
            employment.RequestQuitJob(false);
            yield return Wait(3f);
            CleanSpawned();
        }

        // ------------------------------------------------------------------ B62, M15

        private IEnumerator Snapshot(string name, Dictionary<string, string> into)
        {
            var saved = false;
            var answered = false;
            ModSaves.SaveNow(this, ok => { saved = ok; answered = true; });
            var done = new Outcome();
            yield return Until(() => answered, 40f, done);
            Check($"M15 {name}: the game saved", saved);
            into[name] = ModSaves.BackupMyWorld(this, "self-test " + name);
            Check($"M15 {name}: the slot is copied", into[name] != null, into[name] ?? "");
        }

        private PatchGroup _jobTimer;

        private static bool StopTheTimer() => false;

        private void RestoreJobTimer()
        {
            _jobTimer?.Harmony.UnpatchSelf();
            _jobTimer = null;
        }

        private IEnumerator Saves()
        {
            yield return Ready();
            var copies = new Dictionary<string, string>();
            yield return Guard("M15 city", Compare("city", copies, () => Teleport(City)), 400f);
            // The pizza job has a timer that runs out within the 90 s control, so it stands still for this case.
            _jobTimer = ModPatches.Group(this, "test job timer " + (++_groups), g => g.Patch(g.Method(typeof(JobMissionTimer), "OnServerUpdate"),
                prefix: new HarmonyMethod(typeof(SelfTest), nameof(StopTheTimer))));
            Check("M15 job: the timer patch applies", _jobTimer.Active, _jobTimer.Error);
            Settings.DuringJobs.Value = false;
            yield return Guard("M15 job", Compare("job", copies, StartAJob), 420f);
            Settings.DuringJobs.Value = true;
            RestoreJobTimer();
            var job = LocalPc(0).GetPlayerControllerEmployment();
            if (job.GetActiveJob()) job.RequestQuitJob(false);
            yield return Wait(3f);
            yield return Guard("M15 own car and money", Compare("car and bag", copies, OwnCarAndBag, hold: true), 420f);
            yield return Guard("M15 reload", Compare("reload", copies, () => Teleport(City), reload: true), 600f);
            yield return Guard("M15 mission item", Compare("mission item", copies, () => Teleport(City), mission: true), 420f);
            // The own car and the bag stayed for the cases after theirs.
            CleanSpawned();
        }

        private IEnumerator Reload(string place, Func<IEnumerator> setUp)
        {
            var back = new Outcome();
            yield return ReloadWorld(back);
            Check($"M15 {place}: the world loads again", back.Ok, back.Detail ?? "");
            _spawned.Clear();
            _tracked.Clear();
            yield return Ready();
            yield return setUp();
        }

        private bool OnAJob(string place)
        {
            bool on = LocalPc(0).GetPlayerControllerEmployment().GetActiveJob();
            Check($"M15 {place}: a job is active", on);
            return on;
        }

        private IEnumerator OwnCarAndBag()
        {
            yield return Teleport(City);
            var here = Character().GetPlayerPosition();
            var made = new List<Tracked>();
            var car = VehicleAddress(PlainCar);
            if (car != null) yield return Spawn(car, OnGround(here + Vector3.forward * 12f, 1f), made, "own car", false);
            if (made.Count > 0) LocalPc(0).GetPlayerControllerEmployment().SetPersonalVehicle(made[0].Original.GetComponent<PlayerVehicle>());
            yield return Spawn(Bag, OnGround(here + Vector3.forward * 10f, 1f), made, "money bag", false);
            yield return Wait(3f);
        }

        private sealed class Flight
        {
            internal string Name;
            internal CatchKind Kind;
            internal bool Traffic;
            internal float From, Up;
        }

        // What the tornado has lifted so far, and how high each got.
        private static void Note(Dictionary<ObjectCatch.Held, Flight> into)
        {
            foreach (var held in ObjectCatch.Entries.Values)
            {
                if (!held.Lifted || !held.Owner || !held.Main) continue;
                float y = held.Main.position.y;
                if (!into.TryGetValue(held, out var flight))
                    into[held] = flight = new Flight { Name = held.Owner.gameObject.name, Kind = held.Kind, Traffic = held.Traffic, From = y };
                flight.Up = Mathf.Max(flight.Up, y - flight.From);
            }
        }

        // The same stretch of time without and with a tornado: what both change is the game's own doing.
        private IEnumerator Compare(string place, Dictionary<string, string> copies, Func<IEnumerator> setUp, bool hold = false,
                                    bool reload = false, bool mission = false)
        {
            yield return setUp();
            if (place == "job" && !OnAJob(place)) yield break;
            var atStart = place == "job" ? LocalPc(0).GetPlayerControllerEmployment().GetActiveJob() : null;
            if (atStart) Info($"DATA M15 job at the start: {atStart.name} ({atStart.GetType().Name})");
            if (hold) yield return Hold();
            yield return Snapshot(place + " a", copies);
            yield return Wait(reload ? 30f : 90f);
            // The same reload on both sides, so that what loading itself changes is in the control too.
            if (reload) yield return Reload(place, setUp);
            yield return Snapshot(place + " b", copies);
            // Things of our own on the path, so that a lift doesn't depend on what happens to stand there.
            bool parked = place == "city" || reload, placed = parked || mission;
            var spots = new List<Vector3>();
            if (placed) spots.AddRange(new[] { Vector3.left * 3f, Vector3.zero, Vector3.right * 3f });
            if (mission) spots.Add(Vector3.forward * 2f);
            if (parked) spots.Add(Vector3.back * 7f);
            if (!AimOpen("M15 " + place, Character().GetPlayerPosition(), 45, 8080, 15, spots.ToArray(), out var plan, out var meets))
                yield break;
            var item = new List<Tracked>();
            var barrels = new List<Tracked>();
            var car = new List<Tracked>();
            if (mission)
            {
                yield return Spawn(Barrel, OnGround(meets + Vector3.forward * 2f, 1f), item, "mission item");
                if (item.Count > 0) item[0].Original.name = "Mayor_Key";
            }
            if (placed)
                for (int i = 0; i < 3; i++) yield return Spawn(Barrel, OnGround(meets + Vector3.right * (i - 1) * 3f, 1f), barrels, "barrel " + i);
            var address = parked ? VehicleAddress(PlainCar) : null;
            if (parked) Check($"M15 {place}: a car to copy", address != null);
            if (address != null) yield return Spawn(address, OnGround(meets + Vector3.back * 7f, 1f), car, "parked car");
            var watched = item.Concat(barrels).Concat(car).ToList();
            if (placed) yield return Settle(watched);
            if (place == "job" && !OnAJob(place)) yield break;
            Engine.Start(plan, _lead);
            var lifted = new Dictionary<ObjectCatch.Held, Flight>();
            for (float t = 0; t < 40f; t += Time.deltaTime)
            {
                Note(lifted);
                foreach (var one in watched) one.Look();
                yield return null;
            }
            int lifts = ObjectCatch.Lifts;
            Engine.StopAll();
            yield return Wait(8f);
            yield return LetGo("M15 " + place, 100f);
            foreach (var one in watched)
                Info($"DATA M15 {place} placed {one.Name}: lifted {one.Lifted}, up {one.Up:F1} m, moved {one.Moved:F1} m");
            // Ours go before the next save; what was measured of them stays.
            Remove(watched);
            if (hold) CheckStillHeld("M15 " + place);
            if (reload)
            {
                // Saved first, so that what the tornado left is what gets loaded.
                yield return Snapshot(place + " after the tornado", copies);
                yield return Reload(place, setUp);
            }
            yield return Snapshot(place + " c", copies);
            if (place == "job")
            {
                var atEnd = LocalPc(0).GetPlayerControllerEmployment().GetActiveJob();
                Check("M15 job: the same job is still active after the last snapshot", atStart && atEnd == atStart,
                      atEnd ? $"{atEnd.name} ({atEnd.GetType().Name})" : "no job");
            }
            Info($"DATA M15 {place}: lifted {lifts} times");
            foreach (var one in lifted.Values.OrderByDescending(f => f.Up))
                Info($"DATA M15 {place} lifted {one.Name} ({one.Kind}{(one.Traffic ? ", traffic" : "")}), up {one.Up:F1} m");
            // A comparison beside a tornado that took nothing would prove nothing. On a job only traffic may go.
            if (place == "job")
                Check($"M15 {place}: no prop or parked car was lifted", lifted.Values.All(f => f.Traffic),
                      string.Join(", ", lifted.Values.Where(f => !f.Traffic).Select(f => f.Name)));
            else Check($"M15 {place}: something was lifted", lifted.Count > 0, $"{lifts} lifts, {lifted.Count} things seen in the air");
            if (mission)
            {
                Check($"M15 {place}: the item stays", item.Count == 1 && !item[0].Held && item[0].Up < 2f && item[0].Moved < 3f,
                      item.Count == 1 ? $"held {item[0].Held}, up {item[0].Up:F1} m, moved {item[0].Moved:F1} m" : "not spawned");
                Check($"M15 {place}: the barrels beside it lift", barrels.Count == 3 && barrels.All(b => b.Held && b.Up > 2f),
                      string.Join(", ", barrels.Select(b => $"{b.Up:F1} m")));
            }
            if (copies.Values.Any(v => v == null)) yield break;
            var control = SaveDiff.Folders(copies[place + " a"], copies[place + " b"]);
            var changed = SaveDiff.Folders(copies[place + " b"], copies[place + " c"]);
            foreach (var one in control) Info($"DATA M15 {place} control {one.Key} {one.Value}");
            foreach (var one in changed) Info($"DATA M15 {place} tornado {one.Key} {one.Value}");
            var bad = SaveDiff.Unexplained(changed, control);
            foreach (var one in bad) Info($"DATA M15 {place} UNEXPLAINED {one}");
            Check($"B62 M15 {place}: the tornado changed nothing in the save", bad.Count == 0,
                  bad.Count == 0 ? $"{changed.Count} changes, all ordinary" : string.Join("; ", bad.Take(10)));
        }
    }
}
