using System;

namespace Disasters.Goo
{
    /// <summary>The green fog's numbers (plan-goo-17 2.1). Pure.</summary>
    internal static class FogRules
    {
        private const double Hint = 0.30, Reach = 500, Floor = 600;
        /// <summary>The share of green in the fog's colour and of its end lost, at the plant at full strength. Run fog1 had
        /// 0.45 and 0.35 with a tenth of it in the city: "off" and "strong" looked the same.</summary>
        internal const double Tint = 0.8, Thicken = 0.45;
        // The goo's hue.
        private const float GreenR = 0.36f, GreenG = 0.95f, GreenB = 0.22f;

        /// <summary>0..1 over the leak: 0.25 by the blow, 1 by 20 s after it, less as the clean-up goes; 0 when stopped before
        /// the blow.</summary>
        internal static double Strength(double age, double blow, double stoppedAt, double lying)
        {
            if (stoppedAt < blow) return 0;
            double s = age < blow ? 0.25 * LifeCurve.S(0, blow, age) : 0.25 + 0.75 * LifeCurve.S(blow, blow + 20, age);
            return s * Math.Pow(Math.Max(0, Math.Min(1, lying)), 0.7);
        }

        /// <summary>1 at the plant, <see cref="Hint"/> far off.</summary>
        internal static double Place(double metresFromPlant) => Hint + (1 - Hint) * Math.Exp(-Math.Pow(Math.Max(0, metresFromPlant) / Reach, 1.5));

        /// <summary>The game's fog colour turned green by tint times weight, at its own brightness by day; a floor and a
        /// lift at night. No weight: the game's exactly.</summary>
        internal static void Colour(float r, float g, float b, double weight, double tint, double night, out float or, out float og, out float ob)
        {
            double t = tint * weight;
            if (t <= 0)
            {
                or = r;
                og = g;
                ob = b;
                return;
            }
            double lum = 0.2126 * r + 0.7152 * g + 0.0722 * b;
            double l = Math.Max(lum, 0.08 * night) * (1 + 0.5 * night);
            double k = l / (0.2126 * GreenR + 0.7152 * GreenG + 0.0722 * GreenB);
            or = Mix(r, k * GreenR, t);
            og = Mix(g, k * GreenG, t);
            ob = Mix(b, k * GreenB, t);
        }

        private static float Mix(float from, double to, double t) => (float)Math.Max(0, Math.Min(1, from + (to - from) * t));

        /// <summary>The fog's end, shorter by thicken times weight, never under <see cref="Floor"/> by our doing; the game's
        /// own when another pushed it or it is under the floor already.</summary>
        internal static double End(double game, double weight, double thicken, bool pushed) =>
            pushed || game < Floor ? game : Math.Min(game, Math.Max(Floor, game * (1 - thicken * weight)));
    }
}
