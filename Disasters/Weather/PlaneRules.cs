using System;

namespace Disasters.Weather
{
    /// <summary>What the waves do to a sea plane, without the game. All directions as the game has them (left-handed, y up).</summary>
    internal static class PlaneRules
    {
        internal const double Balance = 36, Clear = 0.3, TakeUnder = 60, KeepUnder = 80;

        /// <summary>Whether the plane is on the water: it is once a point of the hull is under the wave, and no longer when the
        /// lowest point is well clear.</summary>
        /// <param name="under">The most water over a point of the hull, in metres.</param>
        internal static bool Afloat(bool was, double under) => under > (was ? -Clear : 0);

        /// <summary>The water over a point, from the surface's height and slope at another.</summary>
        /// <param name="centre">Where the surface's height and slope are.</param>
        internal static double Under(V3 point, V3 centre, double surface, double gx, double gz) =>
            surface + gx * (point.X - centre.X) + gz * (point.Z - centre.Z) - point.Y;

        /// <summary>Whether a plane is near enough to be held.</summary>
        /// <param name="over">Its height over the flat sea.</param>
        /// <param name="depth">The water's depth below: a plane parked on land is left alone.</param>
        internal static bool Near(bool held, double over, double depth) => held ? over < KeepUnder : over < TakeUnder && depth > 0;

        /// <summary>The angular acceleration that makes the wave's surface level for a plane the game holds level.</summary>
        internal static V3 Level(V3 normal) => BoatRules.Cross(new V3(0, 1, 0), normal) * Balance;

        /// <summary>The acceleration along the nose from its weight on the slope, m/s²; negative uphill.</summary>
        internal static double Downhill(double slopeAhead, double gx, double gz, double gravity) =>
            -gravity * slopeAhead / (1 + gx * gx + gz * gz);

        /// <summary>The speed to add so the water carries the plane, level. The game sets the plane's speed along its nose anew
        /// each step, so what the water did is gone; what another mod kept of it is not added again.</summary>
        /// <param name="speed">The plane's velocity.</param>
        /// <param name="current">The game's speed along the nose.</param>
        /// <param name="flow">The water's.</param>
        internal static V3 Carry(V3 speed, V3 nose, double current, V3 flow)
        {
            var rest = (speed - nose * current).Flat;
            var water = flow.Flat;
            double square = BoatRules.Dot(water, water);
            double kept = square < 0.0001 ? 0 : BoatRules.Clamp(BoatRules.Dot(rest, water) / square, 0, 1);
            return water * (1 - kept);
        }

        /// <summary>The speed up to add so the plane doesn't dive through a crest.</summary>
        /// <param name="after">Its speed up after the physics step.</param>
        /// <param name="now">What the game set it to.</param>
        /// <param name="most">The climb limit.</param>
        internal static double KeepUp(double after, double now, double most) => Math.Max(0, Math.Min(after, most) - now);
    }
}
