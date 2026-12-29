using System;
using System.Collections.Generic;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>Landings on the cover's tiles (plan-goo-15): which sites have landed, when the others will, and where a
    /// falling thing comes down. A landing shows a whole site's pieces at once.</summary>
    internal static partial class GooPool
    {
        private sealed partial class Tile
        {
            // By site: its moment after the blow, whether it shows, is taken by a thing in the air, and is in the mesh.
            internal readonly float[] LandAt = new float[BlobRules.Sites];
            internal ushort Landed, Promised, Seen;
            internal float NextLand = float.PositiveInfinity, DirtySince, LandedAt;
            internal bool Urgent;
        }

        /// <summary>Sites a thing landed on before their time, by tile: an evicted tile comes back with them.</summary>
        private static readonly Dictionary<long, ushort> Early = new Dictionary<long, ushort>(1024);

        /// <summary>Seconds a dirtied tile waits to be drawn after a landing, by detail.</summary>
        private static readonly float[] LandWaits = { 0f, 0.5f, 1.5f };
        private static int _fates;

        // For the log and the self-test.
        internal static int LandedSites, LandRedraws;
        internal static float LandWaitWorst;

        internal static void LandReset()
        {
            Early.Clear();
            _fates = LandedSites = LandRedraws = 0;
            LandWaitWorst = 0;
        }

        private static void LandSurveyed(Tile t)
        {
            GooCover.Lands.Moments(t.Pieces, t.PieceCount, GooCover.Rules, t.Tx, t.Tz, t.LandAt);
            Early.TryGetValue(PoolRules.Key(t.Tx, t.Tz), out var early);
            t.Landed = (ushort)(early & LandRules.Held(t.Pieces, t.PieceCount));
            t.Promised = t.Seen = 0;
            t.DirtySince = t.LandedAt = 0;
            t.Urgent = false;
            LandRules.Due(t.LandAt, GooCover.Since, ref t.Landed, out t.NextLand);
        }

        private static void LandFrame(Tile t)
        {
            if (!(GooCover.Since >= t.NextLand)) return;
            int added = LandRules.Due(t.LandAt, GooCover.Since, ref t.Landed, out t.NextLand);
            if (added != 0) Show(t, added);
        }

        // The sites are in the field now: this tile and those their pieces reach into are to be drawn.
        private static void Show(Tile t, int added)
        {
            int early = added & t.Promised;
            if (early != 0)
            {
                long key = PoolRules.Key(t.Tx, t.Tz);
                Early.TryGetValue(key, out var was);
                Early[key] = (ushort)(was | early);
            }
            float ox = t.Tx * 16f, oz = t.Tz * 16f;
            int reached = 0;
            for (int i = 0; i < t.PieceCount; i++)
            {
                ref readonly var p = ref t.Pieces[i];
                if (!LandRules.Has(added, LandRules.SiteOf(p))) continue;
                float reach = p.R + (float)MergeRules.JoinMost, x = p.X - ox, z = p.Z - oz;
                for (int dx = x - reach < 0 ? -1 : 0; dx <= (x + reach > 16 ? 1 : 0); dx++)
                    for (int dz = z - reach < 0 ? -1 : 0; dz <= (z + reach > 16 ? 1 : 0); dz++)
                        reached |= 1 << (3 * (dx + 1) + dz + 1);
            }
            for (int s = 0; s < BlobRules.Sites; s++)
                if (LandRules.Has(added, s)) LandedSites++;
            if (Flat(ox + 8, oz + 8) <= GooCover.FineWithin && t.LandedAt <= 0) t.LandedAt = Time.time;
            for (int n = 0; n < 9; n++)
            {
                if ((reached >> n & 1) == 0) continue;
                var one = n == 4 ? t : Find(t.Tx + n / 3 - 1, t.Tz + n % 3 - 1);
                if (one == null || !one.Cover || !one.Surveyed || one.CoverDirty) continue;
                one.CoverDirty = true;
                one.DirtySince = Time.time;
            }
        }

        private static bool Waits(Tile t) => t.DirtySince > 0 && Time.time - t.DirtySince < LandWaits[t.Detail];

        // At the end of a tile's mesh.
        private static void EmitDone(Tile t)
        {
            if (t.DirtySince > 0) LandRedraws++;
            if (t.LandedAt > 0) LandWaitWorst = Mathf.Max(LandWaitWorst, Time.time - t.LandedAt);
            t.DirtySince = t.LandedAt = 0;
            t.Urgent = false;
            t.Seen = t.Landed;
        }

        private static Tile Looked(int tx, int tz)
        {
            var t = Find(tx, tz);
            return t != null && t.Cover && t.Surveyed ? t : null;
        }

        /// <summary>Where a thing comes down that is at height <paramref name="top"/> now, going up at <paramref name="vy"/>, and
        /// would reach the plant's ground at (<paramref name="x"/>, <paramref name="z"/>). A site it claims is promised to it.
        /// None: nothing there can take it.</summary>
        internal static Fate CoverFate(float x, float z, float top, float vy, float reach, bool small, double since,
                                       out Vector3 to, out int tx, out int tz, out int site)
        {
            to = default;
            tx = tz = site = 0;
            var rules = GooCover.Rules;
            if (rules == null) return Fate.None;
            bool tile = Looked(Mathf.FloorToInt(x / 16f), Mathf.FloorToInt(z / 16f)) != null;
            Tile claim = null, goo = null;
            int claimPiece = -1, gooPiece = -1;
            double claimAway = reach * reach, gooAway = reach * reach, smallAway = reach * reach;
            Tile smallTile = null;
            int smallPiece = -1;
            int x1 = Mathf.FloorToInt((x + reach + 2) / 16f), z1 = Mathf.FloorToInt((z + reach + 2) / 16f);
            for (int i = Mathf.FloorToInt((x - reach - 2) / 16f); i <= x1; i++)
                for (int j = Mathf.FloorToInt((z - reach - 2) / 16f); j <= z1; j++)
                {
                    var t = Looked(i, j);
                    if (t == null) continue;
                    int taken = t.Landed | t.Promised;
                    int found = LandRules.Unlanded(t.Pieces, t.PieceCount, taken, x, z, top, false, ref claimAway);
                    if (found >= 0) { claim = t; claimPiece = found; }
                    if (small)
                    {
                        found = LandRules.Unlanded(t.Pieces, t.PieceCount, taken, x, z, top, true, ref smallAway);
                        if (found >= 0) { smallTile = t; smallPiece = found; }
                    }
                    found = LandRules.Lying(t.Pieces, t.PieceCount, t.Landed, rules, Level(t), x, z, top, ref gooAway);
                    if (found >= 0) { goo = t; gooPiece = found; }
                }
            if (smallTile != null) { claim = smallTile; claimPiece = smallPiece; }
            bool farGoo = false, water = false, room = false;
            if (claim == null && goo == null)
            {
                water = Ground.Lake(x, z) || Weather.ModSea.Depth(x, z) > 0.5;
                farGoo = !tile && !water && GooCover.FieldAt(x, z, since + LandRules.Fall(Math.Max(0, top - 71f), vy)) >= 0.5;
                if (water) room = GooView.SlickRoom(ref x, ref z);
            }
            var fate = LandRules.Order(small, claim != null, goo != null, tile, farGoo, water, room);
            if (fate == Fate.Claim || fate == Fate.Goo)
            {
                var t = fate == Fate.Claim ? claim : goo;
                ref readonly var p = ref t.Pieces[fate == Fate.Claim ? claimPiece : gooPiece];
                BlobRules.Basis(p.Nx, p.Ny, p.Nz, out var ux, out var uy, out var uz, out var vx, out var vY, out var vz);
                uint h = CoverRules.Hash(p.Bits, _fates++, 31);
                double a = (h & 0xffff) / 65536.0 * 2 * Math.PI, r = (fate == Fate.Claim ? 0.3 : 0.5) * p.R * ((h >> 16) / 65536.0);
                double c = Math.Cos(a) * r, s = Math.Sin(a) * r;
                to = new Vector3((float)(p.X + ux * c + vx * s), (float)(p.Y + uy * c + vY * s), (float)(p.Z + uz * c + vz * s));
                if (to.y >= top) return Fate.None;
                tx = t.Tx;
                tz = t.Tz;
                site = LandRules.SiteOf(p);
                if (fate == Fate.Claim)
                    LandRules.Promise(t.LandAt, ref t.Promised, ref t.NextLand, site, (float)(since + LandRules.Fall(top - to.y, vy)));
            }
            else if (fate == Fate.Far)
                to = new Vector3(x, Ground.Terrain(x, z, out var h) ? (float)h : x > -770.8f && x < -715.1f && z > -282.3f && z < -167.8f ? 115.3f : 71f, z);
            else if (fate == Fate.Slick)
                to = new Vector3(x, Ground.Lake(x, z) ? (float)Ground.Level(x, z) : (float)Weather.ModSea.Surface(x, z), z);
            return fate != Fate.None && to.y < top ? fate : Fate.None;
        }

        /// <summary>A blob's landing: the nearest site not yet landed lands now.</summary>
        internal static void CoverClaim(Vector3 at, float reach, double since)
        {
            if (GooCover.Rules == null) return;
            Tile claim = null;
            int piece = -1;
            double away = reach * reach;
            int x1 = Mathf.FloorToInt((at.x + reach + 2) / 16f), z1 = Mathf.FloorToInt((at.z + reach + 2) / 16f);
            for (int i = Mathf.FloorToInt((at.x - reach - 2) / 16f); i <= x1; i++)
                for (int j = Mathf.FloorToInt((at.z - reach - 2) / 16f); j <= z1; j++)
                {
                    var t = Looked(i, j);
                    if (t == null) continue;
                    int found = LandRules.Unlanded(t.Pieces, t.PieceCount, t.Landed | t.Promised, at.x, at.z, at.y + 2f, false, ref away);
                    if (found >= 0) { claim = t; piece = found; }
                }
            if (claim != null)
                LandRules.Promise(claim.LandAt, ref claim.Promised, ref claim.NextLand, LandRules.SiteOf(claim.Pieces[piece]), (float)since);
        }

        /// <summary>The thing bound for a claimed site is there: the site shows, now if it did not already. A tile that has
        /// gone meanwhile gets it when it comes back.</summary>
        internal static void CoverArrived(int tx, int tz, int site)
        {
            var t = Looked(tx, tz);
            if (t == null)
            {
                long key = PoolRules.Key(tx, tz);
                Early.TryGetValue(key, out var was);
                Early[key] = (ushort)(was | 1 << site);
                return;
            }
            if (LandRules.Has(t.Landed, site) || float.IsPositiveInfinity(t.LandAt[site])) return;
            t.Promised |= (ushort)(1 << site);
            t.Landed |= (ushort)(1 << site);
            Show(t, 1 << site);
        }

        /// <summary>1: the site has landed; 0: not; -1: its tile is not there to say.</summary>
        internal static int CoverLanded(int tx, int tz, int site)
        {
            var t = Looked(tx, tz);
            return t == null ? -1 : LandRules.Has(t.Landed, site) ? 1 : 0;
        }

        /// <summary>The site is in its tile's mesh, or there is no mesh to wait for.</summary>
        internal static bool CoverSeen(int tx, int tz, int site)
        {
            var t = Looked(tx, tz);
            return t == null || LandRules.Has(t.Seen, site);
        }

        /// <summary>A thing sits there near a camera: its tile is drawn first.</summary>
        internal static void CoverUrgent(int tx, int tz)
        {
            var t = Looked(tx, tz);
            if (t != null) t.Urgent = true;
        }

        /// <summary>For the self-test: the surveyed tiles, and those whose landed sites are not the sites with pieces.</summary>
        internal static void CoverLandState(out int tiles, out int unlanded)
        {
            tiles = unlanded = 0;
            foreach (var t in Slots)
            {
                if (t == null || !t.Used || !t.Cover || !t.Surveyed) continue;
                tiles++;
                if (t.Landed != LandRules.Held(t.Pieces, t.PieceCount)) unlanded++;
            }
        }

        /// <summary>For the self-test's close-up: a promised site near a place that lands in so many seconds.</summary>
        internal static bool CoverComing(Vector3 near, float within, double least, double most, out Vector3 at, out double arrive)
        {
            at = default;
            arrive = 0;
            float best = within * within;
            foreach (var t in Slots)
            {
                if (t == null || !t.Used || !t.Cover || !t.Surveyed) continue;
                for (int i = 0; i < t.PieceCount; i++)
                {
                    ref readonly var p = ref t.Pieces[i];
                    int s = LandRules.SiteOf(p);
                    if (!LandRules.Has(t.Promised, s) || LandRules.Has(t.Landed, s)) continue;
                    double left = t.LandAt[s] - GooCover.Since;
                    var here = new Vector3(p.X, p.Y, p.Z);
                    float away = (here - near).sqrMagnitude;
                    if (left < least || left > most || away > best) continue;
                    best = away;
                    at = here;
                    arrive = t.LandAt[s];
                }
            }
            return arrive > 0;
        }
    }
}
