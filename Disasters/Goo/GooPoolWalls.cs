using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>The cover on walls (plan-goo-14): 16 m panels in a wall's own frame (<see cref="WallRules"/>), found by level
    /// rays from open ground in the cover's tiles, surveyed like a tile and cut by <see cref="MergeRules"/>. They have a store
    /// of their own, so nothing in play reads them.</summary>
    internal static partial class GooPool
    {
        private const int MostPanels = 960, PanelChecks = 6, FacesAPanel = 2, PerFace = BlobRules.Sites * 4;
        // Curtains (plan-goo-14 4.2): a face's and all of them. Of a panel's pieces the curtains leave this many for its
        // blobs, and the drips, laid after every blob of the panel, leave none: a full panel loses drips, never blobs.
        private const int CurtainsAFace = 3, MostCurtains = 600, CurtainSpare = 48;
        private const float OffFace = 0.15f;
        private const float ProbeHigh = 1.6f, ProbeLong = 12f, WallSteep = 0.35f, SameFace = 1f;

        private sealed class Panel
        {
            internal bool Used, Surveyed, Dirty, WipeDue;
            internal int Bin, Ix, Iz, Id, Faces, Next, DripAt, Count, Step, Detail, Look, Vertices;
            // A step or two ahead of its distance's: something thrown hit this wall.
            internal int EarlyStep;
            internal readonly double[] Depth = new double[FacesAPanel];
            internal double Far, Ms, WallBy;
            internal Vector3 Middle;
            internal readonly BlobRules.Piece[] Pieces = new BlobRules.Piece[WallRules.MostPieces];
            internal Mesh Mesh;
            internal GameObject Object;
            /// <summary>Mopped or hosed, by the piece's index (<see cref="BlobRules.Piece.Slot"/>).</summary>
            internal readonly byte[] Left = new byte[WallRules.MostPieces];
            internal readonly int[] Curtains = new int[FacesAPanel];
            internal readonly float[] CurtainX = new float[FacesAPanel * CurtainsAFace], CurtainTop = new float[FacesAPanel * CurtainsAFace];
        }

        private static readonly WallRules.Ball[] Balls = new WallRules.Ball[WallRules.MostCurtain];

        private static readonly Panel[] Walls = new Panel[MostPanels];
        private static readonly Dictionary<long, int> WallMap = new Dictionary<long, int>(MostPanels);
        private static Panel _wall;
        private static Tile _reprobe;
        private static int _wallCheck, _wallEmit, _buildingLayer = -1, _worldLayer, _largeLayer;

        private static Panel PanelAt(int bin, int ix, int iz, int id) =>
            WallMap.TryGetValue(WallRules.Key(bin, ix, iz, id), out var slot) ? Walls[slot] : null;

        // The panel there with a face at this depth: its own 16 m of depth, or the next when the wall lies at their border.
        private static Panel PanelNear(int bin, int ix, int iz, double depth, out int face)
        {
            int id = WallRules.Index(depth);
            double into = depth - id * WallRules.Side;
            for (int d = 0; d < 2; d++)
            {
                if (d == 1 && into >= SameFace && into <= WallRules.Side - SameFace) break;
                var p = PanelAt(bin, ix, iz, d == 0 ? id : into < SameFace ? id - 1 : id + 1);
                if (p == null) continue;
                for (face = 0; face < p.Faces; face++)
                    if (Math.Abs(p.Depth[face] - depth) < SameFace) return p;
            }
            face = 0;
            return null;
        }

        // The wall's axes in the world, and local numbers to the world and back.
        private static Vector3 WallN(int bin)
        {
            WallRules.Normal(bin, out var nx, out var nz);
            return new Vector3((float)nx, 0f, (float)nz);
        }

        private static Vector3 ToWorld(Vector3 n, Vector3 local) =>
            new Vector3(-n.z * local.x + n.x * local.y, local.z, n.x * local.x + n.z * local.y);

        private static Vector3 ToLocal(Vector3 n, Vector3 world) =>
            new Vector3(-n.z * world.x + n.x * world.z, n.x * world.x + n.z * world.z, world.y);

        /// <summary>Where the walls' pieces are: for the self-test.</summary>
        internal static List<Vector3> WallSpots()
        {
            var found = new List<Vector3>();
            for (int i = 0; i < MostPanels; i++)
            {
                var p = Walls[i];
                if (p == null || !p.Used || !p.Surveyed) continue;
                for (int k = 0; k < p.Count; k++)
                    if (p.Left[p.Pieces[k].Slot] > 0) found.Add(ToWorld(WallN(p.Bin), new Vector3(p.Pieces[k].X, p.Pieces[k].Y, p.Pieces[k].Z)));
            }
            return found;
        }

        // ------------------------------------------------------------------ finding

        private static void WallLayers()
        {
            if (_buildingLayer >= 0) return;
            _buildingLayer = LayerMask.NameToLayer("Building");
            _worldLayer = LayerMask.NameToLayer("World");
            _largeLayer = LayerMask.NameToLayer("WorldLarge");
        }

        // True once the tile's probes are done; false when the frame's rays ran out.
        private static bool WallProbes(Tile t)
        {
            if (!GooWalls.On) return true;
            WallLayers();
            if (t.WallSite == 0)
            {
                // The whole column: a tile's middle height is not known where nothing lies on it.
                var mask = 1 << _buildingLayer;
                if (GooWalls.AlsoWorld) mask |= 1 << _worldLayer | 1 << _largeLayer;
                if (!Physics.CheckBox(new Vector3(t.Tx * 16 + 8, 150f, t.Tz * 16 + 8), new Vector3(13f, 170f, 13f), Quaternion.identity,
                                      mask, QueryTriggerInteraction.Ignore))
                {
                    GooWalls.BoxNo++;
                    t.WallMark = GooWalls.Evicted;
                    return true;
                }
                GooWalls.Probed++;
                t.WallSite = 1;
            }
            for (; t.WallSite <= GooWalls.Probes; t.WallSite++)
            {
                if (_raysNow >= GooCover.RaysAFrame) return false;
                Probe(t, t.WallSite - 1);
            }
            t.WallMark = GooWalls.Evicted;
            return true;
        }

        // A point of the tile under the open sky, and four level rays from over it.
        private static void Probe(Tile t, int k)
        {
            uint h = CoverRules.Hash(unchecked((GooCover.Seed ^ 0x57A11u) + (uint)k * 0x9E3779B9u), t.Tx, t.Tz);
            var from = new Vector3(t.Tx * 16 + (h & 0xffff) / 4096f, Sky, t.Tz * 16 + (h >> 16) / 4096f);
            GooWalls.Rays++;
            if (!Cast(from, Vector3.down, Down, out var ground)) return;
            if (ground.normal.y < BlobRules.LeastUp || ground.collider.gameObject.layer == _buildingLayer) return;
            var over = ground.point + Vector3.up * ProbeHigh;
            float yaw = CoverRules.Hash(h, t.Tx, t.Tz) % 360;
            for (int i = 0; i < 4; i++)
            {
                GooWalls.Rays++;
                if (!Cast(over, Quaternion.Euler(0f, yaw + 90f * i, 0f) * Vector3.forward, ProbeLong, out var hit)) continue;
                if (Mathf.Abs(hit.normal.y) > WallSteep) continue;
                GooWalls.Layers[hit.collider.gameObject.layer]++;
                Found(hit);
            }
        }

        private static bool IsWall(in RaycastHit hit)
        {
            var collider = hit.collider;
            int layer = collider.gameObject.layer;
            if (layer != _buildingLayer)
            {
                if (!GooWalls.AlsoWorld || layer != _worldLayer && layer != _largeLayer) return false;
                var size = collider.bounds.size;
                if (size.y < 4f || size.x < 0.8f || size.z < 0.8f) return false;
            }
            return Mathf.Abs(hit.normal.y) <= WallSteep;
        }

        // A face of a panel of this bin or of one beside it, within a metre in depth of the point.
        private static Panel Known(int bin, Vector3 at, out int face)
        {
            for (int d = 0; d < 3; d++)
            {
                // Its own bin first.
                int b = (bin + (d == 0 ? 0 : d == 1 ? -1 : 1) + WallRules.Bins) % WallRules.Bins;
                WallRules.Local(b, at.x, at.y, at.z, out var lx, out var ly, out var lz);
                var p = PanelNear(b, WallRules.Index(lx), WallRules.Index(lz), ly, out face);
                if (p != null) return p;
            }
            face = 0;
            return null;
        }

        // A level or spreading ray met something upright: its panel and face are opened, if they are new and out of doors.
        private static void Found(in RaycastHit hit) => Open(hit, true, out _);

        // The panel and face of an upright hit, opened when new; null when it takes no goo or there is no room.
        private static Panel Open(in RaycastHit hit, bool outdoors, out int face)
        {
            face = 0;
            if (!IsWall(hit)) return null;
            if (hit.collider.attachedRigidbody)
            {
                GooWalls.Moving++;
                return null;
            }
            var n = new Vector3(hit.normal.x, 0f, hit.normal.z).normalized;
            int bin = WallRules.Bin(n.x, n.z);
            var at = hit.point;
            var known = Known(bin, at, out face);
            if (known != null) return known;
            // Under a roof on both counts is indoors, seen through an open door; under one is under an eave. A roof's edge
            // is out of doors already.
            if (outdoors)
            {
                GooWalls.Rays++;
                if (Cast(at + n * 0.7f, Vector3.up, 60f, out _))
                {
                    GooWalls.Rays++;
                    if (Cast(at + n * 2.5f, Vector3.up, 60f, out _))
                    {
                        GooWalls.Indoors++;
                        return null;
                    }
                }
                if (Disasters.Ground.InAmbient(at + n * 0.3f))
                {
                    GooWalls.Ambient++;
                    return null;
                }
            }
            WallRules.Local(bin, at.x, at.y, at.z, out var lx, out var ly, out var lz);
            int ix = WallRules.Index(lx), iz = WallRules.Index(lz);
            var p = PanelAt(bin, ix, iz, WallRules.Index(ly));
            if (p == null) p = OpenPanel(bin, ix, iz, ly);
            else if (p.Faces >= FacesAPanel)
            {
                GooWalls.FacesDropped++;
                return null;
            }
            if (p == null) return null;
            face = p.Faces;
            p.Depth[p.Faces++] = ly;
            p.Surveyed = false;
            GooWalls.Found++;
            return p;
        }

        private static double PanelFlat(Panel p) => Flat(p.Middle.x, p.Middle.z);

        private static Panel OpenPanel(int bin, int ix, int iz, double depth)
        {
            WallRules.World(bin, ix * 16 + 8, depth, iz * 16 + 8, out var x, out var y, out var z);
            double away = Flat(x, z);
            if (away > _reach + 32) return null;
            int free = -1, furthest = -1;
            double most = away;
            for (int i = 0; i < MostPanels; i++)
            {
                var other = Walls[i];
                if (other == null || !other.Used)
                {
                    free = i;
                    break;
                }
                double d = PanelFlat(other);
                if (d <= most) continue;
                most = d;
                furthest = i;
            }
            if (free < 0)
            {
                if (furthest < 0)
                {
                    GooWalls.NoPanel++;
                    return null;
                }
                FreePanel(furthest);
                GooWalls.Evicted++;
                free = furthest;
            }
            var p = Walls[free] ?? (Walls[free] = new Panel());
            p.Used = true;
            p.Surveyed = p.Dirty = p.WipeDue = false;
            p.Bin = bin;
            p.Ix = ix;
            p.Iz = iz;
            p.Id = WallRules.Index(depth);
            p.Faces = p.Next = p.DripAt = p.Count = p.Vertices = p.EarlyStep = 0;
            p.Ms = 0;
            BlobRules.Full(p.Left);
            Array.Clear(p.Curtains, 0, FacesAPanel);
            p.Middle = new Vector3((float)x, (float)y, (float)z);
            p.Far = CoverRules.Distance(x, z);
            var n = WallN(bin);
            var plant = new Vector2((float)(GooPlan.PlantX - x), (float)(GooPlan.PlantZ - z)).normalized;
            p.WallBy = WallRules.WallBy(n.x * plant.x + n.z * plant.y);
            p.Step = GooCover.StepAt(p.Far + Corner);
            p.Detail = DetailAt(PanelAway(p), MergeRules.Far);
            p.Look = 2;
            WallMap[WallRules.Key(bin, ix, iz, p.Id)] = free;
            GooWalls.Panels++;
            GooWalls.MostSeen = Math.Max(GooWalls.MostSeen, GooWalls.Panels);
            return p;
        }

        /// <summary>Something thrown hit a wall: the panel there gets its goo sooner; which pieces show is its own order.</summary>
        internal static void WallHit(Vector3 at, Vector3 normal)
        {
            if (!GooWalls.On || Mathf.Abs(normal.y) > WallSteep) return;
            var n = new Vector3(normal.x, 0f, normal.z).normalized;
            var p = Known(WallRules.Bin(n.x, n.z), at, out _);
            if (p == null || !p.Surveyed || p.Step >= CoverRules.Steps) return;
            p.EarlyStep = p.Step = Math.Min(CoverRules.Steps, p.Step + 2);
            p.Dirty = true;
            RedrawWall(p);
        }

        private static float PanelAway(Panel p)
        {
            float least = float.MaxValue;
            for (int i = 0; i < GooCover.EyeCount; i++) least = Mathf.Min(least, Vector3.Distance(GooCover.Eyes[i], p.Middle));
            return least;
        }

        // ------------------------------------------------------------------ frames

        // Levels and looks of the panels, a few lifetime checks, then as much of one panel's survey as the frame's rays allow.
        private static void WallFrame()
        {
            if (!GooWalls.On) return;
            for (int i = 0; i < MostPanels; i++)
            {
                var p = Walls[i];
                if (p == null || !p.Used) continue;
                // The early step fades with the clean-up as the rest of the goo does.
                int step = Math.Max(GooCover.StepAt(p.Far + Corner), (int)(p.EarlyStep * CoverRules.Left(GooCover.Lying) + 0.5));
                float away = PanelAway(p);
                int look = away <= GooCover.WetWithin + (p.Look == 0 ? 4 : 0) ? 0 : away <= GooCover.MattBeyond + (p.Look <= 1 ? 4 : 0) ? 1 : 2;
                if (look != p.Look && p.Object)
                {
                    var with = CoverLook(look);
                    if (with)
                    {
                        p.Object.GetComponent<MeshRenderer>().sharedMaterial = with;
                        p.Look = look;
                    }
                }
                int detail = DetailAt(away, p.Detail);
                if (step == p.Step && detail == p.Detail) continue;
                if (step != p.Step && p.Surveyed) RedrawWall(p);
                p.Step = step;
                p.Detail = detail;
                p.Dirty = true;
            }
            for (int n = 0; n < PanelChecks; n++)
            {
                _wallCheck = (_wallCheck + 1) % MostPanels;
                var p = Walls[_wallCheck];
                if (p == null || !p.Used) continue;
                if (PanelFlat(p) > _reach + 32)
                {
                    FreePanel(_wallCheck);
                    continue;
                }
                if (p.Count == 0) continue;
                // Its ground unloaded: the wall is not there any more.
                var piece = p.Pieces[0];
                var normal = WallN(p.Bin);
                var out_ = ToWorld(normal, new Vector3(piece.Nx, piece.Ny, piece.Nz));
                GooWalls.Rays++;
                if (!Cast(ToWorld(normal, new Vector3(piece.X, piece.Y, piece.Z)) + out_ * RimUp, -out_, RimLong, out _)) FreePanel(_wallCheck);
            }
            // A tile that came near again after walls were given up.
            if (_surveying == null && _raysNow < GooCover.RaysAFrame)
            {
                if (_reprobe == null)
                    foreach (var t in Slots)
                        if (t != null && t.Used && t.Cover && t.Surveyed && t.Reprobe)
                        {
                            _reprobe = t;
                            t.WallSite = 0;
                            break;
                        }
                if (_reprobe != null && WallProbes(_reprobe))
                {
                    _reprobe.Reprobe = false;
                    _reprobe = null;
                }
            }
            while (_raysNow < GooCover.RaysAFrame)
            {
                if (_wall == null) _wall = NextPanel();
                if (_wall == null) return;
                if (!SurveyPanel(_wall)) return;
                _wall = null;
            }
        }

        private static Panel NextPanel()
        {
            Panel best = null;
            double least = double.MaxValue;
            foreach (var p in Walls)
            {
                if (p == null || !p.Used || p.Surveyed) continue;
                double away = PanelFlat(p);
                if (away >= least) continue;
                least = away;
                best = p;
            }
            return best;
        }

        // ------------------------------------------------------------------ a panel's survey

        private static bool SurveyPanel(Panel p)
        {
            long began = Stopwatch.GetTimestamp();
            var rules = GooCover.Rules;
            while (p.Next < p.Faces * PerFace && _raysNow < GooCover.RaysAFrame)
            {
                int at = p.Next++;
                LookWall(p, rules, at / PerFace, at % PerFace / 4, at % 4);
            }
            // Then the drips, with what the blobs left of the panel's pieces.
            if (p.Next >= p.Faces * PerFace)
                for (; p.DripAt < p.Count && _raysNow < GooCover.RaysAFrame; p.DripAt++)
                    if (p.Pieces[p.DripAt].Kind == BlobRules.Small) Drip(p, p.DripAt);
            p.Ms += (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
            if (p.Next < p.Faces * PerFace || p.DripAt < p.Count) return false;
            GooWalls.SurveyWorst = Math.Max(GooWalls.SurveyWorst, p.Ms);
            p.Ms = 0;
            p.Surveyed = p.Dirty = true;
            RedrawWall(p);
            if (p.Count > 0) Spread(p);
            return true;
        }

        // One quarter of a site: a small, and where a small can't lie, a dab.
        private static void LookWall(Panel p, CoverRules rules, int face, int site, int quarter)
        {
            uint seed = GooCover.Seed ^ CoverRules.Hash(GooCover.Seed, p.Bin, 0x3A11 + face);
            BlobRules.Place(seed, p.Ix, p.Iz, site, BlobRules.Small, quarter, out var x, out var z, out var r, out var bits);
            double depth = p.Depth[face], noise = rules.Noise(x + 4096.0 * p.Bin, z);
            WallRules.World(p.Bin, x, depth, z, out var wx, out var wy, out var wz);
            double far = CoverRules.Distance(wx, wz);
            if (noise >= rules.Share(far) * p.WallBy) return;
            var n = WallN(p.Bin);
            GooWalls.Rays++;
            if (!Cast(new Vector3((float)wx, (float)wy, (float)wz) + n * RimUp, -n, RimLong, out var hit)) return;
            if (WallPiece(p, rules, hit, BlobRules.Small, (float)r, bits, far, noise)) return;
            BlobRules.Place(seed, p.Ix, p.Iz, site, BlobRules.Dab, quarter, out _, out _, out r, out bits);
            WallPiece(p, rules, hit, BlobRules.Dab, (float)r, bits, far, noise);
        }

        // ------------------------------------------------------------------ drips and curtains

        // The drips under a kept small: shown and gone with it, being of its share and distance.
        // One that would hang inside another blob of the face is not laid: it would never be seen, and cost pieces.
        private static void Drip(Panel p, int which)
        {
            var blob = p.Pieces[which];
            int drips = WallRules.Drips(blob.Bits);
            for (int k = 0; k < drips; k++)
            {
                int n = WallRules.Drip(blob.Bits, k, blob.R, Balls);
                var mid = Balls[n / 2];
                float x = blob.X + (float)mid.X, z = blob.Z + (float)mid.Z;
                bool hidden = false;
                for (int i = 0; i < p.Count && !hidden; i++)
                {
                    ref readonly var other = ref p.Pieces[i];
                    if (i == which || other.Kind != BlobRules.Small || Mathf.Abs(other.Y - blob.Y) > SameFace) continue;
                    float dx = other.X - x, dz = other.Z - z, reach = 0.85f * other.R;
                    hidden = dx * dx + dz * dz < reach * reach;
                }
                if (hidden)
                {
                    GooWalls.DripsHidden++;
                    continue;
                }
                if (Hang(p, n, blob.X, blob.Z, blob.Y, blob.Noise, blob.Far, blob.Bits, 0) > 0) GooWalls.Drips++;
            }
        }

        // The balls down the wall, one ray each at the face: off it or a miss ends the chain. One that would reach the floor
        // ends in a foot there, half of it in the ground. Returns how many were laid.
        private static int Hang(Panel p, int n, float x, float z, float depth, float noise, double far, uint bits, int spare)
        {
            var normal = WallN(p.Bin);
            int ended = 0, chain = -1, added = 0;
            float floor = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                var ball = Balls[i];
                if ((ended & 1 << ball.Chain) != 0) continue;
                if (p.Count >= p.Pieces.Length - spare) break;
                float bx = x + (float)ball.X, bz = z + (float)ball.Z, radius = (float)ball.R;
                if (ball.Chain != chain)
                {
                    chain = ball.Chain;
                    GooWalls.Rays++;
                    floor = Cast(ToWorld(normal, new Vector3(bx, depth, z)) + normal * 0.4f, Vector3.down, 20f, out var under)
                        ? under.point.y : float.NegativeInfinity;
                }
                bool foot = bz < floor + 0.2f;
                if (foot)
                {
                    bz = floor;
                    radius = 0.8f + 0.5f * (CoverRules.Hash(bits, i, 31) % 256) / 255f;
                    ended |= 1 << ball.Chain;
                }
                GooWalls.Rays++;
                var at = ToWorld(normal, new Vector3(bx, depth, foot ? bz + 0.15f : bz));
                if (!Cast(at + normal * RimUp, -normal, RimLong, out var hit) || !IsWall(hit) || hit.collider.attachedRigidbody)
                {
                    ended |= 1 << ball.Chain;
                    continue;
                }
                var local = ToLocal(normal, hit.point);
                var ln = ToLocal(normal, hit.normal);
                if (Mathf.Abs(local.y - depth) > OffFace || ln.y < 0.9f)
                {
                    ended |= 1 << ball.Chain;
                    continue;
                }
                p.Pieces[p.Count] = new BlobRules.Piece
                {
                    X = bx, Y = local.y, Z = bz, Nx = ln.x, Ny = ln.y, Nz = ln.z, R = radius, Noise = noise, Far = far,
                    Bits = CoverRules.Hash(bits, i, ball.Chain), Kind = BlobRules.Dab, Slot = (byte)p.Count,
                };
                p.Count++;
                added++;
                GooWalls.Pieces[BlobRules.Dab]++;
                if (foot) GooWalls.Feet++;
            }
            return added;
        }

        /// <summary>A kept piece of the cover lies at a roof's edge (plan-goo-14 4.2): the edge is walked to, the wall under it
        /// found, and a curtain hung there, shown and gone with that piece.</summary>
        internal static void Edge(in BlobRules.Piece roof, Vector3 outward)
        {
            if (!GooWalls.On || GooWalls.Curtains >= MostCurtains) return;
            WallLayers();
            outward.y = 0f;
            if (!(outward.sqrMagnitude > 0.04f)) return;
            outward.Normalize();
            var from = new Vector3(roof.X, roof.Y, roof.Z);
            // Out along the roof's plane as far as there is roof; bounded by the piece's size.
            float slope = -(roof.Nx * outward.x + roof.Nz * outward.z) / roof.Ny;
            var edge = from;
            bool found = false;
            for (float s = 0f; s <= 1.5f * roof.R + 1f; s += 0.4f)
            {
                var probe = from + outward * s;
                float level = from.y + slope * s;
                probe.y = level + 0.8f;
                GooWalls.Rays++;
                if (!Cast(probe, Vector3.down, 1.6f, out var hit) || Mathf.Abs(hit.point.y - level) > 0.5f)
                {
                    found = s > 0f;
                    break;
                }
                edge = hit.point;
            }
            if (!found) return;
            var back = edge + outward * 0.8f;
            GooWalls.Rays++;
            if (!Cast(back + Vector3.down * 0.15f, -outward, 2.5f, out var wall) || !IsWall(wall))
            {
                GooWalls.Rays++;
                if (!Cast(back + Vector3.down * 0.6f, -outward, 2.5f, out wall) || !IsWall(wall)) return;
            }
            var p = Open(wall, false, out int face);
            if (p == null || p.Curtains[face] >= CurtainsAFace) return;
            var local = ToLocal(WallN(p.Bin), wall.point);
            for (int i = 0; i < p.Curtains[face]; i++)
                if (Mathf.Abs(p.CurtainX[face * CurtainsAFace + i] - local.x) < 1.2f * roof.R) return;
            int n = WallRules.Curtain(roof.Bits, roof.R, Balls);
            if (Hang(p, n, local.x, edge.y - 0.3f, local.y, roof.Noise, roof.Far, roof.Bits, CurtainSpare) == 0) return;
            p.CurtainTop[face * CurtainsAFace + p.Curtains[face]] = edge.y;
            p.CurtainX[face * CurtainsAFace + p.Curtains[face]++] = local.x;
            GooWalls.Curtains++;
            if (!p.Surveyed) return;
            p.Dirty = true;
            RedrawWall(p);
            Spread(p);
        }

        // At an edge or a step: once more, half a radius away from the side that had nothing under it.
        private static bool WallPiece(Panel p, CoverRules rules, RaycastHit hit, int kind, float r, uint bits, double far,
                                      double noise)
        {
            var failed = TryWall(p, rules, hit, kind, r, bits, far, noise);
            if (failed == Fail.None) return true;
            if (failed != Fail.RimMiss && failed != Fail.OffPlane || _bad == 0 || !(_away.sqrMagnitude > 0.04f)) return false;
            var n = hit.normal;
            var from = hit.point + n * RimUp + ToWorld(WallN(p.Bin), _away.normalized) * (0.5f * r);
            GooWalls.Rays++;
            return Cast(from, -n, RimLong, out var beside) && TryWall(p, rules, beside, kind, r, bits, far, noise) == Fail.None;
        }

        // TryAt in the wall's own numbers. _away is local.
        private static Fail TryWall(Panel p, CoverRules rules, RaycastHit hit, int kind, float r, uint bits, double far,
                                    double noise)
        {
            _bad = 0;
            _away = Vector3.zero;
            if (!IsWall(hit)) return Fail.Steep;
            if (hit.collider.attachedRigidbody) return Fail.Moving;
            var normal = WallN(p.Bin);
            var point = hit.point;
            var n = hit.normal;
            var local = ToLocal(normal, point);
            var ln = ToLocal(normal, n);
            if (ln.y < 0.9f) return Fail.OffPlane;
            Hits[0] = local.x;
            Hits[1] = local.y;
            Hits[2] = local.z;
            BlobRules.Basis(ln.x, ln.y, ln.z, out var ux, out var uy, out var uz, out var vx, out var vy, out var vz);
            int rim = BlobRules.Rim[kind];
            double turn = BlobRules.Turn(bits);
            float tolerance = (float)BlobRules.Tolerance[kind];
            bool missed = false;
            for (int k = 0; k < rim; k++)
            {
                double a = turn + 2 * Math.PI * k / rim, c = Math.Cos(a) * r, s = Math.Sin(a) * r;
                var out_ = new Vector3((float)(ux * c + vx * s), (float)(uy * c + vy * s), (float)(uz * c + vz * s));
                GooWalls.Rays++;
                if (!Cast(point + n * RimUp + ToWorld(normal, out_), -n, RimLong, out var under))
                {
                    missed = true;
                    _bad++;
                    _away -= out_ / r;
                    continue;
                }
                var at = ToLocal(normal, under.point);
                if (Mathf.Abs(Vector3.Dot(at - local, ln)) > tolerance)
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
                               out var off) || ny < 0.9)
                return Fail.OffPlane;
            if (p.Count >= p.Pieces.Length)
            {
                GooWalls.Full++;
                return Fail.None;
            }
            // Under the island's ground: never seen.
            var world = ToWorld(normal, new Vector3((float)px, (float)py, (float)pz));
            GooWalls.Rays++;
            _raysNow++;
            if (Disasters.Ground.Terrain(world.x, world.z, out var ground) && ground > world.y + 0.3)
            {
                GooWalls.Buried++;
                return Fail.None;
            }
            p.Pieces[p.Count++] = new BlobRules.Piece
            {
                X = (float)px, Y = (float)py, Z = (float)pz, Nx = (float)nx, Ny = (float)ny, Nz = (float)nz, R = r,
                // So that Shown, share times level over noise, has the wall's share.
                Noise = (float)(noise / p.WallBy), Lift = (float)off, Far = far, Bits = bits, Kind = (byte)kind, Slot = (byte)(p.Count - 1),
            };
            GooWalls.Pieces[kind]++;
            return Fail.None;
        }

        // One ray at the wall into each side neighbour that is not there, level with this panel's piece nearest to it.
        private static void Spread(Panel p)
        {
            var n = WallN(p.Bin);
            for (int side = 0; side < 4; side++)
            {
                int dx = side == 0 ? 1 : side == 1 ? -1 : 0, dz = side == 2 ? 1 : side == 3 ? -1 : 0;
                int best = 0;
                double most = double.MinValue;
                for (int i = 0; i < p.Count; i++)
                {
                    double toward = p.Pieces[i].X * dx + p.Pieces[i].Z * dz;
                    if (toward <= most) continue;
                    most = toward;
                    best = i;
                }
                var piece = p.Pieces[best];
                float x = dx > 0 ? (p.Ix + 1) * 16 + 2 : dx < 0 ? p.Ix * 16 - 2 : piece.X,
                    z = dz > 0 ? (p.Iz + 1) * 16 + 2 : dz < 0 ? p.Iz * 16 - 2 : piece.Z,
                    depth = piece.Y;
                if (PanelNear(p.Bin, p.Ix + dx, p.Iz + dz, depth, out _) != null) continue;
                GooWalls.Rays++;
                if (Cast(ToWorld(n, new Vector3(x, depth, z)) + n * RimUp, -n, RimLong, out var hit)) Found(hit);
            }
        }

        // ------------------------------------------------------------------ drawing

        private static void RedrawWall(Panel p)
        {
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dz == 0) continue;
                    Panel first = null;
                    for (int f = 0; f < p.Faces; f++)
                    {
                        var beside = PanelNear(p.Bin, p.Ix + dx, p.Iz + dz, p.Depth[f], out _);
                        if (beside == null || beside == first) continue;
                        first = beside;
                        if (beside.Surveyed) beside.Dirty = true;
                    }
                }
        }

        // The panels after the tiles, with what is left of their number and time.
        private static int DrawWalls(int done, long began)
        {
            if (!GooWalls.On) return 0;
            int had = done;
            for (int n = 0; n < MostPanels && done < EmitsAFrame; n++)
            {
                if ((Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency >= GooCover.EmitBudgetMs) break;
                _wallEmit = (_wallEmit + 1) % MostPanels;
                var p = Walls[_wallEmit];
                if (p == null || !p.Used || !p.Surveyed || !p.Dirty) continue;
                EmitWall(p);
                done++;
            }
            return done - had;
        }

        private static void EmitWall(Panel p)
        {
            long began = Stopwatch.GetTimestamp();
            double ox = p.Ix * 16.0, oz = p.Iz * 16.0;
            MergeRules.Start(GooCover.Combine ? p.Detail : Math.Min(p.Detail, MergeRules.Middle), GooCover.Combine, ox, oz);
            // Every piece is there (-1): a panel's pieces don't land site by site as a tile's do, and with the tiles' sixteen
            // sites the pieces from the 64th on were left out.
            MergeRules.Add(p.Pieces, p.Count, GooCover.Rules, (double)p.Step / CoverRules.Steps, p.Left, ox, oz, -1);
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dz == 0) continue;
                    Panel first = null;
                    for (int f = 0; f < p.Faces; f++)
                    {
                        var beside = PanelNear(p.Bin, p.Ix + dx, p.Iz + dz, p.Depth[f], out _);
                        if (beside == null || beside == first || beside.Count == 0) continue;
                        first = beside;
                        MergeRules.Add(beside.Pieces, beside.Count, GooCover.Rules, (double)beside.Step / CoverRules.Steps, beside.Left, beside.Ix * 16.0,
                                       beside.Iz * 16.0, -1);
                    }
                }
            MergeRules.Cut(CoverPoints, CoverNormals, CoverUv, CoverTriangles, out int vertices, out int indices);
            p.Vertices = vertices;
            if (vertices == 0)
            {
                if (p.Mesh) p.Mesh.Clear();
                if (p.Object) p.Object.SetActive(false);
            }
            else
            {
                if (!p.Object)
                {
                    var stays = GooView.Stays;
                    var look = CoverLook(2);
                    // Not there yet: it stays owed.
                    if (!stays || !look) return;
                    if (!p.Mesh) p.Mesh = new Mesh { name = "Disasters cover wall", hideFlags = HideFlags.DontUnloadUnusedAsset };
                    p.Object = GooView.Thing("wall", p.Mesh, look, stays.transform);
                    p.Look = 2;
                }
                for (int i = 0, k = 0; i < vertices; i++, k += 3)
                {
                    Points[i] = new Vector3(CoverPoints[k], CoverPoints[k + 1], CoverPoints[k + 2]);
                    Normals[i] = new Vector3(CoverNormals[k], CoverNormals[k + 1], CoverNormals[k + 2]);
                    Uv[i] = new Vector2(CoverUv[i], 0f);
                }
                Send(p.Mesh, vertices, CoverTriangles, indices);
                // Mesh x along the wall, y out of it, z up it.
                var n = WallN(p.Bin);
                p.Object.transform.SetPositionAndRotation(ToWorld(n, new Vector3((float)ox, 0f, (float)oz)), Quaternion.LookRotation(Vector3.up, n));
                p.Object.SetActive(true);
            }
            p.Dirty = false;
            double ms = (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
            GooWalls.Emits++;
            GooWalls.MsSum += ms;
            GooWalls.MsWorst = Math.Max(GooWalls.MsWorst, ms);
        }

        // ------------------------------------------------------------------ going

        private static void FreePanel(int slot)
        {
            var p = Walls[slot];
            if (_wall == p) _wall = null;
            WallMap.Remove(WallRules.Key(p.Bin, p.Ix, p.Iz, p.Id));
            if (p.Surveyed) RedrawWall(p);
            p.Used = p.Surveyed = p.Dirty = false;
            for (int f = 0; f < FacesAPanel; f++)
            {
                GooWalls.Curtains -= p.Curtains[f];
                p.Curtains[f] = 0;
            }
            p.Count = p.Faces = p.Vertices = p.DripAt = 0;
            if (p.Mesh) p.Mesh.Clear();
            if (p.Object) p.Object.SetActive(false);
            GooWalls.Panels--;
        }

        private static void DropWalls()
        {
            for (int i = 0; i < MostPanels; i++)
                if (Walls[i] != null && Walls[i].Used) FreePanel(i);
            _wall = null;
            _reprobe = null;
        }

        /// <summary>Every panel goes and every looked-at tile is probed again: after a switch changed.</summary>
        internal static void WallRedo()
        {
            DropWalls();
            foreach (var t in Slots)
                if (t != null && t.Used && t.Cover && t.Surveyed) t.Reprobe = true;
        }

        private static int WallPending()
        {
            if (!GooWalls.On) return 0;
            int n = 0;
            foreach (var p in Walls)
                if (p != null && p.Used && (!p.Surveyed || p.Dirty)) n++;
            foreach (var t in Slots)
                if (t != null && t.Used && t.Cover && t.Reprobe) n++;
            return n;
        }

        internal static void WallTotals(out int withPieces, out int pieces, out int vertices)
        {
            withPieces = pieces = vertices = 0;
            foreach (var p in Walls)
            {
                if (p == null || !p.Used) continue;
                if (p.Count > 0) withPieces++;
                pieces += p.Count;
                vertices += p.Vertices;
            }
        }

        /// <summary>Drawn panels within a flat radius of a place, the fullest first: the middle of each one's pieces, its wall's
        /// normal and its pieces' number. For the self-test.</summary>
        internal static List<(Vector3 At, Vector3 Normal, int Pieces)> WallPlaces(Vector3 middle, float radius)
        {
            var found = new List<(Vector3, Vector3, int)>();
            foreach (var p in Walls)
            {
                if (p == null || !p.Used || !p.Surveyed || p.Count == 0 || p.Vertices == 0) continue;
                var n = WallN(p.Bin);
                var sum = Vector3.zero;
                for (int i = 0; i < p.Count; i++) sum += ToWorld(n, new Vector3(p.Pieces[i].X, p.Pieces[i].Y, p.Pieces[i].Z));
                var at = sum / p.Count;
                float dx = at.x - middle.x, dz = at.z - middle.z;
                if (dx * dx + dz * dz <= radius * radius) found.Add((at, n, p.Count));
            }
            found.Sort((a, b) => b.Item3.CompareTo(a.Item3));
            return found;
        }

        /// <summary>The curtains within a flat radius of a place: the roof's edge each hangs from, on its wall, and the wall's
        /// normal. For the self-test.</summary>
        internal static List<(Vector3 Top, Vector3 Normal)> CurtainPlaces(Vector3 middle, float radius)
        {
            var found = new List<(Vector3, Vector3)>();
            foreach (var p in Walls)
            {
                if (p == null || !p.Used) continue;
                var n = WallN(p.Bin);
                for (int f = 0; f < p.Faces; f++)
                    for (int i = 0; i < p.Curtains[f]; i++)
                    {
                        var top = ToWorld(n, new Vector3(p.CurtainX[f * CurtainsAFace + i], (float)p.Depth[f], p.CurtainTop[f * CurtainsAFace + i]));
                        float dx = top.x - middle.x, dz = top.z - middle.z;
                        if (dx * dx + dz * dz <= radius * radius) found.Add((top, n));
                    }
            }
            return found;
        }

        /// <summary>The pieces of the panel nearest a place, for the log.</summary>
        internal static string WallPieces(Vector3 middle)
        {
            Panel best = null;
            foreach (var p in Walls)
                if (p != null && p.Used && p.Count > 0 && (best == null || (p.Middle - middle).sqrMagnitude < (best.Middle - middle).sqrMagnitude)) best = p;
            if (best == null) return "no panel with pieces";
            var said = new System.Text.StringBuilder(FormattableString.Invariant(
                $"panel bin {best.Bin} ({best.Ix},{best.Iz}) faces {best.Faces}, step {best.Step}, detail {best.Detail}, wall part {best.WallBy:F2}, {best.Count} pieces:"));
            for (int i = 0; i < best.Count; i++)
            {
                var p = best.Pieces[i];
                said.Append(FormattableString.Invariant($" k{p.Kind} r{p.R:F1} ({p.X - best.Ix * 16:F1},{p.Z - best.Iz * 16:F1}) out{p.Ny:F2} lift{p.Lift:F2};"));
            }
            return said.ToString();
        }
    }
}
