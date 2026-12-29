using System;
using System.Collections.Generic;

namespace Disasters.Goo
{
    /// <summary>One splat's mesh, from a seed: a body and lobes melted together as a signed distance field, inside where it
    /// is below 0 (scratch/disasters/nuclear/splat_proto.py). Unit size: the body is about 1 across its radius, x points the
    /// way the blob flew, y is up off the surface, heights in units of the dome's height. No Unity types.</summary>
    internal sealed class SplatShape
    {
        /// <summary>The grid it is cut from: half its width and its cell.</summary>
        internal const double Half = 2.4, Step = 0.09;
        private const double Edge = 0.30;

        internal readonly List<V3> Vertices = new List<V3>(1100);
        internal readonly List<int> Triangles = new List<int>(5400);
        /// <summary>X is 0 well inside and 1 at the rim.</summary>
        internal readonly List<Point2> Uv = new List<Point2>(1100);
        /// <summary>Which way each drip points, radians from +x.</summary>
        internal readonly List<double> Drips = new List<double>(2);
        /// <summary>The round ends: each drip's drop and the loose drop's two.</summary>
        internal readonly List<(double X, double Z, double R)> Ends = new List<(double X, double Z, double R)>(4);
        internal int Arms;
        internal bool Loose;

        /// <summary>A circle, or an arm whose radius goes from one end to the other.</summary>
        private struct Cone
        {
            internal double Ax, Az, Bx, Bz, Ra, Rb;

            internal double At(double x, double z)
            {
                double dx = Bx - Ax, dz = Bz - Az;
                double t = Math.Max(0, Math.Min(1, ((x - Ax) * dx + (z - Az) * dz) / (dx * dx + dz * dz)));
                double ex = x - Ax - t * dx, ez = z - Az - t * dz;
                return Math.Sqrt(ex * ex + ez * ez) - (Ra + (Rb - Ra) * t);
            }
        }

        private struct Lobe
        {
            internal Cone Arm, Drop;
            internal bool Drip;
        }

        private Lobe[] _lobes;
        private double _ax, _az, _aq, _bx, _bz, _bq;

        internal static uint Seed(uint plan, int blob) => plan ^ 0x51a7u ^ unchecked((uint)blob * 2654435761u);

        internal static double Scale(double amount) => 0.4 + 0.6 * amount;
        internal static double Flat(double amount) => 0.5 + 0.5 * amount;
        internal static double Sink(double amount) => 0.8 * (1 - amount);
        internal static double Height(double radius) => 0.10 + 0.03 * radius;

        internal static SplatShape Build(uint seed, bool wall)
        {
            var s = new SplatShape();
            s.Lay(new Rng(seed), wall);
            s.Cut();
            return s;
        }

        private static Cone Arm(double ax, double az, double bx, double bz, double ra, double rb) =>
            new Cone { Ax = ax, Az = az, Bx = bx, Bz = bz, Ra = ra, Rb = rb };

        private static double Smin(double a, double b, double k)
        {
            double h = Math.Max(k - Math.Abs(a - b), 0) / k;
            return Math.Min(a, b) - h * h * k * 0.25;
        }

        private static int Pick(Rng rng, int count) => (int)(rng.Next01() * count);

        private void Lay(Rng rng, bool wall)
        {
            int n = Arms = 5 + new[] { 0, 0, 1, 1, 1, 2 }[Pick(rng, 6)];
            double turn = rng.Range(0, 2 * Math.PI);
            // Uneven gaps: every lobe takes its own share of the circle.
            var w = new double[n];
            double all = 0, before = 0;
            for (int i = 0; i < n; i++) all += w[i] = rng.Range(0.65, 1.35);
            var angle = new double[n];
            for (int i = 0; i < n; i++)
            {
                angle[i] = turn + (before + w[i] / 2) / all * 2 * Math.PI;
                before += w[i];
            }
            int first = Pick(rng, n);
            bool two = rng.Next01() < 0.4 || wall;
            int second = two ? (first + 2 + Pick(rng, 2)) % n : first;
            if (wall)
            {
                // Turned so that the first drip hangs down the wall; its own sway of 0.22 keeps it within 40 degrees.
                double by = rng.Range(-0.45, 0.45) - angle[first];
                for (int i = 0; i < n; i++) angle[i] += by;
            }
            _lobes = new Lobe[n];
            for (int i = 0; i < n; i++)
            {
                double a = angle[i], share = w[i] / all * n, c = Math.Cos(a), s = Math.Sin(a), f = 1 + 0.15 * c;
                if (i == first || i == second)
                {
                    // A drip: wide root, thin neck, fat drop.
                    double far = rng.Range(1.5, 1.95) * f, b = a + rng.Range(-0.22, 0.22), c2 = Math.Cos(b), s2 = Math.Sin(b),
                        q = rng.Range(0.15, 0.21);
                    _lobes[i] = new Lobe
                    {
                        Drip = true,
                        Arm = Arm(0.45 * c, 0.45 * s, (far - 0.1) * c2, (far - 0.1) * s2, 0.36, 0.055),
                        Drop = Arm((far - 0.2) * c2, (far - 0.2) * s2, far * c2, far * s2, 0.06, q),
                    };
                    Drips.Add(Math.Atan2(s2, c2));
                    Ends.Add((far * c2, far * s2, q));
                }
                else
                {
                    // A fat round lobe, some hardly out, some far.
                    double r = rng.Range(0.19, 0.33) * Math.Min(1.2, share), d = rng.Range(0.84, 1.18) * f;
                    _lobes[i] = new Lobe { Arm = Arm(0.45 * c, 0.45 * s, d * c, d * s, r * 1.05, r) };
                }
            }
            if (rng.Next01() < 0.35)
            {
                // A loose drop off a bay.
                Loose = true;
                int k = Pick(rng, n);
                double a = (angle[k] + angle[(k + 1) % n] + (k == n - 1 ? 2 * Math.PI : 0)) / 2;
                double r = rng.Range(1.3, 1.5), q = rng.Range(0.14, 0.19);
                _ax = r * Math.Cos(a);
                _az = r * Math.Sin(a);
                _aq = q;
                _bx = (r + 0.12) * Math.Cos(a + 0.13);
                _bz = (r + 0.12) * Math.Sin(a + 0.13);
                _bq = q * 0.8;
                Ends.Add((_ax, _az, _aq));
                Ends.Add((_bx, _bz, _bq));
            }
        }

        /// <summary>The signed distance to the outline.</summary>
        private double D(double x, double z)
        {
            double bx = x / 1.08, bz = z / 0.95;
            double d = Math.Sqrt(bx * bx + bz * bz) - 0.70;
            foreach (var lobe in _lobes)
                d = lobe.Drip ? Smin(d, Smin(lobe.Arm.At(x, z), lobe.Drop.At(x, z), 0.10), 0.36) : Smin(d, lobe.Arm.At(x, z), 0.42);
            if (Loose)
            {
                double one = Math.Sqrt((x - _ax) * (x - _ax) + (z - _az) * (z - _az)) - _aq;
                double two = Math.Sqrt((x - _bx) * (x - _bx) + (z - _bz) * (z - _bz)) - _bq;
                d = Math.Min(d, Smin(one, two, 0.12));
            }
            return d;
        }

        // Marching squares: whole cells inside, cut cells with vertices where the outline crosses their edges.
        private void Cut()
        {
            int cells = (int)Math.Ceiling(2 * Half / Step), side = cells + 1;
            var d = new double[side * side];
            for (int j = 0; j < side; j++)
                for (int i = 0; i < side; i++)
                    d[j * side + i] = D(-Half + i * Step, -Half + j * Step);
            var corners = new int[side * side];
            var across = new int[side * side];
            var along = new int[side * side];
            for (int i = 0; i < side * side; i++) corners[i] = across[i] = along[i] = -1;
            // Where each moved crossing lay before its Newton step.
            var linear = new Dictionary<int, (double X, double Z)>();

            int Add(double x, double z, double in_)
            {
                double t = Math.Max(0, Math.Min(1, -in_ / Edge));
                Vertices.Add(new V3(x, Math.Sqrt(1 - (1 - t) * (1 - t)), z));
                Uv.Add(new Point2(1 - t, 0));
                return Vertices.Count - 1;
            }

            int Corner(int i, int j)
            {
                int at = j * side + i;
                if (corners[at] < 0) corners[at] = Add(-Half + i * Step, -Half + j * Step, d[at]);
                return corners[at];
            }

            // The crossing between two neighbouring corners, one of them inside.
            int Crossing(int i, int j, int i2, int j2)
            {
                var kept = i == i2 ? along : across;
                int at = Math.Min(j, j2) * side + Math.Min(i, i2);
                if (kept[at] >= 0) return kept[at];
                double a = d[j * side + i], b = d[j2 * side + i2], t = a / (a - b);
                double x = -Half + (i + (i2 - i) * t) * Step, z = -Half + (j + (j2 - j) * t) * Step;
                double fromX = x, fromZ = z;
                // One Newton step along the gradient.
                const double h = 1e-4;
                double here = D(x, z), gx = (D(x + h, z) - D(x - h, z)) / (2 * h), gz = (D(x, z + h) - D(x, z - h)) / (2 * h);
                double g = gx * gx + gz * gz;
                if (g > 0.01)
                {
                    x -= here * gx / g;
                    z -= here * gz / g;
                }
                kept[at] = Add(x, z, 0);
                linear[kept[at]] = (fromX, fromZ);
                return kept[at];
            }

            // Round a cell so that its triangles face up.
            var roundI = new[] { 0, 0, 1, 1 };
            var roundJ = new[] { 0, 1, 1, 0 };
            var polygon = new List<int>(8);
            var inside = new bool[4];
            for (int j = 0; j < cells; j++)
                for (int i = 0; i < cells; i++)
                {
                    for (int k = 0; k < 4; k++) inside[k] = d[(j + roundJ[k]) * side + i + roundI[k]] < 0;
                    if (!inside[0] && !inside[1] && !inside[2] && !inside[3]) continue;
                    // Two opposite corners in: the middle says whether they are one piece.
                    bool apart = inside[0] == inside[2] && inside[1] == inside[3] && inside[0] != inside[1]
                        && D(-Half + (i + 0.5) * Step, -Half + (j + 0.5) * Step) >= 0;
                    polygon.Clear();
                    for (int k = 0; k < 4; k++)
                    {
                        int next = (k + 1) % 4, last = (k + 3) % 4;
                        if (apart)
                        {
                            if (inside[k])
                                Triangle(Crossing(i + roundI[k], j + roundJ[k], i + roundI[last], j + roundJ[last]),
                                         Corner(i + roundI[k], j + roundJ[k]),
                                         Crossing(i + roundI[k], j + roundJ[k], i + roundI[next], j + roundJ[next]));
                            continue;
                        }
                        if (inside[k]) polygon.Add(Corner(i + roundI[k], j + roundJ[k]));
                        if (inside[k] != inside[next])
                            polygon.Add(Crossing(i + roundI[k], j + roundJ[k], i + roundI[next], j + roundJ[next]));
                    }
                    for (int k = 2; k < polygon.Count; k++) Triangle(polygon[0], polygon[k - 1], polygon[k]);
                }
            Unfold(linear);
            Soften();
            Skirt();
        }

        private void Triangle(int a, int b, int c)
        {
            Triangles.Add(a);
            Triangles.Add(b);
            Triangles.Add(c);
        }

        // Near a corner the Newton step can carry a crossing past it and turn a sliver over: that one goes back.
        private void Unfold(Dictionary<int, (double X, double Z)> linear)
        {
            bool again = true;
            while (again)
            {
                again = false;
                for (int i = 0; i < Triangles.Count; i += 3)
                {
                    V3 a = Vertices[Triangles[i]], b = Vertices[Triangles[i + 1]], c = Vertices[Triangles[i + 2]];
                    if ((b.Z - a.Z) * (c.X - a.X) - (b.X - a.X) * (c.Z - a.Z) >= -1e-9) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int at = Triangles[i + k];
                        if (!linear.TryGetValue(at, out var was)) continue;
                        Vertices[at] = new V3(was.X, Vertices[at].Y, was.Z);
                        linear.Remove(at);
                        again = true;
                    }
                }
            }
        }

        // Each inside vertex to the mean of itself and its neighbours, three times; the rim stays on the surface.
        private void Soften()
        {
            var near = new List<int>[Vertices.Count];
            for (int i = 0; i < near.Length; i++) near[i] = new List<int>(8);
            void Join(int a, int b)
            {
                if (near[a].Contains(b)) return;
                near[a].Add(b);
                near[b].Add(a);
            }
            for (int i = 0; i < Triangles.Count; i += 3)
            {
                Join(Triangles[i], Triangles[i + 1]);
                Join(Triangles[i + 1], Triangles[i + 2]);
                Join(Triangles[i + 2], Triangles[i]);
            }
            var high = new double[Vertices.Count];
            for (int pass = 0; pass < 3; pass++)
            {
                for (int i = 0; i < high.Length; i++)
                {
                    double sum = Vertices[i].Y;
                    foreach (var j in near[i]) sum += Vertices[j].Y;
                    high[i] = Vertices[i].Y > 0 ? sum / (near[i].Count + 1) : 0;
                }
                for (int i = 0; i < high.Length; i++)
                {
                    var v = Vertices[i];
                    v.Y = high[i];
                    Vertices[i] = v;
                }
            }
        }

        // Every edge with a triangle on one side only goes down into the surface, so nothing gapes on uneven ground.
        private void Skirt()
        {
            var edges = new HashSet<long>();
            long Key(int a, int b) => (long)a << 32 | (uint)b;
            for (int i = 0; i < Triangles.Count; i += 3)
                for (int k = 0; k < 3; k++)
                    edges.Add(Key(Triangles[i + k], Triangles[i + (k + 1) % 3]));
            var below = new int[Vertices.Count];
            int Below(int a)
            {
                if (below[a] > 0) return below[a];
                var v = Vertices[a];
                Vertices.Add(new V3(v.X, -1.5, v.Z));
                Uv.Add(new Point2(1, 0));
                return below[a] = Vertices.Count - 1;
            }
            int top = Triangles.Count;
            for (int i = 0; i < top; i += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = Triangles[i + k], b = Triangles[i + (k + 1) % 3];
                    if (edges.Contains(Key(b, a))) continue;
                    int under = Below(b);
                    Triangle(under, b, a);
                    Triangle(under, a, Below(a));
                }
        }
    }
}
