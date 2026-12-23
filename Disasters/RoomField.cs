using System;
using System.Collections.Generic;

namespace Disasters
{
    internal struct RoomSpan { internal float Floor, Ceiling; }

    /// <summary>A camera. <see cref="Near"/>: a tornado is near enough for it to matter, so it reads its full reach.</summary>
    internal struct RoomEye { internal double X, Y, Z; internal bool Inside, Near; }

    /// <summary>One cell's room: the cell's middle, and the floor and ceiling in it.</summary>
    internal struct RoomCell { internal double X, Z, Floor, Ceiling; }

    /// <summary>The rooms round the cameras, found by short rays: a floor with a ceiling over it. Tiles of 8 x 8 cells of a
    /// metre, one tile read a step, kept while a camera reaches them. No Unity here: the rays come from outside.</summary>
    internal sealed class RoomField
    {
        internal const int Side = 8;                    // cells of 1 m in a tile
        internal const double Up = 40, Down = 12;       // how far over and under the eye a column is read
        internal const double LeastGap = 1.8, MostGap = 25, OverEye = 8, UnderEye = 1;
        internal const double ReachInside = 40, ReachOutside = 24, ReachIdle = 8, LayerStep = 4, MaxAge = 15;
        internal const int MostSpans = 3, MostHits = 10, MostTiles = 500;
        // How far from a camera a room lifts the funnel.
        internal const double LiftInside = 30, LiftOutside = 15;

        /// <summary>The next surface facing up, going down from y, no lower than least. roof: it may be a roof (not Road, not
        /// Terrain, no rigidbody).</summary>
        internal delegate bool DownProbe(double x, double y, double z, double least, out double height, out bool roof);
        /// <summary>The first surface going up from y, no higher than most; most when there is none.</summary>
        internal delegate double UpProbe(double x, double y, double z, double most);

        private sealed class Tile
        {
            internal int X, Z, Layer;
            internal readonly RoomSpan[] Spans = new RoomSpan[Side * Side * MostSpans];
            internal readonly byte[] Count = new byte[Side * Side];
            // The box round its spans; empty when it has none.
            internal double MinX, MaxX, MinZ, MaxZ, Bottom, Top;
            internal bool Any;
            internal double Read;
        }

        private readonly DownProbe _down;
        private readonly UpProbe _up;
        private readonly Dictionary<(int, int, int), Tile> _tiles = new Dictionary<(int, int, int), Tile>();
        // The same tiles by where they are, whatever their layer.
        private readonly Dictionary<(int, int), List<Tile>> _columns = new Dictionary<(int, int), List<Tile>>();
        private readonly List<Tile> _gone = new List<Tile>();
        private double _bottom = double.MaxValue, _top = double.MinValue;

        internal RoomField(DownProbe down, UpProbe up)
        {
            _down = down;
            _up = up;
        }

        internal int Held => _tiles.Count;
        /// <summary>Tiles read and rays cast since it was made.</summary>
        internal int TilesRead { get; private set; }
        internal long Rays { get; private set; }

        private static int Floor(double x) => (int)Math.Floor(x);
        private static int LayerOf(double y) => Floor(y / LayerStep);
        private static double Reach(in RoomEye eye) => !eye.Near ? ReachIdle : eye.Inside ? ReachInside : ReachOutside;

        // From a point to a span of a line: 0 inside it.
        private static double Off(double x, double from, double to) => x < from ? from - x : x > to ? x - to : 0;

        private static double Across(in RoomEye eye, int tx, int tz)
        {
            double dx = Off(eye.X, tx * Side, (tx + 1) * Side), dz = Off(eye.Z, tz * Side, (tz + 1) * Side);
            return Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>Drops what no camera reaches, then reads one tile: the nearest one missing, else the oldest past its age.
        /// Says whether it read one.</summary>
        internal bool Read(IList<RoomEye> eyes, double now)
        {
            bool changed = Prune(eyes);
            bool missing = false;
            (int X, int Z, int Layer) want = default;
            double nearest = double.MaxValue;
            for (int i = 0; i < eyes.Count; i++)
            {
                var eye = eyes[i];
                double reach = Reach(eye);
                int layer = LayerOf(eye.Y);
                for (int tx = Floor((eye.X - reach) / Side); tx <= Floor((eye.X + reach) / Side); tx++)
                    for (int tz = Floor((eye.Z - reach) / Side); tz <= Floor((eye.Z + reach) / Side); tz++)
                    {
                        double d = Across(eye, tx, tz);
                        if (d > reach || d >= nearest || _tiles.ContainsKey((tx, tz, layer))) continue;
                        nearest = d;
                        want = (tx, tz, layer);
                        missing = true;
                    }
            }
            Tile tile = null;
            if (missing)
            {
                if (_tiles.Count < MostTiles || MakeRoom(eyes)) tile = Add(want.X, want.Z, want.Layer);
            }
            else
            {
                double oldest = now - MaxAge;
                foreach (var held in _tiles.Values)
                    if (held.Read < oldest && Wanted(held, eyes, 0))
                    {
                        oldest = held.Read;
                        tile = held;
                    }
            }
            if (tile != null)
            {
                Fill(tile, now);
                changed = true;
            }
            if (changed) Bounds();
            return tile != null;
        }

        // Within a camera's reach, on its layer or so many layers off.
        private static bool Wanted(Tile tile, IList<RoomEye> eyes, int off)
        {
            for (int i = 0; i < eyes.Count; i++)
                if (Math.Abs(tile.Layer - LayerOf(eyes[i].Y)) <= off && Across(eyes[i], tile.X, tile.Z) <= Reach(eyes[i])) return true;
            return false;
        }

        // A tile of the next layer up or down stays, or a camera bobbing at a layer's edge would have them all read again.
        private bool Prune(IList<RoomEye> eyes)
        {
            _gone.Clear();
            foreach (var tile in _tiles.Values)
                if (!Wanted(tile, eyes, 1)) _gone.Add(tile);
            foreach (var tile in _gone) Remove(tile);
            return _gone.Count > 0;
        }

        private bool MakeRoom(IList<RoomEye> eyes)
        {
            foreach (var tile in _tiles.Values)
                if (!Wanted(tile, eyes, 0))
                {
                    Remove(tile);
                    return true;
                }
            return false;
        }

        private Tile Add(int x, int z, int layer)
        {
            var tile = new Tile { X = x, Z = z, Layer = layer };
            _tiles[(x, z, layer)] = tile;
            if (!_columns.TryGetValue((x, z), out var column)) _columns[(x, z)] = column = new List<Tile>(1);
            column.Add(tile);
            return tile;
        }

        private void Remove(Tile tile)
        {
            _tiles.Remove((tile.X, tile.Z, tile.Layer));
            var column = _columns[(tile.X, tile.Z)];
            column.Remove(tile);
            if (column.Count == 0) _columns.Remove((tile.X, tile.Z));
        }

        private void Bounds()
        {
            _bottom = double.MaxValue;
            _top = double.MinValue;
            foreach (var tile in _tiles.Values)
            {
                if (!tile.Any) continue;
                _bottom = Math.Min(_bottom, tile.Bottom);
                _top = Math.Max(_top, tile.Top);
            }
        }

        private void Fill(Tile tile, double now)
        {
            tile.Read = now;
            tile.Any = false;
            tile.MinX = tile.MinZ = tile.Bottom = double.MaxValue;
            tile.MaxX = tile.MaxZ = tile.Top = double.MinValue;
            double reference = tile.Layer * LayerStep + LayerStep / 2;
            for (int i = 0; i < Side; i++)
                for (int k = 0; k < Side; k++)
                    Column(tile, i * Side + k, tile.X * Side + i + 0.5, tile.Z * Side + k + 0.5, reference);
            TilesRead++;
        }

        private void Column(Tile tile, int cell, double x, double z, double reference)
        {
            tile.Count[cell] = 0;
            double from = reference + Up, least = reference - Down, upper = 0;
            bool roof = false, any = false;
            for (int hit = 0; hit < MostHits && from > least && tile.Count[cell] < MostSpans; hit++)
            {
                Rays++;
                if (!_down(x, from, z, least, out var lower, out var above)) break;
                if (any && roof && upper - lower >= LeastGap)
                {
                    Rays++;
                    double ceiling = _up(x, lower + 1.5, z, upper), gap = ceiling - lower;
                    if (gap >= LeastGap && gap <= MostGap && ceiling >= reference - UnderEye - 2 && lower <= reference + OverEye + 2)
                        Keep(tile, cell, x, z, lower, ceiling);
                }
                upper = lower;
                roof = above;
                any = true;
                from = lower - 0.05;
            }
        }

        private static void Keep(Tile tile, int cell, double x, double z, double floor, double ceiling)
        {
            tile.Spans[cell * MostSpans + tile.Count[cell]++] = new RoomSpan { Floor = (float)floor, Ceiling = (float)ceiling };
            tile.Any = true;
            tile.MinX = Math.Min(tile.MinX, x - 0.5);
            tile.MaxX = Math.Max(tile.MaxX, x + 0.5);
            tile.MinZ = Math.Min(tile.MinZ, z - 0.5);
            tile.MaxZ = Math.Max(tile.MaxZ, z + 0.5);
            tile.Bottom = Math.Min(tile.Bottom, floor);
            tile.Top = Math.Max(tile.Top, ceiling);
        }

        /// <summary>The distance to the nearest room within <paramref name="most"/>: 0 in a room, <paramref name="most"/> when
        /// none is nearer.</summary>
        internal double Distance(double x, double y, double z, double most)
        {
            if (most <= 0 || y - most > _top || y + most < _bottom) return Math.Max(0, most);
            double best = most;
            int x0 = Floor((x - most) / Side), x1 = Floor((x + most) / Side), z0 = Floor((z - most) / Side), z1 = Floor((z + most) / Side);
            if ((double)(x1 - x0 + 1) * (z1 - z0 + 1) > _columns.Count)
            {
                foreach (var column in _columns.Values)
                {
                    foreach (var tile in column) Near(tile, x, y, z, ref best);
                    if (best <= 0) break;
                }
                return best;
            }
            for (int tx = x0; tx <= x1 && best > 0; tx++)
                for (int tz = z0; tz <= z1 && best > 0; tz++)
                    if (_columns.TryGetValue((tx, tz), out var column))
                        foreach (var tile in column) Near(tile, x, y, z, ref best);
            return best;
        }

        private static void Near(Tile tile, double x, double y, double z, ref double best)
        {
            if (!tile.Any || best <= 0) return;
            double bx = Off(x, tile.MinX, tile.MaxX), by = Off(y, tile.Bottom, tile.Top), bz = Off(z, tile.MinZ, tile.MaxZ);
            double square = best * best;
            if (bx * bx + by * by + bz * bz >= square) return;
            int left = tile.X * Side, back = tile.Z * Side;
            int i0 = Math.Max(0, Floor(x - best) - left), i1 = Math.Min(Side - 1, Floor(x + best) - left);
            int k0 = Math.Max(0, Floor(z - best) - back), k1 = Math.Min(Side - 1, Floor(z + best) - back);
            for (int i = i0; i <= i1; i++)
            {
                double dx = Off(x, left + i, left + i + 1);
                for (int k = k0; k <= k1; k++)
                {
                    int cell = i * Side + k, count = tile.Count[cell];
                    if (count == 0) continue;
                    double dz = Off(z, back + k, back + k + 1), flat = dx * dx + dz * dz;
                    for (int s = 0; s < count; s++)
                    {
                        var span = tile.Spans[cell * MostSpans + s];
                        double dy = Off(y, span.Floor, span.Ceiling), d = flat + dy * dy;
                        if (d < square) square = d;
                    }
                }
            }
            best = Math.Min(best, Math.Sqrt(square));
        }

        /// <summary>Is the point in a room: in one of its own cell's spans.</summary>
        internal bool Within(double x, double y, double z)
        {
            int i = Floor(x), k = Floor(z), tx = Floor((double)i / Side), tz = Floor((double)k / Side);
            if (!_columns.TryGetValue((tx, tz), out var column)) return false;
            int cell = (i - tx * Side) * Side + (k - tz * Side);
            foreach (var tile in column)
                for (int s = 0; s < tile.Count[cell]; s++)
                {
                    var span = tile.Spans[cell * MostSpans + s];
                    if (y >= span.Floor && y <= span.Ceiling) return true;
                }
            return false;
        }

        /// <summary>Of 9 points (the camera, and 2 m off in 8 directions), the share that are in a room at its height.</summary>
        internal double Share(double x, double y, double z)
        {
            int covered = Within(x, y, z) ? 1 : 0;
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                if (Within(x + 2 * Math.Sin(a), y, z + 2 * Math.Cos(a))) covered++;
            }
            return covered / 9.0;
        }

        /// <summary>The cells of rooms near enough to a camera to lift the funnel.</summary>
        internal void Cells(IList<RoomEye> eyes, List<RoomCell> into)
        {
            into.Clear();
            foreach (var tile in _tiles.Values)
            {
                if (!tile.Any) continue;
                for (int cell = 0; cell < Side * Side; cell++)
                {
                    int count = tile.Count[cell];
                    if (count == 0) continue;
                    double x = tile.X * Side + cell / Side + 0.5, z = tile.Z * Side + cell % Side + 0.5;
                    if (!Lifts(eyes, x, z)) continue;
                    for (int s = 0; s < count; s++)
                    {
                        var span = tile.Spans[cell * MostSpans + s];
                        into.Add(new RoomCell { X = x, Z = z, Floor = span.Floor, Ceiling = span.Ceiling });
                    }
                }
            }
        }

        private static bool Lifts(IList<RoomEye> eyes, double x, double z)
        {
            for (int i = 0; i < eyes.Count; i++)
            {
                double dx = x - eyes[i].X, dz = z - eyes[i].Z, most = eyes[i].Inside ? LiftInside : LiftOutside;
                if (dx * dx + dz * dz <= most * most) return true;
            }
            return false;
        }

        /// <summary>What is left of a puff's size at this distance from a room: 0 in it, and 0 rather than a speck.</summary>
        internal static double Fit(double distance, double radius, double slack)
        {
            if (distance <= 0) return 0;
            double fit = Math.Min(1, (distance + slack * Math.Min(1, distance)) / radius);
            return fit < 0.12 ? 0 : fit;
        }
    }
}
