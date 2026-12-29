using System;
using Disasters;
using Disasters.Goo;

namespace DisastersTests
{
    /// <summary>The cover's rules (plan-goo-9 1.10, offline).</summary>
    internal static class CoverTests
    {
        private static readonly uint[] Seeds = { 1, 77, 4242 };

        internal static void Run(Action<string, bool, string> check)
        {
            Shares(check);
            Uniform(check);
            ByDistance(check);
            Deep(check);
            Levels(check);
            Seeded(check);
            Continuous(check);
            Far(check);
            Sites();
        }

        private static void Shares(Action<string, bool, string> check)
        {
            var normal = new CoverRules(1, GooSize.Normal);
            var small = new CoverRules(1, GooSize.Small);
            var big = new CoverRules(1, GooSize.Big);
            // The curve's ends and the bank area, as shares of sites (the drawn amounts are the self-test's).
            double[] at = { 0, 460, 5000 }, want = { 0.84, 0.42, 0.20 };
            int wrong = 0, rising = 0, steps = 0;
            for (int i = 0; i < at.Length; i++)
                if (Math.Abs(normal.Share(at[i]) - want[i]) > 0.03 || Math.Abs(small.Share(at[i]) - 0.8 * normal.Share(at[i])) > 1e-9
                    || Math.Abs(big.Share(at[i]) - Math.Min(0.99, 1.12 * normal.Share(at[i]))) > 1e-9) wrong++;
            double last = 1;
            for (double d = 0; d <= 3000; d += 10)
            {
                if (normal.Share(d) > last + 1e-12) rising++;
                last = normal.Share(d);
                // No step: 6 points of sites in 50 m at most (0.84 to 0.42 in 460 m is 4.6 a 50 m by itself; drawn it is about half).
                if (normal.Share(d) - normal.Share(d + 50) > 0.06) steps++;
            }
            check("C1 the cover's share by distance and size", wrong == 0 && rising == 0 && steps == 0,
                  $"{wrong} of 3 wrong, rises {rising} times, {steps} steps over 6 points in 50 m, {normal.Share(0):F2} / {normal.Share(150):F2} / {normal.Share(300):F2} / {normal.Share(460):F2} / {normal.Share(1000):F2} / {normal.Share(5000):F2} at 0 / 150 / 300 / 460 / 1000 / 5000 m");
        }

        private static void Uniform(Action<string, bool, string> check)
        {
            double worst = 0;
            foreach (uint seed in Seeds)
            {
                var rules = new CoverRules(seed, GooSize.Normal);
                var under = new int[4];
                double[] s = { 0.2, 0.45, 0.8, 0.95 };
                int all = 0;
                for (double x = -200; x < 200; x += 2)
                    for (double z = -200; z < 200; z += 2)
                    {
                        double noise = rules.Noise(GooPlan.PlantX + x, GooPlan.PlantZ + z);
                        all++;
                        for (int k = 0; k < 4; k++)
                            if (noise < s[k]) under[k]++;
                    }
                for (int k = 0; k < 4; k++) worst = Math.Max(worst, Math.Abs((double)under[k] / all - s[k]));
            }
            check("C2 the cover's noise is uniform", worst <= 0.03, $"worst {worst:F3} off");
        }

        private static void ByDistance(Action<string, bool, string> check)
        {
            var said = "";
            bool ok = true;
            foreach (uint seed in Seeds)
            {
                var rules = new CoverRules(seed, GooSize.Normal);
                foreach (var ring in new[] { new[] { 0.0, 100 }, new[] { 250.0, 350 }, new[] { 950.0, 1050 } })
                {
                    int all = 0, green = 0;
                    double want = 0;
                    double step = ring[1] < 200 ? 1.5 : 4;
                    for (double x = -ring[1]; x <= ring[1]; x += step)
                        for (double z = -ring[1]; z <= ring[1]; z += step)
                        {
                            double d = Math.Sqrt(x * x + z * z);
                            if (d < ring[0] || d > ring[1]) continue;
                            all++;
                            want += rules.Share(d);
                            if (rules.Field(GooPlan.PlantX + x, GooPlan.PlantZ + z, 1) >= 0.5) green++;
                        }
                    double got = (double)green / all;
                    want /= all;
                    // A ring of 100 m holds few of the 24 m blobs: near half green it is a tenth off by chance.
                    ok &= Math.Abs(got - want) <= (ring[1] < 200 ? 0.10 : 0.05);
                    said += $" {seed}/{ring[0]:F0}: {got:F3} for {want:F3};";
                }
            }
            check("C3 the ground is as green as the table says", ok, said);
        }

        private static void Deep(Action<string, bool, string> check)
        {
            bool ok = true;
            int bare = 0;
            var said = "";
            foreach (uint seed in Seeds)
            {
                var rules = new CoverRules(seed, GooSize.Normal);
                int covered = 0, deep = 0;
                for (double x = -150; x <= 150; x += 1)
                    for (double z = -150; z <= 150; z += 1)
                    {
                        double wx = GooPlan.PlantX + x, wz = GooPlan.PlantZ + z;
                        bool slips = rules.Deep(wx, wz, 1);
                        if (rules.Field(wx, wz, 1) < 0.5)
                        {
                            if (slips) bare++;
                            continue;
                        }
                        covered++;
                        if (slips) deep++;
                    }
                double share = (double)deep / covered;
                ok &= share >= 0.2 && share <= 0.3;
                said += $" {seed}: {share:F3};";
            }
            check("C4 a quarter of the cover slips, none of the bare", ok && bare == 0, $"{said} {bare} bare slip");
        }

        private static void Levels(Action<string, bool, string> check)
        {
            double arrive = CoverRules.Arrive(400);
            bool grows = arrive == 10 && CoverRules.Level(9.9, 400, 1) == 0 && CoverRules.Level(20, 400, 1) == 0.5
                         && CoverRules.Level(30, 400, 1) == 1 && CoverRules.Level(1000, 2500, 1) == 1;
            double half = CoverRules.Level(100, 0, 0.5);
            bool falls = Math.Abs(half - Math.Pow(0.5, 0.7)) < 1e-9 && CoverRules.Level(100, 0, 0) == 0 && CoverRules.Level(100, 0, 0.2) < half;
            var seen = new bool[20];
            for (double l = 0; l <= 1; l += 0.001) seen[CoverRules.Step(l)] = true;
            int steps = 0;
            foreach (bool one in seen) if (one) steps++;
            check("C5 the cover arrives, then leaves with the bar", grows && falls && steps == 9,
                  $"grows {grows}, falls {falls} ({half:F2} at half), {steps} steps");
        }

        private static void Seeded(Action<string, bool, string> check)
        {
            CoverRules one = new CoverRules(9, GooSize.Normal), same = new CoverRules(9, GooSize.Normal), other = new CoverRules(10, GooSize.Normal);
            int off = 0, differs = 0, all = 0;
            for (double x = 0; x < 200; x += 3)
                for (double z = 0; z < 200; z += 3)
                {
                    all++;
                    if (one.Field(x, z, 1) != same.Field(x, z, 1)) off++;
                    if (Math.Abs(one.Noise(x, z) - other.Noise(x, z)) > 0.05) differs++;
                }
            check("C6 the cover comes from the seed", off == 0 && differs > 0.3 * all, $"{off} differ on one seed, {differs} of {all} on another");
        }

        private static void Continuous(Action<string, bool, string> check)
        {
            double worst = 0;
            foreach (uint seed in Seeds)
            {
                var rules = new CoverRules(seed, GooSize.Normal);
                foreach (double level in new[] { 0.125, 0.5, 1 })
                {
                    var rng = new Rng(seed);
                    for (int i = 0; i < 100000; i++)
                    {
                        double x = GooPlan.PlantX + rng.Range(-300, 300), z = GooPlan.PlantZ + rng.Range(-300, 300), a = rng.Range(0, 2 * Math.PI);
                        worst = Math.Max(worst, Math.Abs(rules.Field(x, z, level) - rules.Field(x + 0.01 * Math.Cos(a), z + 0.01 * Math.Sin(a), level)));
                    }
                }
            }
            check("C7 the cover's field has no steps", worst <= 0.02, $"worst {worst:F4} over 0.01 m");
        }

        private static void Far(Action<string, bool, string> check)
        {
            var f = new double[CoverRules.FarSide * CoverRules.FarSide];
            var high = new double[f.Length];
            var points = new float[3 * CoverRules.FarMostVertices];
            var uv = new float[CoverRules.FarMostVertices];
            var triangles = new int[3 * CoverRules.FarMostVertices];
            int vertices, indices;
            for (int i = 0; i < f.Length; i++) { f[i] = 1; high[i] = 10; }
            CoverRules.CutFar(f, high, null, points, uv, triangles, out vertices, out indices);
            int down = 0, out_ = 0;
            for (int t = 0; t < indices; t += 3)
            {
                if (triangles[t] >= vertices || triangles[t + 1] >= vertices || triangles[t + 2] >= vertices) { out_++; continue; }
                int a = 3 * triangles[t], b = 3 * triangles[t + 1], c = 3 * triangles[t + 2];
                double up = (points[b + 2] - points[a + 2]) * (points[c] - points[a]) - (points[b] - points[a]) * (points[c + 2] - points[a + 2]);
                if (up <= 0) down++;
            }
            int all = indices / 3;
            var skip = new bool[256];
            for (int i = 0; i < 256; i++) skip[i] = true;
            CoverRules.CutFar(f, high, skip, points, uv, triangles, out vertices, out int skipped);
            Array.Clear(f, 0, f.Length);
            CoverRules.CutFar(f, high, null, points, uv, triangles, out vertices, out int none);
            f[0] = 1.5;
            CoverRules.CutFar(f, high, null, points, uv, triangles, out vertices, out int one);
            // The crossings lie (0.5 - 1.5) / (0 - 1.5) of the way from the corner that is in.
            float cross = 8f * 2 / 3;
            bool placed = vertices == 3 && Near(points, 0, 0, 0) && Near(points, 1, 0, cross) && Near(points, 2, cross, 0)
                          && Math.Abs(points[1] - 10.3f) < 1e-4;
            high[1] = double.NaN;
            CoverRules.CutFar(f, high, null, points, uv, triangles, out vertices, out int missing);
            high[1] = 17.5;
            CoverRules.CutFar(f, high, null, points, uv, triangles, out vertices, out int spread);
            check("C8 the far layer's cut",
                  all == 512 && down == 0 && out_ == 0 && skipped == 0 && none == 0 && one == 3 && placed && missing == 0 && spread == 0,
                  $"{all} all in ({down} facing down, {out_} out of range), {skipped} skipped, {none} none, {one / 3} one corner " +
                  $"(placed {placed}), {missing} missing, {spread} too steep");
        }

        private static bool Near(float[] points, int vertex, double x, double z) =>
            Math.Abs(points[3 * vertex] - x) < 1e-4 && Math.Abs(points[3 * vertex + 2] - z) < 1e-4;

        // For the plan's assumption on the city centre.
        private static void Sites()
        {
            var said = "goo cover, metres from the plant:";
            foreach (var site in SirenPlan.Sites) said += $" {site.Name} {CoverRules.Distance(site.X, site.Z):F0};";
            Console.WriteLine(said);
        }
    }
}
