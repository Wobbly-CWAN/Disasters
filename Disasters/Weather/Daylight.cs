using System;
using ModdingToolkit;

namespace Disasters.Weather
{
    internal static class Daylight
    {
        /// <summary>0 by day to 1 at night, blended over dusk and dawn. 0 is 6:00, 90 noon, 270 midnight.</summary>
        internal static float NightShare()
        {
            float t = ModTime.TimeOfDay;
            if (t < 90) t += 360;
            return (float)(S(165, 195, t) * (1 - S(345, 375, t)));
        }

        /// <summary>Smoothstep from a to b.</summary>
        private static double S(double a, double b, double x)
        {
            double t = Math.Max(0, Math.Min(1, (x - a) / (b - a)));
            return t * t * (3 - 2 * t);
        }
    }
}
