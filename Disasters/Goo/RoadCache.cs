using System;
using System.Collections.Generic;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>Where the roads are (fix-5 B3): each 100 m chunk's road points on a 12.5 m lattice, looked for once a world
    /// and only while the chunk is loaded, a few rays a tick. The host's.</summary>
    internal static class RoadCache
    {
        private const float Chunk = 100f, Apart = 12.5f, Reach = 190f;
        private const int Side = 8, RaysATick = 8;
        private static readonly Dictionary<long, Vector3[]> Chunks = new Dictionary<long, Vector3[]>();
        private static readonly List<Vector3> Found = new List<Vector3>(Side * Side);
        // The chunk being looked at, and its next ray; negative: none.
        private static int _cx, _cz, _next = -1;
        private static int _road = -1;

        private static long Key(int cx, int cz) => (long)cx << 32 | (uint)cz;

        private static int Of(double x) => (int)Math.Floor(x / Chunk);

        private static Vector3 Point(int cx, int cz, int i) =>
            new Vector3(cx * Chunk + Apart * (i % Side + 0.5f), 600f, cz * Chunk + Apart * (i / Side + 0.5f));

        /// <summary>Every chunk so far from the place has been looked at.</summary>
        internal static bool Scanned(double x, double z, double within = 0)
        {
            for (int cx = Of(x - within); cx <= Of(x + within); cx++)
                for (int cz = Of(z - within); cz <= Of(z + within); cz++)
                    if (!Chunks.ContainsKey(Key(cx, cz))) return false;
            return true;
        }

        /// <summary>A few more rays, of the nearest chunk within reach of a camera that hasn't been looked at.</summary>
        internal static void Step(List<Vector3> eyes)
        {
            if (_next < 0 && !Choose(eyes)) return;
            if (_road < 0) _road = LayerMask.NameToLayer("Road");
            for (int n = 0; n < RaysATick && _next < Side * Side; n++, _next++)
                if (Physics.Raycast(Point(_cx, _cz, _next), Vector3.down, out var hit, 700f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                    && hit.collider.gameObject.layer == _road && hit.normal.y >= 0.9f) Found.Add(hit.point);
            if (_next < Side * Side) return;
            Chunks[Key(_cx, _cz)] = Found.ToArray();
            _next = -1;
        }

        private static bool Choose(List<Vector3> eyes)
        {
            float least = Reach * Reach;
            bool any = false;
            for (int e = 0; e < eyes.Count; e++)
            {
                var eye = eyes[e];
                for (int cx = Of(eye.x - Reach); cx <= Of(eye.x + Reach); cx++)
                    for (int cz = Of(eye.z - Reach); cz <= Of(eye.z + Reach); cz++)
                    {
                        float dx = Math.Max(0f, Math.Max(cx * Chunk - eye.x, eye.x - (cx + 1) * Chunk)),
                              dz = Math.Max(0f, Math.Max(cz * Chunk - eye.z, eye.z - (cz + 1) * Chunk)), away = dx * dx + dz * dz;
                        if (away >= least || Chunks.ContainsKey(Key(cx, cz))) continue;
                        // All of it is loaded.
                        if (!Puddles.Ground(Point(cx, cz, 0)) || !Puddles.Ground(Point(cx, cz, Side - 1))
                            || !Puddles.Ground(Point(cx, cz, Side * (Side - 1))) || !Puddles.Ground(Point(cx, cz, Side * Side - 1))) continue;
                        least = away;
                        any = true;
                        _cx = cx;
                        _cz = cz;
                    }
            }
            if (!any) return false;
            Found.Clear();
            _next = 0;
            return true;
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

        /// <summary>The world is going.</summary>
        internal static void Clear()
        {
            Chunks.Clear();
            Found.Clear();
            _next = -1;
        }
    }
}
