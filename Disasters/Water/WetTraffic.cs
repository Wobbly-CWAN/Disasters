using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Water
{
    /// <summary>Traffic in high water: no new cars in a covered city, and the ones under water go back into the game's pool.
    /// </summary>
    internal static class WetTraffic
    {
        private const float SeenTo = 400f, Upright = 0.7f, Drives = 1f;

        /// <summary>A traffic car the water floated: a wreck until it drives again.</summary>
        private sealed class Wreck
        {
            internal PlayerVehicle Car;
            internal float ClearFor, ClearAt;
        }

        private static readonly List<Wreck> Carried = new List<Wreck>();

        private static bool? _was;
        private static bool _noField;

        internal static bool Stopped => _was.HasValue;
        internal static int Taken { get; private set; }

        /// <summary>No new cars. Never the game's own switch, which deletes every car in sight.</summary>
        internal static void Stop()
        {
            if (_was.HasValue || _noField) return;
            var manager = UnitySingleton<TrafficManager>.GetRawInstance();
            if (!manager) return;
            try
            {
                _was = Enabled(manager);
                SetEnabled(manager, false);
            }
            catch (MissingFieldException e) { Lack(e); }
        }

        internal static void Back()
        {
            var was = _was;
            _was = null;
            Taken = 0;
            var manager = UnitySingleton<TrafficManager>.GetRawInstance();
            if (!was.HasValue || !manager) return;
            try { SetEnabled(manager, was.Value); }
            catch (MissingFieldException e) { Lack(e); }
        }

        /// <summary>Once a second: cars under the water go.</summary>
        internal static void Look()
        {
            var vehicles = UnitySingleton<VehicleManager>.GetRawInstance();
            var traffic = UnitySingleton<TrafficManager>.GetRawInstance();
            if (!vehicles || !traffic) return;
            foreach (var car in ModInterop.Items<PlayerVehicle>(vehicles.GetVehicles()))
            {
                if (!car || !car.gameObject.activeInHierarchy) continue;
                var at = car.transform.position;
                double depth = Weather.ModSea.Depth(at.x, at.z);
                if (depth <= WetRules.CarWet || Weather.ModSea.Dry?.Invoke(at) == true) continue;
                var driver = Candidates.TrafficDriver(car);
                if (!driver || Candidates.Occupied(car) || ObjectCatch.Holding(car) || TrafficCare.Has(car)) continue;
                if (!WetRules.Recycle(depth, depth <= WetRules.CarDeep && Townsfolk.Seen(at, SeenTo))) continue;
                // A floating one stays while it is in sight.
                if (Floaters.Has(car) && Townsfolk.Seen(at, SeenTo)) continue;
                traffic.MakeAvaliable(driver);
                Taken++;
            }
        }

        /// <summary>How many floated ones may still lie about.</summary>
        internal static int Wrecks => Carried.Count;

        internal static void Floated(PlayerVehicle car)
        {
            if (car && !Carried.Exists(w => w.Car == car)) Carried.Add(new Wreck { Car = car });
        }

        internal static void Forget() => Carried.Clear();

        /// <summary>Twice a second: those that are a wreck no more leave the list, the others are looked at.</summary>
        internal static void LookWrecks()
        {
            for (int i = Carried.Count - 1; i >= 0; i--)
            {
                var one = Carried[i];
                var car = one.Car;
                if (!car || !car.gameObject.activeInHierarchy || Candidates.Occupied(car) || !Candidates.TrafficDriver(car)
                    || TrafficCare.Has(car) || Drive(car))
                {
                    Carried.RemoveAt(i);
                    continue;
                }
                var at = car.transform.position;
                var rules = Mess.Rules(at.y);
                MessRules.Looked(ref one.ClearFor, ref one.ClearAt, Time.fixedTime, !ObjectCatch.Holding(car) && Clear(at, rules.Near));
            }
        }

        /// <summary>The clean-up's turn: one goes back into the game's pool.</summary>
        internal static bool CleanOne()
        {
            foreach (var one in Carried)
            {
                if (!Takeable(one)) continue;
                var at = one.Car.transform.position;
                var rules = Mess.Rules(at.y);
                if (!MessRules.Ready(rules, one.ClearFor) || !Clear(at, rules.Near)) continue;
                Take(one);
                return true;
            }
            return false;
        }

        /// <summary>"Stop all": those nobody sees go, or all of them.</summary>
        internal static void Sweep(bool all)
        {
            for (int i = Carried.Count - 1; i >= 0; i--)
                if (Takeable(Carried[i]) && (all || Clear(Carried[i].Car.transform.position, 0f))) Take(Carried[i]);
        }

        private static bool Takeable(Wreck one) =>
            one.Car && one.Car.gameObject.activeInHierarchy && !Candidates.Occupied(one.Car) && Candidates.TrafficDriver(one.Car)
            && !TrafficCare.Has(one.Car) && !ObjectCatch.Holding(one.Car) && !Drive(one.Car);

        private static void Take(Wreck one)
        {
            var traffic = UnitySingleton<TrafficManager>.GetRawInstance();
            var driver = Candidates.TrafficDriver(one.Car);
            if (!traffic || !driver) return;
            traffic.MakeAvaliable(driver);
            Carried.Remove(one);
            Taken++;
        }

        // Not one that our water still carries.
        private static bool Drive(PlayerVehicle car)
        {
            if (Floaters.Has(car)) return false;
            var body = car.GetComponent<Rigidbody>();
            return car.transform.up.y > Upright && body && body.velocity.magnitude > Drives;
        }

        private static bool Clear(Vector3 at, float near)
        {
            var (radius, tall) = MessRules.Size(MessKind.Wreck);
            return Views.Clear(at, radius, tall, near);
        }

        private static void Lack(Exception e)
        {
            _noField = true;
            Plugin.Write.LogWarning("high water: new traffic can't be held off on this game version: " + e.Message);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Enabled(TrafficManager manager) => manager.bTrafficEnabled;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetEnabled(TrafficManager manager, bool enabled) => manager.bTrafficEnabled = enabled;
    }
}
