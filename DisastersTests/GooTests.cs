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

        private static bool Skirt(SplatShape s, int i) =>
            s.Vertices[s.Triangles[i]].Y == -1.5 || s.Vertices[s.Triangles[i + 1]].Y == -1.5 || s.Vertices[s.Triangles[i + 2]].Y == -1.5;

        /// <summary>The top's pieces, each as its outline's loops' vertices, and the most the outline turns at one.</summary>
        private static List<List<int>> Outlines(SplatShape s, out int pieces, out double turns)
        {
            var edges = new HashSet<(int, int)>();
            var group = Enumerable.Range(0, s.Vertices.Count).ToArray();
            int Root(int i) => group[i] == i ? i : group[i] = Root(group[i]);
            var used = new HashSet<int>();
            for (int i = 0; i < s.Triangles.Count; i += 3)
            {
                if (Skirt(s, i)) continue;
                for (int k = 0; k < 3; k++)
                {
                    int a = s.Triangles[i + k], b = s.Triangles[i + (k + 1) % 3];
                    edges.Add((a, b));
                    used.Add(a);
                    group[Root(a)] = Root(b);
                }
            }
            pieces = used.Select(Root).Distinct().Count();
            var next = new Dictionary<int, int>();
            foreach (var (a, b) in edges)
                if (!edges.Contains((b, a))) next[a] = b;
            turns = 0;
            var rims = new Dictionary<int, List<int>>();
            foreach (var pair in next)
            {
                if (!rims.TryGetValue(Root(pair.Key), out var rim)) rims[Root(pair.Key)] = rim = new List<int>();
                rim.Add(pair.Key);
                if (!next.TryGetValue(pair.Value, out var after)) continue;
                V3 u = s.Vertices[pair.Value] - s.Vertices[pair.Key], v = s.Vertices[after] - s.Vertices[pair.Value];
                double d = Math.Atan2(v.Z, v.X) - Math.Atan2(u.Z, u.X);
                turns = Math.Max(turns, Math.Abs(Math.Atan2(Math.Sin(d), Math.Cos(d))) * 180 / Math.PI);
            }
            return rims.Values.OrderByDescending(r => r.Count).ToList();
        }

        private static void Splats(Action<string, bool, string> check)
        {
            double least = 9, most = 0, turns = 0, ratio = 99;
            int lobes = 0, verts = 0, down = 0, wallBad = 0, same = 0, broken = 0;
            var seen = new HashSet<string>();
            var clock = new System.Diagnostics.Stopwatch();
            SplatShape.Build(1, false);
            foreach (var wall in new[] { false, true })
                for (uint seed = 1; seed <= 300; seed++)
                {
                    clock.Start();
                    var s = SplatShape.Build(seed, wall);
                    clock.Stop();
                    if (s.Arms < 5 || s.Arms > 7) lobes++;
                    verts = Math.Max(verts, s.Vertices.Count);
                    var rims = Outlines(s, out var pieces, out var turn);
                    turns = Math.Max(turns, turn);
                    if (pieces > (s.Loose ? 2 : 1)) broken++;
                    double Far(int i) => Math.Sqrt(s.Vertices[i].X * s.Vertices[i].X + s.Vertices[i].Z * s.Vertices[i].Z);
                    foreach (var i in rims.SelectMany(r => r))
                    {
                        least = Math.Min(least, Far(i));
                        most = Math.Max(most, Far(i));
                    }
                    // The body's outline is the longest: the loose drop is left out.
                    ratio = Math.Min(ratio, rims[0].Max(Far) / rims[0].Min(Far));
                    for (int i = 0; i < s.Triangles.Count; i += 3)
                    {
                        // The skirts stand upright.
                        if (Skirt(s, i)) continue;
                        V3 a = s.Vertices[s.Triangles[i]], b = s.Vertices[s.Triangles[i + 1]], c = s.Vertices[s.Triangles[i + 2]];
                        V3 u = b - a, v = c - a;
                        if (u.Z * v.X - u.X * v.Z < -1e-9) down++;
                    }
                    if (wall && (s.Drips.Count != 2 || !s.Drips.Any(d => Math.Abs(d) <= 40 * Math.PI / 180))) wallBad++;
                    if (!wall && !seen.Add(string.Join(",", rims[0].Select(i => Far(i).ToString("F4"))))) same++;
                }
            double ms = clock.Elapsed.TotalMilliseconds / 600;
            check("N10 splat: 5 to 7 lobes", lobes == 0, $"{lobes} outside");
            check("N10 splat: at most 1100 vertices", verts <= 1100, $"most {verts}");
            check("N10 splat: rim points 0.55 to 2.4 from the middle", least >= 0.55 && most <= 2.4, $"{least:F2} to {most:F2}");
            check("N10 splat: the farthest rim point at least 1.5 times the nearest", ratio >= 1.5, $"least ratio {ratio:F2}");
            check("N10 splat: the outline turns at most 50 degrees", turns <= 50, $"worst {turns:F0}");
            check("N10 splat: one body and at most one loose drop", broken == 0, $"{broken} broken");
            check("N10 splat: every triangle but the skirt's faces up", down == 0, $"{down} face down");
            check("N10 splat: no two seeds the same", same == 0, $"{same} repeats");
            check("N10 splat: a wall one has two drips, one within 40 degrees of +x", wallBad == 0, $"{wallBad} wrong");
            check("N10 splat: one is built under 3 ms on average", ms < 3, $"{ms:F2} ms, cell {SplatShape.Step}");
            check("N10 splat: Scale, Flat, Sink at 1, 0.5 and 0",
                Near(SplatShape.Scale(1), 1) && Near(SplatShape.Scale(0.5), 0.7) && Near(SplatShape.Scale(0), 0.4)
                && Near(SplatShape.Flat(1), 1) && Near(SplatShape.Flat(0.5), 0.75) && Near(SplatShape.Flat(0), 0.5)
                && Near(SplatShape.Sink(1), 0) && Near(SplatShape.Sink(0.5), 0.4) && Near(SplatShape.Sink(0), 0.8), "");
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;

        /// <summary>Seeds 1 to 12 from above as splat_proto.py lays and lights them, twice the size: splat-seeds.ppm beside the
        /// tests.</summary>
        private static void Picture(Action<string, bool, string> check)
        {
            const int wide = 2400, high = 1860;
            const double unit = 600 / 4.6, dome = 0.26;
            var rgb = Enumerable.Repeat((byte)238, wide * high * 3).ToArray();
            var depth = Enumerable.Repeat(double.NegativeInfinity, wide * high).ToArray();
            V3 light = Unit(new V3(-0.45, 0.66, 0.6)), half = Unit(light + new V3(0, 1, 0));
            for (int n = 0; n < 12; n++)
            {
                var s = SplatShape.Build((uint)n + 1, false);
                var at = s.Vertices.Select(v => new V3(v.X, v.Y * dome, v.Z)).ToArray();
                var normal = new V3[at.Length];
                for (int i = 0; i < s.Triangles.Count; i += 3)
                {
                    if (Skirt(s, i)) continue;
                    int a = s.Triangles[i], b = s.Triangles[i + 1], c = s.Triangles[i + 2];
                    V3 u = at[b] - at[a], v = at[c] - at[a];
                    var f = new V3(u.Y * v.Z - u.Z * v.Y, u.Z * v.X - u.X * v.Z, u.X * v.Y - u.Y * v.X);
                    normal[a] += f;
                    normal[b] += f;
                    normal[c] += f;
                }
                double cx = 600 * (n % 4) + 300, cy = 610 * (n / 4) + 320;
                for (int i = 0; i < s.Triangles.Count; i += 3)
                {
                    if (Skirt(s, i)) continue;
                    var t = new[] { s.Triangles[i], s.Triangles[i + 1], s.Triangles[i + 2] };
                    var x = t.Select(j => cx + s.Vertices[j].X * unit).ToArray();
                    var y = t.Select(j => cy - s.Vertices[j].Z * unit).ToArray();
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
                            double level = w0 * at[t[0]].Y + w1 * at[t[1]].Y + w2 * at[t[2]].Y;
                            int p = py * wide + px;
                            if (level <= depth[p]) continue;
                            depth[p] = level;
                            V3 m = Unit(Unit(normal[t[0]]) * w0 + Unit(normal[t[1]]) * w1 + Unit(normal[t[2]]) * w2);
                            double lit = 0.42 + 0.62 * Math.Max(0, m.X * light.X + m.Y * light.Y + m.Z * light.Z);
                            double shine = 0.75 * Math.Pow(Math.Max(0, m.X * half.X + m.Y * half.Y + m.Z * half.Z), 70);
                            double[] albedo = { 0.10, 0.86, 0.10 };
                            for (int c = 0; c < 3; c++) rgb[p * 3 + c] = (byte)(255 * Math.Min(1, albedo[c] * lit + shine));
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
