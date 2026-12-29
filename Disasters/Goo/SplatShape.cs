using System;
using System.Collections.Generic;

namespace Disasters.Goo
{
    /// <summary>One splat's mesh, from a seed. Unit size: the body's bays are at radius 1, x points the way the blob
    /// flew, y is up off the surface, heights in units of the dome's height. No Unity types.</summary>
    internal sealed class SplatShape
    {
        internal const int Rim = 128, Stations = 14, Sides = 12;
        private const int NeckStations = 7;

        internal readonly List<V3> Vertices = new List<V3>(690);
        internal readonly List<int> Triangles = new List<int>(3600);
        /// <summary>X is 0 at the middle and 1 at the rim.</summary>
        internal readonly List<Point2> Uv = new List<Point2>(690);
        /// <summary>The outline's radius at each of the rim's equal angles.</summary>
        internal readonly double[] Outline = new double[Rim];
        /// <summary>Which way each drip points, radians from +x.</summary>
        internal readonly List<double> Drips = new List<double>(2);
        /// <summary>The first and last triangle index of the body's skirt, which faces sideways.</summary>
        internal int SkirtFrom, SkirtTo;
        internal int Arms;
        internal bool Loose;

        private double[] _a, _len, _w;
        private double _p1, _p2;

        internal static uint Seed(uint plan, int blob) => plan ^ 0x51a7u ^ unchecked((uint)blob * 2654435761u);

        internal static double Scale(double amount) => 0.4 + 0.6 * amount;
        internal static double Flat(double amount) => 0.5 + 0.5 * amount;
        internal static double Sink(double amount) => 0.8 * (1 - amount);
        internal static double Height(double radius) => 0.10 + 0.03 * radius;

        internal static SplatShape Build(uint seed, bool wall)
        {
            var rng = new Rng(seed);
            var s = new SplatShape();
            s.Lay(rng);
            s.Body();
            s.AddDrips(rng, wall);
            s.AddLoose(rng);
            return s;
        }

        private void Lay(Rng rng)
        {
            _p1 = rng.Range(0, 2 * Math.PI);
            _p2 = rng.Range(0, 2 * Math.PI);
            int n = Arms = 5 + (int)(rng.Next01() * 4);
            double turn = rng.Range(0, 2 * Math.PI);
            _a = new double[n];
            _len = new double[n];
            _w = new double[n];
            for (int i = 0; i < n; i++)
            {
                _a[i] = Wrap((i + rng.Range(-0.3, 0.3)) * 2 * Math.PI / n + turn);
                _len[i] = rng.Range(0.30, 0.75) * (1 + 0.35 * Math.Cos(_a[i]));
                _w[i] = rng.Range(0.5, 0.8) * Math.PI / n;
            }
            for (int k = 0; k < Rim; k++) Outline[k] = Radius(k * 2 * Math.PI / Rim);
        }

        private static double Wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));

        private double Radius(double a)
        {
            double r = 0.9 + 0.07 * Math.Sin(a + _p1) + 0.05 * Math.Sin(2 * a + _p2);
            for (int i = 0; i < _a.Length; i++)
            {
                double x = Wrap(a - _a[i]) / _w[i];
                if (Math.Abs(x) >= 1) continue;
                double c = Math.Cos(Math.PI * x / 2);
                r += _len[i] * c * c;
            }
            return r;
        }

        private int Vertex(double x, double y, double z, double u)
        {
            Vertices.Add(new V3(x, y, z));
            Uv.Add(new Point2(u, 0));
            return Vertices.Count - 1;
        }

        private void Triangle(int a, int b, int c)
        {
            Triangles.Add(a);
            Triangles.Add(b);
            Triangles.Add(c);
        }

        /// <summary>Two rings of equal count, the outer one first; clockwise from above, so it faces up and out.</summary>
        private void Band(int outer, int inner, int count)
        {
            for (int k = 0; k < count; k++)
            {
                int next = (k + 1) % count;
                Triangle(outer + k, inner + k, inner + next);
                Triangle(outer + k, inner + next, outer + next);
            }
        }

        private void Body()
        {
            int skirt = Ring(1, -1.5, 1), rim = Ring(1, 0, 1), shoulder = Ring(0.9, 0.7, 0.9), inner = Ring(0.6, 1, 0.6);
            int centre = Vertex(0, 1, 0, 0);
            SkirtFrom = Triangles.Count;
            Band(skirt, rim, Rim);
            SkirtTo = Triangles.Count;
            Band(rim, shoulder, Rim);
            Band(shoulder, inner, Rim);
            for (int k = 0; k < Rim; k++) Triangle(centre, inner + (k + 1) % Rim, inner + k);
        }

        private int Ring(double share, double y, double u)
        {
            int first = Vertices.Count;
            for (int k = 0; k < Rim; k++)
            {
                double a = k * 2 * Math.PI / Rim;
                Vertex(Outline[k] * share * Math.Cos(a), y, Outline[k] * share * Math.Sin(a), u);
            }
            return first;
        }

        private void AddDrips(Rng rng, bool wall)
        {
            double u = rng.Next01();
            int count = wall ? 2 : u < 0.15 ? 0 : u < 0.75 ? 1 : 2;
            if (count == 0) return;
            var byAhead = new List<double>(_a);
            byAhead.Sort((x, y) => Math.Abs(x).CompareTo(Math.Abs(y)));
            var taken = new List<double> { byAhead[0] };
            if (count == 2)
                for (int i = 1; i < byAhead.Count; i++)
                    if (Math.Abs(Wrap(byAhead[i] - taken[0])) >= Math.PI / 3)
                    {
                        taken.Add(byAhead[i]);
                        break;
                    }
            double most = 40 * Math.PI / 180;
            foreach (var arm in taken)
            {
                // On a wall they hang down, whichever way their arms point.
                double a = wall ? Math.Max(-most, Math.Min(most, arm)) : arm;
                Drips.Add(a);
                Drip(rng, a);
            }
        }

        private void Drip(Rng rng, double a)
        {
            double tip = rng.Range(1.9, 2.5), bend = rng.Range(-0.15, 0.15), neck = rng.Range(0.05, 0.08),
                drop = rng.Range(0.13, 0.20);
            const double root = 0.8, k = 0.04;
            double middle = tip - drop, narrow = root + 0.65 * (tip - root), mouth = middle - drop;
            double ax = Math.Cos(a), az = Math.Sin(a);
            int first = Vertices.Count;
            for (int i = 0; i < Stations; i++)
            {
                // Half the stations along the neck, the others round the drop, closer together towards its ends.
                double s = i < NeckStations
                    ? root + (mouth - root) * i / NeckStations
                    : middle - drop * Math.Cos(Math.PI * (i - NeckStations) / (Stations - 1 - NeckStations));
                double t = (s - root) / (tip - root);
                double line = s <= middle ? 0.20 + (neck - 0.20) * Math.Min(1, (s - root) / (narrow - root)) : 0;
                double from = s - middle;
                double round = Math.Sqrt(Math.Max(0, drop * drop - from * from));
                double h = Math.Max(k - Math.Abs(line - round), 0) / k;
                double half = i == Stations - 1 ? 0 : Math.Max(line, round) + h * h * k / 4;
                double side = bend * Math.Sin(Math.PI * t);
                double x = ax * s - az * side, z = az * s + ax * side;
                double top = half > 0 ? 0.7 : 0;
                Vertex(x + az * half, -1.5, z - ax * half, 1);
                Vertex(x + az * half, 0, z - ax * half, 1);
                Vertex(x, top, z, 0.9);
                Vertex(x - az * half, 0, z + ax * half, 1);
                Vertex(x - az * half, -1.5, z + ax * half, 1);
            }
            for (int i = 0; i < Stations - 1; i++)
                for (int j = 0; j < 4; j++)
                {
                    int here = first + i * 5 + j, on = here + 5;
                    Triangle(here, here + 1, on + 1);
                    Triangle(here, on + 1, on);
                }
        }

        private void AddLoose(Rng rng)
        {
            if (rng.Next01() >= 1.0 / 3) return;
            Loose = true;
            var sorted = new int[_a.Length];
            for (int i = 0; i < sorted.Length; i++) sorted[i] = i;
            Array.Sort(sorted, (x, y) => _a[x].CompareTo(_a[y]));
            double widest = double.NegativeInfinity, at = 0;
            for (int i = 0; i < sorted.Length; i++)
            {
                int one = sorted[i], two = sorted[(i + 1) % sorted.Length];
                double apart = _a[two] - _a[one];
                if (apart <= 0) apart += 2 * Math.PI;
                double gap = apart - _w[one] - _w[two];
                if (gap <= widest) continue;
                widest = gap;
                at = _a[one] + _w[one] + gap / 2;
            }
            double away = Radius(at) + rng.Range(0.25, 0.45), size = rng.Range(0.12, 0.22);
            double ax = Math.Cos(at), az = Math.Sin(at);
            int Around(double share, double y, double u)
            {
                int first = Vertices.Count;
                for (int j = 0; j < Sides; j++)
                {
                    double t = j * 2 * Math.PI / Sides;
                    double along = 1.3 * size * share * Math.Cos(t), across = size * share * Math.Sin(t);
                    Vertex(ax * (away + along) - az * across, y, az * (away + along) + ax * across, u);
                }
                return first;
            }
            int skirt = Around(1, -1.5, 1), rim = Around(1, 0, 1), inner = Around(0.6, 0.6, 0.6);
            int centre = Vertex(ax * away, 0.8, az * away, 0);
            Band(skirt, rim, Sides);
            Band(rim, inner, Sides);
            for (int j = 0; j < Sides; j++) Triangle(centre, inner + (j + 1) % Sides, inner + j);
        }
    }
}
