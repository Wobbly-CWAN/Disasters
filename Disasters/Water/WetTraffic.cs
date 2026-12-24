using System;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Water
{
    /// <summary>Traffic in high water: no new cars in a covered city, and the ones under water go back into the game's pool.
    /// </summary>
    internal static class WetTraffic
    {
        private const float SeenTo = 400f;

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
