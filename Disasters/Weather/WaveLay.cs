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

        /// <summary>0.15 to 1: holes of 20 to 60 m in the far white tops, standing still.</summary>
        internal static double Gaps(double x, double z)
        {
            double sum = 0;
            for (int i = 0; i < 4; i++) sum += SeaShape.Wave(x * GapX[i] + z * GapZ[i] + i * 2.1);
            return 0.15 + 0.85 * SeaShape.Smooth(-1.1, 1.3, sum);
        }
    }
}
