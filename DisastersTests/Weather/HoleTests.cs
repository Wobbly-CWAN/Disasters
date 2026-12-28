using System;
using System.Collections.Generic;
using System.Linq;
using Disasters.Water;
using Disasters.Weather;

namespace DisastersTests.Weather;

/// <summary>The holes in the game's sea tile, the road tunnel under them and a car's engine down there (plan-tunnel).</summary>
internal static class HoleTests
{
    // The road tunnel's nodes under the sea's level (TrafficManager/Ai Nodes/AI/Resort/Road and Road_1): x, y, z.
    private static readonly double[] Road =
    {
        312.6, 5.4, -706.5, 318.9, 5.4, -704.7, 310.9, 3.5, -699.6, 317, 3.4, -697.4,
        308.3, 1, -690.5, 314.8, 1, -688.5, 305.4, -2.3, -678.5, 312.1, -2.2, -676.8,
        302.6, -5, -668, 309.5, -5.1, -666.5, 299.5, -8.2, -656.7, 306.5, -8.2, -655,
        297.6, -10.5, -648, 304, -10.6, -645.7, 294.6, -13.4, -636.3, 300.6, -13.8, -633.3,
        290.5, -13.9, -623, 297.1, -13.8, -620.9, 286.7, -13.9, -608.9, 293.1, -13.8, -606.6,
        283, -13.9, -595.2, 289.4, -13.8, -593.4, 279.6, -13.9, -583.6, 286.1, -13.8, -581.1,
        276, -13.9, -569.8, 282.5, -13.8, -568, 271.9, -13.9, -555.8, 278.5, -13.8, -553.8,
        266.4, -13.9, -536.5, 272.9, -13.8, -534.3, 261.3, -13.9, -518.5, 267.9, -13.8, -516.7,
        257.6, -13.9, -505.6, 264.2, -13.8, -503.7, 254.5, -13.9, -495.1, 261.2, -13.8, -493.2,
        251, -13.9, -482, 257.6, -13.8, -480.4, 247.2, -13.9, -468.7, 253.6, -13.8, -466.9,
        243.9, -13.9, -457.1, 250.4, -13.8, -455.1, 241.7, -13.9, -448.5, 248.2, -13.8, -447,
        238.2, -13.9, -437.6, 244.8, -13.8, -435.6, 234.9, -13.9, -424, 241, -13.8, -422,
        230.8, -13.9, -411.8, 237.5, -13.8, -409.5, 227.9, -13.9, -402.1, 234.6, -13.8, -399.4,
        225.5, -13.9, -391.6, 232, -13.8, -389.6, 222.1, -13.9, -379.8, 228.6, -13.7, -378.1,
        220, -13.9, -371.2, 226.1, -13.5, -369.4, 217.9, -11.5, -363.8, 224.4, -11.5, -362.5,
        216, -8.8, -355.5, 222.1, -8.7, -354.3, 214.7, -6.6, -348.7, 220.8, -6.6, -347.3,
        213.5, -4.1, -340.8, 219.9, -4.2, -340.1, 211.9, -1.6, -333.3, 218.7, -1.6, -332.3,
        210.7, 1.6, -323.1, 217.6, 1.6, -322.1, 210, 4, -315.6, 217.2, 4.1, -314.6,
    };

    // The tunnel's two ambient boxes, from the scene: the first three rows of each matrix, its centre and half size.
    private static readonly double[][] Boxes =
    {
        new[] { 18.297, 0, -52.27, 241.8, 0, 21.272, 0, -11.49, 5.212, 0, 183.482, -438.7, 0, 0, -0.39, 0.59, 0.4, 1.02 },
        new[] { 1.09, 0.408, -0.263, 210.95, -0.042, 0.652, 0.03, -2.23, -1.237, -1.434, 1.01, -330.27, 0, 0, 0, 15, 15, 25.0 },
    };

    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        SeaDepth.Load();
        ShoreMap.Build(Sea.Flat);
        Holes();
        Ramps();
        Engines();
        // Last: it leaves the son's settings behind.
        Sheet();
    }

    private static IEnumerable<(double X, double Y, double Z)> Nodes()
    {
        for (int i = 0; i < Road.Length; i += 3) yield return (Road[i], Road[i + 1], Road[i + 2]);
    }

    private static bool InBox(double[] m, double x, double y, double z)
    {
        double px = x - m[3], py = y - m[7], pz = z - m[11];
        double det = m[0] * (m[5] * m[10] - m[6] * m[9]) - m[1] * (m[4] * m[10] - m[6] * m[8]) + m[2] * (m[4] * m[9] - m[5] * m[8]);
        double a = (px * (m[5] * m[10] - m[6] * m[9]) - m[1] * (py * m[10] - m[6] * pz) + m[2] * (py * m[9] - m[5] * pz)) / det;
        double b = (m[0] * (py * m[10] - m[6] * pz) - px * (m[4] * m[10] - m[6] * m[8]) + m[2] * (m[4] * pz - py * m[8])) / det;
        double c = (m[0] * (m[5] * pz - py * m[9]) - m[1] * (m[4] * pz - py * m[8]) + px * (m[4] * m[9] - m[5] * m[8])) / det;
        return Math.Abs(a - m[12]) <= m[15] && Math.Abs(b - m[13]) <= m[16] && Math.Abs(c - m[14]) <= m[17];
    }

    private static void Holes()
    {
        var nodes = Nodes().ToList();
        var open = nodes.Where(n => SeaHoles.Within(n.X, n.Z) < 0 && !Boxes.Any(box => InBox(box, n.X, n.Y + 1.2, n.Z))).ToList();
        var areas = new List<string>();
        bool whole = true;
        for (int hole = 0; hole < SeaHoles.Count; hole++)
        {
            var c = SeaHoles.Outline(hole);
            double outline = 0;
            for (int i = 0, j = c.Length - 2; i < c.Length; j = i, i += 2) outline += c[j] * c[i + 1] - c[i] * c[j + 1];
            outline = Math.Abs(outline) / 2;
            var t = SeaHoles.Triangles(hole);
            double cut = 0;
            for (int i = 0; i < t.Length; i += 3)
                cut += Math.Abs((c[2 * t[i + 1]] - c[2 * t[i]]) * (c[2 * t[i + 2] + 1] - c[2 * t[i] + 1])
                                - (c[2 * t[i + 1] + 1] - c[2 * t[i] + 1]) * (c[2 * t[i + 2]] - c[2 * t[i]])) / 2;
            whole &= t.Length == (c.Length / 2 - 2) * 3 && Math.Abs(cut - outline) < 0.01 * outline / 100;
            areas.Add($"{cut:F0} of {outline:F0}");
        }
        // Out at sea, on the sand beside the south mouth, and on a street of the city.
        bool clear = SeaHoles.Within(-1200, -1200) < 0 && SeaHoles.Within(BeachX, BeachZ) < 0 && SeaHoles.Within(209, -253.4) < 0;
        _check("B941 every road node under the sea is in a hole or in the ambient boxes; the holes are cut into triangles whole",
               nodes.Count == 72 && open.Count == 0 && whole && clear,
               $"{nodes.Count} nodes, {open.Count} in neither, areas {string.Join(", ", areas)} m2, sea, beach and city outside {clear}");
    }

    private const double BeachX = 360, BeachZ = -720;

    private static void Ramps()
    {
        int under = 0, ramp = 0, high = 0;
        foreach (var n in Nodes().Where(n => n.Y < 5 && SeaHoles.Within(n.X, n.Z) >= 0))
        {
            for (int up = 1; up <= 3; up++, ramp++)
                if (SeaHoles.Under(n.X, n.Y + up, n.Z)) under++;
            if (SeaHoles.Under(n.X, 10, n.Z)) high++;
        }
        bool beach = SeaHoles.Under(BeachX, SeaDepth.Bed(BeachX, BeachZ) + 1, BeachZ), sea = SeaHoles.Under(-1200, 5, -1200);
        _check("B943 an eye on the ramps counts as down a hole; high up, on the beach or at sea it doesn't",
               ramp > 0 && under == ramp && high == 0 && !beach && !sea,
               $"{under} of {ramp} on the ramps, {high} at y 10, beach {beach} (bed {SeaDepth.Bed(BeachX, BeachZ):F1}), sea {sea}");
    }

    private static void Engines()
    {
        var at = new[] { (286.0, -581.0, -13.8), (241.0, -422.0, -13.8), (222.0, -354.0, -8.7), (317.0, -697.0, 3.4), (309.5, -666.5, -5.1) };
        var seen = new List<string>();
        bool good = true;
        foreach (double waves in new[] { 0.0, 16 })
        {
            WaveField.Set(waves, 1);
            foreach (var (x, z, y) in at)
            {
                double surface = Sea.Surface(x, z, 5);
                bool free = StallRules.Wet(surface, y + 1, y, true, false, false), masked = StallRules.Wet(surface, y + 1, y, true, false, true),
                     carried = StallRules.Wet(surface, y + 1, y, false, true, true);
                good &= free && !masked && carried;
                seen.Add($"{surface:F1}:{free}/{masked}/{carried}");
            }
        }
        _check("B944 in the tunnel a car is wet by the sea's height and not inside a water mask, unless our floating carries it",
               good, "surface:unmasked/masked/carried " + string.Join(" ", seen));
    }

    // The sheet has no holes: over each it has to stay under the lid, calm to the highest, by the usual settings and the son's.
    private static void Sheet()
    {
        var sheet = new WaveSheet();
        var worst = new double[SeaHoles.Count];
        var points = new int[SeaHoles.Count];
        for (int i = 0; i < worst.Length; i++) worst[i] = double.MinValue;
        foreach (var son in new[] { false, true })
        {
            if (son)
            {
                Tuning.WaveShore = 2; Tuning.WaveStreets = 2; Tuning.WaveLand = 1.5; Tuning.WaveStreetHigh = 5;
                Tuning.WaveRipples = 2; Tuning.WaveFoam = 2;
            }
            foreach (var height in new[] { 0.3, 1.5, 12, 20 })
                for (int hole = 0; hole < SeaHoles.Count; hole++)
                {
                    var c = SeaHoles.Outline(hole);
                    var xs = c.Where((_, i) => i % 2 == 0).ToList();
                    var zs = c.Where((_, i) => i % 2 == 1).ToList();
                    double cx = Math.Round((xs.Min() + xs.Max()) / 20) * 10, cz = Math.Round((zs.Min() + zs.Max()) / 20) * 10;
                    for (int step = 0; step < 60; step++)
                    {
                        var sea = new SeaShape(Math.Min(height, SeaShape.Most), son ? 2 : 1);
                        WaveGrid.Fill(sheet, sea, cx, cz, step * 1.7, new WaveLook
                        {
                            H = sea.Height, Dt = Dt, Foam = 1, Ripples = son ? 2 : 1, Dark = 1, Focal = 935, Eye = new V3(cx, 9, cz),
                            Fog = new WaveFog { Mode = 1, End = 1000 },
                        });
                        for (int k = 0; k < WaveGrid.Points; k++)
                        {
                            if (SeaHoles.Within(cx + sheet.Positions[k * 3], cz + sheet.Positions[k * 3 + 2]) != hole) continue;
                            worst[hole] = Math.Max(worst[hole], sheet.Positions[k * 3 + 1]);
                            points[hole]++;
                        }
                    }
                }
        }
        bool under = true;
        for (int i = 0; i < worst.Length; i++) under &= points[i] > 0 && worst[i] <= SeaHoles.Lid(i) - 0.2;
        _check("B942 the sheet stays 0.2 m or more under every hole's lid", under,
               string.Join(", ", worst.Select((w, i) => $"{w:F2} under {SeaHoles.Lid(i):F1} ({points[i]} points)")));
    }

    private const double Dt = 0.02;
}
