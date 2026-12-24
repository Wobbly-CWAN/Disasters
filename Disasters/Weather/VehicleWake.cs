using System;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Disasters.Weather
{
    /// <summary>What it takes to work with a parked vehicle, and to see whether it is free or has someone in it.</summary>
    internal static class VehicleWake
    {
        // Game 0.9.6.5 has no such class, so it keeps every vehicle's colliders on. Kept out of line, so that only this
        // method fails to compile there.
        private static bool _wakes = true;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WakeColliders(PlayerVehicle vehicle)
        {
            var near = vehicle.GetComponentInChildren<VehicleSceneCollidersPerformance>();
            if (near) near.WakeUp();
        }

        /// <summary>Turns a vehicle's colliders on.</summary>
        internal static void WakeNear(PlayerVehicle vehicle)
        {
            if (_wakes)
            {
                try { WakeColliders(vehicle); }
                catch (TypeLoadException) { _wakes = false; }
                catch (MissingMethodException) { _wakes = false; }
            }
        }

        internal static bool Locked(PlayerVehicle vehicle) =>
            vehicle.IsLockedMovement() || vehicle.GetComponentsInChildren<Transform>(true).Any(c => c.name == "Movement Lock");

        internal static bool Occupied(PlayerVehicle vehicle)
        {
            var seats = vehicle.GetActionEnterExitInteract();
            return seats && seats.GetControllersInVehicleCount() > 0;
        }
    }
}
