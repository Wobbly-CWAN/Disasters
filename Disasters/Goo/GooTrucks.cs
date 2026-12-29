using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Goo
{
    /// <summary>The power plant's own green fire engines (plan-goo-trucks 3.6): two at the plant from the alarm on, two in
    /// town for the clean-up. The host's. Nothing here may end a leak.</summary>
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
            internal int Leak;
        }

        internal static readonly List<Made> Trucks = new List<Made>();
        /// <summary>The self-test's: no trucks or workers in the other goo parts.</summary>
        internal static bool Off;

        private static readonly Vector3 Forecourt = new Vector3(-736f, 70.7f, -152f);
        private static readonly List<Vector3> Coming = new List<Vector3>();
        private static int _wantPlant, _wantTown, _townPlaced, _tries, _leak, _world;
        private static float _nextPlant, _nextTown, _nextTidy;
        private static RoadSpot.Search _search;
        private static bool _searchPlant, _broken, _headline, _toldNoRoom;
        private static Vector3 _anchor, _firstAnchor;

        // For the self-test.
        internal static int Headlines { get; private set; }

        /// <summary>Trucks of ours that are still there.</summary>
        internal static int Count
        {
            get
            {
                for (int i = Trucks.Count - 1; i >= 0; i--)
                    if (!Trucks[i].Object) Trucks.RemoveAt(i);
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

        /// <summary>A leak begins: the plant gets its pair.</summary>
        internal static void Alarm()
        {
            if (!Net.IsAuthority) return;
            try
            {
                _leak++;
                GooCrew.Wake();
                _search = null;
                _wantTown = 0;
                _nextPlant = 0f;
                _headline = _toldNoRoom = false;
                int have = Coming.Count;
                for (int i = 0; i < Count; i++)
                    if (Trucks[i].Plant) have++;
                _wantPlant = Usable ? Math.Max(0, 2 - have) : 0;
            }
            catch (Exception e) { Break(e); }
        }

        /// <summary>The clean-up begins: two more in town.</summary>
        internal static void CleanUp()
        {
            if (!Net.IsAuthority || !Usable) return;
            try
            {
                for (int i = Count - 1; i >= 0; i--)
                    if (!Trucks[i].Plant && Trucks[i].Leak < _leak && MayGo(Trucks[i])) Remove(i);
                _wantTown = Math.Max(0, Math.Min(2, (int)TruckRules.TruckCap - Count - Coming.Count));
                _townPlaced = _tries = 0;
                _nextTown = 0f;
                _firstAnchor = default;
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
                    if (TruckPaint.Broken)
                    {
                        for (int i = Count - 1; i >= 0; i--) Remove(i);
                        _search = null;
                    }
                    Search();
                }
                catch (Exception e) { Break(e); }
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
            else if (search.Road) _search = Town(false);
            else
            {
                _nextTown = Time.time + 10f;
                if (++_tries >= (int)TruckRules.TruckTries) _wantTown = 0;
            }
        }

        private static void Begin()
        {
            float now = Time.time;
            if (_wantPlant > 0 && now >= _nextPlant)
            {
                _nextPlant = now + 2f;
                if (!Puddles.Ground(Forecourt)) return;
                _searchPlant = true;
                _search = Plant(3.6f);
            }
            else if (_wantTown > 0 && now >= _nextTown && GooEvent.Cleaning)
            {
                _nextTown = now + 2f;
                if (Engine.Vortexes.Count > 0 || Flood.FloodEvent.Live || Water.HighWater.On || !Anchor(out _anchor)) return;
                _searchPlant = false;
                _search = Town(true);
            }
        }

        private static RoadSpot.Search Plant(float crewRoom) => new RoadSpot.Search
        {
            Near = Forecourt, Least = 0f, Most = 50f, Road = false, Headings = new[] { 0f, 45f, 315f, 90f },
            Allowed = AtPlant, CrewRoom = crewRoom,
        };

        private static RoadSpot.Search Town(bool road) => new RoadSpot.Search
        {
            Near = _anchor, Least = (float)TruckRules.TruckLeast,
            Most = (float)(road ? TruckRules.TruckMost : TruckRules.TruckOpenMost), Road = road,
            Headings = new[] { 0f, 45f, 90f, 135f }, Allowed = InTown,
        };

        private static bool AtPlant(Vector3 ground) =>
            ground.y >= 70f && ground.y <= 71.5f && !(ground.x >= -773f && ground.x <= -713f && ground.z >= -284f && ground.z <= -166f)
            && Free(ground);

        private static bool InTown(Vector3 ground)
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
                if (Vector3.Distance(spot, ground) < TruckRules.TruckApart) return false;
            return true;
        }

        // The first truck's: the puddle nearest the first player. The second's: nearest the second player, or with one
        // player the one farthest from the first's within 120 m of them.
        private static bool Anchor(out Vector3 anchor)
        {
            anchor = default;
            var players = Net.LocalPlayers;
            if (players.Count == 0 || !players[0].Position.HasValue) return false;
            var first = players[0].Position.Value;
            bool second = _townPlaced > 0;
            Puddle best = null;
            if (!second) best = Puddles.Nearest(first, float.MaxValue);
            else if (players.Count > 1 && players[1].Position.HasValue) best = Puddles.Nearest(players[1].Position.Value, float.MaxValue);
            else
            {
                float farthest = -1f;
                foreach (var p in Puddles.List)
                {
                    if (!Puddles.Loaded(p) || Vector3.Distance(p.Place.Point, first) > 120f) continue;
                    float away = Vector3.Distance(p.Place.Point, _firstAnchor);
                    if (away > farthest) { farthest = away; best = p; }
                }
                if (best == null) best = Puddles.Nearest(first, float.MaxValue);
            }
            if (best == null) return false;
            anchor = best.Place.Point;
            if (!second) _firstAnchor = anchor;
            return true;
        }

        // ------------------------------------------------------------------ making

        private static void Spawn(Vector3 at, Quaternion turn, bool plant)
        {
            if (plant) _wantPlant--;
            else
            {
                _wantTown--;
                _townPlaced++;
            }
            var goo = plant ? new Vector3((float)GooPlan.PlantX, at.y, (float)GooPlan.PlantZ) : _anchor;
            var right = turn * Vector3.right;
            var side = Vector3.Dot(goo - at, right) >= 0f ? right : -right;
            var truck = new Made { Plant = plant, Post = at, Turn = turn, Side = side, Leak = _leak };
            int world = _world;
            Coming.Add(at);
            if (!Spawned.Make(FireEngine, at + Vector3.up * 0.6f, turn, engine =>
                {
                    if (world != _world) return;
                    Coming.Remove(at);
                    if (engine != null) Add(engine, truck);
                }))
            {
                Coming.Remove(at);
                _wantPlant = _wantTown = 0;
            }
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
                truck.Vehicle = engine.GetComponent<PlayerVehicle>();
                Trucks.Add(truck);
                TruckPaint.Apply(engine);
                Puff(truck);
                if (!truck.Plant)
                {
                    // Beside the tail, out of the lane and of the workers' way.
                    GooMops.LayAt(truck.Post + truck.Side * 2.6f - truck.Turn * Vector3.forward * 3f, -(truck.Turn * Vector3.forward),
                                  (int)TruckRules.TruckMops);
                    if (!_headline)
                    {
                        _headline = true;
                        Headlines++;
                        GooEvent.All(GooTexts.Trucks);
                    }
                }
                Plugin.Write.LogInfo($"goo truck {(truck.Plant ? "at the plant" : "in town")} at {truck.Post}");
                GooCrew.Staff(truck);
            }
            catch (Exception e) { Break(e); }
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
            if (truck.Vehicle && Candidates.Occupied(truck.Vehicle)) return true;
            foreach (var hose in truck.Object.GetComponentsInChildren<FireTruckHose>())
                if (hose.IsPlayersGrabbing()) return true;
            return false;
        }

        private static bool MayGo(Made truck)
        {
            var at = truck.Object.transform.position;
            bool near = false;
            foreach (var player in Net.LocalPlayers)
                near |= player.Position.HasValue && Vector3.Distance(player.Position.Value, at) <= 40f;
            bool used = Used(truck);
            return CleanRules.MayRemove(used, near, Spawned.Seen(truck.Object)) || !used && !Puddles.Ground(at);
        }

        private static void Remove(int index)
        {
            Spawned.Remove(Trucks[index].Object);
            Trucks.RemoveAt(index);
        }

        private static void Tidy()
        {
            if (Trucks.Count == 0 || Time.time < _nextTidy) return;
            _nextTidy = Time.time + 2f;
            for (int i = Count - 1; i >= 0; i--)
                if (MayGo(Trucks[i])) Remove(i);
        }

        /// <summary>The world is going: the trucks go with it.</summary>
        internal static void Forget()
        {
            _world++;
            Trucks.Clear();
            Coming.Clear();
            _search = null;
            _wantPlant = _wantTown = _townPlaced = _tries = 0;
            _nextPlant = _nextTown = _nextTidy = 0f;
            _broken = _headline = _toldNoRoom = false;
            TruckPaint.Forget();
            GooCrew.Forget();
        }
    }
}
