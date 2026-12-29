using System;

namespace Disasters.Goo
{
    /// <summary>The goo over the cooling towers' rims: a collar at each mouth and streaks that run down the side. From the
    /// plan's seed alone, in the chimney profile's own frame. No Unity types.</summary>
    internal static class RunRules
    {
        internal const int PerTower = 14, Rows = 24, Across = 5;
        /// <summary>No streak comes nearer the foot than this, so it is out of any player's reach.</summary>
        internal const double LeastOverFoot = 30;
        /// <summary>Where the towers stand, for when no skin tells (measured: 70.76 west, 70.74 east). The plan's mouth is
        /// 2 m under the profile's top, so it can't be worked out from that.</summary>
        internal const double TowerFoot = 70.75;
        /// <summary>The height the falling gobs end at, in the tower's own frame (71 in the world).</summary>
        internal const double GroundAt = 71 - TowerFoot;

        // The look's numbers: not const, so the self-test can set them.
        internal static double WidthLeast = 3, WidthMost = 11, LengthLeast = 14, LengthSpan = 28, ThickLeast = 0.3, ThickMost = 0.5,
            SkirtLeast = 4, SkirtMost = 9, Lift = 0.10, LiftNoSkin = 0.25, DripSizeLeast = 1.2, DripSizeMost = 2;

        private const double Neck = 0.88;
        /// <summary>A drip lands this far out past the tower's foot, and passes the flare no nearer than the other.</summary>
        private const double DripPast = 1.5, DripClear = 0.3, DripFirstSpeed = 2, Gravity = 19.62;
        private const int DripSteps = 16;

        internal struct Run
        {
            internal double Angle, Width, Length, Starts, Takes, Thick, FirstDrip, DripGap;
        }

        /// <summary>How far the streaks are pulled together on one side of a tower and apart on the other.</summary>
        internal const double Bunch = 0.35;

        /// <summary>The <paramref name="k"/>th streak of a tower; the times are seconds after the blow. Uneven on purpose:
        /// each strays in its place, the whole ring is bunched to a side the seed picks, and most are narrow with a few wide.</summary>
        internal static Run Of(uint seed, int tower, int k)
        {
            double side = new Rng(seed ^ 0xb0c4u ^ unchecked((uint)tower)).Range(0, 2 * Math.PI);
            var rng = new Rng(seed ^ 0x90e5u ^ unchecked((uint)(tower * 97 + k)));
            double even = 2 * Math.PI * (k + rng.Range(-0.3, 0.3)) / PerTower, wide = rng.Next01();
            var run = new Run
            {
                Angle = even + Bunch * Math.Sin(even - side),
                Width = WidthLeast + (WidthMost - WidthLeast) * wide * wide,
            };
            // Most are short.
            double u = rng.Next01();
            run.Length = LengthLeast + LengthSpan * u * u;
            run.Starts = rng.Range(0, 6);
            run.Takes = rng.Range(6, 14);
            run.Thick = rng.Range(ThickLeast, ThickMost);
            run.FirstDrip = rng.Range(8, 20);
            run.DripGap = rng.Range(2, 5);
            return run;
        }

        private static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

        /// <summary>How many metres the streak has run.</summary>
        internal static double Front(in Run run, double sinceBlow)
        {
            double left = 1 - Clamp01((sinceBlow - run.Starts) / run.Takes);
            return run.Length * (1 - left * left);
        }

        /// <summary>Half its width. <paramref name="s"/>: 0 at the rim, 1 at its lower end, where it ends in a drop.</summary>
        internal static double HalfWidth(in Run run, double s)
        {
            if (s >= 1) return 0;
            if (s <= Neck) return 0.5 * run.Width * (1 - 0.6 * s / Neck);
            return 0.5 * run.Width * (0.4 + 0.25 * Math.Sin(Math.PI * (s - Neck) / (1 - Neck)));
        }

        /// <summary>How far it stands out in its middle: thicker downward, a round bead at its end.</summary>
        internal static double Thickness(in Run run, double s)
        {
            if (s >= 1) return 0;
            if (s <= Neck) return run.Thick * (0.6 + 0.4 * s);
            double from = (s - 0.94) / 0.06;
            return run.Thick * 1.6 * Math.Sqrt(Math.Max(0, 1 - from * from));
        }

        /// <summary>How far the collar hangs down at one of the tower's 32 sides.</summary>
        internal static double Skirt(uint seed, int tower, int side) =>
            new Rng(seed ^ 0x5c127u ^ unchecked((uint)(tower * 97 + side))).Range(SkirtLeast, SkirtMost);

        /// <summary>The sideways speed a drip needs from a bead at this height and distance from the tower's axis, so that
        /// it falls past the flared foot and not into the shell.</summary>
        internal static double Outward(double y, double radius)
        {
            var tower = ChimneyShape.Of(ChimneyShape.Kind.Tower);
            double fall = y - GroundAt, speed = 0;
            if (fall <= 0) return 0;
            for (int i = 1; i <= DripSteps; i++)
            {
                double down = fall * i / DripSteps;
                double t = (Math.Sqrt(DripFirstSpeed * DripFirstSpeed + 2 * Gravity * down) - DripFirstSpeed) / Gravity;
                double out_ = tower.RadiusAt(y - down) + (i == DripSteps ? DripPast : DripClear);
                speed = Math.Max(speed, (out_ - radius) / t);
            }
            return speed;
        }
    }
}
