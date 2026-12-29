using System;
using System.Diagnostics;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>The pool's tiles under the cover (plan-goo-9 1.4): which there are round the cameras, the ground they see from
    /// the sky, and the cover's term in their field. One new tile a frame.</summary>
    internal static partial class GooPool
    {
        /// <summary>Slots the cover leaves for puddles elsewhere.</summary>
        private const int Spare = 40;
        private const int MostCover = MostSlots - Spare;
        private const int Span = 14, Tries = 24, Checks = 8;
        private const float Sky = 600f, Down = 700f, SteepOver = 1.2f, EdgeOff = 0.15f;
        /// <summary>From a tile's middle to its corner.</summary>
        private const double Corner = 11.4;

        // Tile offsets round a camera, nearest first, two numbers each.
        private static readonly int[] Offsets = Round();
        private static readonly int[] Cursor = new int[8];
        private static int _turn, _check, _hold;
        private static Tile _surveying;
        private static double _surveyMs, _reach;
        private static bool _forCover;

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

        /// <summary>Levels, cell sizes and places of the cover's tiles; then one new tile, or the rest of the last one.</summary>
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
                int step = GooCover.StepAt(t.Far + Corner);
                float away = Away(t);
                bool coarse = away > GooCover.FineWithin + (t.Coarsely ? 0 : 4);
                if (step == t.Step && coarse == t.Coarsely) continue;
                t.Step = step;
                t.Coarsely = coarse;
                t.Dirty = true;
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
            if (_surveying != null)
            {
                Survey(_surveying);
                return;
            }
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
                if (GooCover.StepAt(far - Corner) <= 0 || !Puddles.Ground(new Vector3((float)x, 0f, (float)z))) continue;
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
                t.Rows = 0;
                t.Far = far;
                t.Mid = eye.y;
                t.Step = GooCover.StepAt(far + Corner);
                t.Coarsely = Away(t) > GooCover.FineWithin;
                CoverTiles++;
                _surveying = t;
                _surveyMs = 0;
                Survey(t);
                return;
            }
        }

        // The ground at its nodes as the sky sees it, a metre apart, and where no goo can lie.
        private static void Survey(Tile t)
        {
            long began = Stopwatch.GetTimestamp();
            if (t.Steep == null)
            {
                t.Steep = new bool[256];
                t.Wet = new bool[256];
            }
            int last = Math.Min(16, t.Rows + GooCover.Rows), solid = Ground.Solid;
            for (int j = t.Rows; j < last; j++)
                for (int i = 0; i < 16; i++)
                {
                    int node = j * 16 + i;
                    float x = t.Tx * 16 + i, z = t.Tz * 16 + j, y = t.High[node];
                    if (float.IsNaN(y))
                    {
                        GooCover.Rays++;
                        if (Physics.Raycast(new Vector3(x, Sky, z), Vector3.down, out var hit, Down, solid, QueryTriggerInteraction.Ignore))
                            t.High[node] = y = hit.point.y;
                    }
                    t.Wet[node] = Ground.Lake(x, z)
                                  || Weather.ModSea.Depth(x, z) > 0.5 && (float.IsNaN(y) || y < Weather.ModSea.Surface(x, z) - 0.3);
                }
            t.Rows = last;
            _surveyMs += (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
            if (last < 16) return;
            _surveying = null;
            GooCover.Made++;
            GooCover.SurveyWorst = Math.Max(GooCover.SurveyWorst, _surveyMs);
            if (_surveyMs > GooCover.SlowSurveyMs) GooCover.Rows = Math.Min(GooCover.Rows, 8);
            float sum = 0;
            int known = 0;
            for (int j = 0; j < 16; j++)
                for (int i = 0; i < 16; i++)
                {
                    int node = j * 16 + i;
                    float y = t.High[node];
                    bool none = float.IsNaN(y);
                    // A neighbour with no height is NaN: no difference is over anything then.
                    t.Steep[node] = none || i > 0 && Math.Abs(t.High[node - 1] - y) > SteepOver || i < 15 && Math.Abs(t.High[node + 1] - y) > SteepOver
                                    || j > 0 && Math.Abs(t.High[node - 16] - y) > SteepOver || j < 15 && Math.Abs(t.High[node + 16] - y) > SteepOver;
                    if (none) continue;
                    sum += y;
                    known++;
                }
            if (known > 0) t.Mid = sum / known;
            t.Surveyed = t.Dirty = true;
            // Their far edges are this tile's first nodes.
            Redraw(t, t.Tx - 1, t.Tz, 15, 16, 0, 16);
            Redraw(t, t.Tx, t.Tz - 1, 240, 1, 0, 1);
            Redraw(t, t.Tx - 1, t.Tz - 1, 255, 0, 0, 0);
        }

        // The neighbour drew its far edge from its own last nodes: again only when this tile's first ones say otherwise. Its
        // node theirs + k * theirStep lies beside this one's ours + k * ourStep; no steps for the single corner node.
        private static void Redraw(Tile t, int tx, int tz, int theirs, int theirStep, int ours, int ourStep)
        {
            var other = Find(tx, tz);
            if (other == null || !other.Cover || !other.Surveyed) return;
            int count = theirStep == 0 ? 1 : 16;
            for (int k = 0; k < count; k++)
            {
                int a = theirs + k * theirStep, b = ours + k * ourStep;
                if (other.Steep[a] == t.Steep[b] && other.Wet[a] == t.Wet[b] && !(Math.Abs(other.High[a] - t.High[b]) > EdgeOff)) continue;
                other.Dirty = true;
                return;
            }
        }

        // The cover's term at the field's nodes, after the discs'; Near holds the tile and its neighbours.
        private static void AddCover(Tile t, bool coarse)
        {
            int cells = PoolRules.Cells(coarse);
            double cell = PoolRules.Cell(coarse), ox = t.Tx * 16.0, oz = t.Tz * 16.0;
            for (int j = -1; j <= cells + 1; j++)
                for (int i = -1; i <= cells + 1; i++)
                {
                    double x = i * cell, z = j * cell;
                    // The metre node nearest: the neighbour's where it has looked, else this tile's edge.
                    int ni = (int)Math.Floor(x + 0.5), nj = (int)Math.Floor(z + 0.5);
                    var tile = Near[((nj >> 4) + 1) * 3 + (ni >> 4) + 1];
                    int node;
                    if (tile != null && tile.Surveyed) node = (nj & 15) * 16 + (ni & 15);
                    else
                    {
                        tile = t;
                        node = Math.Max(0, Math.Min(15, nj)) * 16 + Math.Max(0, Math.Min(15, ni));
                    }
                    if (tile.Steep[node] || tile.Wet[node]) continue;
                    Scratch.F[PoolRules.Node(i, j)] += GooCover.FieldAt(ox + x, oz + z);
                }
        }

        private static void Uncover(int slot)
        {
            var t = Slots[slot];
            if (_surveying == t) _surveying = null;
            t.Cover = t.Surveyed = false;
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
            FarClear();
        }

        private static void Hide(Tile t)
        {
            if (!t.Shows) return;
            t.Shows = false;
            FarTouch(t.Tx, t.Tz);
        }

        /// <summary>The cover lies at this point of the ground or a roof (within a metre up or down); with
        /// <paramref name="deep"/>, in one of its thick patches.</summary>
        internal static bool CoverAt(Vector3 at, bool deep)
        {
            var rules = GooCover.Rules;
            if (rules == null) return false;
            var t = Find(Mathf.FloorToInt(at.x / 16f), Mathf.FloorToInt(at.z / 16f));
            if (t == null || !t.Cover || !t.Surveyed) return false;
            int i = Math.Max(0, Math.Min(15, Mathf.RoundToInt(at.x - t.Tx * 16))), j = Math.Max(0, Math.Min(15, Mathf.RoundToInt(at.z - t.Tz * 16)));
            int node = j * 16 + i;
            if (t.Steep[node] || t.Wet[node] || !(Math.Abs(t.High[node] - at.y) <= 1f)) return false;
            if (!deep) return GooCover.FieldAt(at.x, at.z) >= 0.5;
            int step = GooCover.StepAt(CoverRules.Distance(at.x, at.z));
            return step > 0 && rules.Deep(at.x, at.z, (double)step / CoverRules.Steps);
        }

        /// <summary>A looked-at tile of the cover is there, on dry ground: for the self-test's shares.</summary>
        internal static bool CoverKnows(Vector3 at)
        {
            var t = Find(Mathf.FloorToInt(at.x / 16f), Mathf.FloorToInt(at.z / 16f));
            if (t == null || !t.Cover || !t.Surveyed) return false;
            int i = Math.Max(0, Math.Min(15, Mathf.RoundToInt(at.x - t.Tx * 16))), j = Math.Max(0, Math.Min(15, Mathf.RoundToInt(at.z - t.Tz * 16)));
            return !t.Wet[j * 16 + i];
        }

        /// <summary>Tiles of the cover still to be looked at or drawn, near and far. The self-test waits for none.</summary>
        internal static int CoverPending()
        {
            int n = _surveying != null ? 1 : 0;
            foreach (var t in Slots)
                if (t != null && t.Used && t.Cover && t.Surveyed && t.Dirty) n++;
            return n + FarPending();
        }
    }
}
