using System;

namespace Disasters.Goo
{
    /// <summary>The workers and the cars (fix-10): where nothing is made ahead of a driver, when a worker is soft to a car,
    /// which way it steps aside and how it flies when hit. Metres and seconds, flat. No Unity types.</summary>
    internal static class DriveRules
    {
        internal static double From = 3, Seconds = 5, Least = 50, Most = 150, Half = 40, Side = 6;
        internal static double SolidLeast = 12, SolidSeconds = 2;
        internal static double DodgeSeconds = 4, DodgeSide = 3.5, DodgeLeast = 15;

        /// <summary>How far ahead nothing is made at this pace.</summary>
        internal static double Reach(double pace) => pace < From ? 0 : Math.Min(Most, Math.Max(Least, Seconds * pace));

        /// <summary>(dx, dz) from the car; (wx, wz) its unit way of travel.</summary>
        internal static bool InPath(double dx, double dz, double wx, double wz, double pace)
        {
            if (pace < From) return false;
            double d = Math.Sqrt(dx * dx + dz * dz);
            if (d >= Reach(pace)) return false;
            if (d < 8) return true;
            double along = dx * wx + dz * wz;
            if (along <= 0) return false;
            double aside = Math.Abs(dx * wz - dz * wx);
            return aside <= Side || along / d >= Math.Cos(Half * Math.PI / 180);
        }

        /// <summary>A worker so far from a driver has no colliders.</summary>
        internal static bool Ghost(double d, double pace) => d <= Math.Max(SolidLeast, SolidSeconds * pace);

        /// <summary>+1 or -1: to the right or left of the way; 0: stay.</summary>
        internal static int Dodge(double dx, double dz, double wx, double wz, double pace)
        {
            if (pace < From) return 0;
            double along = dx * wx + dz * wz;
            if (along < -2 || along > Math.Max(DodgeLeast, DodgeSeconds * pace)) return 0;
            double aside = dx * wz - dz * wx;
            if (Math.Abs(aside) >= DodgeSide) return 0;
            return aside >= 0 ? 1 : -1;
        }

        /// <summary>The fling, m/s: along the way, to the side, up.</summary>
        internal static (double Along, double Side, double Up) Fling(double pace) => (Math.Min(8, 0.5 * pace), 4, 4);
    }
}
