using System.Collections.Generic;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>A mop or a hose's water on the cover, on the ground, the roofs and the walls: the pieces it touches lose part
    /// of their byte (<see cref="BlobRules.Take"/>) and their sheets are drawn again. No weight in the bar.</summary>
    internal static partial class GooPool
    {
        /// <summary>The shown, nearly level pieces of the cover within a flat radius of a place, the nearest first. For the
        /// self-test.</summary>
        internal static List<Vector3> CoverSpots(Vector3 middle, float radius)
        {
            var found = new List<Vector3>();
            var rules = GooCover.Rules;
            if (rules == null) return found;
            foreach (var t in Slots)
            {
                if (t == null || !t.Used || !t.Cover || !t.Surveyed) continue;
                for (int i = 0; i < t.PieceCount; i++)
                {
                    ref readonly var p = ref t.Pieces[i];
                    float dx = p.X - middle.x, dz = p.Z - middle.z;
                    if (p.Ny > 0.97f && BlobRules.Shown(p, rules, Level(t)) && dx * dx + dz * dz <= radius * radius)
                        found.Add(new Vector3(p.X, p.Y, p.Z));
                }
            }
            found.Sort((a, b) => (a - middle).sqrMagnitude.CompareTo((b - middle).sqrMagnitude));
            return found;
        }

        internal static bool CoverWipe(Vector3 at, float radius, int amount)
        {
            bool took = false;
            float reach = radius + Reaches + 2f;
            int x1 = Mathf.FloorToInt((at.x + reach) / 16f), z1 = Mathf.FloorToInt((at.z + reach) / 16f);
            for (int tx = Mathf.FloorToInt((at.x - reach) / 16f); tx <= x1; tx++)
                for (int tz = Mathf.FloorToInt((at.z - reach) / 16f); tz <= z1; tz++)
                {
                    var t = Find(tx, tz);
                    if (t == null || !t.Cover || !t.Surveyed) continue;
                    took |= BlobRules.Take(t.Pieces, t.PieceCount, t.Left, at.x, at.y, at.z, radius, amount, out bool redraw);
                    if (!redraw) continue;
                    // The sheets round it have its pieces in them too.
                    Redraw(t);
                    t.CoverDirty = true;
                }
            // A panel's pieces reach at most so far from its middle: its half diagonal and a little depth.
            float near = 14f + reach;
            for (int i = 0; i < MostPanels; i++)
            {
                var p = Walls[i];
                if (p == null || !p.Used || p.Count == 0 || (p.Middle - at).sqrMagnitude > near * near) continue;
                var local = ToLocal(WallN(p.Bin), at);
                took |= BlobRules.Take(p.Pieces, p.Count, p.Left, local.x, local.y, local.z, radius, amount, out bool redraw);
                if (!redraw) continue;
                RedrawWall(p);
                p.Dirty = true;
            }
            return took;
        }
    }
}
