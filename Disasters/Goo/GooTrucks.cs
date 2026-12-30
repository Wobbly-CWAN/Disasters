using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Disasters.Tsunami;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Goo
{
    /// <summary>The power plant's own green fire engines (plan-goo-trucks 3.6): two at the plant once its chimneys have blown, one with each player among goo in
    /// the clean-up. The host's. Nothing here may end a leak.</summary>
    internal static class GooTrucks
    {
        private const string FireEngine = "c5c0efc7cfbdb8445bec8e1c3195b4a7";

        internal sealed class Made
        {
            internal GameObject Object;
            internal PlayerVehicle Vehicle;
            internal bool Plant;
            internal Vector3 Post, Side;
            internal Quaternion Turn;
            /// <summary>Upward of the ground it is to stand on.</summary>
            internal Vector3 Up = Vector3.up;
            internal int Leak;
            /// <summary>The player a town truck came for, since when they have been far off among other goo, and how many
            /// workers the log last heard of.</summary>
            internal uint For = CleanRules.NoPlayer;
            internal float FarSince = -1f;
            internal int CrewSaid = -1;
            /// <summary>The crew site it is the engine of (plan-goo-16), and how many workers that wants.</summary>
            internal GooSites.Camp Site;
            /// <summary>Times it was found askew and set upright.</summary>
            internal int Righted;
            /// <summary>When it came, since when it is still (negative: it isn't), and whether the game may pin it again.</summary>
            internal float Born, StillSince = -1f;
            internal bool Parked;
            /// <summary>A parked engine of ours held where it stands, what its body was held by before, and whether the log
            /// said it tilted all the same.</summary>
            internal bool Pinned, SaidTilted;
            internal RigidbodyConstraints Free;
            /// <summary>When the log may say again why it stays.</summary>
            internal float NextSaid;
            internal int CrewWanted;
            /// <summary>A site's engine that was taken: nobody is staffed at it any more.</summary>
            internal bool NoCrew;
            /// <summary>A player has used it: it is theirs now. When it was last in use, and since when nobody has been
            /// within <see cref="TruckRules.TheirsFar"/> (negative: somebody is).</summary>
            internal bool Theirs;
            internal float UsedAt = -1f, AloneSince = -1f;
            /// <summary>It came for a crew site.</summary>
            internal bool FromSite;
            /// <summary>The cover its crew wipes, and when that is looked for again.</summary>
            internal readonly List<GooCrew.Patch> Patches = new List<GooCrew.Patch>();
            internal float NextPatches;
            /// <summary>Its beacons: the renderers, how each was, and whether they flash.</summary>
            internal Renderer[] Beacons;
            internal bool[] BeaconRed, BeaconWas;
            internal bool Flashing;
        }

        internal static readonly List<Made> Trucks = new List<Made>();
        /// <summary>The self-test's: no trucks or workers in the other goo parts.</summary>
        internal static bool Off;

        private static readonly Vector3 Forecourt = new Vector3(-736f, 70.7f, -152f);
        private static readonly List<(Vector3 At, bool Plant, GooSites.Camp Site)> Coming = new List<(Vector3, bool, GooSites.Camp)>();
        private static int _wantPlant, _leak, _world;
        private static float _nextPlant, _nextTown, _nextTidy, _nextFollow, _nextNoPlace;
        private static RoadSpot.Search _search;
        // Keeps the game from pinning a new engine before it has settled.
        private static GameObject _park;
        private static float _nextSettle, _nextClaim;
        private static bool _searchPlant, _broken, _toldNoRoom, _toldFull;
        /// <summary>The player a town search is for, where they stood, the way they looked and why no road would do.</summary>
        private static ModPlayer _for;
        private static Vector3 _anchor;
        private static float _view;
        private static string _roadWhy;

        // For the self-test.
        internal static int Headlines { get; private set; }

        /// <summary>Trucks of ours that are still there.</summary>
        internal static int Count
        {
            get
            {
                for (int i = Trucks.Count - 1; i >= 0; i--)
                {
                    if (Trucks[i].Object) continue;
                    Plugin.Write.LogInfo("goo engine gone: the game destroyed it; " + Said(Trucks[i], Time.time));
                    Trucks.RemoveAt(i);
                }
                return Trucks.Count;
            }
        }

        private static bool Usable => !Off && !_broken && !TruckPaint.Broken && Spawned.Usable;

        private static void Break(Exception e)
        {
            _broken = true;
            _search = null;
            Plugin.Write.LogWarning("the goo leak goes on without the plant's trucks: " + e);
        }

        /// <summary>A leak begins: the plant is to get its pair, once its chimneys blow.</summary>
        internal static void Alarm()
        {
            if (!Net.IsAuthority) return;
            try
            {
                _leak++;
                GooCrew.Wake();
                _search = null;
                _nextPlant = 0f;
                _toldNoRoom = _toldFull = false;
                _nextNoPlace = 0f;
                int have = 0;
                for (int i = 0; i < Coming.Count; i++)
                    if (Coming[i].Plant) have++;
                for (int i = 0; i < Count; i++)
                    if (Trucks[i].Plant && !Trucks[i].Theirs) have++;
                _wantPlant = Usable ? Math.Max(0, 2 - have) : 0;
            }
            catch (Exception e) { Break(e); }
        }

        /// <summary>The clean-up begins: town trucks come to the players among goo.</summary>
        internal static void CleanUp()
        {
            if (!Net.IsAuthority || !Usable) return;
            try
            {
                for (int i = Count - 1; i >= 0; i--)
                    if (!Trucks[i].Plant && Trucks[i].Leak < _leak && MayGo(Trucks[i], out _, out _, out _)) Remove(i, "an old leak's, as the clean-up begins");
                _nextTown = _nextFollow = 0f;
                _toldFull = false;
            }
            catch (Exception e) { Break(e); }
        }

        internal static void Tick()
        {
            if (!Net.IsAuthority) return;
            GooCrew.Frame();
            if (!_broken)
                try
                {
                    TruckPaint.Step();
                    Claims();
                    Settle();
                    if (TruckPaint.Broken)
                    {
                        for (int i = Count - 1; i >= 0; i--) Remove(i, "the paint broke");
                        _search = null;
                    }
                    if (GooEvent.Cleaning) Follow();
                    Search();
                }
                catch (Exception e) { Break(e); }
            GooSites.Tick();
            if (GooEvent.Phase != GooPhase.Over) return;
            // Also after a break: the trucks that stand still go.
            try { Tidy(); }
            catch (Exception e) { if (!_broken) Break(e); }
            GooCrew.Dismiss();
        }

        // ------------------------------------------------------------------ where

        private static void Search()
        {
            if (!GooEvent.Live || !Usable)
            {
                _search = null;
                return;
            }
            if (_search == null) Begin();
            if (_search == null) return;
            var found = RoadSpot.Step(_search, (int)TruckRules.SpotChecks, out var at, out var turn);
            if (found == null) return;
            var search = _search;
            _search = null;
            if (found == true) Spawn(at, turn, _searchPlant);
            else if (_searchPlant)
            {
                if (!_toldNoRoom)
                    Plugin.Write.LogInfo($"goo truck: no place at the plant with {search.CrewRoom:F1} m for the crew beside it; refused by {RoadSpot.Why(search)}");
                // Two come: the second does without the room if need be.
                if (search.CrewRoom > 0f) _search = Plant(0f);
                else
                {
                    _toldNoRoom = true;
                    _nextPlant = Time.time + 10f;
                }
            }
            else if (search.Road)
            {
                _roadWhy = RoadSpot.Why(search);
                _search = Town(false);
            }
            else
            {
                // Never given up: again in ten seconds.
                _nextTown = Time.time + 10f;
                if (Time.time < _nextNoPlace) return;
                _nextNoPlace = Time.time + 30f;
                Plugin.Write.LogInfo($"goo truck: no place within {TruckRules.NearMost:F0} m of player {_for.NetworkId} at {_anchor}: " +
                                     $"road refused by {_roadWhy}; open refused by {RoadSpot.Why(search)}");
            }
        }

        private static void Begin()
        {
            float now = Time.time;
            if (_wantPlant > 0 && now >= _nextPlant && GooEvent.Erupted)
            {
                _nextPlant = now + 2f;
                if (!Puddles.Ground(Forecourt)) return;
                _searchPlant = true;
                _search = Plant(3.6f);
            }
            else if (now >= _nextTown && GooEvent.Cleaning)
            {
                _nextTown = now + 2f;
                if (Engine.Vortexes.Count > 0 || Flood.FloodEvent.Live || Water.HighWater.On || !Wanting(out _for, out _anchor)) return;
                if (Count + Coming.Count - Own() >= (int)TruckRules.TruckCap && !MakeRoom())
                {
                    _nextTown = now + 10f;
                    return;
                }
                _searchPlant = false;
                _view = Heading(_for);
                _search = Town(true);
            }
        }

        // The first of the first two players among goo who has no town truck near.
        private static bool Wanting(out ModPlayer who, out Vector3 at)
        {
            var players = Net.LocalPlayers;
            int among = 0;
            for (int i = 0; i < players.Count && among < 2; i++)
            {
                var position = players[i].Position;
                if (!position.HasValue || !GooPool.GooNear(position.Value, (float)TruckRules.NearGoo, out _)) continue;
                among++;
                if (Served(position.Value)) continue;
                who = players[i];
                at = position.Value;
                return true;
            }
            who = null;
            at = default;
            return false;
        }

        // The crew sites' engines, standing or on their way, have a cap of their own; a player's count against none.
        private static int Own()
        {
            int n = 0;
            for (int i = 0; i < Trucks.Count; i++)
                if (Trucks[i].Site != null || Trucks[i].Theirs) n++;
            for (int i = 0; i < Coming.Count; i++)
                if (Coming[i].Site != null) n++;
            return n;
        }

        private static bool Served(Vector3 at)
        {
            for (int i = 0; i < Trucks.Count; i++)
                if (!Trucks[i].Plant && Trucks[i].Object && (Trucks[i].Site == null || !Trucks[i].Site.Finished) && Vector3.Distance(Trucks[i].Object.transform.position, at) <= TruckRules.NearFar)
                    return true;
            for (int i = 0; i < Coming.Count; i++)
                if (!Coming[i].Plant && Vector3.Distance(Coming[i].At, at) <= TruckRules.NearFar) return true;
            return false;
        }

        // The cap is reached: the town truck farthest from everyone goes, if nobody uses it or is near.
        private static bool MakeRoom()
        {
            int best = -1;
            float farthest = (float)TruckRules.NearFar;
            for (int i = Count - 1; i >= 0; i--)
            {
                if (Trucks[i].Plant || Trucks[i].Site != null || Trucks[i].Theirs) continue;
                float near = float.MaxValue;
                var players = Net.LocalPlayers;
                for (int k = 0; k < players.Count; k++)
                    if (players[k].Position.HasValue)
                        near = Mathf.Min(near, Vector3.Distance(players[k].Position.Value, Trucks[i].Object.transform.position));
                if (near <= farthest || Used(Trucks[i]) || !GooSites.MayVanish(Trucks[i].Object.transform.position)) continue;
                farthest = near;
                best = i;
            }
            if (best < 0)
            {
                if (!_toldFull)
                    Plugin.Write.LogInfo($"goo trucks: {Count - Own()} standing, none may go: the plant's stay, and each town truck is used or within {TruckRules.NearFar:F0} m of a player");
                _toldFull = true;
                return false;
            }
            Puff(Trucks[best]);
            Plugin.Write.LogInfo($"goo truck at {Trucks[best].Post} left: room for another, it was {farthest:F0} m from everyone");
            return Remove(best, "room for another");
        }

        // Every 2 s: a town truck whose player has gone on to other goo leaves, so that the next can come to them.
        private static void Follow()
        {
            float now = Time.time;
            if (now < _nextFollow) return;
            _nextFollow = now + 2f;
            for (int i = Count - 1; i >= 0; i--)
            {
                var truck = Trucks[i];
                if (truck.Plant || truck.Theirs || truck.For == CleanRules.NoPlayer) continue;
                var player = Of(truck.For);
                float far = player != null && player.Position.HasValue
                    ? Vector3.Distance(player.Position.Value, truck.Object.transform.position) : 0f;
                if (far <= TruckRules.NearFar || !GooPool.GooNear(player.Position.Value, (float)TruckRules.NearGoo, out _))
                {
                    truck.FarSince = -1f;
                    continue;
                }
                if (truck.FarSince < 0f) truck.FarSince = now;
                if (now - truck.FarSince < TruckRules.NearWait || Used(truck) || !GooSites.MayVanish(truck.Object.transform.position)) continue;
                Puff(truck);
                Plugin.Write.LogInfo($"goo truck at {truck.Post} left: player {truck.For} is {far:F0} m away among other goo");
                if (!Remove(i, "its player is far off among other goo")) continue;
                _nextTown = Math.Min(_nextTown, now);
            }
        }

        private static ModPlayer Of(uint id)
        {
            var players = Net.LocalPlayers;
            for (int i = 0; i < players.Count; i++)
                if (players[i].NetworkId == id) return players[i];
            return null;
        }

        // The way their camera looks, else their character, in degrees.
        private static float Heading(ModPlayer player)
        {
            var cameras = ModCameras.All;
            for (int i = 0; i < cameras.Count; i++)
            {
                if (!cameras[i].IsValid || cameras[i].LocalPlayerId != player.LocalPlayerId) continue;
                var way = cameras[i].Camera.transform.forward;
                if (way.x * way.x + way.z * way.z > 0.01f) return Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
            }
            try { return Facing(player); }
            catch (Exception) { return 0f; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float Facing(ModPlayer player)
        {
            var controller = ModInterop.As<PlayerController>(player.GameController);
            var character = controller != null ? controller.GetPlayerCharacter() : null;
            return character ? character.GetPlayerRotation().eulerAngles.y : 0f;
        }

        private static RoadSpot.Search Plant(float crewRoom) => new RoadSpot.Search
        {
            Near = Forecourt, Least = 0f, Most = 50f, Road = false, Level = true, Headings = new[] { 0f, 45f, 315f, 90f },
            Allowed = AtPlant, CrewRoom = crewRoom,
        };

        private static RoadSpot.Search Town(bool road)
        {
            var search = new RoadSpot.Search
            {
                Near = _anchor, Least = (float)TruckRules.TruckFromPlayer, Most = (float)TruckRules.NearMost, Road = road, Start = _view,
                Headings = new[] { 0f, 45f, 90f, 135f }, Allowed = InTownUnmade,
            };
            // Along the street where one is near (fix-6 F2.3).
            if (road && RoadCache.Nearest(_anchor, 45f, out var by) && GooSites.Along(by, out var bearing)) search.Headings = new[] { bearing, bearing + 180f };
            return search;
        }

        private static bool AtPlant(Vector3 ground) =>
            ground.y >= 70f && ground.y <= 71.5f && !(ground.x >= -773f && ground.x <= -713f && ground.z >= -284f && ground.z <= -166f)
            && Free(ground) && GooSites.MayAppear(ground);

        private static readonly Func<Vector3, bool> InTownUnmade = ground => InTown(ground) && GooSites.MayAppear(ground);

        internal static bool InTown(Vector3 ground)
        {
            if (!Free(ground)) return false;
            var puddles = Puddles.List;
            for (int i = 0; i < puddles.Count; i++)
                if (Puddles.Loaded(puddles[i])
                    && Vector3.Distance(puddles[i].Place.Point, ground) <= puddles[i].Body + TruckRules.TruckFromGoo + 4.5) return false;
            return true;
        }

        // Away from the players and from our other trucks, those still on their way too.
        private static bool Free(Vector3 ground)
        {
            foreach (var player in Net.LocalPlayers)
                if (player.Position.HasValue && Vector3.Distance(player.Position.Value, ground) < TruckRules.TruckFromPlayer) return false;
            foreach (var truck in Trucks)
                if (truck.Object && Vector3.Distance(truck.Object.transform.position, ground) < TruckRules.TruckApart) return false;
            foreach (var spot in Coming)
                if (Vector3.Distance(spot.At, ground) < TruckRules.TruckApart) return false;
            return true;
        }

        /// <summary>A search of the trucks' own is running: the sites' waits.</summary>
        internal static bool Searching => _search != null;

        /// <summary>No engine of ours, standing or on its way, within so far.</summary>
        internal static bool Apart(Vector3 at, float far)
        {
            for (int i = 0; i < Trucks.Count; i++)
                if (Trucks[i].Object && Flat(Trucks[i].Object.transform.position, at) < far) return false;
            for (int i = 0; i < Coming.Count; i++)
                if (Flat(Coming[i].At, at) < far) return false;
            return true;
        }

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        /// <summary>How far the nearest of our plant or town trucks is, <see cref="float.MaxValue"/> for none.</summary>
        internal static float NearestTo(Vector3? at, bool plant)
        {
            float least = float.MaxValue;
            if (!at.HasValue) return least;
            for (int i = 0; i < Trucks.Count; i++)
                if (Trucks[i].Plant == plant && Trucks[i].Object)
                    least = Mathf.Min(least, Vector3.Distance(at.Value, Trucks[i].Object.transform.position));
            return least;
        }

        // ------------------------------------------------------------------ making

        private static void Spawn(Vector3 at, Quaternion turn, bool plant)
        {
            if (plant) _wantPlant--;
            var goo = plant ? new Vector3((float)GooPlan.PlantX, at.y, (float)GooPlan.PlantZ)
                : GooPool.GooNear(at, float.MaxValue, out var near) ? near : _anchor;
            var truck = new Made { Plant = plant, Post = at, Turn = turn, Side = SideTo(turn, goo - at), Leak = _leak };
            if (!plant) truck.For = _for.NetworkId;
            if (!Order(truck)) _wantPlant = 0;
        }

        /// <summary>A crew site's engine at a spot, its goo there. False: it can't be made.</summary>
        internal static bool SpawnSite(Vector3 at, Quaternion turn, Vector3 up, Vector3 goo, GooSites.Camp site) =>
            Usable && Order(new Made
            {
                FromSite = true,
                Post = at, Turn = turn, Up = up, Side = SideTo(turn, goo - at), Leak = _leak, Site = site, CrewWanted = site.Workers,
            });

        private static Vector3 SideTo(Quaternion turn, Vector3 toGoo)
        {
            var right = turn * Vector3.right;
            return Vector3.Dot(toGoo, right) >= 0f ? right : -right;
        }

        private static bool Order(Made truck)
        {
            int world = _world;
            var coming = (truck.Post, truck.Plant, truck.Site);
            Coming.Add(coming);
            if (Spawned.Make(FireEngine, truck.Post + Vector3.up * 0.6f, truck.Turn, engine =>
                {
                    if (world != _world) return;
                    Coming.Remove(coming);
                    if (engine != null) Add(engine, truck);
                }))
                return true;
            Coming.Remove(coming);
            return false;
        }

        // Called by the game's own spawn: nothing may be thrown back into it.
        private static void Add(GameObject engine, Made truck)
        {
            try
            {
                Unlocking(engine);
                TruckPaint.Learn(engine);
                if (TruckPaint.Broken)
                {
                    Spawned.Remove(engine);
                    return;
                }
                truck.Object = engine;
                if (!_measured) Measure(engine);
                truck.Vehicle = engine.GetComponent<PlayerVehicle>();
                if (truck.Vehicle) Loose(truck);
                Trucks.Add(truck);
                TruckPaint.Apply(engine);
                if (truck.Site != null)
                {
                    // Made out of sight: no puffs, no mops, nothing said, and its workers come from the sites.
                    GooSites.Came(truck);
                    return;
                }
                // Asked again here: it came some frames after its spot was chosen.
                GooSites.MayAppear(engine.transform.position);
                GooSites.NoteMade(truck.Plant ? "plant truck" : "town truck");
                Puff(truck);
                if (!truck.Plant)
                {
                    // Beside the tail, out of the lane and of the workers' way.
                    GooMops.LayAt(truck.Post + truck.Side * 2.6f - truck.Turn * Vector3.forward * 3f, -(truck.Turn * Vector3.forward),
                                  (int)TruckRules.TruckMops);
                    Tell(truck);
                }
                else Plugin.Write.LogInfo($"goo truck at the plant at {truck.Post}");
                // The town truck that comes to a player brings its crew: they are there when it is.
                GooCrew.Staff(truck, !truck.Plant);
            }
            catch (Exception e) { Break(e); }
        }

        // The game pins a vehicle with no player by it as it is, in the air too: not before it stands.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Loose(Made truck)
        {
            Wake(truck);
            truck.Born = Time.time;
            Plugin.Write.LogInfo($"goo truck at {truck.Post}: came, pinned {truck.Vehicle.IsLockedMovement()}, {Tilt(truck):F0} degrees");
        }

        // Awake and not the game's to pin, until it is parked.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Wake(Made truck)
        {
            var vehicle = truck.Vehicle;
            ObjectCatch.WakeUp(vehicle);
            if (!_park) _park = new GameObject("Disasters goo park handle");
            vehicle.AddNotAllowedOptimizationHandle(_park);
            vehicle.SetIsOptimized(false);
        }

        // The handle goes with the last engine that still needs it.
        private static void DropPark()
        {
            if (!_park) return;
            for (int i = 0; i < Trucks.Count; i++)
                if (Trucks[i].Object && !Trucks[i].Parked) return;
            Object.Destroy(_park);
            _park = null;
        }

        /// <summary>From an engine's middle to its end and to its side, from the first one's colliders.</summary>
        internal static float HalfLong = (float)TruckRules.TruckLong / 2f, HalfWide = (float)TruckRules.TruckWide / 2f;
        private static bool _measured;

        // Once: the corners of its solid colliders' own boxes, in its frame. Held near what an engine is known to be.
        private static void Measure(GameObject engine)
        {
            _measured = true;
            float along = 0f, across = 0f;
            var longest = "";
            foreach (var one in engine.GetComponentsInChildren<Collider>())
            {
                if (one.isTrigger) continue;
                Bounds box;
                var sized = one.GetComponent<BoxCollider>();
                var shaped = one.GetComponent<MeshCollider>();
                if (sized) box = new Bounds(sized.center, sized.size);
                else if (shaped && shaped.sharedMesh) box = shaped.sharedMesh.bounds;
                else continue;
                for (int i = 0; i < 8; i++)
                {
                    var corner = box.center + Vector3.Scale(box.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    var at = engine.transform.InverseTransformPoint(one.transform.TransformPoint(corner));
                    if (Mathf.Abs(at.z) > along)
                    {
                        along = Mathf.Abs(at.z);
                        longest = one.name;
                    }
                    across = Mathf.Max(across, Mathf.Abs(at.x));
                }
            }
            if (along > 0f) HalfLong = Mathf.Clamp(along, 3f, 5f);
            if (across > 0f) HalfWide = Mathf.Clamp(across, 1.1f, 2f);
            Plugin.Write.LogInfo($"goo truck: its colliders reach {along:F1} m along ({longest}) and {across:F1} m across; corners taken {HalfLong:F1} by {HalfWide:F1}");
        }

        internal static float Tilt(Made truck) => Vector3.Angle(truck.Object.transform.up, truck.Up);

        // Each new engine until it stands: upright and on its spot again out of sight if need be, then held there.
        private static void Settle()
        {
            float now = Time.time;
            if (now < _nextSettle) return;
            _nextSettle = now + 0.25f;
            for (int i = 0; i < Trucks.Count; i++)
            {
                var truck = Trucks[i];
                if (!truck.Object || !truck.Vehicle) continue;
                if (truck.Parked)
                {
                    Watch(truck);
                    continue;
                }
                // A player's is left as it is: never set back on its spot.
                if (truck.Theirs || Used(truck))
                {
                    Park(truck);
                    continue;
                }
                var body = truck.Object.GetComponent<Rigidbody>();
                bool still = !body || body.velocity.magnitude < 0.2f && body.angularVelocity.magnitude < 0.2f;
                if (!still) truck.StillSince = -1f;
                else if (truck.StillSince < 0f) truck.StillSince = now;
                var frame = truck.Object.transform;
                float tilt = Tilt(truck);
                bool off = OffSpot(truck);
                bool mayRight = (truck.Plant || truck.Site != null) && (tilt > TruckRules.Askew || off) && GooSites.Unseen(frame.position);
                int what = TruckRules.Parking(now - truck.Born, truck.StillSince < 0f ? 0 : now - truck.StillSince, Math.Max(tilt, off ? 90f : 0f),
                                              truck.Righted, mayRight);
                if (what == 1) PutBack(truck);
                // It may be taken away as it is parked.
                else if (what == 2 && !Park(truck)) i--;
            }
            // Also for one the game took.
            DropPark();
        }

        // Not on its spot: fallen off a deck, or pushed away.
        private static bool OffSpot(Made truck)
        {
            var at = truck.Object.transform.position;
            return Mathf.Abs(at.y - truck.Post.y) > 0.6f || Flat(at, truck.Post) > 2f;
        }

        /// <summary>Upright on its spot, to be watched until it stands. False: it has been too often.</summary>
        internal static bool PutBack(Made truck)
        {
            if (truck.Righted >= TruckRules.Rightings + 1) return false;
            Unpin(truck);
            truck.Righted++;
            var at = truck.Post + Vector3.up * 0.3f;
            var upright = Quaternion.FromToRotation(Vector3.up, truck.Up) * truck.Turn;
            var body = truck.Object.GetComponent<Rigidbody>();
            if (body)
            {
                body.velocity = body.angularVelocity = Vector3.zero;
                body.position = at;
                body.rotation = upright;
            }
            truck.Object.transform.SetPositionAndRotation(at, upright);
            truck.Born = Time.time - 1f;
            truck.StillSince = -1f;
            if (truck.Parked && truck.Vehicle)
            {
                truck.Parked = false;
                Wake(truck);
            }
            return true;
        }

        // A parked engine of ours: let go once it is somebody's, and said once if it leans all the same.
        private static void Watch(Made truck)
        {
            if (!truck.Plant && (truck.Site == null || truck.Site.Gone))
            {
                Unpin(truck);
                return;
            }
            if (truck.Pinned && Used(truck)) Unpin(truck);
            float tilt = Tilt(truck);
            if (tilt <= 8f || truck.SaidTilted || Used(truck)) return;
            truck.SaidTilted = true;
            var body = truck.Object.GetComponent<Rigidbody>();
            var at = truck.Object.transform.position;
            float worker = float.MaxValue, near = float.MaxValue;
            foreach (var w in GooCrew.Workers)
                if (w.Object) worker = Mathf.Min(worker, Vector3.Distance(w.Object.transform.position, at));
            foreach (var player in Net.LocalPlayers)
                if (player.Position.HasValue) near = Mathf.Min(near, Vector3.Distance(player.Position.Value, at));
            Plugin.Write.LogInfo($"goo truck at {truck.Post}: parked and now {tilt:F0} degrees: speed {(body ? body.velocity.magnitude : 0f):F1}, " +
                                 $"locked {truck.Vehicle.IsLockedMovement()}, pinned {truck.Pinned}, hose laid {(truck.Site != null && truck.Site.Laid)}, " +
                                 $"nearest worker {worker:F0} m, nearest player {near:F0} m");
        }

        private static void Pin(Made truck)
        {
            if (truck.Pinned || !truck.Plant && truck.Site == null || Used(truck)) return;
            var body = truck.Object.GetComponent<Rigidbody>();
            if (!body) return;
            truck.Free = body.constraints;
            body.constraints = RigidbodyConstraints.FreezeAll;
            truck.Pinned = true;
        }

        internal static void Unpin(Made truck)
        {
            if (!truck.Pinned) return;
            truck.Pinned = false;
            if (!truck.Object) return;
            var body = truck.Object.GetComponent<Rigidbody>();
            if (body) body.constraints = truck.Free;
        }

        /// <summary>Plant and site engines taken away because they would not stand, for the log.</summary>
        internal static int TakenAway { get; private set; }

        // False: it would not stand and nobody saw it go.
        private static bool Park(Made truck)
        {
            Unpark(truck);
            float tilt = Tilt(truck);
            bool off = OffSpot(truck);
            var at = truck.Object.transform.position;
            Plugin.Write.LogInfo($"goo truck at {truck.Post}: parked {tilt:F0} degrees, " +
                                 $"{at.y - truck.Post.y:F2} m over its spot, righted {truck.Righted}");
            bool ours = truck.Plant || truck.Site != null;
            if (ours && (tilt > TruckRules.Askew || off) && truck.Righted >= TruckRules.Rightings && !truck.Theirs && !Used(truck) && GooSites.MayVanish(at))
            {
                Plugin.Write.LogInfo($"goo truck at {truck.Post}: would not stand, taken away");
                TakenAway++;
                if (truck.Site != null) GooSites.WithoutEngine(truck.Site);
                Remove(truck, "it would not stand");
                return false;
            }
            if (tilt > 8f || off)
            {
                var body = truck.Object.GetComponent<Rigidbody>();
                var on = Physics.Raycast(at + Vector3.up, Vector3.down, out var hit, 4f, Disasters.Ground.Solid & ~(1 << truck.Object.layer),
                                         QueryTriggerInteraction.Ignore) ? hit.collider.name : "nothing";
                Plugin.Write.LogWarning($"goo truck at {truck.Post}: stays {tilt:F0} degrees askew, speed {(body ? body.velocity.magnitude : 0f):F1}, " +
                                        $"{Flat(at, truck.Post):F1} m from its spot, on {on}, hose laid {(truck.Site != null && truck.Site.Laid)}, " +
                                        $"locked {truck.Vehicle && truck.Vehicle.IsLockedMovement()}");
            }
            else Pin(truck);
            return true;
        }

        private static void Unpark(Made truck)
        {
            if (truck.Parked) return;
            truck.Parked = true;
            if (truck.Vehicle && _park) truck.Vehicle.RemoveNotAllowedOptimizationHandle(_park);
            DropPark();
        }

        // Where it is, said to the player it came for.
        private static void Tell(Made truck)
        {
            var player = Of(truck.For);
            var from = player?.Position;
            if (!from.HasValue)
            {
                Plugin.Write.LogInfo($"goo truck in town at {truck.Post} for player {truck.For}, who has no position now");
                return;
            }
            var to = truck.Post - from.Value;
            float metres = new Vector2(to.x, to.z).magnitude;
            double bearing = (Math.Atan2(to.x, to.z) * 180 / Math.PI + 360) % 360;
            GooEvent.Tell(player, GooTexts.TruckAt((int)Math.Round(metres / 5) * 5, TsunamiTexts.Side(bearing)));
            Headlines++;
            bool any = GooPool.GooNear(truck.Post, float.MaxValue, out var goo);
            Plugin.Write.LogInfo($"goo truck in town at {truck.Post} for player {truck.For}: {metres:F0} m from them at {from.Value}, " +
                                 $"in view {Spawned.Seen(truck.Object)}, nearest goo {(any ? $"{Vector3.Distance(goo, truck.Post):F0} m" : "none")}");
        }

        // No engine of today has it; one of a later game version must not unlock anything.
        private static void Unlocking(GameObject engine)
        {
            var all = engine.GetComponentsInChildren<Component>(true);
            for (int i = all.Length - 1; i >= 0; i--)
                if (all[i] && Candidates.TypeName(all[i]) == "UnlockWhenEnterActionEnterExitInteract") Object.DestroyImmediate(all[i]);
        }

        private static void Puff(Made truck)
        {
            if (GooView.CameraDistance(truck.Post) > 80f) return;
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                GooView.Few(truck.Post + truck.Turn * new Vector3(Mathf.Cos(a) * 2.2f, 1f, Mathf.Sin(a) * 4.5f));
            }
        }

        // ------------------------------------------------------------------ going

        /// <summary>Somebody sits in it or holds one of its hoses.</summary>
        internal static bool Used(Made truck)
        {
            try { return InUse(truck); }
            catch (Exception) { return true; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool InUse(Made truck)
        {
            if (!truck.Object) return false;
            if (truck.Vehicle && Candidates.Occupied(truck.Vehicle)) return true;
            foreach (var hose in truck.Object.GetComponentsInChildren<FireTruckHose>())
                if (hose.IsPlayersGrabbing()) return true;
            return false;
        }

        private static bool MayGo(Made truck, out bool used, out bool near, out bool seen)
        {
            var at = truck.Object.transform.position;
            near = false;
            foreach (var player in Net.LocalPlayers)
                near |= player.Position.HasValue && Vector3.Distance(player.Position.Value, at) <= 40f;
            used = Used(truck);
            seen = !GooSites.MayVanish(at);
            return CleanRules.MayRemove(used, near, seen) || !used && !Puddles.Ground(at);
        }

        // Four times a second: whose each engine is, and how long a player's has stood alone.
        private static void Claims()
        {
            float now = Time.time;
            if (now < _nextClaim) return;
            _nextClaim = now + 0.25f;
            for (int i = Count - 1; i >= 0; i--)
            {
                var truck = Trucks[i];
                if (Used(truck)) Claim(truck);
                else if (truck.Theirs)
                {
                    if (NearestPlayer(truck.Object.transform.position) <= TruckRules.TheirsFar) truck.AloneSince = -1f;
                    else if (truck.AloneSince < 0f) truck.AloneSince = now;
                }
            }
        }

        /// <summary>A player uses it: theirs from now on, and no site's any more.</summary>
        internal static void Claim(Made truck)
        {
            truck.UsedAt = Time.time;
            truck.AloneSince = -1f;
            if (truck.Theirs) return;
            truck.Theirs = true;
            truck.NoCrew = true;
            truck.For = CleanRules.NoPlayer;
            Unpin(truck);
            Plugin.Write.LogInfo($"goo engine made at {truck.Post}: a player uses it, theirs now");
            var site = truck.Site;
            if (site == null) return;
            if (site.Truck == truck) GooSites.Detach(site);
            truck.Site = null;
        }

        /// <summary>Water of a player's lands on the goo: the engine whose hose it is has been used, whatever its hose
        /// says of who holds it.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Sprayed(GameObject water)
        {
            var hose = water ? water.GetComponentInParent<FireTruckHose>() : null;
            if (!hose) return;
            for (int i = 0; i < Trucks.Count; i++)
                if (Trucks[i].Object && hose.transform.IsChildOf(Trucks[i].Object.transform))
                {
                    Claim(Trucks[i]);
                    return;
                }
        }

        /// <summary>"Stop all": nobody's any more, so they go as the others do.</summary>
        internal static void Release()
        {
            for (int i = 0; i < Trucks.Count; i++)
            {
                Trucks[i].Theirs = false;
                Trucks[i].AloneSince = -1f;
            }
        }

        private static float NearestPlayer(Vector3 at)
        {
            float near = float.MaxValue;
            var players = Net.LocalPlayers;
            for (int i = 0; i < players.Count; i++)
                if (players[i].Position.HasValue) near = Mathf.Min(near, Vector3.Distance(players[i].Position.Value, at));
            return near;
        }

        private static string Said(Made truck, float now)
        {
            string near = "?";
            if (truck.Object) near = NearestPlayer(truck.Object.transform.position).ToString("F0");
            return $"{(truck.Plant ? "a plant" : truck.FromSite ? "a site's" : "a town")} engine made at {truck.Post}" +
                   $"{(truck.Theirs ? ", a player's" : "")}, last used {(truck.UsedAt < 0f ? "never" : $"{now - truck.UsedAt:F0} s ago")}, nearest player {near} m";
        }

        /// <summary>Takes it away if <see cref="TruckRules.MayRemoveEngine"/> allows. False: it stays.</summary>
        internal static bool Remove(Made truck, string why)
        {
            int i = Trucks.IndexOf(truck);
            return i >= 0 && Remove(i, why);
        }

        private static bool Remove(int index, string why)
        {
            var truck = Trucks[index];
            float now = Time.time;
            bool used = Used(truck);
            if (used) Claim(truck);
            if (!TruckRules.MayRemoveEngine(used, truck.Theirs, truck.AloneSince < 0f ? 0f : now - truck.AloneSince)) return false;
            Plugin.Write.LogInfo($"goo engine removed: {why}; in use {used}; {Said(truck, now)}");
            GooCrew.Leave(truck);
            Unpin(truck);
            Unpark(truck);
            Spawned.Remove(truck.Object);
            Trucks.RemoveAt(index);
            DropPark();
            return true;
        }

        private static void Tidy()
        {
            if (Trucks.Count == 0 || Time.time < _nextTidy) return;
            _nextTidy = Time.time + 2f;
            for (int i = Count - 1; i >= 0; i--)
            {
                var truck = Trucks[i];
                if (MayGo(truck, out bool used, out bool near, out bool seen) && Remove(i, "tidied after the leak")) continue;
                if (Time.time >= truck.NextSaid)
                {
                    truck.NextSaid = Time.time + 10f;
                    Plugin.Write.LogInfo($"goo truck at {truck.Post} stays: used {used}, near {near}, seen {seen}");
                }
            }
        }

        /// <summary>The world is going: the trucks go with it.</summary>
        internal static void Forget()
        {
            _world++;
            Trucks.Clear();
            DropPark();
            TakenAway = 0;
            Coming.Clear();
            _search = null;
            _wantPlant = 0;
            _nextPlant = _nextTown = _nextTidy = _nextFollow = _nextNoPlace = _nextSettle = _nextClaim = 0f;
            _broken = _toldNoRoom = _toldFull = false;
            _for = null;
            TruckPaint.Forget();
            GooSites.Forget();
            GooCrew.Forget();
        }
    }
}
