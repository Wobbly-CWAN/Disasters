using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Disasters;
using Disasters.Goo;

namespace DisastersTests
{
    internal static class GooTests
    {
        internal static void Run(Action<string, bool, string> check)
        {
            Splats(check);
            Picture(check);
        }

        private static void Splats(Action<string, bool, string> check)
        {
            double least = 9, most = 0, turns = 0, ratio = 9;
            int arms = 0, verts = 0, down = 0, wallBad = 0, same = 0;
            var seen = new HashSet<string>();
            foreach (var wall in new[] { false, true })
                for (uint seed = 1; seed <= 300; seed++)
                {
                    var s = SplatShape.Build(seed, wall);
                    if (s.Arms < 5 || s.Arms > 8) arms++;
                    verts = Math.Max(verts, s.Vertices.Count);
                    least = Math.Min(least, s.Outline.Min());
                    most = Math.Max(most, s.Outline.Max());
                    ratio = Math.Min(ratio, s.Outline.Max() / s.Outline.Min());
                    turns = Math.Max(turns, Turn(s));
                    for (int i = 0; i < s.Triangles.Count; i += 3)
                    {
                        // The skirts stand upright.
                        V3 a = s.Vertices[s.Triangles[i]], b = s.Vertices[s.Triangles[i + 1]], c = s.Vertices[s.Triangles[i + 2]];
                        if (a.Y == -1.5 || b.Y == -1.5 || c.Y == -1.5) continue;
                        V3 u = b - a, v = c - a;
                        if (u.Z * v.X - u.X * v.Z < -1e-9) down++;
                    }
                    if (wall && (s.Drips.Count != 2 || s.Drips.Any(d => Math.Abs(d) > 40 * Math.PI / 180 + 1e-9))) wallBad++;
                    if (!wall && !seen.Add(string.Join(",", s.Outline.Select(r => r.ToString("F4"))))) same++;
                }
            check("N10 splat: 5 to 8 arms", arms == 0, $"{arms} outside");
            check("N10 splat: at most 690 vertices", verts <= 690, $"most {verts}");
            check("N10 splat: every rim radius 0.75 to 1.9", least >= 0.75 && most <= 1.9, $"{least:F2} to {most:F2}");
            check("N10 splat: the outline turns under 25 degrees a rim point", turns < 25, $"worst {turns:F0}");
            check("N10 splat: the largest radius at least 1.3 times the smallest", ratio >= 1.3, $"least ratio {ratio:F2}");
            check("N10 splat: every triangle but the skirt's faces up", down == 0, $"{down} face down");
            check("N10 splat: no two seeds the same outline", same == 0, $"{same} repeats");
            check("N10 splat: a wall one has two drips within 40 degrees of +x", wallBad == 0, $"{wallBad} wrong");
            check("N10 splat: Scale, Flat, Sink at 1, 0.5 and 0",
                Near(SplatShape.Scale(1), 1) && Near(SplatShape.Scale(0.5), 0.7) && Near(SplatShape.Scale(0), 0.4)
                && Near(SplatShape.Flat(1), 1) && Near(SplatShape.Flat(0.5), 0.75) && Near(SplatShape.Flat(0), 0.5)
                && Near(SplatShape.Sink(1), 0) && Near(SplatShape.Sink(0.5), 0.4) && Near(SplatShape.Sink(0), 0.8), "");
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;

        /// <summary>The most the outline turns from one rim edge to the next, degrees.</summary>
        private static double Turn(SplatShape s)
        {
            int n = SplatShape.Rim;
            double worst = 0;
            double Heading(int k)
            {
                double a = k * 2 * Math.PI / n, b = (k + 1) * 2 * Math.PI / n, ra = s.Outline[k % n], rb = s.Outline[(k + 1) % n];
                return Math.Atan2(rb * Math.Sin(b) - ra * Math.Sin(a), rb * Math.Cos(b) - ra * Math.Cos(a));
            }
            for (int k = 0; k < n; k++)
            {
                double d = Heading(k + 1) - Heading(k);
                worst = Math.Max(worst, Math.Abs(Math.Atan2(Math.Sin(d), Math.Cos(d))) * 180 / Math.PI);
            }
            return worst;
        }

        /// <summary>Seeds 1 to 12 from above, 4 by 3, lit roughly as the wet material: splat-seeds.ppm beside the tests.
        /// </summary>
        private static void Picture(Action<string, bool, string> check)
        {
            const int cell = 300, wide = cell * 4, high = cell * 3;
            const double unit = 54;
            var rgb = Enumerable.Repeat((byte)238, wide * high * 3).ToArray();
            var depth = Enumerable.Repeat(double.NegativeInfinity, wide * high).ToArray();
            // A 2 m splat's proportions, as GooView scales it.
            const double radius = 2;
            double height = SplatShape.Height(radius);
            V3 light = Unit(new V3(-0.5, 0.75, -0.45)), half = Unit(light + new V3(0, 1, 0));
            for (int n = 0; n < 12; n++)
            {
                var s = SplatShape.Build((uint)n + 1, false);
                var at = s.Vertices.Select(v => new V3(v.X * radius * 1.15, v.Y * height, v.Z * radius)).ToArray();
                var normal = new V3[at.Length];
                for (int i = 0; i < s.Triangles.Count; i += 3)
                {
                    int a = s.Triangles[i], b = s.Triangles[i + 1], c = s.Triangles[i + 2];
                    V3 u = at[b] - at[a], v = at[c] - at[a];
                    var f = new V3(u.Y * v.Z - u.Z * v.Y, u.Z * v.X - u.X * v.Z, u.X * v.Y - u.Y * v.X);
                    normal[a] += f;
                    normal[b] += f;
                    normal[c] += f;
                }
                // Drips point right, so the body sits left of the middle.
                double cx = cell * (n % 4) + cell * 0.45, cy = cell * (n / 4) + cell * 0.5;
                for (int i = 0; i < s.Triangles.Count; i += 3)
                {
                    var t = new[] { s.Triangles[i], s.Triangles[i + 1], s.Triangles[i + 2] };
                    var x = t.Select(j => cx + s.Vertices[j].X * unit).ToArray();
                    var y = t.Select(j => cy + s.Vertices[j].Z * unit).ToArray();
                    double area = (x[1] - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (y[1] - y[0]);
                    if (Math.Abs(area) < 1e-9) continue;
                    for (int py = (int)y.Min(); py <= y.Max() + 1; py++)
                        for (int px = (int)x.Min(); px <= x.Max() + 1; px++)
                        {
                            if (px < 0 || py < 0 || px >= wide || py >= high) continue;
                            double w1 = ((px - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (py - y[0])) / area;
                            double w2 = ((x[1] - x[0]) * (py - y[0]) - (px - x[0]) * (y[1] - y[0])) / area;
                            double w0 = 1 - w1 - w2;
                            if (w0 < -1e-6 || w1 < -1e-6 || w2 < -1e-6) continue;
                            double level = w0 * s.Vertices[t[0]].Y + w1 * s.Vertices[t[1]].Y + w2 * s.Vertices[t[2]].Y;
                            int p = py * wide + px;
                            if (level <= depth[p]) continue;
                            depth[p] = level;
                            V3 m = Unit(Unit(normal[t[0]]) * w0 + Unit(normal[t[1]]) * w1 + Unit(normal[t[2]]) * w2);
                            double u = w0 * s.Uv[t[0]].X + w1 * s.Uv[t[1]].X + w2 * s.Uv[t[2]].X;
                            double grey = 0.6 + 0.4 * u;
                            double lit = 0.30 + 0.55 * Math.Max(0, m.X * light.X + m.Y * light.Y + m.Z * light.Z);
                            double shine = 0.8 * Math.Pow(Math.Max(0, m.X * half.X + m.Y * half.Y + m.Z * half.Z), 80);
                            double[] albedo = { 0.1, 0.85, 0.1 }, glow = { 0, 0.18, 0.01 };
                            for (int c = 0; c < 3; c++)
                                rgb[p * 3 + c] = (byte)(255 * Math.Min(1, albedo[c] * grey * lit + glow[c] + shine));
                        }
                }
            }
            string path = Path.Combine(AppContext.BaseDirectory, "splat-seeds.ppm");
            using (var file = File.Create(path))
            {
                var header = System.Text.Encoding.ASCII.GetBytes($"P6\n{wide} {high}\n255\n");
                file.Write(header, 0, header.Length);
                file.Write(rgb, 0, rgb.Length);
            }
            check("N10 splat: the picture of seeds 1 to 12 is written", new FileInfo(path).Length > rgb.Length, path);
        }

        private static V3 Unit(V3 v) => v.Length > 0 ? v * (1 / v.Length) : v;
    }
}
