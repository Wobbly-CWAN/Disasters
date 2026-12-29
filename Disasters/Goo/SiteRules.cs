using System;
using System.Collections.Generic;

namespace Disasters.Goo
{
    /// <summary>The crews that are already at work wherever goo lies (plan-goo-16): where a site may be, what it is, and which
    /// of the candidates stand. No Unity types.</summary>
    internal static class SiteRules
    {
        /// <summary>False: no sites, and the crews at the trucks leave the cover alone. For the menu's test keys.</summary>
        internal static bool On = true;

        /// <summary>The island is cut in cells this wide, a site at most in each.</summary>
        internal const double Cell = 32;
        internal const int Mops = 0, Engine = 1, Both = 2;

        /// <summary>The chance of a site in a cell at the plant and far out; in between it falls as the goo does.</summary>
        internal static double Near = 0.85, Far = 0.30;

        /// <summary>A site is made between these from the nearest camera; unseen past <see cref="ShowFar"/>; gone past
        /// <see cref="HideFar"/> from everyone.</summary>
        internal static double ShowLeast = 60, ShowReach = 190, ShowFar = 140, HideFar = 260;
        /// <summary>An unseen site gives up its place this far from every player, or this far behind them once they have moved
        /// away from it for so long; new ones are taken ahead of a walker first.</summary>
        internal static double GiveFar = 180, GiveBehind = 80, BehindSeconds = 3, AheadLeast = 60, AheadMost = 140;
        /// <summary>A walker's way: sites this far along it and no more than so far to a side come first; a site is kept out
        /// of the view from so far ahead of them too; standing this long, they have no way.</summary>
        internal static double WayLeast = 50, WayMost = 170, WayAside = 30, Lead = 10, StillSeconds = 3;
        /// <summary>A look round the cells takes so many of them a frame at most, and this long.</summary>
        internal static double ScanMs = 0.15;
        internal static int ScanCells = 8;
        /// <summary>No engine of ours this near a new site, and no other site this near.</summary>
        internal static double EngineApart = 60, SiteApart = 40;
        /// <summary>For the whole PC.</summary>
        internal static int SiteEngines = 3, SiteMost = 6, SiteWorkers = 14;
        /// <summary>Road spots tried a frame.</summary>
        internal static int SiteChecks = 6;
        /// <summary>Of a cover piece's byte, a half second: a worker's mop, and a crew's hose.</summary>
        internal static int MopAmount = 4, HoseAmount = 8;
        /// <summary>Wipes that draw the cover again, a second, for all crews.</summary>
        internal static int RedrawsASecond = 2;

        internal struct Site
        {
            internal int Cx, Cz, Kind, Workers;
            internal double X, Z, Far;
        }

        internal static long Key(int cx, int cz) => (long)cx << 32 | (uint)cz;

        internal static double Chance(double d) =>
            Far + (Near - Far) * Math.Exp(-Math.Pow(Math.Max(0, d) / CoverRules.Reach, CoverRules.Power));

        private static double Unit(uint seed, int cx, int cz, int salt) =>
            CoverRules.Hash(unchecked(seed + (uint)(salt + 1) * 0x5851F42Du), cx, cz) / 4294967296.0;

        /// <summary>The cell's site under this leak, if it has one.</summary>
        internal static bool At(CoverRules rules, uint seed, int cx, int cz, out Site site)
        {
            site = default;
            double far = CoverRules.Distance((cx + 0.5) * Cell, (cz + 0.5) * Cell);
            if (Unit(seed, cx, cz, 0) >= Chance(far)) return false;
            bool found = false;
            double x = 0, z = 0;
            // The first of eight points on the goo; a deep one before any.
            for (int i = 0; i < 8; i++)
            {
                double px = (cx + Unit(seed, cx, cz, 10 + 2 * i)) * Cell, pz = (cz + Unit(seed, cx, cz, 11 + 2 * i)) * Cell;
                if (!(rules.Field(px, pz, 1) >= 0.5)) continue;
                bool deep = rules.Deep(px, pz, 1);
                if (found && !deep) continue;
                found = true;
                x = px;
                z = pz;
                if (deep) break;
            }
            if (!found) return false;
            double what = Unit(seed, cx, cz, 1);
            int kind = what < 0.40 ? Mops : what < 0.70 ? Engine : Both;
            site = new Site
            {
                Cx = cx, Cz = cz, X = x, Z = z, Far = CoverRules.Distance(x, z), Kind = kind,
                // The first of an engine's holds its hose.
                Workers = kind == Mops ? 2 + Math.Min(2, (int)(Unit(seed, cx, cz, 2) * 3)) : kind == Both ? 2 : 1,
            };
            return true;
        }

        /// <summary>A site so far off (dx, dz) lies behind one who moves the way (wx, wz), a unit vector or none.</summary>
        internal static bool Behind(double dx, double dz, double wx, double wz) => dx * wx + dz * wz < 0;

        /// <summary>Within 60 degrees of the way, and in the band ahead.</summary>
        internal static bool Ahead(double dx, double dz, double wx, double wz)
        {
            double d = Math.Sqrt(dx * dx + dz * dz);
            return d >= AheadLeast && d <= AheadMost && dx * wx + dz * wz >= 0.5 * d;
        }

        /// <summary>0 on the walker's way, 1 else ahead of them, 2 the rest.</summary>
        internal static int Rank(double dx, double dz, double wx, double wz)
        {
            double along = dx * wx + dz * wz;
            if ((wx != 0 || wz != 0) && along >= WayLeast && along <= WayMost && Math.Abs(dx * wz - dz * wx) <= WayAside) return 0;
            return Ahead(dx, dz, wx, wz) ? 1 : 2;
        }

        /// <summary><paramref name="nearest"/>: from the nearest player; <paramref name="behindFor"/>: seconds it has been behind
        /// all who are within <see cref="GiveFar"/>. Never while a camera sees it.</summary>
        internal static bool GivesUp(bool seen, double nearest, double behindFor) =>
            !seen && (nearest > GiveFar || nearest > GiveBehind && behindFor >= BehindSeconds);

        /// <summary>The order of a site's patches, least first: the nearer, but a big one before a small one near by.</summary>
        internal static double PatchKey(double away, double r) => away - 4 * Math.Min(r, 3);

        /// <summary>A site none of whose workers has been at its goo for so long goes, unseen.</summary>
        internal static bool Idle(double noneFor, bool unseen) => unseen && noneFor >= 20;

        /// <summary>A candidate that would not be given up at once; none starts behind someone who moves.</summary>
        internal static bool Wanted(double nearest, bool behind) => nearest <= GiveFar && !behind;

        internal struct Candidate
        {
            internal int Rank;
            internal Site Site;
            /// <summary>From that player's camera.</summary>
            internal double Away;
        }

        private static readonly Comparison<Candidate> Nearest = (a, b) =>
            a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Away.CompareTo(b.Away);

        /// <summary>Which candidates to stand, in order: each player's nearest first, dealt out in turn, while the caps hold
        /// with what stands already. The lists are sorted in place.</summary>
        internal static void Choose(IReadOnlyList<List<Candidate>> players, int standing, int engines, int workers, List<Site> into)
        {
            into.Clear();
            int most = 0;
            for (int p = 0; p < players.Count; p++)
            {
                players[p].Sort(Nearest);
                most = Math.Max(most, players[p].Count);
            }
            var at = new int[players.Count];
            for (bool any = true; any && standing < SiteMost;)
            {
                any = false;
                for (int p = 0; p < players.Count && standing < SiteMost; p++)
                    while (at[p] < players[p].Count)
                    {
                        var site = players[p][at[p]++].Site;
                        any = true;
                        bool had = false;
                        for (int i = 0; i < into.Count && !had; i++) had = into[i].Cx == site.Cx && into[i].Cz == site.Cz;
                        bool engine = site.Kind != Mops;
                        if (had || engine && engines >= SiteEngines || workers + site.Workers > SiteWorkers) continue;
                        into.Add(site);
                        standing++;
                        if (engine) engines++;
                        workers += site.Workers;
                        break;
                    }
            }
        }
    }
}
