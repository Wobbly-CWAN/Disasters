using System;

namespace Disasters
{
    /// <summary>What counts as seeing a tornado: near enough to be made out through the fog, in the picture or just past its
    /// edge, and not behind a hill or a building. Someone it drags at sees it whichever way they look.</summary>
    internal static class Sight
    {
        /// <summary>Seconds nobody may have seen it before it dies: a quick look round doesn't end it.</summary>
        internal const double Delay = 8;
        /// <summary>Seconds between two looks, each at one tornado.</summary>
        internal const double Every = 0.1;
        /// <summary>The parts of it that are looked for, in heights.</summary>
        internal static readonly double[] Parts = { 0.3, 0.6, 0.95 };

        private const double Margin = 12 * Math.PI / 180, Clear = 0.9;
        // Terrain this far off may not be loaded, so rays miss it; the coarse map stands in, this much lower.
        private const double Loaded = 500, Coarse = 15, Between = 75;

        /// <param name="gameFog">Where the game's own fog ends.</param>
        internal static bool Near(double distance, double gameFog, bool super, double height, double tall = 0) =>
            distance < Clear * NearMath.PushedFogEnd(gameFog, distance, super, height, tall);

        /// <summary>Whether a point is in the picture, or within 12 degrees of its edge.</summary>
        /// <param name="x">Metres right, up and ahead of the camera.</param>
        /// <param name="wide">Half the picture's width and height, one metre ahead.</param>
        /// <param name="radius">Half the tornado's width there.</param>
        internal static bool InView(double x, double y, double z, double wide, double high, double radius)
        {
            double flat = Math.Sqrt(x * x + z * z), half = Math.Atan2(radius, flat);
            return Math.Abs(Math.Atan2(x, z)) - half <= Math.Atan(wide) + Margin
                   && Math.Abs(Math.Atan2(y, flat)) <= Math.Atan(high) + Margin;
        }

        /// <summary>Whether far-off land, by the coarse map, stands between an eye and a point.</summary>
        internal static bool Behind(double x, double y, double z, double toX, double toY, double toZ)
        {
            double d = Math.Sqrt((toX - x) * (toX - x) + (toZ - z) * (toZ - z));
            for (double at = Loaded; at < d - Between; at += Between)
            {
                double t = at / d;
                if (Island.Height(x + (toX - x) * t, z + (toZ - z) * t) - Coarse > y + (toY - y) * t) return true;
            }
            return false;
        }
    }
}
