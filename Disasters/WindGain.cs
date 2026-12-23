using System;

namespace Disasters
{
    internal sealed partial class TornadoSound
    {
        // The level between gusts that gives, offline through the game's banks, about -18, -20, -21, -25, -31 and -37 LUFS
        // at 10, 100, 250, 500, 1000 and 1500 m for a 78 m tornado, and -16, -16, -17, -19, -23 and -28 for a 440 m one.
        // Don't raise the near ones: the loops' own peaks then clip in gusts.
        private static readonly double[] Distances = { 0, 100, 250, 500, 1000, 1500 };
        private static readonly double[] Small = { 0.68, 0.56, 0.53, 0.42, 0.295, 0.21 };
        private static readonly double[] Huge = { 0.82, 0.815, 0.81, 0.80, 0.74, 0.61 };
        private const double SmallHeight = 78, HugeHeight = 440;

        /// <summary>How loud one tornado's wind is between gusts for a listener this far from its axis, 0 to 1, before what
        /// the listener and the other tornados add. The distance curve is ours: the events' own attenuation is flattened.
        /// It goes by height, so a supertornado carries farther by being taller.</summary>
        /// <param name="distance">Horizontal, in metres.</param>
        /// <param name="height">The tornado's height now, in metres.</param>
        /// <param name="wind">Its life's wind volume, 0 to 1.</param>
        internal static double Gain(double distance, double height, double wind, bool super)
        {
            double d = Math.Max(0, distance) / Math.Max(0.01, Tuning.Hearing);
            double tall = Math.Max(0, Math.Min(1, Math.Log(Math.Max(1, height) / SmallHeight) / Math.Log(HugeHeight / SmallHeight)));
            double size = Math.Max(0.77, Math.Min(1, Math.Pow(Math.Max(0, height) / 70, 0.25)));
            return wind * size * LifeCurve.Lerp(At(Small, d), At(Huge, d), tall);
        }

        // Straight between the points, and past the last one halved with each doubling.
        private static double At(double[] levels, double d)
        {
            int last = Distances.Length - 1;
            if (d >= Distances[last]) return levels[last] * Distances[last] / d;
            int i = 0;
            while (d > Distances[i + 1]) i++;
            return LifeCurve.Lerp(levels[i], levels[i + 1], (d - Distances[i]) / (Distances[i + 1] - Distances[i]));
        }

        /// <summary>Times the pitch: a low rumble far off, sharper as it comes near.</summary>
        internal static double FarPitch(double distance, double height) =>
            LifeCurve.Lerp(1, 0.72, LifeCurve.S(1.5 * height, 1.5 * height + 500, distance));

        /// <summary>The gusts event's share of the wind. That hiss is gone far off: what is left there is the low roar, so
        /// it sounds distant and not only quiet.</summary>
        internal static double Hiss(double distance, double height) =>
            LifeCurve.Lerp(1, 0, LifeCurve.S(height, height + 350, distance));

        /// <summary>Times the level in a gust (0 to 1): 6 to 8 dB up at the peak of one nearby, about half that far off,
        /// where the air has smoothed it.</summary>
        internal static double GustLevel(double gust, double distance) =>
            1 + Math.Min(1, gust / Disasters.Gusts.Weakest) * (0.75 + 0.75 * gust) * LifeCurve.Lerp(1, 0.5, LifeCurve.S(200, 1000, distance));
        internal static double GustPitch(double gust) => 1 + 0.08 * gust;
    }
}
