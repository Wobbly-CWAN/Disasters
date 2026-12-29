using System;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>Hears a hose's water on a puddle.</summary>
    internal sealed class PuddleHit : MonoBehaviour
    {
#if NET6_0_OR_GREATER
        public PuddleHit(IntPtr pointer) : base(pointer) { }
#endif
        internal float WetAt = float.NegativeInfinity;
        internal GameObject From;

        private void OnParticleCollision(GameObject other)
        {
            try
            {
                foreach (var one in other.GetComponentsInParent<MonoBehaviour>(true))
                {
                    var water = ModInterop.As<IWaterDamage>(one);
                    if (water == null || !water.IsActualWater()) continue;
                    WetAt = Time.time;
                    From = other;
                    return;
                }
            }
            catch (Exception) { }
        }
    }
}
