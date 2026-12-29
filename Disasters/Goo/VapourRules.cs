using System;

namespace Disasters.Goo
{
    /// <summary>The ground vapour's numbers (plan-goo-17 1). Kind 0 is a wisp in the street, 1 the haze far off. Pure.</summary>
    internal static class VapourRules
    {
        internal const int Wisp = 0, Haze = 1;
        /// <summary>A puff's alpha at its most, without the lift at the plant. Run fog1 had 0.16 and 0.07, in a dark green:
        /// nothing of it showed in any picture (the chimneys' smoke, the same puffs, has 0.9 twice).</summary>
        internal static double WispAlpha = 0.45, HazeAlpha = 0.16;
        /// <summary>A wisp fades between these metres over where it was born.</summary>
        internal const double FadeFrom = 5, FadeBy = 9;

        /// <summary>How many of a kind are wanted alive.</summary>
        internal static int Target(int most, double amount, double strength, double governor) =>
            Math.Max(0, Math.Min(most, (int)(most * Math.Min(1.5, amount) * strength * governor)));

        internal static double Strength(double sinceBlow, double lying) =>
            sinceBlow <= 0 ? 0 : LifeCurve.S(0, 25, sinceBlow) * Math.Pow(Math.Max(0, Math.Min(1, lying)), 0.7);

        /// <summary>The alpha's lift near the plant.</summary>
        internal static double Plant(double far) => 1 + 0.5 * Math.Exp(-Math.Pow(Math.Max(0, far) / 300, 1.5));

        /// <summary>Without the lift and the camera. <paramref name="rise"/>: metres over where it was born.</summary>
        internal static double Alpha(int kind, double age, double life, double rise)
        {
            if (age <= 0 || age >= life) return 0;
            double share = age / life;
            return kind == Wisp
                ? WispAlpha * Math.Min(1, age / 0.8) * (1 - LifeCurve.S(0.55, 1, share)) * (1 - LifeCurve.S(FadeFrom, FadeBy, rise))
                : HazeAlpha * Math.Min(1, age / 2) * (1 - LifeCurve.S(0.6, 1, share));
        }

        /// <summary>Metres across. A wisp's is from its piece's radius <paramref name="r"/>, the haze's from
        /// <paramref name="unit"/> 0 to 1, or down to -0.8 for the smaller ones near a camera.</summary>
        internal static double Size(int kind, double r, double age, double life, double unit)
        {
            double share = Math.Max(0, Math.Min(1, age / life));
            return kind == Wisp ? (0.8 + 0.4 * r) * (1 + 1.8 * share) : (14 + 10 * unit) * (1 + 0.3 * share);
        }
    }
}
