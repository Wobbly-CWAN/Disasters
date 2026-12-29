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
                Plugin.Write.LogWarning("the goo's mops and trucks can't be made: " + e);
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
            // The game took it already, with its chunk.
            if (!thing) return;
            try { Destroy(thing); }
            catch (Exception e) { Plugin.Write.LogWarning($"a goo thing stays: {e.GetType().Name} {e.Message}"); }
        }

        /// <summary>Whether a camera within 250 m has any of it in view.</summary>
        internal static bool Seen(GameObject thing)
        {
            foreach (var view in ModCameras.All)
            {
                var camera = view.Camera;
                if (!camera || Vector3.Distance(camera.transform.position, thing.transform.position) > 250f) continue;
                var planes = GeometryUtility.CalculateFrustumPlanes(camera);
                foreach (var renderer in thing.GetComponentsInChildren<Renderer>())
                    if (GeometryUtility.TestPlanesAABB(planes, renderer.bounds)) return true;
            }
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Destroy(GameObject thing)
        {
            var behaviour = thing.GetComponent<HawkNetworkBehaviour>();
            if (behaviour && behaviour.networkObject != null) behaviour.networkObject.Destroy();
        }
    }
}
