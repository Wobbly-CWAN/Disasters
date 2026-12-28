using ModdingToolkit;
using NWH.DWP2.WaterData;
using NWH.DWP2.WaterObjects;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Weather
{
    /// <summary>Our water under something that floats, a boat or a loose thing: handed to its floats, kept there, taken back.</summary>
    internal static class SeaWater
    {
#if !NET6_0_OR_GREATER
        // One for all: it works the height out for every point asked.
        private static WaveWater _water;
#endif

        /// <summary>Water that isn't at the sea's level, a pond or a pool, and that the sea doesn't cover at
        /// <paramref name="at"/>: the sea's waves have no business there.</summary>
        internal static bool Elsewhere(WaterDataProvider water, Vector3 at) =>
            water && Sea.Elsewhere(water.transform.position.y, at.x, at.z, Sea.StepTime);

        /// <summary>Game Pass: one of its own for each thing, a flat water the holder moves to the surface every step.</summary>
        internal static WaterDataProvider Make()
        {
#if !NET6_0_OR_GREATER
            if (_water) return _water;
#endif
            var at = new GameObject("Disasters sea waves") { layer = LayerMask.NameToLayer("Water") };
            at.transform.position = new Vector3(0f, (float)Sea.Level, 0f);
#if NET6_0_OR_GREATER
            return ModInterop.AddComponent<FlatWaterDataProvider>(at);
#else
            return _water = at.AddComponent<WaveWater>();
#endif
        }

        internal static void Enter(WaterObject[] floats, WaterDataProvider water)
        {
            foreach (var part in floats)
                if (part) part.OnEnterWaterDataProvider(water);
        }

        /// <summary>The sea's own comes back whenever something leaves the water and falls in: ours goes last again.</summary>
        /// <param name="back">How many had another over ours.</param>
        /// <returns>False where a float is in some other water.</returns>
        internal static bool Keep(WaterObject[] floats, WaterDataProvider water, Vector3 at, out int back)
        {
            back = 0;
            foreach (var part in floats)
            {
                if (!part || !part.enabled || part.CurrentWaterDataProvider == water) continue;
                if (Elsewhere(part.CurrentWaterDataProvider, at)) return false;
                if (part.CurrentWaterDataProvider) back++;
                part.OnExitWaterDataProvider(water);
                part.OnEnterWaterDataProvider(water);
            }
            return true;
        }

        internal static void Exit(WaterObject[] floats, WaterDataProvider water)
        {
            foreach (var part in floats)
                if (part) part.OnExitWaterDataProvider(water);
        }

        /// <summary>After <see cref="Exit"/>: what was made for one thing goes with it.</summary>
        internal static void Free(WaterDataProvider water)
        {
#if NET6_0_OR_GREATER
            if (water) Object.Destroy(water.gameObject);
#endif
        }

        /// <summary>Steam's one water stays at the sea's level; in the physics step.</summary>
        internal static void Follow()
        {
#if !NET6_0_OR_GREATER
            if (_water && _water.transform.position.y != (float)Sea.Level)
                _water.transform.position = new Vector3(0f, (float)Sea.Level, 0f);
#endif
        }

        /// <summary>Steam's one water gone, once every float has dropped it.</summary>
        internal static void Drop()
        {
#if !NET6_0_OR_GREATER
            if (_water) Object.Destroy(_water.gameObject);
            _water = null;
#endif
        }
    }
}
