using System;

namespace Disasters.Weather
{
    /// <summary>What another mod may ask about our sea, by reflection: neither needs the other.</summary>
    public static class SeaWaves
    {
        public static int Version => 1;

        /// <summary>We draw the sea this frame.</summary>
        public static bool Running { get; private set; }

        /// <summary>Dip to crest in metres, also when not <see cref="Running"/>.</summary>
        public static float Height => (float)Sea.Height;

        /// <summary><see cref="Running"/> changed. Main thread, outside rendering.</summary>
        public static event Action<bool> Changed;

        /// <summary>The surface's world y now, without the picture's chop of at most 0.37 m.</summary>
        public static float SurfaceAt(float x, float z) => (float)(Sea.Level + WaveField.Height(x, z, Sea.PictureTime));

        internal static void Set(bool running)
        {
            if (running == Running) return;
            Running = running;
            foreach (Action<bool> listener in Changed?.GetInvocationList() ?? Array.Empty<Delegate>())
                try { listener(running); }
                catch (Exception e) { Plugin.Write.LogWarning("waves: another mod's listener failed: " + e); }
        }
    }
}
