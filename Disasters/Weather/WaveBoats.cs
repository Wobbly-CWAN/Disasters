using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using NWH.DWP2.WaterData;
using NWH.DWP2.WaterObjects;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Weather
{
    internal enum BoatEvent { CrestPassed, Slam, WaterOnDeck, WhiteHit, Over, Righted }

    /// <summary>Wakes the boats near the players, puts our water under them and lets them go again.</summary>
    internal static class WaveBoats
    {
        private const float ScanEvery = 0.5f, Take = 120f, Keep = 450f, WakeEvery = 1f, TryAgain = 10f;
        // Over the cost limit, boats this far from every player feel only the longest waves.
        private const float Far = 60f;
        // Seconds upside down in a surge after which whoever is in it is thrown out.
        private const float ThrowAfter = 1.5f;
        private const double CostLimit = 1.0;
        private const int CostSteps = 60, LongWaves = 8;
        private const int Most = 12, HandAfter = 2;

        internal sealed class Boat
        {
            internal int Id, OwnerId;
            internal PlayerVehicle Vehicle;
            /// <summary>A boat's; null for a sea plane, which has <see cref="Plane"/> instead.</summary>
            internal PlayerBoatMovement Movement;
            internal PlayerSeaPlaneMovement Plane;
            /// <summary>A plane: whether it is on the water, and whether the game was told the wave instead of the flat sea.</summary>
            internal bool Afloat, Told;
            /// <summary>In the body's space: under this is between the floats or below the deck.</summary>
            internal double DeckLow;
            internal Rigidbody Body;
            internal int BodyId;
            internal WaterObject[] Floats;
            internal WaterObject Main;
            /// <summary>What answers this hull once it is handed over.</summary>
            internal WaterDataProvider Water;
            internal int Frame, Steps;
            internal bool Checked, Handed, Lifting;
            internal float NextWake;
            internal Righting Right;
            /// <summary>A surge's front has it: its spin, whether it was taken over from the body, and for how long it has been
            /// upside down with someone in it.</summary>
            internal V3 Spin;
            internal bool Faced;
            internal float OverFor;
            /// <summary>A bumper boat, on its pool's own water until the sea stands over that: the water's height.</summary>
            internal bool Pooled;
            internal double PoolWater;
            internal double Centre;
            /// <summary>How far over the water its centre floats, from the hull's shape and weight.</summary>
            internal double Ride;
            internal int PutBacks;
            // What the floats were asked before ours.
            internal bool[] Flows, Normals;
            // Our own lift: the coefficients to put back, and the four corners in metres from the body, unrotated.
            internal float[] Force, Torque;
            internal V3[] Corners;
            internal double Draft;
            // The hull in the body's space, measured at the handover. Length and Beam are 0 where there is none.
            internal V3[] Points;
            internal double Length, Beam, MidZ;
            /// <summary>The hull's box in the body's space: its lowest corner and the other.</summary>
            internal V3 Low, High;
            /// <summary>How heavy it feels, 0 to 1.</summary>
            internal double Heavy;
            /// <summary>Its factor for each wave's height, the same with only the long waves, and the one in use.</summary>
            internal double[] Less, Long, Feels;
            internal double Weight = -1;
            internal float Away;
            internal bool Moored;
            /// <summary>Whether it is at anchor, and where that lies.</summary>
            internal Mooring Mooring;
            internal V3 AnchorAt;
            // Someone is in it, or got out less than half a second ago.
            internal bool Manned, LeftTilted;
            internal float LeftAt = -1f;
            /// <summary>The water's mean speed at the hull's points in the last step, and what this step has added up.</summary>
            internal V3 Mean, Sum;
            internal int Summed, Wet;
            /// <summary>The most water over the hull's upper points.</summary>
            internal double Deck;
            /// <summary>In the body's space: the height of the upper points and the foremost point.</summary>
            internal double TopY;
            internal V3 Bow;
            /// <summary>How blunt the hull is from the bow round to the stern (<see cref="BoatRules.Blunt"/>), and its highest
            /// point in the body's space.</summary>
            internal double[] Blunt;
            internal double HullTop;
            /// <summary>What white water pushed it with in the last step, m/s².</summary>
            internal double Hit;
            internal V3 Surface;
            internal bool HasSurface, Rising, BowUnder, DeckWet, IsOver;
            // For the later sound and camera: degrees, m/s, a slope, shares.
            internal double Heel, Pitch, RisingSpeed, SlopeAhead, SpeedThroughWater, Under, White;
        }

        /// <summary>What happens to a held boat, for the later sound and camera: in the physics step, with a number (a crest's
        /// height, a slam's speed, the water's depth over the deck).</summary>
        internal static event Action<Boat, BoatEvent, float> Happened;

        private static readonly Dictionary<int, Boat> Held = new Dictionary<int, Boat>();
        // By the body's id, for the water's own question.
        private static readonly Dictionary<int, Boat> ByBody = new Dictionary<int, Boat>();
        private static readonly Dictionary<int, float> Refused = new Dictionary<int, float>();
        private static readonly List<Boat> Work = new List<Boat>();
        private static readonly List<(float Distance, PlayerVehicle Vehicle)> Found = new List<(float, PlayerVehicle)>();
        private static readonly HashSet<int> Chosen = new HashSet<int>();
        internal static readonly List<(ModPlayer Player, PlayerCharacter Character, PlayerController Controller, Vector3 At)> Players =
            new List<(ModPlayer, PlayerCharacter, PlayerController, Vector3)>();
        /// <summary>The players sitting in a held boat.</summary>
        internal static readonly HashSet<ModPlayer> Aboard = new HashSet<ModPlayer>();
        // The boat each player last sat in, until it is judged how they left it.
        private static readonly Dictionary<ModPlayer, int> Sat = new Dictionary<ModPlayer, int>();
        /// <summary>How much anchors hold, 0 to 1: a wave of the weather's own may tear boats along.</summary>
        internal static double AnchorHold = 1;
        private static readonly double[] Costs = new double[CostSteps];
        private static double _queryMs, _recent;
        private static GameObject _handle;
        private static float _nextScan;
        internal static IEnumerable<Boat> All => Held.Values;
        internal static int Count => Held.Count;

        internal static int AtAnchor
        {
            get
            {
                int count = 0;
                foreach (var boat in Held.Values)
                    if (boat.Mooring.State == Anchor.Down) count++;
                return count;
            }
        }

        /// <summary>The held and handed boat with this body, or null.</summary>
        internal static Boat Of(Rigidbody body) => body && ByBody.TryGetValue(body.GetInstanceID(), out var boat) ? boat : null;
        internal static int PutBack { get; private set; }
        internal static int MainOff { get; private set; }
        /// <summary>All steps' time together, with the water's questions.</summary>
        internal static double StepMs { get; private set; }
        /// <summary>A step on average over the last 60.</summary>
        internal static double RecentMs => _recent / CostSteps;

        /// <summary>The water's question takes part of the boats' time.</summary>
        internal static void Spent(long ticks) => _queryMs += ticks * 1000.0 / Stopwatch.Frequency;
        internal static int Steps { get; private set; }

        internal static bool Righting
        {
            get
            {
                foreach (var boat in Held.Values)
                    if (boat.Right.Turning) return true;
                return false;
            }
        }

        internal static int NotOurs()
        {
            int count = 0;
            foreach (var boat in Held.Values)
            {
                if (!boat.Handed) continue;
                foreach (var part in boat.Floats)
                    if (part && part.enabled && part.CurrentWaterDataProvider != boat.Water) count++;
            }
            return count;
        }

        /// <summary>In the physics step.</summary>
        /// <param name="take">Off: only what is held is looked after.</param>
        internal static void Step(bool take)
        {
            long started = Stopwatch.GetTimestamp();
            float now = Time.fixedTime;
            ReadPlayers();
            // Game Pass moves each boat's own every step.
            SeaWater.Follow();
            bool gone = false;
            foreach (var boat in Held.Values) gone |= !boat.Vehicle || !boat.Vehicle.gameObject.activeInHierarchy;
            if (gone || take && now >= _nextScan) Scan(now, take);
            Work.Clear();
            Work.AddRange(Held.Values);
            foreach (var boat in Work)
            {
                if (!boat.Vehicle || !boat.Body) continue;
                if (!boat.Checked)
                {
                    if (Time.frameCount <= boat.Frame) continue;
                    // A mission or a shop has it.
                    if (VehicleWake.Locked(boat.Vehicle))
                    {
                        Refused[boat.Id] = now + TryAgain;
                        Release(boat);
                        continue;
                    }
                    boat.Checked = true;
                }
                if (!boat.Handed)
                {
                    if (++boat.Steps > HandAfter) Hand(boat);
                    continue;
                }
                Move(boat, now, Time.fixedDeltaTime);
            }
            Aboard.Clear();
            foreach (var (player, character, controller, _) in Players) Seated(player, character, controller);
            double ms = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency + _queryMs;
            _queryMs = 0;
            StepMs += ms;
            _recent += ms - Costs[Steps % CostSteps];
            Costs[Steps % CostSteps] = ms;
            Steps++;
        }

        internal static void ReadPlayers()
        {
            Players.Clear();
            foreach (var player in Net.LocalPlayers)
            {
                var controller = ModInterop.As<PlayerController>(player.GameController);
                var character = controller != null ? controller.GetPlayerCharacter() : null;
                // A dead one too: for those seconds the boats are still looked at from where they fell.
                if (character) Players.Add((player, character, controller, character.GetPlayerPosition()));
            }
        }

        private static float Distance(Vector3 at)
        {
            float nearest = float.MaxValue;
            foreach (var (_, _, _, player) in Players)
                nearest = Mathf.Min(nearest, new Vector2(at.x - player.x, at.z - player.z).magnitude);
            return nearest;
        }

        private static void Scan(float now, bool take)
        {
            _nextScan = now + ScanEvery;
            Found.Clear();
            var manager = UnitySingleton<VehicleManager>.GetRawInstance();
            if (manager)
                foreach (var vehicle in ModInterop.Items<PlayerVehicle>(manager.GetVehicles()))
                {
                    if (!vehicle || !vehicle.gameObject.activeInHierarchy) continue;
                    bool plane = !vehicle.GetComponent<PlayerBoatMovement>(), pooled = false;
                    if (plane && !vehicle.GetComponent<PlayerSeaPlaneMovement>())
                    {
                        if (!vehicle.GetComponent<PlayerBumperBoat>()) continue;
                        plane = false;
                        pooled = true;
                    }
                    var body = vehicle.GetComponent<Rigidbody>();
                    if (!body || body.isKinematic) continue;
                    int id = vehicle.GetInstanceID();
                    bool held = Held.ContainsKey(id);
                    if (!held && (!take || Refused.TryGetValue(id, out float until) && now < until)) continue;
                    // One flown far up, or parked on land, is left alone.
                    var place = body.position;
                    if (plane && !PlaneRules.Near(held, place.y - Sea.LevelAt(place.x, place.z, Sea.StepTime), Sea.Depth(place.x, place.z))) continue;
                    // A bumper boat is the pool's until the sea covers that, and again once it no longer does.
                    if (pooled && (held ? Drained(Held[id], place) : !Covered(PoolOf(vehicle, place), place))) continue;
                    // With nobody to measure from, what is held stays held; the world's end lets it go.
                    float distance = held && Players.Count == 0 ? 0f : Distance(body.position);
                    if (distance <= (held ? Keep : Take)) Found.Add((distance, vehicle));
                }
            Found.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            foreach (var (distance, vehicle) in Found)
                if (Held.TryGetValue(vehicle.GetInstanceID(), out var held))
                {
                    held.Away = distance;
                    held.Moored = BoatRules.Moored(held.Moored, distance, VehicleWake.Occupied(vehicle));
                }
            if (Found.Count > Most) Found.RemoveRange(Most, Found.Count - Most);
            Chosen.Clear();
            foreach (var (_, vehicle) in Found) Chosen.Add(vehicle.GetInstanceID());
            Work.Clear();
            Work.AddRange(Held.Values);
            foreach (var boat in Work)
                if (!Chosen.Contains(boat.Id)) Release(boat);
            foreach (var (_, vehicle) in Found)
                if (!Held.ContainsKey(vehicle.GetInstanceID())) Wake(vehicle);
        }

        // The height of the water a bumper boat floats on. Parked, its floats are off and know of none: then by where it lies.
        private static double PoolOf(PlayerVehicle vehicle, Vector3 at)
        {
            foreach (var part in vehicle.GetComponentsInChildren<WaterObject>())
            {
                var water = part ? part.CurrentWaterDataProvider : null;
                // The sea's own, at its level, is no pool.
                if (water && Math.Abs(water.transform.position.y - Sea.Level) > 0.5) return water.transform.position.y;
            }
            return at.y - 0.3;
        }

        private static bool Covered(double pool, Vector3 at) => Sea.LevelAt(at.x, at.z, Sea.StepTime) > pool + Sea.Covers;

        // The sea is under its pool's water again, or it drifted off and lies where no water is.
        private static bool Drained(Boat boat, Vector3 at) => !Covered(boat.PoolWater, at) || Sea.Depth(at.x, at.z) <= 0;

        // Our own handle: the rest of the mod keeps one book per vehicle, and would give ours back.
        private static void Wake(PlayerVehicle vehicle)
        {
            if (!_handle)
            {
                _handle = new GameObject("Disasters waves handle");
                Object.DontDestroyOnLoad(_handle);
            }
            var owner = vehicle.GetWorldDynamicObject();
            var boat = new Boat
            {
                Id = vehicle.GetInstanceID(), OwnerId = owner ? owner.GetInstanceID() : 0, Vehicle = vehicle,
                Movement = vehicle.GetComponent<PlayerBoatMovement>(), Plane = vehicle.GetComponent<PlayerSeaPlaneMovement>(), Body = vehicle.GetComponent<Rigidbody>(), Frame = Time.frameCount,
            };
            boat.BodyId = boat.Body.GetInstanceID();
            boat.Pooled = vehicle.GetComponent<PlayerBumperBoat>();
            if (boat.Pooled) boat.PoolWater = PoolOf(vehicle, boat.Body.position);
            Held[boat.Id] = boat;
            VehicleWake.WakeNear(vehicle);
            vehicle.AddNotAllowedOptimizationHandle(_handle);
            vehicle.SetIsOptimized(false);
            if (owner) Water.Hanging.Watch(owner, vehicle, boat.Body);
        }

        private static void Hand(Boat boat)
        {
            boat.Floats = boat.Vehicle.GetComponentsInChildren<WaterObject>();
            boat.Main = boat.Movement ? boat.Movement.mainWaterObject : boat.Floats.Length > 0 ? boat.Floats[0] : null;
            var pool = boat.Pooled && boat.Main ? boat.Main.CurrentWaterDataProvider : null;
            if (pool && Math.Abs(pool.transform.position.y - Sea.Level) > 0.5) boat.PoolWater = pool.transform.position.y;
            if (boat.Main && SeaWater.Elsewhere(boat.Main.CurrentWaterDataProvider, boat.Body.position))
            {
                Refuse(boat, Time.fixedTime);
                return;
            }
            Measure(boat);
            // Reckoned, not watched: a boat lying on the bared bed would look as if it floated that high.
            boat.Ride = Waterline(boat, out double line) ? boat.Body.centerOfMass.y - line : 0.2;
            boat.Water = SeaWater.Make();
            SeaWater.Enter(boat.Floats, boat.Water);
#if !NET6_0_OR_GREATER
            Switch(boat);
#endif
            var com = boat.Body.worldCenterOfMass;
            boat.Centre = WaveField.Height(com.x, com.z, Sea.StepTime);
            boat.Handed = true;
            ByBody[boat.BodyId] = boat;
        }

        private static void Refuse(Boat boat, float now)
        {
            Refused[boat.Id] = now + TryAgain;
            Release(boat);
        }

#if !NET6_0_OR_GREATER
        // The floats also ask for the water's speed and the surface's direction.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Switch(Boat boat)
        {
            boat.Flows = new bool[boat.Floats.Length];
            boat.Normals = new bool[boat.Floats.Length];
            for (int i = 0; i < boat.Floats.Length; i++)
            {
                var part = boat.Floats[i];
                if (!part) continue;
                boat.Flows[i] = part.calculateWaterFlows;
                boat.Normals[i] = part.calculateWaterNormals;
                part.calculateWaterFlows = part.calculateWaterNormals = true;
            }
        }

        // As they were. The last slope would stay in the float, so it is made level.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SwitchBack(Boat boat)
        {
            for (int i = 0; i < boat.Flows.Length; i++)
            {
                var part = boat.Floats[i];
                if (!part) continue;
                if (!_noWait)
                    try { Wait(part); }
                    catch (MissingMethodException) { _noWait = true; }
                part.calculateWaterFlows = boat.Flows[i];
                part.calculateWaterNormals = boat.Normals[i];
                var normals = part.waterObjectJob.WaterNormals;
                if (!normals.IsCreated) continue;
                for (int j = 0; j < normals.Length; j++) normals[j] = Vector3.up;
            }
        }

        // 0.9.6.5 has nothing to wait for by this name.
        private static bool _noWait;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Wait(WaterObject part) => part.ForceJobComplete();
#endif

        private static void Move(Boat boat, float now, float step)
        {
            var body = boat.Body;
            var com = body.worldCenterOfMass;
            Weigh(boat);
            double hit = boat.Hit;
            boat.Hit = 0;
            var sea = WaveField.Shape;
            double t = Sea.StepTime, depth = SeaDepth.At(com.x, com.z);
            Sea.At(com.x, com.z, t, boat.Feels, out var water);
            double centre = water.Y, was = boat.Centre;
            boat.Centre = centre;
#if NET6_0_OR_GREATER
            boat.Water.transform.position = new Vector3(com.x, (float)(Sea.Level + centre), com.z);
#endif
            if (boat.Main && !boat.Main.enabled && now >= boat.NextWake)
            {
                boat.NextWake = now + WakeEvery;
                boat.Vehicle.SetIsOptimized(false);
                MainOff++;
            }
            if (!SeaWater.Keep(boat.Floats, boat.Water, com, out int back))
            {
                Refuse(boat, now);
                return;
            }
            PutBack += back;
            boat.PutBacks += back;
#if NET6_0_OR_GREATER
            const bool lift = true;
#else
            bool lift = Tuning.WaveLift > 0.5;
#endif
            if (lift != boat.Lifting) Lifting(boat, lift);
            if (boat.Lifting) Lift(boat, sea, t);
            // What the floats and the corners met since the last step.
            if (boat.Summed > 0)
            {
                boat.Mean = boat.Sum * (1.0 / boat.Summed);
                boat.Under = (double)boat.Wet / boat.Summed;
            }
            var mean = boat.Mean;
            double deck = boat.Deck;
            boat.Sum = default;
            boat.Summed = boat.Wet = 0;
            boat.Deck = 0;

            var up = body.transform.up;
            var forward = body.transform.forward;
            bool aboard = VehicleWake.Occupied(boat.Vehicle);
            double tilt = Math.Acos(Math.Max(-1.0, Math.Min(1.0, up.y))) * Mathf.Rad2Deg;
            bool wet = boat.Plane ? WavePlanes.Update(boat, water) : com.y - (Sea.Level + centre) <= 0.5 * boat.Beam + 1;
            bool claimed = ModPhysics.IsClaimed(boat.Body);
            bool flown = boat.Plane && !claimed && WavePlanes.Flown(boat);
            // Before the claim's return: a claimed plane gets the game's own water back.
            if (flown) WavePlanes.Say(boat, water);
            else if (boat.Plane) WavePlanes.GiveBack(boat);
            Moor(boat, aboard, tilt, now, step, claimed, wet && Sea.Depth(com.x, com.z) > 0);
            // Someone has claimed it (another mod, or this one outside the weather): that pull is far stronger.
            if (claimed)
            {
                boat.Faced = false;
                boat.Right.Stop();
                boat.HasSurface = false;
                return;
            }
            var velocity = body.velocity;
            if (boat.Moored)
            {
                velocity.x = velocity.z = 0f;
                body.velocity = velocity;
            }
            var flow = BoatRules.Flow(water, Sea.Level + centre - com.y, sea.Height, sea.CrestSpeed, velocity.z);
            Tell(boat, sea, water, flow, t, depth, was, deck);
            bool front = InFront(com, t, out double dx, out double dz, out double pace, out double q, out double near);
            var normal = BoatRules.Normal(water.Gx, water.Gz);
            var surface = boat.HasSurface ? BoatRules.SurfaceTurn(boat.Surface, normal, step) : default;
            bool turned = boat.HasSurface;
            boat.Surface = normal;
            boat.HasSurface = true;

            var surging = Sea.Surging;
            boat.OverFor = aboard && up.y < 0 && surging != null && surging.Left > 0 ? boat.OverFor + step : 0f;
            if (boat.OverFor >= ThrowAfter) ThrowOut(boat, com, t, surging.Surge);
            bool carried = front && !flown && Carry(boat, com, t, dx, dz, pace, q, near);
            if (!carried) boat.Faced = false;
            if (carried)
            {
                boat.Right.Stop();
                return;
            }
            // One that slips the carry is never thrown up by it, in the air either.
            if (front && !flown) HoldDown(boat, water, flow);

            if (boat.Right.Step(step, tilt, aboard, sea.Height, Tuning.WaveRight, boat.Heavy))
            {
                var spin = BoatRules.RightingSpin(new V3(up.x, up.y, up.z), new V3(forward.x, forward.y, forward.z), boat.Heavy);
                body.angularVelocity = new Vector3((float)spin.X, (float)spin.Y, (float)spin.Z);
                if (wet) HoldDown(boat, water, flow);
                return;
            }
            // In high waves the weight sits higher. Not on the jet ski, which balances itself, or without a hull.
            SeaDepth.Shore(com.x, com.z, Sea.LevelAt(com.x, com.z, Sea.StepTime), out var place);
            // Over the sea itself the boat's depth, as it was; in the streets the place's own.
            double rough = place.Open < 1 && place.Ways ? sea.Rough(place) : BoatRules.Rough(sea.Height, depth, place.Open);
            // A plane is top-heavy as it is.
            if (rough > 0 && boat.Beam >= 2.5 && !boat.Plane)
            {
                var weight = BoatRules.WeightTurn(new V3(up.x, up.y, up.z), body.mass, Physics.gravity.magnitude, Tuning.WaveHighWeight * rough);
                body.AddTorque(new Vector3((float)weight.X, (float)weight.Y, (float)weight.Z), ForceMode.Force);
            }
            if (!wet) return;
            // The game brakes a boat against standing water; this water moves.
            var drag = new Vector3((float)mean.X, (float)mean.Y, (float)Math.Min(mean.Z, sea.CrestSpeed))
                       // A bumper boat has no drag of its own.
                       * (boat.Pooled ? Mathf.Max(body.drag, 0.8f) : body.drag);
            if (!boat.Moored)
            {
                body.AddForce(drag, ForceMode.Acceleration);
                if (aboard && up.y >= 0.5f && boat.Movement && boat.Movement.IsEngineInWater()) body.AddForce(drag, ForceMode.Acceleration);
            }
            if (boat.Mooring.State == Anchor.Down && !boat.Moored) Pull(boat);
            // A heavy boat's own slowness. Never yaw: steering needs it.
            if (boat.Heavy > 0 && turned)
            {
                body.AddForce(Vector3.up * (float)(-BoatRules.HeaveDamp * boat.Heavy * (body.velocity.y - flow.Y)), ForceMode.Acceleration);
                var spin = body.angularVelocity;
                body.AddTorque(new Vector3((float)(spin.x - surface.X), 0f, (float)(spin.z - surface.Z)) * (float)(-BoatRules.TurnDamp * boat.Heavy),
                               ForceMode.Acceleration);
            }
            // A hull that nods pushes much water, more than the floats give.
            if (rough > 0 && turned)
            {
                var side = body.transform.right;
                var turning = body.angularVelocity - new Vector3((float)surface.X, (float)surface.Y, (float)surface.Z);
                var damp = BoatRules.PitchTurn(new V3(side.x, side.y, side.z), new V3(turning.x, turning.y, turning.z), rough);
                body.AddTorque(new Vector3((float)damp.X, (float)damp.Y, (float)damp.Z), ForceMode.Acceleration);
            }
            if (flown) WavePlanes.Fly(boat, water, flow, new V3(mean.X, mean.Y, Math.Min(mean.Z, sea.CrestSpeed)), step);
            // A drifting hull turns its side to the water's flow. Not under throttle: that would fight the rudder.
            if (rough > 0 && boat.Beam >= 2.5 && !boat.Moored && Tuning.WaveAcross > 0 && Idle(boat))
            {
                var past = new Vector3((float)mean.X, (float)mean.Y, (float)Math.Min(mean.Z, sea.CrestSpeed)) - body.velocity;
                double turn = BoatRules.AcrossTurn(Vector3.Dot(past, body.transform.right), Vector3.Dot(past, forward), body.mass);
                body.AddTorque(up * (float)(turn * rough * Tuning.WaveAcross), ForceMode.Force);
            }
            if (Tuning.WaveFlip > 0 && boat.Blunt != null && !boat.Moored)
            {
                Struck(boat, sea, t);
                if (hit <= 0 && boat.Hit > 0) Happened?.Invoke(boat, BoatEvent.WhiteHit, (float)boat.Hit);
            }
            // The climb limit would hold down a take-off.
            if (!flown || !WavePlanes.Lifting(boat)) HoldDown(boat, water, flow);
        }

        // Whether a surge's front is passing here, and the way it runs.
        private static bool InFront(Vector3 at, double t, out double dx, out double dz, out double pace, out double q, out double near)
        {
            dx = dz = pace = q = near = 0;
            var now = Sea.Surging;
            return now != null && now.Left > 0 && now.Surge.Front(at.x, at.z, now.At(t), out dx, out dz, out pace, out q, out near);
        }

        // Nobody sits on in a boat that turned over in a surge: they are thrown out as ragdolls, and swim.
        private static void ThrowOut(Boat boat, Vector3 com, double t, Surge surge)
        {
            boat.OverFor = 0f;
            var inside = new List<PlayerCharacter>();
            foreach (var (player, character, _, _) in Players)
                if (Aboard.Contains(player) && Sat.TryGetValue(player, out int id) && id == boat.Id) inside.Add(character);
            // The game's own: it sets them down at the seat's way out, which is now under the hull.
            boat.Vehicle.EvacuateAll();
            // Against the front's way, so that the hull isn't pushed onto them.
            surge.Way(com.x, com.z, out double dx, out double dz);
            var away = new Vector3((float)-dx, 0f, (float)-dz);
            var along = boat.Body.transform.forward;
            along.y = 0f;
            along.Normalize();
            for (int i = 0; i < inside.Count; i++)
            {
                var at = com + away * (float)(0.5 * boat.Beam + 1.5) + along * (1.5f * (i - 0.5f * (inside.Count - 1)));
                Sea.At(at.x, at.z, t, null, out var water);
                double surface = Sea.Level + water.Y;
                // No water there, or a wall between: they stay at the game's own way out.
                if (surface - Sea.Ground(at.x, at.z) < 1 || Physics.Linecast(com, new Vector3(at.x, (float)surface + 0.3f, at.z), LayerMask.GetMask("Building", "World", "WorldLarge", "Road", "Terrain"), QueryTriggerInteraction.Ignore)) continue;
                at.y = (float)(surface + 0.3);
                inside[i].SetPlayerPositionAndRotation(at, inside[i].GetPlayerRotation(), true);
            }
        }

        // In a surge's front a boat is carried: its floats can't follow water that rises this fast. A beached one waits for the
        // water.
        private static bool Carry(Boat boat, Vector3 com, double t, double dx, double dz, double pace, double q, double near)
        {
            if (Sea.IsDry(com)) return false;
            Sea.At(com.x, com.z, t, null, out var whole);
            double surface = Sea.Level + whole.Y;
            var body = boat.Body;
            var up = body.transform.up;
            if (!(surface + boat.Ride >= com.y - BoatRules.CarryReach(boat.Beam, up.y))) return false;
            var was = body.velocity;
            var velocity = BoatRules.Carry(new V3(was.x, was.y, was.z), com.y, surface, boat.Ride, whole, dx, dz, pace);
            body.velocity = new Vector3((float)velocity.X, (float)velocity.Y, (float)velocity.Z);
            V3 spin;
            if (Tuning.SurgeRoll > 0)
            {
                if (!boat.Faced)
                {
                    var now = body.angularVelocity;
                    boat.Spin = new V3(now.x, now.y, now.z).Clamped(2);
                    boat.Faced = true;
                }
                var forward = body.transform.forward;
                double past = Math.Max(0, pace - (velocity.X * dx + velocity.Z * dz));
                var turn = BoatRules.FaceTurn(new V3(up.x, up.y, up.z), new V3(forward.x, forward.y, forward.z), boat.Spin, whole.Gx,
                                              whole.Gz, dx, dz, q, near, past, boat.Heavy, boat.Length, boat.Beam, Tuning.SurgeRoll);
                spin = boat.Spin = BoatRules.FaceSpin(boat.Spin, turn, Time.fixedDeltaTime);
            }
            else spin = BoatRules.CarrySpin(new V3(up.x, up.y, up.z), whole.Gx, whole.Gz);
            body.angularVelocity = new Vector3((float)spin.X, body.angularVelocity.y, (float)spin.Z);
            return true;
        }

        private static Vector3 BowOf(Boat boat) => boat.Points == null ? boat.Body.worldCenterOfMass
            : boat.Body.position + boat.Body.rotation * new Vector3((float)boat.Bow.X, (float)boat.Bow.Y, (float)boat.Bow.Z);

        private static void Moor(Boat boat, bool aboard, double tilt, float now, float step, bool claimed, bool floating)
        {
            // A bumper boat has no anchor.
            if (boat.Pooled) return;
            bool fell = false;
            if (aboard)
            {
                boat.Manned = true;
                boat.LeftAt = -1f;
            }
            else if (boat.Manned)
            {
                if (boat.LeftAt < 0f)
                {
                    boat.LeftAt = now;
                    boat.LeftTilted = tilt > 60;
                }
                // Half a second on, whoever was thrown out is lying.
                if (now - boat.LeftAt >= 0.5f)
                {
                    boat.Manned = false;
                    fell = Fell(boat.Id) || boat.LeftTilted;
                }
            }
            if (!boat.Mooring.Step(step, boat.Manned, fell, boat.Away, claimed, floating)) return;
            var bow = BowOf(boat);
            boat.AnchorAt = new V3(bow.x, bow.y, bow.z);
        }

        private static bool Fell(int boat)
        {
            bool fell = false;
            foreach (var (player, character, _, _) in Players)
            {
                if (!Sat.TryGetValue(player, out int id) || id != boat) continue;
                Sat.Remove(player);
                var ragdoll = character.GetRagdollController();
                fell |= character.IsDead() || ragdoll && (!ragdoll.IsActiveRagdoll() || ragdoll.IsKnockedout());
            }
            return fell;
        }

        // The line from the seabed to the bow: it turns the boat, and pulls at the weight's height so that it never heels it.
        private static void Pull(Boat boat)
        {
            var body = boat.Body;
            var bow = BowOf(boat);
            // A surge's water tears it loose: it anchors again where it ends up.
            if (Sea.Surging != null && Sea.Surging.Left > 0 || Sea.Sweeps)
            {
                boat.AnchorAt = new V3(bow.x, bow.y, bow.z);
                return;
            }
            boat.AnchorAt = BoatRules.Dragged(boat.AnchorAt, new V3(bow.x, bow.y, bow.z));
            double x = boat.AnchorAt.X - bow.x, z = boat.AnchorAt.Z - bow.z, far = Math.Sqrt(x * x + z * z);
            if (far < 1e-3) return;
            var speed = body.GetPointVelocity(bow);
            double pull = BoatRules.AnchorPull(far - BoatRules.Slack(boat.Length), -(speed.x * x + speed.z * z) / far)
                          * Tuning.WaveAnchor * AnchorHold;
            if (!(pull > 0)) return;
            double each = pull * body.mass / far;
            body.AddForceAtPosition(new Vector3((float)(x * each), 0f, (float)(z * each)), new Vector3(bow.x, body.worldCenterOfMass.y, bow.z),
                                    ForceMode.Force);
        }

        // The game's rudder is dead without throttle; what was last pressed stays there after the driver leaves.
        private static bool Idle(Boat boat) =>
            !boat.Vehicle.GetDriverPlayerController() || boat.Movement && Math.Abs(boat.Movement.previousInput.acceleration) < 0.05f;

        // White water against the hull, at three places along the side it comes from: a push the way the crest runs.
        private static void Struck(Boat boat, SeaShape sea, double t)
        {
            var body = boat.Body;
            var transform = body.transform;
            Vector3 right = transform.right, forward = transform.forward, up = transform.up, com = body.worldCenterOfMass;
            double along = body.velocity.z;
            double top = com.y + (boat.HullTop - body.centerOfMass.y) * Math.Max(0, up.y);
            for (int j = -1; j <= 1; j++)
            {
                var p = com + forward * (float)(0.35 * j * boat.Length) - right * (float)(right.z * boat.Beam / 2);
                // The white is the drawn sea's, whatever the boat feels of it.
                Sea.At(p.x, p.z, t, null, out var water);
                double y = Sea.Level + water.Y;
                double deep = Math.Min(0.15 * sea.Height, Math.Max(0, y - p.y + 0.25 * boat.Beam));
                double a = BoatRules.Hit(water.White, deep, sea.CrestSpeed, along, boat.Blunt, boat.Length, boat.Beam, right.z, forward.z)
                           * Tuning.WaveFlip;
                if (!(a > 0)) continue;
                body.AddForceAtPosition(new Vector3(0f, 0f, (float)(a * body.mass)), new Vector3(p.x, (float)(Math.Min(y, top) - deep / 2), p.z),
                                        ForceMode.Force);
                boat.Hit += a;
            }
        }

        // The climb limit: the water never throws a boat up. Falling is free.
        private static void HoldDown(Boat boat, in WavePoint water, V3 flow)
        {
            var velocity = boat.Body.velocity;
            float most = (float)BoatRules.MostRise(flow.Y, velocity.x, velocity.z, flow.X, flow.Z, water.Gx, water.Gz);
            if (velocity.y > most) boat.Body.velocity = new Vector3(velocity.x, most, velocity.z);
        }

        // The numbers and the events for whoever listens.
        private static void Tell(Boat boat, SeaShape sea, in WavePoint water, V3 flow, double t, double depth, double was, double deck)
        {
            var body = boat.Body;
            var transform = body.transform;
            Vector3 up = transform.up, right = transform.right, forward = transform.forward, velocity = body.velocity;
            double flat = Math.Sqrt(forward.x * forward.x + forward.z * forward.z);
            boat.Heel = Math.Asin(Math.Max(-1.0, Math.Min(1.0, right.y))) * Mathf.Rad2Deg;
            boat.Pitch = Math.Asin(Math.Max(-1.0, Math.Min(1.0, forward.y))) * Mathf.Rad2Deg;
            boat.RisingSpeed = velocity.y - flow.Y;
            boat.SlopeAhead = flat > 0.01 ? (water.Gx * forward.x + water.Gz * forward.z) / flat : 0;
            boat.SpeedThroughWater = flat > 0.01 ? ((velocity.x - flow.X) * forward.x + (velocity.z - flow.Z) * forward.z) / flat : 0;
            boat.White = water.White;

            bool rising = water.Y > was;
            if (boat.Rising && !rising && water.Y > 0) Happened?.Invoke(boat, BoatEvent.CrestPassed, (float)water.Y);
            boat.Rising = rising;
            if (boat.Points != null)
            {
                var bow = body.position + body.rotation * new Vector3((float)boat.Bow.X, (float)boat.Bow.Y, (float)boat.Bow.Z);
                Sea.At(bow.x, bow.z, t, boat.Feels, out var there);
                bool under = Sea.Level + there.Y > bow.y;
                var bowSpeed = body.GetPointVelocity(bow);
                // How fast the bow and the surface close: the surface rises, and the bow moves along its slope.
                double speed = there.Uy + bowSpeed.x * there.Gx + bowSpeed.z * there.Gz - bowSpeed.y;
                if (under && !boat.BowUnder && speed > 3) Happened?.Invoke(boat, BoatEvent.Slam, (float)speed);
                boat.BowUnder = under;
            }
            if (deck > 0 && !boat.DeckWet) Happened?.Invoke(boat, BoatEvent.WaterOnDeck, (float)deck);
            boat.DeckWet = deck > 0;
            if (!boat.IsOver && up.y < 0)
            {
                boat.IsOver = true;
                Happened?.Invoke(boat, BoatEvent.Over, 0f);
            }
            else if (boat.IsOver && up.y > Math.Cos(global::Disasters.Weather.Righting.Done * Math.PI / 180))
            {
                boat.IsOver = false;
                Happened?.Invoke(boat, BoatEvent.Righted, 0f);
            }
        }

        // How heavy it is now, and how much of each wave it feels.
        private static void Weigh(Boat boat)
        {
            boat.Heavy = BoatRules.Heavy(boat.Length, boat.Beam, Tuning.WaveWeight);
            if (boat.Weight != Tuning.WaveWeight)
            {
                boat.Weight = Tuning.WaveWeight;
                boat.Less = new double[SeaShape.Count];
                boat.Long = new double[SeaShape.Count];
                for (int i = 0; i < SeaShape.Count; i++)
                {
                    boat.Less[i] = BoatRules.Less(SeaShape.K[i], boat.Beam, Tuning.WaveWeight);
                    if (i < LongWaves) boat.Long[i] = boat.Less[i];
                }
            }
            boat.Feels = RecentMs > CostLimit && boat.Away > Far ? boat.Long : boat.Less;
        }

        // On: the floats keep our water, without which the engine won't drive, but push nothing.
        private static void Lifting(Boat boat, bool on)
        {
            if (on)
            {
                if (boat.Corners == null && !Hull(boat)) return;
                boat.Force = new float[boat.Floats.Length];
                boat.Torque = new float[boat.Floats.Length];
                for (int i = 0; i < boat.Floats.Length; i++)
                {
                    var part = boat.Floats[i];
                    if (!part) continue;
                    boat.Force[i] = part.finalForceCoefficient;
                    boat.Torque[i] = part.finalTorqueCoefficient;
                    part.finalForceCoefficient = part.finalTorqueCoefficient = 0f;
                }
            }
            else
                for (int i = 0; i < boat.Floats.Length; i++)
                {
                    var part = boat.Floats[i];
                    if (!part) continue;
                    part.finalForceCoefficient = boat.Force[i];
                    part.finalTorqueCoefficient = boat.Torque[i];
                }
            boat.Lifting = on;
        }

        // The hull's points in the body's space, and its length, beam and middle. Without a hull it stays light.
        private static void Measure(Boat boat)
        {
            var main = boat.Main;
            var mesh = main ? main.serializedSimulationMesh : null;
            if (mesh == null) return;
            var vertices = mesh.vertices;
            if (vertices.Length == 0) return;
            var points = new V3[vertices.Length];
            var back = Quaternion.Inverse(boat.Body.rotation);
            double lowX = double.MaxValue, highX = -double.MaxValue, lowY = double.MaxValue, highY = -double.MaxValue,
                   lowZ = double.MaxValue, highZ = -double.MaxValue;
            for (int i = 0; i < points.Length; i++)
            {
                var p = back * (main.transform.TransformPoint(vertices[i]) - boat.Body.position);
                points[i] = new V3(p.x, p.y, p.z);
                lowX = Math.Min(lowX, p.x);
                highX = Math.Max(highX, p.x);
                lowY = Math.Min(lowY, p.y);
                highY = Math.Max(highY, p.y);
                lowZ = Math.Min(lowZ, p.z);
                highZ = Math.Max(highZ, p.z);
            }
            boat.Points = points;
            boat.Length = highZ - lowZ;
            boat.Beam = highX - lowX;
            boat.MidZ = (lowZ + highZ) / 2;
            boat.TopY = highY - 0.35 * (highY - lowY);
            // The foremost point, the highest of those level with it.
            var bow = new V3(0, -double.MaxValue, highZ);
            foreach (var p in points)
                if (p.Z > highZ - 0.2 && p.Y > bow.Y) bow = new V3(p.X, p.Y, p.Z);
            boat.Bow = bow;
            boat.Blunt = BoatRules.Blunt(points, Triangles(mesh.triangles));
            boat.HullTop = highY;
            boat.Low = new V3(lowX, lowY, lowZ);
            boat.High = new V3(highX, highY, highZ);
            // A plane: between its floats is water, not deck; their top is here.
            boat.DeckLow = boat.Plane ? 0.6 : lowY;
        }

        // Game Pass hands out the game's own kind of array.
        private static int[] Triangles(IList<int> indices)
        {
            var triangles = new int[indices.Count];
            for (int i = 0; i < triangles.Length; i++) triangles[i] = indices[i];
            return triangles;
        }

        /// <summary>The height of a boat's waterline in its own space, worked out once.</summary>
        internal static bool Waterline(Boat boat, out double line)
        {
            line = 0;
            if (boat.Corners == null && !Hull(boat)) return false;
            line = boat.Corners[0].Y;
            return true;
        }

        private static bool Hull(Boat boat)
        {
            var main = boat.Main;
            var points = boat.Points;
            if (!main || points == null) return false;
            var triangles = Triangles(main.serializedSimulationMesh.triangles);
            double mostX = 0, lowY = double.MaxValue, lowZ = 0, highZ = 0;
            foreach (var p in points)
            {
                mostX = Math.Max(mostX, p.X);
                lowY = Math.Min(lowY, p.Y);
                lowZ = Math.Min(lowZ, p.Z);
                highZ = Math.Max(highZ, p.Z);
            }
            double line = BoatRules.Waterline(points, triangles, boat.Body.mass, main.fluidDensity * main.buoyantForceCoefficient);
            boat.Draft = BoatRules.Clamp(line - lowY, 0.4, 1.5);
            boat.Corners = new[]
            {
                new V3(-0.8 * mostX, line, 0.8 * lowZ), new V3(-0.8 * mostX, line, 0.8 * highZ),
                new V3(0.8 * mostX, line, 0.8 * lowZ), new V3(0.8 * mostX, line, 0.8 * highZ),
            };
            return true;
        }

        // Our own lift at the four corners: along the surface's direction, against the water's speed along it, with some drag
        // across the hull and little along it.
        private static void Lift(Boat boat, SeaShape sea, double t)
        {
            var body = boat.Body;
            double gravity = Physics.gravity.magnitude, along = body.velocity.z;
            var at = body.position;
            var turn = body.rotation;
            var ahead = body.transform.forward;
            var forward = new V3(ahead.x, ahead.y, ahead.z);
            var sweep = Sea.Sweep(at.x, at.z);
            foreach (var c in boat.Corners)
            {
                var p = at + turn * new Vector3((float)c.X, (float)c.Y, (float)c.Z);
                if (Sea.IsDry(p)) continue;
                Sea.At(p.x, p.z, t, boat.Feels, out var water);
                double depth = Sea.Level + water.Y - p.y;
                var flow = BoatRules.Flow(water, depth, sea.Height, sea.CrestSpeed, along) + sweep;
                boat.Sum += flow;
                boat.Summed++;
                if (depth > 0) boat.Wet++;
                var normal = BoatRules.Normal(water.Gx, water.Gz);
                var speed = body.GetPointVelocity(p);
                var past = flow - new V3(speed.x, speed.y, speed.z);
                double into = BoatRules.Dot(past, normal);
                double lift = BoatRules.Lift(depth, boat.Draft, -into, 0, gravity);
                double on = BoatRules.Clamp(1 + depth / boat.Draft, 0, 1);
                var beside = past - normal * into;
                var ran = forward * BoatRules.Dot(beside, forward);
                var a = normal * lift + ((beside - ran) * 0.6 + ran * 0.05) * (on / 4);
                if (a.Length > 0) body.AddForceAtPosition(new Vector3((float)a.X, (float)a.Y, (float)a.Z) * body.mass, p);
            }
            body.AddTorque(body.angularVelocity * (float)-BoatRules.LiftSpin, ForceMode.Acceleration);
        }

        // Who sits in a held boat: SeaPeople keeps them dry.
        private static void Seated(ModPlayer player, PlayerCharacter character, PlayerController controller)
        {
            if (Held.Count == 0 || character.IsDead()) return;
            var interactor = controller.GetPlayerControllerInteractor();
            var seat = interactor ? ModInterop.As<ActionEnterExitInteract>(interactor.GetEnteredAction()) : null;
            var vehicle = seat ? seat.GetComponentInParent<PlayerVehicle>() : null;
            if (!vehicle || !Held.ContainsKey(vehicle.GetInstanceID())) return;
            Aboard.Add(player);
            Sat[player] = vehicle.GetInstanceID();
        }

        /// <summary>Our hold of this one, if any.</summary>
        internal static void LetGo(PlayerVehicle vehicle)
        {
            if (vehicle && Held.TryGetValue(vehicle.GetInstanceID(), out var boat)) Release(boat);
        }

        private static void Release(Boat boat)
        {
            Held.Remove(boat.Id);
            ByBody.Remove(boat.BodyId);
            if (boat.Plane) WavePlanes.GiveBack(boat);
            if (boat.Lifting) Lifting(boat, false);
            if (boat.Handed)
            {
#if !NET6_0_OR_GREATER
                if (boat.Flows != null) SwitchBack(boat);
#endif
                SeaWater.Exit(boat.Floats, boat.Water);
            }
            SeaWater.Free(boat.Water);
            if (boat.Vehicle && _handle) boat.Vehicle.RemoveNotAllowedOptimizationHandle(_handle);
        }

        /// <summary>Every boat let go, then our water and handle gone. Safe to call twice.</summary>
        internal static void ReleaseAll()
        {
            Work.Clear();
            Work.AddRange(Held.Values);
            foreach (var boat in Work)
            {
                try { Release(boat); }
                catch (Exception e) { WeatherModule.Write.LogError($"waves: a boat wasn't put back: {e}"); }
            }
            Held.Clear();
            ByBody.Clear();
            Refused.Clear();
            Aboard.Clear();
            Sat.Clear();
            AnchorHold = 1;
            _nextScan = 0f;
            if (_handle) Object.Destroy(_handle);
            _handle = null;
        }
    }
}
