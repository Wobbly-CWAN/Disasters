using System;
using System.Collections.Generic;
using Disasters.Weather;
using V3 = Disasters.Weather.V3;

namespace DisastersTests.Weather;

/// <summary>Boats rolling in a surge's face: B949 and B950. Part of the surge-sea unit.</summary>
internal static class BoatRollTests
{
    private static readonly (string Name, double L, double B, double Heavy)[] Boats =
    {
        ("motorboat", 8.5, 3.1, 0), ("yacht", 17.4, 6.8, 0.31), ("tug", 28, 12.2, 0.83), ("super yacht", 37.9, 17.5, 1),
    };

    private static readonly (string Name, double X, double Z)[] Places = { ("open sea", 0, -1200), ("beach", 60, -425), ("street", -283.6, -212.5) };

    // Degrees off side-on: 90 runs with the wave, -90 faces it.
    private static readonly int[] Headings = { 0, -30, 30, -60, 60, -90, 90 };
    private const int Tries = 18;

    private struct Result
    {
        internal int Over;
        internal double Tilt;
    }

    internal static void Run(Action<string, bool, string> check, Surge surge, double rest)
    {
        Flat(check);
        var found = new Dictionary<(int, int, int, int), Result>();
        var rolls = new[] { 1.0, 0.5 };
        for (int r = 0; r < rolls.Length; r++)
            for (int b = 0; b < Boats.Length; b++)
                for (int p = 0; p < Places.Length; p++)
                    foreach (int head in Headings)
                        found[(r, b, p, head)] = Tried(surge, rest, Places[p].X, Places[p].Z, Boats[b].Heavy, Boats[b].L, Boats[b].B, head, rolls[r]);
        for (int r = 0; r < rolls.Length; r++)
            for (int p = 0; p < Places.Length; p++)
                for (int b = 0; b < Boats.Length; b++)
                {
                    string line = $"B949 table: roll {rolls[r]:F1} {Places[p].Name,-8} {Boats[b].Name,-11}";
                    foreach (int head in Headings) line += $" | {head,3}: {found[(r, b, p, head)].Over,2}/{Tries} {found[(r, b, p, head)].Tilt,3:F0}";
                    Console.WriteLine(line);
                }

        for (int b = 0; b < 2; b++)
        {
            int places = 0, bow = 0;
            for (int p = 0; p < Places.Length; p++)
            {
                if (found[(0, b, p, 0)].Over * 2 >= Tries) places++;
                bow += found[(0, b, p, -90)].Over + found[(0, b, p, 90)].Over;
            }
            check($"B949 a {Boats[b].Name} side-on goes over in two of the three places", places >= 2, $"{places} of 3 (half of the tries or more)");
            check($"B949 a {Boats[b].Name} never goes over bow-on", bow == 0, $"{bow} tries went over");
        }
        for (int b = 2; b < 4; b++)
        {
            int over = 0;
            for (int p = 0; p < Places.Length; p++)
                foreach (int head in Headings) over += found[(0, b, p, head)].Over;
            check($"B949 a {Boats[b].Name} never goes over, any heading", over == 0, $"{over} tries went over");
        }
        var more = new List<string>();
        for (int b = 0; b < Boats.Length; b++)
            for (int p = 0; p < Places.Length; p++)
                foreach (int head in Headings)
                    if (!(found[(1, b, p, head)].Tilt < found[(0, b, p, head)].Tilt))
                        more.Add($"{Boats[b].Name} {Places[p].Name} {head}: {found[(1, b, p, head)].Tilt:F1} against {found[(0, b, p, head)].Tilt:F1}");
        check("B949 at roll 0.5 every boat tilts less than at 1", more.Count == 0, more.Count == 0 ? "all" : $"{more.Count} don't: {string.Join(", ", more)}");
    }

    // A hull with a frozen heading that the front takes and passes: the water from the surge itself, the boat's speed as the
    // carry gives it.
    private static Result Tried(Surge surge, double rest, double x0, double z0, double heavy, double length, double beam, int heading,
                                double roll)
    {
        var result = default(Result);
        surge.Way(x0, z0, out double wx, out double wz);
        double arrives = surge.Arrival(x0, z0);
        for (int k = -4; k <= 4; k++)
            foreach (double step in new[] { 0.02, 0.05 })
            {
                double head = (heading + k * 1.5) * Math.PI / 180, start = k * 2 / 57.3;
                var up = new V3(wz * Math.Sin(start), Math.Cos(start), -wx * Math.Sin(start));
                var forward = new V3(wz * Math.Cos(head) + wx * Math.Sin(head), 0, -wx * Math.Cos(head) + wz * Math.Sin(head));
                forward = Unit(forward - up * BoatRules.Dot(forward, up));
                var spin = new V3(0, 0, 0);
                double x = x0, z = z0, speed = 0, most = 0;
                bool taken = false;
                for (double t = arrives; t < arrives + 40; t += step)
                {
                    if (!surge.Front(x, z, t, out double dx, out double dz, out double pace, out double q, out double near))
                    {
                        if (taken) break;
                        continue;
                    }
                    taken = true;
                    surge.Gradient(x, z, t, rest, out double gx, out double gz);
                    var turn = BoatRules.FaceTurn(up, forward, spin, gx, gz, dx, dz, q, near, Math.Max(0, pace - speed), heavy, length, beam, roll);
                    spin = BoatRules.FaceSpin(spin, turn, step);
                    // The body keeps its own turn about the upright, so the heading holds.
                    var level = new V3(spin.X, 0, spin.Z);
                    up = Unit(up + BoatRules.Cross(level, up) * step);
                    forward = forward + BoatRules.Cross(level, forward) * step;
                    forward = Unit(forward - up * BoatRules.Dot(forward, up));
                    speed += (Math.Min(0.4 * pace, 19) - speed) * 0.8 * step;
                    x += dx * speed * step;
                    z += dz * speed * step;
                    most = Math.Max(most, Math.Acos(Math.Max(-1, Math.Min(1, up.Y))) * 180 / Math.PI);
                }
                if (most > 90) result.Over++;
                result.Tilt += most / Tries;
            }
        return result;
    }

    private static V3 Unit(V3 v) => v * (1 / v.Length);

    private static void Flat(Action<string, bool, string> check)
    {
        V3 up = new V3(0, 1, 0), forward = new V3(1, 0, 0);
        var turn = BoatRules.FaceTurn(up, forward, default, 0, 0, 0, 1, 0, 1, 30, 0, 8, 3, 1);
        var late = BoatRules.FaceTurn(up, forward, default, 0, 0, 0, 1, 100, 1, 30, 0, 8, 3, 1);
        check("B950 upright on flat water, with no lip, nothing turns the boat", turn.Length == 0 && late.Length == 0, $"{turn.Length} and {late.Length}");
        var down = new V3(0, -1, 0);
        var spin = new V3(0, 0, 0);
        bool odd = false;
        foreach (var (length, beam) in new[] { (8.0, 3.0), (0.0, 0.0) })
            foreach (double q in new[] { 0.0, 45, 90 })
            {
                var one = BoatRules.FaceTurn(down, forward, spin, 0.3, -0.2, 0.6, 0.8, q, 0.5, 20, 0.3, length, beam, 2);
                var next = BoatRules.FaceSpin(spin, one, 0.02);
                odd |= double.IsNaN(one.Length + next.Length) || next.Length > 3 + 1e-9;
            }
        check("B950 upside down it is never NaN, and the spin stays at most 3 rad/s", !odd, odd ? "NaN or too fast" : "fine");
    }
}
