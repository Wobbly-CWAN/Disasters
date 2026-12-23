using System;
using UnityEngine;

namespace Disasters
{
    /// <summary>The ground under a tornado: the terrain only, so it goes over hills, under bridges, through buildings and
    /// across the sea at its level.</summary>
    internal static class Ground
    {
        private const float From = 600f, Depth = 900f, EaseSpeed = 14f, HeadRadius = 0.7f, RoofReach = 60f;

        /// <summary>What something falling comes to rest on.</summary>
        internal static int Solid => LayerMask.GetMask("Building", "World", "WorldLarge", "Road", "Terrain");

        internal static bool Terrain(double x, double z, out double height)
        {
            var hit = Physics.Raycast(new Vector3((float)x, From, (float)z), Vector3.down, out var info, Depth,
                                      LayerMask.GetMask("Terrain"), QueryTriggerInteraction.Ignore);
            height = hit ? info.point.y : double.NaN;
            return hit;
        }

        /// <summary>The height the funnel stands at, moving toward the ground at up to 14 m/s; snapped with
        /// <paramref name="snap"/>. Where no terrain is loaded it keeps the last height.</summary>
        internal static float Base(Point2 at, float last, bool snap, float seconds)
        {
            if (!Terrain(at.X, at.Z, out var h)) return last;
            float want = (float)Math.Max(h, PathBuilder.SeaLevel);
            return snap ? want : Mathf.MoveTowards(last, want, EaseSpeed * seconds);
        }

        /// <summary>A roof over at least 3 of 5 points. Trees (terrain colliders) and loose things don't count.</summary>
        internal static bool UnderRoof(Vector3 head, Transform self) => RoofRays(head, self) >= 3;

        /// <summary>How many of the 5 points around the head have a roof over them.</summary>
        internal static int RoofRays(Vector3 head, Transform self)
        {
            int mask = LayerMask.GetMask("Building", "World", "WorldLarge", "Road", "Terrain");
            var offsets = new[] { Vector3.zero, Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            int covered = 0;
            foreach (var offset in offsets)
            {
                var hits = Physics.RaycastAll(head + offset * HeadRadius, Vector3.up, RoofReach, mask, QueryTriggerInteraction.Ignore);
                foreach (var hit in hits)
                {
                    var c = hit.collider;
                    if (!c || c.attachedRigidbody || c.GetComponent<TerrainCollider>() || (self && c.transform.IsChildOf(self))) continue;
                    covered++;
                    break;
                }
            }
            return covered;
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
