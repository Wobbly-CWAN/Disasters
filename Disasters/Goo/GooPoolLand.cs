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
            /// <summary>Frames it has been in the near list since its landing.</summary>
            internal ushort NearFrames;
            // Its thing in the air: when it leaves, by which burst, whether that has been seen to, and the next to leave.
            internal readonly float[] ThrownAt = new float[BlobRules.Sites];
            internal readonly byte[] Burst = new byte[BlobRules.Sites];
            internal ushort Thrown, Sent;
            internal float NextThrow;
        }

        /// <summary>How many sites there are to one thing thrown to be seen: within <see cref="SeenNear"/> of a camera,
        /// within <see cref="SeenFar"/>, beyond.</summary>
        private static readonly uint[] SeenBy = { 1, 4, 12 };
        private const float SeenNear = 64f, SeenFar = 130f;

        /// <summary>Sites a thing landed on before their time, by tile: an evicted tile comes back with them.</summary>
        private static readonly Dictionary<long, ushort> Early = new Dictionary<long, ushort>(1024);

        /// <summary>Seconds a dirtied tile waits to be drawn after a landing, by detail.</summary>
        private static readonly float[] LandWaits = { 0.3f, 0.5f, 1.5f };
        private static int _fates;

        // For the log and the self-test.
        internal static int LandedSites, LandRedraws;
        internal static float LandWaitWorst;
        /// <summary>The log's line of the worst wait over a second.</summary>
        internal static string LandWaitWhere = "";

        internal static void LandReset()
        {
            Early.Clear();
            _fates = LandedSites = LandRedraws = 0;
            LandWaitWorst = 0;
            LandWaitWhere = "";
            NearDueMost = NearLateFrames = 0;
        }

        private static void LandSurveyed(Tile t)
        {
            GooCover.Lands.Moments(t.Pieces, t.PieceCount, GooCover.Rules, t.Tx, t.Tz, t.LandAt, t.ThrownAt, t.Burst);
            Early.TryGetValue(PoolRules.Key(t.Tx, t.Tz), out var early);
            t.Landed = (ushort)(early & LandRules.Held(t.Pieces, t.PieceCount));
            t.Promised = t.Seen = t.Thrown = t.Sent = 0;
            t.NextThrow = 0;
            t.DirtySince = t.LandedAt = 0;
            t.NearFrames = 0;
            t.Urgent = false;
            LandRules.Due(t.LandAt, GooCover.Since, ref t.Landed, out t.NextLand);
        }

        private static void LandFrame(Tile t)
        {
            if (GooCover.Since >= t.NextThrow) Throw(t);
            if (!(GooCover.Since >= t.NextLand)) return;
            int added = LandRules.Due(t.LandAt, GooCover.Since, ref t.Landed, out t.NextLand);
            if (added != 0) Show(t, added);
        }

        // A thing from the plant for each site whose burst is throwing, fewer the farther the site: it lands on it.
        private static void Throw(Tile t)
        {
            int due = LandRules.ToThrow(t.ThrownAt, GooCover.Since, t.Landed | t.Promised, ref t.Thrown, out t.NextThrow);
            if (due == 0) return;
            for (int site = 0; site < BlobRules.Sites; site++)
            {
                if (!LandRules.Has(due, site)) continue;
                int first = 0;
                while (first < t.PieceCount && LandRules.SiteOf(t.Pieces[first]) != site) first++;
                if (first >= t.PieceCount) continue;
                ref readonly var p = ref t.Pieces[first];
                float away = Nearest(new Vector3(p.X, p.Y, p.Z));
                uint seen = CoverRules.Hash(p.Bits, 0, 37);
                if (seen % SeenBy[away <= SeenNear ? 0 : away <= SeenFar ? 1 : 2] != 0) continue;
                var to = PlaceOn(p, 0.3);
                float size = Mathf.Clamp(2f + 3.5f * p.R / (float)BlobRules.RadiusMost[BlobRules.Big], 2f, 5.5f);
                bool tailed = away <= SeenNear || (seen >> 8) % 3 == 0;
                if (GooErupt.Lander(GooClog.Mouth(GooCover.Lands.Chimney(t.Burst[site])), to, t.ThrownAt[site], t.LandAt[site], size, tailed,
                                    t.Tx, t.Tz, site))
                {
                    LandRules.Promise(t.LandAt, ref t.Promised, ref t.NextLand, site, t.LandAt[site]);
                    t.Sent |= (ushort)(1 << site);
                    if (away <= SeenNear) GooErupt.LandersNear++;
                }
                else if (away <= SeenNear) GooErupt.Unseen++;
            }
        }

        private static float Nearest(Vector3 at)
        {
            float least = float.MaxValue;
            for (int i = 0; i < GooCover.EyeCount; i++) least = Mathf.Min(least, (GooCover.Eyes[i] - at).sqrMagnitude);
            return least < float.MaxValue ? Mathf.Sqrt(least) : least;
        }

        // A place on a piece, within so much of its radius of its middle.
        private static Vector3 PlaceOn(in BlobRules.Piece p, double within)
        {
            BlobRules.Basis(p.Nx, p.Ny, p.Nz, out var ux, out var uy, out var uz, out var vx, out var vY, out var vz);
            uint h = CoverRules.Hash(p.Bits, _fates++, 31);
            double a = (h & 0xffff) / 65536.0 * 2 * Math.PI, r = within * p.R * ((h >> 16) / 65536.0);
            double c = Math.Cos(a) * r, s = Math.Sin(a) * r;
            return new Vector3((float)(p.X + ux * c + vx * s), (float)(p.Y + uy * c + vY * s), (float)(p.Z + uz * c + vz * s));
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
            if (t.Detail == MergeRules.Fine && t.LandedAt <= 0) t.LandedAt = Time.time;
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
            if (t.LandedAt > 0)
            {
                float wait = Time.time - t.LandedAt;
                if (wait > 1f)
                {
                    string line = FormattableString.Invariant(
                        $"cover near: tile ({t.Tx}, {t.Tz}) drawn {wait:F2} s after its landing, {t.NearFrames} frames in the near list, detail {t.Detail}, urgent {t.Urgent}, {Away(t):F0} m");
                    Plugin.Write.LogInfo(line);
                    if (wait > LandWaitWorst) LandWaitWhere = line;
                }
                LandWaitWorst = Mathf.Max(LandWaitWorst, wait);
            }
            t.DirtySince = t.LandedAt = 0;
            t.NearFrames = 0;
            t.Urgent = false;
            t.Seen = t.Landed;
        }

        private static Tile Looked(int tx, int tz)
        {
            var t = Find(tx, tz);
            return t != null && t.Cover && t.Surveyed ? t : null;
        }

        /// <summary>Seconds later that the far sheet may be green for a thing that finds none at its arrival.</summary>
        private const double FarLate = 4;
        // Round a point with no tile: eight ways at 16, 32 and 48 m.
        private static readonly Vector2[] Ring = FarRing();

        private static Vector2[] FarRing()
        {
            var ring = new Vector2[24];
            for (int i = 0; i < ring.Length; i++)
            {
                float a = (i % 8) * Mathf.PI / 4f, r = 16f * (1 + i / 8);
                ring[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
            }
            return ring;
        }

        private static bool Water(float x, float z) => Ground.Lake(x, z) || Weather.ModSea.Depth(x, z) > 0.5;

        // The point, else one round it, on dry ground where the far sheet is green at that time; the point moves there.
        private static bool FarGreen(ref float x, ref float z, double at)
        {
            for (int i = -1; i < Ring.Length; i++)
            {
                float qx = i < 0 ? x : x + Ring[i].x, qz = i < 0 ? z : z + Ring[i].y;
                if (GooCover.FieldAt(qx, qz, at) < 0.5 || Water(qx, qz)) continue;
                x = qx;
                z = qz;
                return true;
            }
            return false;
        }

        /// <summary>Where a thing comes down that is at height <paramref name="top"/> now, going up at <paramref name="vy"/>, and
        /// would reach the plant's ground at (<paramref name="x"/>, <paramref name="z"/>). A site it claims is promised to it.
        /// None: nothing there can take it, and <paramref name="why"/> says why: 1 a tile with nothing in reach, 2 no tile
        /// and no green, 3 water with no slick, 4 its place is higher than it is, 5 the tile near a camera is not looked at
        /// yet. With Far, 6: the sheet is green only a while after it is there.</summary>
        internal static Fate CoverFate(float x, float z, float top, float vy, float reach, bool small, double since,
                                       out Vector3 to, out int tx, out int tz, out int site, out byte why)
        {
            why = 0;
            to = default;
            tx = tz = site = 0;
            var rules = GooCover.Rules;
            if (rules == null) return Fate.None;
            // The latest a site may land and still be there before the thing: by the lowest ground.
            double soon = since + LandRules.Fall(Math.Max(0, top - 71f), vy) + 1;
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
                    int coming = 0;
                    for (int s = 0; s < BlobRules.Sites; s++)
                        if (!LandRules.Has(t.Landed, s) && t.LandAt[s] <= soon) coming |= 1 << s;
                    found = LandRules.Lying(t.Pieces, t.PieceCount, t.Landed, rules, Level(t), x, z, top, ref gooAway, coming, t.LandAt, since, vy);
                    if (found >= 0) { goo = t; gooPiece = found; }
                }
            if (smallTile != null) { claim = smallTile; claimPiece = smallPiece; }
            bool farGoo = false, water = false, room = false, late = false;
            float px = x, pz = z;
            if (claim == null && goo == null)
            {
                water = Water(x, z);
                if (!tile)
                {
                    double arrive = since + LandRules.Fall(Math.Max(0, top - 71f), vy);
                    farGoo = FarGreen(ref x, ref z, arrive);
                    if (!farGoo) farGoo = late = FarGreen(ref x, ref z, arrive + FarLate);
                    // The green is on dry ground.
                    if (farGoo) water = false;
                }
                // With no room for a new slick, into one a little farther.
                if (water) room = GooView.SlickRoom(ref x, ref z) || GooView.SlickRoom(ref x, ref z, 40f);
            }
            var fate = LandRules.Order(small, claim != null, goo != null, tile, farGoo, water, room);
            if (fate == Fate.Claim || fate == Fate.Goo)
            {
                var t = fate == Fate.Claim ? claim : goo;
                ref readonly var p = ref t.Pieces[fate == Fate.Claim ? claimPiece : gooPiece];
                to = PlaceOn(p, fate == Fate.Claim ? 0.3 : 0.5);
                if (to.y >= top) { why = 4; return Fate.None; }
                tx = t.Tx;
                tz = t.Tz;
                site = LandRules.SiteOf(p);
                float there = (float)(since + LandRules.Fall(top - to.y, vy));
                if (fate == Fate.Claim) LandRules.Promise(t.LandAt, ref t.Promised, ref t.NextLand, site, there);
                else if (!LandRules.Has(t.Landed, site) && t.LandAt[site] > there)
                {
                    // It comes down on a site still on its way: that is there no later than the thing.
                    t.LandAt[site] = there;
                    t.NextLand = Mathf.Min(t.NextLand, there);
                }
            }
            else if (fate == Fate.Far)
                to = new Vector3(x, Ground.Terrain(x, z, out var h) ? (float)h : x > -770.8f && x < -715.1f && z > -282.3f && z < -167.8f ? 115.3f : 71f, z);
            else if (fate == Fate.Slick)
                to = new Vector3(x, Ground.Lake(x, z) ? (float)Ground.Level(x, z) : (float)Weather.ModSea.Surface(x, z), z);
            if (fate == Fate.None)
                why = (byte)(water ? 3 : tile ? 1 : Flat(px, pz) <= GooCover.Reach ? 5 : 2);
            else if (to.y >= top)
            {
                why = 4;
                return Fate.None;
            }
            else if (late && fate == Fate.Far) why = 6;
            return fate;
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

        /// <summary>The thing bound for a site ended on a wall: the site lands at its own moment, with nothing coming.</summary>
        internal static void CoverUnpromise(int tx, int tz, int site)
        {
            var t = Looked(tx, tz);
            if (t != null && !LandRules.Has(t.Landed, site)) t.Promised &= (ushort)~(1 << site);
        }

        /// <summary>A site's pieces, each as its middle and radius; how many, 0 when its tile is not there.</summary>
        internal static int CoverPieces(int tx, int tz, int site, Vector4[] into)
        {
            var t = Looked(tx, tz);
            if (t == null) return 0;
            int n = 0;
            for (int i = 0; i < t.PieceCount && n < into.Length; i++)
            {
                ref readonly var p = ref t.Pieces[i];
                if (LandRules.SiteOf(p) == site) into[n++] = new Vector4(p.X, p.Y, p.Z, p.R);
            }
            return n;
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

        /// <summary>For the self-test's pictures: a site with a thing from the plant in the air, on a near tile, so far from a
        /// place (flat), that lands in so many seconds, the nearest such; with <paramref name="bare"/> one with no landed
        /// goo within 6 m.</summary>
        internal static bool CoverComingBare(Vector3 near, float nearest, float within, double least, double most, bool bare,
                                             out Vector3 at, out double arrive)
        {
            at = default;
            arrive = 0;
            float best = within * within;
            foreach (var t in Slots)
            {
                if (t == null || !t.Used || !t.Cover || !t.Surveyed || t.Detail != MergeRules.Fine) continue;
                for (int i = 0; i < t.PieceCount; i++)
                {
                    ref readonly var p = ref t.Pieces[i];
                    int s = LandRules.SiteOf(p);
                    if (!LandRules.Has(t.Sent, s) || LandRules.Has(t.Landed, s)) continue;
                    double left = t.LandAt[s] - GooCover.Since;
                    float dx = p.X - near.x, dz = p.Z - near.z, away = dx * dx + dz * dz;
                    if (left < least || left > most || away > best || away < nearest * nearest) continue;
                    var here = new Vector3(p.X, p.Y, p.Z);
                    if (bare && LandedBy(here, 6f)) continue;
                    best = away;
                    at = here;
                    arrive = t.LandAt[s];
                }
            }
            return arrive > 0;
        }

        private static bool LandedBy(Vector3 at, float within)
        {
            foreach (var t in Slots)
            {
                if (t == null || !t.Used || !t.Cover || !t.Surveyed) continue;
                for (int i = 0; i < t.PieceCount; i++)
                {
                    ref readonly var p = ref t.Pieces[i];
                    float dx = p.X - at.x, dz = p.Z - at.z;
                    if (dx * dx + dz * dz <= within * within && LandRules.Has(t.Landed, LandRules.SiteOf(p))) return true;
                }
            }
            return false;
        }
    }
}
