using System;
using System.Collections.Generic;

namespace Disasters.Water
{
    /// <summary>Where the brown stains lie and how they look, without the game. The ground is a grid of cells; a hash of the seed
    /// and the cell gives the stain, so every player sees the same ones.</summary>
    internal static class DirtRules
    {
        internal const double Cell = 7, Used = 0.3, Smallest = 1.4, Largest = 2.8, Again = 0.6;
        /// <summary>A stain is so much longer than wide, at most.</summary>
        internal const double Stretched = 1.6;
        /// <summary>Full up to so far from the nearest player, none from there on.</summary>
        internal const double Full = 60, Gone = 80;
        /// <summary>No beaches, only what was well under, and nothing new so long after it is dry.</summary>
        internal const double Beach = 7.5, Under = 0.3, Clear = 0.02, DryUnder = 180, Covered = 0.3;
        internal const double In = 4;
        /// <summary>A stain's points: the middle, a ring of <see cref="Mid"/> at about 60 %, a rim of <see cref="Rim"/>, then
        /// the splashes, each a middle and six round it. 120 stains make 7440 vertices.</summary>
        internal const int Mid = 11, Rim = 2 * Mid, Main = 1 + Mid + Rim, Splashes = 4, PerSplash = 7, Points = Main + Splashes * PerSplash;
        internal const int Shapes = 4;
        // Dried mud: the darker wet brown and the lighter dry one.
        private const double WetRed = 0.36, WetGreen = 0.24, WetBlue = 0.14, DryRed = 0.62, DryGreen = 0.48, DryBlue = 0.32;

        /// <summary>One of the prepared shapes, round 0 with a radius of about 1.</summary>
        internal sealed class Outline
        {
            internal readonly double[] U = new double[Points], V = new double[Points];
            internal readonly float[] Alpha = new float[Points], Tone = new float[Points];
            internal int Splashes;
        }

        internal static readonly Outline[] Prepared = Prepare();

        internal struct Patch
        {
            internal double X, Z, R, Turn;
            internal uint Shape;
        }

        /// <summary>The cells within <see cref="Gone"/> of one, the nearest first.</summary>
        internal static readonly (int X, int Z)[] Offsets = Table();

        /// <summary>The triangles of a stain's points, all facing up: the wet middle's, and round it the dry ones, the
        /// splashes among them.</summary>
        internal static readonly int[] Inner, Outer, Triangles;

        static DirtRules()
        {
            (Inner, Outer) = Faces();
            Triangles = new int[Inner.Length + Outer.Length];
            Inner.CopyTo(Triangles, 0);
            Outer.CopyTo(Triangles, Inner.Length);
        }

        /// <summary>One number of a point of a stain that shows this much of itself: at 0 the middle's, at 1 its own.</summary>
        internal static double Drawn(double middle, double point, double share) =>
            middle + (point - middle) * Math.Max(0, Math.Min(1, share));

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

        private static (int[], int[]) Faces()
        {
            var inner = new List<int>();
            var faces = new List<int>();
            for (int j = 0; j < Mid; j++)
            {
                int a = 1 + j, b = 1 + (j + 1) % Mid;
                int c = 1 + Mid + 2 * j, d = c + 1, e = 1 + Mid + (2 * j + 2) % Rim;
                inner.AddRange(new[] { 0, a, b });
                faces.AddRange(new[] { a, c, d, a, d, b, b, d, e });
            }
            for (int s = 0; s < Splashes; s++)
            {
                int m = Main + s * PerSplash;
                for (int k = 0; k < PerSplash - 1; k++) faces.AddRange(new[] { m, m + 1 + k, m + 1 + (k + 1) % (PerSplash - 1) });
            }
            return (inner.ToArray(), faces.ToArray());
        }

        // Smooth noise round a circle, -1 to 1: so many values, eased from one to the next.
        private static double Noise(double[] knots, double share)
        {
            double at = share * knots.Length;
            int i = (int)Math.Floor(at);
            double t = at - i;
            t = t * t * (3 - 2 * t);
            int n = knots.Length;
            return knots[(i % n + n) % n] * (1 - t) + knots[((i + 1) % n + n) % n] * t;
        }

        private static double[] Knots(Rng rng, int count)
        {
            var knots = new double[count];
            for (int i = 0; i < count; i++) knots[i] = rng.Range(-1, 1);
            return knots;
        }

        private static Outline[] Prepare()
        {
            var all = new Outline[Shapes];
            for (int n = 0; n < Shapes; n++)
            {
                var rng = new Rng(0x51a1u + 977u * (uint)n);
                var shape = all[n] = new Outline { Splashes = 2 + n % 3 };
                double[] wide = Knots(rng, 5), fine = Knots(rng, 11), shade = Knots(rng, 6), thick = Knots(rng, 4);
                var radius = new double[Rim];
                var angle = new double[Rim];
                void Put(int p, double turn, double far, double alpha, double tone)
                {
                    shape.U[p] = Math.Sin(turn) * far;
                    shape.V[p] = Math.Cos(turn) * far;
                    shape.Alpha[p] = (float)alpha;
                    shape.Tone[p] = (float)Math.Max(0, Math.Min(1, tone));
                }
                Put(0, 0, 0, 0.92, 0.2);
                for (int i = 0; i < Rim; i++)
                {
                    angle[i] = (i + rng.Range(-0.2, 0.2)) * 2 * Math.PI / Rim;
                    // Up to 30 % off: two octaves, and a little of each point's own.
                    radius[i] = 1 + 0.19 * Noise(wide, (double)i / Rim) + 0.08 * Noise(fine, (double)i / Rim) + rng.Range(-0.03, 0.03);
                    // Never as far out as a neighbour: that would be a piece of a circle.
                    while (i > 0 && Math.Abs(radius[i] - radius[i - 1]) < 0.01 || i == Rim - 1 && Math.Abs(radius[i] - radius[0]) < 0.01)
                        radius[i] -= 0.013;
                    Put(1 + Mid + i, angle[i], radius[i], 0, 0.5 + 0.5 * Noise(shade, (double)i / Rim));
                }
                for (int j = 0; j < Mid; j++)
                    // Where the middle ring lies, the fade's width: uneven.
                    Put(1 + j, angle[2 * j], radius[2 * j] * rng.Range(0.48, 0.72),
                        0.75 + 0.18 * Noise(thick, (double)j / Mid) + rng.Range(-0.05, 0.05),
                        0.5 + 0.4 * Noise(shade, (double)j / Mid + 0.3) + rng.Range(-0.2, 0.2));
                for (int s = 0; s < shape.Splashes; s++)
                {
                    double turn = (s + rng.Range(0.1, 0.9)) * 2 * Math.PI / shape.Splashes;
                    int near = (int)Math.Round(turn / (2 * Math.PI) * Rim) % Rim;
                    double far = radius[near] * rng.Range(1.3, 1.55), size = rng.Range(0.14, 0.24), tone = rng.Range(0, 0.6);
                    double u = Math.Sin(turn) * far, v = Math.Cos(turn) * far, first = rng.Range(0, 2 * Math.PI);
                    int m = Main + s * PerSplash;
                    shape.U[m] = u;
                    shape.V[m] = v;
                    shape.Alpha[m] = (float)rng.Range(0.65, 0.85);
                    shape.Tone[m] = (float)tone;
                    for (int k = 0; k < PerSplash - 1; k++)
                    {
                        // A drop, so nearly round.
                        double round = first + (k + rng.Range(-0.15, 0.15)) * 2 * Math.PI / (PerSplash - 1), out1 = size * rng.Range(0.8, 1.2);
                        shape.U[m + 1 + k] = u + Math.Sin(round) * out1;
                        shape.V[m + 1 + k] = v + Math.Cos(round) * out1;
                        shape.Tone[m + 1 + k] = (float)tone;
                    }
                }
            }
            return all;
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

        /// <summary>The prepared shape a stain takes.</summary>
        internal static Outline Of(uint shape) => Prepared[shape % Shapes];

        /// <summary>A stain's long side over its short one.</summary>
        internal static double Stretch(uint shape) => 1 + (Stretched - 1) * ((shape >> 8) % 1000) / 999.0;

        /// <summary>A stain's points on the flat: its shape, stretched, sized and turned.</summary>
        internal static Outline Shape(in Patch patch, double scale, double[] x, double[] z)
        {
            var shape = Of(patch.Shape);
            double wide = Math.Sqrt(Stretch(patch.Shape)), sin = Math.Sin(patch.Turn), cos = Math.Cos(patch.Turn);
            for (int i = 0; i < Points; i++)
            {
                double u = shape.U[i] * wide * patch.R * scale, v = shape.V[i] / wide * patch.R * scale;
                x[i] = patch.X + u * cos + v * sin;
                z[i] = patch.Z - u * sin + v * cos;
            }
            return shape;
        }

        /// <summary>A point's colour, only for a game without the lit shader: it multiplies the ground, so white leaves it as it
        /// is.</summary>
        /// <param name="alpha">How thick the mud is here, 0 none.</param>
        /// <param name="tone">0 the wet brown, 1 the dry one.</param>
        /// <param name="share">0 none of the stain, 1 all of it.</param>
        internal static void Colour(float alpha, float tone, double share, out byte r, out byte g, out byte b)
        {
            double much = alpha * Math.Min(1, share);
            if (much <= 0)
            {
                r = g = b = 255;
                return;
            }
            r = One(WetRed + (DryRed - WetRed) * tone, much);
            g = One(WetGreen + (DryGreen - WetGreen) * tone, much);
            b = One(WetBlue + (DryBlue - WetBlue) * tone, much);
        }

        private static byte One(double colour, double share) =>
            (byte)Math.Round(255 * (1 + (Math.Min(1, colour) - 1) * Math.Min(1, share)));

        /// <summary>How much of it shows this far from the nearest player.</summary>
        internal static double Seen(double away) => away <= Full ? 1 : away >= Gone ? 0 : (Gone - away) / (Gone - Full);

        /// <summary>How many there may be, for the floating things' tier; with none of them it is the lowest.</summary>
        internal static int Cap(int tier, bool none, double mess) => (int)Math.Round(Tiers.Dirt[none ? 0 : tier] * mess);
    }
}
