using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Goo
{
    /// <summary>The cover from afar (plan-goo-9 1.6): 128 m tiles with 8 m cells out past the near tiles, so that the air sees
    /// no edge. One is looked at or drawn a frame, and a cell a near tile draws is left out.</summary>
    internal static partial class GooPool
    {
        private const int MostFar = 160, FarSpan = 11, FarChecks = 4, FarNodes = CoverRules.FarSide * CoverRules.FarSide;
        private const double FarOut = 1400, FarWide = CoverRules.FarCells * CoverRules.FarCell, FarCorner = 90.5;
        // Near tiles along a far tile's side, and far cells along a near tile's.
        private const int FarPer = 8;

        private sealed class FarTile
        {
            internal bool Used, Surveyed, Dirty, Loaded;
            internal int Fx, Fz, Levels;
            internal readonly double[] High = new double[FarNodes];
            internal readonly bool[] Wet = new bool[FarNodes];
            internal Mesh Mesh;
            internal GameObject Object;
        }

        private static readonly FarTile[] Fars = new FarTile[MostFar];
        private static readonly Dictionary<long, int> FarMap = new Dictionary<long, int>(MostFar);
        // Tiles with no land in them, not asked about again.
        private static readonly HashSet<long> Sea = new HashSet<long>();
        private static readonly double[] FarField = new double[FarNodes];
        private static readonly bool[] FarSkip = new bool[CoverRules.FarCells * CoverRules.FarCells];
        private static readonly float[] FarPoints = new float[3 * CoverRules.FarMostVertices], FarUv = new float[CoverRules.FarMostVertices];
        // At most four triangles a cell.
        private static readonly int[] FarTriangles = new int[12 * CoverRules.FarCells * CoverRules.FarCells];
        private static readonly int[] FarOffsets = FarRound();
        private static int _farCheck, _farTurn;
        private static bool _farBuilt;

        /// <summary>Far tiles there are.</summary>
        internal static int FarTiles => FarMap.Count;

        private static int[] FarRound()
        {
            const int side = 2 * FarSpan + 1;
            var keys = new int[side * side];
            var at = new int[side * side];
            for (int i = 0; i < at.Length; i++)
            {
                int x = i % side - FarSpan, z = i / side - FarSpan;
                keys[i] = x * x + z * z;
                at[i] = i;
            }
            Array.Sort(keys, at);
            var offsets = new int[2 * side * side];
            for (int i = 0; i < at.Length; i++)
            {
                offsets[2 * i] = at[i] % side - FarSpan;
                offsets[2 * i + 1] = at[i] / side - FarSpan;
            }
            return offsets;
        }

        private static double FarAway(int fx, int fz) => Flat((fx + 0.5) * FarWide, (fz + 0.5) * FarWide);

        // The drawn steps at its corners and middle: it is drawn again when one changes.
        private static int FarLevels(int fx, int fz)
        {
            double x = fx * FarWide, z = fz * FarWide;
            int code = GooCover.StepAt(CoverRules.Distance(x, z));
            code = code * 9 + GooCover.StepAt(CoverRules.Distance(x + FarWide, z));
            code = code * 9 + GooCover.StepAt(CoverRules.Distance(x, z + FarWide));
            code = code * 9 + GooCover.StepAt(CoverRules.Distance(x + FarWide, z + FarWide));
            return code * 9 + GooCover.StepAt(CoverRules.Distance(x + FarWide / 2, z + FarWide / 2));
        }

        // A near tile there came or went.
        private static void FarTouch(int tx, int tz)
        {
            if (FarMap.TryGetValue(PoolRules.Key(tx >> 3, tz >> 3), out var slot)) Fars[slot].Dirty = true;
        }

        internal static void FarFrame()
        {
            if (GooCover.EyeCount == 0) return;
            for (int n = 0; n < FarChecks; n++)
            {
                _farCheck = (_farCheck + 1) % MostFar;
                var t = Fars[_farCheck];
                if (t == null || !t.Used) continue;
                if (FarAway(t.Fx, t.Fz) > FarOut + 200) FarFree(_farCheck);
                else if (t.Surveyed && Puddles.Ground(FarMiddle(t.Fx, t.Fz)) != t.Loaded) t.Surveyed = false;
            }
            FarTile look = null, draw = null;
            double lookAway = double.MaxValue, drawAway = double.MaxValue;
            for (int i = 0; i < MostFar; i++)
            {
                var t = Fars[i];
                if (t == null || !t.Used) continue;
                int levels = FarLevels(t.Fx, t.Fz);
                if (levels != t.Levels) t.Dirty = true;
                t.Levels = levels;
                if (t.Surveyed && !t.Dirty) continue;
                double away = FarAway(t.Fx, t.Fz);
                if (!t.Surveyed)
                {
                    if (away < lookAway) { look = t; lookAway = away; }
                }
                else if (away < drawAway) { draw = t; drawAway = away; }
            }
            if (look == null) look = FarAdd();
            // By turns, so that neither waits for all of the other.
            if (look != null && (draw == null || _farBuilt))
            {
                FarSurvey(look);
                _farBuilt = false;
            }
            else if (draw != null)
            {
                FarBuild(draw);
                _farBuilt = true;
            }
        }

        private static Vector3 FarMiddle(int fx, int fz) => new Vector3((float)((fx + 0.5) * FarWide), 0f, (float)((fz + 0.5) * FarWide));

        private static bool Land(int fx, int fz)
        {
            for (int i = 0; i < 5; i++)
                for (int j = 0; j < 5; j++)
                    if (Island.Land(new Point2((fx + i / 4.0) * FarWide, (fz + j / 4.0) * FarWide))) return true;
            return false;
        }

        // The nearest wanted tile there isn't yet, round one camera a frame.
        private static FarTile FarAdd()
        {
            _farTurn = (_farTurn + 1) % GooCover.EyeCount;
            var eye = GooCover.Eyes[_farTurn];
            int ex = (int)Math.Floor(eye.x / FarWide), ez = (int)Math.Floor(eye.z / FarWide);
            for (int n = 0; n < FarOffsets.Length; n += 2)
            {
                int fx = ex + FarOffsets[n], fz = ez + FarOffsets[n + 1];
                long key = PoolRules.Key(fx, fz);
                if (FarMap.ContainsKey(key) || Sea.Contains(key)) continue;
                double x = (fx + 0.5) * FarWide, z = (fz + 0.5) * FarWide, dx = x - eye.x, dz = z - eye.z;
                double away = Math.Sqrt(dx * dx + dz * dz);
                if (away > FarOut || GooCover.StepAt(CoverRules.Distance(x, z) - FarCorner) <= 0) continue;
                if (!Land(fx, fz)) { Sea.Add(key); continue; }
                int slot = -1;
                for (int i = 0; i < MostFar && slot < 0; i++)
                    if (Fars[i] == null || !Fars[i].Used) slot = i;
                if (slot < 0)
                {
                    // The furthest gives way to a clearly nearer one.
                    double most = away + FarWide;
                    for (int i = 0; i < MostFar; i++)
                    {
                        double other = FarAway(Fars[i].Fx, Fars[i].Fz);
                        if (other <= most) continue;
                        most = other;
                        slot = i;
                    }
                    if (slot < 0)
                    {
                        GooCover.FarNoSlot++;
                        return null;
                    }
                    FarFree(slot);
                }
                if (Fars[slot] == null) Fars[slot] = new FarTile();
                var t = Fars[slot];
                t.Used = true;
                t.Surveyed = t.Dirty = false;
                t.Fx = fx;
                t.Fz = fz;
                t.Levels = FarLevels(fx, fz);
                FarMap[key] = slot;
                return t;
            }
            return null;
        }

        // The ground at its nodes: from the sky where the chunk is there, else the terrain, else the coarse map.
        private static void FarSurvey(FarTile t)
        {
            long began = Stopwatch.GetTimestamp();
            int solid = Ground.Solid;
            for (int j = 0; j < CoverRules.FarSide; j++)
                for (int i = 0; i < CoverRules.FarSide; i++)
                {
                    float x = (float)(t.Fx * FarWide + i * CoverRules.FarCell), z = (float)(t.Fz * FarWide + j * CoverRules.FarCell);
                    double y = double.NaN;
                    if (Puddles.Ground(new Vector3(x, 0f, z)))
                    {
                        if (Physics.Raycast(new Vector3(x, Sky, z), Vector3.down, out var hit, Down, solid, QueryTriggerInteraction.Ignore))
                        {
                            y = hit.point.y;
                            GooCover.FarBySky++;
                        }
                    }
                    else if (Ground.Terrain(x, z, out var h))
                    {
                        y = h;
                        GooCover.FarByTerrain++;
                    }
                    else if (Island.Land(new Point2(x, z)))
                    {
                        y = Island.Height(x, z);
                        GooCover.FarByMap++;
                    }
                    int node = j * CoverRules.FarSide + i;
                    t.High[node] = y;
                    t.Wet[node] = Ground.Lake(x, z)
                                  || Weather.ModSea.Depth(x, z) > 0.5 && (double.IsNaN(y) || y < Weather.ModSea.Surface(x, z) - 0.3);
                }
            t.Loaded = Puddles.Ground(FarMiddle(t.Fx, t.Fz));
            t.Surveyed = t.Dirty = true;
            GooCover.FarMade++;
            GooCover.FarSurveyWorst = Math.Max(GooCover.FarSurveyWorst, (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency);
        }

        private static void FarBuild(FarTile t)
        {
            long began = Stopwatch.GetTimestamp();
            t.Dirty = false;
            for (int j = 0; j < CoverRules.FarSide; j++)
                for (int i = 0; i < CoverRules.FarSide; i++)
                {
                    int node = j * CoverRules.FarSide + i;
                    FarField[node] = t.Wet[node] ? 0 : GooCover.FieldAt(t.Fx * FarWide + i * CoverRules.FarCell, t.Fz * FarWide + j * CoverRules.FarCell);
                }
            for (int dz = 0; dz < FarPer; dz++)
                for (int dx = 0; dx < FarPer; dx++)
                {
                    var near = Find(t.Fx * FarPer + dx, t.Fz * FarPer + dz);
                    bool drawn = near != null && near.Shows;
                    int at = dz * 2 * CoverRules.FarCells + dx * 2;
                    FarSkip[at] = FarSkip[at + 1] = FarSkip[at + CoverRules.FarCells] = FarSkip[at + CoverRules.FarCells + 1] = drawn;
                }
            CoverRules.CutFar(FarField, t.High, FarSkip, FarPoints, FarUv, FarTriangles, out int vertices, out int indices);
            if (vertices == 0)
            {
                if (t.Object) t.Object.SetActive(false);
            }
            else
            {
                if (!t.Object)
                {
                    var stays = GooView.Stays;
                    var look = GooView.WetLook;
                    if (!stays || !look) return;
                    if (!t.Mesh) t.Mesh = new Mesh { name = "Disasters far cover", hideFlags = HideFlags.DontUnloadUnusedAsset };
                    t.Object = GooView.Thing("far", t.Mesh, look, stays.transform);
                    t.Object.transform.position = new Vector3((float)(t.Fx * FarWide), 0f, (float)(t.Fz * FarWide));
                }
                for (int i = 0, k = 0; i < vertices; i++, k += 3)
                {
                    Points[i] = new Vector3(FarPoints[k], FarPoints[k + 1], FarPoints[k + 2]);
                    Normals[i] = Vector3.up;
                    Uv[i] = new Vector2(FarUv[i], 0f);
                }
                Send(t.Mesh, vertices, FarTriangles, indices);
                t.Object.SetActive(true);
            }
            GooCover.FarBuilds++;
            GooCover.FarBuildWorst = Math.Max(GooCover.FarBuildWorst, (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency);
        }

        private static int FarPending()
        {
            int n = 0;
            foreach (var t in Fars)
                if (t != null && t.Used && (!t.Surveyed || t.Dirty)) n++;
            return n;
        }

        private static void FarFree(int slot)
        {
            var t = Fars[slot];
            if (t.Object) Object.Destroy(t.Object);
            if (t.Mesh) Object.Destroy(t.Mesh);
            t.Object = null;
            t.Mesh = null;
            t.Used = t.Surveyed = t.Dirty = false;
            FarMap.Remove(PoolRules.Key(t.Fx, t.Fz));
        }

        private static void FarClear()
        {
            for (int i = 0; i < MostFar; i++)
                if (Fars[i] != null && Fars[i].Used) FarFree(i);
            Sea.Clear();
        }
    }
}
