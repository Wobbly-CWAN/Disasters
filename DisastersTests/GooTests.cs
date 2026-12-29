using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Disasters;
using Disasters.Goo;

namespace DisastersTests
{
    internal static class GooTests
    {
        internal static void Run(Action<string, bool, string> check)
        {
            Plans(check);
            Splats(check);
            Picture(check);
            Puddle(check);
        }

        private static void Plans(Action<string, bool, string> check)
        {
            int[] counts = { 24, 42, 60 }, players = { 14, 24, 34 }, towns = { 6, 10, 14 };
            int wrongCount = 0, wrongAims = 0, wrongTimes = 0, wrongFirst = 0;
            double closest = 99;
            var chimneys = new int[GooPlan.Chimneys.Length];
            int bursts = 0;
            for (uint seed = 1; seed <= 500; seed++)
                foreach (GooSize size in new[] { GooSize.Small, GooSize.Normal, GooSize.Big })
                {
                    var plan = new GooPlan(seed, size);
                    var b = plan.Blobs;
                    if (b.Count != counts[(int)size]) wrongCount++;
                    if (b.Count(x => x.Aim == GooAim.Player) != players[(int)size] || b.Count(x => x.Aim == GooAim.Town) != towns[(int)size]) wrongAims++;
                    for (int i = 0; i < b.Count; i++)
                        if (b[i].Launch < 40 || b[i].Launch > 121 || i > 0 && b[i].Launch < b[i - 1].Launch) wrongTimes++;
                    for (int i = 0; i < plan.Bursts.Count; i++)
                    {
                        if (i > 0) closest = Math.Min(closest, plan.Bursts[i].Time - plan.Bursts[i - 1].Time);
                        if (i < 3 && plan.Bursts[i].Blobs > 2) wrongFirst++;
                        chimneys[plan.Bursts[i].Chimney]++;
                        bursts++;
                    }
                }
            check("N1 goo plan: 24, 42, 60 blobs", wrongCount == 0, $"{wrongCount} wrong");
            check("N1 goo plan: aims as planned", wrongAims == 0, $"{wrongAims} wrong");
            check("N1 goo plan: launches in order and 40 to 121 s", wrongTimes == 0, $"{wrongTimes} wrong");
            check("N1 goo plan: no two bursts closer than 0.8 s", closest >= 0.8 - 1e-9, $"closest {closest:F4}");
            check("N1 goo plan: the first three bursts at most 2 blobs", wrongFirst == 0, $"{wrongFirst} wrong");
            var off = GooPlan.Chimneys.Select((c, i) => Math.Abs(chimneys[i] / (double)bursts - c.Share)).Max();
            check("N1 goo plan: chimneys by their share", off <= 0.03, $"worst {off:F3}");

            var flat = Calm();
            double[] distances = { 60, 150, 700, 1200, 2300 };
            var from = new V3(0, 148, 0);
            double missed = 0, bowed = 0, side = 1;
            bool under = true;
            foreach (var d in distances)
                foreach (var drop in new[] { 78.0, 108 })
                {
                    var to = new V3(d * 0.6, 148 - drop, d * 0.8);
                    double flight = GooPlan.Flight(d);
                    foreach (var plan in new[] { flat, new GooPlan(3, GooSize.Normal) })
                    {
                        V3 a = plan.At(from, to, flight, 0), z = plan.At(from, to, flight, flight);
                        missed = Math.Max(missed, Math.Max((a - from).Length, (z - to).Length));
                    }
                    double top = Enumerable.Range(0, 1001).Max(i => flat.At(from, to, flight, flight * i / 1000).Y);
                    under &= top >= from.Y && top <= from.Y + GooPlan.Bulge(d);
                }
            check("N2 goo arc: starts at the mouth and ends at the landing", missed <= 0.01, $"{missed:F4} m");
            check("N2 goo arc: its top is between the higher end and that plus the bulge", under, "");
            var windy = Strong();
            foreach (var d in distances)
            {
                var to = new V3(0, 60, d);
                var middle = windy.At(from, to, GooPlan.Flight(d), GooPlan.Flight(d) / 2);
                // The straight line is along +z and the wind along +x.
                bowed = Math.Max(bowed, Math.Abs(middle.X / (0.08 * d * windy.WindStrength) - Math.Abs(windy.WindX)));
                side = Math.Min(side, Math.Sign(middle.X) * Math.Sign(windy.WindX));
            }
            check("N2 goo arc: the middle is bowed 0.08 of the way times the wind, downwind", bowed <= 0.01 && side > 0, $"off {bowed:F3}");

            var slow = "";
            var landing = "";
            bool slowOk = true, landingOk = true, onward = true;
            foreach (var d in distances)
            {
                var to = new V3(d, 60, 0);
                double flight = GooPlan.Flight(d);
                V3 last = flat.At(from, to, flight, flight - 1);
                double ground = flat.At(from, to, flight, flight).X - last.X;
                double speed = (flat.At(from, to, flight, flight) - flat.At(from, to, flight, flight - 0.01)).Length / 0.01;
                if (d == 700 || d == 2300)
                {
                    slow += $"{ground:F1} ";
                    slowOk &= ground >= 20 && ground <= 45;
                }
                landing += $"{speed:F1} ";
                landingOk &= speed >= 30 && speed <= 65;
                for (int i = 1; i <= 500; i++)
                    onward &= flat.At(from, to, flight, flight * i / 500).X >= flat.At(from, to, flight, flight * (i - 1) / 500).X;
            }
            check("N3 goo arc: 20 to 45 m/s over the ground in the last second", slowOk, slow);
            check("N3 goo arc: lands at 30 to 65 m/s", landingOk, landing);
            check("N3 goo arc: never goes backwards", onward, "");

            check("N4 goo arc: flight times", Math.Abs(GooPlan.Flight(60) - 6.2) <= 0.1 && Math.Abs(GooPlan.Flight(700) - 8.8) <= 0.1
                && Math.Abs(GooPlan.Flight(2300) - 14) <= 0.1, "");
            check("N4 goo arc: drawn size", GooPlan.DrawnSize(3, 1000) == 15 && GooPlan.DrawnSize(3, 100) == 3, "");

            int fewest = 99, most = 0;
            bool coughs = true;
            for (uint seed = 1; seed <= 500; seed++)
            {
                var c = new GooPlan(seed, GooSize.Normal).Coughs;
                fewest = Math.Min(fewest, c.Count);
                most = Math.Max(most, c.Count);
                for (int i = 0; i < c.Count; i++)
                    coughs &= c[i].Time >= 8 && c[i].Time <= 39 && (i == 0 || c[i].Strength > c[i - 1].Strength);
            }
            check("N5 goo coughs: 6 to 14, 8 to 39 s, stronger each time", coughs && fewest >= 6 && most <= 14, $"{fewest} to {most}");

            var plugged = new GooPlan(5, GooSize.Normal);
            plugged.Plug(60);
            check("N6 goo plug: nothing later leaves", plugged.Blobs.All(b => plugged.Launches(b) == b.Launch <= 60), "");
            check("N6 goo plug: the smoke goes", plugged.Smoke(59, 60) == 1 && plugged.Smoke(61, 60) < 1 && plugged.Smoke(91, 60) == 0, "");

            int eastward = 0;
            double weakest = 9, strongest = 0, downwind = 0, upwind = 0;
            for (uint seed = 1; seed <= 2000; seed++)
            {
                var plan = new GooPlan(seed, GooSize.Big);
                if (plan.WindX >= Math.Cos(70 * Math.PI / 180)) eastward++;
                weakest = Math.Min(weakest, plan.WindStrength);
                strongest = Math.Max(strongest, plan.WindStrength);
                if (plan.WindStrength > 0.9 && plan.WindX > 0.95)
                    foreach (var b in plan.Blobs.Where(b => b.Aim == GooAim.Town))
                    {
                        if (SirenPlan.Sites[b.Site].X > GooPlan.PlantX) downwind++;
                        else upwind++;
                    }
            }
            check("N7 goo wind: 70 to 80 % within 70 degrees of east", eastward >= 1400 && eastward <= 1600, $"{eastward / 20.0:F1} %");
            check("N7 goo wind: strength 0.3 to 1", weakest >= 0.3 && strongest <= 1, $"{weakest:F2} to {strongest:F2}");
            check("N7 goo wind: east of the plant gets twice the town's blobs", downwind >= 2 * upwind, $"{downwind:F0} against {upwind:F0}");

            check("N8 goo alarm: level by distance", Math.Abs(GooPlan.AlarmGain(60) - 1) <= 0.02 && Math.Abs(GooPlan.AlarmGain(150) - 0.5) <= 0.02
                && Math.Abs(GooPlan.AlarmGain(300) - 0.25) <= 0.02 && GooPlan.AlarmGain(900) == 0, "");
            double six = GooPlan.AlarmScale(new double[] { 1, 1, 1, 1, 1, 1 }), one = GooPlan.AlarmScale(new[] { 0.5 });
            check("N8 goo alarm: many together are scaled", Math.Abs(six - 0.408) <= 0.001 && Math.Abs(one - 0.485) <= 0.001, $"{six:F3}, {one:F3}");
            var speakers = GooPlan.Speakers;
            check("N8 goo alarm: delays 0 to 0.45 s, tunings within 1.2 % and none equal",
                speakers.Length == 6 && speakers[0].Delay == 0 && Math.Abs(speakers[5].Delay - 0.45) < 1e-9
                && speakers.All(s => Math.Abs(s.Tune - 1) <= 0.012) && speakers.Select(s => s.Tune).Distinct().Count() == 6, "");

            GooPlan x = new GooPlan(1234, GooSize.Normal), y = new GooPlan(1234, GooSize.Normal);
            check("N9 goo plan: the same seed gives the same plan",
                x.WindX == y.WindX && x.WindStrength == y.WindStrength && x.Blobs.SequenceEqual(y.Blobs)
                && x.Coughs.SequenceEqual(y.Coughs) && x.Bursts.SequenceEqual(y.Bursts), "");
            var texts = typeof(GooTexts).GetFields(BindingFlags.Static | BindingFlags.NonPublic)
                .SelectMany(f => f.GetValue(null) is string[] many ? many : new[] { (string)f.GetValue(null) })
                .Append(GooTexts.Warning("south")).Append(GooTexts.Cleaned(100)).Append(GooTexts.Pop(100)).ToList();
            check("N9 goo texts: none empty, all under 60 characters", texts.Count >= 13 && texts.All(t => t.Length > 0 && t.Length < 60),
                string.Join(", ", texts.Where(t => t.Length >= 60)));
            check("N9 goo texts: the warning names the side", GooTexts.Warning("west").Contains("west"), "");
        }

        // For the arc "with no wind".
        private static GooPlan Calm() => new GooPlan(1, GooSize.Small) { WindStrength = 0 };

        private static GooPlan Strong() => Enumerable.Range(1, 2000).Select(s => new GooPlan((uint)s, GooSize.Small))
            .First(p => p.WindStrength > 0.99 && p.WindX > 0.99);

        private static bool Skirt(SplatShape s, int i) =>
            s.Vertices[s.Triangles[i]].Y == -1.5 || s.Vertices[s.Triangles[i + 1]].Y == -1.5 || s.Vertices[s.Triangles[i + 2]].Y == -1.5;

        /// <summary>The top's pieces and their outlines, each rim point after point, the longest first.</summary>
        private static List<List<int>> Outlines(SplatShape s, out int pieces)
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
            var loops = new List<List<int>>();
            var walked = new HashSet<int>();
            foreach (var start in next.Keys)
            {
                var loop = new List<int>();
                for (int i = start; walked.Add(i); i = next[i]) loop.Add(i);
                if (loop.Count > 0) loops.Add(loop);
            }
            return loops.OrderByDescending(r => r.Count).ToList();
        }

        /// <summary>The most an outline turns, measured with the rim points at least 0.15 behind and ahead along it: at the
        /// round ends of drops and elsewhere.</summary>
        private static void Turns(SplatShape s, List<int> loop, ref double plain, ref string where, ref double end)
        {
            const double apart = 0.15;
            int n = loop.Count;
            double Length(int a, int b) => (s.Vertices[loop[b]] - s.Vertices[loop[a]]).Length;
            int Walk(int i, int way)
            {
                double gone = 0;
                for (int steps = 0; steps < n && gone < apart; steps++)
                {
                    int j = (i + way + n) % n;
                    gone += Length(i, j);
                    i = j;
                }
                return i;
            }
            for (int i = 0; i < n; i++)
            {
                V3 here = s.Vertices[loop[i]], u = here - s.Vertices[loop[Walk(i, -1)]], v = s.Vertices[loop[Walk(i, 1)]] - here;
                double d = Math.Atan2(v.Z, v.X) - Math.Atan2(u.Z, u.X);
                double turn = Math.Abs(Math.Atan2(Math.Sin(d), Math.Cos(d))) * 180 / Math.PI;
                if (s.Ends.Any(e => Math.Sqrt((here.X - e.X) * (here.X - e.X) + (here.Z - e.Z) * (here.Z - e.Z)) <= 1.3 * e.R))
                    end = Math.Max(end, turn);
                else if (turn > plain)
                {
                    plain = turn;
                    where = $"at ({here.X:F2}, {here.Z:F2})";
                }
            }
        }

        private static void Splats(Action<string, bool, string> check)
        {
            double least = 9, most = 0, turns = 0, ends = 0, ratio = 99;
            string worst = "";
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
                    var rims = Outlines(s, out var pieces);
                    double before = turns;
                    foreach (var rim in rims) Turns(s, rim, ref turns, ref worst, ref ends);
                    if (turns > before) worst = $"seed {seed}{(wall ? " wall" : "")} {worst}";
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
            check("N10 splat: rim points 0.55 to 2.5 from the middle", least >= 0.55 && most <= 2.5, $"{least:F2} to {most:F2}");
            check("N10 splat: the farthest rim point at least 1.5 times the nearest", ratio >= 1.5, $"least ratio {ratio:F2}");
            check("N10 splat: the outline turns at most 60 degrees", turns <= 60, $"worst {turns:F0}, {worst}");
            check("N10 splat: at the ends of drops at most 90", ends <= 90, $"worst {ends:F0}");
            check("N10 splat: one body and at most one loose drop", broken == 0, $"{broken} broken");
            check("N10 splat: every triangle but the skirt's faces up", down == 0, $"{down} face down");
            check("N10 splat: no two seeds the same", same == 0, $"{same} repeats");
            check("N10 splat: a wall one has two drips, one within 40 degrees of +x", wallBad == 0, $"{wallBad} wrong");
            check("N10 splat: one is built under 5 ms on average", ms <= 5, $"{ms:F2} ms, cell {SplatShape.Step}");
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

        private static void Puddle(Action<string, bool, string> check)
        {
            check("N20 counts: moving never, a flat road at any height",
                  !PuddleRules.Counts(true, true, true, true, 0) && PuddleRules.Counts(false, true, true, true, 30), "");
            check("N20 counts: a high roof no, a wall 1.5 m up yes, 3 m no, unknown ground off the road no",
                  !PuddleRules.Counts(false, true, false, true, 6) && PuddleRules.Counts(false, false, false, true, 1.5)
                  && !PuddleRules.Counts(false, false, false, true, 3) && !PuddleRules.Counts(false, true, false, false, 0), "");
            double body = 1.5 * SplatShape.Scale(1), small = 1.5 * SplatShape.Scale(0.5);
            check("N21 inside: the edge, 1 % out, off the plane",
                  PuddleRules.Inside(body, 0, 0, body) && !PuddleRules.Inside(body * 1.01, 0, 0, body) && PuddleRules.Inside(0, 0, 1.19, body)
                  && !PuddleRules.Inside(0, 0, 1.21, body) && small < body, $"{body:F2} {small:F2}");
            check("N22 slips: speed, the gap, seated, down",
                  PuddleRules.Slips(3.01, 9, false, false) && !PuddleRules.Slips(2.99, 9, false, false) && !PuddleRules.Slips(4, 4.9, false, false)
                  && !PuddleRules.Slips(4, 9, true, false) && !PuddleRules.Slips(4, 9, false, true), "");

            var none = new CarDose();
            var car = new CarDose();
            bool first = car.Dose(0, 100);
            bool again = car.Dose(19, 100);
            var due = new List<double>();
            for (double gone = 0; gone <= 60; gone += 0.5)
                for (int i = car.Due(100 + gone); i > 0; i--)
                {
                    due.Add(gone);
                    car.Dropped++;
                }
            check("N23 a car's dose: once in 20 s, splats at 8, 16, 24 and 32 m",
                  first && !again && none.Due(100) == 0 && none.Slick(0) == 0 && string.Join(" ", due) == "8 16 24 32", string.Join(" ", due));
            check("N23 slick: 1, a half at 5 s, 0 at 6 s", car.Slick(0) == 1 && car.Slick(4) == 1 && car.Slick(5) == 0.5 && car.Slick(6) == 0, "");

            var budget = new CarBudget();
            int took = 0;
            while (budget.Take()) took++;
            check("N24 a leak's car splats: 16", took == 16, $"{took}");

            foreach (int n in new[] { 1, 10, 24, 48 })
            {
                var (half, all) = Dries(n, 0);
                check($"N25 {n} puddles: half dry at 450 s, all at 900 to 901 s", Math.Abs(half - 0.5) <= 0.01 && all >= 899.9 && all <= 901, $"{half:F3} {all:F1}");
            }
            foreach (int n in new[] { 24, 48 })
            {
                var (_, all) = Dries(n, 16);
                check($"N25 {n} puddles and 16 car splats: dry by 1,050 s", all <= 1050, $"{all:F1}");
            }
            var nearly = new Ledger();
            nearly.Add(1, false);
            nearly.Take(1 - 1e-3, false);
            check("N25 99 % with a little left", nearly.Percent == 99, $"{nearly.Percent}");

            check("N26 next to dry: a parked one, else the farthest",
                  CleanRules.NextToDry(new[] { false, false, true }, new[] { 9.0, 20, 1 }, 3) == 2
                  && CleanRules.NextToDry(new[] { false, false, false }, new[] { 9.0, 20, 20 }, 3) == 1
                  && CleanRules.NextToDry(new bool[0], new double[0], 0) == -1, "");
            Cleaning(check);
        }

        private static void Cleaning(Action<string, bool, string> check)
        {
            foreach (var (kind, weight, wants) in new[] { (CleanKind.Mop, 1.0, 3.0), (CleanKind.Mop, 0.25, 0.75), (CleanKind.Water, 1.0, 1.5), (CleanKind.Water, 0.25, 0.375) })
            {
                double amount = 1, time = 0;
                while (amount > 1e-9) { amount -= CleanRules.Take(kind, 0.02, weight); time += 0.02; }
                check($"N30 {kind} clears weight {weight} in {wants} s", Math.Abs(time - wants) <= 0.021, $"{time:F2}");
            }

            var helped = new Ledger();
            for (int i = 0; i < 24; i++) helped.Add(1, false);
            double done = 0, next = 19;
            int left = 24;
            double dry = 0;
            while (helped.Left > 1e-6 && done < 1000)
            {
                done += 0.02;
                double take = CleanRules.Dry(0.02, helped.Laid);
                helped.Take(take, false);
                dry += take;
                if (done >= next && left > 0)
                {
                    next += 19;
                    left--;
                    helped.Took(1, Math.Min(1, helped.Left), false, 0, done);
                }
            }
            check("N31 24 puddles, a helper every 19 s: all clear at 303 s", Math.Abs(done - 303) <= 303 * 0.02, $"{done:F1}");

            var random = new Random(7);
            var ledger = new Ledger();
            double added = 0;
            var popped = new int[4];
            bool fair = true, never = true;
            for (int i = 0; i < 40; i++) { ledger.Add(1, false); added++; }
            double now = 0;
            for (int i = 0; i < 10000; i++)
            {
                now += 0.1;
                uint player = (uint)random.Next(0, 4);
                double weight = Math.Min(ledger.Left, random.NextDouble() * 0.01);
                switch (random.Next(5))
                {
                    case 0:
                        bool car = random.Next(3) == 0;
                        double mine = ledger.Share(1);
                        ledger.Took(player, weight, car, 1, now);
                        if (car && player == 1) fair &= ledger.Share(1) == mine;
                        break;
                    case 1: ledger.Take(weight, true); break;
                    case 2: ledger.Take(weight, false); break;
                    case 3:
                        if (random.Next(50) == 0) { ledger.Add(GooPlan.CarWeight, true); added += GooPlan.CarWeight; }
                        break;
                }
                for (uint p = 1; p < 4; p++)
                {
                    int n = ledger.Popup(p, now, random.Next(100) == 0);
                    never &= n >= 0;
                    popped[p] += n;
                }
            }
            double sum = ledger.Share(1) + ledger.Share(2) + ledger.Share(3) + ledger.Dried + ledger.Sea + ledger.Nobody;
            check("N32 shares, dried, sea and nobody's add up to what was taken",
                  Math.Abs(sum - (added - ledger.Left)) <= 1e-9 && ledger.Left >= 0 && fair && ledger.CarCreditUsed <= 4 + 1e-9,
                  $"{sum:F6} {added - ledger.Left:F6} {fair} {ledger.CarCreditUsed:F2}");

            bool add = never;
            for (uint p = 1; p < 4; p++)
            {
                popped[p] += ledger.Popup(p, now + 10, true);
                add &= ledger.EndText(p) == GooTexts.Cleaned(popped[p]);
            }
            var quick = new Ledger();
            for (int i = 0; i < 10; i++) quick.Add(1, false);
            quick.Took(1, 1, false, 0, 0);
            bool first = quick.Popup(1, 3, false) > 0;
            quick.Took(1, 1, false, 0, 3.1);
            bool soon = quick.Popup(1, 4, true) == 0;
            quick.Took(2, 0.001, false, 0, 3);
            check("N33 popups: 2.5 s apart, none under 1 %, adding up to the end text", add && first && soon && quick.Popup(2, 9, true) == 0, "");

            var none = new Ledger();
            none.Add(1, false);
            check("N34 end text: nobody helped, someone else did, you did",
                  none.EndText(1) == GooTexts.Dried && quick.EndText(2) == GooTexts.AllClean && quick.EndText(1).StartsWith("All clean! You cleaned"), "");

            int removed = 0;
            for (int i = 0; i < 8; i++) if (CleanRules.MayRemove((i & 1) != 0, (i & 2) != 0, (i & 4) != 0)) removed += 1 + i;
            check("N35 a mop goes only unheld, far and unseen", removed == 1, $"{removed}");

            check("N36 mop on: ground, wall and the body's edge",
                  CleanRules.MopOn(0, 0, 0.45, 1, false) && !CleanRules.MopOn(0, 0, 0.7, 1, false) && CleanRules.MopOn(0, 0, 1.0, 1, true)
                  && !CleanRules.MopOn(0, 0, 1.1, 1, true) && CleanRules.MopOn(1.29, 0, 0.45, 1, false) && !CleanRules.MopOn(1.31, 0, 0.45, 1, false), "");
        }

        // Drying alone, puddle by puddle, with car splats coming in at 100 s: how far at 450 s, and when it is done.
        private static (double Half, double All) Dries(int puddles, int cars)
        {
            var ledger = new Ledger();
            for (int i = 0; i < puddles; i++) ledger.Add(1, false);
            double half = 0, current = 0, time = 0;
            bool added = false;
            while (ledger.Left > 1e-6 && time < 3000)
            {
                time += 0.02;
                if (!added && cars > 0 && time >= 100)
                {
                    added = true;
                    for (int i = 0; i < cars; i++) ledger.Add(GooPlan.CarWeight, true);
                }
                double take = CleanRules.Dry(0.02, ledger.Laid);
                ledger.Take(take, false);
                if (half == 0 && time >= 450) half = ledger.Progress;
                current += take;
            }
            return (half, time);
        }

        private static V3 Unit(V3 v) => v.Length > 0 ? v * (1 / v.Length) : v;
    }
}
