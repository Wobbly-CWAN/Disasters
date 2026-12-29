using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Water
{
    /// <summary>A car, plane, helicopter or train that floats or is under our sea has no drive until it is out again. Boats,
    /// sea planes, the flying car (it is a boat too) and what hovers or bounces are left alone. No patch: after the players'
    /// input is read and before the physics step, the drive is taken out of it. Steering, horn and lights stay.</summary>
    internal static class Stalled
    {
        private const float PlaneSlowing = 25f;

        private sealed class Ride
        {
            internal PlayerVehicle Vehicle;
            internal Rigidbody Body;
            internal PlayerVehicleMovement Movement;
            internal Vector3 Middle, Half;
            internal WheelCollider[] Wheels;
            internal PlayerVehicleRoadMovement Road;
            internal PlayerPlaneMovement Plane;
            internal PlayerHelicopterMovement Helicopter;
            internal PlayerTrainMovement Train;
            internal readonly StallRules Clock = new StallRules();
            /// <summary>The rotor's speed when it stopped, to start again from.</summary>
            internal float Rotor;
            internal bool Driven;
            /// <summary>Where the water and its body were when last asked, for the log.</summary>
            internal double LastSurface, LastMiddle, LastBottom;
        }

        // Also those we leave alone, as null, so each is looked at once.
        private static readonly Dictionary<int, Ride> All = new Dictionary<int, Ride>();
        private static readonly List<int> Gone = new List<int>();
        private static bool _failed;

        /// <summary>For the self-test: whether this one has no drive now.</summary>
        internal static bool Has(PlayerVehicle vehicle) =>
            vehicle && All.TryGetValue(vehicle.gameObject.GetInstanceID(), out var ride) && ride != null && ride.Clock.Stalled;

        internal static void Forget()
        {
            All.Clear();
            _failed = false;
        }

        /// <summary>Once a physics step.</summary>
        internal static void Step()
        {
            if (_failed) return;
            try
            {
                if (!Settings.ActiveHere || !Net.IsAuthority || ModWorld.Kind != WorldKind.Island || !Weather.ModSea.Mapped)
                {
                    All.Clear();
                    return;
                }
                Stepped();
            }
            catch (Exception e) { Fail(e); }
        }

        /// <summary>Once a frame, late: after the input was read, before the next physics step.</summary>
        internal static void Late()
        {
            if (_failed) return;
            try
            {
                foreach (var ride in All.Values)
                    if (ride != null && ride.Clock.Stalled && ride.Vehicle) Cut(ride, Time.deltaTime);
            }
            catch (Exception e) { Fail(e); }
        }

        // An older game without one of these members: vehicles drive in water there, as unmodded.
        private static void Fail(Exception e)
        {
            _failed = true;
            All.Clear();
            Plugin.Write.LogWarning($"vehicles keep their drive in water: {e}");
        }

        private static void Stepped()
        {
            foreach (var ride in All.Values)
                if (ride != null) ride.Driven = false;
            foreach (var player in Net.LocalPlayers)
            {
                var controller = ModInterop.As<PlayerController>(player.GameController);
                if (controller == null || player.IsSeated != true) continue;
                var interactor = controller.GetPlayerControllerInteractor();
                var seat = interactor ? ModInterop.As<ActionEnterExitInteract>(interactor.GetEnteredAction()) : null;
                if (!seat || seat.GetDriverController() != controller) continue;
                var vehicle = seat.GetComponentInParent<PlayerVehicle>();
                if (!vehicle) continue;
                int id = vehicle.gameObject.GetInstanceID();
                if (!All.TryGetValue(id, out var ride)) All[id] = ride = Look(vehicle);
                if (ride == null) continue;
                ride.Driven = true;
                bool was = ride.Clock.Stalled;
                if (ride.Clock.Step(Wet(ride, id), Time.fixedDeltaTime) == was) continue;
                if (was)
                {
                    if (ride.Helicopter) Spin(ride, ride.Rotor);
                    Plugin.Write.LogInfo($"{vehicle.name} is out of the water: it drives again {Where(ride)}");
                }
                else
                {
                    if (ride.Helicopter) ride.Rotor = Rotor(ride);
                    Plugin.Write.LogInfo($"{vehicle.name} is in the water: no drive {Where(ride)}");
                }
            }
            // Left behind: it starts anew when someone gets in again.
            Gone.Clear();
            foreach (var one in All)
                if (one.Value != null && !one.Value.Driven) Gone.Add(one.Key);
            foreach (int id in Gone) All.Remove(id);
        }

        private static string Where(Ride ride)
        {
            var at = ride.Body.position;
            return $"(at {at.x:0}, {at.z:0}; water {ride.LastSurface:0.0}, its middle {ride.LastMiddle:0.0}, lowest point {ride.LastBottom:0.0})";
        }

        private static bool Wet(Ride ride, int id)
        {
            var at = ride.Body.position;
            if (Weather.ModSea.Dry?.Invoke(at) == true) return false;
            var turn = ride.Body.rotation;
            var middle = at + turn * ride.Middle;
            double reach = StallRules.Reach((turn * Vector3.right).y * ride.Half.x, (turn * Vector3.up).y * ride.Half.y,
                                            (turn * Vector3.forward).y * ride.Half.z);
            double surface = Weather.ModSea.Surface(middle.x, middle.z);
            ride.LastSurface = surface;
            ride.LastMiddle = middle.y;
            ride.LastBottom = middle.y - reach;
            if (ride.Helicopter) return StallRules.WetRotor(surface, middle.y, Floaters.Carries(id), Masked(ride));
            bool grounded = false;
            foreach (var wheel in ride.Wheels)
                if (wheel && wheel.isGrounded) { grounded = true; break; }
            return StallRules.Wet(surface, middle.y, middle.y - reach, grounded, Floaters.Carries(id), Masked(ride));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Masked(Ride ride)
        {
            var masks = ride.Movement.waterMasks;
            for (int i = 0; i < masks.Count; i++)
            {
                var mask = masks[i];
                if (mask) return true;
            }
            return false;
        }

        // Null: not one of ours.
        private static Ride Look(PlayerVehicle vehicle)
        {
            var body = vehicle.GetComponent<Rigidbody>();
            var movement = vehicle.GetComponent<PlayerVehicleMovement>();
            if (!body || !movement) return null;
            var ride = new Ride { Vehicle = vehicle, Body = body, Movement = movement };
            var road = ModInterop.As<PlayerVehicleRoadMovement>(movement);
            var plane = ModInterop.As<PlayerPlaneMovement>(movement);
            if (road != null && ModInterop.As<PlayerVehicleFlyingCarMovement>(movement) == null) ride.Road = road;
            else if (plane != null && ModInterop.As<PlayerSeaPlaneMovement>(movement) == null) ride.Plane = plane;
            else ride.Helicopter = ModInterop.As<PlayerHelicopterMovement>(movement);
            if (!ride.Road && !ride.Plane && !ride.Helicopter) ride.Train = ModInterop.As<PlayerTrainMovement>(movement);
            if (!ride.Road && !ride.Plane && !ride.Helicopter && !ride.Train) return null;
            if (!Floaters.Measure(body, true, out var box)) return null;
            ride.Middle = new Vector3((float)box.Middle.X, (float)box.Middle.Y, (float)box.Middle.Z);
            ride.Half = new Vector3((float)box.Half.X, (float)box.Half.Y, (float)box.Half.Z);
            ride.Wheels = vehicle.GetComponentsInChildren<WheelCollider>(true);
            return ride;
        }

        private static void Cut(Ride ride, float seconds)
        {
            if (ride.Road) CutRoad(ride.Vehicle);
            else if (ride.Plane) CutPlane(ride, seconds);
            else if (ride.Helicopter) CutHelicopter(ride);
            else if (ride.Train) CutTrain(ride);
        }

        // Each in its own method, kept out of line: a member an older game lacks fails there and nowhere else.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CutRoad(PlayerVehicle vehicle)
        {
            var input = vehicle.GetComponent<PlayerVehicleRoadInput>();
            if (input)
            {
                var latest = input.GetLatestInput();
                latest.acceleration = 0f;
                latest.bBoost = false;
                input.latestInput = latest;
            }
            else CutBall(vehicle);
        }

        // The wrecking ball's truck has its own kind of input.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CutBall(PlayerVehicle vehicle)
        {
            var input = vehicle.GetComponent<PlayerVehicleWrecklingBallInput>();
            if (!input) return;
            var latest = input.GetLatestInput();
            var road = latest.roadInput;
            road.acceleration = 0f;
            road.bBoost = false;
            latest.roadInput = road;
            input.latestInput = latest;
        }

        // The plane sets its body's speed from its own every step, so that has to come down too.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CutPlane(Ride ride, float seconds)
        {
            var input = ride.Vehicle.GetComponent<PlayerPlaneInput>();
            if (input)
            {
                var latest = input.GetLatestInput();
                latest.acceleration = 0f;
                input.latestInput = latest;
            }
            ride.Plane.currentSpeed = Mathf.MoveTowards(ride.Plane.currentSpeed, 0f, PlaneSlowing * seconds);
        }

        // With its rotor stopped the game neither lifts nor moves it.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CutHelicopter(Ride ride) => ride.Helicopter.propellerSpeed = 0f;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float Rotor(Ride ride) => ride.Helicopter.propellerSpeed;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Spin(Ride ride, float speed) => ride.Helicopter.propellerSpeed = speed;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CutTrain(Ride ride)
        {
            var input = ride.Vehicle.GetComponent<PlayerTrainInput>();
            if (input)
            {
                var latest = input.GetLatestInput();
                latest.acceleration = 0f;
                input.latestInput = latest;
            }
            ride.Train.currentSpeed = 0f;
        }
    }
}
