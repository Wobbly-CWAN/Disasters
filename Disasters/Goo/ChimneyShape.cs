using System;
using System.Collections.Generic;

namespace Disasters.Goo
{
    /// <summary>The skin over each chimney and how it moves while the leak is clogged: a lathe shape that is never smaller
    /// than the game's own chimney, so that one stays where it is, hidden inside. From the plan alone. No Unity types.</summary>
    internal static class ChimneyShape
    {
        internal enum Kind { Tower, Tall, Thin }

        /// <summary>A band of the profile: height and radius at both ends, in the object's own frame, and its swatch.</summary>
        internal struct Band
        {
            internal double Y0, R0, Y1, R1, U, V;
            internal bool SmoothBelow, SmoothAbove;
        }

        internal sealed class Profile
        {
            internal int Sides;
            internal double Pad, Step, Foot, Top;
            internal Band[] Bands;
            internal Row[] Rows;

            /// <summary>The original's outside radius at this height: the smaller one right at a step, the foot's below and
            /// the top's above. The flat bands and the lip are no part of it.</summary>
            internal double RadiusAt(double y)
            {
                double least = double.PositiveInfinity, top = Bands[0].R0;
                for (int i = 0; i < Bands.Length - 1; i++)
                {
                    var b = Bands[i];
                    if (b.Y0 == b.Y1) continue;
                    top = b.R1;
                    if (y >= b.Y0 && y <= b.Y1) least = Math.Min(least, b.R0 + (b.R1 - b.R0) * (y - b.Y0) / (b.Y1 - b.Y0));
                }
                return !double.IsPositiveInfinity(least) ? least : y < Foot ? Bands[0].R0 : top;
            }
        }

        /// <summary>One ring of the skin at rest.</summary>
        internal struct Row
        {
            internal double Y, R, Nr, Ny, U, V;
            /// <summary>The rim's inner end and the lip, inside the bore; and whether the next ring is joined to this one.</summary>
            internal bool Inner, Joins;
        }

        internal struct Pose
        {
            internal double Stretch, Flare, SwayX, SwayZ;
            internal double[] BulgeAt, BulgeSize;
            internal int Bulges;
            internal double Swell;
        }

        internal const int MostBulges = 8;
        private const double MostSum = 1.6, MostStretch = 0.20, RimLift = 0.15, RimBand = 0.1;

        private static readonly Profile Tower = Made(32, 0.35, 2.5, new[]
        {
            B(1.15, 27.53, 30.25, 20.27, 0.303, 0.493, above: true),
            B(30.25, 20.27, 54.75, 18.84, 0.268, 0.490, true, true),
            B(54.75, 18.84, 76.62, 21.66, 0.234, 0.488, below: true),
            B(76.69, 21.66, 76.69, 19.10, 0.141, 0.4855),
            B(76.69, 19.10, 70.69, 19.10, 0.1435, 0.483),
        });

        private static readonly Profile Tall = Made(20, 0.12, 2, new[]
        {
            B(2.43, 3.87, 21.44, 3.69, 0.298, 0.481, above: true),
            B(21.44, 3.69, 22.11, 3.68, 0.203, 0.481, true, true),
            B(22.11, 3.68, 40.78, 3.51, 0.298, 0.481, true, true),
            B(40.78, 3.51, 41.47, 3.50, 0.203, 0.481, true, true),
            B(41.47, 3.50, 60.47, 3.32, 0.298, 0.481, below: true),
            B(60.47, 3.32, 60.47, 3.90, 0.328, 0.169),
            B(60.47, 3.90, 61.25, 3.90, 0.328, 0.169),
            B(61.25, 3.90, 61.25, 3.32, 0.328, 0.169),
            B(61.25, 3.32, 65.94, 3.32, 0.390, 0.481, above: true),
            B(65.94, 3.32, 70.25, 3.32, 0.328, 0.169, true, true),
            B(70.25, 3.32, 74.56, 3.32, 0.390, 0.481, true, true),
            B(74.56, 3.32, 78.06, 3.32, 0.328, 0.169, below: true),
            B(78.06, 3.32, 78.06, 4.16, 0.328, 0.169),
            B(78.06, 4.16, 79.25, 4.16, 0.328, 0.169),
            B(79.25, 4.16, 79.25, 2.55, 0.359, 0.169),
            B(79.25, 2.55, 73.25, 2.55, 0.138, 0.066),
        });

        private static readonly Profile Thin = Made(20, 0.12, 2, new[]
        {
            B(1.63, 2.01, 34.75, 1.72, 0.328, 0.046),
            B(34.75, 1.72, 34.75, 2.02, 0.390, 0.024),
            B(34.75, 2.02, 35.28, 2.02, 0.390, 0.024),
            B(35.28, 2.02, 35.28, 1.72, 0.421, 0.024),
            B(35.28, 1.72, 37.41, 1.72, 0.328, 0.046),
            B(37.41, 1.72, 37.41, 2.15, 0.359, 0.024),
            B(37.41, 2.15, 38.19, 2.15, 0.359, 0.024),
            B(38.19, 2.15, 38.19, 1.20, 0.390, 0.024),
            B(38.19, 1.20, 34.69, 1.20, 0.138, 0.066),
        });

        /// <summary>The chimneys in the plan's order: two towers, the tall stack, three thin ones.</summary>
        internal static Kind KindOf(int chimney) => chimney < 2 ? Kind.Tower : chimney == 2 ? Kind.Tall : Kind.Thin;

        internal static Profile Of(Kind kind) => kind == Kind.Tower ? Tower : kind == Kind.Tall ? Tall : Thin;

        private static Band B(double y0, double r0, double y1, double r1, double u, double v, bool below = false, bool above = false) =>
            new Band { Y0 = y0, R0 = r0, Y1 = y1, R1 = r1, U = u, V = v, SmoothBelow = below, SmoothAbove = above };

        // The last two bands are the rim's top and the lip.
        private static Profile Made(int sides, double pad, double step, Band[] bands)
        {
            var rows = new List<Row>();
            double top = 0;
            for (int i = 0; i < bands.Length; i++)
            {
                var b = bands[i];
                top = Math.Max(top, Math.Max(b.Y0, b.Y1));
                double long_ = Math.Sqrt((b.Y1 - b.Y0) * (b.Y1 - b.Y0) + (b.R1 - b.R0) * (b.R1 - b.R0));
                // A flat band has nothing between its ends to move.
                int cuts = b.Y0 == b.Y1 ? 1 : Math.Max(1, (int)Math.Ceiling(long_ / step));
                for (int k = 0; k <= cuts; k++)
                {
                    double f = k / (double)cuts;
                    Across(b, out double nr, out double ny);
                    if (k == 0 && b.SmoothBelow || k == cuts && b.SmoothAbove)
                    {
                        Across(bands[k == 0 ? i - 1 : i + 1], out double mr, out double my);
                        nr += mr;
                        ny += my;
                        double length = Math.Sqrt(nr * nr + ny * ny);
                        nr /= length;
                        ny /= length;
                    }
                    rows.Add(new Row
                    {
                        Y = b.Y0 + (b.Y1 - b.Y0) * f, R = b.R0 + (b.R1 - b.R0) * f, Nr = nr, Ny = ny, U = b.U, V = b.V,
                        Inner = i == bands.Length - 1 || i == bands.Length - 2 && k == cuts, Joins = k < cuts,
                    });
                }
            }
            return new Profile { Sides = sides, Pad = pad, Step = step, Foot = bands[0].Y0, Top = top, Bands = bands, Rows = rows.ToArray() };
        }

        // Out of the profile: to the right of the band's own direction.
        private static void Across(Band b, out double nr, out double ny)
        {
            double dy = b.Y1 - b.Y0, dr = b.R1 - b.R0, length = Math.Sqrt(dy * dy + dr * dr);
            nr = dy / length;
            ny = -dr / length;
        }

        private static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

        private static double EaseOut(double x) => 1 - (1 - x) * (1 - x);

        private static double Bump(double x)
        {
            if (Math.Abs(x) >= 1) return 0;
            double c = Math.Cos(Math.PI * x / 2);
            return c * c;
        }

        private static double Bounce(double t, double fade) => Math.Exp(-fade * t) * Math.Abs(Math.Cos(2 * Math.PI * 2.5 * t));

        private static double Pressure(GooPlan plan, int chimney, double age, double stoppedAt)
        {
            // The clog lasts until the blow.
            if (plan.Bursts.Count > 0 && age < plan.Bursts[0].Time) return LifeCurve.S(0, plan.Bursts[0].Time, age);
            double tail = plan.Begins(GooPhase.Tail);
            if (age >= tail) return 0.25 * Clamp01(1 - (age - tail) / 3);
            double p = 0.25;
            var bursts = plan.Bursts;
            for (int i = 0; i < bursts.Count; i++)
            {
                var burst = bursts[i];
                double left = burst.Time - age;
                if (burst.Chimney == chimney && left >= 0 && left <= 2 && burst.Time <= stoppedAt) p = Math.Max(p, 0.25 + 0.75 * (1 - left / 2));
            }
            return p;
        }

        // Full: the weakest goes.
        private static void Add(ref Pose pose, double at, double size)
        {
            if (size <= 0) return;
            int slot = pose.Bulges;
            if (slot < MostBulges) pose.Bulges++;
            else
            {
                slot = 0;
                for (int i = 1; i < MostBulges; i++)
                    if (pose.BulgeSize[i] < pose.BulgeSize[slot]) slot = i;
                if (pose.BulgeSize[slot] >= size) return;
            }
            pose.BulgeAt[slot] = at;
            pose.BulgeSize[slot] = size;
        }

        /// <summary>A chimney's shape at this age. The two arrays are used when given, so nothing is made each frame.</summary>
        internal static Pose At(GooPlan plan, int chimney, double age, double stoppedAt, double[] at = null, double[] size = null)
        {
            var pose = new Pose { BulgeAt = at ?? new double[MostBulges], BulgeSize = size ?? new double[MostBulges] };
            var kind = KindOf(chimney);
            double pressure = Pressure(plan, chimney, age, stoppedAt);
            pose.Swell = kind == Kind.Tower ? 0.10 + 0.45 * pressure : kind == Kind.Tall ? 0.20 + 0.70 * pressure : 0.30 + 1.20 * pressure;
            pose.Swell *= 1 + 0.2 * Math.Sin(2 * Math.PI * 0.8 * age + chimney * 1.7);
            double shiver = (0.10 + 0.35 * pressure) * (kind == Kind.Tower ? 1 : kind == Kind.Tall ? 0.45 : 0.3);
            double stretch = 0, flare = 0, shaking = 1;

            // A clog cycle for every cough.
            var coughs = plan.Coughs;
            for (int i = 0; i < coughs.Count; i++)
            {
                var cough = coughs[i];
                double t = age - cough.Time, s = cough.Strength;
                if (cough.Chimney != chimney && !cough.Last || t < -2.6 || t >= 0.7) continue;
                double a = kind == Kind.Tower ? 0.30 + 0.35 * s : kind == Kind.Tall ? 0.50 + 0.80 * s : 0.60 + 1.00 * s;
                if (cough.Last) a *= cough.Chimney == chimney ? 1.3 : 0.7;
                double most = 0.06 + 0.12 * s;
                if (t < -1.2)
                {
                    double u = 0.78 * EaseOut((t + 2.6) / 1.4);
                    Add(ref pose, u, a * LifeCurve.S(0, 0.15, u));
                }
                else if (t < 0)
                {
                    Add(ref pose, 0.78, a * (1 + 0.25 * Math.Sin(2 * Math.PI * 5 * t)));
                    stretch = Math.Max(stretch, most * LifeCurve.S(-1.2, 0, t));
                    shaking = 2;
                }
                else if (cough.Last)
                {
                    // Choked: it stays blown up and still until the blow.
                    Add(ref pose, 0.78, a);
                    stretch = Math.Max(stretch, most);
                    shaking = 0;
                }
                else
                {
                    if (t < 0.15) Add(ref pose, 0.78 + (1.05 - 0.78) * t / 0.15, a);
                    if (t < 0.25) flare = Math.Max(flare, (0.10 + 0.15 * s) * (1 - t / 0.25));
                    stretch = Math.Max(stretch, most * Bounce(t, 6));
                }
            }

            // A kick for every burst of its own, and for the blow, the leak's first, on all six.
            var bursts = plan.Bursts;
            for (int i = 0; i < bursts.Count; i++)
            {
                var burst = bursts[i];
                if (burst.Time > age || burst.Time > stoppedAt) break;
                double t = age - burst.Time;
                if (i > 0 && burst.Chimney != chimney || t > 1) continue;
                int n = i == 0 ? 5 : burst.Blobs;
                if (t < 0.25)
                {
                    Add(ref pose, 0.3 + (1.05 - 0.3) * t / 0.25, 0.25 + 0.08 * n);
                    flare = Math.Max(flare, (0.15 + 0.04 * n) * (1 - t / 0.25));
                }
                stretch = Math.Max(stretch, (0.06 + 0.02 * n) * Bounce(t, 5));
            }

            double sum = 0;
            for (int i = 0; i < pose.Bulges; i++) sum += pose.BulgeSize[i];
            double share = sum > MostSum ? MostSum / sum : 1;

            // It all ends by itself.
            double tail = plan.Begins(GooPhase.Tail);
            double left = (1 - LifeCurve.S(tail + 3, tail + 4, age)) * (1 - Clamp01(age - stoppedAt));
            for (int i = 0; i < pose.Bulges; i++) pose.BulgeSize[i] *= share * left;
            if (left <= 0) pose.Bulges = 0;
            pose.Swell *= left;
            pose.Flare = flare * left;
            pose.Stretch = Math.Min(MostStretch, stretch) * left;
            double sway = shiver * shaking * left, phase = chimney * 1.7;
            pose.SwayX = sway * Math.Sin(2 * Math.PI * 9 * age + phase);
            pose.SwayZ = sway * Math.Sin(2 * Math.PI * 7.3 * age + phase);
            return pose;
        }

        /// <summary>Where a point of the profile is in this pose: its height, radius and sideways move.</summary>
        internal static void Ring(Kind kind, in Pose pose, double y, double r, bool inner, out double y2, out double r2, out double dx, out double dz)
        {
            Grown(kind, pose, y, r, inner, out y2, out r2, out dx, out dz);
            if (inner) return;
            // Stretched, a ring can come where the original is wider than it was where it came from: never inside that.
            var profile = Of(kind);
            r2 = Math.Max(r2, profile.RadiusAt(Math.Min(y2, profile.Top)) + profile.Pad + Math.Sqrt(dx * dx + dz * dz));
        }

        private static void Grown(Kind kind, in Pose pose, double y, double r, bool inner, out double y2, out double r2, out double dx, out double dz)
        {
            var profile = Of(kind);
            double h = (y - profile.Foot) / (profile.Top - profile.Foot);
            // The rim lies clear over the original's.
            bool rim = y >= profile.Top - RimBand;
            y2 = inner && !rim ? y : profile.Foot + (y - profile.Foot) * (1 + pose.Stretch) + (rim ? RimLift : 0);
            double sway = h * h;
            dx = pose.SwayX * sway;
            dz = pose.SwayZ * sway;
            double lean = Math.Sqrt(dx * dx + dz * dz);
            if (inner)
            {
                // Clear inside the original's bore.
                r2 = r - profile.Pad - lean;
                return;
            }
            double more = pose.Swell * Bump((h - 0.62) / 0.34) + pose.Flare * LifeCurve.S(0.93, 1, h);
            for (int i = 0; i < pose.Bulges; i++) more += pose.BulgeSize[i] * Bump((h - pose.BulgeAt[i]) / 0.16);
            r2 = r + profile.Pad + lean + r * LifeCurve.S(0, 0.08, h) * more;
        }

        /// <summary>How fast the radius's growth changes with height there, for the normal.</summary>
        internal static double Slope(Kind kind, in Pose pose, double y, double r, bool inner)
        {
            Grown(kind, pose, y - 0.05, r, inner, out _, out double under, out _, out _);
            Grown(kind, pose, y + 0.05, r, inner, out _, out double over, out _, out _);
            return (over - under) / 0.1;
        }

        /// <summary>The mouth as the chimney stands now: the plan's, stretched up and swayed.</summary>
        internal static V3 MouthNow(Kind kind, V3 mouth, in Pose pose)
        {
            var profile = Of(kind);
            return new V3(mouth.X + pose.SwayX, mouth.Y + pose.Stretch * (profile.Top - profile.Foot), mouth.Z + pose.SwayZ);
        }
    }
}
