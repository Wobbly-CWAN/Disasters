using System;

namespace Disasters
{
    internal sealed partial class TornadoSound
    {
        /// <summary>How loud one tornado's wind is for a listener this far from its axis, 0 to 1, before what the listener
        /// and the other tornados add. The distance curve is ours: the events' own attenuation is flattened.</summary>
        /// <param name="distance">Horizontal, in metres.</param>
        /// <param name="height">The tornado's height now, in metres.</param>
        /// <param name="wind">Its life's wind volume, 0 to 1.</param>
        internal static double Gain(double distance, double height, double wind, bool super)
        {
            double reference = (super ? 600 : 220) * Tuning.Hearing;
            double near = 1 / (1 + Math.Max(0, distance - 0.5 * height) / reference);
            double size = Math.Max(0.77, Math.Min(1, Math.Pow(Math.Max(0, height) / 70, 0.25)));
            return wind * size * near;
        }

        /// <summary>Times the pitch: a low rumble far off, sharper as it comes near.</summary>
        internal static double FarPitch(double distance, double height) =>
            LifeCurve.Lerp(1, 0.72, LifeCurve.S(1.5 * height, 1.5 * height + 500, distance));

        /// <summary>The gusts' share of the wind: that hiss doesn't carry as far as the roar.</summary>
        internal static double Hiss(double distance, double height) =>
            LifeCurve.Lerp(1, 0.25, LifeCurve.S(height, height + 350, distance));

        /// <summary>What a gust (0 to 1) does to the level and the pitch: the wind drops between gusts, since louder than
        /// full clips.</summary>
        internal static double GustLevel(double gust) => 0.72 + 0.28 * gust;
        internal static double GustPitch(double gust) => 1 + 0.08 * gust;
    }
}
