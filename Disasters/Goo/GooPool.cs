using System;
using System.Collections.Generic;
using System.Diagnostics;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;
#if NET6_0_OR_GREATER
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#endif

namespace Disasters.Goo
{
    /// <summary>The ground puddles' drawing (plan-goo-7a 5): one mesh per 16 m tile, the sum of the puddles' soft discs.
    /// The puddles stay what they are to mops, hoses, feet and the bar.</summary>
    internal static partial class GooPool
    {
        /// <summary>Off: every puddle is its own splat, as before. The self-test sets it.</summary>
        internal static bool On = true;

        private const int MostSlots = 640, MostNodes = 729, Kept = 16;
        private const float Above = 1.2f, RayLength = 2.4f;
        private const double CoarseOver = 1.2, Quick = 0.5;

        private sealed partial class Tile
        {
            internal bool Used, Dirty;
            internal int Tx, Tz, Count, Vertices;
            /// <summary>The ground at its 16 x 16 nodes, a metre apart; NaN not known.</summary>
            internal readonly float[] High = new float[256];
            /// <summary>In ascending order of id.</summary>
            internal readonly Puddle[] In = new Puddle[PoolRules.MostInTile];
            internal Mesh Mesh;
            internal GameObject Object;
            // The cover's (GooPoolCover.cs): wanted by it, its sites all looked at, the level and detail it is drawn at, the
            // next site to look at, the middle's height and distance from the plant, the last of a puddle's calls that needs
            // it; its pieces (made on the slot's first use by the cover) and their mesh.
            /// <summary>Mopped or hosed, by the piece's slot; made with the pieces.</summary>
            internal byte[] Left;
            internal bool Cover, Surveyed, Shows, CoverDirty;
            /// <summary>The cover's detail here: <see cref="MergeRules.Fine"/> and on.</summary>
            internal int Detail;
            /// <summary>Which of the cover's looks its mesh has: wet near a camera, matt far off.</summary>
            internal int Look;
            internal int Step, Site, Held, PieceCount;
            // The walls' (GooPoolWalls.cs): the probes' next, the evictions seen when they ran, and owed again.
            internal int WallSite, WallMark;
            internal bool Reprobe;
            /// <summary>A crew's wipe is to draw it again.</summary>
            internal bool WipeDue;
            internal float Mid;
            internal double Far;
            internal BlobRules.Piece[] Pieces;
            // How each cover site ended, for the log: the big, then the four quarters.
            internal byte[] Ends;
            internal Mesh CoverMesh;
            internal GameObject CoverObject;
        }

        private static readonly Tile[] Slots = new Tile[MostSlots];
        private static readonly Dictionary<long, int> Map = new Dictionary<long, int>(MostSlots);

        // Shared by every rebuild: nothing is made per frame.
        private static readonly PoolScratch Scratch = new PoolScratch();
        private static readonly PoolPart[] Parts = new PoolPart[PoolRules.MostInTile];
        private static readonly Puddle[] Drawn = new Puddle[PoolRules.MostInTile];
        private static readonly int[] TileX = new int[PoolRules.MostTiles], TileZ = new int[PoolRules.MostTiles];
        // The ground at the 1 m nodes -1 to 17 of the tile being drawn.
        private const int Wide = 19;
        private static readonly float[] Around = new float[Wide * Wide];
        private static readonly Tile[] Near = new Tile[9];
        private static readonly int[] NodeX = new int[MostNodes], NodeZ = new int[MostNodes];
        private static readonly float[] NodeHigh = new float[MostNodes];
        private static readonly bool[] NodeNew = new bool[MostNodes];
        private static readonly double[] LastMs = new double[Kept];

        private static readonly Vector3[] Points = new Vector3[PoolScratch.MostVertices], Normals = new Vector3[PoolScratch.MostVertices];
        private static readonly Vector2[] Uv = new Vector2[PoolScratch.MostVertices];
#if NET6_0_OR_GREATER
        // The game's own arrays, kept: ours would be copied whole into a new one every time.
        private static Il2CppStructArray<Vector3> _points, _normals;
        private static Il2CppStructArray<Vector2> _uv;
        private static Il2CppStructArray<int> _triangles;
#endif

        private static bool _broken, _overrunTold;

        /// <summary>Cells of a metre for the rest of the leak: the rebuilds were too slow.</summary>
        internal static bool Coarse { get; private set; }

        // For the log and the self-test.
        internal static int Tiles { get; private set; }
        internal static int Pooled { get; private set; }
        internal static int Uneven { get; private set; }
        internal static int Full { get; private set; }
        internal static int NoSlot { get; private set; }
        internal static int Owed, OwedPlaced, OwedDried, OverCap;
        internal static int Rebuilds { get; private set; }
        internal static int Rays { get; private set; }
        internal static double MsSum { get; private set; }
        internal static double MsWorst { get; private set; }
        internal static int LastVertices { get; private set; }

        internal static bool Working => On && !_broken;

        /// <summary>The counters and the fallbacks, for a new leak. The tiles stay while their puddles sink.</summary>
        internal static void Reset()
        {
            _broken = _overrunTold = false;
            Coarse = false;
            Pooled = Uneven = Full = NoSlot = Owed = OwedPlaced = OwedDried = OverCap = Rebuilds = Rays = LastVertices = 0;
            MsSum = MsWorst = 0;
            Array.Clear(LastMs, 0, Kept);
            MarkAll();
        }

        internal static string Report()
        {
            var goo = Disasters.Cost.Of(Disasters.Cost.Slot.Goo);
            return FormattableString.Invariant(
                $"goo pool: {Pooled} puddles pooled in {Tiles} tiles, {Uneven + Full + NoSlot} not (uneven {Uneven}, tile full {Full}, no slot {NoSlot}), ") +
                FormattableString.Invariant($"{Owed} owed ({OwedPlaced} placed, {OwedDried} dried), over the cap {OverCap}; rays {Rays}; ") +
                FormattableString.Invariant($"rebuilds {Rebuilds}, mean {(Rebuilds > 0 ? MsSum / Rebuilds : 0):F2} ms, worst {MsWorst:F2} ms{(Coarse ? ", coarse" : "")}; ") +
                FormattableString.Invariant($"goo mean {goo.Ms / Math.Max(1, goo.Calls):F3} ms, worst {Disasters.Cost.WorstOf(Disasters.Cost.Slot.Goo):F2} ms");
        }

        // ------------------------------------------------------------------ the ground under a disc

        private static float PlaneY(Vector3 at, Vector3 n, float x, float z) => at.y - (n.x * (x - at.x) + n.z * (z - at.z)) / n.y;

        private static Tile Find(int tx, int tz) => Map.TryGetValue(PoolRules.Key(tx, tz), out var slot) ? Slots[slot] : null;

        // The tile, made if there is a free slot. A new one is dirty, so that it goes again if nothing comes into it.
        private static int Ensure(int tx, int tz)
        {
            long key = PoolRules.Key(tx, tz);
            if (Map.TryGetValue(key, out var found)) return found;
            for (int i = 0; i < MostSlots; i++)
            {
                if (Slots[i] == null) Slots[i] = new Tile();
                var t = Slots[i];
                if (t.Used) continue;
                t.Used = t.Dirty = true;
                t.Cover = t.Surveyed = false;
                t.Held = _hold;
                t.Tx = tx;
                t.Tz = tz;
                t.Count = t.Vertices = 0;
                for (int k = 0; k < t.High.Length; k++) t.High[k] = float.NaN;
                Map[key] = i;
                Tiles++;
                return i;
            }
            // A puddle's tile comes before the cover's furthest.
            return !_forCover && Evict(0) ? Ensure(tx, tz) : -1;
        }

        // A tile this puddle's call counts on does not give way to another of its own.
        private static void Hold(int tx, int tz)
        {
            var t = Find(tx, tz);
            if (t != null) t.Held = _hold;
        }

        /// <summary>Whether a disc this wide can lie where the splat does, and if so the ground's heights under it are
        /// kept. A short ray a metre, once.</summary>
        internal static bool Fits(SplatPlace place, float wide)
        {
            double reach = PoolRules.HeightReach(wide);
            var p = place.Point;
            var n = place.Normal;
            int x0 = (int)Math.Ceiling(p.x - reach), x1 = (int)Math.Floor(p.x + reach);
            int z0 = (int)Math.Ceiling(p.z - reach), z1 = (int)Math.Floor(p.z + reach);
            if ((x1 - x0 + 1) * (z1 - z0 + 1) > MostNodes) { NoSlot++; return false; }
            int nodes = 0, misses = 0, solid = Ground.Solid;
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    if ((x - p.x) * (x - p.x) + (z - p.z) * (z - p.z) > reach * reach) continue;
                    float plane = PlaneY(p, n, x, z);
                    var tile = Find(x >> 4, z >> 4);
                    float high = tile != null ? tile.High[(z & 15) * 16 + (x & 15)] : float.NaN;
                    bool isNew = float.IsNaN(high);
                    if (!isNew)
                    {
                        // Another puddle's ground: a bridge over a road is not one sheet.
                        if (!PoolRules.OnPlane(high, plane)) misses++;
                    }
                    else
                    {
                        Rays++;
                        if (Physics.Raycast(new Vector3(x, plane + Above, z), Vector3.down, out var hit, RayLength, solid,
                                            QueryTriggerInteraction.Ignore) && PoolRules.OnPlane(hit.point.y, plane))
                            high = hit.point.y;
                        else
                        {
                            misses++;
                            high = plane;
                        }
                    }
                    NodeX[nodes] = x;
                    NodeZ[nodes] = z;
                    NodeHigh[nodes] = high;
                    NodeNew[nodes] = isNew;
                    nodes++;
                }
            if (!PoolRules.GroundEnough(misses, nodes)) { Uneven++; return false; }
            _hold++;
            for (int i = 0; i < nodes; i++) Hold(NodeX[i] >> 4, NodeZ[i] >> 4);
            for (int i = 0; i < nodes; i++)
                if (Ensure(NodeX[i] >> 4, NodeZ[i] >> 4) < 0) { NoSlot++; return false; }
            for (int i = 0; i < nodes; i++)
                if (NodeNew[i]) Find(NodeX[i] >> 4, NodeZ[i] >> 4).High[(NodeZ[i] & 15) * 16 + (NodeX[i] & 15)] = NodeHigh[i];
            return true;
        }

        // ------------------------------------------------------------------ what the puddles tell it

        /// <summary>The puddle into its tiles, after <see cref="Fits"/>. False when one is full or there is no slot.</summary>
        internal static bool Add(Puddle p)
        {
            var at = p.Place.Point;
            var part = PoolRules.Make(p.Place.Seed, at.x, at.z, p.Place.Radius);
            int count = PoolRules.TilesOf(part.X, part.Z, part.Radius, TileX, TileZ);
            if (count < 0) { NoSlot++; return false; }
            _hold++;
            for (int k = 0; k < count; k++) Hold(TileX[k], TileZ[k]);
            for (int k = 0; k < count; k++)
            {
                int slot = Ensure(TileX[k], TileZ[k]);
                if (slot < 0) { NoSlot++; return false; }
                if (Slots[slot].Count >= PoolRules.MostInTile) { Full++; return false; }
                part.Tiles[k] = slot;
            }
            part.TileCount = count;
            part.Shown = p.Drawn;
            p.Part = part;
            p.Pooled = true;
            for (int k = 0; k < count; k++)
            {
                var t = Slots[part.Tiles[k]];
                // By id: two tiles add up the same at a node they share, and owed goo comes late.
                int i = t.Count;
                for (; i > 0 && t.In[i - 1].Id > p.Id; i--) t.In[i] = t.In[i - 1];
                t.In[i] = p;
                t.Count++;
                t.Dirty = true;
            }
            Pooled++;
            return true;
        }

        private static void Mark(Puddle p)
        {
            var part = p.Part;
            if (part == null) return;
            for (int k = 0; k < part.TileCount; k++) Slots[part.Tiles[k]].Dirty = true;
        }

        private static void MarkAll()
        {
            foreach (var t in Slots) if (t != null && t.Used) t.Dirty = true;
        }

        // Puddles are drawn in the cover's merged sheet where the cover has their tile.
        private static bool Merged => GooCover.Rules != null && GooCover.On && GooCover.Merge;

        /// <summary>So much of it is drawn now.</summary>
        internal static void Changed(Puddle p, float drawn)
        {
            if (p.Part == null) return;
            // The cover's pieces shrink in eighths.
            if (Merged ? (int)(drawn * 8) == (int)(p.Part.Shown * 8) && !(drawn <= PoolRules.LeastShown && p.Part.Shown > PoolRules.LeastShown)
                       : !PoolRules.Redraw(p.Part.Shown, drawn, Coarse)) return;
            p.Part.Shown = drawn;
            Mark(p);
        }

        /// <summary>Parked or back: the rebuild leaves parked ones out.</summary>
        internal static void Show(Puddle p, bool on) => Mark(p);

        internal static void Remove(Puddle p)
        {
            var part = p.Part;
            if (part == null) return;
            for (int k = 0; k < part.TileCount; k++)
            {
                var t = Slots[part.Tiles[k]];
                int i = Array.IndexOf(t.In, p, 0, t.Count);
                if (i < 0) continue;
                for (; i < t.Count - 1; i++) t.In[i] = t.In[i + 1];
                t.In[--t.Count] = null;
                t.Dirty = true;
            }
            p.Part = null;
        }

        private static void Free(int slot)
        {
            var t = Slots[slot];
            if (t.Object) Object.Destroy(t.Object);
            if (t.Mesh) Object.Destroy(t.Mesh);
            if (t.CoverObject) Object.Destroy(t.CoverObject);
            if (t.CoverMesh) Object.Destroy(t.CoverMesh);
            t.Object = t.CoverObject = null;
            t.Mesh = t.CoverMesh = null;
            t.PieceCount = 0;
            t.CoverDirty = false;
            Array.Clear(t.In, 0, t.In.Length);
            t.Count = t.Vertices = 0;
            t.Used = t.Dirty = t.Cover = t.Surveyed = false;
            Hide(t);
            if (_surveying == t) _surveying = null;
            Map.Remove(PoolRules.Key(t.Tx, t.Tz));
            Tiles--;
        }

        /// <summary>All tiles gone. Harmless twice.</summary>
        internal static void Clear()
        {
            for (int i = 0; i < MostSlots; i++)
                if (Slots[i] != null && Slots[i].Used) Free(i);
            Map.Clear();
            Tiles = 0;
        }

        /// <summary>The sheet is over this point: for the self-test and the log.</summary>
        internal static bool Covered(Vector3 at)
        {
            var t = Find(Mathf.FloorToInt(at.x / 16f), Mathf.FloorToInt(at.z / 16f));
            if (t == null) return false;
            return PoolRules.Field(Parts, Shown(t), at.x, at.z) >= 0.5;
        }

        // ------------------------------------------------------------------ the frame

        private static int Shown(Tile t)
        {
            int n = 0;
            for (int k = 0; k < t.Count; k++)
            {
                var p = t.In[k];
                if (p.Parked || p.Part.Shown <= PoolRules.LeastShown) continue;
                Drawn[n] = p;
                Parts[n++] = p.Part;
            }
            return n;
        }

        /// <summary>At most two dirty tiles, those nearest a camera first; one when it was slow.</summary>
        internal static void Frame()
        {
            if (Tiles == 0) return;
            try
            {
                int most = Coarse ? 1 : 2;
                for (int done = 0; done < most; done++)
                {
                    int best = -1;
                    float least = float.MaxValue;
                    for (int i = 0; i < MostSlots; i++)
                    {
                        var t = Slots[i];
                        if (t == null || !t.Used || !t.Dirty) continue;
                        // A tile the cover draws: its puddles are in that mesh.
                        if (t.Cover && t.Surveyed && Merged)
                        {
                            ClearPool(t);
                            t.CoverDirty = true;
                            continue;
                        }
                        if (t.Count == 0)
                        {
                            if (!t.Cover) Free(i);
                            else ClearPool(t);
                            continue;
                        }
                        if (_broken) continue;
                        float away = GooView.CameraDistance(new Vector3(t.Tx * 16 + 8, t.In[0].Place.Point.y, t.Tz * 16 + 8));
                        if (best >= 0 && away >= least) continue;
                        best = i;
                        least = away;
                    }
                    if (best < 0) return;
                    if (Rebuild(Slots[best]) >= Quick) return;
                }
            }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Write.LogWarning("the goo's pools stop, new goo is drawn as splats: " + e);
            }
        }

        private static void ClearPool(Tile t)
        {
            t.Dirty = false;
            if (t.Mesh) t.Mesh.Clear();
            if (t.Object) t.Object.SetActive(false);
            t.Vertices = 0;
        }

        private static double Rebuild(Tile t)
        {
            long began = Stopwatch.GetTimestamp();
            t.Dirty = false;
            int n = Shown(t);
            if (n == 0)
            {
                ClearPool(t);
                return (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
            }
            if (!t.Object)
            {
                var stays = GooView.Stays;
                var look = GroundLook;
                if (!stays || !look) return 0;
                if (!t.Mesh) t.Mesh = new Mesh { name = "Disasters pool", hideFlags = HideFlags.DontUnloadUnusedAsset };
                t.Object = GooView.Thing("pool", t.Mesh, look, stays.transform);
                t.Object.transform.position = new Vector3(t.Tx * 16, 0f, t.Tz * 16);
            }
            double ox = t.Tx * 16.0, oz = t.Tz * 16.0;
            Heights(t, n);
            PoolRules.Fill(Scratch, Parts, n, ox, oz, Coarse);
            PoolRules.Cut(Scratch, Parts, n, ox, oz, Coarse);
            if (Scratch.Overrun && !_overrunTold)
            {
                _overrunTold = true;
                Plugin.Write.LogWarning($"a goo pool's tile at {ox}, {oz} is too full to draw whole");
            }
            Upload(t.Mesh);
            t.Vertices = LastVertices = Scratch.Vertices;
            t.Object.SetActive(true);
            double ms = (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
            Timed(ms);
            return ms;
        }

        private static void Timed(double ms)
        {
            LastMs[Rebuilds % Kept] = ms;
            Rebuilds++;
            MsSum += ms;
            MsWorst = Math.Max(MsWorst, ms);
            if (Coarse || Rebuilds < Kept) return;
            double sum = 0;
            for (int i = 0; i < Kept; i++) sum += LastMs[i];
            if (sum / Kept <= CoarseOver) return;
            Coarse = true;
            // All of them again, or coarse and fine tiles would not meet.
            MarkAll();
            Plugin.Write.LogWarning(FormattableString.Invariant($"goo pools go coarse: the last {Kept} rebuilds took {sum / Kept:F2} ms each"));
        }

        // The ground at every field node, mixed from the 1 m nodes of this tile and its neighbours.
        private static void Heights(Tile t, int shown)
        {
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    Near[(dz + 1) * 3 + dx + 1] = Find(t.Tx + dx, t.Tz + dz);
            for (int j = -1; j <= 17; j++)
                for (int i = -1; i <= 17; i++)
                {
                    var tile = Near[((j >> 4) + 1) * 3 + (i >> 4) + 1];
                    float high = tile != null ? tile.High[(j & 15) * 16 + (i & 15)] : float.NaN;
                    if (float.IsNaN(high))
                    {
                        // No ray there: the nearest puddle's plane.
                        float x = t.Tx * 16 + i, z = t.Tz * 16 + j, least = float.MaxValue;
                        for (int k = 0; k < shown; k++)
                        {
                            var at = Drawn[k].Place.Point;
                            float away = (at.x - x) * (at.x - x) + (at.z - z) * (at.z - z);
                            if (away >= least) continue;
                            least = away;
                            high = PlaneY(at, Drawn[k].Place.Normal, x, z);
                        }
                    }
                    Around[(j + 1) * Wide + i + 1] = high;
                }
            int cells = PoolRules.Cells(Coarse);
            double cell = PoolRules.Cell(Coarse);
            for (int j = -1; j <= cells + 1; j++)
                for (int i = -1; i <= cells + 1; i++)
                {
                    double x = i * cell, z = j * cell;
                    int i0 = Math.Min(16, (int)Math.Floor(x)), j0 = Math.Min(16, (int)Math.Floor(z));
                    double u = x - i0, v = z - j0;
                    int at = (j0 + 1) * Wide + i0 + 1;
                    double low = Around[at] + (Around[at + 1] - Around[at]) * u;
                    double up = Around[at + Wide] + (Around[at + Wide + 1] - Around[at + Wide]) * u;
                    Scratch.G[PoolRules.Node(i, j)] = low + (up - low) * v;
                }
        }

        private static void Upload(Mesh mesh)
        {
            int count = Scratch.Vertices;
            for (int i = 0, k = 0; i < count; i++, k += 3)
            {
                Points[i] = new Vector3(Scratch.Points[k], Scratch.Points[k + 1], Scratch.Points[k + 2]);
                Normals[i] = new Vector3(Scratch.Normals[k], Scratch.Normals[k + 1], Scratch.Normals[k + 2]);
                Uv[i] = new Vector2(Scratch.Uv[i], 0f);
            }
            Send(mesh, count, Scratch.Triangles, Scratch.Indices);
        }

        // What lies in Points, Normals and Uv, into the mesh.
        private static void Send(Mesh mesh, int count, int[] triangles, int indices)
        {
            mesh.Clear();
#if NET6_0_OR_GREATER
            if (_points == null)
            {
                _points = new Il2CppStructArray<Vector3>(PoolScratch.MostVertices);
                _normals = new Il2CppStructArray<Vector3>(PoolScratch.MostVertices);
                _uv = new Il2CppStructArray<Vector2>(PoolScratch.MostVertices);
                _triangles = new Il2CppStructArray<int>(PoolScratch.MostIndices);
            }
            Points.AsSpan(0, count).CopyTo(_points.AsSpan());
            Normals.AsSpan(0, count).CopyTo(_normals.AsSpan());
            Uv.AsSpan(0, count).CopyTo(_uv.AsSpan());
            triangles.AsSpan(0, indices).CopyTo(_triangles.AsSpan());
            mesh.SetVertices(_points, 0, count);
            mesh.SetNormals(_normals, 0, count);
            mesh.SetUVs(0, _uv, 0, count);
            mesh.SetTriangles(_triangles, 0, indices, 0);
#else
            mesh.SetVertices(Points, 0, count);
            mesh.SetNormals(Normals, 0, count);
            mesh.SetUVs(0, Uv, 0, count);
            mesh.SetTriangles(triangles, 0, indices, 0);
#endif
            mesh.RecalculateBounds();
        }
    }
}
