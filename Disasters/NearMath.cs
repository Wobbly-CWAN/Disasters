using System;

namespace Disasters
{
    /// <summary>The numbers for what a player near a tornado sees and feels. Metres.</summary>
    internal static class NearMath
    {
        internal const double PushEaseSeconds = 2, CloseEaseSeconds = 1;
        /// <summary>A shake: its strength (metres and degrees of camera), how long it holds, and its rise and fade.</summary>
        internal struct Jolt { internal double Strength, Hold, Fade; internal double Seconds => Hold + Fade; }
        internal const double ThunderReach = 200, FlybyReach = 14, FlybyEvery = 6;
        internal const float VolumeWeight = 0.6f, VolumeWeightOld = 0.3f;

        /// <summary>Where the near fog ends: far enough that the tornado isn't one flat shape in it.</summary>
        internal static double NearFogEnd(double distance, bool super, double height) =>
            Math.Max(Math.Max(70, Math.Min(height, 260)), (super ? 2.5 : 2.0) * distance);

        /// <summary>Where the fog ends for a player this far from the nearest tornado, so that it shows.</summary>
        internal static double PushedFogEnd(double gameEnd, double distance, bool super, double height) =>
            Math.Max(gameEnd, Math.Min(distance + Math.Max(120, 1.4 * height), super ? 1400 : 550));

        /// <summary>The far plane a view needs for the whole tornado to be drawn.</summary>
        internal static double FarPlane(double distance, double height) => distance + 2 * height + 100;

        /// <summary>0 far away, up to the tornado's power inside its pull radius.</summary>
        internal static double Closeness(double distance, double pullRadius, double power, bool super)
        {
            if (pullRadius <= 0 || power <= 0) return 0;
            double near = 1 - (distance - pullRadius) / Math.Min((super ? 1.5 : 2) * pullRadius, super ? 160 : 100);
            return Math.Max(0, Math.Min(1, near)) * power;
        }

        /// <summary>Where the brown fog round a tornado begins. Not the drag radius: that would fog up half a town.</summary>
        internal static double DustRadius(double height, double power, bool super) =>
            (super ? Math.Min(0.6 * height, 160) : 0.74 * height) * power;

        /// <summary>The brown dust thins out with height: from up there the ground would end in a flat brown wall.</summary>
        internal static double DustAt(double up) => 1 - LifeCurve.S(25, 70, up);

        /// <summary>1 at the axis to 0 a little outside the drag ring.</summary>
        internal static double Nearness(double distance, double drag, double power) =>
            drag <= 0 ? 0 : Math.Max(0, 1 - distance / (1.2 * drag)) * power;

        internal static Jolt Gust(double strength, double length, double nearness, bool super) =>
            new Jolt { Strength = (super ? 0.16 : 0.11) * strength * nearness * Tuning.Shake, Hold = Math.Min(0.5, 0.3 * length), Fade = 0.3 };

        internal static Jolt WarningJolt() => new Jolt { Strength = 0.04 * Tuning.Shake, Hold = 0.2, Fade = 0.3 };

        internal static Jolt Lifted(bool super) => new Jolt { Strength = (super ? 0.26 : 0.20) * Tuning.Shake, Hold = 0.5, Fade = 0.35 };

        internal static Jolt Touchdown(double distance, bool super) =>
            new Jolt { Strength = (super ? 0.18 : 0.12) * Math.Max(0, 1 - distance / (super ? 800 : 250)) * Tuning.Shake, Hold = 0.5, Fade = 0.4 };

        internal static Jolt Thunder(double distance) =>
            new Jolt { Strength = distance < ThunderReach ? 0.09 * (1 - 0.6 * distance / ThunderReach) * Tuning.Shake : 0, Hold = 0.2, Fade = 0.3 };

        /// <summary>Something big going by, or a big bang.</summary>
        internal static Jolt Flyby(double distance, double reach) =>
            new Jolt { Strength = 0.12 * Math.Max(0, 1 - 0.6 * distance / reach) * (distance < reach ? 1 : 0) * Tuning.Shake, Hold = 0.2, Fade = 0.25 };
    }
}
