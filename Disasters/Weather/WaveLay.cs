using System;

namespace Disasters.Weather
{
    /// <summary>Where the sea's patterns lie in the world: every picture turned, then bent by slow waves of our own, so no two
    /// of its copies are bent alike.</summary>
    internal static class WaveLay
    {
        /// <summary>The pictures: near and far ripples, streaks, foam lines.</summary>
        internal const int Near = 0, Far = 1, Streak = 2, Lace = 3;
        // A tile across and along, m, and its turn, degrees.
        private static readonly double[] Across = { 17.3, 71, 61, 41 }, Along = { 17.3, 71, 89, 29 }, Turned = { 17, -11, 4, 8 };
        // The bending's length and usual shift, m: small and large.
        private static readonly double[] BendLength = { 36, 137 }, BendShift = { 1.7 * 0.37, 6 * 0.37 };
        private static readonly double[] Of = { 1, 0.713, 1.372, 1.127, 0.641, 1.519 }, Degrees = { 23, 101, -48, -71, 12, 64 },
                                         Phase = { 0.4, 2.9, 5.1, 1.8, 4.4, 3.3 };
        private static readonly double[][] PatchLength =
            { new double[] { 53, 83, 127 }, new double[] { 149, 227, 331 }, new double[] { 113, 197, 283 }, new double[] { 61, 97, 173 } };

        private static readonly double[] GapLength = { 37, 59, 83, 131 }, GapDegrees = { 81, 107, 64, 20 };
        // Every sine's number along x and z, per metre, and each picture's turn: worked out once.
        private static readonly double[] BendX = new double[12], BendZ = new double[12], PatchX = new double[12], PatchZ = new double[12],
            GapX = new double[4], GapZ = new double[4], Cos = new double[4], Sin = new double[4];

        static WaveLay()
        {
            for (int i = 0; i < 12; i++)
            {
                double a = Degrees[i % 6] * Math.PI / 180, k = 2 * Math.PI / (Of[i % 6] * BendLength[i / 6]);
                BendX[i] = k * Math.Sin(a);
                BendZ[i] = k * Math.Cos(a);
            }
            for (int layer = 0; layer < 4; layer++)
            {
                double turn = Turned[layer] * Math.PI / 180;
                Cos[layer] = Math.Cos(turn);
                Sin[layer] = Math.Sin(turn);
                for (int i = 0; i < 3; i++)
                {
                    double a = (layer * 47 + i * 73 + 15) * Math.PI / 180, k = 2 * Math.PI / PatchLength[layer][i];
                    PatchX[layer * 3 + i] = k * Math.Sin(a);
                    PatchZ[layer * 3 + i] = k * Math.Cos(a);
                }
            }
            for (int i = 0; i < 4; i++)
            {
                double a = GapDegrees[i] * Math.PI / 180, k = 2 * Math.PI / GapLength[i];
                GapX[i] = k * Math.Sin(a);
                GapZ[i] = k * Math.Cos(a);
            }
        }

        /// <summary>How far a place is moved before a picture is laid on it: the small bend for near ripples, the large one for
        /// far ripples, both for streaks and foam.</summary>
        internal static void Bend(int layer, double x, double z, out double dx, out double dz)
        {
            dx = dz = 0;
            for (int i = layer == Far ? 6 : 0, end = layer == Near ? 6 : 12; i < end; i++)
            {
                double shift = SeaShape.Wave(x * BendX[i] + z * BendZ[i] + Phase[i % 6]) * BendShift[i / 6] * 0.816;
                if (i % 6 < 3) dx += shift; else dz += shift;
            }
        }

        /// <summary>The near and the far <see cref="Bend"/> at once, to the same digit.</summary>
        internal static void Bends(double x, double z, out double nx, out double nz, out double fx, out double fz)
        {
            double[] bx = BendX, bz = BendZ, phase = Phase;
            double near = BendShift[0], far = BendShift[1];
            nx = nz = fx = fz = 0;
            for (int i = 0; i < 3; i++)
            {
                nx += SeaShape.Wave(x * bx[i] + z * bz[i] + phase[i]) * near * 0.816;
                nz += SeaShape.Wave(x * bx[i + 3] + z * bz[i + 3] + phase[i + 3]) * near * 0.816;
                fx += SeaShape.Wave(x * bx[i + 6] + z * bz[i + 6] + phase[i]) * far * 0.816;
                fz += SeaShape.Wave(x * bx[i + 9] + z * bz[i + 9] + phase[i + 3]) * far * 0.816;
            }
        }

        /// <summary>A place's picture coordinates, in tiles.</summary>
        internal static void Lay(int layer, double x, double z, out double u, out double v)
        {
            u = (x * Cos[layer] - z * Sin[layer]) / Across[layer];
            v = (x * Sin[layer] + z * Cos[layer]) / Along[layer];
        }

        /// <summary>0.35 to 1: slow patches of stronger and weaker, drifting 7 m/s with the wind, every picture its own. Foam
        /// stands still: give it time 0.</summary>
        internal static double Patch(int layer, double x, double z, double t)
        {
            double sum = 0;
            for (int i = 0; i < 3; i++)
                sum += SeaShape.Wave(x * PatchX[layer * 3 + i] + (z - 7 * t) * PatchZ[layer * 3 + i] + layer * 1.7 + i * 2.3);
            return 0.35 + 0.65 * SeaShape.Smooth(-1.3, 1.3, sum);
        }

        /// <summary><see cref="Patch"/> for many places at once, to the same digit.</summary>
        internal static void Patches(int layer, int[] points, double[] xs, double[] zs, double t, float[] into)
        {
            double x0 = PatchX[layer * 3], x1 = PatchX[layer * 3 + 1], x2 = PatchX[layer * 3 + 2],
                   z0 = PatchZ[layer * 3], z1 = PatchZ[layer * 3 + 1], z2 = PatchZ[layer * 3 + 2], own = layer * 1.7, back = 7 * t;
            for (int n = 0; n < points.Length; n++)
            {
                int k = points[n];
                double x = xs[k], z = zs[k] - back;
                double sum = SeaShape.Wave(x * x0 + z * z0 + own + 0 * 2.3) + SeaShape.Wave(x * x1 + z * z1 + own + 1 * 2.3)
                             + SeaShape.Wave(x * x2 + z * z2 + own + 2 * 2.3);
                into[k] = (float)(0.35 + 0.65 * SeaShape.Smooth(-1.3, 1.3, sum));
            }
        }

        /// <summary>0.15 to 1: holes of 20 to 60 m in the far white tops, standing still.</summary>
        internal static double Gaps(double x, double z)
        {
            double sum = 0;
            for (int i = 0; i < 4; i++) sum += SeaShape.Wave(x * GapX[i] + z * GapZ[i] + i * 2.1);
            return 0.15 + 0.85 * SeaShape.Smooth(-1.1, 1.3, sum);
        }
    }
}
