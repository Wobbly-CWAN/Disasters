using System;

namespace Disasters.Weather
{
    /// <summary>Where the sea stands, without the game: the one place for its level. A flood will raise it.</summary>
    internal static partial class Sea
    {
        /// <summary>The game's sea level.</summary>
        internal const double Flat = 6.5;

        /// <summary>The sea's level now, waves aside.</summary>
        internal static double Level { get; private set; } = Flat;

        internal static void SetLevel(double y) => Level = y;

        /// <summary>The water's height at a place and time, waves and all: what the boats ride.</summary>
        internal static double Surface(double x, double z, double t) => Level + WaveField.Height(x, z, t);

        /// <summary>Metres of water, a raised sea included; 0 on land, as the map has no land heights.</summary>
        internal static double Depth(double x, double z)
        {
            double depth = SeaDepth.At(x, z);
            return depth > 0 ? Math.Max(0, depth + Level - Flat) : 0;
        }

        /// <summary>The water anyone meets: the game's flat sea until ours is high enough to hold boats.</summary>
        internal static double Met(double x, double z, double t, bool waves) => waves ? Surface(x, z, t) : Level;
    }
}
