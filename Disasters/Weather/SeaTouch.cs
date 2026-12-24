using System.Collections.Generic;
using UnityEngine;
#if NET6_0_OR_GREATER
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#endif

namespace Disasters.Weather
{
    /// <summary>The weather's one physics query that fills an array of ours. On Game Pass an array of ours is copied on the way
    /// into the game and never copied back, so the game gets one of its own, kept, and what it found is copied out here. Main
    /// thread only. Only the first <c>count</c> entries are the answer.</summary>
    internal static class SeaTouch
    {
#if NET6_0_OR_GREATER
        private static readonly Dictionary<int, Il2CppReferenceArray<Collider>> Colliders = new Dictionary<int, Il2CppReferenceArray<Collider>>();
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
    }
}
