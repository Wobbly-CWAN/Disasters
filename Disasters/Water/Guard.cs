using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HawkNetworking;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Disasters.Water
{
    /// <summary>Nothing is lost in a raised sea: what the game would delete under water or out of the loaded part is kept, and
    /// remembered by its scene, path and start place until it is put back.</summary>
    internal static class Guard
    {
        private const float Every = 0.5f, Moved = 0.3f, Upright = 0.7f, SeenTo = 300f, Still2 = 0.25f;
        private const float Lift = 0.5f, Under = 2.5f, Deep = 80f;
        private const int Places = 3;
        private const float LongWait = 60f;
        private const float Twin = 0.5f;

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
            /// <summary>A vehicle that doesn't sink: never moved.</summary>
            internal bool Boat;
            /// <summary>A bumper boat: at home in its pool.</summary>
            internal bool Pooled;
            /// <summary>It was first seen with solid ground under it.</summary>
            internal bool Stood;
            /// <summary>Waiting: seconds it has lain still, and how often it was moved.</summary>
            internal float Calm;
            internal int Placed;
            /// <summary>A car put beside its taken place, or left where it lies: the put-back is done with it.</summary>
            internal bool Put;
            /// <summary>It is to go home once nobody sees it; its flags wait for that. How long it has been clear, the last
            /// look, and the turns a car didn't move.</summary>
            internal bool Due, Sent;
            internal float ClearFor, ClearAt;
            internal int Tried;
            /// <summary>A sunk car with no free place, told of once.</summary>
            internal bool Full;
            /// <summary>No scene file brings it back.</summary>
            internal bool Spawned;
            /// <summary>A KnightSword still fixed in its stone: the game takes it back itself when a storm ends.</summary>
            internal bool Stone;
            /// <summary>When it was last there, and whether its body was kinematic then.</summary>
            internal float SeenAt;
            internal bool Kinematic;
            /// <summary>For the log of a loss: when it was first remembered, and whether the game swapped it for a copy.
            /// </summary>
            internal float Since;
            internal bool Swapped;
            /// <summary>Since it was last there: it was seen switched off, and whether its chunk was loaded when first missed.
            /// </summary>
            internal bool Off;
            internal bool? PlaceLoaded;
            internal bool InGone;
            /// <summary>What it is a part of, a tent or a bench's switcher: whether it has one, and it.</summary>
            internal Transform Carrier;
            internal bool Rides;
            internal string CarrierName;
            internal float LookedAt;
            /// <summary>Its scene's root objects at the last look, -1 while it is there.</summary>
            internal int Roots = -1;
            internal DynamicObject Loose;
            internal PlayerVehicle Car;
            internal Rigidbody Main;
            internal bool WasOverride;
            internal bool? WasAllowed;
            internal readonly List<Rigidbody> Stilled = new List<Rigidbody>();
            internal ModHook Replaced;
            /// <summary>A road vehicle's: the game swaps one that burned out for its wreck.</summary>
            internal ModHook Burned;

            internal bool Present => At && At.gameObject.activeInHierarchy;
            internal string Home => Scene + "/" + Path;
        }

        private static readonly List<Record> Records = new List<Record>();
        // The put-back's lists: what goes now, what waits to be out of view, the cars whose home is taken, the ground taken.
        private static readonly List<(Record R, Vector3 Spot)> Going = new List<(Record, Vector3)>();
        private static readonly List<(Record R, Vector3 Spot)> Later = new List<(Record, Vector3)>();
        private static readonly HashSet<Record> Barred = new HashSet<Record>();
        private static readonly List<(GuardRules.Lot Lot, PlayerVehicle Car)> Lots = new List<(GuardRules.Lot, PlayerVehicle)>();
        // After the high water: what isn't safe to give its flags back yet. It outlives the high water.
        private static readonly List<Record> Waiting = new List<Record>();
        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        // The remembered things that a look found missing, by scene and path.
        private static readonly Dictionary<string, List<Record>> Gone = new Dictionary<string, List<Record>>();
        private static readonly Func<double, double, bool> LoadedPlace = LoadedAt;
        private static int _turn;
        private static float _nextWaiting;
        private static int _ground;
        private static readonly Dictionary<int, Record> ByObject = new Dictionary<int, Record>();
        private static readonly HashSet<int> Sunk = new HashSet<int>();
        private static readonly List<PlayerVehicle> Cars = new List<PlayerVehicle>();
        // Cars a player sat in since the high water began: theirs, also when they got out before the water came.
        private static readonly HashSet<int> Driven = new HashSet<int>();
        private static readonly HashSet<string> Told = new HashSet<string>();
        private static float _next;
        private static bool _noTimer, _noHealth;
        // The cars the sea has put out, each told once.
        private static readonly HashSet<int> PutOut = new HashSet<int>();
        // Of the waiting list since the high water ended: how each thing left it, and whether the long wait was told.
        private static int _back, _kept, _went;
        private static float _waitingSince;
        private static bool _toldWaiting;

        /// <summary>From <see cref="Begin"/> until the flags are given back or go to the waiting list.</summary>
        internal static bool On { get; private set; }

        /// <summary>How many things are remembered, and how many of them were given up as lost.</summary>
        internal static int Count => Records.Count;
        /// <summary>How many things still wait for their flags.</summary>
        internal static int Waits => Waiting.Count;
        internal static int Lost { get; private set; }
        /// <summary>Those of them a player had. For the self-test.</summary>
        internal static int LostOwn { get; private set; }

        /// <summary>A thing or car that may float.</summary>
        internal struct Candidate
        {
            internal int Id;
            internal Rigidbody Body;
            internal PlayerVehicle Car;
            internal bool Traffic;
        }

        /// <summary>Adds those that may float: the world's loose things and cars that have a home to go back to, and the traffic
        /// in the sea. Grabbed ones and cars with someone in them are among them; what a tornado holds isn't.</summary>
        internal static void Floatable(List<Candidate> into)
        {
            foreach (var r in Records)
            {
                if (r.Care != GuardRules.Care.Movable || !r.Present || r.Boat || r.Pooled || !r.Main || r.Stilled.Count > 0) continue;
                if (r.Owner && ObjectCatch.Holding(r.Owner.GetInstanceID()) || r.Car && ObjectCatch.Carrying(r.Car)) continue;
                into.Add(new Candidate { Id = r.At.gameObject.GetInstanceID(), Body = r.Main, Car = r.Car });
            }
            foreach (var car in Cars)
            {
                if (!car || !car.gameObject.activeInHierarchy || !Candidates.TrafficDriver(car)) continue;
                var movement = car.GetVehicleMovementBase();
                if (!movement || !movement.IsInWater() || !InSea(movement) || ObjectCatch.Carrying(car)) continue;
                var body = car.GetComponent<Rigidbody>();
                if (body) into.Add(new Candidate { Id = car.gameObject.GetInstanceID(), Body = body, Car = car, Traffic = true });
            }
        }

        internal static void Patch(PatchGroup g) =>
            g.Patch(g.Method(typeof(DynamicObject), "OnEnteredWater", typeof(global::Water), typeof(Collider)),
                    prefix: new HarmonyMethod(typeof(Guard), nameof(Entering)));

        /// <summary>Before the level moves: what the game is deleting already is left to it.</summary>
        internal static void Begin()
        {
            Clear();
            TakeOver();
            foreach (var loose in Object.FindObjectsOfType<DynamicObject>())
                if (loose.inWaterDestroyCoroutine != null && !ByObject.ContainsKey(loose.gameObject.GetInstanceID()))
                    Sunk.Add(loose.gameObject.GetInstanceID());
            Gather();
            foreach (var car in Cars)
            {
                var movement = car.GetVehicleMovementBase();
                if (movement && movement.IsInWater() && InSea(movement) && movement.GetDeepInWater() >= GuardRules.CarGoes
                    && !ByObject.ContainsKey(car.gameObject.GetInstanceID()))
                    Sunk.Add(car.gameObject.GetInstanceID());
            }
            On = true;
            _next = 0f;
        }

        // What waits from the last high water is this one's, with the flags it was first seen with: read anew they would be our
        // own, and it would be kept for ever.
        private static void TakeOver()
        {
            foreach (var r in Waiting)
            {
                if (!r.Present)
                {
                    r.Replaced?.Dispose();
                    r.Burned?.Dispose();
                    continue;
                }
                Records.Add(r);
                ByObject[r.At.gameObject.GetInstanceID()] = r;
                r.Facts.Away = r.Facts.Lost = r.Facts.Stopped = false;
                r.Facts.Missing = 0;
                r.Facts.Thrown = true;
                r.Calm = 0f;
                r.Placed = 0;
                r.Put = r.Full = false;
                r.Due = false;
                r.ClearFor = r.ClearAt = 0f;
                r.Tried = 0;
                r.InGone = false;
                r.LookedAt = Time.fixedTime;
                if (r.Loose) r.Loose.SetOverrideDestroyInWater(true);
            }
            Waiting.Clear();
        }

        /// <summary>The world or the mod is going: the waiting list too.</summary>
        internal static void Forget()
        {
            Clear();
            foreach (var record in Waiting)
            {
                record.Replaced?.Dispose();
                record.Burned?.Dispose();
            }
            Waiting.Clear();
        }

        /// <summary>The game or the mod is closing: what is loaded and over the sea gets its flags back without waiting.
        /// </summary>
        internal static void Quit() => PutBackRules.Each(Waiting, QuitOne, Failed);

        private static void QuitOne(Record r)
        {
            if (r.Present && GuardRules.Ready(Loaded(r.At.position), Held(r), r.Boat, r.Car, r.At.position.y, double.MaxValue)
                             == GuardRules.Give.Back)
                Restore(r);
        }

        /// <summary>The high water's own list. What waits stays.</summary>
        internal static void Clear()
        {
            On = false;
            foreach (var record in Records)
            {
                record.Replaced?.Dispose();
                record.Burned?.Dispose();
            }
            Records.Clear();
            ByObject.Clear();
            Sunk.Clear();
            Cars.Clear();
            Driven.Clear();
            Told.Clear();
            PutOut.Clear();
            Gone.Clear();
            _turn = 0;
            EndRound();
            Lost = LostOwn = 0;
            ResetWaiting();
        }

        private static void ResetWaiting()
        {
            _back = _kept = _went = 0;
            _waitingSince = Time.fixedTime;
            _toldWaiting = false;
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
            // One thing's fault is that thing's, and kept beats deleted: the flood goes on.
            catch (Exception e)
            {
                Tell(__instance ? __instance.name : "a thing", e);
                if (!__instance) return;
                try { __instance.SetOverrideDestroyInWater(true); }
                catch (Exception again) { Tell(__instance.name, again); }
            }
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
            var back = Back(scene, path, at.position, true, out bool there);
            if (back != null)
            {
                Rejoin(back, loose, car, there);
                return back;
            }
            var owner = top.GetComponent<WorldDynamicObject>();
            var main = top.GetComponentInChildren<Rigidbody>();
            var verdict = owner && main ? Candidates.Judge(owner, main, car, JobKind.None, Time.timeAsDouble) : Verdict.NotLoose;
            var care = GuardRules.Sort(false, at.position.y, verdict, owner && Jobs.IsGoods(owner));
            if (care == GuardRules.Care.Left) return null;
            var record = new Record
            {
                Care = care, Name = top.name, Scene = scene, Path = path, Start = at.position, Turn = at.rotation, Last = at.position,
                Stood = Below(at, at.position, Under, GuardRules.Low(car)) != null,
                WasOverride = loose && loose.bOverrideDestoryInWater,
            };
            record.Facts.Owned = car && (car.IsPersonalVehicle() || Candidates.Occupied(car) || Driven.Contains(id)) || Touched(loose);
            record.LookedAt = record.Since = Time.fixedTime;
            Records.Add(record);
            Take(record, loose, car);
            return record;
        }

        private static Record Back(string scene, string path, Vector3 at, bool nearest, out bool there)
        {
            there = false;
            if (Gone.Count == 0 || !Gone.TryGetValue(scene + "/" + path, out var list)) return null;
            int i = GuardRules.Match(list.Count, n => (list[n].Start - at).magnitude, nearest, out there);
            return i < 0 ? null : list[i];
        }

        private static void Rejoin(Record record, DynamicObject loose, PlayerVehicle car, bool there)
        {
            Take(record, loose, car);
            record.LookedAt = Time.fixedTime;
            if (there) return;
            // A world thing is built at its home: seen first after it had drifted, it has that home only now.
            var at = record.At;
            record.Start = record.Last = at.position;
            record.Turn = at.rotation;
            record.Stood = Below(at, at.position, Under, GuardRules.Low(record.Car)) != null;
        }

        private static void Miss(Record r)
        {
            if (r.InGone) return;
            if (!Gone.TryGetValue(r.Home, out var list)) Gone[r.Home] = list = new List<Record>();
            list.Add(r);
            r.InGone = true;
        }

        private static void Found(Record r)
        {
            if (!r.InGone) return;
            r.InGone = false;
            if (!Gone.TryGetValue(r.Home, out var list)) return;
            list.Remove(r);
            if (list.Count == 0) Gone.Remove(r.Home);
        }

        private static void Take(Record record, DynamicObject loose, PlayerVehicle car)
        {
            Found(record);
            var top = car ? car.gameObject : loose.gameObject;
            record.At = top.transform;
            record.Loose = loose;
            record.Car = car;
            var movement = car ? car.GetVehicleMovementBase() : null;
            record.Boat = movement && !movement.ShouldDestroyWhenUnderWaterTooLong();
            // A boat stays where it floats, whatever it was judged to be.
            if (record.Boat) record.Care = GuardRules.Care.Guarded;
            // The waves float a bumper boat; after them it goes back to its pool.
            record.Pooled = car && car.GetComponent<PlayerBumperBoat>();
            if (record.Pooled) record.Care = GuardRules.Care.Movable;
            record.Owner = top.GetComponent<WorldDynamicObject>();
            var up = record.At.parent;
            var carrier = up ? up.GetComponentInParent<HawkNetworkBehaviour>() : null;
            record.Rides = carrier;
            // The game object's: game classes hide "transform".
            record.Carrier = carrier ? carrier.gameObject.transform : null;
            record.CarrierName = carrier ? carrier.name : null;
            record.Worlds = record.Owner;
            // Here and not where it is first seen: a thing the game swaps for a copy changes sides.
            record.Spawned = Spawned(record.Owner);
            record.Main = top.GetComponentInChildren<Rigidbody>();
            record.Stilled.Clear();
            record.SeenAt = Time.fixedTime;
            record.Kinematic = record.Main && record.Main.isKinematic;
            record.Stone = loose && loose.GetComponent<KnightSword>() && record.Kinematic && !Touched(loose);
            ByObject[top.GetInstanceID()] = record;
            record.Replaced?.Dispose();
            record.Replaced = record.Owner
                ? ModInterop.Hook(Plugin.Instance, record.Owner, nameof(WorldDynamicObject.onReplacement),
                                  (Action<HawkNetworkObject>)(made => Replaced(record, made)))
                : null;
            record.Burned?.Dispose();
            var road = car ? ModInterop.As<PlayerVehicleRoadDestructable>(car.GetComponent<PlayerVehicleDestructable>()) : null;
            record.Burned = road
                ? ModInterop.Hook(Plugin.Instance, road, nameof(road.onServerDestructableVehicleReplaced),
                                  (Action<PlayerVehicleDestructable, HawkNetworkBehaviour>)((_, made) => Wrecked(record, made)))
                : null;
            if (record.Owner) Hanging.Watch(record.Owner, car, record.Main);
        }

        // It burned out, in the air or before the sea could put it out: the wreck is the car now. Its start and what is known of
        // it stay, so the wreck goes to the car's place.
        private static void Wrecked(Record record, HawkNetworkBehaviour made)
        {
            if (!made || !On && !Waiting.Contains(record)) return;
            var car = made.GetComponent<PlayerVehicle>();
            if (!car) return;
            string old = record.Name;
            Take(record, null, car);
            record.Name = car.name;
            Plugin.Write.LogInfo($"high water: '{old}' burned out, its wreck is kept");
        }

        // Made while the game runs, so it is in no scene file and its chunk doesn't bring it back.
        internal static bool Spawned(WorldDynamicObject owner) =>
            owner && (owner.networkObject != null ? !owner.networkObject.IsSceneNetworkObject() : !owner.IsOrignalObject());

        // The game swapped it for a new object: the record and the flag go with it.
        private static void Replaced(Record record, HawkNetworkObject made)
        {
            var behaviour = made?.GetNetworkBehaviour();
            if (!behaviour || !On && !Waiting.Contains(record)) return;
            var car = behaviour.GetComponent<PlayerVehicle>();
            var loose = car ? null : behaviour.GetComponent<DynamicObject>();
            if (!car && !loose) return;
            // The new object may not know who had the old one in their hands.
            record.Facts.Owned |= Touched(record.Loose);
            Take(record, loose, car);
            record.Swapped = true;
            if (loose) loose.SetOverrideDestroyInWater(true);
        }

        /// <summary>Every physics step while on, and after it while something waits.</summary>
        internal static void Step()
        {
            if (Waiting.Count > 0)
            {
                PutBackRules.Each(Waiting, HoldWaiting, Failed);
                if (Time.fixedTime >= _nextWaiting) WorkOff();
            }
            if (!On) return;
            PutBackRules.Each(Cars, HoldCar, CarFailed);
            Looks();
            LookAtSome();
        }

        private static void HoldCar(PlayerVehicle car)
        {
            if (!car || Sunk.Contains(car.gameObject.GetInstanceID())) return;
            var movement = car.GetVehicleMovementBase();
            if (!movement || !movement.IsInWater()) return;
            HoldTimer(movement);
            if (InSea(movement)) NoFire(car);
        }

        private static void HoldWaiting(Record r)
        {
            var movement = r.Car ? r.Car.GetVehicleMovementBase() : null;
            if (!movement || !movement.IsInWater()) return;
            HoldTimer(movement);
            if (InSea(movement)) NoFire(r.Car);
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

        // The game swaps a car that burned out for a wreck, under water too: in the sea it keeps some health and doesn't burn.
        private static void NoFire(PlayerVehicle car)
        {
            if (_noHealth) return;
            try { SetHealth(car); }
            catch (MissingFieldException e) { NoHealth(e); }
            catch (MissingMethodException e) { NoHealth(e); }
        }

        private static void NoHealth(Exception e)
        {
            _noHealth = true;
            Plugin.Write.LogError("high water: cars burn on this game version: " + e.Message);
        }

        // Nothing is repaired: the dents stay, and the car still drives.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetHealth(PlayerVehicle car)
        {
            var hull = car.GetComponent<PlayerVehicleDestructable>();
            if (!hull || hull.vehicleHealth >= GuardRules.Least) return;
            bool burning = hull.vehicleHealth <= 0;
            hull.vehicleHealth = GuardRules.Unburnt(hull.vehicleHealth);
            if (!burning) return;
            var road = ModInterop.As<PlayerVehicleRoadDestructable>(hull);
            if (road && road.onFireCoroutine != null)
            {
                road.StopCoroutine(road.onFireCoroutine);
                road.onFireCoroutine = null;
            }
            hull.OnHealthUpdated(hull.vehicleHealth);
            if (PutOut.Add(car.gameObject.GetInstanceID())) Plugin.Write.LogInfo($"high water: the sea put out '{car.name}'");
        }

        private static bool InSea(PlayerVehicleMovement movement) => movement.water && Weather.ModSea.IsTile(movement.water);

        private static void Gather()
        {
            Cars.Clear();
            var manager = UnitySingleton<VehicleManager>.GetRawInstance();
            if (!manager) return;
            foreach (var car in ModInterop.Items<PlayerVehicle>(manager.GetVehicles()))
            {
                if (!car || !car.gameObject.activeInHierarchy) continue;
                Cars.Add(car);
                if (Candidates.Occupied(car) && !Candidates.TrafficDriver(car)) Driven.Add(car.gameObject.GetInstanceID());
            }
        }

        internal static bool Loaded(Vector3 at)
        {
            var world = UnitySingleton<WorldManager>.GetRawInstance();
            return world && world.IsChunkLoaded(WorldManager.WorldToChunkSpace(at));
        }

        private static bool LoadedAt(double x, double z) => Loaded(new Vector3((float)x, 0f, (float)z));

        // Carried or grabbed at any time: a player's from then on. It is a copy by now, which the game deletes for good with its chunk.
        private static bool Touched(DynamicObject loose) => loose && (loose.HasGrabbers() || loose.GetLastGrabber());

        private static bool Strayed(Record r) => r.Owner && WorldManager.WorldToChunkSpace(r.At.position) != WorldManager.WorldToChunkSpace(r.Start);

        // Its home chunk was loaded anew while it was away: the world has built a new one where it started.
        private static bool Doubled(Record r)
        {
            if (!Strayed(r)) return false;
            foreach (var near in Physics.OverlapSphere(r.Start, Twin))
            {
                var other = near.GetComponentInParent<WorldDynamicObject>();
                if (!other || other.gameObject.transform == r.At || (other.gameObject.transform.position - r.Start).magnitude > Twin) continue;
                if (other.gameObject.scene.name == r.Scene && DryPlaces.PathOf(other.gameObject.transform) == r.Path) return true;
            }
            return false;
        }

        // A tornado's catch counts as held: such a thing or car isn't stopped or moved, and its flags wait.
        private static bool Held(Record r) => InHands(r) || Carried(r) || r.Owner && Hanging.Falling(r.Owner);

        private static bool InHands(Record r) => r.Loose && r.Loose.HasGrabbers() || r.Car && Candidates.Occupied(r.Car);

        private static bool Carried(Record r) => r.Owner && ObjectCatch.Holding(r.Owner.GetInstanceID()) || r.Car && ObjectCatch.Carrying(r.Car);

        // Twice a second: the cars in the sea, and what should be there again. A surge's round asks far more, so it is spread
        // over the physics steps, a part in each.
        private static void Looks()
        {
            bool surge = Weather.ModSea.SurgeLive;
            if (_round != null && !surge) EndRound();
            if (_round == null)
            {
                if (!surge) TellRounds();
                if (Time.fixedTime < _next) return;
                _next = Time.fixedTime + Every;
                if (surge) _round = SurgeRound();
            }
            long began = Stopwatch.GetTimestamp();
            if (_round == null) LookRound();
            else if (_round.MoveNext()) Took(_round.Current, began);
            else _round = null;
            Cost.Add(Cost.Slot.LookRound, began);
        }

        private static void LookRound()
        {
            Gather();
            foreach (var car in Cars) LookCar(car, false);
            FindMissing();
        }

        private static void LookCar(PlayerVehicle car, bool surge)
        {
            if (!car || Candidates.TrafficDriver(car)) return;
            var movement = car.GetVehicleMovementBase();
            if (movement && movement.IsInWater() && InSea(movement)) Remember(null, car);
            // A surge's water stands far over the game's tile until the level takes it over: what it covers is asked here.
            else if (surge && Met(car.transform.position))
            {
                long began = Stopwatch.GetTimestamp();
                try { Remember(null, car); }
                catch (Exception e) { Tell(car.name, e); }
                Took(RoundPart.Remember, began);
            }
        }

        private static void FindMissing()
        {
            if (!Missing()) return;
            long began = Stopwatch.GetTimestamp();
            Find();
            Cost.Add(Cost.Slot.Find, began);
        }

        private enum RoundPart { Gather, Cars, Within, Hits, Find, Remember }

        private const int CarsAStep = 8, HitsAStep = 24;
        private static IEnumerator<RoundPart> _round;
        private static readonly double[] RoundWorst = new double[Enum.GetValues(typeof(RoundPart)).Length];
        private static readonly List<Vector3> RoundPlayers = new List<Vector3>();

        // Each step of it gives the part it has just done.
        private static IEnumerator<RoundPart> SurgeRound()
        {
            Gather();
            yield return RoundPart.Gather;
            for (int i = 0; i < Cars.Count;)
            {
                for (int n = 0; n < CarsAStep && i < Cars.Count; n++, i++) LookCar(Cars[i], true);
                yield return RoundPart.Cars;
            }
            RoundPlayers.Clear();
            foreach (var player in Net.LocalPlayers)
                if (player.Position is Vector3 at) RoundPlayers.Add(at);
            int mask = LayerMask.GetMask("DynamicObject");
            foreach (var at in RoundPlayers)
            {
                int hits = Weather.ModSea.Within(at, Floaters.Take, Round, mask);
                yield return RoundPart.Within;
                for (int i = 0; i < hits;)
                {
                    for (int n = 0; n < HitsAStep && i < hits; n++, i++) LookHit(Round[i]);
                    yield return RoundPart.Hits;
                }
            }
            FindMissing();
            yield return RoundPart.Find;
        }

        private static void Took(RoundPart part, long began)
        {
            double ms = (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
            if (ms > RoundWorst[(int)part]) RoundWorst[(int)part] = ms;
        }

        // Once a surge is over: the dearest step of each part of its rounds, and the dearest single thing remembered.
        private static void TellRounds()
        {
            if (!(RoundWorst[(int)RoundPart.Gather] > 0)) return;
            var c = System.Globalization.CultureInfo.InvariantCulture;
            var line = "high water: the surge's looks, worst ms:";
            for (int i = 0; i < RoundWorst.Length; i++)
                line += string.Format(c, " {0} {1:F2}", (RoundPart)i, RoundWorst[i]);
            Plugin.Write.LogInfo(line);
            Array.Clear(RoundWorst, 0, RoundWorst.Length);
        }

        private static void EndRound()
        {
            _round = null;
            TellRounds();
        }

        private static bool Met(Vector3 at) =>
            GuardRules.UnderSurge(Weather.ModSea.Water(at.x, at.z), Weather.ModSea.LevelAt(at.x, at.z), at.y)
            && Weather.ModSea.Dry?.Invoke(at) != true;

        private static readonly Collider[] Round = new Collider[512];

        // A loose thing the surge has over it, as far round a player as anything floats: it gets what the game's tile gives one
        // that enters it.
        private static void LookHit(Collider hit)
        {
            var loose = hit ? hit.GetComponentInParent<DynamicObject>() : null;
            if (!loose || ByObject.ContainsKey(loose.gameObject.GetInstanceID())) return;
            try
            {
                if (loose.GetComponentInParent<PlayerVehicle>() || !Met(loose.transform.position)) return;
                long began = Stopwatch.GetTimestamp();
                if (Remember(loose, null) != null) loose.SetOverrideDestroyInWater(true);
                Took(RoundPart.Remember, began);
            }
            catch (Exception e) { Tell(loose.name, e); }
        }

        private static bool Missing()
        {
            foreach (var list in Gone.Values)
                foreach (var r in list)
                    if (!r.Facts.Away && !r.Facts.Lost) return true;
            return false;
        }

        // A few records in each physics step, so that many cost no hitch.
        private static void LookAtSome()
        {
            int i = GuardRules.Slice(Records.Count, _turn, out int take);
            for (int n = 0; n < take && i < Records.Count; n++)
            {
                var r = Records[i];
                try
                {
                    if (LookAt(r)) i++;
                }
                catch (Exception e)
                {
                    Failed(r, e);
                    i++;
                }
            }
            _turn = i;
        }

        // False if the record is gone from the list.
        private static bool LookAt(Record r)
        {
            double seconds = Time.fixedTime - r.LookedAt;
            r.LookedAt = Time.fixedTime;
            bool present = r.Present, hands = present && InHands(r), carried = present && Carried(r), held = hands || carried,
                 loaded = true, falling = present && r.Owner && Hanging.Falling(r.Owner);
            if (present)
            {
                Found(r);
                Noted(r);
                // Once it has been free it is a thing like any other.
                r.Stone &= r.Kinematic;
                r.Off = false;
                r.PlaceLoaded = null;
                r.Roots = -1;
                // A thing made under the raised sea touches it before it has its network object: asked again at each look.
                if (r.Owner) r.Spawned = Spawned(r.Owner);
            }
            // A thing without the game's world part is only kept while it is there.
            else if (!r.Worlds) return Drop(r);
            else
            {
                r.PlaceLoaded ??= Loaded(r.Last);
                if (r.At)
                {
                    // Only switched off: not lost, however long. A spawned one is never looked for.
                    r.Off |= (bool)r.Loose;
                    if (!r.Spawned) Miss(r);
                    Stays(r);
                    r.Facts.Missing = 0;
                    // Or the dear search would run twice a second for as long as it is off.
                    r.Facts.Away = true;
                    return true;
                }
                else
                {
                    loaded = Stays(r);
                    bool placed = r.Spawned ? r.PlaceLoaded.Value : Loaded(r.Last);
                    switch (GuardRules.Missing(r.Spawned, loaded, r.Off, placed, r.WasAllowed != null))
                    {
                        case GuardRules.Why.Used:
                            Plugin.Write.LogInfo($"high water: '{r.Name}' from {r.Start.ToString("F0")} was used up by the game");
                            return Drop(r);
                        case GuardRules.Why.Left:
                            Plugin.Write.LogInfo($"high water: '{r.Name}' from {r.Start.ToString("F0")} left with its chunk, as without a flood");
                            return Drop(r);
                        case GuardRules.Why.Lost:
                            if (WentAlong(r)) return Drop(r);
                            if (r.Stone && !r.Facts.Owned && !r.Facts.Thrown)
                            {
                                Plugin.Write.LogInfo($"high water: '{r.Name}' went back into its stone with the storm, as without a flood");
                                return Drop(r);
                            }
                            if (!Fell(r)) GiveUp(r);
                            return Drop(r);
                        default:
                            if (!r.Spawned) Miss(r);
                            break;
                    }
                }
            }
            bool asleep = present && r.Main && r.Main.IsSleeping();
            var todo = GuardRules.Look(r.Facts, present, loaded, asleep,
                                       present && !asleep && GuardRules.AtEdge(r.Last.x, r.Last.z, LoadedPlace), held, seconds,
                                       present && Touched(r.Loose), present && Strayed(r), carried && !hands, falling);
            if (held || falling) Release(r);
            else if ((todo & GuardRules.Todo.Stop) != 0 && r.Owner) Still(r);
            if ((todo & GuardRules.Todo.Hold) != 0 && r.Owner) Keep(r);
            if ((todo & GuardRules.Todo.Lost) != 0)
            {
                if (WentAlong(r)) return Drop(r);
                if (Fell(r)) return Drop(r);
                GiveUp(r);
            }
            return true;
        }

        private static void Noted(Record r)
        {
            r.Last = r.At.position;
            r.SeenAt = Time.fixedTime;
            r.Kinematic = r.Main && r.Main.isKinematic;
            // Taken off by a player or a tornado: what becomes of it is its own.
            if (r.Rides && r.Carrier && !r.At.IsChildOf(r.Carrier)) r.Rides = false;
        }

        // The game took what it was a part of, as it moves the wizard's tent on a new day: nothing is lost.
        private static bool WentAlong(Record r)
        {
            if (!GuardRules.Excused(false, r.Rides, r.Carrier)) return false;
            Plugin.Write.LogInfo($"high water: '{r.Name}' from {r.Start.ToString("F0")} went with '{r.CarrierName}', as without a flood");
            return true;
        }

        // Nobody's and far under the ground: it was falling already, and without a flood the game would have deleted it in the
        // sea. Its chunk brings it back.
        private static bool Fell(Record r)
        {
            if (r.Facts.Owned || r.Facts.Thrown || r.Last.y >= GuardRules.Fallen) return false;
            Plugin.Write.LogInfo($"high water: '{r.Name}' fell out of the world, as without a flood");
            return true;
        }

        private static void GiveUp(Record r)
        {
            Lost++;
            if (r.Facts.Owned) LostOwn++;
            Plugin.Write.LogWarning($"high water: '{r.Name}' from {r.Start.ToString("F0")} is lost: path {r.Path}, last at {r.Last.ToString("F0")}, "
                                    + $"scene {r.Scene}, spawned {r.Spawned}, place loaded {r.PlaceLoaded ?? Loaded(r.Last)}, "
                                    + $"kept {r.WasAllowed != null}, player's {r.Facts.Owned}, "
                                    + $"{Time.fixedTime - r.SeenAt:F1} s since last there, {Storm.Now()}, kinematic {r.Kinematic}, "
                                    + $"{Time.fixedTime - r.Since:F1} s after it was remembered, {(r.Last - r.Start).magnitude:F1} m from its start, "
                                    + $"replaced {r.Swapped}, owner {(r.Owner ? "alive" : "gone")}, near: {Namesakes(r)}");
        }

        // Up to three things by where it was last seen whose name begins with its own: a copy the game made would be one.
        private static string Namesakes(Record r)
        {
            try
            {
                string name = r.Name.Replace("(Clone)", "");
                var found = new List<string>();
                foreach (var one in Object.FindObjectsOfType<DynamicObject>())
                {
                    float away = (one.transform.position - r.Last).magnitude;
                    if (away > 5f || !one.name.StartsWith(name, StringComparison.Ordinal)) continue;
                    found.Add($"'{one.name}' {away:F1} m");
                    if (found.Count == 3) break;
                }
                return found.Count == 0 ? "none" : string.Join(", ", found);
            }
            catch (Exception e) { return e.GetType().Name; }
        }

        private static bool Drop(Record r)
        {
            Found(r);
            r.Replaced?.Dispose();
            r.Burned?.Dispose();
            Records.Remove(r);
            return false;
        }

        // Its scene is there and stays, and so does its chunk. The game empties a scene bit by bit before it unloads it. Loaded,
        // not only asked for; what is never unloaded is in no scene that can be asked.
        private static bool Stays(Record r)
        {
            if (r.Scene == "DontDestroyOnLoad") return true;
            var scene = SceneManager.GetSceneByName(r.Scene);
            if (!scene.isLoaded) return false;
            bool leaving = GuardRules.Leaving(r.Roots, scene.rootCount);
            r.Roots = scene.rootCount;
            return !leaving && Loaded(r.Last);
        }

        // Something that should be there again: those at their old places first, then what had drifted when first seen. An object
        // whose name is no missing thing's is left before its parents and path are asked for: each is a string of the game's.
        private static void Find()
        {
            if (Gone.Count == 0) return;
            // A name with a slash in it isn't the last part of its path: then every object is asked.
            var names = GuardRules.Names(Gone.Keys);
            foreach (var list in Gone.Values)
                foreach (var r in list)
                    if (r.Name.IndexOf('/') >= 0) names = null;
            var sought = new List<(DynamicObject Loose, PlayerVehicle Car, Transform At, string Scene, string Path)>();
            foreach (var one in Object.FindObjectsOfType<DynamicObject>()) Seek(one, null, names, sought);
            // A surge's round is spread over steps: a car may be gone since it was gathered.
            foreach (var car in Cars) if (car) Seek(null, car, names, sought);
            foreach (bool nearest in new[] { false, true })
            {
                if (Gone.Count == 0) return;
                foreach (var one in sought)
                {
                    if (ByObject.ContainsKey(one.At.gameObject.GetInstanceID())) continue;
                    var r = Back(one.Scene, one.Path, one.At.position, nearest, out bool there);
                    if (r == null) continue;
                    Rejoin(r, one.Loose, one.Car, there);
                    if (one.Loose) one.Loose.SetOverrideDestroyInWater(true);
                }
            }
        }

        private static void Seek(DynamicObject loose, PlayerVehicle car, HashSet<string> names,
                                 List<(DynamicObject, PlayerVehicle, Transform, string, string)> sought)
        {
            var at = car ? car.transform : loose.transform;
            if (names != null && !names.Contains(at.name) || ByObject.ContainsKey(at.gameObject.GetInstanceID())) return;
            // A car is looked for as a car. A spawned thing is never one that the world built anew.
            if (loose && loose.GetComponentInParent<PlayerVehicle>() || Spawned(at.GetComponent<WorldDynamicObject>())) return;
            sought.Add((loose, car, at, at.gameObject.scene.name, DryPlaces.PathOf(at)));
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

        /// <summary>Takes off our stop: <see cref="Hanging"/> lets it fall.</summary>
        internal static void LetFall(WorldDynamicObject owner)
        {
            if (ByObject.TryGetValue(owner.gameObject.GetInstanceID(), out var record)) Release(record);
            else
                foreach (var one in Waiting)
                    if (one.Owner == owner) Release(one);
        }

        /// <summary>Whether it is our stop that holds its body still.</summary>
        internal static bool Stills(WorldDynamicObject owner)
        {
            if (!ByObject.TryGetValue(owner.gameObject.GetInstanceID(), out var record))
                foreach (var one in Waiting)
                    if (one.Owner == owner) record = one;
            return record != null && record.Main && record.Stilled.Contains(record.Main);
        }

        private static void Keep(Record r)
        {
            if (r.WasAllowed == null) r.WasAllowed = r.Owner.IsAllowedSceneChange();
            if (r.Owner.IsAllowedSceneChange()) r.Owner.SetAllowedSceneChanged(false);
        }

        // ------------------------------------------------------------------ putting back

        /// <summary>The world's props and parked cars go back to where they were, a player's own stays where it lies if it is dry, a car also
        /// upright. A boat is never moved.</summary>
        /// <param name="atOnce">Also what a camera sees.</param>
        /// <returns>False while something waits to be out of view.</returns>
        internal static bool MoveBack(bool atOnce) =>
            Homewards(Records, (r, spot) => atOnce || !(Seen(r.At.position) || Seen(spot)));

        // Those it says go are moved; the others are still to go, and take their room from no one else.
        private static bool Homewards(IList<Record> list, Func<Record, Vector3, bool> goes)
        {
            bool all = true;
            Going.Clear();
            Later.Clear();
            PutBackRules.Each(list, r =>
            {
                if (r.Care != GuardRules.Care.Movable || !r.Present || r.Put) return;
                if (Held(r))
                {
                    if (r.Car) Floaters.Unweigh(r.At.gameObject.GetInstanceID());
                    return;
                }
                // Where its chunk isn't loaded it would be deleted: it stays where it lies.
                if (!Displaced(r, out var spot) || !Loaded(spot) || Doubled(r)) return;
                if (goes(r, spot)) Going.Add((r, spot));
                else { all = false; Later.Add((r, spot)); }
            }, Failed);
            // Things first: they take no room. A bumper boat's place is in its pool, not a parking spot.
            PutBackRules.Each(Going, one => { if (!one.R.Car || one.R.Pooled) Move(one.R, one.Spot); }, (one, e) => Failed(one.R, e));
            Going.RemoveAll(one => !one.R.Car || one.R.Pooled);
            if (Going.Count == 0) return all;
            try { if (!Park()) all = false; }
            catch (Exception e) { Tell("parking", e); }
            return all;
        }

        // Not where it belongs. A player's stays where they have it: their car on its wheels and dry, what they carried
        // somewhere dry. Not asked here: held, loaded, doubled, seen.
        private static bool Displaced(Record r, out Vector3 spot)
        {
            spot = default;
            if (r.Care != GuardRules.Care.Movable || !r.Present || r.Put) return false;
            var at = r.At.position;
            bool car = !r.Loose, dry = at.y >= GuardRules.Low(r.Car);
            double up = r.At.up.y;
            if (!MessRules.Displaced(true, true, false, r.Facts.Owned, dry, car, up, double.MaxValue)) return false;
            spot = Spot(r);
            return MessRules.Displaced(true, true, false, r.Facts.Owned, dry, car, up, (at - spot).magnitude);
        }

        // ------------------------------------------------------------------ cleaning up: home, a few at a time and unseen

        private static readonly List<Record> Chosen = new List<Record>(), Clearing = new List<Record>();
        private static int _dueTurn;

        // The high water's list while it lasts, the waiting list after it.
        private static List<Record> Listed => On ? Records : Waiting;

        /// <summary>How many things are due home.</summary>
        internal static int DueCount
        {
            get
            {
                int count = 0;
                foreach (var r in Listed)
                    if (r.Due && r.Present) count++;
                return count;
            }
        }

        /// <summary>The object is due home. For its weight: a car on its side would roll upright in view.</summary>
        internal static bool IsDue(int id)
        {
            foreach (var r in Listed)
                if (r.Due && r.At && r.At.gameObject.GetInstanceID() == id) return true;
            return false;
        }

        /// <summary>Something isn't at home yet, seen or not.</summary>
        internal static bool AnyDisplaced()
        {
            foreach (var r in Listed)
                if (r.Placed < MessRules.Moves && Displaced(r, out _)) return true;
            return false;
        }

        /// <summary>A few in each look: who has taken one in hand, what is due home, and how long it has been clear.</summary>
        internal static void LookDue()
        {
            var list = Listed;
            for (int n = 0; n < MessRules.Due && n < list.Count; n++)
            {
                _dueTurn = (_dueTurn + 1) % list.Count;
                var r = list[_dueTurn];
                try { LookDue(r); }
                catch (Exception e) { Failed(r, e); }
            }
        }

        private static void LookDue(Record r)
        {
            if (!r.Present)
            {
                r.Due = false;
                return;
            }
            // What a player picks up or drives off in is theirs from then on.
            if (InHands(r))
            {
                r.Facts.Owned = true;
                if (r.Car) Floaters.Unweigh(r.At.gameObject.GetInstanceID());
            }
            var spot = default(Vector3);
            r.Due = !Doubled(r) && r.Placed < MessRules.Moves && Displaced(r, out spot);
            bool clear = r.Due && !Held(r) && Loaded(spot) && ClearBoth(r, spot, Mess.Rules(r.At.position.y).Near);
            MessRules.Looked(ref r.ClearFor, ref r.ClearAt, Time.fixedTime, clear);
        }

        // Its place and its home.
        private static bool ClearBoth(Record r, Vector3 spot, float near)
        {
            var (radius, tall) = MessRules.Size(r.Car ? MessKind.Car : MessKind.Thing);
            return Views.Clear(r.At.position, radius, tall, near) && Views.Clear(spot, radius, tall, near);
        }

        // Asked again right before it is taken.
        private static bool Ready(Record r, out Vector3 spot)
        {
            spot = default;
            // The cheap ones first: a spot costs rays, and doubled an overlap.
            if (!r.Due || !r.Present) return false;
            var rules = Mess.Rules(r.At.position.y);
            if (!MessRules.Ready(rules, r.ClearFor)) return false;
            var at = default(Vector3);
            bool ready = Refusal(r, rules, ref at) == null;
            spot = at;
            return ready;
        }

        // What keeps a due thing from going now, apart from the time it has to be clear. Asked in MessRules.Hold's order.
        private static MessRules.Hold? Refusal(Record r, MessRules.Wait rules, ref Vector3 spot)
        {
            var at = spot;
            // Rays: asked once for both of its reasons.
            bool? clear = null;
            var first = MessRules.First(hold =>
            {
                switch (hold)
                {
                    case MessRules.Hold.NotDry: return !rules.May;
                    case MessRules.Hold.Held: return Held(r);
                    case MessRules.Hold.AtHome: return !Displaced(r, out at);
                    case MessRules.Hold.Unloaded: return !Loaded(at);
                    case MessRules.Hold.Doubled: return Doubled(r);
                    case MessRules.Hold.HomeNotDry: return !Mess.Rules(at.y).May;
                    case MessRules.Hold.NearPlayer:
                        return !(clear ??= ClearBoth(r, at, rules.Near)) && Math.Min(Floaters.Distance(r.At.position), Floaters.Distance(at)) < rules.Near;
                    // Only asked when no player is near.
                    case MessRules.Hold.InView: return !(clear ??= ClearBoth(r, at, rules.Near));
                    default: return false;
                }
            });
            spot = at;
            return first;
        }

        /// <summary>For the self-test: each due thing, where it is and belongs, and the first thing that keeps it.
        /// <c>Loaded</c>: its place and its home are both in a loaded part.</summary>
        internal static List<(string Line, bool Loaded)> DueLines()
        {
            var lines = new List<(string, bool)>();
            foreach (var r in Listed)
            {
                if (!r.Due || !r.Present) continue;
                var at = r.At.position;
                var home = Spot(r);
                var rules = Mess.Rules(at.y);
                var spot = default(Vector3);
                var hold = Refusal(r, rules, ref spot)
                           ?? (!MessRules.Ready(rules, r.ClearFor) ? MessRules.Hold.NotClearLong
                               : r.Car && (r.Tried > 0 || r.Full) ? MessRules.Hold.NoRoom : (MessRules.Hold?)null);
                lines.Add(($"'{r.Name}' at {at.ToString("F1")}, home {home.ToString("F1")}: {MessRules.Said(hold)}", Loaded(at) && Loaded(home)));
            }
            return lines;
        }

        /// <summary>The clean-up's turn: up to so many due things or cars go home.</summary>
        /// <returns>How many moved.</returns>
        internal static int CleanSome(bool cars, int most)
        {
            var list = Listed;
            Chosen.Clear();
            Clearing.Clear();
            foreach (var r in list)
            {
                if ((bool)r.Car != cars || !Ready(r, out _)) continue;
                Clearing.Add(r);
                if (Chosen.Count < most) Chosen.Add(r);
            }
            if (Chosen.Count == 0) return 0;
            // Where the cars are now, for their room.
            if (!On) Gather();
            int moved = Send(list, Chosen);
            if (!cars) return moved;
            bool all = false;
            foreach (var r in Chosen) all |= MessRules.Stuck(ref r.Tried, r.Sent);
            // Two cars on each other's places move together or never.
            if (all) moved += Send(list, Clearing);
            return moved;
        }

        private static int Send(List<Record> list, List<Record> go)
        {
            foreach (var r in go) r.Sent = false;
            Homewards(list, (r, spot) => go.Contains(r));
            int moved = 0;
            foreach (var r in go)
            {
                // Also one left where it lies, with its home taken: that is the end of it.
                if (!r.Sent && !r.Put) continue;
                r.Sent = true;
                Arrived(r);
                moved++;
            }
            return moved;
        }

        private static void Arrived(Record r)
        {
            r.Due = false;
            r.Calm = 0f;
            r.Placed++;
            r.ClearFor = r.ClearAt = 0f;
        }

        /// <summary>For the self-test: a loose thing as the high water leaves it, away from its home, on the waiting list.
        /// </summary>
        internal static bool LeftDue(DynamicObject loose, Vector3 to)
        {
            if (On || ByObject.ContainsKey(loose.gameObject.GetInstanceID())) return false;
            var r = Remember(loose, null);
            if (r == null) return false;
            Records.Remove(r);
            ByObject.Remove(loose.gameObject.GetInstanceID());
            Waiting.Add(r);
            r.At.position = to;
            r.Due = Displaced(r, out _);
            return r.Due;
        }

        /// <summary>"Stop all" with only this left: the due ones nobody sees, or whatever waits, seen or not.</summary>
        internal static void SendDue(bool all)
        {
            if (On) return;
            Gather();
            foreach (var r in Waiting) r.Sent = false;
            Homewards(Waiting, (r, spot) =>
            {
                if (all) return true;
                var (radius, tall) = MessRules.Size(r.Car ? MessKind.Car : MessKind.Thing);
                return r.Due && Views.Unseen(r.At.position, radius, tall) && Views.Unseen(spot, radius, tall);
            });
            foreach (var r in Waiting)
                if (r.Sent) Arrived(r);
                else if (all) r.Due = false;
        }

        /// <summary>No more cleaning up: flags go back as for any waiting thing, and things stay where they lie.</summary>
        internal static void NoMoreDue()
        {
            NoMoreDue(Records);
            NoMoreDue(Waiting);
        }

        private static void NoMoreDue(List<Record> list)
        {
            foreach (var r in list)
            {
                if (r.Due && r.Car && r.At) Floaters.Unweigh(r.At.gameObject.GetInstanceID());
                r.Due = false;
            }
        }

        // Cars go home only where there is room, and nothing is ever moved to make it.
        private static bool Park()
        {
            bool all = true;
            // A car that can't go home stays where it is, and takes that room from the others: found before any is moved.
            Barred.Clear();
            bool found = true;
            while (found)
            {
                found = false;
                Taken();
                foreach (var one in Going)
                {
                    if (Barred.Contains(one.R)) continue;
                    var home = LotOf(one.R.At, one.Spot, one.R.Turn);
                    if (Meeting(home)) { Barred.Add(one.R); found = true; break; }
                    Lots.Add((home, null));
                }
            }
            Taken();
            foreach (var one in Going)
            {
                if (Barred.Contains(one.R)) continue;
                Lots.Add((LotOf(one.R.At, one.Spot, one.R.Turn), null));
                Move(one.R, one.Spot);
            }
            foreach (var one in Going)
                if (Barred.Contains(one.R) && !Aside(one.R, one.Spot)) all = false;
            return all;
        }

        // The ground every car takes that isn't about to go: its own, or a stuck one's.
        private static void Taken()
        {
            Lots.Clear();
            foreach (var car in Cars)
            {
                if (!car || !car.gameObject.activeInHierarchy) continue;
                var going = Going.Find(one => one.R.Car == car);
                if (going.R != null && !Barred.Contains(going.R)) continue;
                var at = car.transform;
                Lots.Add((LotOf(at, at.position, at.rotation), car));
            }
        }

        private static bool Meeting(in GuardRules.Lot lot)
        {
            foreach (var one in Lots)
                if (GuardRules.Meets(lot, one.Lot)) return true;
            return false;
        }

        // Its home is taken. False to wait: only cars that are still to go are in the way.
        private static bool Aside(Record r, Vector3 spot)
        {
            var home = LotOf(r.At, spot, r.Turn);
            bool met = false, others = false;
            foreach (var one in Lots)
            {
                if (!GuardRules.Meets(home, one.Lot)) continue;
                met = true;
                if (!Later.Exists(l => one.Car && l.R.Car == one.Car)) others = true;
            }
            if (met && !others) return false;
            for (int i = 0; i < 8; i++)
            {
                var lot = GuardRules.Beside(home, i);
                var to = new Vector3((float)lot.X, spot.y, (float)lot.Z);
                if (Meeting(lot) || Later.Exists(l => l.R.Car && GuardRules.Meets(lot, LotOf(l.R.At, l.Spot, l.R.Turn)))
                    || !Open(r, to, spot.y - 0.5, spot.y + 0.5)) continue;
                Lots.Add((lot, null));
                r.Put = true;
                Move(r, to);
                Plugin.Write.LogInfo($"high water: '{r.Name}' stands beside its place, which is taken");
                return true;
            }
            r.Put = true;
            Plugin.Write.LogInfo($"high water: '{r.Name}' from {r.Start.ToString("F0")} stays where it lies: its place is taken and there is none beside it");
            return true;
        }

        // Loaded ground at this height to stand on, and no wall in the car's box.
        private static bool Open(Record r, Vector3 to, double least, double most)
        {
            if (!Loaded(to)) return false;
            var ground = Below(r.At, to, Under, GuardRules.Low(true));
            if (ground == null || ground < least || ground > most) return false;
            var size = Floaters.Size(r.At.gameObject.GetInstanceID());
            var half = new Vector3((float)size.Half.X - 0.1f, (float)size.Half.Y - 0.1f, (float)size.Half.Z - 0.1f);
            var middle = r.Turn * new Vector3((float)size.Middle.X, (float)size.Middle.Y, (float)size.Middle.Z);
            return !Physics.CheckBox(to + middle + Vector3.up * 0.4f, half, r.Turn, _ground, QueryTriggerInteraction.Ignore);
        }

        // A car under water goes only onto free ground: its spot, beside it, then the next stop or a place beside that. False
        // with none: it stays as it is, kept, and is asked about again.
        private static bool Dock(Record r, Vector3 spot)
        {
            // Not while its own place isn't loaded: the chunk would build it there again, and there would be two.
            if (!Reach(r, spot)) return false;
            Gather();
            if (_ground == 0) _ground = Disasters.Ground.Solid;
            var taken = new List<GuardRules.Lot>();
            foreach (var car in Cars)
                if (car && car != r.Car) taken.Add(LotOf(car.transform, car.transform.position, car.transform.rotation));
            foreach (var (lot, kind) in GuardRules.Berths(LotOf(r.At, spot, r.Turn)))
            {
                if (!GuardRules.Free(lot, taken)) continue;
                var to = new Vector3((float)lot.X, (float)lot.Y, (float)lot.Z);
                // Its own spot and a stop's middle are known places: a player's car is held there while nothing is loaded.
                bool known = kind == GuardRules.Berth.Home || kind == GuardRules.Berth.Stop && !Loaded(to);
                if (!(known ? Reach(r, to) : Open(r, to, to.y - (kind == GuardRules.Berth.BesideHome ? 0.5 : 1.5), to.y + 0.5))) continue;
                Move(r, to);
                r.Full = false;
                if (kind != GuardRules.Berth.Home)
                    Plugin.Write.LogInfo($"high water: '{r.Name}' from {r.Start.ToString("F0")} was put at {to.ToString("F0")}: its place is taken");
                return true;
            }
            if (!r.Full) Plugin.Write.LogInfo($"high water: '{r.Name}' from {r.Start.ToString("F0")} waits: there is no free place for it");
            r.Full = true;
            return false;
        }

        /// <summary>The ground a car takes at a place, turned so.</summary>
        internal static GuardRules.Lot LotOf(Transform car, Vector3 place, Quaternion turn)
        {
            var half = Floaters.Size(car.gameObject.GetInstanceID()).Half;
            var way = turn * Vector3.forward;
            way.y = 0f;
            // On its nose: its roof's way is along it too.
            if (way.sqrMagnitude < 0.04f) way = turn * Vector3.up;
            way.y = 0f;
            way.Normalize();
            return new GuardRules.Lot { X = place.x, Y = place.y, Z = place.z, Fx = way.x, Fz = way.z, Long = half.Z, Wide = half.X };
        }

        /// <summary>What still lies in the sea goes back now, seen or not: the game would delete it. Never a boat.</summary>
        internal static void MoveSunk() => PutBackRules.Each(Records, MoveOneSunk, Failed);

        private static void MoveOneSunk(Record r)
        {
            if (!r.Present || r.Boat || Held(r) || r.At.position.y >= GuardRules.Low(r.Car)) return;
            // A loose thing first seen that low lay there in the sea already: it isn't deleted where it is.
            if (r.Loose && r.Start.y < GuardRules.Flat) return;
            var spot = Spot(r);
            if (!r.Facts.Owned && Doubled(r)) return;
            if (r.Car && !r.Pooled) Dock(r, spot);
            else if (Reach(r, spot)) Move(r, spot);
        }

        // Where a thing may be moved to. A player's may also go where nothing is loaded: held there until someone comes. Only
        // a spawned one: a scene's thing is built anew by its own chunk and would stand there twice.
        private static bool Reach(Record r, Vector3 spot)
        {
            if (Loaded(spot)) return true;
            if (!r.Spawned || !(r.Facts.Owned || r.Facts.Thrown) || !r.Owner) return false;
            Keep(r);
            return true;
        }

        private static Vector3 Spot(Record r)
        {
            var start = r.Start;
            bool car = r.Car;
            double? ground = r.Stood || r.Pooled ? null : Below(r.At, start, Deep, GuardRules.Low(car));
            var spot = GuardRules.Spot(car, new SafeGround.Stop(start.x, start.y, start.z), r.Stood, ground,
                                       GuardRules.NearStop(start.x, start.z), r.Pooled);
            return new Vector3((float)spot.X, (float)spot.Y, (float)spot.Z);
        }

        // The highest solid ground from just over a place down, not the thing's own; null if there is none at low or higher.
        private static double? Below(Transform own, Vector3 from, float far, double low)
        {
            if (_ground == 0) _ground = Disasters.Ground.Solid;
            int hits = Touch.Ray(from + Vector3.up * Lift, Vector3.down, Hits, far, _ground, QueryTriggerInteraction.Ignore);
            double? ground = null;
            for (int i = 0; i < hits; i++)
            {
                var hit = Hits[i];
                if (!hit.collider || hit.collider.transform.IsChildOf(own)) continue;
                if (ground == null || hit.point.y > ground) ground = hit.point.y;
            }
            return ground >= low ? ground : null;
        }

        private static void Move(Record r, Vector3 to)
        {
            r.Sent = true;
            if (r.Car) Floaters.Unweigh(r.At.gameObject.GetInstanceID());
            Release(r);
            Set(r.At, to, r.Turn);
            // Parked again, as it was.
            if (r.Pooled && !Candidates.Occupied(r.Car)) r.Car.SetIsOptimized(true);
            var stop = GuardRules.NearStop(r.Start.x, r.Start.z);
            if (r.Facts.Owned && to.x == (float)stop.X && to.z == (float)stop.Z)
                Plugin.Write.LogInfo($"high water: '{r.Name}', a player's, was put by the bus stop at {to.ToString("F0")}");
            // Nothing loaded there to stand on: held until it is.
            if (!Loaded(to)) Still(r);
        }

        /// <summary>Put there and at rest.</summary>
        internal static void Set(Transform at, Vector3 to, Quaternion turn)
        {
            at.SetPositionAndRotation(to, turn);
            foreach (var body in at.GetComponentsInChildren<Rigidbody>())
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

        /// <summary>High water is over: what is there goes on the waiting list, and what is safe already gets its flags back at
        /// once.</summary>
        /// <param name="atOnce">Nothing is left for later: "Stop all", or the game is closing.</param>
        internal static void GiveBack(bool atOnce)
        {
            On = false;
            ResetWaiting();
            foreach (var r in Records)
                if (r.Present)
                {
                    r.Due = !atOnce && Displaced(r, out _);
                    r.ClearFor = r.ClearAt = 0f;
                    r.Calm = 0f;
                    r.Placed = 0;
                    Waiting.Add(r);
                }
                else
                {
                    r.Replaced?.Dispose();
                    r.Burned?.Dispose();
                }
            Records.Clear();
            ByObject.Clear();
            Sunk.Clear();
            Cars.Clear();
            Gone.Clear();
            WorkOff();
            int due = DueCount;
            Plugin.Write.LogInfo($"high water: over; {Waiting.Count - due} things wait for their chunk, their driver or to lie still, {due} are due home");
        }

        private static void WorkOff()
        {
            _nextWaiting = Time.fixedTime + Every;
            PutBackRules.Each(Waiting, Work, Failed);
            if (Waiting.Count == 0)
                Plugin.Write.LogInfo($"high water: nothing waits any more: {_back} given back, {_kept} kept, {_went} gone");
            else if (!_toldWaiting && Time.fixedTime - _waitingSince >= LongWait && Waiting.Exists(r => !r.Due))
            {
                _toldWaiting = true;
                var others = Waiting.FindAll(r => !r.Due);
                PutBackRules.Each(others.GetRange(0, Math.Min(5, others.Count)), TellWaiting, Failed);
            }
        }

        private static void TellWaiting(Record r)
        {
            if (!r.Present) return;
            var at = r.At.position;
            Plugin.Write.LogInfo($"high water: still waiting after {LongWait:F0} s: '{r.Name}' at {at.ToString("F0")}, "
                                 + $"chunk loaded {Loaded(at)}, held {Held(r)}, calm {r.Calm:F1} s, from {r.Start.ToString("F0")}, "
                                 + $"player's {r.Facts.Owned}, moved {r.Placed}x");
        }

        /// <summary>How many of the waiting things that are there lie within this of a place. For the self-test.</summary>
        internal static int WaitsNear(Vector3 at, float far)
        {
            int count = 0;
            foreach (var r in Waiting)
                if (r.Present && (r.At.position - at).magnitude <= far) count++;
            return count;
        }

        /// <summary>Whether an object is remembered, as a player's, and whether it is on the waiting list. For the self-test.
        /// </summary>
        internal static (bool Known, bool Owned, bool Waits) Of(GameObject top)
        {
            foreach (var r in Records)
                if (top && r.At == top.transform) return (true, r.Facts.Owned, false);
            foreach (var r in Waiting)
                if (top && r.At == top.transform) return (true, r.Facts.Owned, true);
            return default;
        }

        // One look at a waiting thing: its flags go back only when it is safe.
        private static void Work(Record r)
        {
            if (!r.Present)
            {
                // Only switched off: it is still there.
                if (r.At)
                {
                    if (r.Loose) r.Loose.SetOverrideDestroyInWater(r.WasOverride);
                }
                // Its keep switch is on: the game had no rule to delete it by.
                else if (r.WasAllowed != null && !WentAlong(r)) GiveUp(r);
                _went++;
                Done(r);
                return;
            }
            Noted(r);
            var at = r.Last;
            bool loaded = Loaded(at);
            var body = r.Main;
            r.Calm = !body || body.IsSleeping() || body.velocity.sqrMagnitude < Still2 ? r.Calm + Every : 0f;
            // Let go once its chunk is there; it hasn't fallen yet, so it isn't still.
            if (loaded && r.Stilled.Count > 0)
            {
                if (r.Boat)
                {
                    double ground = Math.Max(Weather.ModSea.Bed(at.x, at.z) + Weather.ModSea.Paving(at.x, at.z), Below(r.At, at, Deep, -1000) ?? -1000);
                    float y = (float)GuardRules.Down(at.y, ground);
                    if (y != at.y) Set(r.At, new Vector3(at.x, y, at.z), r.At.rotation);
                }
                Release(r);
                r.Calm = 0f;
            }
            switch (MessRules.Flags(GuardRules.Ready(loaded, Held(r), r.Boat, r.Car, at.y, r.Calm), r.Due))
            {
                case GuardRules.Give.Place:
                    Place(r);
                    break;
                case GuardRules.Give.Back:
                    Restore(r);
                    break;
            }
        }

        private static void Place(Record r)
        {
            // It lay that low when first seen: in the sea already, where it isn't deleted while the flag stays.
            // Nor beside its double, unless it is a player's: it keeps its flag where it is.
            if (r.Loose && r.Start.y < GuardRules.Flat || !r.Facts.Owned && Doubled(r))
            {
                _kept++;
                Done(r);
                return;
            }
            if (r.Placed >= Places)
            {
                Plugin.Write.LogWarning($"high water: '{r.Name}' from {r.Start.ToString("F0")} stays under water and is kept");
                _kept++;
                Done(r);
                return;
            }
            var spot = Spot(r);
            if (r.Car && !r.Pooled)
            {
                // No room isn't a try: it waits on the list until there is some.
                if (!Dock(r, spot)) return;
            }
            else
            {
                if (!Reach(r, spot)) return;
                Move(r, spot);
            }
            r.Placed++;
            r.Calm = 0f;
        }

        private static void Restore(Record r)
        {
            Release(r);
            if (r.Loose) r.Loose.SetOverrideDestroyInWater(r.WasOverride);
            if (r.WasAllowed != null && r.Owner)
            {
                // For a car that isn't a player's own the game's rule is: kept while someone drives it.
                bool allowed = r.Car && !r.Car.IsPersonalVehicle() ? !Candidates.Occupied(r.Car) : r.WasAllowed.Value;
                r.Owner.SetAllowedSceneChanged(allowed);
            }
            _back++;
            Done(r);
        }

        // Off the waiting list. Flags not given back by then stay on: kept beats deleted.
        private static void Done(Record r)
        {
            r.Replaced?.Dispose();
            r.Burned?.Dispose();
            Waiting.Remove(r);
        }
    }
}
