using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Disasters.Weather;

namespace DisastersTests.Weather;

/// <summary>What tips a boat in high waves (B420 to B422, B426 to B431, B436 to B438): the white water's hit, the raised weight, the pitch
/// damping and the turn side-on.</summary>
internal static class TippingTests
{
    private const double G = SeaShape.Gravity;
    private static Action<string, bool, string> _check;

    // The motorboat: 8.46 x 3.10 m, and its main hull's bluntness.
    private const double Length = 8.46, Beam = 3.10;
    private static readonly double[] MotorBoat = { 0.28, 0.18, 0.20, 0.31, 0.46, 0.61, 0.68, 0.60, 0.48, 0.39, 0.39, 0.54, 0.93 },
        SmallFishing = { 0.19, 0.23, 0.35, 0.51, 0.63, 0.70, 0.69, 0.54, 0.40, 0.31, 0.34, 0.48, 0.64 };

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        White();
        Direction();
        Box();
        Hulls();
        Fade();
        Calm();
        // Measured on a boat model outside this repository, 12 m sea, 2000 starts of a minute each. At 0.3 a motorboat stopped
        // side-on goes over in 57 %; driven into the waves it stays up in 92 % at half throttle and 89 % at full; big ships
        // never go over. At 0.25 the stopped one went over in 48 %. Measure again before changing it.
        _check("B439 the higher weight is the measured 0.3", BoatRules.HighWeight == 0.30,
               $"{BoatRules.HighWeight}");
        NoJump();
        Moored();
        Across();
        Settles();
    }

    private static void Across()
    {
        double value = BoatRules.AcrossTurn(2, 3, 1000), still = Math.Abs(BoatRules.AcrossTurn(0, 3, 1000)) + Math.Abs(BoatRules.AcrossTurn(2, 0, 1000));
        _check("B436 the turning side-on torque", Math.Abs(value + 4200) < 1e-9 && still == 0, $"{value:F1} Nm, {still} with a speed 0");
        var wrong = new List<int>();
        foreach (int degrees in new[] { 10, 45, 80, 100, 135, 170 })
            foreach (int hand in new[] { 1, -1 })
            {
                double q = hand * degrees * Math.PI / 180;
                // Still water, the boat moving q to the right of its bow. A negative torque turns the bow left, so q grows.
                double turn = BoatRules.AcrossTurn(-Math.Sin(q), -Math.Cos(q), 1000);
                if (!(hand * (degrees < 90 ? -turn : turn) > 0)) wrong.Add(hand * degrees);
            }
        _check("B436 it always turns the hull toward side-on, on both hands", wrong.Count == 0, $"wrong at {string.Join(" ", wrong)}");
    }

    private static void Settles()
    {
        const double speed = 4, inertia = 7576, mass = 1000, damping = 0.5, step = 1.0 / 60;
        double q = 20 * Math.PI / 180, spin = 0;
        for (int i = 0; i < 20 * 60; i++)
        {
            spin += (BoatRules.AcrossTurn(-speed * Math.Sin(q), -speed * Math.Cos(q), mass) / inertia - damping * spin) * step;
            q -= spin * step;
        }
        double degrees = q * 180 / Math.PI;
        _check("B437 a drifting hull settles side-on", Math.Abs(degrees - 90) <= 15, $"{degrees:F1} degrees off the bow after 20 s");
    }

    private static void Moored()
    {
        bool a = BoatRules.Moored(false, 149, false), b = BoatRules.Moored(false, 151, false), c = BoatRules.Moored(true, 121, false),
             d = BoatRules.Moored(true, 119, false), e = BoatRules.Moored(true, 400, true), f = BoatRules.Moored(false, 400, true);
        _check("B431 an empty boat is moored past 150 m and until 120 m, never with someone aboard", !a && b && c && !d && !e && !f,
               $"149 free: {!a}, 151: {b}, still at 121: {c}, at 119: {d}, aboard: {e}, {f}");
    }

    private static double Hit(double white, double deep, double crest, double along, double sideways = 1, double ahead = 0) =>
        BoatRules.Hit(white, deep, crest, along, MotorBoat, Length, Beam, sideways, ahead);

    private static void White()
    {
        double none = Hit(0, 0.5, 15, 0), dry = Hit(1, 0, 15, 0), faster = Hit(1, 0.5, 15, 15), faster2 = Hit(1, 0.5, 15, 25);
        _check("B420 no white water, no depth or a boat as fast as the crest: no hit", none == 0 && dry == 0 && faster == 0 && faster2 == 0,
               $"{none}, {dry}, {faster}, {faster2}");
    }

    private static void Direction()
    {
        double least = double.MaxValue;
        for (int i = 0; i < 36; i++)
        {
            double turn = i * Math.PI / 18;
            least = Math.Min(least, Hit(1, 0.05, 15, 0, Math.Sin(turn), -Math.Cos(turn)));
        }
        double bow = Hit(1, 0.05, 15, 0, 0, -1), side = Hit(1, 0.05, 15, 0, 1, 0);
        _check("B421 never backwards, and bow-on under a quarter of side-on", least >= 0 && side > 0 && bow < 0.25 * side,
               $"least {least:F2}, bow-on {bow:F2}, side-on {side:F2} m/s²");
        double most = Hit(1, 1.8, 15, 0);
        _check("B422 at most 2/3 g", most > 0 && most <= 13.08 + 1e-9, $"{most:F2} m/s²");
    }

    // A closed box, faces turned outwards as Unity has them.
    private static void Box()
    {
        var p = new V3[8];
        for (int i = 0; i < 8; i++) p[i] = new V3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, ((i >> 2 & 1) * 2 - 1) * 4);
        var triangles = new List<int>();
        void Face(int a, int b, int c, int d)
        {
            foreach (var (i, j, k) in new[] { (a, b, c), (a, c, d) })
            {
                var n = BoatRules.Cross(p[j] - p[i], p[k] - p[i]);
                bool out_ = BoatRules.Dot(n, p[i] + p[j] + p[k]) > 0;
                triangles.AddRange(out_ ? new[] { i, j, k } : new[] { i, k, j });
            }
        }
        Face(0, 1, 3, 2);
        Face(4, 5, 7, 6);
        Face(0, 1, 5, 4);
        Face(2, 3, 7, 6);
        Face(0, 2, 6, 4);
        Face(1, 3, 7, 5);
        var blunt = BoatRules.Blunt(p, triangles.ToArray());
        // At 45 degrees the box shows 2 x 2 and 8 x 2 faces, each at a squared cosine of 0.5.
        _check("B426 a box is flat at 0, 90 and 180 degrees and half at 45",
               Math.Abs(blunt[0] - 1) < 1e-6 && Math.Abs(blunt[6] - 1) < 1e-6 && Math.Abs(blunt[12] - 1) < 1e-6 && Math.Abs(blunt[3] - 0.5) < 1e-6,
               $"{blunt[0]:F6}, {blunt[3]:F6}, {blunt[6]:F6}, {blunt[12]:F6}");
    }

    // The game's own hulls aren't in the repo: WW_HULLS names a file of them, without it this is a skip.
    private static void Hulls()
    {
        const string name = "B427 the real hulls are as blunt as planned";
        string file = Environment.GetEnvironmentVariable("WW_HULLS");
        if (string.IsNullOrEmpty(file) || !File.Exists(file))
        {
            Console.WriteLine($"SKIP {name}: WW_HULLS names no file of hull meshes");
            return;
        }
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        foreach (var (boat, want) in new[] { ("motorboat", MotorBoat), ("smallfishing", SmallFishing) })
        {
            var hull = document.RootElement.GetProperty(boat).GetProperty("floats").EnumerateArray().Single(f => f.GetProperty("main").GetBoolean());
            var points = hull.GetProperty("verts").EnumerateArray().Select(v => new V3(v[0].GetDouble(), v[1].GetDouble(), v[2].GetDouble())).ToArray();
            var triangles = hull.GetProperty("tris").EnumerateArray().Select(t => t.GetInt32()).ToArray();
            var got = BoatRules.Blunt(points, triangles);
            double off = want.Select((w, i) => Math.Abs(w - got[i])).Max();
            _check($"{name}: {boat}", off <= 0.02, $"off by {off:F3} at most: {string.Join(" ", got.Select(x => x.ToString("F2")))}");
        }
    }

    private static void Fade()
    {
        const double deep = 16.5;
        bool none = true, all = true, rises = true;
        double was = 0;
        for (int cm = 0; cm <= 2000; cm++)
        {
            double h = cm / 100.0, rough = BoatRules.Rough(h, deep, 1);
            if (h <= 1) none &= rough == 0;
            if (h >= 6) all &= rough == 1;
            rises &= rough >= was && rough <= 1;
            was = rough;
        }
        _check("B428 nothing up to a 1 m sea, all from 6 m, rising between", none && all && rises, $"3.5 m: {BoatRules.Rough(3.5, deep, 1):F2}");
        _check("B428 by the shore the waves are less, and so is this",
               BoatRules.Rough(12, 1, 1) == 0 && BoatRules.Rough(12, 0, 1) == 0 && BoatRules.Rough(12, 4, 1) < 1 && BoatRules.Rough(12, 4, 1) > 0,
               $"12 m sea, 4 m deep: {BoatRules.Rough(12, 4, 1):F2}");
    }

    // Calm water and a sea switched off: every new force is exactly nothing, so the boat is the game's own. The weight is a torque
    // and the hit a force in the step: nothing is written to the body, so letting go has nothing to put back.
    private static void Calm()
    {
        var up = new V3(0.3, 0.9, 0.2);
        var side = new V3(1, 0, 0);
        var turning = new V3(2, 1, -1);
        double most = 0;
        foreach (double height in new[] { 0.0, 0.1, 0.5, 1.0 })
        {
            double rough = BoatRules.Rough(height, 16.5, 1);
            most = Math.Max(most, BoatRules.WeightTurn(up, 1000, G, BoatRules.HighWeight * rough).Length);
            most = Math.Max(most, BoatRules.PitchTurn(side, turning, rough).Length);
            most = Math.Max(most, Math.Abs(BoatRules.AcrossTurn(2, 3, 1000) * rough));
            var sea = new SeaShape(height, 1);
            for (int i = 0; i < 2000; i++)
            {
                sea.At(i * 7.3, i * 3.1, i * 0.37, 16.5, null, out var p);
                most = Math.Max(most, p.White);
            }
        }
        _check("B429, B438 in a flat sea and up to 1 m nothing turns or hits a boat", most == 0, $"{most}");
        var weight = BoatRules.WeightTurn(new V3(Math.Sin(0.5), Math.Cos(0.5), 0), 1000, G, 0.25);
        double want = 1000 * G * 0.25 * Math.Sin(0.5);
        _check("B429 a heeled boat's higher weight pulls it further over", Math.Abs(weight.Z + want) < 1e-6 && weight.X == 0 && weight.Y == 0,
               $"{weight.Z:F1} of {-want:F1} Nm");
        var damp = BoatRules.PitchTurn(side, turning, 1);
        _check("B429 the damping is against the nod only", Math.Abs(damp.X + BoatRules.PitchDamp * 2) < 1e-9 && damp.Y == 0 && damp.Z == 0,
               $"{damp.X:F2}, {damp.Y:F2}, {damp.Z:F2}");
    }

    // A growing sea brings the weight in without a step: the sea's height moves 1 m/s at most, 2 cm in a physics step.
    private static void NoJump()
    {
        double most = 0;
        var up = new V3(Math.Sin(0.7), Math.Cos(0.7), 0);
        for (double h = 0; h < 8; h += 0.02)
        {
            var before = BoatRules.WeightTurn(up, 1, G, BoatRules.HighWeight * BoatRules.Rough(h, 16.5, 1));
            var after = BoatRules.WeightTurn(up, 1, G, BoatRules.HighWeight * BoatRules.Rough(h + 0.02, 16.5, 1));
            most = Math.Max(most, (after - before).Length);
        }
        double full = BoatRules.WeightTurn(up, 1, G, BoatRules.HighWeight).Length;
        _check("B430 the weight never comes in with a jump", most > 0 && most <= 0.01 * full, $"{most / full:P2} of it in a step at most");
    }
}
