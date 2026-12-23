using System;

namespace Disasters
{
    /// <summary>The numbers for what a player near a tornado sees and feels. Metres.</summary>
    internal static class NearMath
    {
        internal const double PushEaseSeconds = 2;
        /// <summary>A shake: its strength (metres and degrees of camera), how long it holds, and its rise and fade.</summary>
        internal struct Jolt { internal double Strength, Hold, Fade; internal double Seconds => Hold + Fade; }
        internal const double ThunderReach = 200, FlybyReach = 14, FlybyEvery = 6;

        /// <summary>Where the fog ends for a player this far from the nearest tornado, so that it shows, up to its top.</summary>
        /// <param name="tall">How high it stands, if that is more than its size.</param>
        internal static double PushedFogEnd(double gameEnd, double distance, bool super, double height, double tall = 0) =>
            Math.Max(gameEnd, Math.Min(distance + Math.Max(120, 1.4 * height), super ? 1400 : 550) + Farther(distance, height, tall));

        // How much farther off its top is than one no taller than its size would have it.
        private static double Farther(double distance, double height, double tall) =>
            tall <= height ? 0 : Math.Sqrt(distance * distance + tall * tall) - Math.Sqrt(distance * distance + height * height);

        /// <summary>Farther off than this the fog hides all of it.</summary>
        internal static double Shown(double gameEnd, bool super, double height, double tall = 0) =>
            Math.Max(gameEnd, super ? 1400 : 550) + 0.6 * Math.Max(height, tall);

        /// <summary>The far plane a view needs for the whole tornado to be drawn.</summary>
        internal static double FarPlane(double distance, double height, double tall = 0) =>
            Math.Max(distance + 2 * height, Math.Sqrt((distance + 1.4 * height) * (distance + 1.4 * height) + 1.2 * tall * tall)) + 100;

        /// <summary>1 at the axis to 0 a little outside the drag ring.</summary>
        internal static double Nearness(double distance, double drag, double power) =>
            drag <= 0 ? 0 : Math.Max(0, 1 - distance / (1.2 * drag)) * power;

        internal static Jolt Gust(double strength, double length, double nearness, bool super) =>
            new Jolt { Strength = (super ? 0.16 : 0.11) * strength * nearness * Tuning.Shake, Hold = Math.Min(0.5, 0.3 * length), Fade = 0.3 };

        internal static Jolt WarningJolt() => new Jolt { Strength = 0.04 * Tuning.Shake, Hold = 0.2, Fade = 0.3 };

        internal static Jolt Lifted(bool super) => new Jolt { Strength = (super ? 0.26 : 0.20) * Tuning.Shake, Hold = 0.5, Fade = 0.35 };

        /// <summary>A blow on the aircraft they sit in: short, so that even in the funnel there are breaks between.</summary>
        internal static Jolt Blow(double hard) => new Jolt { Strength = 0.24 * hard * Tuning.Shake, Hold = 0.15, Fade = 0.2 };
        internal const double BlowEvery = 1.8;

        internal static Jolt Touchdown(double distance, bool super) =>
            new Jolt { Strength = (super ? 0.18 : 0.12) * Math.Max(0, 1 - distance / (super ? 800 : 250)) * Tuning.Shake, Hold = 0.5, Fade = 0.4 };

        internal static Jolt Thunder(double distance) =>
            new Jolt { Strength = distance < ThunderReach ? 0.09 * (1 - 0.6 * distance / ThunderReach) * Tuning.Shake : 0, Hold = 0.2, Fade = 0.3 };

        /// <summary>Something big going by, or a big bang.</summary>
        internal static Jolt Flyby(double distance, double reach) =>
            new Jolt { Strength = 0.12 * Math.Max(0, 1 - 0.6 * distance / reach) * (distance < reach ? 1 : 0) * Tuning.Shake, Hold = 0.2, Fade = 0.25 };
    }
}
