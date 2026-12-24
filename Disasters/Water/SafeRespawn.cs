using System;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Water
{
    /// <summary>Nobody comes back to life, or joins, under water or where it is still to rise: a bus stop high enough instead
    /// of the game's point (<see cref="SafeGround"/>).</summary>
    internal static class SafeRespawn
    {
        private const float Near = 5f, Up = 0.5f;

        // Our own points, where a stop of the table has no live one.
        private static readonly PlayerCharacterSpawnPoint[] Own = new PlayerCharacterSpawnPoint[SafeGround.Stops.Length];

        /// <summary>For the self-test: the stop of the last one moved, -1 before the first.</summary>
        internal static int Last { get; private set; } = -1;

        private static bool _told;

        internal static void Patch(PatchGroup g)
        {
            g.Patch(g.Method(typeof(FreemodeGamemode), "GetPlayerRespawnPoint", typeof(PlayerController)),
                    postfix: new HarmonyMethod(typeof(SafeRespawn), nameof(Respawn)));
            g.Patch(g.Method(typeof(FreemodeGamemode), "GetPlayerSpawnPoint", typeof(PlayerController)),
                    postfix: new HarmonyMethod(typeof(SafeRespawn), nameof(Spawn)));
        }

        internal static void Clear()
        {
            SafeGround.Need = double.NaN;
            Last = -1;
            _told = false;
            for (int i = 0; i < Own.Length; i++)
            {
                if (Own[i]) Object.Destroy(Own[i].gameObject);
                Own[i] = null;
            }
        }

        private static void Respawn(PlayerController __0, ref PlayerCharacterSpawnPoint __result) =>
            Check("GetPlayerRespawnPoint", __0, ref __result);

        private static void Spawn(PlayerController __0, ref PlayerCharacterSpawnPoint __result) =>
            Check("GetPlayerSpawnPoint", __0, ref __result);

        private static void Check(string name, PlayerController controller, ref PlayerCharacterSpawnPoint result)
        {
            if (!Fired.On) return;
            try
            {
                Fired.Hook(name);
                if (double.IsNaN(SafeGround.Need)) return;
                Vector3 at;
                // The game's own `transform` of a spawn point hides Unity's and is null until this is first asked.
                if (result) at = result.GetSpawnTransform().position;
                else
                {
                    var character = controller ? controller.GetPlayerCharacter() : null;
                    if (!character) return;
                    at = character.GetPlayerPosition();
                }
                int stop = SafeGround.Choose(at.x, at.y, at.z, SafeGround.Need);
                if (stop < 0) return;
                var point = At(stop);
                if (!point) return;
                // All of the text before the point is handed over: a fault leaves the game's own.
                var to = point.GetSpawnTransform().position;
                result = point;
                Last = stop;
                Plugin.Write.LogInfo($"high water: a player goes to the bus stop at {to.ToString("F0")}");
            }
            // The worst case is the game's own point, as without us: no reason to end the flood.
            catch (Exception e)
            {
                if (!_told) Plugin.Write.LogError($"high water: a safe place to come back to: {e}; the game's own is used");
                _told = true;
            }
        }

        private static PlayerCharacterSpawnPoint At(int stop)
        {
            var place = SafeGround.Stops[stop];
            var want = new Vector3((float)place.X, (float)place.Y, (float)place.Z);
            foreach (var live in Object.FindObjectsOfType<BusStop>())
            {
                if ((live.transform.position - want).magnitude > Near) continue;
                var its = live.GetSpawnPoint();
                if (its) return its;
            }
            if (Own[stop]) return Own[stop];
            var made = new GameObject("Disasters safe ground");
            made.transform.position = want + Vector3.up * Up;
            return Own[stop] = made.AddComponent<PlayerCharacterSpawnPoint>();
        }
    }
}
