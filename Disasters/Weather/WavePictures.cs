using System;
using System.Collections.Generic;

namespace Disasters.Weather
{
    /// <summary>The sea's pictures, made from fixed seeds: RGBA bytes, row by row from v = 0. No game, so another thread can
    /// make them.</summary>
    internal static class WavePictures
    {
        internal const int Size = 1024;
        /// <summary>A surge's foam pictures: <see cref="Size"/> wide, this high, repeating along only.</summary>
        internal const int FoamHigh = 512;
        /// <summary>The metres of wave a foam picture is wide, and by picture how many it is high: the cap's, from 14 m under
        /// the crest to 45 m behind; the foot's, from the toe up; the face's, from the crest down.</summary>
        private const double Wide = 96, CapUnder = 14, CapHigh = 59, FootTall = 26, FaceTall = 50;
        // A noise's period down a picture: never met.
        private const int Far = 1 << 20;
        // A cell's edge is nearer the sides than along: how far apart two places count, across and along.
        private const double Across = 0.28, Along = 2.2;
        // The preview draws all its pictures from one row of random numbers: both ripple sets, the foam lines, the streaks.
        private const int RippleWaves = 40, RippleDraws = 2 * 2 * RippleWaves, LaceDraws = 2 * (124 + 567);
        /// <summary>A ripple picture's width, and how many make its loop.</summary>
        internal const int RippleSize = 256, RippleFrames = 48;
        /// <summary>By set, near then far: the loop, seconds; the longest and shortest wave, m.</summary>
        internal static readonly double[] RippleLoop = { 4.2, 7.3 };
        private static readonly double[] RippleLongest = { 2.4, 9.5 }, RippleShortest = { 0.35, 1.3 }, RippleTile = { 17.3, 71 };

        // The preview's generator, so that the pictures are the approved ones.
        private sealed class Luck
        {
            private uint _s = 7;

            internal double Next()
            {
                _s ^= _s << 13;
                _s ^= _s >> 17;
                _s ^= _s << 5;
                return _s % 1000003 / 1000003.0;
            }
        }

        /// <summary>One ripple set, near (0) or far (1): 40 waves with a whole number of crests per tile and per loop, so it
        /// has no seam in space or time.</summary>
        internal sealed class Ripples
        {
            private readonly int[] _x = new int[RippleWaves], _z = new int[RippleWaves];
            private readonly double[] _turns = new double[RippleWaves], _phase = new double[RippleWaves], _light = new double[RippleWaves];
            private readonly bool _far;

            internal Ripples(int set)
            {
                _far = set != 0;
                var luck = new Luck();
                for (int i = 0; i < set * 2 * RippleWaves; i++) luck.Next();
                double tile = RippleTile[set];
                for (int i = 0; i < RippleWaves; i++)
                {
                    double part = i / (RippleWaves - 1.0),
                           length = RippleLongest[set] * Math.Pow(RippleShortest[set] / RippleLongest[set], part),
                           angle = (luck.Next() * 2 - 1) * (20 + 42 * part) * Math.PI / 180, m = tile / length;
                    _x[i] = (int)Math.Round(m * Math.Sin(angle), MidpointRounding.AwayFromZero);
                    _z[i] = (int)Math.Round(m * Math.Cos(angle), MidpointRounding.AwayFromZero);
                    double crests = Math.Sqrt((double)_x[i] * _x[i] + (double)_z[i] * _z[i]), k = 2 * Math.PI * crests / tile;
                    // Whole rounds in one loop.
                    _turns[i] = Math.Max(1, Math.Round(Math.Sqrt(SeaShape.Gravity * k) * RippleLoop[set] / (2 * Math.PI),
                                                       MidpointRounding.AwayFromZero));
                    _phase[i] = luck.Next() * 2 * Math.PI;
                    _light[i] = (_x[i] * 0.34 + _z[i] * 0.94) / crests;
                }
            }

            /// <summary>Picture <paramref name="frame"/> of the loop: dark fronts and light backs.</summary>
            internal byte[] Picture(int frame)
            {
                var pixels = new byte[RippleSize * RippleSize * 4];
                var at = new double[RippleWaves];
                for (int i = 0; i < RippleWaves; i++) at[i] = _phase[i] - 2 * Math.PI * _turns[i] * frame / RippleFrames;
                double size = Math.Sqrt(RippleWaves / 2.0) * 0.75, step = 2 * Math.PI / RippleSize;
                for (int y = 0; y < RippleSize; y++)
                    for (int x = 0; x < RippleSize; x++)
                    {
                        double s = 0;
                        for (int i = 0; i < RippleWaves; i++)
                            s += SeaShape.Wave(step * ((_x[i] * x + _z[i] * y) & (RippleSize - 1)) + at[i] + Math.PI / 2) * _light[i];
                        s /= size;
                        int p = (y * RippleSize + x) * 4;
                        if (s < 0)
                        {
                            pixels[p] = Byte(0.01);
                            pixels[p + 1] = Byte(0.09);
                            pixels[p + 2] = Byte(0.22);
                            pixels[p + 3] = Byte(0.62 * SeaShape.Smooth(0.25, 1.9, -s));
                            continue;
                        }
                        double light = (_far ? 0.20 : 0.30) * SeaShape.Smooth(0, 2.2, s),
                               glint = _far ? 0 : 0.12 * SeaShape.Smooth(1.9, 2.7, s),
                               alpha = light + (1 - light) * glint, share = alpha > 0 ? glint / alpha : 0;
                        pixels[p] = Byte(0.40 + 0.45 * share);
                        pixels[p + 1] = Byte(0.64 + 0.28 * share);
                        pixels[p + 2] = Byte(0.80 + 0.16 * share);
                        pixels[p + 3] = Byte(alpha);
                    }
                return pixels;
            }
        }

        /// <summary>The streaks along the wind, a tile of 61 x 89 m: 330 soft broken lines, 4 to 20 m long.</summary>
        internal static byte[] Streaks()
        {
            var luck = new Luck();
            for (int i = 0; i < RippleDraws + LaceDraws; i++) luck.Next();
            var opacity = new float[Size * Size];
            for (int i = 0; i < 330; i++)
            {
                double x = luck.Next() * Size, y = luck.Next() * Size;
                double length = 50 * Math.Pow(4.5, luck.Next());
                double w1 = luck.Next(), w2 = luck.Next(), wide = 1.2 + 4 * w1 * w2;
                double a1 = luck.Next(), a2 = luck.Next(), a3 = luck.Next(), strength = 0.16 + 0.5 * a1 * a2 + 0.1 * a3;
                double p1 = luck.Next() * 6, p2 = luck.Next() * 6;
                for (int j = 0; j < length; j++)
                {
                    double centre = x + 5 * Math.Sin(j * 0.018 + p1) + 2 * Math.Sin(j * 0.06 + p2),
                           width = wide * Math.Sqrt(Math.Max(0, Math.Sin(Math.PI * (j / length)))) * (0.6 + 0.4 * Math.Sin(j * 0.11 + p2));
                    int whole = (int)Math.Floor(centre), row = (int)(y + j) % Size;
                    for (int q = -14; q <= 14; q++)
                    {
                        double c = (width + 2 - Math.Abs(q - (centre - whole))) / 4;
                        if (c <= 0) continue;
                        float value = (float)(Math.Min(c, 1) * strength
                                              * SeaShape.Smooth(-0.5, 0.7, Math.Sin(j * 0.035 + p1 * 3) + 0.5 * Math.Sin(j * 0.09 + q * 0.35 + p2)));
                        int at = row * Size + (whole + q + 4 * Size) % Size;
                        if (value > opacity[at]) opacity[at] = value;
                    }
                }
            }
            var pixels = new byte[Size * Size * 4];
            for (int i = 0; i < opacity.Length; i++)
            {
                pixels[i * 4] = Byte(0.90);
                pixels[i * 4 + 1] = Byte(0.95);
                pixels[i * 4 + 2] = Byte(0.98);
                pixels[i * 4 + 3] = Byte(opacity[i]);
            }
            return pixels;
        }

        /// <summary>The foam lines, a tile of 41 x 29 m: the edges of cells at two sizes, bent, with small gaps.</summary>
        internal static byte[] FoamLines()
        {
            var luck = new Luck();
            for (int i = 0; i < RippleDraws; i++) luck.Next();
            var coarse = Edges(luck, 124, 0.0158);
            var fine = Edges(luck, 567, 0.0079);
            var pixels = new byte[Size * Size * 4];
            const double turn = 2 * Math.PI;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    double u = (x + 0.5) / Size, v = (y + 0.5) / Size;
                    double m2 = 0.5 + 0.5 * Math.Sin(turn * (9 * u + 11 * v) + 2 * Math.Sin(turn * (7 * v - 8 * u)))
                                          * Math.Sin(turn * (13 * u - 7 * v) + 0.7);
                    double m3 = 0.5 + 0.5 * Math.Sin(turn * (14 * u - 9 * v) + 2 * Math.Sin(turn * (11 * v + 6 * u)))
                                          * Math.Sin(turn * (8 * u + 13 * v) + 1.9);
                    int at = y * Size + x;
                    double edge = coarse[at] * SeaShape.Smooth(0.05, 0.6, m2) + 0.75 * fine[at] * SeaShape.Smooth(0.30, 0.70, m3);
                    double grain = 0.15 * SeaShape.Smooth(0.72, 0.95, m3 * 0.6 + m2 * 0.4);
                    pixels[at * 4] = Byte(0.93);
                    pixels[at * 4 + 1] = Byte(0.97);
                    pixels[at * 4 + 2] = 255;
                    pixels[at * 4 + 3] = Byte(0.04 + Math.Max(edge, grain) * 0.95);
                }
            return pixels;
        }

        // For every pixel, how close it is to the border between its two nearest of so many places: 1 on it.
        private static float[] Edges(Luck luck, int count, double width)
        {
            // Buckets, so that a pixel looks only at the places near it.
            const int wide = 24, tall = 64;
            var x = new double[count];
            var z = new double[count];
            var buckets = new List<int>[wide * tall];
            for (int b = 0; b < buckets.Length; b++) buckets[b] = new List<int>();
            for (int i = 0; i < count; i++)
            {
                x[i] = luck.Next();
                z[i] = luck.Next();
                buckets[(int)(z[i] * tall) * wide + (int)(x[i] * wide)].Add(i);
            }
            // Nothing farther than a ring of buckets can be nearer than this times the ring's number squared.
            double step = Math.Min(Across / (wide * wide), Along / (tall * tall));
            var edges = new float[Size * Size];
            const double turn = 2 * Math.PI;
            for (int py = 0; py < Size; py++)
                for (int px = 0; px < Size; px++)
                {
                    double u0 = (px + 0.5) / Size, v0 = (py + 0.5) / Size;
                    // The lines are bent, so the cells don't look like paving.
                    double g = count > 200 ? 1 : 0;
                    double u = u0 + 0.018 * Math.Sin(turn * (v0 * 3 + 0.3 * g)) + 0.0085 * Math.Sin(turn * (v0 * 8 + u0 * 3))
                               + 0.0037 * Math.Sin(turn * (v0 * 21 - u0 * 11));
                    double v = v0 + 0.017 * Math.Sin(turn * (u0 * 3 + 0.2)) + 0.0098 * Math.Sin(turn * (u0 * 8 - v0 * 5))
                               + 0.0043 * Math.Sin(turn * (u0 * 18 + v0 * 15));
                    int cu = (int)Math.Floor(u * wide), cv = (int)Math.Floor(v * tall);
                    double first = 9, second = 9;
                    // Only as far as no bucket is met twice.
                    for (int ring = 0; ring < wide / 2; ring++)
                    {
                        for (int dv = -ring; dv <= ring; dv++)
                        {
                            bool side = dv == -ring || dv == ring;
                            for (int du = -ring; du <= ring; du += side ? 1 : 2 * ring)
                                foreach (int i in buckets[(cv + dv + tall) % tall * wide + (cu + du + wide) % wide])
                                {
                                    double dx = Math.Abs(u - x[i]), dz = Math.Abs(v - z[i]);
                                    dx -= Math.Floor(dx);
                                    dz -= Math.Floor(dz);
                                    if (dx > 0.5) dx = 1 - dx;
                                    if (dz > 0.5) dz = 1 - dz;
                                    double d = dx * dx * Across + dz * dz * Along;
                                    if (d < first)
                                    {
                                        second = first;
                                        first = d;
                                    }
                                    else if (d < second) second = d;
                                }
                        }
                        if (second <= step * ring * ring) break;
                    }
                    edges[py * Size + px] = (float)(1 - SeaShape.Smooth(0, width, Math.Sqrt(second) - Math.Sqrt(first)));
                }
            return edges;
        }

        // Noise that repeats every (px, py) cells, as a picture does.
        private static double Place(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)s * 2147483647u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777216.0;
            }
        }

        private static int Round(int a, int m)
        {
            a %= m;
            return a < 0 ? a + m : a;
        }

        private static double Value(double x, double y, int px, int py, int s)
        {
            double fx = Math.Floor(x), fy = Math.Floor(y);
            int i = (int)fx, j = (int)fy;
            x -= fx;
            y -= fy;
            x = x * x * x * (x * (x * 6 - 15) + 10);
            y = y * y * y * (y * (y * 6 - 15) + 10);
            int i0 = Round(i, px), i1 = Round(i + 1, px), j0 = Round(j, py), j1 = Round(j + 1, py);
            double a = Place(i0, j0, s), b = Place(i1, j0, s), c = Place(i0, j1, s), d = Place(i1, j1, s);
            double low = a + (b - a) * x, high = c + (d - c) * x;
            return low + (high - low) * y;
        }

        /// <summary>Three octaves of noise, 0 to 1, repeating every <paramref name="px"/> and <paramref name="py"/>.</summary>
        internal static double Fbm(double x, double y, int px, int py, int s) =>
            0.55 * Value(x, y, px, py, s) + 0.3 * Value(2 * x, 2 * y, 2 * px, 2 * py, s + 1) + 0.15 * Value(4 * x, 4 * y, 4 * px, 4 * py, s + 2);

        // The whole number of cells across a picture nearest to cells this wide, m.
        private static int Cells(double metres) => Math.Max(1, (int)Math.Round(Wide / metres, MidpointRounding.AwayFromZero));

        // Noise at u metres along the wave with cells this wide, and y cells down.
        private static double Noise(double u, double metres, double y, int s)
        {
            int n = Cells(metres);
            return Fbm(u * n / Wide, y, n, Far, s);
        }

        // Noise at so many times a place x of n cells across, the times taken so that it still repeats.
        private static double Scaled(double x, int n, double y, double by, int s)
        {
            int m = Math.Max(1, (int)Math.Round(n * by, MidpointRounding.AwayFromZero));
            return Fbm(x * m / n, y * by, m, Far, s);
        }

        // Round cells: how much farther the second nearest point is than the nearest, turned into 1 on the net's lines.
        private static double Net(double x, double y, int px, int s)
        {
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
            double first = 9, second = 9;
            for (int a = -1; a < 2; a++)
                for (int b = -1; b < 2; b++)
                {
                    int p = Round(i + a, px), q = j + b;
                    double dx = x - (i + a + 0.15 + 0.7 * Place(p, q, s)), dy = y - (j + b + 0.15 + 0.7 * Place(p, q, s + 7));
                    double d = Math.Sqrt(dx * dx + dy * dy);
                    if (d < first)
                    {
                        second = first;
                        first = d;
                    }
                    else if (d < second) second = d;
                }
            return 1 - (second - first) * 2.2;
        }

        private static double Lace(double u, double metres, double y, int s)
        {
            // Ten cells at least, so that the bending's noise repeats too.
            int n = Math.Max(1, (int)Math.Round(Cells(metres) / 10.0, MidpointRounding.AwayFromZero)) * 10, m = n * 7 / 10;
            double x = u * n / Wide, bx = x * m / n;
            return Net(x + 0.8 * Fbm(bx, y * 0.7, m, Far, s + 3), y + 0.8 * Fbm(bx, y * 0.7, m, Far, s + 9), n, s);
        }

        private struct Tone
        {
            internal double R, G, B;

            internal Tone(double r, double g, double b)
            {
                R = r / 255;
                G = g / 255;
                B = b / 255;
            }

            internal static Tone Mix(Tone a, Tone b, double by) =>
                new Tone { R = a.R + (b.R - a.R) * by, G = a.G + (b.G - a.G) * by, B = a.B + (b.B - a.B) * by };
        }

        private static readonly Tone White = new Tone(234, 242, 246), Pale = new Tone(196, 218, 231), Blue = new Tone(150, 188, 211),
                                     Light = new Tone(118, 186, 204), Deep = new Tone(10, 46, 84);

        // Soft heaps: white tops, pale undersides; bent so that no two are alike. u in metres, y in cells.
        private static Tone Heaps(double u, double metres, double y, double dark)
        {
            int n = Cells(metres);
            double x = u * n / Wide;
            double qx = x + 2.6 * (Scaled(x, n, y, 0.31, 3) - 0.5), qy = y + 2.2 * (Scaled(x, n, y, 0.27, 6) - 0.5);
            double h = Scaled(qx, n, qy, 0.62, 31), g = Scaled(qx, n, qy + 0.22, 0.62, 31);
            double l = 0.60 + (g - h) * 2.6 + 0.55 * (h - 0.5) - dark;
            return l > 0.44 ? Tone.Mix(Pale, White, SeaShape.Smooth(0.44, 0.54, l)) : Tone.Mix(Blue, Pale, SeaShape.Smooth(0.06, 0.30, l));
        }

        // Over a threshold, the edge a little soft.
        private static double Over(double value, double limit) => SeaShape.Smooth(limit - 0.03, limit + 0.03, value);

        private static void Put(byte[] pixels, int at, Tone c, double alpha)
        {
            pixels[at * 4] = Byte(c.R);
            pixels[at * 4 + 1] = Byte(c.G);
            pixels[at * 4 + 2] = Byte(c.B);
            pixels[at * 4 + 3] = Byte(alpha);
        }

        /// <summary>The cap of a breaking wave: heaps of foam at the crest, the lower edge hanging in fingers with holes near it,
        /// thinning into patches toward the back.</summary>
        internal static byte[] Breaker()
        {
            var pixels = new byte[Size * FoamHigh * 4];
            for (int py = 0; py < FoamHigh; py++)
                for (int px = 0; px < Size; px++)
                {
                    // dc: metres under the crest, under 0 behind it.
                    double u = (px + 0.5) * Wide / Size, dc = CapUnder - (py + 0.5) * CapHigh / FoamHigh, alpha = 0;
                    var colour = Pale;
                    double w = 0.7 * (Noise(u, 7, dc / 26, 11) - 0.5), finger = Noise(u, 5.5, 3.3, 23), big = Noise(u, 31, 7.7, 27);
                    double inside = 8 * (0.45 + 1.5 * big) * (0.6 + 1.5 * finger * finger) + w * 4 - dc - 7 * SeaShape.Smooth(8, 13.5, dc);
                    if (dc > -40 && inside > 0)
                    {
                        alpha = inside < 3.5 ? Over(Lace(u, 4.2, dc / 6, 77), 0.18 + 0.5 * (1 - inside / 3.5)) : 1;
                        if (dc < -10)
                        {
                            int n = Cells(13), m = Cells(20);
                            double bent = u * n / Wide + Fbm(u * m / Wide, dc / 20, m, Far, 41);
                            alpha *= Over(Fbm(bent, dc / 9, n, Far, 43), 0.28 + 0.42 * SeaShape.Smooth(10, 45, -dc));
                        }
                        alpha *= 0.97;
                        colour = Heaps(u, 3.6, dc / 3.0, dc > 0 ? 0 : 0.02);
                    }
                    else if (dc > 0 && inside > -14) alpha = 0.7 * Over(Lace(u, 5, dc / 17, 79), 0.55 + 0.45 * (-inside / 14) + 0.4 * SeaShape.Smooth(5, 12.5, dc));
                    Put(pixels, py * Size + px, colour, alpha * SeaShape.Smooth(0, 1.5, CapUnder - dc));
                }
            return pixels;
        }

        /// <summary>The foam at a breaking wave's foot.</summary>
        internal static byte[] Foot()
        {
            var pixels = new byte[Size * FoamHigh * 4];
            int n = Cells(3.6), m = Cells(9);
            for (int py = 0; py < FoamHigh; py++)
                for (int px = 0; px < Size; px++)
                {
                    double u = (px + 0.5) * Wide / Size, s = py * FootTall / FoamHigh, alpha = 0;
                    var colour = Pale;
                    double edge = 13 * (0.45 + 0.9 * Noise(u, 17, 1.2, 37) + 0.55 * (Noise(u, 5, s / 9, 39) - 0.5));
                    if (s < edge * 2)
                    {
                        colour = Heaps(u, 3.6, s / 2.8, 0.02);
                        double bent = u * n / Wide + 0.8 * Fbm(u * m / Wide, s / 9, m, Far, 45);
                        double grain = Fbm(bent, s / 5, n, Far, 83);
                        alpha = 0.96 * (s < edge ? Over(grain, -0.1 + 0.5 * SeaShape.Smooth(0.55, 1, s / edge)) : Over(grain, 0.52 + 0.2 * (s / edge - 1)));
                    }
                    Put(pixels, py * Size + px, colour, alpha * (1 - SeaShape.Smooth(22, FootTall - 0.2, s)));
                }
            return pixels;
        }

        /// <summary>Streaks up a breaking wave's face, light and dark, bending, and flecks of foam between them, by which one
        /// sees them rise. This one repeats up and down too.</summary>
        internal static byte[] Face()
        {
            var pixels = new byte[Size * FoamHigh * 4];
            int n = Cells(3.4), m = Cells(40), few = Cells(1.5), wide = Cells(14);
            for (int py = 0; py < FoamHigh; py++)
                for (int px = 0; px < Size; px++)
                {
                    double v = (py + 0.5) / FoamHigh, u = (px + 0.5) * Wide / Size;
                    double curve = Fbm(u * m / Wide, 2 * v, m, 2, 13), bent = u * n / Wide + 2.2 * curve;
                    double streak = Fbm(bent, 2 * v, n, 2, 17);
                    double light = SeaShape.Smooth(0.60, 0.66, streak), dark = SeaShape.Smooth(0.42, 0.36, streak) * 0.5;
                    double fleck = Fbm(u * few / Wide + 2.2 * curve * few / n, 9 * v, few, 9, 19), where = Fbm(u * wide / Wide, 3 * v, wide, 3, 21);
                    double foam = Over(fleck, 1.13 - 0.80 * where);
                    if (foam > 0.5 * light && foam > 0.5 * dark) Put(pixels, py * Size + px, Pale, foam);
                    else Put(pixels, py * Size + px, light > 0 ? Light : dark > 0 ? Deep : Pale, 0.5 * (light > 0 ? light : dark));
                }
            return pixels;
        }

        private static byte Byte(double v) => (byte)((v < 0 ? 0 : v > 1 ? 1 : v) * 255 + 0.5);
    }
}
