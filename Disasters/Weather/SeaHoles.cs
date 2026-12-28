using System;

namespace Disasters.Weather
{
    /// <summary>The holes in the game's middle sea tile (mesh WaterTunnelCut): the city centre, the two mouths of the road
    /// tunnel, the temple and the whirlpool's cave. Our sheet has none, so lids that only the depth buffer sees stand in for
    /// them. No game types.</summary>
    internal static class SeaHoles
    {
        /// <summary>Above the flat sea, how high an eye still counts as down in a hole.</summary>
        private const double Over = 3;

        // Corners (x, z) in order round, from the game's mesh; and how far over the level each hole's lid lies.
        private static readonly double[][] Corners =
        {
            new[] { -558.5, -279, -554, -78, -300.5, -78.5, -153.88, -79.06, -158.75, -280.25, -305, -279.5 },
            new[] { 286.75, -749.5, 343, -749.5, 343, -645.5, 286.75, -645.5 },
            new[] { 182.62, -382.25, 254.38, -382.25, 254.38, -283.5, 182.62, -283.5 },
            new[] { 928.5, 523, 883, 523, 885.5, 601.5, 931.5, 601.5 },
            new[] { 1223.0, 855, 1003, 855, 926, 855, 966.5, 1109, 967, 1223, 1075, 1223, 1075, 1109, 1226, 1109 },
        };
        // Over the south mouth the sheet's waves still rise 1.31 m.
        private static readonly double[] Lids = { 0.3, 2, 0.3, 0.3, 0.3 };

        internal static int Count => Corners.Length;

        internal static double Lid(int hole) => Lids[hole];

        /// <summary>A hole's corners, x and z by turns. Not to be written to.</summary>
        internal static double[] Outline(int hole) => Corners[hole];

        /// <summary>The hole a place lies in, -1 for none.</summary>
        internal static int Within(double x, double z)
        {
            for (int hole = 0; hole < Corners.Length; hole++)
            {
                var c = Corners[hole];
                bool inside = false;
                for (int i = 0, j = c.Length - 2; i < c.Length; j = i, i += 2)
                    if (c[i + 1] > z != c[j + 1] > z && x < c[i] + (z - c[i + 1]) / (c[j + 1] - c[i + 1]) * (c[j] - c[i]))
                        inside = !inside;
                if (inside) return hole;
            }
            return -1;
        }

        /// <summary>In a hole, low and under the ground: no real sea can be seen from there.</summary>
        internal static bool Under(double x, double y, double z) =>
            y < Sea.Flat + Over && Within(x, z) >= 0 && y < SeaDepth.Bed(x, z);

        /// <summary>How far a place is from a hole's bounds, along the ground.</summary>
        internal static double Away(int hole, double x, double z)
        {
            var c = Corners[hole];
            double left = c[0], right = c[0], near = c[1], far = c[1];
            for (int i = 2; i < c.Length; i += 2)
            {
                left = Math.Min(left, c[i]);
                right = Math.Max(right, c[i]);
                near = Math.Min(near, c[i + 1]);
                far = Math.Max(far, c[i + 1]);
            }
            double dx = Math.Max(0, Math.Max(left - x, x - right)), dz = Math.Max(0, Math.Max(near - z, z - far));
            return Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>A hole cut into triangles, three corners' numbers each, by cutting off one ear after another. The
        /// whirlpool's outline is not convex.</summary>
        internal static int[] Triangles(int hole)
        {
            var c = Corners[hole];
            int count = c.Length / 2;
            double turn = 0;
            for (int i = 0, j = count - 1; i < count; j = i++) turn += c[2 * j] * c[2 * i + 1] - c[2 * i] * c[2 * j + 1];
            var left = new int[count];
            for (int i = 0; i < count; i++) left[i] = turn > 0 ? i : count - 1 - i;
            var cut = new int[(count - 2) * 3];
            int made = 0, size = count;
            // With the corners left turning this way, an ear turns it too and holds no other corner.
            for (int at = 0, tried = 0; size > 2 && tried <= size; at++)
            {
                int a = left[at % size], b = left[(at + 1) % size], d = left[(at + 2) % size];
                bool ear = Cross(c, a, b, d) >= 0;
                for (int i = 0; ear && i < size; i++)
                {
                    int p = left[i];
                    if (p != a && p != b && p != d) ear = Cross(c, a, b, p) < 0 || Cross(c, b, d, p) < 0 || Cross(c, d, a, p) < 0;
                }
                if (!ear) { tried++; continue; }
                cut[made++] = a;
                cut[made++] = b;
                cut[made++] = d;
                for (int i = (at + 1) % size; i < size - 1; i++) left[i] = left[i + 1];
                size--;
                tried = 0;
            }
            return cut;
        }

        private static double Cross(double[] c, int a, int b, int p) =>
            (c[2 * b] - c[2 * a]) * (c[2 * p + 1] - c[2 * a + 1]) - (c[2 * b + 1] - c[2 * a + 1]) * (c[2 * p] - c[2 * a]);
    }
}
