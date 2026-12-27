using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Disasters.Weather;
using V3 = Disasters.Weather.V3;

namespace DisastersTests.Weather;

/// <summary>Getting out of the water at a ledge (plan-climb-out.md), without the game: B820 on.</summary>
internal static class ClimbOutTests
{
    private const double Dt = 0.02, Gravity = 19.62, Reach = 1.25, Edge = 0.9;
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Highest();
        Pick();
        Climbs();
        Stuck();
        Pressing();
        Nothing();
        Waves();
        Push();
        LetGo();
    }

    // Read from the source: a player forgotten mid-climb would never get the stick back.
    private static void LetGo()
    {
        var assembly = typeof(ClimbOutTests).Assembly;
        using var stream = assembly.GetManifestResourceStream("rule/inside/ClimbOut.cs");
        var source = stream == null ? "" : new StreamReader(stream).ReadToEnd();
        // Each method's text, from one declaration to the next.
        var methods = Regex.Split(source, @"(?m)^        (?=(?:private|internal) )");
        var forgetting = methods.Where(m => m.Contains("States.Remove(") || m.Contains("States.Clear(")).ToList();
        var release = methods.FirstOrDefault(m => m.StartsWith("private static void Release(", StringComparison.Ordinal)) ?? "";
        var letGo = methods.FirstOrDefault(m => m.StartsWith("private static void LetGo(", StringComparison.Ordinal)) ?? "";
        _check("B829 whoever is taken out of the climbs gets the stick back",
               forgetting.Count == 2 && forgetting.All(m => m.Contains("Release(")) && release.Contains("LetGo(")
               && letGo.Contains("RemoveStopMovement("), $"{forgetting.Count} places forget a player");
    }

    private static void Highest()
    {
        double cap = ClimbRules.Highest(0, -1.5, Reach, -2.1), trough = ClimbRules.Highest(0, -1.5, Reach, -0.6),
               crest = ClimbRules.Highest(0, 1.5, Reach, 0.9);
        _check("B820 the reach is over the calm level or the water now, and the rise has a limit",
               Math.Abs(cap - 1.15) < 1e-9 && Math.Abs(trough - 1.25) < 1e-9 && Math.Abs(crest - 2.75) < 1e-9, $"{cap:F2}, {trough:F2}, {crest:F2}");
    }

    private static ClimbRules.Sample At(double top, double up = 1, bool room = true) =>
        new ClimbRules.Sample { Hit = true, Top = top, Up = up, Room = room };

    private static void Pick()
    {
        var no = default(ClimbRules.Sample);
        var cases = new (string Name, ClimbRules.Sample[] S, int Want, double Over)[]
        {
            ("kerb", new[] { At(0.3), At(0.3), At(0.3) }, 0, 0.3),
            ("roof edge", new[] { no, At(1.0), At(1.0), At(1.1) }, 1, 1.0),
            ("railing", new[] { At(1.1, 1, false), At(0.2), At(0.2), At(0.2) }, 1, 1.1),
            ("narrow railing", new[] { At(1.1), At(0.2), At(0.2) }, 1, 1.1),
            ("fence", new[] { no, At(0.8), no, no }, 1, 0.8),
            ("fence before a wall", new[] { At(0.8), At(3), At(3) }, 0, 0.8),
            ("too high", new[] { At(1.6), At(1.6) }, -1, 0),
            ("behind what is too high", new[] { At(1.6), At(0.5), At(0.5) }, -1, 0),
            ("45 degrees", new[] { At(0.5, 0.707), At(0.8, 0.707) }, -1, 0),
            ("no room", new[] { At(0.5, 1, false), At(0.5, 1, false) }, -1, 0),
            ("0.6 m under", new[] { At(-0.6), At(-0.6) }, 0, -0.6),
            ("0.7 m under", new[] { At(-0.7), At(-0.7) }, -1, 0),
        };
        var wrong = new List<string>();
        foreach (var c in cases)
        {
            int got = ClimbRules.Pick(c.S, c.S.Length, Reach, 0, out double over);
            if (got != c.Want || Math.Abs(over - c.Over) > 1e-9) wrong.Add($"{c.Name}: {got}, {over:F2}");
        }
        _check("B821 where to land", wrong.Count == 0, wrong.Count == 0 ? $"{cases.Length} places" : string.Join("; ", wrong));
    }

    // A point mass for the whole body, under gravity, steered as the mod does it.
    private struct Body
    {
        internal V3 At, Speed;

        internal void Step(V3 want)
        {
            Speed += ClimbRules.Change(want, Speed, Gravity, Dt);
            Speed.Y -= Gravity * Dt;
            At += Speed * Dt;
        }
    }

    private static void Climbs()
    {
        double slowest = 0, highest = 0;
        bool all = true;
        foreach (double hip in new[] { -0.6, -2.1 })
            for (double top = 0.25; top <= 1.001; top += 0.25)
            {
                var body = new Body { At = new V3(0, hip, 0) };
                var climb = ClimbRules.Climbing.At(0);
                bool done = false, failed = false;
                double t = 0;
                while (!done && !failed && t < 3)
                {
                    body.Step(climb.Want(body.At, new V3(Edge, top, 0), top, t, out done, out failed));
                    t += Dt;
                    highest = Math.Max(highest, body.At.Y - top);
                }
                all &= done;
                slowest = Math.Max(slowest, t);
            }
        _check("B822 up 0.25 to 1 m from a crest or a trough within 1.6 s, never flung", all && slowest <= 1.6 && highest <= 0.9,
               $"all done {all}, slowest {slowest:F2} s, hip at most {highest:F2} m over the ledge");

        var calm = new[] { At(1.5), At(1.5), At(1.5) };
        double most = ClimbRules.Highest(0, 0, Reach, -0.6);
        _check("B823 1.5 m over calm water is out of reach", ClimbRules.Pick(calm, 3, most, 0, out _) == -1, $"reach to {most:F2} m");
    }

    private static void Stuck()
    {
        const double start = -0.6, ceiling = start + 0.3;
        var body = new Body { At = new V3(0, start, 0) };
        var climb = ClimbRules.Climbing.At(0);
        bool done = false, failed = false;
        double t = 0, hit = -1;
        while (!done && !failed && t < 3)
        {
            body.Step(climb.Want(body.At, new V3(Edge, 1, 0), 1, t, out done, out failed));
            t += Dt;
            if (body.At.Y < ceiling) continue;
            body.At.Y = ceiling;
            body.Speed.Y = 0;
            if (hit < 0) hit = t;
        }
        // Creeping gains just enough each time never to count as stuck: the whole try has its limit.
        var creep = ClimbRules.Climbing.At(0);
        double feet = -5, long_ = 0;
        for (bool over = false; !over && long_ < 5; long_ += Dt)
        {
            creep.Want(new V3(0, feet + ClimbRules.HipOverFeet, 0), new V3(Edge, 9, 0), 9, long_, out _, out over);
            feet += 0.01;
        }
        _check("B824 stuck under something ends within 0.4 s, and no try takes over 1.8 s",
               failed && t - hit <= 0.4 && long_ <= ClimbRules.GiveUp + 2 * Dt, $"stuck for {t - hit:F2} s, creeping given up after {long_:F2} s");
    }

    private static void Pressing()
    {
        var press = new ClimbRules.Press();
        bool never = !press.On(0);
        press.Step(true, 10);
        press.Step(false, 11);
        bool kept = press.On(12.4) && !press.On(12.6);
        press.Step(true, 20);
        press.Clear();
        bool cleared = !press.On(20.01);
        bool held = true;
        for (double t = 30; t < 90; t += Dt)
        {
            press.Step(true, t);
            held &= press.On(t + Dt);
        }
        _check("B825 a press is remembered 2.5 s, cleared by a start, and lasts while held", never && kept && cleared && held,
               $"{never} {kept} {cleared} {held}");
    }

    private static void Nothing()
    {
        var press = new ClimbRules.Press();
        var samples = new ClimbRules.Sample[5];
        var body = new Body { At = new V3(0, -0.6, 0) };
        int changes = 0;
        for (double t = 0; t < 60; t += Dt)
        {
            press.Step((int)(t * 5) % 2 == 0, t);
            if (!press.On(t) || ClimbRules.Pick(samples, samples.Length, ClimbRules.Highest(0, 0, Reach, body.At.Y), 0, out _) < 0) continue;
            changes++;
        }
        _check("B826 no faster swimming: 60 s of jump presses with no ledge steer nothing", changes == 0, $"{changes} climbs");
    }

    // The mod's own waves 3 m high on the open sea: the hip rides 0.6 m under the surface, the jump comes at 12 moments.
    private static void Waves()
    {
        const double x = -900, z = -900;
        WaveField.Set(3, 1);
        Sea.SetLevel(Sea.Flat);
        double latest = 0, longest = 0, low = double.MaxValue, high = double.MinValue;
        bool all = true;
        for (int phase = 0; phase < 12; phase++)
            for (double ledge = 0.25; ledge <= 1.001; ledge += 0.25)
            {
                double t0 = 33.3 + phase * 0.67, top = Sea.Flat + ledge, t = 0, started = -1;
                var body = new Body { At = new V3(0, Sea.Surface(x, z, t0) - 0.6, 0) };
                var climb = default(ClimbRules.Climbing);
                var samples = new ClimbRules.Sample[5];
                bool done = false, failed = false;
                for (; !done && t < 5; t += Dt)
                {
                    double now = Sea.Surface(x, z, t0 + t);
                    if (started < 0 || failed)
                    {
                        low = Math.Min(low, now - Sea.Flat);
                        high = Math.Max(high, now - Sea.Flat);
                        body.At = new V3(0, now - 0.6, 0);
                        body.Speed = default;
                        double most = ClimbRules.Highest(Sea.Flat, now, Reach, body.At.Y);
                        for (int i = 0; i < samples.Length; i++) samples[i] = 0.3 * (i + 1) >= Edge ? At(top) : default;
                        if (ClimbRules.Pick(samples, samples.Length, most, Sea.Flat, out _) < 0) continue;
                        if (started < 0) started = t;
                        climb = ClimbRules.Climbing.At(t);
                        failed = false;
                    }
                    body.Step(climb.Want(body.At, new V3(Edge, top, 0), top, t, out done, out failed));
                }
                all &= done && started >= 0;
                latest = Math.Max(latest, started);
                longest = Math.Max(longest, t - started);
            }
        WaveField.Set(0, 1);
        _check("B827 in 3 m waves: every moment and ledge starts within 2 s and is out within 3 s", all && latest <= 2 && longest <= 3,
               $"all out {all}, latest start {latest:F2} s, longest climb {longest:F2} s, water {low:F2} to {high:F2} m");
    }

    private static void Push()
    {
        var masses = new[] { 6.0, 4, 3, 2, 2, 1.5, 1.5 };
        var speeds = masses.Select((m, i) => new V3(i - 3, 2 - i, 0.5 * i)).ToArray();
        V3 Mean(V3[] v)
        {
            var sum = default(V3);
            for (int i = 0; i < v.Length; i++) sum += v[i] * masses[i];
            return sum * (1 / masses.Sum());
        }
        var want = new V3(1, 2, -0.5);
        var change = ClimbRules.Change(want, Mean(speeds), Gravity, Dt);
        var after = speeds.Select(v => v + change).ToArray();
        double off = (Mean(after) - Mean(speeds) - change).Length;
        var far = ClimbRules.Change(new V3(0, 50, 0), default, Gravity, Dt);
        var hover = ClimbRules.Change(default, default, Gravity, Dt);
        _check("B828 one change for all parts, clamped, and hovering needs only the step's gravity",
               off < 1e-9 && Math.Abs(far.Y - ClimbRules.MostStep - Gravity * Dt) < 1e-9 && Math.Abs(hover.Y - Gravity * Dt) < 1e-9
               && hover.X == 0 && hover.Z == 0, $"off by {off:E1}, clamped {far.Y:F3}, hover {hover.Y:F3}");
    }
}
