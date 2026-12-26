using System;

namespace Disasters.Water
{
    /// <summary>When a vehicle that isn't made for water has no drive.</summary>
    internal sealed class StallRules
    {
        internal const double After = 0.3, Back = 0.5;
        private double _wet, _dry;

        internal bool Stalled { get; private set; }

        /// <summary>The water stands above the middle of its body, or it floats: the water has its wheels off the ground.</summary>
        /// <param name="bottom">The lowest point of its body.</param>
        /// <param name="carried">Our floating holds some of it up.</param>
        internal static bool Wet(double surface, double middle, double bottom, bool grounded, bool carried) =>
            surface > middle || !grounded && (carried || surface > bottom);

        /// <summary>Half a box's height in the world, for a box turned any way: each argument is how far up one of its axes
        /// points, times its half size there.</summary>
        internal static double Reach(double x, double y, double z) => Math.Abs(x) + Math.Abs(y) + Math.Abs(z);

        /// <summary>One step. The waves' come and go changes nothing: only a stretch of one or the other does.</summary>
        internal bool Step(bool wet, double seconds)
        {
            _wet = wet ? _wet + seconds : 0;
            _dry = wet ? 0 : _dry + seconds;
            // Steps don't add up to the round number exactly.
            if (!Stalled && _wet >= After - 1e-6) Stalled = true;
            else if (Stalled && _dry >= Back - 1e-6) Stalled = false;
            return Stalled;
        }
    }
}
