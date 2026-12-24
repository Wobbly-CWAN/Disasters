using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HawkNetworking;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Water
{
    /// <summary>Nothing is lost in a raised sea: what the game would delete under water or out of the loaded part is kept, and
    /// remembered by its scene, path and start place until it is put back.</summary>
    internal static class Guard
    {
        private const float Every = 0.5f, Moved = 0.3f, Upright = 0.7f, SeenTo = 300f;

        private sealed class Record
        {
            internal readonly GuardRules.Kept Facts = new GuardRules.Kept();
            internal GuardRules.Care Care;
            internal string Name, Scene, Path;
            internal Vector3 Start, Last;
            internal Quaternion Turn;
            internal Transform At;
            internal WorldDynamicObject Owner;
            /// <summary>It was part of the world, so it can leave with its chunk and come back.</summary>
            internal bool Worlds;
            internal DynamicObject Loose;
            internal PlayerVehicle Car;
            internal Rigidbody Main;
            internal bool WasOverride;
            internal bool? WasAllowed;
            internal readonly List<Rigidbody> Stilled = new List<Rigidbody>();
            internal ModHook Replaced;

            internal bool Present => At && At.gameObject.activeInHierarchy;
        }

        private static readonly List<Record> Records = new List<Record>();
        private static readonly Dictionary<int, Record> ByObject = new Dictionary<int, Record>();
        private static readonly HashSet<int> Sunk = new HashSet<int>();
        private static readonly List<PlayerVehicle> Cars = new List<PlayerVehicle>();
        private static readonly HashSet<string> Told = new HashSet<string>();
        private static float _next;
        private static bool _noTimer;

        /// <summary>From <see cref="Begin"/> until the flags are given back.</summary>
        internal static bool On { get; private set; }

        /// <summary>How many things are remembered, and how many of them were given up as lost.</summary>
        internal static int Count => Records.Count;
        internal static int Lost { get; private set; }

        internal static void Patch(PatchGroup g) =>
            g.Patch(g.Method(typeof(DynamicObject), "OnEnteredWater", typeof(global::Water), typeof(Collider)),
                    prefix: new HarmonyMethod(typeof(Guard), nameof(Entering)));

        /// <summary>Before the level moves: what the game is deleting already is left to it.</summary>
        internal static void Begin()
        {
            Clear();
            foreach (var loose in Object.FindObjectsOfType<DynamicObject>())
                if (loose.inWaterDestroyCoroutine != null) Sunk.Add(loose.gameObject.GetInstanceID());
            Gather();
            foreach (var car in Cars)
            {
                var movement = car.GetVehicleMovementBase();
                if (movement && movement.IsInWater() && InSea(movement) && movement.GetDeepInWater() >= GuardRules.CarGoes) Sunk.Add(car.gameObject.GetInstanceID());
            }
            On = true;
            _next = 0f;
        }

        internal static void Clear()
        {
            On = false;
            foreach (var record in Records) record.Replaced?.Dispose();
            Records.Clear();
            ByObject.Clear();
            Sunk.Clear();
            Cars.Clear();
            Told.Clear();
            Lost = 0;
        }

        // Before the game's own, which starts the six seconds after which it deletes the thing.
        private static void Entering(DynamicObject __instance, global::Water __0)
        {
            if (!On) return;
            try
            {
                Fired.Hook("guard DynamicObject OnEnteredWater");
                if (!__0 || !Weather.ModSea.IsTile(__0)) return;
                var car = __instance.GetComponentInParent<PlayerVehicle>();
                if (Remember(car ? null : __instance, car) != null) __instance.SetOverrideDestroyInWater(true);
            }
            catch (Exception e) { Fired.Failed(e); }
        }

        private static Record Remember(DynamicObject loose, PlayerVehicle car)
        {
            var top = car ? car.gameObject : loose.gameObject;
            int id = top.GetInstanceID();
            if (ByObject.TryGetValue(id, out var known)) return known;
            if (Sunk.Contains(id)) return null;
            var at = top.transform;
            var scene = top.scene.name;
            var path = DryPlaces.PathOf(at);
            // Back after a load: the same record takes the new object.
            foreach (var away in Records)
                if (!away.Present && Matches(away, scene, path, at.position))
                {
                    Take(away, loose, car);
                    return away;
                }
            var owner = top.GetComponent<WorldDynamicObject>();
            var main = top.GetComponentInChildren<Rigidbody>();
            var verdict = owner && main ? Candidates.Judge(owner, main, car, JobKind.None, Time.timeAsDouble) : Verdict.NotLoose;
            var care = GuardRules.Sort(false, at.position.y, verdict, owner && Jobs.IsGoods(owner));
            if (care == GuardRules.Care.Left) return null;
            var record = new Record
            {
                Care = care, Name = top.name, Scene = scene, Path = path, Start = at.position, Turn = at.rotation, Last = at.position,
                WasOverride = loose && loose.bOverrideDestoryInWater,
            };
            record.Facts.Owned = car && (car.IsPersonalVehicle() || Candidates.Occupied(car)) || Touched(loose);
            Records.Add(record);
            Take(record, loose, car);
            return record;
        }

        private static bool Matches(Record record, string scene, string path, Vector3 at) =>
            record.Worlds && record.Scene == scene && record.Path == path && (record.Start - at).magnitude < GuardRules.Same;

        private static void Take(Record record, DynamicObject loose, PlayerVehicle car)
        {
            var top = car ? car.gameObject : loose.gameObject;
            record.At = top.transform;
            record.Loose = loose;
            record.Car = car;
            record.Owner = top.GetComponent<WorldDynamicObject>();
            record.Worlds = record.Owner;
            record.Main = top.GetComponentInChildren<Rigidbody>();
            record.Stilled.Clear();
            ByObject[top.GetInstanceID()] = record;
            record.Replaced?.Dispose();
            record.Replaced = record.Owner
                ? ModInterop.Hook(Plugin.Instance, record.Owner, nameof(WorldDynamicObject.onReplacement),
                                  (Action<HawkNetworkObject>)(made => Replaced(record, made)))
                : null;
        }

        // The game swapped it for a new object: the record and the flag go with it.
        private static void Replaced(Record record, HawkNetworkObject made)
        {
            var behaviour = made?.GetNetworkBehaviour();
            if (!behaviour || !On) return;
            var car = behaviour.GetComponent<PlayerVehicle>();
            var loose = car ? null : behaviour.GetComponent<DynamicObject>();
            if (!car && !loose) return;
            Take(record, loose, car);
            if (loose) loose.SetOverrideDestroyInWater(true);
        }

        /// <summary>Every physics step while on.</summary>
        internal static void Step()
        {
            if (!On) return;
            PutBackRules.Each(Cars, HoldCar, CarFailed);
            if (Time.fixedTime < _next) return;
            _next = Time.fixedTime + Every;
            LookRound();
        }

        private static void HoldCar(PlayerVehicle car)
        {
            if (!car || Sunk.Contains(car.gameObject.GetInstanceID())) return;
            var movement = car.GetVehicleMovementBase();
            if (movement && movement.IsInWater()) HoldTimer(movement);
        }

        // One faulty thing must not stop the others: told once for each name.
        private static void Tell(string name, Exception e)
        {
            if (Told.Add(name)) Plugin.Write.LogError($"high water: '{name}': {e}");
        }

        private static void CarFailed(PlayerVehicle car, Exception e) => Tell(car ? car.name : "a vehicle", e);

        private static void Failed(Record r, Exception e) => Tell(r.Name, e);

        // The game's two seconds of deep water never run out. No patch: on Game Pass its check shares code with 335 methods.
        private static void HoldTimer(PlayerVehicleMovement movement)
        {
            if (_noTimer) return;
            try { SetTimer(movement); }
            catch (MissingFieldException e)
            {
                _noTimer = true;
                Plugin.Write.LogError("high water: cars sink on this game version: " + e.Message);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetTimer(PlayerVehicleMovement movement) => movement.timeInDeepDestroyWater = Time.time;

        private static bool InSea(PlayerVehicleMovement movement) => movement.water && Weather.ModSea.IsTile(movement.water);

        private static void Gather()
        {
            Cars.Clear();
            var manager = UnitySingleton<VehicleManager>.GetRawInstance();
            if (!manager) return;
            foreach (var car in ModInterop.Items<PlayerVehicle>(manager.GetVehicles()))
                if (car && car.gameObject.activeInHierarchy) Cars.Add(car);
        }

        internal static bool Loaded(Vector3 at)
        {
            var world = UnitySingleton<WorldManager>.GetRawInstance();
            return world && world.IsChunkLoaded(WorldManager.WorldToChunkSpace(at));
        }

        private static bool LoadedAt(double x, double z) => Loaded(new Vector3((float)x, 0f, (float)z));

        // Carried or grabbed at any time: a player's from then on. It is a copy by now, which the game deletes for good with its chunk.
        private static bool Touched(DynamicObject loose) => loose && (loose.HasGrabbers() || loose.GetLastGrabber());

        private static bool Held(Record r) => r.Loose && r.Loose.HasGrabbers() || r.Car && Candidates.Occupied(r.Car);

        private static void LookRound()
        {
            Gather();
            foreach (var car in Cars)
            {
                var movement = car.GetVehicleMovementBase();
                if (movement && movement.IsInWater() && InSea(movement) && !Candidates.TrafficDriver(car)) Remember(null, car);
            }
            bool missing = false;
            for (int i = Records.Count - 1; i >= 0; i--)
            {
                var r = Records[i];
                bool present = r.Present, held = present && Held(r);
                if (present) r.Last = r.At.position;
                // A thing without the game's world part is only kept while it is there.
                else if (!r.Worlds)
                {
                    Records.RemoveAt(i);
                    continue;
                }
                var todo = GuardRules.Look(r.Facts, present, Loaded(r.Last), present && r.Main && r.Main.IsSleeping(),
                                           present && GuardRules.AtEdge(r.Last.x, r.Last.z, LoadedAt), held, Every,
                                           present && Touched(r.Loose));
                if (held) Release(r);
                else if ((todo & GuardRules.Todo.Stop) != 0 && r.Owner) Still(r);
                if ((todo & GuardRules.Todo.Hold) != 0 && r.Owner) Keep(r);
                if ((todo & GuardRules.Todo.Lost) != 0)
                {
                    Lost++;
                    Plugin.Write.LogWarning($"high water: '{r.Name}' from {r.Start.ToString("F0")} is lost");
                }
                missing |= !present && !r.Facts.Away && !r.Facts.Lost;
            }
            if (missing) Find();
        }

        // Something that should be there again: looked for by where it started.
        private static void Find()
        {
            foreach (var loose in Object.FindObjectsOfType<DynamicObject>())
            {
                if (ByObject.ContainsKey(loose.gameObject.GetInstanceID()) || loose.GetComponentInParent<PlayerVehicle>()) continue;
                Reattach(loose, null);
            }
            foreach (var car in Cars)
                if (!ByObject.ContainsKey(car.gameObject.GetInstanceID())) Reattach(null, car);
        }

        private static void Reattach(DynamicObject loose, PlayerVehicle car)
        {
            var at = car ? car.transform : loose.transform;
            foreach (var r in Records)
            {
                if (r.Present || (r.Start - at.position).magnitude >= GuardRules.Same || r.Scene != at.gameObject.scene.name
                    || r.Path != DryPlaces.PathOf(at))
                    continue;
                Take(r, loose, car);
                if (loose) loose.SetOverrideDestroyInWater(true);
                return;
            }
        }

        private static void Still(Record r)
        {
            foreach (var body in r.At.GetComponentsInChildren<Rigidbody>())
            {
                if (body.isKinematic) continue;
                body.isKinematic = true;
                r.Stilled.Add(body);
            }
        }

        private static void Release(Record r)
        {
            foreach (var body in r.Stilled)
                if (body) body.isKinematic = false;
            r.Stilled.Clear();
        }

        private static void Keep(Record r)
        {
            if (r.WasAllowed == null) r.WasAllowed = r.Owner.IsAllowedSceneChange();
            if (r.Owner.IsAllowedSceneChange()) r.Owner.SetAllowedSceneChanged(false);
        }

        // ------------------------------------------------------------------ putting back

        /// <summary>The world's props and parked cars go back to where they were, a player's own car stays where it lies if it is
        /// upright and dry.</summary>
        /// <param name="atOnce">Also what a camera sees.</param>
        /// <returns>False while something waits to be out of view.</returns>
        internal static bool MoveBack(bool atOnce)
        {
            bool all = true;
            PutBackRules.Each(Records, r =>
            {
                if (r.Care != GuardRules.Care.Movable || !r.Present || Held(r)) return;
                var at = r.At.position;
                if (r.Car && r.Facts.Owned && r.At.up.y > Upright && at.y >= GuardRules.Flat) return;
                // Where its chunk isn't loaded it would be deleted: it stays where it lies.
                if ((at - r.Start).magnitude < Moved || !Loaded(r.Start)) return;
                if (!atOnce && (Seen(at) || Seen(r.Start))) all = false;
                else Move(r);
            }, Failed);
            return all;
        }

        /// <summary>What still lies in the sea goes back now, seen or not: the game would delete it.</summary>
        internal static void MoveSunk() => PutBackRules.Each(Records, MoveOneSunk, Failed);

        private static void MoveOneSunk(Record r)
        {
            if (r.Present && !Held(r) && r.At.position.y < GuardRules.Flat) Move(r);
        }

        private static void Move(Record r)
        {
            r.At.SetPositionAndRotation(r.Start, r.Turn);
            Release(r);
            foreach (var body in r.At.GetComponentsInChildren<Rigidbody>())
            {
                if (body.isKinematic) continue;
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        private static bool Seen(Vector3 at)
        {
            foreach (var view in ModCameras.All)
            {
                if (!view.IsValid || !view.Camera) continue;
                var local = view.Camera.transform.InverseTransformPoint(at);
                if (local.magnitude > SeenTo) continue;
                double high = Math.Tan(view.Camera.fieldOfView * Math.PI / 360);
                if (Sight.InView(local.x, local.y, local.z, high * view.Camera.aspect, high, 1.5)) return true;
            }
            return false;
        }

        private static void GiveOne(Record r)
        {
            if (r.Present)
            {
                Release(r);
                if (r.Loose) r.Loose.SetOverrideDestroyInWater(r.WasOverride);
                if (r.WasAllowed != null && r.Owner)
                {
                    if (!Loaded(r.At.position)) return;
                    // For a car that isn't a player's own the game's rule is: kept while someone drives it.
                    bool allowed = r.Car && !r.Car.IsPersonalVehicle() ? !Candidates.Occupied(r.Car) : r.WasAllowed.Value;
                    r.Owner.SetAllowedSceneChanged(allowed);
                }
            }
            r.Replaced?.Dispose();
            Records.Remove(r);
        }

        /// <summary>Every flag back as it was. What stands where its chunk isn't loaded stays kept until it is.</summary>
        /// <returns>False while something waits for its chunk.</returns>
        internal static bool GiveBack()
        {
            On = false;
            // Out of the list only once it is done; one that fails keeps its flag on, which keeps the thing.
            PutBackRules.Each(Records, GiveOne, (r, e) =>
            {
                Failed(r, e);
                Records.Remove(r);
            });
            if (Records.Count > 0) return false;
            Clear();
            return true;
        }
    }
}
