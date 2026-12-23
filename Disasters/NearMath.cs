using System;

namespace Disasters
{
    /// <summary>The numbers for what a player near a tornado sees and feels. Metres.</summary>
    internal static class NearMath
    {
        internal const double PushEaseSeconds = 2, CloseEaseSeconds = 1;
        internal const double ShakeFrom = 0.3, ShakeSeconds = 1.2, ShakeBuildUp = 0.3, ShakeEvery = 1;
        internal const float VolumeWeight = 0.6f, VolumeWeightOld = 0.3f;

        /// <summary>Where the near fog ends: far enough that the tornado isn't one flat shape in it.</summary>
        internal static double NearFogEnd(double distance, bool super) => Math.Max(70, (super ? 2.5 : 2.0) * distance);

        /// <summary>Where the fog ends for a player this far from the nearest tornado, so that it shows.</summary>
        internal static double PushedFogEnd(double gameEnd, double distance, bool super) =>
            Math.Max(gameEnd, Math.Min(distance + (super ? 180 : 120), super ? 600 : 450));

        /// <summary>0 far away, up to the tornado's power inside its pull radius.</summary>
        internal static double Closeness(double distance, double pullRadius, double power, bool super)
        {
            if (pullRadius <= 0 || power <= 0) return 0;
            double near = 1 - (distance - pullRadius) / ((super ? 1.5 : 2) * pullRadius);
            return Math.Max(0, Math.Min(1, near)) * power;
        }

        /// <summary>The camera shake's strength; 0 for none.</summary>
        internal static double Shake(double closeness, bool super) =>
            closeness > ShakeFrom ? (super ? 0.18 : 0.12) * closeness : 0;
    }
}
