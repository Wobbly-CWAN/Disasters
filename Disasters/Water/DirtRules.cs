using System;
using System.Collections.Generic;

namespace Disasters.Water
{
    /// <summary>Where the brown stains lie and how they look, without the game. The ground is a grid of cells; a hash of the seed
    /// and the cell gives the stain, so every player sees the same ones.</summary>
    internal static class DirtRules
    {
        internal const double Cell = 7, Used = 0.3, Smallest = 1.5, Largest = 3, Again = 0.6;
        /// <summary>Full up to so far from the nearest player, none from there on.</summary>
        internal const double Full = 60, Gone = 80;
        /// <summary>No beaches, only what was well under, and nothing new so long after it is dry.</summary>
        internal const double Beach = 7.5, Under = 0.3, Clear = 0.02, DryUnder = 180, Covered = 0.3;
        internal const double In = 4;
        internal const int Points = 17;
        private const int Round = 8;
        private const double Inner = 0.55;
        private const double Red = 0.50, Green = 0.36, Blue = 0.22;

        internal struct Patch
        {
            internal double X, Z, R, Turn;
            internal uint Shape;
        }

        /// <summary>The cells within <see cref="Gone"/> of one, the nearest first.</summary>
        internal static readonly (int X, int Z)[] Offsets = Table();

        /// <summary>24 triangles of the 17 points: the middle, a ring of 8 and a rim of 8, all facing up.</summary>
        internal static readonly int[] Triangles = Faces();

        private static (int, int)[] Table()
        {
            var all = new List<(int X, int Z)>();
            int far = (int)(Gone / Cell);
            for (int x = -far; x <= far; x++)
                for (int z = -far; z <= far; z++)
                    if ((x * x + z * z) * Cell * Cell <= Gone * Gone) all.Add((x, z));
            all.Sort((a, b) =>
            {
                int near = (a.X * a.X + a.Z * a.Z).CompareTo(b.X * b.X + b.Z * b.Z);
                return near != 0 ? near : a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z);
            });
            return all.ToArray();
        }

        private static int[] Faces()
        {
            var faces = new List<int>();
            for (int i = 0; i < Round; i++)
            {
                int j = (i + 1) % Round, a = 1 + i, b = 1 + j, c = 1 + Round + i, d = 1 + Round + j;
                faces.AddRange(new[] { 0, a, b, a, c, d, a, d, b });
            }
            return faces.ToArray();
        }

        internal static int CellOf(double at) => (int)Math.Floor(at / Cell);

        /// <summary>The stain of a cell, if it has one.</summary>
        internal static bool At(uint seed, int x, int z, out Patch patch)
        {
            var rng = new Rng(unchecked(seed * 0x9e3779b9u ^ (uint)x * 0x8da6b343u ^ (uint)z * 0xd8163841u));
            patch = default;
            if (rng.Next01() >= Used) return false;
            patch.X = (x + rng.Next01()) * Cell;
            patch.Z = (z + rng.Next01()) * Cell;
            patch.R = rng.Range(Smallest, Largest);
            patch.Turn = rng.Range(0, 2 * Math.PI);
            patch.Shape = (uint)(rng.Next01() * uint.MaxValue);
            return true;
        }

        /// <summary>A cell's stain, unless it was cleaned up already.</summary>
        /// <summary>Every cleaned cell under the level is forgotten.</summary>
        /// <param name="at">The height of each cell in <paramref name="cleaned"/>.</param>
        internal static void Uncleaned(HashSet<(int, int)> cleaned, Dictionary<(int, int), float> at, double level)
        {
            var under = new List<(int, int)>();
            foreach (var pair in at)
                if (pair.Value < level) under.Add(pair.Key);
            foreach (var cell in under)
            {
                at.Remove(cell);
                cleaned.Remove(cell);
            }
        }

        internal static bool Lay(uint seed, int x, int z, ICollection<(int, int)> cleaned, out Patch patch)
        {
            patch = default;
            return !cleaned.Contains((x, z)) && At(seed, x, z, out patch);
        }

        /// <summary>Only where the water was, not long ago, and not under it now.</summary>
        internal static bool May(double y, double highest, double level, double dryFor) =>
            y >= Beach && y < highest - Under && level <= y - Clear && dryFor < DryUnder;

        /// <summary>The 17 points round the middle, flat, and each one's shade.</summary>
        internal static void Shape(in Patch patch, double scale, double[] x, double[] z, float[] tone)
        {
            var rng = new Rng(patch.Shape);
            x[0] = patch.X;
            z[0] = patch.Z;
            tone[0] = 1f;
            for (int i = 0; i < Round; i++)
            {
                double turn = patch.Turn + i * 2 * Math.PI / Round, sin = Math.Sin(turn), cos = Math.Cos(turn);
                double inner = Inner * patch.R * scale, rim = patch.R * scale * rng.Range(0.7, 1.2);
                x[1 + i] = patch.X + sin * inner;
                z[1 + i] = patch.Z + cos * inner;
                tone[1 + i] = (float)rng.Range(0.85, 1.15);
                x[1 + Round + i] = patch.X + sin * rim;
                z[1 + Round + i] = patch.Z + cos * rim;
                tone[1 + Round + i] = 1f;
            }
        }

        /// <summary>A point's colour: it multiplies the ground, so white leaves it as it is.</summary>
        /// <param name="share">0 none of it, 1 all of it.</param>
        internal static void Colour(int point, float tone, double share, out byte r, out byte g, out byte b)
        {
            if (point > Round || share <= 0)
            {
                r = g = b = 255;
                return;
            }
            r = One(Red * tone, share);
            g = One(Green * tone, share);
            b = One(Blue * tone, share);
        }

        private static byte One(double colour, double share) =>
            (byte)Math.Round(255 * (1 + (Math.Min(1, colour) - 1) * Math.Min(1, share)));

        /// <summary>How much of it shows this far from the nearest player.</summary>
        internal static double Seen(double away) => away <= Full ? 1 : away >= Gone ? 0 : (Gone - away) / (Gone - Full);

        /// <summary>How many there may be, for the floating things' tier; with none of them it is the lowest.</summary>
        internal static int Cap(int tier, bool none, double mess) => (int)Math.Round(Tiers.Dirt[none ? 0 : tier] * mess);
    }
}
