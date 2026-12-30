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
        internal static double Near = 1.0, Far = 0.7;

        /// <summary>A site is made between these from the nearest camera; unseen past <see cref="ShowFar"/>; gone past
        /// <see cref="HideFar"/> from everyone.</summary>
        internal static double ShowLeast = 20, ShowReach = 130, ShowFar = 140, HideFar = 260;
        /// <summary>An unseen site gives up its place this far from every player, or this far behind them once they have moved
        /// away from it for so long; new ones are taken ahead of a walker first.</summary>
        internal static double GiveFar = 180, GiveBehind = 80, BehindSeconds = 3, AheadLeast = 60, AheadMost = 140;
        /// <summary>A walker's way: sites this far along it and no more than so far to a side come first; a site is kept out
        /// of the view from so far ahead of them too; standing this long, they have no way.</summary>
        internal static double WayLeast = 50, WayMost = 170, WayAside = 40, Lead = 10, StillSeconds = 3;
        /// <summary>A look round the cells takes so many of them a frame at most, and this long.</summary>
        internal static double ScanMs = 0.15;
        internal static int ScanCells = 8;
        /// <summary>No engine of ours this near a new engine's site, and no site of any kind this near another or an engine.</summary>
        internal static double EngineApart = 50, SiteApart = 28;
        /// <summary>With the caps nearly full, an unseen site this far from every player makes room.</summary>
        internal static double GiveFull = 150;
        /// <summary>Seconds a place that stays in view holds up the one being placed.</summary>
        internal static double ViewWait = 4;
        /// <summary>Who moves faster than this, in m/s, gets the places that much further ahead, so far at most.</summary>
        internal static double DriveFrom = 8, DriveMost = 45;
        /// <summary>For the whole PC.</summary>
        internal static int SiteEngines = 6, SiteMost = 14, SiteWorkers = 52;
        /// <summary>Road spots tried a frame.</summary>
        internal static int SiteChecks = 2;
        /// <summary>Of a cover piece's byte, a half second: a worker's mop, and a crew's hose.</summary>
        internal static int MopAmount = 8, HoseAmount = 16;
        /// <summary>Wipes that draw the cover again, a second, for all crews.</summary>
        internal static int RedrawsASecond = 2;

        /// <summary>A walker's way: a crew of their own stands in the near slot and one in the far slot ahead, so far along
        /// the way.</summary>
        internal static double WayNearFrom = 45, WayNearTo = 90, WayFarTo = 150;
        /// <summary>Of the caps, what the lottery's sites leave free for way sites.</summary>
        internal static int WaySites = 4, WayWorkers = 10;

        /// <summary>The one rule for making and removing things (fix-5 B0), in metres from the nearest player or camera:
        /// from <see cref="AppearFar"/> anything, in view or not; from <see cref="AppearNear"/> behind or hidden; from
        /// <see cref="AppearWall"/> only hidden; never nearer. In front is within <see cref="FrontHalf"/> degrees of a
        /// camera's way, flat.</summary>
        internal static double AppearFar = 50, AppearNear = 20, AppearWall = 15, FrontHalf = 100;

        /// <summary><paramref name="hidden"/> is asked only when the distance and the way don't settle it.</summary>
        internal static bool MayAppear(double nearest, bool inFront, Func<bool> hidden)
        {
            if (nearest < AppearWall) return false;
            if (nearest >= AppearFar) return true;
            if (nearest < AppearNear) return hidden();
            return !inFront || hidden();
        }

        /// <summary>A place (dx, dz) from an eye that looks the way (fx, fz), flat, lies in front of it.</summary>
        internal static bool InFront(double dx, double dz, double fx, double fz)
        {
            double d = Math.Sqrt(dx * dx + dz * dz), f = Math.Sqrt(fx * fx + fz * fz);
            // Right above or below, or an eye that looks straight down: in front.
            if (d < 0.01 || f < 0.01) return true;
            return (dx * fx + dz * fz) / (d * f) > Math.Cos(FrontHalf * Math.PI / 180);
        }

        // How far on the way from the plant's caps to the city's, d metres from the plant.
        private static double CityShare(double d) => Math.Max(0, Math.Min(1, (d - 250) / 100));

        /// <summary>Total sites, workers and engines allowed, <paramref name="d"/> metres from the plant: 14, 40 and 6 to
        /// 250 m, 10, 28 and 4 from 350 m, linear between.</summary>
        internal static int Most(double d) => (int)Math.Floor(SiteMost - 4 * CityShare(d) + 0.5);
        internal static int WorkersMost(double d) => (int)Math.Floor(SiteWorkers - 12 * CityShare(d) + 0.5);
        internal static int EnginesMost(double d) => (int)Math.Floor(SiteEngines - 2 * CityShare(d) + 0.5);

        /// <summary>What a driver at <paramref name="pace"/> m/s covers while a site is made, m.</summary>
        internal static double DriveLead(double pace) => pace > DriveFrom ? Math.Min(DriveMost, 3 * pace) : 0;

        /// <summary>A new site so far from our nearest engine and site: only an engine's keeps the engines' distance.</summary>
        internal static bool Clear(double toEngine, double toSite, bool engine) =>
            toEngine >= (engine ? EngineApart : SiteApart) && toSite >= SiteApart;

        /// <summary>Which slot a site along and aside of the way fills: 0 near, 1 far, -1 neither.</summary>
        internal static int WaySlot(double along, double aside, double lead = 0)
        {
            if (Math.Abs(aside) > WayAside || along < WayNearFrom || along > WayFarTo + lead) return -1;
            return along <= WayNearTo + lead ? 0 : 1;
        }

        /// <summary>The <paramref name="k"/>-th place to try for a slot, as metres along the way and aside: three rows of five,
        /// the way itself first. False past the last.</summary>
        internal static bool WayTry(int slot, int k, out double along, out double aside, double lead = 0)
        {
            along = aside = 0;
            if (k < 0 || k >= 15) return false;
            int row = k / 5, side = k % 5;
            along = lead + (slot == 1 ? row == 0 ? 105 : row == 1 ? 120 : 135 : row == 0 ? 54 : row == 1 ? 62 : 68);
            aside = side == 0 ? 0 : side == 1 ? 15 : side == 2 ? -15 : side == 3 ? 30 : -30;
            return true;
        }

        internal struct Site
        {
            internal int Cx, Cz, Kind, Workers;
            internal double X, Z, Far;
            /// <summary>Away from any road: a valley's or a hillside's.</summary>
            internal bool OffRoad;
        }

        internal static long Key(int cx, int cz) => (long)cx << 32 | (uint)cz;

        internal static double Chance(double d) =>
            Far + (Near - Far) * Math.Exp(-Math.Pow(Math.Max(0, d) / CoverRules.Reach, CoverRules.Power));

        private static double Unit(uint seed, int cx, int cz, int salt) =>
            CoverRules.Hash(unchecked(seed + (uint)(salt + 1) * 0x5851F42Du), cx, cz) / 4294967296.0;

        /// <summary>The cell's lot for a site, goo or none.</summary>
        internal static bool Rolls(uint seed, int cx, int cz) =>
            Unit(seed, cx, cz, 0) < Chance(CoverRules.Distance((cx + 0.5) * Cell, (cz + 0.5) * Cell));

        /// <summary>The cell's site under this leak, if it has one.</summary>
        internal static bool At(CoverRules rules, uint seed, int cx, int cz, out Site site)
        {
            site = default;
            if (!Rolls(seed, cx, cz)) return false;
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
            site = Make(seed, cx, cz, x, z);
            return true;
        }

        /// <summary>Of the cells with a lot but no goo on a road, the share that still get their site off it.</summary>
        internal static double OffRoadShare = 1.0 / 6;

        /// <summary>The cell's site, from its road points (x, z, x, z, ...): at one with goo on or 6 m beside it, a deep one
        /// first. With none, off the road for <see cref="OffRoadShare"/> of the lots, as <see cref="At"/>.</summary>
        internal static bool AtRoad(CoverRules rules, uint seed, int cx, int cz, double[] roadXZ, int n, out Site site, out bool onRoad)
        {
            site = default;
            onRoad = false;
            if (!Rolls(seed, cx, cz)) return false;
            int best = -1;
            bool bestDeep = false;
            double bestLot = 0;
            for (int i = 0; i < n; i++)
            {
                double x = roadXZ[2 * i], z = roadXZ[2 * i + 1];
                if (!(rules.Field(x, z, 1) >= 0.5 || rules.Field(x + 6, z, 1) >= 0.5 || rules.Field(x - 6, z, 1) >= 0.5
                      || rules.Field(x, z + 6, 1) >= 0.5 || rules.Field(x, z - 6, 1) >= 0.5)) continue;
                bool deep = rules.Deep(x, z, 1);
                double lot = Unit(seed, cx, cz, 20 + i);
                if (best >= 0 && (bestDeep && !deep || bestDeep == deep && lot >= bestLot)) continue;
                best = i;
                bestDeep = deep;
                bestLot = lot;
            }
            if (best >= 0)
            {
                site = Make(seed, cx, cz, roadXZ[2 * best], roadXZ[2 * best + 1]);
                onRoad = true;
                return true;
            }
            if (Unit(seed, cx, cz, 5) >= OffRoadShare || !At(rules, seed, cx, cz, out site)) return false;
            site.OffRoad = true;
            return true;
        }

        /// <summary>A road point (fix-6 F2).</summary>
        internal struct RoadPoint
        {
            internal double X, Y, Z;
        }

        /// <summary>A road point kept within this, flat, and this much in height, stands for another.</summary>
        internal const double RoadApart = 6, RoadHigh = 3;

        internal static bool TooNear(double x, double y, double z, double px, double py, double pz) =>
            (x - px) * (x - px) + (z - pz) * (z - pz) < RoadApart * RoadApart && Math.Abs(y - py) < RoadHigh;

        /// <summary>Keeps the point unless a kept one stands for it: two lanes of a street come to about one line.</summary>
        internal static bool Thin(List<RoadPoint> kept, double x, double y, double z)
        {
            for (int i = 0; i < kept.Count; i++)
                if (TooNear(kept[i].X, kept[i].Y, kept[i].Z, x, y, z)) return false;
            kept.Add(new RoadPoint { X = x, Y = y, Z = z });
            return true;
        }

        /// <summary>A site at a given point: the kind and workers its cell would have.</summary>
        internal static Site AtPoint(uint seed, double x, double z) =>
            Make(seed, (int)Math.Floor(x / Cell), (int)Math.Floor(z / Cell), x, z);

        private static Site Make(uint seed, int cx, int cz, double x, double z)
        {
            double what = Unit(seed, cx, cz, 1);
            int kind = what < 0.55 ? Mops : what < 0.75 ? Engine : Both;
            return new Site
            {
                Cx = cx, Cz = cz, X = x, Z = z, Far = CoverRules.Distance(x, z), Kind = kind,
                // The first of an engine's holds its hose.
                Workers = kind == Mops ? 2 + (Unit(seed, cx, cz, 2) < 0.5 ? 1 : 0) : kind == Both ? 4 : 3,
            };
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
        /// all who are within <see cref="GiveFar"/>; <paramref name="full"/>: the caps are nearly reached. While there is room, a
        /// site goes only past <see cref="GiveFar"/>. Never while a camera sees it.</summary>
        internal static bool GivesUp(bool seen, double nearest, double behindFor, bool full, double lead = 0) =>
            !seen && (nearest > GiveFar + lead
                      || full && (nearest > GiveFull + lead || nearest > GiveBehind && behindFor >= BehindSeconds));

        /// <summary>The order of a site's patches, least first: the nearer, but a big one before a small one near by.</summary>
        internal static double PatchKey(double away, double r) => away - 4 * Math.Min(r, 3);

        /// <summary>Of a site's <paramref name="n"/> patches, the one to hose next: dirty, in reach and the nearest; -1: none.</summary>
        internal static int NearestDirty(double[] away, bool[] clean, bool[] inReach, int n)
        {
            int best = -1;
            for (int i = 0; i < n; i++)
                if (!clean[i] && inReach[i] && (best < 0 || away[i] < away[best])) best = i;
            return best;
        }

        /// <summary>How many work one patch or puddle at most: three on a big one.</summary>
        internal static int Hands(double r) => r >= 3 ? 3 : 2;

        /// <summary>What a crew does after a look round: 0 works on what it has, 1 takes what lies within 25 m, 2 what
        /// lies within 60 m (cover or puddles), 3 packs up.</summary>
        internal static int Next(bool dirty, int found25, int found60, int puddles60) =>
            dirty ? 0 : found25 > 0 ? 1 : found60 > 0 || puddles60 > 0 ? 2 : 3;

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
        internal static void Choose(IReadOnlyList<List<Candidate>> players, int standing, int engines, int workers, List<Site> into,
                                    int most, int workersMost, int enginesMost)
        {
            into.Clear();
            int longest = 0;
            for (int p = 0; p < players.Count; p++)
            {
                players[p].Sort(Nearest);
                longest = Math.Max(longest, players[p].Count);
            }
            var at = new int[players.Count];
            for (bool any = true; any && standing < most;)
            {
                any = false;
                for (int p = 0; p < players.Count && standing < most; p++)
                    while (at[p] < players[p].Count)
                    {
                        var site = players[p][at[p]++].Site;
                        any = true;
                        bool had = false;
                        for (int i = 0; i < into.Count && !had; i++) had = into[i].Cx == site.Cx && into[i].Cz == site.Cz;
                        bool engine = site.Kind != Mops;
                        if (had || engine && engines >= enginesMost || workers + site.Workers > workersMost) continue;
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
