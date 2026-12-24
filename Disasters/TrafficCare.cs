using System;
using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>Looks after vehicles the tornado let go of: our hold comes off once they have settled, and traffic goes back
    /// to the road or, the game's own way, back into its pool.</summary>
    internal static class TrafficCare
    {
        private const float Still = 1f, StillFor = 2f, SettleAtMost = 15f, ReturnFor = 20f, FarFromRoad = 25f, Moved = 5f,
                            PlayersNear = 60f, RecycleAtMost = 60f, Upright = 0.5f;

        private enum Stage { Settling, Returning, Recycling }

        private sealed class Car
        {
            internal PlayerVehicle Vehicle;
            internal bool Traffic;
            internal Stage Stage;
            internal double Since, StillSince = -1;
            internal Vector3 From;
        }

        private static readonly Dictionary<int, Car> Cars = new Dictionary<int, Car>();
        private static readonly List<KeyValuePair<int, Car>> Work = new List<KeyValuePair<int, Car>>();

        internal static int Count => Cars.Count;
        internal static bool Has(PlayerVehicle vehicle) => Cars.ContainsKey(vehicle.GetInstanceID());
        internal static int Returned { get; private set; }
        internal static int Recycled { get; private set; }

        /// <param name="traffic">A traffic car the tornado pushed about.</param>
        internal static void Add(PlayerVehicle vehicle, bool traffic, double now)
        {
            if (vehicle) Cars[vehicle.GetInstanceID()] = new Car { Vehicle = vehicle, Traffic = traffic, Since = now };
        }

        /// <summary>It is caught again. True when it was traffic still waiting for its care.</summary>
        internal static bool Take(PlayerVehicle vehicle)
        {
            int id = vehicle.GetInstanceID();
            if (!Cars.TryGetValue(id, out var car)) return false;
            Cars.Remove(id);
            return car.Traffic;
        }

        internal static void Clear()
        {
            Cars.Clear();
            Returned = Recycled = 0;
        }

        internal static void Step(double now)
        {
            if (Cars.Count == 0) return;
            Work.Clear();
            Work.AddRange(Cars);
            foreach (var pair in Work)
            {
                try
                {
                    if (Care(pair.Key, pair.Value, now)) Cars.Remove(pair.Key);
                }
                catch (Exception e)
                {
                    Plugin.Write.LogError($"Gave up looking after a vehicle: {e}");
                    ObjectCatch.Unhold(pair.Key);
                    Cars.Remove(pair.Key);
                }
            }
        }

        // True when there is nothing more to do.
        private static bool Care(int id, Car car, double now)
        {
            var vehicle = car.Vehicle;
            if (!vehicle || !vehicle.gameObject.activeInHierarchy || Candidates.Occupied(vehicle))
            {
                ObjectCatch.Unhold(id);
                return true;
            }
            var at = vehicle.transform.position;
            if (car.Stage == Stage.Settling)
            {
                var body = vehicle.GetComponent<Rigidbody>();
                if (body && body.velocity.magnitude > Still) car.StillSince = -1;
                else if (car.StillSince < 0) car.StillSince = now;
                if (!(car.StillSince >= 0 && now - car.StillSince >= StillFor) && now - car.Since < SettleAtMost) return false;
                ObjectCatch.Unhold(id);
                var ai = car.Traffic ? Candidates.TrafficDriver(vehicle) : null;
                if (!ai) return true;
                var node = vehicle.transform.up.y > Upright ? Node(at) : null;
                car.Since = now;
                car.From = at;
                if (node)
                {
                    ai.SetTargetNode(node);
                    car.Stage = Stage.Returning;
                }
                else car.Stage = Stage.Recycling;
                return false;
            }

            var driver = Candidates.TrafficDriver(vehicle);
            if (!driver) return true;
            if (car.Stage == Stage.Returning)
            {
                if (now - car.Since < ReturnFor) return false;
                var node = Node(at);
                bool lost = !node || (Flat(node.GetPosition() - at) > FarFromRoad && Flat(at - car.From) < Moved);
                if (!lost && vehicle.transform.up.y > Upright)
                {
                    Returned++;
                    return true;
                }
                car.Stage = Stage.Recycling;
                car.Since = now;
                return false;
            }

            // Out of sight if it can be: nobody likes a car that vanishes in front of them.
            if (now - car.Since < RecycleAtMost && PlayerWithin(at, PlayersNear)) return false;
            UnitySingleton<TrafficManager>.Instance.MakeAvaliable(driver);
            Recycled++;
            return true;
        }

        private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        private static RoadNodeBase Node(Vector3 at) => UnitySingleton<TrafficManager>.Instance.GetClosestNode(at);

        private static bool PlayerWithin(Vector3 at, float distance)
        {
            var players = Net.Players;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i].Position;
                if (p.HasValue && Vector3.Distance(p.Value, at) < distance) return true;
            }
            return false;
        }
    }
}
