using System;
using System.Collections.Generic;

namespace Disasters.Goo
{
    internal enum CleanKind { Mop, Water }

    /// <summary>The clean-up's sums, in puddle weights (plan-goo-23 1.2). No Unity types.</summary>
    internal static class CleanRules
    {
        /// <summary>No player's network ID: 0 is one, the host's first player's in the first world after launch.</summary>
        internal const uint NoPlayer = uint.MaxValue;

        /// <summary>The weight drying takes in so many seconds; the goo laid by blobs takes <see cref="GooPlan.DryTakes"/>.</summary>
        internal static double Dry(double seconds, double laid) => seconds * laid / GooPlan.DryTakes;

        /// <summary>The amount of a puddle of this weight that a mop or a hose takes in so long.</summary>
        internal static double Take(CleanKind kind, double seconds, double weight) =>
            seconds / (kind == CleanKind.Mop ? GooPlan.MopTakes : GooPlan.WashTakes) / weight;

        /// <summary>A mop that was laid goes only when nobody holds it, is near it or sees it.</summary>
        internal static bool MayRemove(bool held, bool playerNear, bool seen) => !held && !playerNear && !seen;

        /// <summary>The mop head's middle against a puddle: is it on the goo? On the ground, <paramref name="a"/> and
        /// <paramref name="b"/> are along and across the splat. On a wall they are along the wall and up: the head stays
        /// near the floor, so anywhere under the splat counts. Roomy: a child swinging the mop roughly at the goo cleans it.</summary>
        internal static bool MopOn(double a, double b, double off, double body, bool wall)
        {
            double wide = body + GooPlan.MopWide;
            return wall ? Math.Abs(a) <= wide && b <= wide && b >= -(GooPlan.HighMost + 0.5) && Math.Abs(off) <= GooPlan.MopWallOff
                        : a * a + b * b <= wide * wide && off >= -GooPlan.MopUnder && off <= GooPlan.MopOver;
        }

        /// <summary>How far past a puddle's rim a point is, flat in its plane; below 0 inside it.</summary>
        internal static double Rim(double a, double b, double radius) => Math.Sqrt(a * a + b * b) - radius;

        /// <summary>Is the mop's holder close enough to a puddle on the ground for the mop to count without its head being
        /// on it? From a mop's length away: a child holding it at the goo's edge cleans it.</summary>
        internal static bool Stands(double flat, double dy, double radius) => flat <= radius + GooPlan.MopStand && Math.Abs(dy) <= 1.5;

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

        /// <summary>One player's part in the clean-up.</summary>
        private sealed class Cleaner
        {
            internal double Share, LastStep = double.NegativeInfinity, LastPopup = double.NegativeInfinity;
            internal int Announced;
        }

        /// <summary>The cover's units: the bar's and what of it still lies; what cars have given back; what the crews are
        /// ahead of the drying.</summary>
        internal double CoverLaid, CoverLeft, Soiled, Ahead;

        internal double AllLeft => Left + CoverLeft;

        internal void AddCover(double units) => CoverLaid = CoverLeft = units;

        /// <summary>Takes so much weight off the puddles themselves and says how much it found. The ledger's own count is
        /// taken down here, not by it.</summary>
        internal Func<double, double> FromPuddles;

        // Off the cover, and off the puddles what the cover's purse no longer has.
        private double Purse(double cover, double units)
        {
            double took = Math.Max(0, Math.Min(cover, CoverLeft));
            CoverLeft -= took;
            double rest = Math.Min(units - took, Left);
            if (rest > 0 && FromPuddles != null)
            {
                double found = FromPuddles(rest);
                Left = Math.Max(0, Left - found);
                took += found;
            }
            // What the puddles had not: the cover again.
            double last = Math.Min(units - took, CoverLeft);
            if (last > 0)
            {
                CoverLeft -= last;
                took += last;
            }
            return took;
        }

        /// <summary>Cover a player (<see cref="CleanRules.NoPlayer"/>: nobody) took off: counted in full while anything is
        /// left, off the puddles where the cover's units are gone. What it took.</summary>
        internal double TookCover(uint player, double units, double now)
        {
            double took = Purse(units, units);
            if (player == CleanRules.NoPlayer) Nobody += took;
            else
            {
                var one = Of(player);
                one.LastStep = now;
                one.Share += took;
            }
            return took;
        }

        /// <summary>May a crew's wipe count now? Their lead on the drying shrinks with the goo, so that left alone it still
        /// takes the drying's time.</summary>
        internal bool CrewMay => Ahead < GooPlan.CrewAhead * Math.Min(1, AllLeft / Math.Max(1, Laid + CoverLaid));

        /// <summary>A crew's wipe: off the cover and the puddles by what each has left, as the drying takes it. What it
        /// took.</summary>
        internal double TookCrew(double units)
        {
            double took = Purse(AllLeft > 0 ? units * CoverLeft / AllLeft : 0, units);
            Nobody += took;
            return took;
        }

        internal void DryCover(double units)
        {
            double went = Math.Min(units, CoverLeft);
            CoverLeft = Math.Max(0, CoverLeft - went);
            Dried += went;
        }

        /// <summary>So much dries: what the crews are ahead is paid off first, the rest comes off the cover and, with a
        /// puddle <paramref name="drying"/>, the puddles, by what each has left. The weight the puddle is to lose.</summary>
        internal double DryStep(double units, bool drying)
        {
            double pay = Math.Min(units, Ahead);
            Ahead -= pay;
            units -= pay;
            double cover = !drying ? units : CoverLeft <= 0 ? 0 : units * CoverLeft / AllLeft;
            // With no puddle to dry and the cover gone, what is still counted goes too: the bar must be able to end.
            if (!drying && units > CoverLeft)
            {
                double more = Math.Min(units - CoverLeft, Left);
                Left -= more;
                Dried += more;
            }
            DryCover(cover);
            return drying ? units - cover : 0;
        }

        /// <summary>Cleaned cover a car has made dirty again: <see cref="GooPlan.SoilCap"/> units a leak at most.</summary>
        internal void Soil(double units)
        {
            double give = Math.Min(units, Math.Min(GooPlan.SoilCap - Soiled, CoverLaid - CoverLeft));
            if (give <= 0) return;
            CoverLeft += give;
            Soiled += give;
        }

        private readonly Dictionary<uint, Cleaner> _cleaners = new Dictionary<uint, Cleaner>();
        internal double Nobody, CarCreditUsed;

        internal double Share(uint player) => _cleaners.TryGetValue(player, out var one) ? one.Share : 0;

        private Cleaner Of(uint player)
        {
            if (!_cleaners.TryGetValue(player, out var one)) _cleaners[player] = one = new Cleaner();
            return one;
        }

        /// <summary>Goo a player (<see cref="CleanRules.NoPlayer"/>: nobody) took off. A car splat counts for no one who drove that car, and all of
        /// them together for no more than <see cref="GooPlan.CarCredit"/>.</summary>
        internal void Took(uint player, double weight, bool fromCar, uint driver, double now)
        {
            Left = Math.Max(0, Left - weight);
            if (player == CleanRules.NoPlayer) { Nobody += weight; return; }
            var one = Of(player);
            one.LastStep = now;
            double share = weight;
            if (fromCar)
            {
                share = player == driver ? 0 : Math.Min(weight, GooPlan.CarCredit - CarCreditUsed);
                CarCreditUsed += share;
                Nobody += weight - share;
            }
            one.Share += share;
        }

        private int Percentage(double share) => (int)Math.Round(100 * share / (Laid + CoverLaid + GooPlan.CarCredit));

        /// <summary>The percent to flash for a player now, 0 for none: when they pause, a puddle is gone or
        /// <see cref="GooPlan.PopupStep"/> percent have gathered.</summary>
        internal int Popup(uint player, double now, bool puddleGone)
        {
            if (!_cleaners.TryGetValue(player, out var one)) return 0;
            bool big = Percentage(one.Share) - one.Announced >= GooPlan.PopupStep;
            if (!puddleGone && !big && now - one.LastStep < GooPlan.PopupGap || now - one.LastPopup < GooPlan.PopupGap) return 0;
            int n = Percentage(one.Share) - one.Announced;
            if (n < 1) return 0;
            one.Announced += n;
            one.LastPopup = now;
            return n;
        }

        internal string EndText(uint player)
        {
            int n = Percentage(Share(player));
            if (n >= 1) return GooTexts.Cleaned(n);
            foreach (var one in _cleaners.Values)
                if (Percentage(one.Share) >= 1) return GooTexts.AllClean;
            return GooTexts.Dried;
        }

        /// <summary>Who was credited how much, for the log.</summary>
        internal string Credits()
        {
            var each = new List<string>();
            foreach (var one in _cleaners)
                each.Add(FormattableString.Invariant($"player {one.Key} {Percentage(one.Value.Share)}% (weight {one.Value.Share:F2})"));
            return (each.Count == 0 ? "no player credited" : "credited " + string.Join(", ", each))
                   + FormattableString.Invariant($"; nobody {Nobody:F2}, dried {Dried:F2}, sea {Sea:F2}, cover {CoverLeft:F1}/{CoverLaid:F1}, soiled {Soiled:F1}");
        }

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

        internal double Progress => Laid + Spread + CoverLaid <= 0 ? 1 : 1 - AllLeft / (Laid + Spread + CoverLaid);
        internal int Percent => AllLeft <= 1e-6 ? 100 : Math.Max(0, Math.Min(99, (int)Math.Floor(100 * Progress)));

        internal void Clear()
        {
            Laid = Spread = Left = Dried = Sea = Nobody = CarCreditUsed = 0;
            CoverLaid = CoverLeft = Soiled = Ahead = 0;
            _cleaners.Clear();
        }
    }
}
