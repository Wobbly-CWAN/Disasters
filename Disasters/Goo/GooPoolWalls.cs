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
        private const int MostPanels = 384, PanelChecks = 4, FacesAPanel = 2, PerFace = BlobRules.Sites * 4;
        private const float ProbeHigh = 1.6f, ProbeLong = 12f, WallSteep = 0.35f, SameFace = 1f;

        private sealed class Panel
        {
            internal bool Used, Surveyed, Dirty;
            internal int Bin, Ix, Iz, Faces, Next, Count, Step, Detail, Look, Vertices;
            internal readonly double[] Depth = new double[FacesAPanel];
            internal double Far, Ms, WallBy;
            internal Vector3 Middle;
            internal readonly BlobRules.Piece[] Pieces = new BlobRules.Piece[BlobRules.MostPieces];
            internal Mesh Mesh;
            internal GameObject Object;
        }

        private static readonly Panel[] Walls = new Panel[MostPanels];
        private static readonly Dictionary<long, int> WallMap = new Dictionary<long, int>(MostPanels);
        private static Panel _wall;
        private static Tile _reprobe;
        private static int _wallCheck, _wallEmit, _buildingLayer = -1, _worldLayer, _largeLayer;

        private static Panel PanelAt(int bin, int ix, int iz) => WallMap.TryGetValue(WallRules.Key(bin, ix, iz), out var slot) ? Walls[slot] : null;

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

        // ------------------------------------------------------------------ finding

        // True once the tile's probes are done; false when the frame's rays ran out.
        private static bool WallProbes(Tile t)
        {
            if (!GooWalls.On) return true;
            if (_buildingLayer < 0)
            {
                _buildingLayer = LayerMask.NameToLayer("Building");
                _worldLayer = LayerMask.NameToLayer("World");
                _largeLayer = LayerMask.NameToLayer("WorldLarge");
            }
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
        private static bool Known(int bin, Vector3 at)
        {
            for (int d = -1; d <= 1; d++)
            {
                int b = (bin + d + WallRules.Bins) % WallRules.Bins;
                WallRules.Local(b, at.x, at.y, at.z, out var lx, out var ly, out var lz);
                var p = PanelAt(b, WallRules.Index(lx), WallRules.Index(lz));
                if (p == null) continue;
                for (int f = 0; f < p.Faces; f++)
                    if (Math.Abs(p.Depth[f] - ly) < SameFace) return true;
            }
            return false;
        }

        // A level or spreading ray met something upright: its panel and face are opened, if they are new and out of doors.
        private static void Found(in RaycastHit hit)
        {
            if (!IsWall(hit)) return;
            if (hit.collider.attachedRigidbody)
            {
                GooWalls.Moving++;
                return;
            }
            var n = new Vector3(hit.normal.x, 0f, hit.normal.z).normalized;
            int bin = WallRules.Bin(n.x, n.z);
            var at = hit.point;
            if (Known(bin, at)) return;
            // Under a roof on both counts is indoors, seen through an open door; under one is under an eave.
            GooWalls.Rays++;
            if (Cast(at + n * 0.7f, Vector3.up, 60f, out _))
            {
                GooWalls.Rays++;
                if (Cast(at + n * 2.5f, Vector3.up, 60f, out _))
                {
                    GooWalls.Indoors++;
                    return;
                }
            }
            if (Disasters.Ground.InAmbient(at + n * 0.3f))
            {
                GooWalls.Ambient++;
                return;
            }
            WallRules.Local(bin, at.x, at.y, at.z, out var lx, out var ly, out var lz);
            int ix = WallRules.Index(lx), iz = WallRules.Index(lz);
            var p = PanelAt(bin, ix, iz);
            if (p == null) p = OpenPanel(bin, ix, iz, ly);
            else if (p.Faces >= FacesAPanel)
            {
                GooWalls.FacesDropped++;
                return;
            }
            if (p == null) return;
            p.Depth[p.Faces++] = ly;
            p.Surveyed = false;
            GooWalls.Found++;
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
            p.Surveyed = p.Dirty = false;
            p.Bin = bin;
            p.Ix = ix;
            p.Iz = iz;
            p.Faces = p.Next = p.Count = p.Vertices = 0;
            p.Ms = 0;
            p.Middle = new Vector3((float)x, (float)y, (float)z);
            p.Far = CoverRules.Distance(x, z);
            var n = WallN(bin);
            var plant = new Vector2((float)(GooPlan.PlantX - x), (float)(GooPlan.PlantZ - z)).normalized;
            p.WallBy = WallRules.WallBy(n.x * plant.x + n.z * plant.y);
            p.Step = GooCover.StepAt(p.Far + Corner);
            p.Detail = DetailAt(PanelAway(p), MergeRules.Far);
            p.Look = 2;
            WallMap[WallRules.Key(bin, ix, iz)] = free;
            GooWalls.Panels++;
            GooWalls.MostSeen = Math.Max(GooWalls.MostSeen, GooWalls.Panels);
            return p;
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
                int step = GooCover.StepAt(p.Far + Corner);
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
            p.Ms += (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
            if (p.Next < p.Faces * PerFace) return false;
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
            int slot = face * PerFace + site * 4 + quarter;
            if (WallPiece(p, rules, hit, BlobRules.Small, slot, (float)r, bits, far, noise)) return;
            BlobRules.Place(seed, p.Ix, p.Iz, site, BlobRules.Dab, quarter, out _, out _, out r, out bits);
            WallPiece(p, rules, hit, BlobRules.Dab, slot, (float)r, bits, far, noise);
        }

        // At an edge or a step: once more, half a radius away from the side that had nothing under it.
        private static bool WallPiece(Panel p, CoverRules rules, RaycastHit hit, int kind, int slot, float r, uint bits, double far,
                                      double noise)
        {
            var failed = TryWall(p, rules, hit, kind, slot, r, bits, far, noise);
            if (failed == Fail.None) return true;
            if (failed != Fail.RimMiss && failed != Fail.OffPlane || _bad == 0 || !(_away.sqrMagnitude > 0.04f)) return false;
            var n = hit.normal;
            var from = hit.point + n * RimUp + ToWorld(WallN(p.Bin), _away.normalized) * (0.5f * r);
            GooWalls.Rays++;
            return Cast(from, -n, RimLong, out var beside) && TryWall(p, rules, beside, kind, slot, r, bits, far, noise) == Fail.None;
        }

        // TryAt in the wall's own numbers. _away is local.
        private static Fail TryWall(Panel p, CoverRules rules, RaycastHit hit, int kind, int slot, float r, uint bits, double far,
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
            if (p.Count >= p.Pieces.Length) return Fail.None;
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
                Noise = (float)(noise / p.WallBy), Lift = (float)off, Far = far, Bits = bits, Kind = (byte)kind, Slot = (byte)slot,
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
                if (PanelAt(p.Bin, p.Ix + dx, p.Iz + dz) != null) continue;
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
                    depth = (float)p.Depth[piece.Slot / PerFace];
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
                    var beside = PanelAt(p.Bin, p.Ix + dx, p.Iz + dz);
                    if (beside != null && beside.Surveyed) beside.Dirty = true;
                }
        }

        // The panels after the tiles, with what is left of their number and time.
        private static void DrawWalls(int done, long began)
        {
            if (!GooWalls.On) return;
            for (int n = 0; n < MostPanels && done < EmitsAFrame; n++)
            {
                if ((Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency >= GooCover.EmitBudgetMs) break;
                _wallEmit = (_wallEmit + 1) % MostPanels;
                var p = Walls[_wallEmit];
                if (p == null || !p.Used || !p.Surveyed || !p.Dirty) continue;
                EmitWall(p);
                done++;
            }
        }

        private static void EmitWall(Panel p)
        {
            long began = Stopwatch.GetTimestamp();
            double ox = p.Ix * 16.0, oz = p.Iz * 16.0;
            MergeRules.Start(GooCover.Combine ? p.Detail : Math.Min(p.Detail, MergeRules.Middle), GooCover.Combine, ox, oz);
            MergeRules.Add(p.Pieces, p.Count, GooCover.Rules, (double)p.Step / CoverRules.Steps, null, ox, oz);
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dz == 0) continue;
                    var beside = PanelAt(p.Bin, p.Ix + dx, p.Iz + dz);
                    if (beside == null || beside.Count == 0) continue;
                    MergeRules.Add(beside.Pieces, beside.Count, GooCover.Rules, (double)beside.Step / CoverRules.Steps, null, beside.Ix * 16.0, beside.Iz * 16.0);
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
            WallMap.Remove(WallRules.Key(p.Bin, p.Ix, p.Iz));
            if (p.Surveyed) RedrawWall(p);
            p.Used = p.Surveyed = p.Dirty = false;
            p.Count = p.Faces = p.Vertices = 0;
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
