using System;
using System.Collections.Generic;
using System.Reflection;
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
        }

        private static readonly Dictionary<int, Craft> All = new Dictionary<int, Craft>();
        private static readonly List<int> Done = new List<int>();
        private static readonly Rng Luck = new Rng((uint)DateTime.UtcNow.Ticks ^ 0x51f15e);

        /// <summary>For the self-test: how many were let go, and how many of those tumbled.</summary>
        internal static int LetGoes, Tumbled;

        internal static bool Busy
        {
            get
            {
                foreach (var c in All.Values) if (c.Off || c.Falling) return true;
                return false;
            }
        }

        private static V3 Plain(Vector3 v) => new V3(v.x, v.y, v.z);
        private static Vector3 Unity(V3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);

        internal static bool Is(PlayerVehicle vehicle) =>
            vehicle && (ModInterop.As<PlayerPlane>(vehicle) != null || ModInterop.As<PlayerHelicopter>(vehicle) != null);

        /// <summary>Someone is at its controls and they work.</summary>
        internal static bool Flown(PlayerVehicle vehicle) => Is(vehicle) && vehicle.IsVehicleEnabled() && vehicle.GetDriverPlayerController();

        private static Craft Of(PlayerVehicle vehicle, Rigidbody body)
        {
            int id = vehicle.GetInstanceID();
            if (!All.TryGetValue(id, out var c))
                All[id] = c = new Craft { Vehicle = vehicle, Body = body, Plane = ModInterop.As<PlayerPlane>(vehicle) != null, Phase = Luck.Range(0, 6.28) };
            return c;
        }

        // ------------------------------------------------------------------ flying

        /// <summary>The drag, on one that is being flown.</summary>
        internal static void Drag(PlayerVehicle vehicle, Rigidbody body, Twister t, double now)
        {
            var c = Of(vehicle, body);
            var at = Plain(body.worldCenterOfMass);
            Push(c, Flying.Pull(t, at, Plain(body.velocity)), Flying.Drift(t, at));
            Shake(c, 0.4 + 0.6 * Flying.Near(t, Catch.Distance(t, at)), now);
        }

        /// <summary>A gust in the wind ring, on one that is being flown.</summary>
        internal static void Gust(PlayerVehicle vehicle, Rigidbody body, Vector3 way, double level, double now)
        {
            var c = Of(vehicle, body);
            Push(c, Plain(way) * (9 * level), Plain(way) * (6 * level));
            Shake(c, level, now);
        }

        private static void Push(Craft c, V3 force, V3 drift)
        {
            var body = c.Body;
            if (c.Plane && !c.Keeps && c.Pushed.sqrMagnitude > 9f && Time.fixedTime - c.PushedAt < 1.5f * Time.fixedDeltaTime)
            {
                bool kept = Vector3.Dot(body.velocity - c.Before, c.Pushed) > 0.6f * c.Pushed.sqrMagnitude;
                c.Kept = kept ? c.Kept + 1 : 0;
                c.Keeps = c.Kept >= 2;
            }
            c.Before = body.velocity;
            c.PushedAt = Time.fixedTime;
            c.Pushed = Unity(drift);
            if (c.Plane && !c.Keeps) body.AddForce(c.Pushed, ForceMode.VelocityChange);
            else body.AddForce(Unity(force), ForceMode.Acceleration);
        }

        private static void Shake(Craft c, double level, double now)
        {
            var (roll, yaw) = Flying.Shake(c.Plane, level * Math.Min(1, Tuning.Strength), now, c.Phase);
            c.Body.AddTorque(c.Body.rotation * Vector3.forward * (float)roll + Vector3.up * (float)yaw, ForceMode.Acceleration);
        }

        // ------------------------------------------------------------------ lifted

        /// <summary>Every step while it is lifted: whoever sits in it, nothing flies it.</summary>
        internal static void Hold(PlayerVehicle vehicle, Rigidbody body)
        {
            var c = Of(vehicle, body);
            c.Falling = false;
            // A helicopter needs its height told anew when it flies again, or it is shot back to the old one.
            if (!vehicle.IsVehicleEnabled() || (!c.Plane && HeightHere == null)) return;
            vehicle.SetVehicleEnabled(false);
            c.Off = true;
        }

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

        private static void GiveBack(Craft c)
        {
            if (!c.Off) return;
            c.Off = false;
            // Nobody at the controls: the game has it switched off itself.
            if (!c.Vehicle || !c.Vehicle.gameObject.activeInHierarchy || !c.Vehicle.GetDriverPlayerController()) return;
            if (!c.Plane)
            {
                var movement = c.Vehicle.GetComponent<PlayerHelicopterMovement>();
                if (movement) ModInterop.Call(HeightHere, movement, null, null, null);
            }
            // A plane takes its speed along the nose from its body here.
            c.Vehicle.SetVehicleEnabled(true);
        }

        /// <summary>Thrown, or let go because the tornado ended: from here it falls, and the controls come back on the way.</summary>
        /// <param name="thrown">The change of speed that throws it, if any.</param>
        internal static void LetGo(PlayerVehicle vehicle, Rigidbody body, bool super, V3 thrown, double now)
        {
            if (!vehicle || !body) return;
            var c = Of(vehicle, body);
            c.Falling = true;
            c.Since = now;
            c.StillSince = -1;
            c.Way = Flying.Draw(c.Plane, super, Luck);
            LetGoes++;
            if (c.Way.Tumbles) Tumbled++;
            body.AddForce(Unity(Flying.Thrown(c.Way, Plain(body.velocity), thrown)), ForceMode.VelocityChange);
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
                GiveBack(All[id]);
                All.Remove(id);
            }
        }

        // False when it is down or flies again.
        private static bool Fall(Craft c, double now)
        {
            var body = c.Body;
            double since = now - c.Since;
            if (body.velocity.magnitude > 1.5f) c.StillSince = -1;
            else if (c.StillSince < 0) c.StillSince = now;
            if (since > LongestFall || (c.StillSince >= 0 && now - c.StillSince > 1)) return false;
            if (c.Off && since >= c.Way.ControlAfter) GiveBack(c);
            bool flown = Flown(c.Vehicle);
            var velocity = Plain(body.velocity);
            Vector3 up = body.rotation * Vector3.up, nose = body.rotation * Vector3.forward;
            // A helicopter holds its height at once; a plane flies when it is fast enough along its nose.
            if (flown && (!c.Plane || Vector3.Dot(body.velocity, nose) > 21f)) return false;
            var air = Flying.Air(c.Way, velocity, up.y, -Physics.gravity.y);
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
