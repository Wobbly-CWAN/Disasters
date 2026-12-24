using System;
using System.Collections.Generic;
using HawkNetworking;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters
{
    /// <summary>The jobs the players are on, and the goods of delivery jobs, which fly and are never left where nobody gets
    /// to.</summary>
    internal static class Jobs
    {
        private const double FindEvery = 1, LookEvery = 0.25;
        private const float Below = 3f;

        private const float Fitting = 60f;

        // Goods, or a tool. Job is what fails should there be no way to get it back; a tool has none.
        private sealed class Cargo
        {
            internal WorldDynamicObject Owner;
            internal Rigidbody Main;
            internal JobMission Job;
            /// <summary>A delivery's goods fly by themselves, everything else only with a vehicle or out of a hand.</summary>
            internal bool Delivery;
            internal JobWatch Watch;
        }

        // The vehicle of a taxi or race driver, as these jobs can't be done with another one; or, without a job, one that stands
        // in the world for the jobs.
        private sealed class Ride
        {
            internal PlayerVehicle Vehicle;
            internal Rigidbody Main;
            internal JobMission Job;
            internal PlayerController Player;
            internal Quaternion Facing;
            internal bool ForWork;
            internal readonly JobWatch Watch = new JobWatch(8);
            // For another one, should a tornado wreck it: what it is, and how it stood.
            internal string Name, Asset;
            internal Vector3 Stood;
            internal PlayerVehicleDestructable Health;
            internal double Taken = double.NegativeInfinity, Fire = double.NaN;
            internal bool Burning;
        }

        private sealed class Missing
        {
            internal string Name, Asset;
            /// <summary>Its place, and where its centre of mass was there.</summary>
            internal Vector3 Stood, Middle;
            internal Quaternion Facing;
            internal Wrecked Watch;
        }

        private static readonly Dictionary<int, Cargo> Goods = new Dictionary<int, Cargo>();
        private static readonly Dictionary<int, Ride> Rides = new Dictionary<int, Ride>();
        // By the vehicle's ID, asked once: whether it stands there for the jobs.
        private static readonly Dictionary<int, bool> Works = new Dictionary<int, bool>();
        private static readonly List<int> Gone = new List<int>();
        private static readonly List<Missing> Wrecks = new List<Missing>();
        private static readonly List<JobMission> Active = new List<JobMission>();
        private static NothingLeft _wood = new NothingLeft();
        private static double _nextFind, _nextLook;

        /// <summary>For the self-test: how often something was put back, and how often a job was ended for want of it.</summary>
        internal static int PutBack { get; private set; }
        internal static int Failed { get; private set; }
        internal static int Renewed { get; private set; }
        /// <summary>For the self-test: a tornado had it in the air, and it isn't back yet where a player gets to it.</summary>
        internal static bool Flies(WorldDynamicObject owner) => owner && Goods.TryGetValue(owner.GetInstanceID(), out var goods) && goods.Watch.Flew;
        internal static bool Flies(PlayerVehicle vehicle) => vehicle && Rides.TryGetValue(vehicle.GetInstanceID(), out var ride) && ride.Watch.Flew;

        internal static string Tell(WorldDynamicObject owner) =>
            !owner ? "gone" : Goods.TryGetValue(owner.GetInstanceID(), out var goods) ? goods.Watch.Tell()
            : owner.GetComponent<PlayerVehicle>() is var vehicle && vehicle && Rides.TryGetValue(vehicle.GetInstanceID(), out var ride) ? ride.Watch.Tell() + (ObjectCatch.Locked(vehicle) ? ", pinned" : "") : "not known";

        private static void Read()
        {
            Active.Clear();
            var players = Net.Players;
            for (int i = 0; i < players.Count; i++)
            {
                var controller = ModInterop.As<PlayerController>(players[i].GameController);
                if (!controller) continue;
                var employment = controller.GetPlayerControllerEmployment();
                var job = employment ? employment.GetActiveJob() : null;
                if (job && !Active.Contains(job)) Active.Add(job);
            }
        }

        private static JobKind Of(JobMission job)
        {
            var dispenser = job.GetJobDispensor();
            return JobRules.Of(new JobFacts
            {
                Name = Candidates.TypeName(job),
                Allowed = Settings.DuringJobs.Value,
                Timed = job.GetComponent<JobMissionTimer>(),
                MayQuit = job.IsAllowedToQuit(),
                // Only a story task that wants this very job listens there, and while it does the place gives out no other job.
                Story = dispenser && dispenser.onClientJobCompleted != null,
            });
        }

        /// <summary>The strictest of the jobs the players are on.</summary>
        internal static JobKind Now()
        {
            Read();
            var kind = JobKind.None;
            foreach (var job in Active) kind = JobRules.Stricter(kind, Of(job));
            return kind;
        }

        /// <summary>Whether this player is on one of the jobs <see cref="Now"/> found.</summary>
        internal static bool Working(ModPlayer player)
        {
            var controller = ModInterop.As<PlayerController>(player.GameController);
            if (controller == null) return false;
            foreach (var job in Active)
                foreach (var other in ModInterop.Items<PlayerController>(job.GetControllersOnJob()))
                    if (other == controller) return true;
            return false;
        }

        internal static string Debug()
        {
            var kind = Now();
            return $"jobs: {kind}" + (Active.Count == 0 ? "" : $" ({string.Join(", ", Active.ConvertAll(j => Candidates.TypeName(j)))})") + $", goods {Goods.Count}, vehicles {Rides.Count}, put back {PutBack}, brought again {Renewed}, missing {Wrecks.Count}, failed {Failed}";
        }

        internal static bool IsGoods(WorldDynamicObject owner) => Goods.TryGetValue(owner.GetInstanceID(), out var goods) && goods.Delivery;

        /// <summary>A delivery job marks its goods with this, some of them before they are known here.</summary>
        internal static bool MayBeGoods(WorldDynamicObject owner) => owner.GetComponent<GrabStat>();

        /// <summary>It lies in or on a vehicle, which carries it.</summary>
        internal static bool InVehicle(Rigidbody body) => VehicleOf(body);

        private static PlayerVehicle VehicleOf(Rigidbody body) =>
            Under(body, LayerMask.GetMask("Vehicle"), Below, out var hit) ? hit.collider.GetComponentInParent<PlayerVehicle>() : null;

        // The closest thing below that isn't the body itself.
        private static bool Under(Rigidbody body, int mask, float reach, out RaycastHit closest)
        {
            closest = default;
            bool any = false;
            foreach (var hit in Physics.RaycastAll(body.worldCenterOfMass, Vector3.down, reach, mask, QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider || hit.collider.attachedRigidbody == body || (any && hit.distance >= closest.distance)) continue;
                closest = hit;
                any = true;
            }
            return any;
        }

        // The game gives each of a delivery's goods a grab counter and an icon in the world. Nothing else loose has both. What the
        // other jobs want brought in has an arrow over it.
        private static void Find()
        {
            JobMission delivery = null, bringing = null;
            foreach (var job in Active)
            {
                var kind = Of(job);
                if (kind == JobKind.Good && ModInterop.As<DeliveryJobMission>(job) != null) delivery = job;
                else if (kind == JobKind.Partly) bringing = job;
                if (kind == JobKind.Good && OwnVehicle(job)) FindRides(job);
            }
            if (delivery)
                foreach (var mark in Object.FindObjectsOfType<GrabStat>())
                    if (mark.GetComponent<WorldIcon>()) Add(mark.GetComponent<WorldDynamicObject>(), mark.GetComponent<Rigidbody>(), delivery, true, false);
            if (!bringing) return;
            foreach (var arrow in Object.FindObjectsOfType<PointingArrow>())
            {
                var owner = arrow.GetComponentInParent<WorldDynamicObject>();
                if (owner && !owner.GetComponent<PlayerVehicle>()) Add(owner, owner.GetComponentInChildren<Rigidbody>(), bringing, false, true);
            }
            foreach (var tool in Object.FindObjectsOfType<HandTool>())
                if (AnyoneNear(tool.transform.position, Fitting, Fitting))
                    Add(tool.GetComponentInParent<WorldDynamicObject>(), tool.GetComponentInParent<Rigidbody>(), null, false, true);
        }

        private static void Add(WorldDynamicObject owner, Rigidbody main, JobMission job, bool delivery, bool rescue)
        {
            if (!owner || !main || Goods.ContainsKey(owner.GetInstanceID())) return;
            Goods[owner.GetInstanceID()] = new Cargo { Owner = owner, Main = main, Job = job, Delivery = delivery, Watch = new JobWatch(rescue: rescue) };
        }

        private static bool OwnVehicle(JobMission job) => ModInterop.As<TaxiJobMission>(job) != null || ModInterop.As<RaceJobMission>(job) != null;

        private static void FindRides(JobMission job)
        {
            var players = ModInterop.Items<PlayerController>(job.GetControllersOnJob());
            foreach (var vehicle in ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles()))
            {
                if (!vehicle) continue;
                var driver = vehicle.GetDriverPlayerController();
                var main = vehicle.GetComponent<Rigidbody>();
                if (!driver || !main) continue;
                foreach (var player in players)
                    if (player == driver)
                    {
                        var ride = Add(vehicle, main);
                        ride.Job = job;
                        ride.Player = driver;
                    }
            }
        }

        private static Ride Add(PlayerVehicle vehicle, Rigidbody main)
        {
            if (!Rides.TryGetValue(vehicle.GetInstanceID(), out var ride))
                Rides[vehicle.GetInstanceID()] = ride = new Ride { Vehicle = vehicle, Main = main, Facing = Yaw(vehicle), Health = vehicle.GetComponent<PlayerVehicleDestructable>() };
            return ride;
        }

        private static Quaternion Yaw(PlayerVehicle vehicle) => Quaternion.Euler(0f, vehicle.transform.eulerAngles.y, 0f);

        // Also with nobody on a job. One in the traffic is brought back by TrafficCare.
        private static void FindForWork()
        {
            foreach (var vehicle in ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles()))
            {
                if (!vehicle || !vehicle.gameObject.activeInHierarchy) continue;
                int id = vehicle.GetInstanceID();
                if (!Works.TryGetValue(id, out bool works)) Works[id] = works = ForWork(vehicle);
                if (!works || (Rides.TryGetValue(id, out var known) && known.ForWork) || Candidates.TrafficDriver(vehicle)) continue;
                var main = vehicle.GetComponent<Rigidbody>();
                if (!main) continue;
                var ride = Add(vehicle, main);
                ride.ForWork = true;
                ride.Name = vehicle.name;
                ride.Asset = HawkNetworkManager.DefaultInstance.GetNetworkAssetReference(vehicle.GetAssetId())?.AssetGUID;
            }
        }

        private static bool ForWork(PlayerVehicle vehicle)
        {
            var scripts = new List<string>();
            foreach (var script in vehicle.GetComponentsInChildren<MonoBehaviour>(true))
                if (script) scripts.Add(Candidates.TypeName(script));
            return JobRules.ForWork(vehicle.name, scripts);
        }

        /// <summary>The game put a copy in a vehicle's place: it is the same one to us, with the place it goes back to.</summary>
        internal static void Replaced(WorldDynamicObject before, GameObject copy)
        {
            var old = before ? before.GetComponent<PlayerVehicle>() : null;
            var vehicle = copy.GetComponent<PlayerVehicle>();
            var main = copy.GetComponent<Rigidbody>();
            if (!old || !vehicle || !main || !Rides.TryGetValue(old.GetInstanceID(), out var ride)) return;
            Rides.Remove(old.GetInstanceID());
            ride.Vehicle = vehicle;
            ride.Main = main;
            ride.Health = copy.GetComponent<PlayerVehicleDestructable>();
            Rides[vehicle.GetInstanceID()] = ride;
        }

        /// <summary>In the physics step, while a tornado is there or something is still out of reach.</summary>
        internal static void Step(double now, bool tornado)
        {
            if (now >= _nextFind)
            {
                _nextFind = now + FindEvery;
                Read();
                if (Active.Count == 0)
                {
                    Goods.Clear();
                    _wood = new NothingLeft();
                }
                else
                {
                    if (tornado) Find();
                    Wood(now);
                }
                if (tornado) FindForWork();
            }
            if ((Goods.Count == 0 && Rides.Count == 0 && Wrecks.Count == 0) || now < _nextLook) return;
            _nextLook = now + LookEvery;
            Gone.Clear();
            foreach (var pair in Goods)
            {
                var goods = pair.Value;
                // Delivered, eaten by the sea, in a pocket, or its job is over.
                if (!goods.Owner || !goods.Main || !goods.Owner.gameObject.activeInHierarchy)
                {
                    _wood.Lost |= goods.Watch.Flew;
                    Gone.Add(pair.Key);
                }
                else Look(goods, now, tornado);
            }
            foreach (int id in Gone) Goods.Remove(id);
            Gone.Clear();
            foreach (var pair in Rides)
            {
                var ride = pair.Value;
                if (ride.Job is object && (!ride.Job || !OnJob(ride))) { ride.Job = null; ride.Player = null; }
                // Wrecked, sunk or left: the game itself ends the job.
                if (!ride.Vehicle || !ride.Main || !ride.Vehicle.gameObject.activeInHierarchy)
                {
                    Miss(ride, now);
                    Gone.Add(pair.Key);
                }
                else if (!(ride.ForWork || ride.Job)) Gone.Add(pair.Key);
                else Look(ride, now, tornado);
            }
            foreach (int id in Gone) Rides.Remove(id);
            for (int i = Wrecks.Count - 1; i >= 0; i--) Look(Wrecks[i], now);
        }

        private static bool Loaded(Vector3 at) => UnitySingleton<WorldManager>.Instance.IsChunkLoaded(WorldManager.WorldToChunkSpace(at));

        private static void Miss(Ride ride, double now)
        {
            var owner = ride.Vehicle ? ride.Vehicle.GetWorldDynamicObject() : null;
            if (ride.Asset == null || !Wrecked.Counts(ride.ForWork, owner && owner.IsReplaced(), ride.Watch.HasHome, ride.Watch.Flew, now - ride.Taken)
                || !Loaded(ride.Stood)) return;
            Wrecks.Add(new Missing { Name = ride.Name, Asset = ride.Asset, Stood = ride.Stood, Middle = Unity(ride.Watch.Home), Facing = ride.Facing, Watch = new Wrecked(now) });
        }

        private static void Look(Missing missing, double now)
        {
            double tornado = double.PositiveInfinity;
            foreach (var live in Engine.Vortexes)
                if (!live.Vortex.Entry.EndedAt.HasValue)
                    tornado = Math.Min(tornado, new Vector2(live.Vortex.Foot.x - missing.Stood.x, live.Vortex.Foot.z - missing.Stood.z).magnitude);
            var what = missing.Watch.Look(now, Loaded(missing.Stood), tornado);
            if (what == Fetch.Lost) Wrecks.Remove(missing);
            if (what != Fetch.Back || !Room(null, missing.Middle, false, out var middle)) return;
            missing.Watch.Asked(now);
            var to = missing.Stood + middle - missing.Middle + Vector3.up * 0.3f;
            // As the game makes the copy when a vehicle is first driven: it belongs to the island there and goes with it.
            var spawn = ModInterop.Method(typeof(NetworkPrefab), nameof(NetworkPrefab.SpawnNetworkPrefab), typeof(string));
            ModInterop.Call(spawn, null, missing.Asset, (Action<HawkNetworkBehaviour>)(made =>
            {
                if (!made || !Wrecks.Remove(missing)) return;
                Renewed++;
                Plugin.Write.LogInfo($"a tornado wrecked {missing.Name}, another one stands at {to}");
            }), (Vector3?)to, (Quaternion?)missing.Facing, null, true, true);
        }

        private static bool OnJob(Ride ride)
        {
            var employment = ride.Player ? ride.Player.GetPlayerControllerEmployment() : null;
            return employment && employment.GetActiveJob() == ride.Job;
        }

        private static double Height(Vector3 at) => Ground.Terrain(at.x, at.z, out var ground) ? at.y - ground : double.NaN;

        private static bool OnRoad(bool solid, RaycastHit below) => solid && below.collider.gameObject.layer == LayerMask.NameToLayer("Road");

        private static bool Fell(WorldDynamicObject owner) => owner && ObjectCatch.Holding(owner.GetInstanceID());

        private static V3 Plain(Vector3 v) => new V3(v.x, v.y, v.z);
        private static Vector3 Unity(V3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);

        private static void Look(Cargo goods, double now, bool tornado)
        {
            var body = goods.Main;
            var com = body.worldCenterOfMass;
            var at = Plain(com);
            var loose = goods.Owner.GetComponentInChildren<DynamicObject>();
            var vehicle = VehicleOf(body);
            bool solid = Under(body, Ground.Solid, vehicle ? Below * 2 : Below, out var below);
            double height = Height(com);
            var self = goods.Owner.gameObject.transform;
            var what = goods.Watch.Look(new JobLook
            {
                Now = now, At = at, Speed = body.velocity.magnitude, Tornado = tornado,
                Supported = solid, OnRoad = OnRoad(solid, below), OverGround = height,
                Held = Fell(goods.Owner) || (vehicle && Fell(vehicle.GetWorldDynamicObject())),
                Carried = loose && loose.HasGrabbers(), Aboard = vehicle && Candidates.Occupied(vehicle),
                PlayerNear = AnyoneNear(com, (float)JobWatch.Near, (float)JobWatch.NearUp),
                OutsideWalls = Borders.Outside(at),
                InSea = com.y < PathBuilder.SeaLevel + 1 && !(com.y - height > PathBuilder.SeaLevel - 1),
                Shut = () => Ground.PlaceOf(com + Vector3.up * 0.5f, self) != Place.Open,
            });
            if (what == Fetch.Lost)
            {
                goods.Watch.GiveUp();
                if (goods.Job) Fail(goods.Job, goods.Owner.gameObject.name + " can't be got back");
                return;
            }
            if (what != Fetch.Back || !Spot(Unity(goods.Watch.Home), out var to)) return;
            if (!Move(goods.Owner.gameObject, body, to + Vector3.up * 0.5f, Quaternion.identity, null)) { goods.Watch.NotYet(now); return; }
            goods.Watch.Returned(now);
            PutBack++;
            Plugin.Write.LogInfo($"{goods.Owner.gameObject.name} was out of reach at {com}, put back to {to}");
        }

        private static void Look(Ride ride, double now, bool tornado)
        {
            var vehicle = ride.Vehicle;
            var body = ride.Main;
            var com = body.worldCenterOfMass;
            var at = Plain(com);
            bool boat = ModInterop.As<PlayerVehicleSea>(vehicle) != null, held = Fell(vehicle.GetWorldDynamicObject());
            bool driven = vehicle.GetDriverPlayerController(), upright = vehicle.transform.up.y > 0.3f;
            bool solid = Under(body, Ground.Solid, Below, out var below);
            double height = Height(com);
            bool wet = com.y < PathBuilder.SeaLevel + 2 && !(com.y - height > PathBuilder.SeaLevel);
            bool helicopter = ModInterop.As<PlayerHelicopter>(vehicle) != null;
            // Up in the air is where it belongs.
            if (helicopter && driven && !held && upright && !solid) { ride.Watch.GiveUp(); return; }
            if (held) ride.Taken = now;
            // It blows up 6 s after its last health is gone. Not for ever: some can't.
            if (!ride.Health || ride.Health.GetHealth() > 0) ride.Fire = double.NaN;
            else if (double.IsNaN(ride.Fire)) ride.Fire = now;
            ride.Burning = ride.ForWork && now - ride.Fire < Wrecked.Burns && (ride.Watch.Flew || now - ride.Taken <= Wrecked.TakenFor);
            var what = ride.Watch.Look(new JobLook
            {
                Now = now, At = at, Speed = body.velocity.magnitude, Tornado = tornado, Held = held, Driven = driven,
                Supported = boat ? wet : solid,
                // Neither a boat over the sea's floor nor a helicopter on a roof is out of reach.
                OnRoad = boat ? wet : helicopter || OnRoad(solid, below),
                OverGround = height, OutsideWalls = Borders.Outside(at),
                PlayerNear = !driven && AnyoneNear(com, (float)JobWatch.Near, (float)JobWatch.NearUp),
                // The game takes away what sinks; what doesn't can't drive out either.
                InSea = !boat && com.y < PathBuilder.SeaLevel + 1 && !(com.y - height > PathBuilder.SeaLevel - 1),
                Helpless = !upright || (boat && !wet),
            });
            if (!ride.Watch.Flew && upright && (ride.Watch.Home - at).Length < 0.01)
            {
                ride.Facing = Yaw(vehicle);
                ride.Stood = vehicle.transform.position;
            }
            if (what == Fetch.Leave) return;
            var home = Unity(ride.Watch.Home);
            // The game takes an empty vehicle away with the part of the island it stands in; a driver brings that part along.
            bool loaded = (boat || Floor(home, out _)) && (ride.Job || Loaded(home));
            // Where the way home isn't loaded a driver never gets nearer to it; one nobody needs right now waits for that.
            if (what == Fetch.Lost || (!loaded && ride.Job))
            {
                ride.Watch.GiveUp();
                if (ride.Job) Fail(ride.Job, vehicle.name + " can't be got back", ride.Player);
                else Plugin.Write.LogInfo($"{vehicle.name} stays at {com}: it can't be got back");
                return;
            }
            if (!loaded || !Room(vehicle, home, boat, out home)) return;
            // The game pins every vehicle that stands still with nobody within a few metres, by a joint that holds it where it is
            // whatever moves it. Our hold takes the pin off by the next look, and the care gives it back.
            if (Unpin(vehicle, now)) return;
            if (!Move(vehicle.gameObject, body, home + Vector3.up * 0.5f, ride.Facing * Quaternion.Inverse(vehicle.transform.rotation), vehicle)) { ride.Watch.NotYet(now); return; }
            ride.Watch.Returned(now);
            PutBack++;
            foreach (var one in Together(vehicle)) if (ObjectCatch.Holding(one)) TrafficCare.Add(one, false, now);
            Plugin.Write.LogInfo($"{vehicle.name} was stuck at {com}, put back to {home}");
        }

        // Another vehicle can stand there by now, also the one the game brought in its place.
        private static bool Room(PlayerVehicle vehicle, Vector3 home, bool boat, out Vector3 to)
        {
            to = home;
            if (Free(vehicle, home)) return true;
            foreach (float far in new[] { 7f, 12f })
                for (int i = 0; i < 8; i++)
                {
                    to = home + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * far;
                    if (boat ? Ground.Terrain(to.x, to.z, out var bed) && bed > PathBuilder.SeaLevel - 1.5 : !Floor(to, out var floor) || !Floor(home, out var was) || Mathf.Abs(floor.y - was.y) > 1f
                        || Physics.CheckSphere(floor + Vector3.up * 2.6f, 2f, Ground.Solid, QueryTriggerInteraction.Ignore)) continue;
                    if (Free(vehicle, to)) return true;
                }
            return false;
        }

        private static bool Free(PlayerVehicle vehicle, Vector3 at)
        {
            foreach (var hit in Physics.OverlapSphere(at, 3.5f, LayerMask.GetMask("Vehicle"), QueryTriggerInteraction.Ignore))
            {
                var other = hit ? hit.GetComponentInParent<PlayerVehicle>() : null;
                if (other && other != vehicle) return false;
            }
            // Nor on top of somebody. Whoever sits in it is where it is.
            return (vehicle && Vector3.Distance(vehicle.transform.position, at) < 8f) || !AnyoneNear(at, 4f, 4f);
        }

        // The vehicle and what is coupled to it.
        private static HashSet<PlayerVehicle> Together(PlayerVehicle vehicle)
        {
            var bodies = new List<Rigidbody>(vehicle.GetComponentsInChildren<Rigidbody>());
            Coupled(bodies);
            var all = new HashSet<PlayerVehicle> { vehicle };
            foreach (var body in bodies)
                if (body.GetComponentInParent<PlayerVehicle>() is var other && other) all.Add(other);
            return all;
        }

        // Takes the pins off. True when there were any: they are gone after this frame. One that a mission locked stays locked, and
        // the watch notices that it didn't get home.
        private static bool Unpin(PlayerVehicle vehicle, double now)
        {
            bool any = false;
            foreach (var one in Together(vehicle))
            {
                if (ObjectCatch.Holding(one) || !ObjectCatch.Locked(one)) continue;
                ObjectCatch.Unpin(one);
                TrafficCare.Add(one, false, now);
                any = true;
            }
            return any;
        }

        // A trailer hangs on its tractor by a joint and has to come along.
        private static void Coupled(List<Rigidbody> bodies)
        {
            var joints = Object.FindObjectsOfType<Joint>();
            var known = new HashSet<int>();
            foreach (var body in bodies) known.Add(body.GetInstanceID());
            for (int before = 0; before != bodies.Count;)
            {
                before = bodies.Count;
                foreach (var joint in joints)
                {
                    var one = joint.GetComponent<Rigidbody>();
                    var other = joint.connectedBody;
                    if (!one || !other || known.Contains(one.GetInstanceID()) == known.Contains(other.GetInstanceID())) continue;
                    var next = (known.Contains(one.GetInstanceID()) ? other : one).GetComponentInParent<PlayerVehicle>();
                    if (!next) continue;
                    foreach (var body in next.GetComponentsInChildren<Rigidbody>())
                        if (known.Add(body.GetInstanceID())) bodies.Add(body);
                }
            }
        }

        // The thing with every body of it (jelly is two on a joint), and whoever sits in it: each on a joint too. False when it
        // didn't get there; then it is pinned again where it was.
        internal static bool Move(GameObject thing, Rigidbody main, Vector3 to, Quaternion turn, PlayerVehicle vehicle)
        {
            // Goods whose part of the island isn't loaded are pinned the same way. The game makes a new one where it is needed.
            foreach (var joint in thing.GetComponentsInChildren<FixedJoint>())
                if (joint.name == "Physics Holder") Object.DestroyImmediate(joint.gameObject);
            var bodies = new List<Rigidbody>(thing.GetComponentsInChildren<Rigidbody>());
            if (vehicle)
                foreach (var player in Net.LocalPlayers)
                {
                    var controller = ModInterop.As<PlayerController>(player.GameController);
                    var character = controller ? controller.GetPlayerCharacter() : null;
                    var interactor = controller ? controller.GetPlayerControllerInteractor() : null;
                    if (!character || !interactor || !interactor.HasEnteredAction()) continue;
                    var hip = character.GetHipRigidbody();
                    if (hip && Vector3.Distance(hip.position, main.position) < 8f) bodies.AddRange(character.GetComponentsInChildren<Rigidbody>());
                }
            if (vehicle) Coupled(bodies);
            var from = main.worldCenterOfMass;
            var places = new List<(Vector3 At, Quaternion Facing)>();
            foreach (var body in bodies) places.Add((to + turn * (body.transform.position - from), turn * body.transform.rotation));
            // Parents come before their children, whose places are set again after them.
            for (int i = 0; i < bodies.Count; i++)
            {
                bodies[i].position = places[i].At;
                bodies[i].rotation = places[i].Facing;
                bodies[i].transform.SetPositionAndRotation(places[i].At, places[i].Facing);
                if (bodies[i].isKinematic) continue;
                bodies[i].velocity = bodies[i].angularVelocity = Vector3.zero;
                // One that slept in its pin would hang where it is put.
                bodies[i].WakeUp();
            }
            // As the game does when it moves a player. These bodies are interpolated: moved between two physics steps an awake one goes
            // back to where it was without this, and by now its pin is off.
            Physics.SyncTransforms();
            if ((main.worldCenterOfMass - to).magnitude < 1f) return true;
            // The game's own way to look again whether goods have to be pinned.
            var owner = thing.GetComponent<WorldDynamicObject>();
            if (owner && !owner.IsAllowedSceneChange()) owner.SetAllowedSceneChanged(false);
            Plugin.Write.LogWarning($"{thing.name} couldn't be moved to {to}, it stays at {main.worldCenterOfMass}");
            return false;
        }

        private static bool Floor(Vector3 at, out Vector3 floor)
        {
            bool any = Physics.Raycast(at + Vector3.up, Vector3.down, out var hit, 6f, Ground.Solid, QueryTriggerInteraction.Ignore);
            floor = any ? hit.point : at;
            return any;
        }

        // Where it was, or, when that part of the island isn't loaded, on open ground beside a player.
        private static bool Spot(Vector3 home, out Vector3 to)
        {
            to = home;
            // With ground there but that part gone the game wouldn't pin it again: it only does so on a change.
            if (Loaded(home) && Floor(home, out _)) return true;
            foreach (var player in Net.LocalPlayers)
            {
                if (!(player.Position is Vector3 p)) continue;
                for (int i = 0; i < 8; i++)
                {
                    var beside = p + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * 2.5f;
                    if (!Floor(beside, out to) || Mathf.Abs(to.y - p.y) > 2.5f || to.y < PathBuilder.SeaLevel || !(Height(to) > -1 && Height(to) < 1)
                        || Physics.CheckSphere(to + Vector3.up, 0.6f, Ground.Solid, QueryTriggerInteraction.Ignore)) continue;
                    return true;
                }
            }
            return false;
        }

        // The game's own ends, as its clock would do it.
        private static void Fail(JobMission job, string why, PlayerController only = null)
        {
            Failed++;
            Plugin.Write.LogInfo($"{Candidates.TypeName(job)} ended: {why}");
            if (only) job.ServerJobFailed(only, "Ran out of time");
            else job.ServerJobFailed("Items were destroyed");
        }

        private static void Wood(double now)
        {
            if (!_wood.Lost) return;
            JobMission wood = null;
            foreach (var job in Active)
                if (ModInterop.As<WoodCutterJobMission>(job) != null) wood = job;
            if (!wood) { _wood.Lost = false; return; }
            int left = 0;
            foreach (var goods in Goods.Values)
                if (goods.Job == wood && goods.Owner) left++;
            foreach (var tree in Object.FindObjectsOfType<LumberTree>())
                if (tree.enabled) left++;
            foreach (var arrow in Object.FindObjectsOfType<PointingArrow>())
                if (arrow.GetComponentInParent<WorldDynamicObject>()) left++;
            if (!_wood.Look(now, left)) return;
            _wood = new NothingLeft();
            var timer = wood.GetComponent<JobMissionTimer>();
            var enough = timer ? timer.onTimerFinishedShouldJobSuccess : null;
            foreach (var player in new List<PlayerController>(ModInterop.Items<PlayerController>(wood.GetControllersOnJob())))
            {
                if (enough != null && enough.Invoke(player)) wood.ServerJobCompleted(player);
                else Fail(wood, "no wood is left", player);
            }
        }

        private static bool AnyoneNear(Vector3 at, float within, float up)
        {
            foreach (var player in Net.LocalPlayers)
                if (player.Position is Vector3 p && Mathf.Abs(p.y - at.y) <= up && Vector3.Distance(p, at) <= within) return true;
            return false;
        }

        /// <summary>Something a job needs isn't back yet where a player gets to it.</summary>
        internal static bool Waits()
        {
            if (_wood.Lost || Wrecks.Count > 0) return true;
            foreach (var goods in Goods.Values)
                if (goods.Owner && goods.Watch.Flew) return true;
            foreach (var ride in Rides.Values)
                // Also one that is gone since the last look: whether it was wrecked is still to be seen to.
                if (ride.Watch.Flew || ride.Burning) return true;
            return false;
        }

        internal static void Forget()
        {
            Goods.Clear();
            Rides.Clear();
            Wrecks.Clear();
            Works.Clear();
            Active.Clear();
            _wood = new NothingLeft();
            PutBack = Failed = Renewed = 0;
            _nextFind = _nextLook = 0;
        }
    }
}
