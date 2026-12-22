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
            double reference = super ? 135 : 90;
            double near = 1 / (1 + Math.Max(0, distance - 0.5 * height) / reference);
            double size = Math.Max(0.77, Math.Min(1, Math.Pow(Math.Max(0, height) / 70, 0.25)));
            return wind * size * near;
        }
    }
}
