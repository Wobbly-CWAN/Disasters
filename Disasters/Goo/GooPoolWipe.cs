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
                    if (p.Ny > 0.97f && LandRules.Has(t.Landed, LandRules.SiteOf(p)) && BlobRules.Shown(p, rules, Level(t)) && dx * dx + dz * dz <= radius * radius)
                        found.Add(new Vector3(p.X, p.Y, p.Z));
                }
            }
            found.Sort((a, b) => (a - middle).sqrMagnitude.CompareTo((b - middle).sqrMagnitude));
            return found;
        }

        /// <summary>Tiles and panels a wipe has had drawn again, ever.</summary>
        internal static int CoverRedraws;

        /// <summary>The shown, not yet wiped away, nearly level pieces within a flat radius and 1 m up or down, the nearest
        /// five of them at most. -1: the tile under the middle is not looked at yet.</summary>
        internal static int CoverPatches(Vector3 middle, float radius, List<(Vector3 At, float R)> into)
        {
            into.Clear();
            var rules = GooCover.Rules;
            var under = Find(Mathf.FloorToInt(middle.x / 16f), Mathf.FloorToInt(middle.z / 16f));
            if (rules == null || under == null || !under.Cover || !under.Surveyed) return -1;
            int x1 = Mathf.FloorToInt((middle.x + radius) / 16f), z1 = Mathf.FloorToInt((middle.z + radius) / 16f);
            for (int tx = Mathf.FloorToInt((middle.x - radius) / 16f); tx <= x1; tx++)
                for (int tz = Mathf.FloorToInt((middle.z - radius) / 16f); tz <= z1; tz++)
                {
                    var t = Find(tx, tz);
                    if (t == null || !t.Cover || !t.Surveyed) continue;
                    for (int i = 0; i < t.PieceCount; i++)
                    {
                        ref readonly var p = ref t.Pieces[i];
                        float dx = p.X - middle.x, dz = p.Z - middle.z, away = dx * dx + dz * dz;
                        if (away > radius * radius || p.Ny < 0.7f || Mathf.Abs(p.Y - middle.y) > 1f || t.Left[p.Slot] == 0
                            || !LandRules.Has(t.Landed, LandRules.SiteOf(p)) || !BlobRules.Shown(p, rules, Level(t))) continue;
                        int k = into.Count;
                        while (k > 0 && Flat2(into[k - 1].At, middle) > away) k--;
                        if (k >= 5) continue;
                        into.Insert(k, (new Vector3(p.X, p.Y, p.Z), p.R));
                        if (into.Count > 5) into.RemoveAt(5);
                    }
                }
            return into.Count;
        }

        private static float Flat2(Vector3 a, Vector3 b) => (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z);

        /// <summary>What is left, 0 to 1, of the shown pieces whose middles lie within a flat radius and 1 m up or down; 0 when
        /// there are none.</summary>
        internal static float CoverLeft(Vector3 at, float radius)
        {
            var rules = GooCover.Rules;
            if (rules == null) return 0f;
            float sum = 0f;
            int n = 0;
            int x1 = Mathf.FloorToInt((at.x + radius) / 16f), z1 = Mathf.FloorToInt((at.z + radius) / 16f);
            for (int tx = Mathf.FloorToInt((at.x - radius) / 16f); tx <= x1; tx++)
                for (int tz = Mathf.FloorToInt((at.z - radius) / 16f); tz <= z1; tz++)
                {
                    var t = Find(tx, tz);
                    if (t == null || !t.Cover || !t.Surveyed) continue;
                    for (int i = 0; i < t.PieceCount; i++)
                    {
                        ref readonly var p = ref t.Pieces[i];
                        float dx = p.X - at.x, dz = p.Z - at.z;
                        if (dx * dx + dz * dz > radius * radius || Mathf.Abs(p.Y - at.y) > 1f || !LandRules.Has(t.Landed, LandRules.SiteOf(p))
                            || !BlobRules.Shown(p, rules, Level(t))) continue;
                        sum += t.Left[p.Slot] / 255f;
                        n++;
                    }
                }
            return n == 0 ? 0f : sum / n;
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
                    CoverRedraws++;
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
                CoverRedraws++;
                RedrawWall(p);
                p.Dirty = true;
            }
            return took;
        }
    }
}
