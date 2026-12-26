using System;

namespace Disasters.Water
{
    /// <summary>Where a player can come back to life while water stands high: the bus stops over it. Without the game.</summary>
    internal static class SafeGround
    {
        /// <summary>The highest the water will still get, without <see cref="Over"/>; NaN while there is no high water.</summary>
        internal static double Need = double.NaN;

        /// <summary>A stop has to be this far over the highest the water will get.</summary>
        internal const double Over = 3;

        /// <summary>A stop this much higher counts as this many metres farther: nobody is put on the mountain's top to stay dry.</summary>
        private const double Steep = 2;

        internal readonly struct Stop
        {
            internal readonly double X, Y, Z;
            internal Stop(double x, double y, double z) { X = x; Y = y; Z = z; }
        }

        /// <summary>All 29 of the island's stops in game 1.2, lowest first.</summary>
        internal static readonly Stop[] Stops =
        {
            new Stop(977.3, 7.0, 131.2),
            new Stop(1330.8, 7.5, 601.3),
            new Stop(-819.1, 7.9, -473.5),
            new Stop(819.9, 9.2, -227.3),
            new Stop(555.3, 12.2, -1194.7),
            new Stop(416.4, 15.5, -1055.5),
            new Stop(375.5, 21.1, 202.7),
            new Stop(267.5, 28.6, 144.2),
            new Stop(698.7, 38.7, -927.8),
            new Stop(-148.4, 38.9, -31.4),
            new Stop(265.9, 39.6, -314.7),
            new Stop(-434.4, 39.7, -345.1),
            new Stop(-443.5, 39.8, -380.4),
            new Stop(-437.8, 39.8, -380.4),
            new Stop(157.3, 40.1, -19.7),
            new Stop(517.5, 40.9, -17.1),
            new Stop(945.2, 46.5, 656.6),
            new Stop(-404.9, 48.4, 77.0),
            new Stop(-497.9, 52.5, -109.8),
            new Stop(-1072.3, 56.7, 387.9),
            new Stop(-1121.4, 66.3, 192.5),
            new Stop(-503.2, 66.9, -36.7),
            new Stop(-835.7, 80.3, 492.7),
            new Stop(1080.7, 86.7, -1071.9),
            new Stop(-999.9, 88.2, 1104.7),
            new Stop(-710.0, 121.2, 723.2),
            new Stop(-198.8, 129.8, 994.4),
            new Stop(-321.9, 228.9, 764.7),
            new Stop(-1.1, 247.3, 753.8),
        };

        /// <summary>The stop to use instead of the game's respawn point: the nearest that is high enough, the lower one before the higher. -1 to
        /// keep the game's point: it is high enough itself, or no stop is.</summary>
        /// <param name="high">The highest the water will get from now.</param>
        internal static int Choose(double x, double y, double z, double high)
        {
            double floor = high + Over;
            if (y >= floor) return -1;
            int best = -1;
            double nearest = double.MaxValue;
            for (int i = 0; i < Stops.Length; i++)
            {
                if (!(Stops[i].Y > floor)) continue;
                double dx = Stops[i].X - x, dz = Stops[i].Z - z, away = Math.Sqrt(dx * dx + dz * dz) + Steep * (Stops[i].Y - floor);
                if (away < nearest) { nearest = away; best = i; }
            }
            return best;
        }
    }
}
