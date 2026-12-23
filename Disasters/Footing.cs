using System;

namespace Disasters
{
    /// <summary>Where a tornado stands and how high its top is kept, as plain sums. It stands on the ground, or on whatever
    /// water covers that. Its cloud doesn't follow the foot down: coming from a hill out over the sea or into a valley the
    /// top stays up, and only sinks far slower than the ground does. All of this is for the eye and for aircraft; what it
    /// does to things near the ground is measured from the foot.</summary>
    internal static class Footing
    {
        /// <summary>The foot moves toward the ground this fast, m/s.</summary>
        internal const double EaseSpeed = 14;
        /// <summary>The island's lakes are under 6 m deep. The game's box round one reaches past its shore, so where the ground
        /// lies deeper than this it is a slope beside the lake.</summary>
        internal const double DeepestLake = 7;
        /// <summary>The top is raised by this share of the tornado's own height at most.</summary>
        internal static double RaiseMost = 0.6;

        /// <summary>What it stands on there.</summary>
        /// <param name="water">The surface of the inland water there, NaN for none.</param>
        internal static double On(double ground, double water)
        {
            double at = Math.Max(ground, PathBuilder.SeaLevel);
            return water > at && water - at <= DeepestLake ? water : at;
        }

        internal static double Step(double last, double want, double seconds) =>
            last + Math.Max(-EaseSpeed * seconds, Math.Min(EaseSpeed * seconds, want - last));

        /// <summary>How many metres the top stands higher over the foot than the tornado's own height, for the land round
        /// it.</summary>
        internal static double Raise(double x, double z, double foot, double tall) =>
            Math.Max(0, Math.Min(RaiseMost * tall, Island.Around(x, z) - foot));
    }
}
