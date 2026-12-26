using System;
using System.Collections.Generic;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Water
{
    /// <summary>A raised sea lies over ponds and pools, and the game knows one water at a time: whichever a thing left last,
    /// it has none. While the sea is up a thing gets back the one it is still in.</summary>
    internal static class OneWater
    {
        private sealed class State
        {
            internal Component Thing;
            internal global::Water Pond, Sea;
            internal Collider PondHit, SeaHit;
        }

        private const int Crowd = 256;
        // Swept at this many: twice what the last sweep left, or a crowd that is all alive is swept for every new thing.
        private static int _sweepAt = Crowd;
        private static readonly Dictionary<int, State> States = new Dictionary<int, State>();
        private static readonly List<int> Gone = new List<int>();
        // Our own calls come back in through the same hooks.
        private static bool _ours;

        internal static void Patch(PatchGroup g)
        {
            void Hook(Type type, string method, string mine) =>
                g.Patch(g.Method(type, method, typeof(global::Water), typeof(Collider)), postfix: new HarmonyMethod(typeof(OneWater), mine));
            Hook(typeof(PlayerCharacterMovement), "OnEnteredWater", nameof(PlayerIn));
            Hook(typeof(PlayerCharacterMovement), "OnExitedWater", nameof(PlayerOut));
            Hook(typeof(PlayerVehicleMovement), "OnEnteredWater", nameof(CarIn));
            Hook(typeof(PlayerVehicleMovement), "OnExitedWater", nameof(CarOut));
            Hook(typeof(DynamicObject), "OnEnteredWater", nameof(LooseIn));
            Hook(typeof(DynamicObject), "OnExitedWater", nameof(LooseOut));
        }

        /// <summary>Who stands in a pond or pool as the high water begins entered it before the hooks were there.</summary>
        internal static void Begin()
        {
            foreach (var player in Object.FindObjectsOfType<PlayerCharacterMovement>())
                Standing(player, player.water, player.GetComponentInParent<PlayerCharacter>());
            foreach (var car in Object.FindObjectsOfType<PlayerVehicleMovement>())
                Standing(car, car.water, car.GetComponentInParent<PlayerVehicle>());
        }

        private static void Standing(Component thing, global::Water water, Component whole)
        {
            if (!water || !whole || Weather.ModSea.IsTile(water)) return;
            foreach (var hit in whole.GetComponentsInChildren<Collider>())
            {
                if (hit.isTrigger) continue;
                var state = Of(thing);
                state.Pond = water;
                state.PondHit = hit;
                return;
            }
        }

        internal static void Clear()
        {
            States.Clear();
            _sweepAt = Crowd;
            _ours = false;
        }

        private static void PlayerIn(PlayerCharacterMovement __instance, global::Water __0, Collider __1) =>
            Entered("player OnEnteredWater", __instance, __0, __1, (water, hit) => __instance.OnEnteredWater(water, hit));

        private static void PlayerOut(PlayerCharacterMovement __instance, global::Water __0, Collider __1) =>
            Exited("player OnExitedWater", __instance, __0, (water, hit) => __instance.OnEnteredWater(water, hit));

        private static void CarIn(PlayerVehicleMovement __instance, global::Water __0, Collider __1) =>
            Entered("car OnEnteredWater", __instance, __0, __1, (water, hit) => __instance.OnEnteredWater(water, hit));

        private static void CarOut(PlayerVehicleMovement __instance, global::Water __0, Collider __1) =>
            Exited("car OnExitedWater", __instance, __0, (water, hit) => __instance.OnEnteredWater(water, hit));

        private static void LooseIn(DynamicObject __instance, global::Water __0, Collider __1) =>
            Entered("loose OnEnteredWater", __instance, __0, __1, (water, hit) => __instance.OnEnteredWater(water, hit));

        private static void LooseOut(DynamicObject __instance, global::Water __0, Collider __1) =>
            Exited("loose OnExitedWater", __instance, __0, (water, hit) => __instance.OnEnteredWater(water, hit));

        // In the sea is the sea tile's own enter and exit, never worked out from heights.
        private static void Entered(string name, Component thing, global::Water water, Collider hit, Action<global::Water, Collider> again)
        {
            if (!Fired.On) return;
            try
            {
                Fired.Hook(name);
                if (_ours || !Weather.ModSea.Raised || !water) return;
                var state = Of(thing);
                if (Weather.ModSea.IsTile(water))
                {
                    state.Sea = water;
                    state.SeaHit = hit;
                    return;
                }
                state.Pond = water;
                state.PondHit = hit;
                if (state.Sea && water.transform.position.y < Weather.ModSea.Level) Hand(again, state.Sea, state.SeaHit);
            }
            catch (Exception e) { Fired.Failed(e); }
        }

        private static void Exited(string name, Component thing, global::Water water, Action<global::Water, Collider> enter)
        {
            if (!Fired.On) return;
            try
            {
                Fired.Hook(name);
                if (_ours || !Weather.ModSea.Raised || !water) return;
                var state = Of(thing);
                if (Weather.ModSea.IsTile(water))
                {
                    if (state.Sea != water) return;
                    // It fell past: the pond it is still in.
                    state.Sea = null;
                    if (state.Pond) Hand(enter, state.Pond, state.PondHit);
                    return;
                }
                if (state.Pond == water) state.Pond = null;
                if (state.Sea) Hand(enter, state.Sea, state.SeaHit);
            }
            catch (Exception e) { Fired.Failed(e); }
        }

        private static void Hand(Action<global::Water, Collider> enter, global::Water water, Collider hit)
        {
            if (!hit) return;
            _ours = true;
            try { enter(water, hit); }
            finally { _ours = false; }
        }

        private static State Of(Component thing)
        {
            int id = thing.GetInstanceID();
            if (States.TryGetValue(id, out var state) && state.Thing) return state;
            if (States.Count >= _sweepAt)
            {
                foreach (var pair in States)
                    if (!pair.Value.Thing) Gone.Add(pair.Key);
                foreach (int gone in Gone) States.Remove(gone);
                Gone.Clear();
                _sweepAt = Math.Max(Crowd, States.Count * 2);
            }
            return States[id] = new State { Thing = thing };
        }
    }
}
