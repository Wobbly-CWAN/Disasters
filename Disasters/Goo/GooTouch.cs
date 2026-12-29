using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>What a puddle does to who walks, runs or drives into it: the host's, in the physics step (plan-goo-23 1.6).</summary>
    internal static class GooTouch
    {
        private sealed class Feet
        {
            internal double Tinted = double.NegativeInfinity, Slipped = double.NegativeInfinity, Stepped = double.NegativeInfinity;
        }

        private sealed class Ride
        {
            internal PlayerVehicle Vehicle;
            internal Rigidbody Body;
            internal WheelCollider[] Wheels;
            internal bool Road, Driven;
            internal CarDose Dose;
            internal double Travelled, LastDriven;
            internal Vector3 Flat;
            internal bool HasFlat;
            internal uint Driver;
            internal readonly List<(Renderer Renderer, MaterialPropertyBlock Kept)> Painted = new List<(Renderer, MaterialPropertyBlock)>();
        }

        private static readonly Color Green = new Color(0.105f, 1f, 0f);
        private static readonly Dictionary<uint, Feet> Walkers = new Dictionary<uint, Feet>();
        private static readonly Dictionary<uint, CarDose> Doses = new Dictionary<uint, CarDose>();
        private static readonly List<Ride> Rides = new List<Ride>();
        private static bool _broken;
        private static uint _laid;

        internal static CarBudget Budget = new CarBudget();
        // For the self-test.
        internal static int Slipped, Greened, CarSplats;
        internal static int Tracked => Rides.Count;
        /// <summary>A car is still to lose its green.</summary>
        internal static bool Busy => Rides.Count > 0;

        internal static void NewLeak()
        {
            Budget = new CarBudget();
            Slipped = Greened = CarSplats = 0;
            _laid = 0;
            _broken = false;
        }

        internal static void Step()
        {
            if (_broken) return;
            try
            {
                // Read once: the toolkit builds the list anew each time.
                var players = Net.LocalPlayers;
                Walk(players);
                Drive(players);
            }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Write.LogWarning("goo on the ground does nothing: " + e);
                Clear();
            }
        }

        private static void Walk(IReadOnlyList<ModPlayer> players)
        {
            if (Puddles.Count == 0) return;
            double now = Time.time;
            foreach (var player in players)
            {
                if (player.IsDead == true || player.InCutscene == true) continue;
                var controller = ModInterop.As<PlayerController>(player.GameController);
                var character = controller != null ? controller.GetPlayerCharacter() : null;
                var hip = character ? character.GetHipRigidbody() : null;
                if (!hip) continue;
                var at = hip.position;
                if (!Puddles.Under(at, false)) continue;
                if (!Walkers.TryGetValue(player.NetworkId, out var feet)) Walkers[player.NetworkId] = feet = new Feet();
                if (now - feet.Tinted >= GooPlan.TintGap)
                {
                    feet.Tinted = now;
                    GooHits.Tint(character);
                }
                var flat = new Vector3(hip.velocity.x, 0f, hip.velocity.z);
                var ragdoll = character.GetRagdollController();
                if (player.IsSeated != true && ragdoll && !ragdoll.IsKnockedout() && flat.magnitude > GooSoundRules.StepSpeed
                    && now - feet.Stepped >= (flat.magnitude > GooPlan.SlipSpeed ? GooSoundRules.SlipStepGap : GooSoundRules.StepGap))
                {
                    feet.Stepped = now;
                    GooSounds.Step(at + Vector3.down * 0.8f);
                }
                if (!ragdoll || !PuddleRules.Slips(flat.magnitude, now - feet.Slipped, player.IsSeated == true, ragdoll.IsKnockedout())) continue;
                if (!GooHits.Throw(character, flat.normalized * (float)GooPlan.SlipPush + Vector3.up * (float)GooPlan.SlipUp)) continue;
                feet.Slipped = now;
                Slipped++;
                GooSounds.Slip(at);
            }
        }

        private static void Drive(IReadOnlyList<ModPlayer> players)
        {
            foreach (var ride in Rides) ride.Driven = false;
            double now = Time.time;
            foreach (var player in players)
            {
                if (player.IsSeated != true) continue;
                var vehicle = Driven(player);
                if (!vehicle) continue;
                Ride ride = null;
                for (int i = 0; i < Rides.Count && ride == null; i++)
                    if (Rides[i].Vehicle == vehicle) ride = Rides[i];
                if (ride == null)
                {
                    if (Puddles.Count == 0 || Rides.Count >= GooPlan.CarCap) continue;
                    ride = Look(vehicle);
                    if (ride == null) continue;
                    Rides.Add(ride);
                }
                ride.Driven = true;
                ride.LastDriven = now;
                ride.Driver = player.NetworkId;
                if (!Doses.TryGetValue(ride.Driver, out ride.Dose)) Doses[ride.Driver] = ride.Dose = new CarDose();
                Run(ride, now);
            }
            for (int i = Rides.Count - 1; i >= 0; i--)
            {
                var ride = Rides[i];
                if (!ride.Vehicle || !ride.Body)
                {
                    Unpaint(ride);
                    Rides.RemoveAt(i);
                    continue;
                }
                if (!ride.Driven) ride.HasFlat = false;
                if (ride.Painted.Count > 0 && now >= ride.Dose.GreenUntil) Unpaint(ride);
                if (!ride.Driven && now - ride.LastDriven > 100) { Unpaint(ride); Rides.RemoveAt(i); }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static PlayerVehicle Driven(ModPlayer player)
        {
            var controller = ModInterop.As<PlayerController>(player.GameController);
            var interactor = controller != null ? controller.GetPlayerControllerInteractor() : null;
            var seat = interactor ? ModInterop.As<ActionEnterExitInteract>(interactor.GetEnteredAction()) : null;
            if (!seat || seat.GetDriverController() != controller) return null;
            return seat.GetComponentInParent<PlayerVehicle>();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Ride Look(PlayerVehicle vehicle)
        {
            var body = vehicle.GetComponentsInChildren<Rigidbody>().Where(b => !b.isKinematic).OrderByDescending(b => b.mass).FirstOrDefault();
            if (!body) return null;
            var movement = vehicle.GetComponent<PlayerVehicleMovement>();
            bool road = movement && ModInterop.As<PlayerVehicleRoadMovement>(movement) != null
                        && ModInterop.As<PlayerVehicleFlyingCarMovement>(movement) == null;
            return new Ride { Vehicle = vehicle, Body = body, Road = road, Wheels = vehicle.GetComponentsInChildren<WheelCollider>(true) };
        }

        private static void Run(Ride ride, double now)
        {
            var body = ride.Body;
            var up = ride.Vehicle.transform.up;
            int grounded = 0;
            bool inGoo = false;
            foreach (var wheel in ride.Wheels)
            {
                if (!wheel) continue;
                if (wheel.isGrounded) grounded++;
                var low = wheel.transform.position - up * wheel.radius;
                inGoo |= Puddles.Under(low, true);
            }
            var flat = new Vector3(body.velocity.x, 0f, body.velocity.z);
            if (ride.Road && grounded >= 2) ride.Travelled += flat.magnitude * Time.fixedDeltaTime;
            if (inGoo && ride.Dose.Dose(now, ride.Travelled))
            {
                Paint(ride);
                Greened++;
                GooSounds.Car(body.position);
            }
            float slick = (float)ride.Dose.Slick(now);
            if (GooPlan.Slick && slick > 0f && ride.Road && flat.magnitude >= GooPlan.SlickLeast && grounded >= 2)
            {
                // A sudden stop was a crash, not grip: that step is left as it is.
                if (ride.HasFlat && ride.Flat.magnitude - flat.magnitude <= 3f)
                {
                    flat = Vector3.Lerp(flat, ride.Flat, (float)GooPlan.SlickCarry * slick);
                    body.velocity = new Vector3(flat.x, body.velocity.y, flat.z);
                }
                float wanted = (float)GooPlan.SlickWobble * slick * Mathf.Sin((float)(2 * Math.PI * GooPlan.SlickHz * (now - ride.Dose.LastDose)));
                body.AddTorque(Vector3.up * ((wanted - body.angularVelocity.y) * 0.5f), ForceMode.VelocityChange);
            }
            ride.Flat = flat;
            ride.HasFlat = true;
            if (ride.Road && grounded >= 2) Trail(ride, flat);
        }

        private static void Trail(Ride ride, Vector3 flat)
        {
            for (int due = ride.Dose.Due(ride.Travelled); due > 0; due--)
            {
                ride.Dose.Dropped++;
                if (!Budget.Take()) continue;
                var way = flat.sqrMagnitude > 0.01f ? flat.normalized : ride.Vehicle.transform.forward;
                var over = ride.Body.worldCenterOfMass - way * 1.5f;
                GooEvent.CarSplat(over, way, ++_laid, ride.Driver);
            }
        }

        private static void Paint(Ride ride)
        {
            if (ride.Painted.Count > 0) return;
            foreach (var renderer in ride.Vehicle.GetComponentsInChildren<MeshRenderer>())
            {
                var material = renderer.sharedMaterial;
                if (!material || !material.HasProperty("_Color") && !material.HasProperty("_ReplaceColor")) continue;
                var kept = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(kept);
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                block.SetColor("_Color", Green);
                block.SetColor("_ReplaceColor", Green);
                renderer.SetPropertyBlock(block);
                ride.Painted.Add((renderer, kept));
            }
        }

        private static void Unpaint(Ride ride)
        {
            foreach (var (renderer, kept) in ride.Painted)
                if (renderer) renderer.SetPropertyBlock(kept.isEmpty ? null : kept);
            ride.Painted.Clear();
        }

        internal static void Clear()
        {
            // Also called after a failed step, which may have been the unpainting itself.
            try
            {
                foreach (var ride in Rides) Unpaint(ride);
            }
            catch (Exception e) { Plugin.Write.LogWarning("a car stays green: " + e.Message); }
            Rides.Clear();
            Doses.Clear();
            Walkers.Clear();
        }
    }
}
