using System;
using System.Collections.Generic;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>Where the roads are (fix-6 F2): points along the game's own traffic network, by 100 m chunk, read once a world.
    /// The streets' colliders are on no layer of their own, so no ray can tell them. The host's.</summary>
    internal static class RoadCache
    {
        private const float Chunk = 100f, Every = 10f;
        private static readonly Dictionary<long, Vector3[]> Chunks = new Dictionary<long, Vector3[]>();
        private static readonly Dictionary<long, List<Vector3>> Filling = new Dictionary<long, List<Vector3>>();
        private static readonly List<Vector3> Counted = new List<Vector3>(256);
        private static bool _built;
        private static int _roads, _nodes, _points;

        private static long Key(int cx, int cz) => (long)cx << 32 | (uint)cz;

        private static int Of(double x) => (int)Math.Floor(x / Chunk);

        /// <summary>The network has been read: what there is, is known everywhere.</summary>
        internal static bool Scanned(double x, double z, double within = 0) => _built;

        /// <summary>Reads the network, once; asked again while the game has none yet.</summary>
        internal static void Step(List<Vector3> eyes)
        {
            if (_built) return;
            try { Build(); }
            catch (Exception e)
            {
                _built = true;
                Chunks.Clear();
                Filling.Clear();
                Plugin.Write.LogInfo("goo roads: no traffic network: " + e.Message);
            }
        }

        private static void Build()
        {
            var manager = UnitySingleton<TrafficManager>.InstanceExists ? UnitySingleton<TrafficManager>.Instance : null;
            if (manager == null) return;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            _roads = _nodes = _points = 0;
            Filling.Clear();
            foreach (Road road in manager.GetComponentsInChildren<Road>(true))
            {
                _roads++;
                // Not GetRoadNodes(): that is empty before the road has woken.
                foreach (RoadNodeBase node in road.GetComponentsInChildren<RoadNodeBase>(true))
                {
                    _nodes++;
                    var from = node.transform.position;
                    Keep(from);
                    RoadNodeBase next = null;
                    // A decider without its roads may throw: no segment then.
                    try { next = node.GetNextNode(); }
                    catch (Exception) { }
                    if (next == null) continue;
                    var way = next.transform.position - from;
                    float length = way.magnitude;
                    // A jump across the island is no street.
                    if (length > 300f) continue;
                    for (float d = Every; d < length; d += Every) Keep(from + way * (d / length));
                }
            }
            // None yet: the world is still coming.
            if (_nodes == 0) return;
            int most = 0;
            foreach (var pair in Filling)
            {
                Chunks[pair.Key] = pair.Value.ToArray();
                most = Math.Max(most, pair.Value.Count);
            }
            Filling.Clear();
            _built = true;
            Plugin.Write.LogInfo(FormattableString.Invariant(
                $"goo roads: {_roads} roads, {_nodes} nodes, {_points} points kept in {Chunks.Count} chunks; most in a chunk {most}; ") +
                FormattableString.Invariant($"chunks with points within 300 m of the plant {Around(GooPlan.PlantX, GooPlan.PlantZ)}, of the city point {Around(-315, -166)}; ") +
                FormattableString.Invariant($"{watch.Elapsed.TotalMilliseconds:F2} ms"));
        }

        private static int Around(double x, double z)
        {
            int n = 0;
            for (int cx = Of(x - 300); cx <= Of(x + 300); cx++)
                for (int cz = Of(z - 300); cz <= Of(z + 300); cz++)
                    if (Chunks.ContainsKey(Key(cx, cz))) n++;
            return n;
        }

        // Kept unless one is there already (SiteRules.Thin), which looks in this chunk and the eight round it.
        private static void Keep(Vector3 p)
        {
            int px = Of(p.x), pz = Of(p.z);
            for (int cx = px - 1; cx <= px + 1; cx++)
                for (int cz = pz - 1; cz <= pz + 1; cz++)
                {
                    if (!Filling.TryGetValue(Key(cx, cz), out var there)) continue;
                    for (int i = 0; i < there.Count; i++)
                        if (SiteRules.TooNear(there[i].x, there[i].y, there[i].z, p.x, p.y, p.z)) return;
                }
            if (!Filling.TryGetValue(Key(px, pz), out var into)) Filling[Key(px, pz)] = into = new List<Vector3>();
            into.Add(p);
            _points++;
        }

        /// <summary>The road points within a rectangle, added to the list; how many it has then.</summary>
        internal static int In(double x0, double z0, double x1, double z1, List<Vector3> into)
        {
            for (int cx = Of(x0); cx <= Of(x1); cx++)
                for (int cz = Of(z0); cz <= Of(z1); cz++)
                {
                    if (!Chunks.TryGetValue(Key(cx, cz), out var points)) continue;
                    for (int i = 0; i < points.Length; i++)
                        if (points[i].x >= x0 && points[i].x < x1 && points[i].z >= z0 && points[i].z < z1) into.Add(points[i]);
                }
            return into.Count;
        }

        /// <summary>How many points lie in the square so far round a place.</summary>
        internal static int Near(Vector3 at, float within)
        {
            Counted.Clear();
            return In(at.x - within, at.z - within, at.x + within, at.z + within, Counted);
        }

        /// <summary>The road point nearest a place, flat, within so far.</summary>
        internal static bool Nearest(Vector3 at, float within, out Vector3 road)
        {
            road = default;
            bool any = false;
            float least = within * within;
            for (int cx = Of(at.x - within); cx <= Of(at.x + within); cx++)
                for (int cz = Of(at.z - within); cz <= Of(at.z + within); cz++)
                {
                    if (!Chunks.TryGetValue(Key(cx, cz), out var points)) continue;
                    for (int i = 0; i < points.Length; i++)
                    {
                        float dx = points[i].x - at.x, dz = points[i].z - at.z, away = dx * dx + dz * dz;
                        if (away > least) continue;
                        least = away;
                        road = points[i];
                        any = true;
                    }
                }
            return any;
        }

        /// <summary>On a street or just beside it: coarse, the points lie up to 10 m apart along a lane.</summary>
        internal static bool On(Vector3 at, float half = 4.5f) =>
            Nearest(at, half + 5f, out var p) && (p.x - at.x) * (p.x - at.x) + (p.z - at.z) * (p.z - at.z) <= half * half && Mathf.Abs(p.y - at.y) <= 3f;

        /// <summary>The world is going.</summary>
        internal static void Clear()
        {
            Chunks.Clear();
            Filling.Clear();
            _built = false;
        }
    }
}
