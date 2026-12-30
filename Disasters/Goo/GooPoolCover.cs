using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>The pool's tiles under the cover (plan-goo-10): which there are round the cameras, what rays find under each
    /// of their sites, and the pieces that lie there, a mesh a tile. One tile is looked at at a time.</summary>
    internal static partial class GooPool
    {
        /// <summary>Slots the cover leaves for puddles elsewhere.</summary>
        private const int Spare = 40;
        private const int MostCover = MostSlots - Spare;
        private const int Span = 14, Tries = 24, Checks = 8;
        private const float Sky = 600f, Down = 700f;
        /// <summary>A rim's ray starts this far over the middle's plane and is this long; a second look starts this far under
        /// the first hit and is this long.</summary>
        private const float RimUp = 0.8f, RimLong = 1.6f, Under = 0.3f, UnderLong = 60f;
        /// <summary>Metres a big reaches at most from its middle, and more: who may hold a point.</summary>
        private const float Reaches = (float)BlobRules.Reaches;
        private const int EmitsAFrame = 4;
        /// <summary>From a tile's middle to its corner.</summary>
        private const double Corner = 11.4;

        // Tile offsets round a camera, nearest first, two numbers each.
        private static readonly int[] Offsets = Round();
        private static readonly int[] Cursor = new int[8];
        private static int _turn, _check, _hold, _emitAt, _raysNow, _building;
        private static Tile _surveying;
        private static double _reach;
        private static bool _forCover;

        // A tile's mesh, and a site's hits: nothing is made per frame.
        private const int MeshVertices = MergeRules.MostVertices > BlobRules.MostVertices ? MergeRules.MostVertices : BlobRules.MostVertices,
            MeshIndices = MergeRules.MostIndices > BlobRules.MostIndices ? MergeRules.MostIndices : BlobRules.MostIndices;
        private static readonly float[] CoverPoints = new float[3 * MeshVertices], CoverNormals = new float[3 * MeshVertices],
            CoverUv = new float[MeshVertices];
        private static readonly int[] CoverTriangles = new int[MeshIndices];
        private static readonly double[] Hits = new double[3 * (1 + BlobRules.MostRim)];

        // The wiped bytes of tiles that have left, by the tile's key: a wiped piece comes back wiped. Each machine's own.
        private static readonly Dictionary<long, byte[]> Wiped = new Dictionary<long, byte[]>();
        private static readonly Stack<byte[]> WipedSpare = new Stack<byte[]>();
        internal const int MostWiped = 1500;
        private static bool _wipedTold;

        private static void Remember(Tile t)
        {
            if (!t.Surveyed) return;
            long key = PoolRules.Key(t.Tx, t.Tz);
            bool wiped = false;
            for (int i = 0; i < t.Left.Length && !wiped; i++) wiped = t.Left[i] < 255;
            if (!Wiped.TryGetValue(key, out var kept))
            {
                if (!wiped) return;
                if (Wiped.Count >= MostWiped)
                {
                    if (!_wipedTold) Plugin.Write.LogInfo($"goo: over {MostWiped} cleaned tiles, the rest are forgotten");
                    _wipedTold = true;
                    return;
                }
                Wiped[key] = kept = WipedSpare.Count > 0 ? WipedSpare.Pop() : new byte[BlobRules.MostPieces];
            }
            else if (!wiped)
            {
                Wiped.Remove(key);
                WipedSpare.Push(kept);
                return;
            }
            Array.Copy(t.Left, kept, kept.Length);
        }

        /// <summary>A new leak or the end of one: nothing is remembered.</summary>
        internal static void ForgetWiped()
        {
            foreach (var kept in Wiped.Values) WipedSpare.Push(kept);
            Wiped.Clear();
            _wipedTold = false;
        }

        /// <summary>Tiles under the cover.</summary>
        internal static int CoverTiles { get; private set; }

        private static int[] Round()
        {
            const int side = 2 * Span + 1;
            var keys = new int[side * side];
            var at = new int[side * side];
            for (int i = 0; i < at.Length; i++)
            {
                int x = i % side - Span, z = i / side - Span;
                keys[i] = x * x + z * z;
                at[i] = i;
            }
            Array.Sort(keys, at);
            var offsets = new int[2 * side * side];
            for (int i = 0; i < at.Length; i++)
            {
                offsets[2 * i] = at[i] % side - Span;
                offsets[2 * i + 1] = at[i] / side - Span;
            }
            return offsets;
        }

        // Flat, from the nearest camera.
        private static double Flat(double x, double z)
        {
            double least = double.MaxValue;
            for (int i = 0; i < GooCover.EyeCount; i++)
            {
                double dx = GooCover.Eyes[i].x - x, dz = GooCover.Eyes[i].z - z;
                least = Math.Min(least, dx * dx + dz * dz);
            }
            return Math.Sqrt(least);
        }

        private static float Away(Tile t)
        {
            var mid = new Vector3(t.Tx * 16 + 8, t.Mid, t.Tz * 16 + 8);
            float least = float.MaxValue;
            for (int i = 0; i < GooCover.EyeCount; i++) least = Mathf.Min(least, Vector3.Distance(GooCover.Eyes[i], mid));
            return least;
        }

        /// <summary>Levels, detail and places of the cover's tiles; then one new tile's sites, or the rest of the last one's;
        /// then a few tiles drawn.</summary>
        internal static void CoverFrame()
        {
            int eyes = GooCover.EyeCount;
            if (eyes == 0) return;
            _reach = Math.Min(GooCover.Reach, Math.Sqrt(MostCover * 256 / (Math.PI * eyes)));
            int covers = 0;
            for (int i = 0; i < MostSlots; i++)
            {
                var t = Slots[i];
                if (t == null || !t.Used || !t.Cover) continue;
                covers++;
                // By the far corner: once that is at a level, the whole tile is.
                int step = GooCover.LieStep;
                float away = Away(t);
                int look = away <= GooCover.WetWithin + (t.Look == 0 ? 4 : 0) ? 0 : away <= GooCover.MattBeyond + (t.Look <= 1 ? 4 : 0) ? 1 : 2;
                if (look != t.Look && t.CoverObject)
                {
                    var with = CoverLook(look);
                    if (with)
                    {
                        t.CoverObject.GetComponent<MeshRenderer>().sharedMaterial = with;
                        t.Look = look;
                    }
                }
                int detail = DetailAt(away, t.Detail);
                if (t.Surveyed) LandFrame(t);
                if (step == t.Step && detail == t.Detail) continue;
                if (detail == MergeRules.Fine && t.Detail != MergeRules.Fine && t.Surveyed && t.WallMark != GooWalls.Evicted) t.Reprobe = true;
                // Its pieces' size changes: so does the outline its neighbours see.
                if (step != t.Step && t.Surveyed) Redraw(t);
                // No longer a near wait; or a landing not yet drawn comes near and starts its near clock now.
                if (t.Detail == MergeRules.Fine && detail != MergeRules.Fine) { t.LandedAt = 0; t.NearFrames = 0; }
                else if (detail == MergeRules.Fine && t.CoverDirty && t.DirtySince > 0 && t.LandedAt <= 0) t.LandedAt = Time.time;
                t.Step = step;
                t.Detail = detail;
                t.CoverDirty = true;
            }
            CoverTiles = covers;
            for (int n = 0; n < Checks; n++)
            {
                _check = (_check + 1) % MostSlots;
                var t = Slots[_check];
                if (t == null || !t.Used || !t.Cover) continue;
                double x = t.Tx * 16 + 8, z = t.Tz * 16 + 8;
                if (Flat(x, z) <= _reach + 32 && Puddles.Ground(new Vector3((float)x, 0f, (float)z))) continue;
                Uncover(_check);
            }
            long began = Stopwatch.GetTimestamp();
            _raysNow = 0;
            if (_surveying != null) Survey(_surveying);
            else Next(eyes);
            WallFrame();
            if (_raysNow > 0)
            {
                double ms = (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
                GooCover.LookWorst = Math.Max(GooCover.LookWorst, ms);
                // Not for the first tile: that frame also compiles the code.
                if (ms > GooCover.SlowLookMs && GooCover.Made > 1) GooCover.RaysAFrame = Math.Min(GooCover.RaysAFrame, GooCover.SlowRays);
            }
            Draw();
        }

        // Detail by distance; a tile keeps the finer one for a few metres more, so it doesn't flicker at the border.
        private static int DetailAt(float away, int now)
        {
            if (away <= GooCover.FineWithin + (now == MergeRules.Fine ? 4 : 0)) return MergeRules.Fine;
            return away <= GooCover.MiddleWithin + (now <= MergeRules.Middle ? 8 : 0) ? MergeRules.Middle : MergeRules.Far;
        }

        // The nearest tile to a camera that the cover doesn't have, and the start of its sites.
        private static void Next(int eyes)
        {
            _turn = (_turn + 1) % eyes;
            var eye = GooCover.Eyes[_turn];
            int ex = Mathf.FloorToInt(eye.x / 16f), ez = Mathf.FloorToInt(eye.z / 16f), count = Offsets.Length / 2;
            for (int n = 0; n < Tries; n++)
            {
                int at = Cursor[_turn], ox = Offsets[2 * at], oz = Offsets[2 * at + 1];
                Cursor[_turn] = (at + 1) % count;
                if (Math.Sqrt(ox * ox + oz * oz) * 16 > _reach + 24)
                {
                    Cursor[_turn] = 0;
                    continue;
                }
                int tx = ex + ox, tz = ez + oz;
                var there = Find(tx, tz);
                if (there != null && there.Cover) continue;
                double x = tx * 16 + 8, z = tz * 16 + 8, dx = x - eye.x, dz = z - eye.z;
                if (dx * dx + dz * dz > _reach * _reach) continue;
                double far = CoverRules.Distance(x, z);
                if (GooCover.LieStep <= 0 || !Puddles.Ground(new Vector3((float)x, 0f, (float)z))) continue;
                _hold++;
                if (there == null && (CoverTiles >= MostCover || Tiles >= MostSlots) && !Evict(_reach))
                {
                    GooCover.NoSlot++;
                    return;
                }
                _forCover = true;
                int slot = Ensure(tx, tz);
                _forCover = false;
                if (slot < 0)
                {
                    GooCover.NoSlot++;
                    return;
                }
                var t = Slots[slot];
                t.Cover = true;
                t.Surveyed = false;
                t.Site = t.PieceCount = t.WallSite = 0;
                t.Reprobe = false;
                t.CoverDirty = false;
                if (t.Pieces == null) t.Pieces = new BlobRules.Piece[BlobRules.MostPieces];
                if (t.Ends == null) t.Ends = new byte[BlobRules.Sites * 5];
                if (t.Left == null) t.Left = new byte[BlobRules.MostPieces];
                BlobRules.Full(t.Left);
                if (Wiped.TryGetValue(PoolRules.Key(tx, tz), out var kept)) Array.Copy(kept, t.Left, kept.Length);
                // A tile with no puddle has no pool to rebuild.
                if (t.Count == 0 && !t.Object) t.Dirty = false;
                t.Far = far;
                t.Mid = eye.y;
                t.Step = GooCover.LieStep;
                t.Detail = DetailAt(Away(t), MergeRules.Far);
                CoverTiles++;
                _surveying = t;
                Survey(t);
                return;
            }
        }

        // Its sites one after another, until the frame's rays are used up.
        private static void Survey(Tile t)
        {
            var rules = GooCover.Rules;
            // Its sites, then their fillers.
            for (; t.Site < 2 * BlobRules.Sites; t.Site++)
            {
                if (_raysNow >= GooCover.RaysAFrame) return;
                if (t.Site < BlobRules.Sites) LookAt(t, rules, t.Site);
                else Fill(t, rules, t.Site - BlobRules.Sites);
            }
            if (!WallProbes(t)) return;
            _surveying = null;
            GooCover.Made++;
            float sum = 0;
            for (int i = 0; i < t.PieceCount; i++) sum += t.Pieces[i].Y;
            if (t.PieceCount > 0) t.Mid = sum / t.PieceCount;
            t.Surveyed = t.CoverDirty = true;
            LandSurveyed(t);
            Redraw(t);
            // Its pool mesh steps aside.
            if (t.Count > 0) t.Dirty = true;
        }

        /// <summary>Every looked-at tile is to be drawn again.</summary>
        internal static void CoverAllDirty()
        {
            foreach (var t in Slots)
            {
                if (t == null || !t.Used || !t.Cover || !t.Surveyed) continue;
                t.CoverDirty = true;
                // Its puddles may move between the pool mesh and the cover's.
                if (t.Count > 0) t.Dirty = true;
            }
        }

        // The tiles round one whose pieces came, went or changed size: their light outline may run through it.
        private static void Redraw(Tile t)
        {
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dz == 0) continue;
                    var beside = Find(t.Tx + dx, t.Tz + dz);
                    if (beside != null && beside.Cover && beside.Surveyed) beside.CoverDirty = true;
                }
        }

        private static bool Wanted(CoverRules rules, double x, double z, out double far, out double noise)
        {
            far = CoverRules.Distance(x, z);
            noise = rules.Noise(x, z);
            return noise < rules.Share(far);
        }

        private static bool Cast(Vector3 from, Vector3 way, float length, out RaycastHit hit)
        {
            _raysNow++;
            GooCover.Rays++;
            return Physics.Raycast(from, way, out hit, length, Ground.Solid, QueryTriggerInteraction.Ignore);
        }

        private static bool Wet(float x, float y, float z) =>
            Ground.Lake(x, z) || Weather.ModSea.Depth(x, z) > 0.5 && y < Weather.ModSea.Surface(x, z) - 0.3;

        // A big in the cell's middle; where it can't lie, four smalls; where a small can't, a dab.
        private static void LookAt(Tile t, CoverRules rules, int site)
        {
            var seed = GooCover.Seed;
            BlobRules.Place(seed, t.Tx, t.Tz, site, BlobRules.Big, 0, out var x, out var z, out var r, out var bits);
            int end = site * 5;
            Array.Clear(t.Ends, end, 5);
            if (!Wanted(rules, x, z, out var far, out var noise))
            {
                GooCover.NotWanted++;
                t.Ends[end] = (byte)Fail.NotWanted;
                return;
            }
            _eave = Vector3.zero;
            Fail big = Fail.NoHit;
            var bigHit = default(RaycastHit);
            if (Cast(new Vector3((float)x, Sky, (float)z), Vector3.down, Down, out var hit))
            {
                bigHit = hit;
                big = Look(t, rules, hit, BlobRules.Big, site * 4, (float)r, bits, far, noise);
            }
            else GooCover.NoHit++;
            t.Ends[end] = (byte)big;
            if (big == Fail.None) return;
            int smalls = 0;
            for (int quarter = 0; quarter < 4; quarter++)
            {
                BlobRules.Place(seed, t.Tx, t.Tz, site, BlobRules.Small, quarter, out x, out z, out r, out bits);
                if (!Wanted(rules, x, z, out far, out noise))
                {
                    GooCover.NotWanted++;
                    t.Ends[end + 1 + quarter] = (byte)Fail.NotWanted;
                    continue;
                }
                if (!Cast(new Vector3((float)x, Sky, (float)z), Vector3.down, Down, out hit))
                {
                    GooCover.NoHit++;
                    t.Ends[end + 1 + quarter] = (byte)Fail.NoHit;
                    continue;
                }
                int held = t.PieceCount;
                if (Look(t, rules, hit, BlobRules.Small, site * 4 + quarter, (float)r, bits, far, noise) == Fail.None)
                {
                    EaveOf(t, held);
                    smalls++;
                    t.Ends[end + 1 + quarter] = SmallKept;
                    continue;
                }
                BlobRules.Place(seed, t.Tx, t.Tz, site, BlobRules.Dab, quarter, out _, out _, out r, out bits);
                var dab = Look(t, rules, hit, BlobRules.Dab, site * 4 + quarter, (float)r, bits, far, noise);
                if (dab == Fail.None) EaveOf(t, held);
                t.Ends[end + 1 + quarter] = dab == Fail.None ? DabKept : (byte)dab;
            }
            if (big == Fail.OffPlane && smalls >= 2) GooCover.Keep(GooCover.Kerb, bigHit.point);
        }

        // A small at the far corner of the site's cell, where none of the tile's pieces lies yet.
        private static void Fill(Tile t, CoverRules rules, int site)
        {
            BlobRules.PlaceFill(GooCover.Seed, t.Tx, t.Tz, site, out var x, out var z, out var r, out var bits);
            if (!Wanted(rules, x, z, out var far, out var noise)) return;
            if (!Cast(new Vector3((float)x, Sky, (float)z), Vector3.down, Down, out var hit)) return;
            var at = hit.point;
            for (int i = 0; i < t.PieceCount; i++)
                if (BlobRules.Holds(t.Pieces[i], at.x, at.y, at.z, 1)) return;
            GooCover.Fills++;
            int slot = site * 4 + 3;
            if (Look(t, rules, hit, BlobRules.Small, slot, (float)r, bits, far, noise) == Fail.None)
            {
                GooCover.FillsKept++;
                return;
            }
            BlobRules.Place(GooCover.Seed, t.Tx, t.Tz, site, BlobRules.Dab, 3, out _, out _, out r, out bits);
            if (Look(t, rules, hit, BlobRules.Dab, slot, (float)r, bits, far, noise) == Fail.None) GooCover.FillsKept++;
        }

        // The last try's rim points with nothing or a step under them, and the way away from them (in the plane).
        private static int _bad;
        private static Vector3 _away;

        private enum Fail { None, NoHit, Steep, Moving, Wet, RimMiss, OffPlane, NotWanted }

        private const byte SmallKept = 20, DabKept = 21;

        /// <summary>How the sites of the looked-at tiles within a radius of a place ended: for the self-test's log.</summary>
        internal static string SiteEnds(Vector3 middle, float radius)
        {
            int reasons = (int)Fail.NotWanted + 1, sites = 0, bigs = 0, smalls = 0, dabs = 0, nothing = 0, unwanted = 0;
            int quarterSmall = 0, quarterDab = 0;
            int[] bigFailed = new int[reasons], quarterFailed = new int[reasons];
            foreach (var t in Slots)
            {
                if (t == null || !t.Used || !t.Cover || !t.Surveyed) continue;
                for (int site = 0; site < BlobRules.Sites; site++)
                {
                    double dx = t.Tx * 16 + site % BlobRules.Side * 4 + 2 - middle.x, dz = t.Tz * 16 + site / BlobRules.Side * 4 + 2 - middle.z;
                    if (dx * dx + dz * dz > radius * radius) continue;
                    sites++;
                    int end = site * 5, big = t.Ends[end];
                    if (big == (int)Fail.None) { bigs++; continue; }
                    if (big == (int)Fail.NotWanted) { unwanted++; continue; }
                    bigFailed[big]++;
                    bool small = false, dab = false;
                    for (int q = 1; q <= 4; q++)
                    {
                        int how = t.Ends[end + q];
                        if (how == SmallKept) { small = true; quarterSmall++; }
                        else if (how == DabKept) { dab = true; quarterDab++; }
                        else quarterFailed[how]++;
                    }
                    if (small) smalls++;
                    else if (dab) dabs++;
                    else nothing++;
                }
            }
            string Why(int[] counts)
            {
                var said = "";
                for (int i = 1; i < counts.Length; i++) said += $"{(i > 1 ? ", " : "")}{(Fail)i} {counts[i]}";
                return said;
            }
            return $"{sites} sites within {radius:F0} m: big {bigs}, small {smalls}, dab only {dabs}, nothing {nothing}, not wanted {unwanted}; " +
                   $"big failed on the {smalls + dabs + nothing} others: {Why(bigFailed)}; their quarters: small {quarterSmall}, dab {quarterDab}, " +
                   $"nothing by the last try: {Why(quarterFailed)}";
        }

        // One kind at the middle's hit: the piece is kept when what is under all of it is one plane. A second look from just
        // under what the first one found, for the ground under a tree's crown, a lamp's arm or a fence's top.
        private static Fail Look(Tile t, CoverRules rules, RaycastHit hit, int kind, int slot, float r, uint bits, double far,
                                 double noise)
        {
            var failed = TryAt(t, rules, hit, kind, slot, r, bits, far, noise);
            Count(failed);
            // At an edge or a step: once more, half a radius away from the side that had nothing under it.
            if ((failed == Fail.RimMiss || failed == Fail.OffPlane) && _bad > 0 && _away.sqrMagnitude > 0.04f)
            {
                GooCover.Nudges++;
                var n = hit.normal;
                var from = hit.point + n * RimUp + _away.normalized * (0.5f * r);
                var outward = -_away;
                int held = t.PieceCount;
                bool roof = failed == Fail.RimMiss && OnBuilding(hit);
                if (Cast(from, -n, RimLong, out var beside) && TryAt(t, rules, beside, kind, slot, r, bits, far, noise) == Fail.None)
                {
                    GooCover.NudgesKept++;
                    if (roof && t.PieceCount > held) Edge(t.Pieces[held], outward);
                    return Fail.None;
                }
            }
            // Steep too: a tree's crown or a rock's side, with ground under it.
            if (failed != Fail.RimMiss && failed != Fail.OffPlane && failed != Fail.Steep) return failed;
            var point = hit.point;
            if (OnBuilding(hit))
            {
                if (kind == BlobRules.Big && failed == Fail.RimMiss)
                {
                    GooCover.Keep(GooCover.Roof, point);
                    // For the site's smalls and dabs, should the big not come to lie.
                    _eave = -_away;
                }
                return failed;
            }
            GooCover.Second++;
            if (!Cast(point + Vector3.down * Under, Vector3.down, UnderLong, out var below)) return failed;
            if (TryAt(t, rules, below, kind, slot, r, bits, far, noise) != Fail.None) return failed;
            GooCover.SecondKept++;
            GooCover.Keep(GooCover.Thin, below.point);
            return Fail.None;
        }

        private static Vector3 _eave;

        private static bool OnBuilding(in RaycastHit hit)
        {
            if (_building == 0) _building = 1 << LayerMask.NameToLayer("Building");
            return (1 << hit.collider.gameObject.layer & _building) != 0;
        }

        // A small or dab kept at a site whose big hung over a roof's edge: that edge gets its curtain, once a site.
        private static void EaveOf(Tile t, int held)
        {
            if (_eave == Vector3.zero || t.PieceCount <= held) return;
            Edge(t.Pieces[held], _eave);
            _eave = Vector3.zero;
        }

        private static void Count(Fail failed)
        {
            if (failed == Fail.Steep) GooCover.Steep++;
            else if (failed == Fail.Moving) GooCover.Moving++;
            else if (failed == Fail.Wet) GooCover.Wet++;
            else if (failed == Fail.RimMiss) GooCover.RimMiss++;
            else if (failed == Fail.OffPlane) GooCover.OffPlane++;
        }

        private static Fail TryAt(Tile t, CoverRules rules, RaycastHit hit, int kind, int slot, float r, uint bits, double far,
                                  double noise)
        {
            var point = hit.point;
            var n = hit.normal;
            _bad = 0;
            _away = Vector3.zero;
            if (n.y < BlobRules.LeastUp) return Fail.Steep;
            // What can move carries no goo.
            if (hit.collider.attachedRigidbody) return Fail.Moving;
            if (Wet(point.x, point.y, point.z)) return Fail.Wet;
            Hits[0] = point.x;
            Hits[1] = point.y;
            Hits[2] = point.z;
            BlobRules.Basis(n.x, n.y, n.z, out var ux, out var uy, out var uz, out var vx, out var vy, out var vz);
            int rim = BlobRules.Rim[kind];
            double turn = BlobRules.Turn(bits);
            float tolerance = (float)BlobRules.Tolerance[kind];
            bool missed = false;
            for (int k = 0; k < rim; k++)
            {
                double a = turn + 2 * Math.PI * k / rim, c = Math.Cos(a) * r, s = Math.Sin(a) * r;
                var out_ = new Vector3((float)(ux * c + vx * s), (float)(uy * c + vy * s), (float)(uz * c + vz * s));
                if (!Cast(point + n * RimUp + out_, -n, RimLong, out var under))
                {
                    missed = true;
                    _bad++;
                    _away -= out_ / r;
                    continue;
                }
                var at = under.point;
                if (Mathf.Abs(Vector3.Dot(at - point, n)) > tolerance)
                {
                    _bad++;
                    _away -= out_ / r;
                }
                Hits[3 * k + 3] = at.x;
                Hits[3 * k + 4] = at.y;
                Hits[3 * k + 5] = at.z;
            }
            if (missed) return Fail.RimMiss;
            if (!BlobRules.Fit(Hits, rim + 1, BlobRules.Tolerance[kind], out var nx, out var ny, out var nz, out var px, out var py, out var pz,
                               out var off))
                return ny < BlobRules.LeastUp ? Fail.Steep : Fail.OffPlane;
            if (t.PieceCount >= t.Pieces.Length) return Fail.None;
            t.Pieces[t.PieceCount++] = new BlobRules.Piece
            {
                X = (float)px, Y = (float)py, Z = (float)pz, Nx = (float)nx, Ny = (float)ny, Nz = (float)nz, R = r,
                Noise = (float)noise, Lift = (float)off, Far = far, Bits = bits, Kind = (byte)kind, Slot = (byte)slot,
                Deep = rules.Patch(px, pz) < CoverRules.PatchUnder,
            };
            GooCover.Pieces[kind]++;
            return Fail.None;
        }

        // ------------------------------------------------------------------ drawing

        // The tiles that don't wait for the round, this frame's pick of them. Nothing is made per frame.
        private const int FirstMost = 12;
        private static readonly int[] FirstSlots = new int[MostSlots], FirstPick = new int[FirstMost];
        private static readonly float[] FirstSince = new float[MostSlots];
        private static readonly bool[] FirstUrgent = new bool[MostSlots];
        private static int _draws;

        // For the log: the most emits a frame's near tiles asked for, and the frames whose time ran out before them.
        internal static int NearDueMost, NearLateFrames;
        // The near tiles' waiting over the frames of the last second, said when one waited too long.
        private static float _saidAt, _oldest;
        private static int _frames, _urgentMost, _landedMost, _dueMost, _lates, _drawn, _wallsDrawn;

        private static void NearSay(float now, int urgent, int landed, float longest, int due, int done, bool late)
        {
            if (late) NearLateFrames++;
            NearDueMost = Math.Max(NearDueMost, due);
            if (landed > 0 || urgent > 0)
            {
                _frames++;
                _urgentMost = Math.Max(_urgentMost, urgent);
                _landedMost = Math.Max(_landedMost, landed);
                _oldest = Mathf.Max(_oldest, longest);
                _dueMost = Math.Max(_dueMost, due);
                _drawn += done;
                if (late) _lates++;
            }
            if (now - _saidAt < 1f) return;
            if (_oldest > GooCover.NearAfter)
                Plugin.Write.LogInfo(FormattableString.Invariant(
                    $"cover near, {now - _saidAt:F1} s: {_frames} frames with tiles waiting, up to {_urgentMost} urgent and {_landedMost} landed on, oldest {_oldest:F2} s, due up to {_dueMost}, {_drawn} tiles and {_wallsDrawn} wall panels drawn, {_lates} frames out of time"));
            _saidAt = now;
            _oldest = 0f;
            _frames = _urgentMost = _landedMost = _dueMost = _lates = _drawn = _wallsDrawn = 0;
        }

        // Up to a few tiles whose pieces changed within the frame's time for it: first the near ones something has just
        // landed on, oldest first, then the next in the slots' order. No rays.
        private static void Draw()
        {
            int done = 0;
            long began = Stopwatch.GetTimestamp();
            int waiting = 0, landedWaiting = 0, urgentWaiting = 0;
            float now = Time.time, longest = 0;
            for (int i = 0; i < MostSlots; i++)
            {
                var t = Slots[i];
                if (t == null || !t.Used || !t.Cover || !t.Surveyed || !t.CoverDirty) continue;
                bool landed = t.Detail == MergeRules.Fine && t.LandedAt > 0;
                float age = landed ? now - t.LandedAt : 0;
                // Landings close together share a redraw: a tile holds from its first.
                if (landed ? age < (t.Urgent ? 0.1f : LandWaits[MergeRules.Fine]) : !t.Urgent) continue;
                longest = Mathf.Max(longest, age);
                if (landed) landedWaiting++;
                if (t.Urgent) urgentWaiting++;
                if (t.NearFrames < ushort.MaxValue) t.NearFrames++;
                FirstSlots[waiting] = i;
                FirstSince[waiting] = landed ? t.LandedAt : t.DirtySince;
                FirstUrgent[waiting++] = t.Urgent;
            }
            // As many this frame as keeps the oldest near one within its second, whatever the frame rate.
            int due = LandRules.EmitsDue(landedWaiting, longest, Time.unscaledDeltaTime);
            double budget = due > EmitsAFrame ? GooCover.NearHardMs : longest > GooCover.NearAfter ? GooCover.NearBudgetMs : GooCover.EmitBudgetMs;
            // Every third frame the round has one first, so that the far ones go on, unless the near ones are behind.
            if (due <= EmitsAFrame && ++_draws % 3 == 0) DrawRound(ref done, 1, began, budget);
            int picked = LandRules.Oldest(FirstSince, FirstUrgent, waiting, FirstPick);
            int near = 0, k = 0;
            for (; k < picked && done < Math.Max(EmitsAFrame, due) && (done == 0 || Spent(began) < budget); k++)
            {
                var t = Slots[FirstSlots[FirstPick[k]]];
                if (!t.CoverDirty) continue;
                Emit(t);
                done++;
                near++;
            }
            bool late = k < picked && done < due;
            DrawRound(ref done, EmitsAFrame, began, budget);
            // The walls' panels have only what the tiles leave of the same number and time.
            _wallsDrawn += DrawWalls(done, began);
            NearSay(now, urgentWaiting, landedWaiting, longest, due, near, late);
        }

        private static double Spent(long began) => (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;

        // The next dirty tiles in the slots' order, until so many are done this frame; one a frame whatever the time.
        private static void DrawRound(ref int done, int most, long began, double budget)
        {
            for (int n = 0; n < MostSlots && done < most && (done == 0 || Spent(began) < budget); n++)
            {
                _emitAt = (_emitAt + 1) % MostSlots;
                var t = Slots[_emitAt];
                if (t == null || !t.Used || !t.Cover || !t.Surveyed || !t.CoverDirty || Waits(t)) continue;
                Emit(t);
                done++;
            }
        }

        private static double Level(Tile t) => (double)t.Step / CoverRules.Steps;

        /// <summary>The one material of goo on the ground: the cover's near look.</summary>
        internal static Material GroundLook
        {
            get
            {
                var look = CoverLook(0);
                return look ? look : GooView.WetLook;
            }
        }

        // For the self-test.
        internal static bool IsCoverLook(Material material) => material && Array.IndexOf(CoverLooks, material) >= 0;

        /// <summary>Tiles the cover draws that still show a pool mesh.</summary>
        internal static int PoolsOnCover(out int covered)
        {
            int n = covered = 0;
            foreach (var t in Slots)
            {
                if (t == null || !t.Used || !t.Cover || !t.Surveyed) continue;
                covered++;
                if (t.Object && t.Object.activeSelf) n++;
            }
            return n;
        }

        // A tile's puddles as pieces, for its place in the merged sheet.
        private static readonly BlobRules.Piece[] ExtraPieces = new BlobRules.Piece[PoolRules.MostInTile];
        private static readonly byte[] ExtraLeft = new byte[PoolRules.MostInTile];
        // For the self-test: the widest puddle drawn so far, and how many.
        internal static float WidestExtra;
        internal static int ExtrasMade;

        private static int Extras(Tile t)
        {
            int n = 0;
            for (int i = 0; i < t.Count; i++)
            {
                var p = t.In[i];
                var at = p.Place.Point;
                // A disc is listed in up to nine tiles: its own draws it.
                if (Mathf.FloorToInt(at.x / 16f) != t.Tx || Mathf.FloorToInt(at.z / 16f) != t.Tz) continue;
                if (!(Puddles.Loaded(p) || p.Drawn > 0.02) || p.Place.Normal.y < 0.5f) continue;
                int left = Mathf.Clamp(Mathf.RoundToInt(255 * (float)p.Drawn), 0, 255);
                // Where goo of the cover lies already, its pieces are the look.
                if (left == 0 || CoverUnder(at, 0.6f) != 0) continue;
                float wide = Mathf.Min(p.Place.Radius, (float)PuddleRules.DrawnMost);
                WidestExtra = Mathf.Max(WidestExtra, wide);
                ExtrasMade++;
                ExtraPieces[n] = new BlobRules.Piece
                {
                    X = at.x, Y = at.y, Z = at.z, Nx = p.Place.Normal.x, Ny = p.Place.Normal.y, Nz = p.Place.Normal.z,
                    R = wide, Noise = -1, Bits = p.Place.Seed, Kind = BlobRules.Small, Slot = (byte)n,
                    Deep = p.Weight >= 0.5,
                };
                ExtraLeft[n] = (byte)left;
                n++;
            }
            return n;
        }

        private static void AddExtras(Tile t)
        {
            int n = Extras(t);
            if (n > 0) MergeRules.Add(ExtraPieces, n, GooCover.Rules, 1, ExtraLeft, t.Tx * 16.0, t.Tz * 16.0);
        }

        private static void Emit(Tile t)
        {
            long began = Stopwatch.GetTimestamp();
            double ox = t.Tx * 16.0, oz = t.Tz * 16.0;
            bool merge = GooCover.Merge;
            if (merge)
            {
                MergeRules.Start(GooCover.Combine ? t.Detail : Math.Min(t.Detail, MergeRules.Middle), GooCover.Combine, ox, oz);
                MergeRules.Add(t.Pieces, t.PieceCount, GooCover.Rules, Level(t), t.Left, ox, oz, t.Landed);
                AddExtras(t);
            }
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dz == 0) continue;
                    var beside = Find(t.Tx + dx, t.Tz + dz);
                    if (beside == null || !beside.Cover || !beside.Surveyed) continue;
                    if (merge)
                    {
                        MergeRules.Add(beside.Pieces, beside.PieceCount, GooCover.Rules, Level(beside), beside.Left, beside.Tx * 16.0, beside.Tz * 16.0, beside.Landed);
                        AddExtras(beside);
                    }
                    else BlobRules.Beside(beside.Pieces, beside.PieceCount, GooCover.Rules, Level(beside), ox, oz, beside.Landed);
                }
            int vertices, indices;
            if (merge) MergeRules.Cut(CoverPoints, CoverNormals, CoverUv, CoverTriangles, out vertices, out indices);
            else
                BlobRules.Emit(t.Pieces, t.PieceCount, GooCover.Rules, Level(t), t.Left, t.Detail > MergeRules.Fine, ox, oz, CoverPoints, CoverNormals,
                               CoverUv, CoverTriangles, out vertices, out indices, t.Landed);
            if (vertices == 0)
            {
                if (t.CoverMesh) t.CoverMesh.Clear();
                if (t.CoverObject) t.CoverObject.SetActive(false);
            }
            else
            {
                if (!t.CoverObject)
                {
                    var stays = GooView.Stays;
                    t.Look = 2;
                    var look = CoverLook(t.Look);
                    // Not there yet: it stays owed.
                    if (!stays || !look) return;
                    if (!t.CoverMesh) t.CoverMesh = new Mesh { name = "Disasters cover", hideFlags = HideFlags.DontUnloadUnusedAsset };
                    t.CoverObject = GooView.Thing("cover", t.CoverMesh, look, stays.transform);
                    t.CoverObject.transform.position = new Vector3(t.Tx * 16, 0f, t.Tz * 16);
                }
                for (int i = 0, k = 0; i < vertices; i++, k += 3)
                {
                    Points[i] = new Vector3(CoverPoints[k], CoverPoints[k + 1], CoverPoints[k + 2]);
                    Normals[i] = new Vector3(CoverNormals[k], CoverNormals[k + 1], CoverNormals[k + 2]);
                    Uv[i] = new Vector2(CoverUv[i], 0f);
                }
                Send(t.CoverMesh, vertices, CoverTriangles, indices);
                t.CoverObject.SetActive(true);
            }
            t.CoverDirty = false;
            EmitDone(t);
            // The far layer leaves out what a near tile draws.
            if (!t.Shows) { t.Shows = true; FarTouch(t.Tx, t.Tz); }
            GooCover.Timed((Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency);
        }

        // The wet look by distance, should the far cover have to be matt again (GooCover.Gloss; all three are shiny now).
        // Smoothness can't change inside a mesh without a shader, so a tile has one of three. Made once each.
        private static readonly Material[] CoverLooks = new Material[3];

        private static Material CoverLook(int which)
        {
            if (CoverLooks[which]) return CoverLooks[which];
            var wet = GooView.WetLook;
            if (!wet) return null;
            var made = new Material(wet) { name = "Disasters cover " + which, hideFlags = HideFlags.DontUnloadUnusedAsset };
            if (made.HasProperty("_Glossiness")) made.SetFloat("_Glossiness", GooCover.Gloss[which]);
            CoverLooks[which] = made;
            CoverGlow();
            return made;
        }

        // The cover's own ramp: the splats' and the chimneys' stays as it is.
        private static Texture2D _coverShade;

        /// <summary>The cover's glow as GooCover's numbers say, onto the looks there are. Nothing is redrawn.</summary>
        internal static void CoverGlow()
        {
            foreach (var look in CoverLooks)
            {
                // The plain stand-in has no lit emission.
                if (!look || !look.HasProperty("_EmissionMap")) continue;
                if (!_coverShade) _coverShade = GooView.NewRamp();
                GooView.Ramp(_coverShade, GooCover.Body, GooCover.Rim);
                look.SetTexture("_MainTex", _coverShade);
                look.SetTexture("_EmissionMap", _coverShade);
                look.SetColor("_EmissionColor", GooView.WetGlow * GooCover.Glow);
            }
        }

        private static void Uncover(int slot)
        {
            var t = Slots[slot];
            if (_surveying == t) _surveying = null;
            if (_reprobe == t) _reprobe = null;
            t.Reprobe = t.WipeDue = false;
            Remember(t);
            if (t.Surveyed) Redraw(t);
            t.Cover = t.Surveyed = t.CoverDirty = false;
            t.PieceCount = 0;
            if (t.CoverMesh) t.CoverMesh.Clear();
            if (t.CoverObject) t.CoverObject.SetActive(false);
            Hide(t);
            if (t.Count == 0) Free(slot);
            else t.Dirty = true;
        }

        // The furthest tile with only cover in it and further than this from every camera gives way.
        private static bool Evict(double beyond)
        {
            int best = -1;
            double most = beyond;
            for (int i = 0; i < MostSlots; i++)
            {
                var t = Slots[i];
                if (t == null || !t.Used || !t.Cover || t.Count > 0 || t.Held == _hold) continue;
                double away = Flat(t.Tx * 16 + 8, t.Tz * 16 + 8);
                if (away <= most) continue;
                most = away;
                best = i;
            }
            if (best < 0) return false;
            Uncover(best);
            return true;
        }

        /// <summary>No tile is under the cover any more; those with no puddle go at once.</summary>
        internal static void DropCover()
        {
            for (int i = 0; i < MostSlots; i++)
                if (Slots[i] != null && Slots[i].Used && Slots[i].Cover) Uncover(i);
            _surveying = null;
            CoverTiles = 0;
            Array.Clear(Cursor, 0, Cursor.Length);
            DropWalls();
            FarClear();
        }

        private static void Hide(Tile t)
        {
            if (!t.Shows) return;
            t.Shows = false;
            FarTouch(t.Tx, t.Tz);
        }

        /// <summary>A shown piece of the cover lies on this point; with <paramref name="deep"/>, one of the thick ones.</summary>
        internal static bool CoverAt(Vector3 at, bool deep)
        {
            var rules = GooCover.Rules;
            if (rules == null) return false;
            int x1 = Mathf.FloorToInt((at.x + Reaches) / 16f), z1 = Mathf.FloorToInt((at.z + Reaches) / 16f);
            for (int tx = Mathf.FloorToInt((at.x - Reaches) / 16f); tx <= x1; tx++)
                for (int tz = Mathf.FloorToInt((at.z - Reaches) / 16f); tz <= z1; tz++)
                {
                    var t = Find(tx, tz);
                    if (t == null || !t.Cover || !t.Surveyed) continue;
                    double level = Level(t);
                    for (int i = 0; i < t.PieceCount; i++)
                    {
                        ref readonly var p = ref t.Pieces[i];
                        if (!LandRules.Has(t.Landed, LandRules.SiteOf(p)) || deep && !p.Deep || !BlobRules.Shown(p, rules, level)) continue;
                        double scale = BlobRules.Scale(p, level, t.Left);
                        if (scale > 0 && BlobRules.Holds(p, at.x, at.y, at.z, scale)) return true;
                    }
                }
            return false;
        }

        // For the self-test: the piece that answered last, its normal's upward and the point's height over it.
        internal static float UnderNy, UnderDy;

        /// <summary>For the self-test's log: the tile holding a place.</summary>
        internal static string TileState(Vector3 at)
        {
            var t = Find(Mathf.FloorToInt(at.x / 16f), Mathf.FloorToInt(at.z / 16f));
            return t == null ? "no tile" : FormattableString.Invariant($"cover {t.Cover}, surveyed {t.Surveyed}, landed {t.Landed}, level {(t.Cover && t.Surveyed ? Level(t) : -1):F2}, {t.PieceCount} pieces");
        }

        // For the self-test: how often and how long feet and wheels have asked.
        internal static long UnderLooks, UnderTicks;

        /// <summary>What goo of the cover lies on this point, at most <paramref name="off"/> over or under a piece's
        /// plane: 0 none, 1 thin, 2 thick. Cheapest tests first: it is asked for every walker and wheel.</summary>
        internal static int CoverUnder(Vector3 at, float off)
        {
            var rules = GooCover.Rules;
            if (rules == null) return 0;
            long began = Stopwatch.GetTimestamp();
            int found = 0;
            int x1 = Mathf.FloorToInt((at.x + Reaches) / 16f), z1 = Mathf.FloorToInt((at.z + Reaches) / 16f);
            for (int tx = Mathf.FloorToInt((at.x - Reaches) / 16f); tx <= x1 && found < 2; tx++)
                for (int tz = Mathf.FloorToInt((at.z - Reaches) / 16f); tz <= z1 && found < 2; tz++)
                {
                    var t = Find(tx, tz);
                    if (t == null || !t.Cover || !t.Surveyed) continue;
                    double level = Level(t);
                    for (int i = 0; i < t.PieceCount; i++)
                    {
                        ref readonly var p = ref t.Pieces[i];
                        if (p.Ny < 0.7f) continue;
                        float dx = at.x - p.X, dz = at.z - p.Z;
                        if (dx > p.R || dx < -p.R || dz > p.R || dz < -p.R || t.Left[p.Slot] == 0) continue;
                        if (!LandRules.Has(t.Landed, LandRules.SiteOf(p))) continue;
                        float dy = at.y - p.Y, plane = dx * p.Nx + dy * p.Ny + dz * p.Nz;
                        if (plane > off || plane < -off) continue;
                        double reach = 0.85 * p.R * BlobRules.Scale(p, level, t.Left);
                        if (dx * dx + dy * dy + dz * dz - plane * plane > reach * reach || !BlobRules.Shown(p, rules, level)) continue;
                        found = p.Deep ? 2 : 1;
                        UnderNy = p.Ny;
                        UnderDy = dy;
                        if (found == 2) break;
                    }
                }
            UnderLooks++;
            UnderTicks += Stopwatch.GetTimestamp() - began;
            return found;
        }

        /// <summary>The pieces within a radius of a place, 40 at most: for the self-test's log.</summary>
        internal static string PiecesNear(Vector3 middle, float radius)
        {
            var said = new System.Text.StringBuilder();
            int n = 0;
            foreach (var t in Slots)
            {
                if (t == null || !t.Used || !t.Cover || !t.Surveyed) continue;
                for (int i = 0; i < t.PieceCount; i++)
                {
                    ref readonly var p = ref t.Pieces[i];
                    float dx = p.X - middle.x, dz = p.Z - middle.z;
                    if (dx * dx + dz * dz > radius * radius) continue;
                    if (++n <= 40) said.Append(FormattableString.Invariant($" k{p.Kind} r{p.R:F1} ({dx:F1},{p.Y - middle.y:F1},{dz:F1}) up{p.Ny:F2} lift{p.Lift:F2} left{t.Left[p.Slot]};"));
                }
            }
            return n + " pieces:" + said;
        }

        /// <summary>A looked-at tile of the cover is there, on dry ground: for the self-test's shares.</summary>
        internal static bool CoverKnows(Vector3 at)
        {
            var t = Find(Mathf.FloorToInt(at.x / 16f), Mathf.FloorToInt(at.z / 16f));
            return t != null && t.Cover && t.Surveyed && !Wet(at.x, at.y, at.z);
        }

        /// <summary>Tiles of the cover still to be looked at or drawn, near and far. The self-test waits for none.</summary>
        internal static int CoverPending()
        {
            int n = _surveying != null ? 1 : 0;
            foreach (var t in Slots)
                if (t != null && t.Used && t.Cover && t.Surveyed && t.CoverDirty) n++;
            return n + FarPending() + WallPending();
        }
    }
}
