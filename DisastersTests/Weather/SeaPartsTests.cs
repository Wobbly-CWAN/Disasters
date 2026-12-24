using System;
using Disasters;
using Disasters.Weather;
using V3 = Disasters.Weather.V3;

namespace DisastersTests.Weather;

/// <summary>The sea's level, people and props on the waves, boats at anchor and the storm's sound (B440 on).</summary>
internal static class SeaPartsTests
{
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Level();
        LetGo();
        Placed();
        Anchors();
    }

    private static void Level()
    {
        SeaDepth.Load();
        WaveField.Set(12, 1);
        // Open sea and the island's middle.
        const double x = -900, z = -900, t = 33.3;
        double wave = WaveField.Height(x, z, t), surface = Sea.Surface(x, z, t), depth = Sea.Depth(x, z), land = Sea.Depth(0, 0);
        bool before = Sea.Level == Sea.Flat && surface == 6.5 + wave && depth == SeaDepth.At(x, z) && depth > 0 && land == 0;
        Sea.SetLevel(11.5);
        double higher = Sea.Surface(x, z, t), deeper = Sea.Depth(x, z), still = Sea.Depth(0, 0);
        double met = Sea.Met(x, z, t, true), flat = Sea.Met(x, z, t, false);
        Sea.SetLevel(Sea.Flat);
        _check("B440 the level in one place: a raised sea is higher and deeper, land stays 0",
               before && Math.Abs(higher - surface - 5) < 1e-9 && Math.Abs(deeper - depth - 5) < 1e-9 && still == 0,
               $"surface {surface:F2} to {higher:F2}, depth {depth:F1} to {deeper:F1}, land {land} and {still}");
        _check("B440 the height asked for is the waves', and the flat level without them",
               met == 11.5 + wave && flat == 11.5 && Sea.Met(x, z, t, false) == 6.5 && wave != 0, $"{met:F2} and {flat:F2}");
        WaveField.Set(0, 1);
    }

    private static void Anchors()
    {
        bool slack = BoatRules.AnchorPull(0, 5) == 0 && BoatRules.AnchorPull(-3, 9) == 0, never = true, most = true;
        for (double past = 0.01; past < 100; past *= 1.5)
            for (double away = -20; away <= 20; away += 2)
            {
                double pull = BoatRules.AnchorPull(past, away);
                never &= pull >= 0;
                most &= pull <= 8;
            }
        _check("B442 the anchor line: nothing while slack, never pushes, 8 m/s2 at most",
               slack && never && most && Math.Abs(BoatRules.AnchorPull(5, 1) - 2.8) < 1e-9 && BoatRules.AnchorPull(100, 10) == 8, $"{slack} {never} {most}");

        var taken = new Mooring();
        bool down = taken.Step(1, false, false, 10) && taken.State == Anchor.Down;
        bool sat = !taken.Step(1, true, false, 0) && taken.State == Anchor.None;
        bool parked = taken.Step(1, false, false, 0) && taken.State == Anchor.Down;
        taken.Step(1, true, false, 0);
        bool fell = !taken.Step(1, false, true, 0) && taken.State == Anchor.Adrift;
        for (int i = 0; i < 59; i++) fell &= !taken.Step(1, false, false, 20) && taken.State == Anchor.Adrift;
        bool late = taken.Step(1, false, false, 20) && taken.State == Anchor.Down;
        taken.Step(1, true, false, 0);
        taken.Step(1, false, true, 0);
        bool far = taken.Step(1, false, false, 81) && taken.State == Anchor.Down;
        var manned = new Mooring();
        bool never2 = !manned.Step(1, true, false, 0) && manned.State == Anchor.None;
        _check("B443 taken empty, sat in, parked, fallen off, 60 s adrift, 80 m away", down && sat && parked && fell && late && far && never2,
               $"{down} {sat} {parked} {fell} {late} {far} {never2}");

        // The surge of one boat hanging on the line, as the plan's sim.py had it.
        WaveField.Set(12, 1);
        var sea = WaveField.Shape;
        const double step = 0.02, g = SeaShape.Gravity;
        foreach (double coupling in new[] { 0.3, 1.0 })
        {
            double farthest = 0;
            for (int seed = 0; seed < 8; seed++)
            {
                double z = 0, v = 0;
                for (double t = seed * 47; t < seed * 47 + 300; t += step)
                {
                    sea.At(0, z + seed * 170, t, 1000, null, out var water);
                    double white = water.White, a = coupling * (water.Uz + white * (Math.Max(sea.CrestSpeed, v) - water.Uz) - v)
                                                    + (white > 0.3 ? Math.Min(2 * g / 3, white * 0.5 * g) : 0);
                    a -= BoatRules.AnchorPull(Math.Abs(z) - 8, v * Math.Sign(z)) * Math.Sign(z);
                    v += a * step;
                    z += v * step;
                    farthest = Math.Max(farthest, Math.Abs(z));
                }
            }
            _check($"B444 anchored in 12 m waves for 5 minutes, water carrying the hull {coupling}/s: under 45 m", farthest < 45 && farthest > 8,
                   $"{farthest:F0} m at most");
        }
        WaveField.Set(0, 1);

        V3 anchor = new V3(0, 0, 0), at = new V3(0, 0, 0);
        double speed = 0, widest = 0;
        for (double t = 0; t < 120; t += step)
        {
            var from = BoatRules.Dragged(anchor, at);
            anchor = from;
            double away = at.Z - anchor.Z;
            speed += (1.0 * (12 - speed) - BoatRules.AnchorPull(Math.Abs(away) - 8, speed * Math.Sign(away)) * Math.Sign(away)) * step;
            at += new V3(0, 0, speed * step);
            widest = Math.Max(widest, Math.Abs(at.Z - BoatRules.Dragged(anchor, at).Z));
        }
        _check("B445 a steady 12 m/s drags the anchor, never past 61 m", anchor.Z > 100 && widest <= 61, $"anchor moved {anchor.Z:F0} m, {widest:F1} m at most");
    }

    private static void Placed()
    {
        // The boat level with the world's axes, the part 1.2 m above the seat; then turned 150 degrees about y and heeled, 100 m away.
        V3 boat = new V3(10, 7, 20), seat = boat + new V3(0, 0.5, -1), part = seat + new V3(0, 1.2, 0), to = boat + new V3(60, 1, 80);
        double turn = 150 * Math.PI / 180, heel = 0.3, c = Math.Cos(turn), s = Math.Sin(turn);
        var right = new V3(c * Math.Cos(heel), Math.Sin(heel), -s * Math.Cos(heel));
        var up = new V3(-c * Math.Sin(heel), Math.Cos(heel), s * Math.Sin(heel));
        var forward = new V3(s, 0, c);
        V3 x = new V3(1, 0, 0), y = new V3(0, 1, 0), z = new V3(0, 0, 1);
        var seatThere = global::DisastersSelfTest.Placing.Part(seat, boat, x, y, z, to, right, up, forward);
        var partThere = global::DisastersSelfTest.Placing.Part(part, boat, x, y, z, to, right, up, forward);
        var apart = partThere - seatThere - up * 1.2;
        var back = global::DisastersSelfTest.Placing.Part(partThere, to, right, up, forward, boat, x, y, z) - part;
        _check("B441 a part 1.2 m above the seat stays so along the boat's up axis after a 150 degree turn and 100 m",
               apart.Length < 1e-9 && back.Length < 1e-9 && Math.Abs((seatThere - seat).Length - 100) < 3,
               $"off by {apart.Length:E1}, back by {back.Length:E1}, the seat moved {(seatThere - seat).Length:F1} m");
    }

    // A boat the tornado let go, riding the waves and drifting: it is afloat again, high as the water may stand.
    private static void LetGo()
    {
        WaveField.Set(12, 1);
        const double step = 0.02, vx = 2, vz = 3;
        int afloat = 0, high = 0, fastest = 0, all = 0, aloft = 0;
        for (double t = 0; t < 40; t += 0.1, all++)
        {
            double x = -900 + vx * t, z = -900 + vz * t;
            double water = Sea.Met(x, z, t, true), before = Sea.Met(x - vx * step, z - vz * step, t - step, true);
            double rising = (water - before) / step;
            if (CatchRules.AfloatAgain(water + 0.3, rising, water, before, step)) afloat++;
            if (water + 0.3 > Sea.Flat + 1) high++;
            if (rising > 1) fastest++;
            if (CatchRules.AfloatAgain(water + 3, rising, water, before, step) || CatchRules.AfloatAgain(water, rising + 2, water, before, step)) aloft++;
        }
        WaveField.Set(0, 1);
        _check("B440 a let-go boat riding the waves is afloat again, one in the air or thrown up isn't",
               afloat == all && aloft == 0 && high > 0 && fastest > 0, $"{afloat} of {all}, {high} over the flat rule's height, {fastest} rising over 1 m/s");
        bool flat = CatchRules.AfloatAgain(7.4, 0.9, 6.5, 6.5, step), over = CatchRules.AfloatAgain(7.6, 0, 6.5, 6.5, step),
             up = CatchRules.AfloatAgain(7.0, 1.1, 6.5, 6.5, step);
        _check("B440 on flat water as before: under 7.5 m and rising under 1 m/s", flat && !over && !up, $"{flat} {over} {up}");
    }
}
