using System;

namespace Disasters.Goo
{
    /// <summary>What makes a splat a puddle and what a puddle does (plan-goo-23 1.1). No Unity types.</summary>
    internal static class PuddleRules
    {
        /// <summary>A splat stays as a puddle when it lies still, and either flat on a road or the ground, or near the ground.</summary>
        internal static bool Counts(bool moving, bool flat, bool roadOrTerrain, bool terrainKnown, double overTerrain)
        {
            if (moving) return false;
            if (flat && roadOrTerrain) return true;
            return terrainKnown && overTerrain <= GooPlan.HighMost;
        }

        /// <summary>A puddle drawn in the cover's merge is no wider than a big cover piece (fix-6 F1.1), and acts as far.</summary>
        internal const double DrawnMost = 2.2;

        internal static double Acting(double radius, bool onCover) => onCover ? Math.Min(radius, DrawnMost) : radius;

        internal static bool Inside(double along, double across, double off, double body) =>
            along * along + across * across <= body * body && Math.Abs(off) <= GooPlan.OffPlane;

        internal static bool Slips(double speed, double sinceLast, bool seated, bool down) =>
            Slips(speed, sinceLast, seated, down, GooPlan.SlipSpeed, GooPlan.SlipGap);

        internal static bool Slips(double speed, double sinceLast, bool seated, bool down, double least, double gap) =>
            speed > least && sinceLast >= gap && !seated && !down;
    }

    /// <summary>One car that drove through goo.</summary>
    internal sealed class CarDose
    {
        internal double LastDose = double.NegativeInfinity, SlickUntil, GreenUntil, TrailFrom;
        internal int Dropped;
        /// <summary>How strongly it slides: 1 for thick goo, <see cref="GooPlan.ThinSlick"/> for thin.</summary>
        internal double Strength = 1;

        internal bool Dose(double now, double travelled, double strength = 1)
        {
            // Thicker goo while it still slides makes it slide as that does.
            Strength = SlickUntil > now ? Math.Max(strength, Strength) : now - LastDose < GooPlan.CarGap ? Strength : strength;
            if (now - LastDose < GooPlan.CarGap) return false;
            LastDose = now;
            SlickUntil = now + GooPlan.CarSlick;
            GreenUntil = now + GooPlan.CarGreen;
            TrailFrom = travelled;
            Dropped = 0;
            return true;
        }

        /// <summary>How many splats are to be dropped behind it now.</summary>
        internal int Due(double travelled)
        {
            if (double.IsNegativeInfinity(LastDose)) return 0;
            double gone = travelled - TrailFrom;
            if (gone > GooPlan.CarTrail + 0.01) return 0;
            return Math.Max(0, Math.Min(4, (int)(gone / GooPlan.CarStep)) - Dropped);
        }

        /// <summary>1, then down to 0 over the last two seconds.</summary>
        internal double Slick(double now) =>
            double.IsNegativeInfinity(LastDose) ? 0 : Strength * Math.Max(0, Math.Min(1, (SlickUntil - now) / 2));
    }

    /// <summary>The car splats one leak may still lay.</summary>
    internal sealed class CarBudget
    {
        internal int Left = (int)GooPlan.CarSplats;

        internal bool Take()
        {
            if (Left <= 0) return false;
            Left--;
            return true;
        }
    }
}
