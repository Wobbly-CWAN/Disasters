using System;

namespace Disasters
{
    internal sealed partial class TornadoSound
    {
        private static readonly double[] RumbleAt = { 0, 250, 500, 1000, 1500, 2500, 4000 };
        private static readonly double[] RumbleLevels = { 1, 1, 0.97, 0.88, 0.76, 0.45, 0 };
        private const double SmallRumble = 0.65;

        /// <summary>The level, 0 to 1, of the mod's own low rumble under the wind events. It falls slower than they do, so
        /// it is what one hears first from far away, and a 78 m one has two thirds of a 440 m super's. In a gust it gives
        /// way, as the events' own peaks need the room.</summary>
        internal static double RumbleGain(double distance, double height, double wind, double gust)
        {
            double tall = Math.Log(Math.Max(20, height) / SmallHeight) / Math.Log(HugeHeight / SmallHeight);
            double size = LifeCurve.Lerp(SmallRumble, 1, Math.Max(-0.4, Math.Min(1, tall)));
            double d = Math.Max(0, distance) / Math.Max(0.01, Tuning.Hearing);
            int i = 0;
            while (i < RumbleAt.Length - 2 && d > RumbleAt[i + 1]) i++;
            double far = LifeCurve.Lerp(RumbleLevels[i], RumbleLevels[i + 1], Math.Min(1, (d - RumbleAt[i]) / (RumbleAt[i + 1] - RumbleAt[i])));
            return Math.Min(1, wind) * size * far * (1 - 0.6 * Math.Min(1, gust));
        }
    }
}
