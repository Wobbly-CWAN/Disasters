using System;
using System.Collections.Generic;

namespace Disasters.Weather
{
    /// <summary>The sea's pictures, made from fixed seeds: RGBA bytes, row by row from v = 0. No game, so another thread can
    /// make them.</summary>
    internal static class WavePictures
    {
        internal const int Size = 1024;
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

        private static byte Byte(double v) => (byte)((v < 0 ? 0 : v > 1 ? 1 : v) * 255 + 0.5);
    }
}
