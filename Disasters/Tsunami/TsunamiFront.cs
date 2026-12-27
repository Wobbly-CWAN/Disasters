using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Tsunami
{
    /// <summary>The front knocks a player it reaches off their feet, once for each tsunami. The sweeping and the floating are
    /// the sea's own.</summary>
    internal static class TsunamiFront
    {
        /// <summary>The front is where the surface rises faster than this, metres a second, over water this deep, and it
        /// reaches a player whose hip is no higher over it than this.</summary>
        private const double Rises = 2, Deep = 0.8, Reach = 0.5;

        private struct Seen
        {
            internal Vector3 At;
            internal double Level;
            internal float Time;
        }

        private static readonly Dictionary<uint, Seen> Last = new Dictionary<uint, Seen>();
        private static readonly HashSet<uint> Knocked = new HashSet<uint>();

        /// <summary>For the self-test: how many knockouts were asked for since the last tsunami began.</summary>
        internal static int Count => Knocked.Count;

        /// <summary>For the self-test.</summary>
        internal static bool Reached(uint id) => Knocked.Contains(id);

        internal static void Clear()
        {
            Last.Clear();
            Knocked.Clear();
        }

        /// <summary>Each physics step while a surge is live, after its time is set.</summary>
        internal static void Step()
        {
            foreach (var player in Net.LocalPlayers)
            {
                uint id = player.NetworkId;
                if (Knocked.Contains(id)) continue;
                var controller = ModInterop.As<PlayerController>(player.GameController);
                var character = controller != null ? controller.GetPlayerCharacter() : null;
                var hip = character ? character.GetHipRigidbody() : null;
                var ragdoll = character ? character.GetRagdollController() : null;
                if (!hip || !ragdoll) { Last.Remove(id); continue; }
                var at = hip.position;
                // The rise at one place, so that walking down a slope of water is none.
                bool rising = Last.TryGetValue(id, out var last) && Time.fixedTime > last.Time
                              && (Weather.ModSea.LevelAt(last.At.x, last.At.z) - last.Level) / (Time.fixedTime - last.Time) > Rises;
                double level = Weather.ModSea.LevelAt(at.x, at.z);
                Last[id] = new Seen { At = at, Level = level, Time = Time.fixedTime };
                if (!rising || at.y >= level + Reach || Weather.ModSea.Water(at.x, at.z) <= Deep) continue;
                if (player.IsSeated == true || player.IsDead == true || player.InCutscene == true
                    || Weather.ModSea.Dry?.Invoke(at) == true) continue;
                Knocked.Add(id);
                // Where the game refuses it, the water still sweeps them.
                ragdoll.Knockout();
                Plugin.Write.LogInfo($"the tsunami's front reached player {id} at y {at.y:F1}, water at {level:F1}" +
                    (ragdoll.IsKnockedout() ? "" : "; the knockout was refused"));
            }
        }
    }
}
