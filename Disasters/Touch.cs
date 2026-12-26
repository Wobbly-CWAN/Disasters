using System.Collections.Generic;
using UnityEngine;
#if NET6_0_OR_GREATER
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#endif

namespace Disasters
{
    /// <summary>The physics queries that fill an array of ours. On Game Pass an array of ours is copied on the way into the game
    /// and never copied back, so the game gets one of its own, kept, and what it found is copied out here. Main thread only.
    /// Only the first <c>count</c> entries are the answer.</summary>
    internal static class Touch
    {
#if NET6_0_OR_GREATER
        private static readonly Dictionary<int, Il2CppReferenceArray<Collider>> Colliders = new Dictionary<int, Il2CppReferenceArray<Collider>>();
        private static readonly Dictionary<int, Il2CppStructArray<RaycastHit>> Hits = new Dictionary<int, Il2CppStructArray<RaycastHit>>();
#endif

        internal static int Sphere(Vector3 at, float radius, Collider[] into, int mask, QueryTriggerInteraction triggers)
        {
#if NET6_0_OR_GREATER
            if (!Colliders.TryGetValue(into.Length, out var theirs)) Colliders[into.Length] = theirs = new Il2CppReferenceArray<Collider>(into.Length);
            int count = Physics.OverlapSphereNonAlloc(at, radius, theirs, mask, triggers);
            for (int i = 0; i < count; i++) into[i] = theirs[i];
            return count;
#else
            return Physics.OverlapSphereNonAlloc(at, radius, into, mask, triggers);
#endif
        }

        internal static int Ray(Vector3 from, Vector3 way, RaycastHit[] into, float far, int mask, QueryTriggerInteraction triggers)
        {
#if NET6_0_OR_GREATER
            if (!Hits.TryGetValue(into.Length, out var theirs)) Hits[into.Length] = theirs = new Il2CppStructArray<RaycastHit>(into.Length);
            int count = Physics.RaycastNonAlloc(from, way, theirs, far, mask, triggers);
            for (int i = 0; i < count; i++) into[i] = theirs[i];
            return count;
#else
            return Physics.RaycastNonAlloc(from, way, into, far, mask, triggers);
#endif
        }
    }
}
