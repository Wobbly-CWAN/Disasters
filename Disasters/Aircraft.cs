using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>Planes and helicopters in a tornado: how each is pushed while it flies, its controls off while it is lifted,
    /// and the way down. Host only, in the physics step. The seat is never touched, and the controls come back on every way
    /// out.</summary>
    internal static class Aircraft
    {
        private const double LongestFall = 25;

        private sealed class Craft
        {
            internal PlayerVehicle Vehicle;
            internal Rigidbody Body;
            internal bool Plane;
            /// <summary>We switched its flying off.</summary>
            internal bool Off;
            internal bool Falling;
            internal Flying.Descent Way;
            internal double Since, StillSince = -1, Phase;
            // A plane that keeps the drift it is given (another mod's flight) is pushed with a force instead.
            internal bool Keeps;
            internal int Kept;
            internal float PushedAt;
            internal Vector3 Before, Pushed;
            internal Flying.Knocks Knocks;
            internal ModClaim Claim;
        }

        private static readonly Dictionary<int, Craft> All = new Dictionary<int, Craft>();
        private static readonly List<int> Done = new List<int>();
        private static readonly Rng Luck = new Rng((uint)DateTime.UtcNow.Ticks ^ 0x51f15e);

        /// <summary>For the self-test: how many were let go, and how many of those tumbled.</summary>
        internal static int LetGoes, Tumbled, Burst;

        /// <summary>For the view: the blows so far, where the last one was, how hard (0 to 1), and whether in the funnel.</summary>
        internal static int Jolts;
        internal static Vector3 JoltAt;
        internal static double JoltHard;
        internal static bool JoltInside;

        internal static bool Busy
        {
            get
            {
                foreach (var c in All.Values) if (c.Off || c.Falling) return true;
                return false;
            }
        }

        /// <summary>For the self-test: how many are claimed.</summary>
        internal static int Claimed
        {
            get
            {
                int n = 0;
                foreach (var c in All.Values) if (c.Claim != null) n++;
                return n;
            }
        }

        private static V3 Plain(Vector3 v) => new V3(v.x, v.y, v.z);
        private static Vector3 Unity(V3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);

        internal static bool Is(PlayerVehicle vehicle) =>
            vehicle && (ModInterop.As<PlayerPlane>(vehicle) != null || ModInterop.As<PlayerHelicopter>(vehicle) != null);

        /// <summary>Someone is at its controls and they work.</summary>
        internal static bool Flown(PlayerVehicle vehicle) => Is(vehicle) && vehicle.IsVehicleEnabled() && vehicle.GetDriverPlayerController();

        /// <summary>Whether this player sits in one that is being flown, as its pilot or not.</summary>
        internal static bool FlownWith(PlayerController controller)
        {
            var interactor = controller ? controller.GetPlayerControllerInteractor() : null;
            var seat = interactor ? ModInterop.As<ActionEnterExitInteract>(interactor.GetEnteredAction()) : null;
            return seat && Flown(seat.GetComponentInParent<PlayerVehicle>());
        }

        private static Craft Of(PlayerVehicle vehicle, Rigidbody body)
        {
            int id = vehicle.GetInstanceID();
            if (!All.TryGetValue(id, out var c))
                All[id] = c = new Craft { Vehicle = vehicle, Body = body, Plane = ModInterop.As<PlayerPlane>(vehicle) != null, Phase = Luck.Range(0, 6.28),
                                             Knocks = new Flying.Knocks((uint)(Luck.Next01() * uint.MaxValue)) };
            return c;
        }

        // ------------------------------------------------------------------ flying

        /// <summary>The drag, on one that is being flown.</summary>
        /// <param name="draws">Not just after a throw: then it is only knocked about, so that nobody is kept there.</param>
        internal static void Drag(PlayerVehicle vehicle, Rigidbody body, Twister t, double now, bool draws = true)
        {
            var c = Of(vehicle, body);
            var at = Plain(body.worldCenterOfMass);
            if (draws) Blow(c, Flying.Pull(t, at, Plain(body.velocity)), Flying.Drift(t, at), Flying.Rising(t, at), Flying.Blows(t, at), now);
            else Blow(c, default, default, 0, 0.6 * Flying.Blows(t, at), now);
        }

        /// <summary>A gust in the wind ring, on one that is being flown.</summary>
        internal static void Gust(PlayerVehicle vehicle, Rigidbody body, Vector3 way, double level, double now)
        {
            var c = Of(vehicle, body);
            level *= Tuning.Aircraft;
            if (level > 0) Blow(c, Plain(way) * (11 * level), Plain(way) * (8 * level), 0, 0.2 * level, now);
        }

        private static void Blow(Craft c, V3 force, V3 drift, double rising, double blows, double now)
        {
            var body = c.Body;
            if (c.Knocks.Step(now, blows, out var push, out var turn) && blows > 0.35) Jolt(body, Math.Min(1, blows), false);
            Shake(c, 0.6 * blows, now);
            body.AddTorque(body.rotation * Unity(turn * (c.Plane ? Flying.PlaneTwist : Flying.HeliTwist)), ForceMode.Acceleration);
            var a = force + push * Flying.HeliBlow;
            if (!c.Plane)
            {
                // Its height is on a stiff spring: told anew to stay where it is, it can be dropped or carried up.
                a.Y = 0;
                double up = push.Y * Flying.HeliBlow;
                if ((rising > 1.5 || Math.Abs(up) > 6) && HeightHere != null && HoldHere(c.Vehicle))
                    a.Y = -Physics.gravity.y + up + (rising > 1.5 ? Math.Max(-15, Math.Min(25, 3 * (rising - body.velocity.y))) : 0);
            }
            else a.Y += rising;
            drift += push * Flying.PlaneBlow;
            if (c.Plane && !c.Keeps && !Carried(c))
            {
                // Too slow to fly, the game keeps its speed up and down: a drift given anew each step would shoot it up.
                drift.Y = 0;
                body.AddForce(Vector3.up * (float)a.Y, ForceMode.Acceleration);
            }
            Push(c, a, drift);
        }

        // Whether the game sets all of its speed anew each step, as it does from the plane's own lift speed on.
        private static bool Carried(Craft c)
        {
            try { return FastEnough(c.Vehicle); }
            catch (MissingFieldException) { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool FastEnough(PlayerVehicle vehicle)
        {
            var movement = vehicle.GetComponent<PlayerPlaneMovement>();
            return movement && movement.currentSpeed > movement.liftSpeed + 1f;
        }

        private static void Jolt(Rigidbody body, double hard, bool inside)
        {
            Jolts++;
            JoltAt = body.position;
            JoltHard = hard;
            JoltInside = inside;
        }

        private static void Push(Craft c, V3 force, V3 drift)
        {
            var body = c.Body;
            if (c.Plane && !c.Keeps && c.Pushed.sqrMagnitude > 9f && Time.fixedTime - c.PushedAt < 1.5f * Time.fixedDeltaTime)
            {
                // A blow turns the nose, and its speed with it: that is no drift it kept.
                var turned = Vector3.Cross(body.angularVelocity, c.Before) * Time.fixedDeltaTime;
                bool kept = Vector3.Dot(body.velocity - c.Before - turned, c.Pushed) > 0.6f * c.Pushed.sqrMagnitude;
                c.Kept = kept ? c.Kept + 1 : 0;
                c.Keeps = c.Kept >= 3;
            }
            c.Before = body.velocity;
            c.PushedAt = Time.fixedTime;
            c.Pushed = Unity(drift);
            if (c.Plane && !c.Keeps) body.AddForce(c.Pushed, ForceMode.VelocityChange);
            else body.AddForce(Unity(force), ForceMode.Acceleration);
        }

        private static void Shake(Craft c, double level, double now)
        {
            var (roll, yaw) = Flying.Shake(c.Plane, level, now, c.Phase);
            c.Body.AddTorque(c.Body.rotation * Vector3.forward * (float)roll + Vector3.up * (float)yaw, ForceMode.Acceleration);
        }

        // ------------------------------------------------------------------ lifted

        /// <summary>Every step while it is lifted: whoever sits in it, nothing flies it.</summary>
        internal static void Hold(PlayerVehicle vehicle, Rigidbody body)
        {
            var c = Of(vehicle, body);
            c.Falling = false;
            if (c.Claim == null) c.Claim = Claims.Open(body);
            // A helicopter needs its height told anew when it flies again, or it is shot back to the old one.
            if (!vehicle.IsVehicleEnabled() || (!c.Plane && HeightHere == null)) return;
            vehicle.SetVehicleEnabled(false);
            c.Off = true;
        }

        /// <summary>One step of its ride in the funnel, after <see cref="Hold"/>.</summary>
        internal static void Whirl(Rigidbody body, V3 spin, V3 hit)
        {
            body.AddTorque((Unity(spin) - body.angularVelocity) * 5f, ForceMode.Acceleration);
            if (hit.Length <= 0) return;
            // Lost speed in one step is what Bangs hears, so this has its crash too.
            body.AddForce(Unity(hit), ForceMode.VelocityChange);
            body.AddTorque(Vector3.Cross(Vector3.up, Unity(hit)) * 0.2f, ForceMode.VelocityChange);
            Jolt(body, 1, true);
        }

        /// <summary>It blows up, by the game's own crash: whoever sits in it gets out alive.</summary>
        internal static void BlowUp(PlayerVehicle vehicle)
        {
            // A racer's plane: the game lets nothing destroy it.
            if (vehicle.IsIndestructable()) return;
            Burst++;
            Plugin.Write.LogInfo($"an aircraft blew up in the tornado: {vehicle.name}");
            vehicle.DestroyGameObject();
        }

        /// <summary>Thrown and not flying again yet.</summary>
        internal static bool Coming(PlayerVehicle vehicle) =>
            All.TryGetValue(vehicle.GetInstanceID(), out var c) && (c.Off || c.Falling);

        private static MethodInfo _heightHere;
        private static bool _looked;

        // With no driver named it only takes the height it is at as the one to keep.
        private static MethodInfo HeightHere
        {
            get
            {
                if (!_looked)
                    _heightHere = ModInterop.Method(typeof(PlayerHelicopterMovement), "OnPlayerDriverChanged",
                                                    typeof(ActionEnterExitInteract), typeof(PlayerController), typeof(PlayerController));
                _looked = true;
                return _heightHere;
            }
        }

        private static bool HoldHere(PlayerVehicle vehicle)
        {
            var movement = vehicle.GetComponent<PlayerHelicopterMovement>();
            if (movement) ModInterop.Call(HeightHere, movement, null, null, null);
            return movement;
        }

        // Also when there is nothing to switch on: nobody at the controls, or it is gone.
        private static void GiveBack(Craft c)
        {
            try { Controls(c); }
            // After the controls and in the same step: whoever waits for the claim starts from what the game has just set.
            finally { Claims.Close(ref c.Claim); }
        }

        private static void Controls(Craft c)
        {
            if (!c.Off) return;
            c.Off = false;
            // Nobody at the controls: the game has it switched off itself.
            if (!c.Vehicle || !c.Vehicle.gameObject.activeInHierarchy || !c.Vehicle.GetDriverPlayerController()) return;
            if (!c.Plane) HoldHere(c.Vehicle);
            // A plane takes its speed along the nose from its body here.
            c.Vehicle.SetVehicleEnabled(true);
        }

        /// <summary>Thrown, or let go because the tornado ended: from here it falls, and the controls come back on the way.</summary>
        /// <param name="thrown">The change of speed that throws it, if any.</param>
        internal static void LetGo(PlayerVehicle vehicle, Rigidbody body, bool super, V3 thrown, double now)
        {
            // Wrecked or blown up: there is nothing to bring down.
            if (!vehicle || !body || !vehicle.gameObject.activeInHierarchy) return;
            var c = Of(vehicle, body);
            c.Falling = true;
            c.Since = now;
            c.StillSince = -1;
            c.Way = Flying.Draw(c.Plane, super, Luck);
            bool flung = thrown.Length > 0;
            if (!flung) c.Way.BurstsAfter = 0;
            LetGoes++;
            if (c.Way.Tumbles) Tumbled++;
            body.AddForce(Unity(Flying.Thrown(c.Way, Plain(body.velocity), thrown)), ForceMode.VelocityChange);
            if (!flung) return;
            var axis = new Vector3((float)Luck.Range(-1, 1), (float)Luck.Range(-1, 1), (float)Luck.Range(-1, 1));
            body.AddTorque(axis.normalized * 5f, ForceMode.VelocityChange);
        }

        internal static void Step(double now)
        {
            if (All.Count == 0) return;
            Done.Clear();
            foreach (var pair in All)
            {
                var c = pair.Value;
                bool more = false;
                try { more = c.Vehicle && c.Body && c.Vehicle.gameObject.activeInHierarchy && (!c.Falling || Fall(c, now)); }
                catch (Exception e) { Plugin.Write.LogError($"Gave up on an aircraft's way down: {e}"); }
                if (!more) Done.Add(pair.Key);
            }
            foreach (int id in Done)
            {
                try { GiveBack(All[id]); }
                catch (Exception e) { Plugin.Write.LogError($"An aircraft kept its controls off: {e}"); }
                All.Remove(id);
            }
        }

        // False when it is down or flies again.
        private static bool Fall(Craft c, double now)
        {
            var body = c.Body;
            double since = now - c.Since;
            if (c.Way.BurstsAfter > 0 && since >= c.Way.BurstsAfter)
            {
                c.Way.BurstsAfter = 0;
                BlowUp(c.Vehicle);
                return true;
            }
            if (body.velocity.magnitude > 1.5f) c.StillSince = -1;
            else if (c.StillSince < 0) c.StillSince = now;
            if (since > LongestFall || (c.StillSince >= 0 && now - c.StillSince > 1)) return false;
            if ((c.Off || c.Claim != null) && since >= c.Way.ControlAfter) GiveBack(c);
            bool flown = Flown(c.Vehicle);
            if (flown) Claims.Close(ref c.Claim);
            var velocity = Plain(body.velocity);
            Vector3 up = body.rotation * Vector3.up, nose = body.rotation * Vector3.forward;
            // A helicopter holds its height at once; a plane flies when it is fast enough along its nose.
            if (flown && (!c.Plane || Vector3.Dot(body.velocity, nose) > 21f)) return false;
            var air = Flying.Air(c.Way, velocity, up.y, -Physics.gravity.y, since);
            body.AddForce(Unity(air), ForceMode.Acceleration);
            if (!flown && !c.Way.Tumbles && !Physics.Raycast(body.worldCenterOfMass, Vector3.down, 2.5f, Ground.Solid, QueryTriggerInteraction.Ignore))
                body.AddTorque(Unity(Flying.Righting(c.Plane, Plain(up), Plain(nose), velocity, Plain(body.angularVelocity))), ForceMode.Acceleration);
            return true;
        }

        /// <summary>Whether one on its way down is here: whoever leaves its seat falls no faster than from a car.</summary>
        internal static bool FallingAt(Vector3 at)
        {
            foreach (var c in All.Values)
                if ((c.Off || c.Falling) && c.Body && (c.Body.worldCenterOfMass - at).sqrMagnitude < 36f) return true;
            return false;
        }

        /// <summary>Everything ends: whoever sits in one gets the controls back now.</summary>
        internal static void End()
        {
            foreach (var c in All.Values)
            {
                try { GiveBack(c); }
                catch (Exception e) { Plugin.Write.LogError($"An aircraft kept its controls off: {e}"); }
            }
            All.Clear();
        }
    }
}
