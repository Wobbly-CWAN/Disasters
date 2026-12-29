using System;
using System.Runtime.CompilerServices;
using HawkNetworking;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>The one place that makes and removes network things for the goo; the host's (plan-goo-23 2.2).</summary>
    internal static class Spawned
    {
        /// <summary>False once spawning failed.</summary>
        internal static bool Usable = true;

        /// <summary>Marked as replaced: the game never swaps it, and removes it when its chunk unloads.
        /// <paramref name="done"/> gets null when nothing was made.</summary>
        internal static bool Make(string guid, Vector3 at, Quaternion turn, Action<GameObject> done)
        {
            if (!Usable) return false;
            try
            {
                Spawn(guid, at, turn, done);
                return true;
            }
            catch (Exception e)
            {
                Usable = false;
                Plugin.Write.LogWarning("the goo's mops can't be made: " + e);
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Spawn(string guid, Vector3 at, Quaternion turn, Action<GameObject> done)
        {
            var method = ModInterop.Method(typeof(NetworkPrefab), nameof(NetworkPrefab.SpawnNetworkPrefab), typeof(string));
            ModInterop.Call(method, null, guid, (Action<HawkNetworkBehaviour>)(made => done(made ? made.gameObject : null)),
                            (Vector3?)at, (Quaternion?)turn, null, true, false, false, true);
        }

        internal static void Remove(GameObject thing)
        {
            try { Destroy(thing); }
            catch (Exception e) { Plugin.Write.LogWarning("a goo mop stays: " + e.Message); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Destroy(GameObject thing)
        {
            var behaviour = thing.GetComponent<HawkNetworkBehaviour>();
            if (behaviour && behaviour.networkObject != null) behaviour.networkObject.Destroy();
        }
    }
}
