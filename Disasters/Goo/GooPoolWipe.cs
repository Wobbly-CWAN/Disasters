using System.Collections.Generic;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>A mop or a hose's water on the cover, on the ground, the roofs and the walls: the pieces it touches lose part
    /// of their byte (<see cref="BlobRules.Take"/>) and their sheets are drawn again. The callers count it in the
    /// bar.</summary>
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

        private static readonly List<(Vector3 At, float R)> Spot = new List<(Vector3, float)>(8);

        /// <summary>Goo of either kind near a place: the nearest loaded puddle within reach, else cover within 40 m of it at
        /// most.</summary>
        internal static bool GooNear(Vector3 at, float within, out Vector3 spot)
        {
            var p = Puddles.Nearest(at, within);
            if (p != null)
            {
                spot = p.Place.Point;
                return true;
            }
            bool found = CoverPatches(at, Mathf.Min(within, 40f), Spot, 0.7f) > 0;
            spot = found ? Spot[0].At : default;
            return found;
        }

        /// <summary>Wiped pieces round a place are whole again: a green car drove over them. The units given back.</summary>
        internal static double CoverSoil(Vector3 at, float radius)
        {
            double back = 0;
            float reach = radius + Reaches;
            int x1 = Mathf.FloorToInt((at.x + reach) / 16f), z1 = Mathf.FloorToInt((at.z + reach) / 16f);
            for (int tx = Mathf.FloorToInt((at.x - reach) / 16f); tx <= x1; tx++)
                for (int tz = Mathf.FloorToInt((at.z - reach) / 16f); tz <= z1; tz++)
                {
                    var t = Find(tx, tz);
                    if (t == null || !t.Cover || !t.Surveyed) continue;
                    bool soiled = false;
                    for (int i = 0; i < t.PieceCount; i++)
                    {
                        ref readonly var p = ref t.Pieces[i];
                        float dx = p.X - at.x, dz = p.Z - at.z, near = p.R + radius;
                        if (t.Left[p.Slot] == 255 || dx * dx + dz * dz > near * near || Mathf.Abs(p.Y - at.y) > 1f) continue;
                        back += (255 - t.Left[p.Slot]) / 255.0;
                        t.Left[p.Slot] = 255;
                        soiled = true;
                    }
                    if (soiled) DrawWiped(t);
                }
            return back;
        }

        /// <summary>Tiles and panels a wipe has had drawn again, ever.</summary>
        internal static int CoverRedraws;

        private static readonly List<double> Keys = new List<double>();

        /// <summary>The shown, not yet wiped away pieces within a flat radius and 1 m up or down whose normal's height is at
        /// least <paramref name="leastUp"/>, the nearest five of them at most; with <paramref name="big"/> a bigger one before
        /// a nearer. <paramref name="dy"/> instead of 1 m and <paramref name="most"/> instead of five.
        /// -1: the tile under the middle is not looked at yet.</summary>
        internal static int CoverPatches(Vector3 middle, float radius, List<(Vector3 At, float R)> into, float leastUp = 0.7f,
                                         bool big = false, float dy = 1f, int most = 5)
        {
            into.Clear();
            Keys.Clear();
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
                        if (away > radius * radius || p.Ny < leastUp || Mathf.Abs(p.Y - middle.y) > dy || t.Left[p.Slot] == 0
                            || !LandRules.Has(t.Landed, LandRules.SiteOf(p)) || !BlobRules.Shown(p, rules, Level(t))) continue;
                        double key = big ? SiteRules.PatchKey(Mathf.Sqrt(away), p.R) : away;
                        int k = into.Count;
                        while (k > 0 && Keys[k - 1] > key) k--;
                        if (k >= most) continue;
                        into.Insert(k, (new Vector3(p.X, p.Y, p.Z), p.R));
                        Keys.Insert(k, key);
                        if (into.Count <= most) continue;
                        into.RemoveAt(most);
                        Keys.RemoveAt(most);
                    }
                }
            return into.Count;
        }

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

        /// <summary>With <paramref name="draw"/> false, what would be drawn again waits for <see cref="CoverDrawDue"/>.</summary>
        internal static bool CoverWipe(Vector3 at, float radius, int amount, bool draw = true)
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
                    if (draw) DrawWiped(t);
                    else t.WipeDue = true;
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
                if (draw) DrawWiped(p);
                else p.WipeDue = true;
            }
            return took;
        }

        private static void DrawWiped(Tile t)
        {
            CoverRedraws++;
            // The sheets round it have its pieces in them too.
            Redraw(t);
            t.CoverDirty = true;
        }

        private static void DrawWiped(Panel p)
        {
            CoverRedraws++;
            RedrawWall(p);
            p.Dirty = true;
        }

        /// <summary>Draws the one waiting tile or panel nearest a camera. 0: none waits.</summary>
        internal static int CoverDrawDue()
        {
            Tile tile = null;
            Panel panel = null;
            float least = float.MaxValue;
            foreach (var t in Slots)
            {
                if (t == null || !t.WipeDue || !t.Used || !t.Cover || !t.Surveyed) continue;
                float away = Away(t);
                if (away > least) continue;
                least = away;
                tile = t;
            }
            for (int i = 0; i < MostPanels; i++)
            {
                var p = Walls[i];
                if (p == null || !p.WipeDue || !p.Used || !p.Surveyed) continue;
                float away = PanelAway(p);
                if (away >= least) continue;
                least = away;
                panel = p;
                tile = null;
            }
            if (tile != null)
            {
                tile.WipeDue = false;
                DrawWiped(tile);
                return 1;
            }
            if (panel == null) return 0;
            panel.WipeDue = false;
            DrawWiped(panel);
            return 1;
        }
    }
}
