using System;

namespace Disasters.Weather
{
    /// <summary>The height of the sea over its own level, for the boats and the picture alike.</summary>
    internal static class WaveField
    {
        private static volatile SeaShape _shape = new SeaShape(0, 1);

        /// <summary>The sea as it is now.</summary>
        internal static SeaShape Shape => _shape;

        /// <summary>A new shape only when the height moved over 1 cm or the wavelength changed.</summary>
        internal static void Set(double height, double wavelength)
        {
            var now = _shape;
            bool flat = height < 0.01 && now.Height > 0;
            if (flat || wavelength != now.Stretch || Math.Abs(height - now.Height) > 0.01) _shape = new SeaShape(height, wavelength);
        }

        /// <summary>The storm's part alone, metres over <see cref="Sea.LevelAt"/>.</summary>
        internal static double Height(double x, double z, double t)
        {
            var now = Sea.Surging;
            double level = now == null ? Sea.Level : now.LevelAt(x, z, t, Sea.Level);
            SeaDepth.Shore(x, z, level, out var place);
            double y = _shape.HeightAt(x, z, t, place);
            if (now != null) y *= now.Calm(x, z, t);
            return Stirs.Height(x, z, t, level, y);
        }

        /// <summary>For the small waves: less near the shore, where the trough never goes below 0.4 of the depth.</summary>
        /// <param name="open">How open to the sea the place is: see <see cref="SeaDepth.Open"/>.</param>
        internal static double Fade(double depth, double height, double open)
        {
            if (depth <= 0) return 0;
            return height <= 0.01 ? 1 : Math.Min(1, 0.8 * depth * open / height);
        }
    }
}
