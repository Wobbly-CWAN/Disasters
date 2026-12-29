using System;
using System.Collections.Generic;
using UnityEngine;

namespace Disasters
{
    /// <summary>The ground under a tornado: the terrain only, so it goes over hills, under bridges, through buildings and
    /// across the sea at its level.</summary>
    internal static class Ground
    {
        private const float From = 600f, Depth = 900f, HeadRadius = 0.7f, RoofReach = 60f;

        /// <summary>What something falling comes to rest on.</summary>
        internal static int Solid => _solidMask != 0 ? _solidMask : _solidMask = LayerMask.GetMask("Building", "World", "WorldLarge", "Road", "Terrain");

        // Kept: looking a mask up by names makes garbage.
        private static int _solidMask, _terrainMask;

        internal static bool Terrain(double x, double z, out double height)
        {
            var hit = Physics.Raycast(new Vector3((float)x, From, (float)z), Vector3.down, out var info, Depth,
                                      _terrainMask != 0 ? _terrainMask : _terrainMask = LayerMask.GetMask("Terrain"), QueryTriggerInteraction.Ignore);
            height = hit ? info.point.y : double.NaN;
            return hit;
        }

        private static int _water;

        /// <summary>The surface of the lake, river or pool there, over what lies on its bed; NaN for none. The game gives each a
        /// flat trigger box with its top at the surface.</summary>
        private static double Water(double x, double z)
        {
            if (_water == 0) _water = LayerMask.GetMask("Water");
            return Physics.Raycast(new Vector3((float)x, From, (float)z), Vector3.down, out var hit, From - (float)PathBuilder.SeaLevel, _water,
                                   QueryTriggerInteraction.Collide) && hit.collider.GetComponentInParent<global::Water>() ? hit.point.y : double.NaN;
        }

        /// <summary>The ground there, or the surface of the water over it. Where no terrain is loaded the coarse map says how
        /// high.</summary>
        internal static double Level(double x, double z) =>
            Footing.On(Terrain(x, z, out var h) ? h : Island.Height(x, z), Water(x, z));

        /// <summary>Inland water is what something there stands on. On land this is one look for its box and no more.</summary>
        internal static bool Lake(double x, double z)
        {
            double water = Water(x, z);
            return !double.IsNaN(water) && Level(x, z) == water;
        }

        private const float NewTileEvery = 1f;
        private static readonly HashSet<int> Tiles = new HashSet<int>();
        private static float _nextTile;

        /// <summary>What lies under a point, looked for from a height down, and what dust it gives. The sea counts, at its level.</summary>
        internal static bool Surface(double x, double z, double from, out double height, out DustGround ground)
        {
            height = PathBuilder.SeaLevel;
            ground = DustGround.Water;
            if (!Physics.Raycast(new Vector3((float)x, (float)from, (float)z), Vector3.down, out var hit, 90f, Solid, QueryTriggerInteraction.Ignore)) return false;
            // The sea, also a raised one and over the streets: its waves' height there.
            if (Weather.ModSea.Depth(x, z) > 0.1 && Weather.ModSea.LevelAt(x, z) > hit.point.y)
            {
                height = Weather.ModSea.Surface(x, z);
                return true;
            }
            double level = Footing.On(hit.point.y, Water(x, z));
            if (level > hit.point.y) { height = level; return true; }
            height = hit.point.y;
            ground = hit.collider.gameObject.layer == LayerMask.NameToLayer("Road") ? DustGround.Road : Painted(hit);
            return true;
        }

        // The terrain's paint, as the game's own footsteps read it.
        private static DustGround Painted(RaycastHit hit)
        {
            var terrain = hit.collider.GetComponent<Terrain>();
            if (!terrain) return DustGround.Plain;
            // The game reads a tile's whole paint the first time it is asked: one tile at a time.
            int tile = terrain.GetInstanceID();
            if (!Tiles.Contains(tile))
            {
                if (Time.unscaledTime < _nextTile) return DustGround.Plain;
                _nextTile = Time.unscaledTime + NewTileEvery;
                Tiles.Add(tile);
            }
            var layer = WobblyTerrainSurfaceMaterial.GetTerrainLayer(terrain, hit.point);
            if (!layer) return DustGround.Plain;
            switch (UnitySingleton<TerrainLayerSurfaceManager>.Instance.GetWobblySurface(layer))
            {
                case WobblySurface.Grass:
                case WobblySurface.JungleGrass: return DustGround.Grass;
                case WobblySurface.Sand: return DustGround.Sand;
                case WobblySurface.Dirt: return DustGround.Dirt;
                case WobblySurface.Snow:
                case WobblySurface.Ice: return DustGround.Snow;
                default: return DustGround.Plain;
            }
        }

        /// <summary>The height the funnel stands at, eased toward the ground or the water; snapped with
        /// <paramref name="snap"/>.</summary>
        internal static float Base(Point2 at, float last, bool snap, float seconds)
        {
            double want = Level(at.X, at.Z);
            return (float)(snap ? want : Footing.Step(last, want, seconds));
        }

        /// <summary>A roof over at least 3 of 5 points, and not only its edge. Trees (terrain colliders) and loose things
        /// don't count.</summary>
        internal static bool UnderRoof(Vector3 head, Transform self) => PlayerRules.Roof(RoofRays(head, self), () => OpenSides(head, self));

        /// <summary>How many of the 5 points around the head have a roof over them.</summary>
        internal static int RoofRays(Vector3 head, Transform self)
        {
            int mask = LayerMask.GetMask("Building", "World", "WorldLarge", "Road", "Terrain");
            var offsets = new[] { Vector3.zero, Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            int covered = 0;
            foreach (var offset in offsets)
                if (Hits(head + offset * HeadRadius, Vector3.up, RoofReach, mask, self)) covered++;
            return covered;
        }

        /// <summary>The island's ground is over that point: a cave, a sewer, a mine, or a room the game keeps far below. Trees
        /// belong to the terrain and don't count.</summary>
        internal static bool Underground(V3 at)
        {
            var from = new Vector3((float)at.X, From, (float)at.Z);
            if (at.Y + 1 >= From || !Physics.Raycast(from, Vector3.down, out var hit, From - (float)at.Y - 1f, LayerMask.GetMask("Terrain"),
                                                    QueryTriggerInteraction.Ignore)) return false;
            var terrain = hit.collider.GetComponent<Terrain>();
            return !terrain || terrain.SampleHeight(hit.point) + terrain.transform.position.y > at.Y + 1;
        }

        /// <summary>What kind of place someone's head is in.</summary>
        internal static Place PlaceOf(Vector3 head, Transform self) =>
            Enclosure.Of(new V3(head.x, head.y, head.z), InTunnel(head), Underground,
                         p => !Hits(new Vector3((float)p.X, (float)p.Y, (float)p.Z), Vector3.up, RoofReach, Solid, self),
                         (from, way, reach) => WayOut(from, way, reach, self));

        // As wide as an arm, so that no crack in a wall leads out. Doors hang on a hinge and count; what else is loose doesn't.
        private const float Gap = 0.2f;

        private static double WayOut(V3 from, V3 way, double reach, Transform self)
        {
            var at = new Vector3((float)from.X, (float)from.Y, (float)from.Z);
            var to = new Vector3((float)way.X, 0f, (float)way.Z);
            double nearest = reach;
            foreach (var hit in Physics.SphereCastAll(at, Gap, to, (float)reach, Solid | LayerMask.GetMask("Default", "DynamicObject"), QueryTriggerInteraction.Ignore))
            {
                var c = hit.collider;
                if (!c || (self && c.transform.IsChildOf(self))) continue;
                double distance = hit.distance;
                // It touches this one from the start, which says nothing about this way: a thin ray does.
                if (distance <= 0) distance = c.Raycast(new Ray(at, to), out var thin, (float)reach) ? thin.distance : reach;
                if (distance >= nearest) continue;
                var body = c.attachedRigidbody;
                if (body && !body.isKinematic && !body.GetComponent<HingeJoint>()) continue;
                // Seated: not the vehicle round them either.
                if (body && body.GetComponentInParent<PlayerVehicle>()) continue;
                nearest = distance;
            }
            return nearest;
        }

        private static int _solid;

        /// <summary>For <see cref="Climb"/>: the nearest solid thing that way. Trees count, loose things and doors don't.</summary>
        internal static bool Feel(V3 from, V3 way, double reach, out double distance, out V3 normal)
        {
            if (_solid == 0) _solid = Solid;
            var at = new Vector3((float)from.X, (float)from.Y, (float)from.Z);
            var to = new Vector3((float)way.X, (float)way.Y, (float)way.Z);
            distance = 0;
            normal = default;
            // Past what is loose, a few times at most.
            for (int i = 0; i < 3 && distance < reach; i++)
            {
                if (!Physics.Raycast(at + to * (float)distance, to, out var hit, (float)(reach - distance), _solid, QueryTriggerInteraction.Ignore)) return false;
                distance += hit.distance;
                normal = new V3(hit.normal.x, hit.normal.y, hit.normal.z);
                var body = hit.collider.attachedRigidbody;
                if (!body || body.isKinematic) return true;
                distance += 0.05;
            }
            return false;
        }

        private const float EdgeReach = 2f;

        /// <summary>In how many of 8 directions the open sky is within two metres, with no wall between: 3 and more along a
        /// ledge or a roof's edge, none inside a building.</summary>
        internal static int OpenSides(Vector3 head, Transform self)
        {
            int mask = Solid, open = 0;
            for (int i = 0; i < 8; i++)
            {
                var way = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                if (!Hits(head, way, EdgeReach, mask, self) && !Hits(head + way * EdgeReach, Vector3.up, RoofReach, mask, self)) open++;
            }
            return open;
        }

        private static bool Hits(Vector3 from, Vector3 way, float reach, int mask, Transform self)
        {
            foreach (var hit in Physics.RaycastAll(from, way, reach, mask, QueryTriggerInteraction.Ignore))
            {
                var c = hit.collider;
                if (c && !c.attachedRigidbody && !c.GetComponent<TerrainCollider>() && !(self && c.transform.IsChildOf(self))) return true;
            }
            return false;
        }

        private const int TunnelLayer = 22;

        /// <summary>In a tunnel or a cave. A vehicle carries a box on the same layer, to notice tunnels with: not one itself.</summary>
        internal static bool InTunnel(Vector3 head)
        {
            foreach (var c in Physics.OverlapSphere(head, 0.5f, 1 << TunnelLayer, QueryTriggerInteraction.Collide))
                if (c && c.GetComponentInParent<TunnelTrigger>()) return true;
            return false;
        }

        internal static bool InAmbient(Vector3 head)
        {
            foreach (var c in Physics.OverlapSphere(head, 0.2f, ~0, QueryTriggerInteraction.Collide))
                if (c && c.GetComponent<AmbientTrigger>()) return true;
            return false;
        }
    }
}
