using System;

namespace Disasters.Goo
{
    /// <summary>The clean-up's sums, in puddle weights (plan-goo-23 1.2). No Unity types.</summary>
    internal static class CleanRules
    {
        /// <summary>The weight drying takes in so many seconds; the goo laid by blobs takes <see cref="GooPlan.DryTakes"/>.</summary>
        internal static double Dry(double seconds, double laid) => seconds * laid / GooPlan.DryTakes;

        /// <summary>A parked puddle first, else the one farthest from the players; ties by the lowest index. -1 for none.</summary>
        internal static int NextToDry(bool[] parked, double[] farness, int count)
        {
            int best = -1;
            for (int i = 0; i < count; i++)
            {
                if (parked[i]) return i;
                if (best < 0 || farness[i] > farness[best]) best = i;
            }
            return best;
        }
    }

    internal sealed class Ledger
    {
        internal double Laid, Spread, Left, Dried, Sea;

        internal void Add(double weight, bool fromCar)
        {
            if (fromCar) Spread += weight;
            else Laid += weight;
            Left += weight;
        }

        internal void Take(double weight, bool sea)
        {
            Left = Math.Max(0, Left - weight);
            if (sea) Sea += weight;
            else Dried += weight;
        }

        internal double Progress => Laid + Spread <= 0 ? 1 : 1 - Left / (Laid + Spread);
        internal int Percent => Left <= 1e-6 ? 100 : Math.Min(99, (int)Math.Floor(100 * Progress));

        internal void Clear() => Laid = Spread = Left = Dried = Sea = 0;
    }
}
