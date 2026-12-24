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
        People();
        Carried();
        Things();
        Sound();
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
        // The raised sea is deeper, so its waves are not quite the same.
        double raised = WaveField.Height(x, z, t), higher = Sea.Surface(x, z, t), deeper = Sea.Depth(x, z), still = Sea.Depth(0, 0);
        double met = Sea.Met(x, z, t, true), flat = Sea.Met(x, z, t, false);
        Sea.SetLevel(Sea.Flat);
        _check("B440 the level in one place: a raised sea is higher and deeper, land stays 0",
               before && higher == 11.5 + raised && Math.Abs(deeper - depth - 5) < 1e-9 && still == 0,
               $"surface {surface:F2} to {higher:F2}, depth {depth:F1} to {deeper:F1}, land {land} and {still}");
        _check("B440 the height asked for is the waves', and the flat level without them",
               met == 11.5 + raised && flat == 11.5 && Sea.Met(x, z, t, false) == 6.5 && wave != 0, $"{met:F2} and {flat:F2}");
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

    // Mass, height of the middle over the feet, part: an upright body, as in scratch's sim2.py.
    private static readonly (double Mass, double At, BodyPart Part)[] Body =
    {
        (1.25, 1.635, BodyPart.Head), (3.125, 0.945, BodyPart.Chest), (3.125, 0.64, BodyPart.Hip), (9, 1.01, BodyPart.Arm),
        (3.75, 0.31, BodyPart.UpperLeg), (3.75, 0.09, BodyPart.LowerLeg),
    };
    private const double G = 19.62, Mass = 24;

    private static void People()
    {
        // The hip carries the chest and both thighs; the chest the head and two arms; an arm its forearm.
        var parts = PeopleRules.Parts(new[] { -1, 0, 1, 1, 1, 3, 4, 0, 0, 7, 8 }, 2, 0);
        var named = new[] { BodyPart.Hip, BodyPart.Chest, BodyPart.Head, BodyPart.Arm, BodyPart.Arm, BodyPart.Arm, BodyPart.Arm,
                            BodyPart.UpperLeg, BodyPart.UpperLeg, BodyPart.LowerLeg, BodyPart.LowerLeg };
        _check("B446 the body's parts are told apart by their joints", string.Join(" ", parts) == string.Join(" ", named), string.Join(" ", parts));

        double low = -3, high = 1;
        for (int i = 0; i < 40; i++)
        {
            double feet = (low + high) / 2, lift = 0;
            foreach (var (mass, at, part) in Body)
            {
                double share = PeopleRules.Share(0, feet + at, PeopleRules.HalfHeight(part));
                lift += mass / Mass * PeopleRules.Push(share, default, 0, default, G).Y;
            }
            if (lift > G) low = feet; else high = feet;
        }
        double head = low + 1.635;
        _check("B446 at rest in flat water the head's middle is out", head > 0.4 && head < 0.8, $"{head:F2} m out");

        double longest = 0, farthest = 0;
        var sea = new SeaShape(12, 1);
        const double step = 0.02;
        for (int start = 0; start < 4; start++)
        {
            double z0 = start * 170, z = z0, t = start * 31;
            sea.At(0, z, t, 20, null, out var water);
            double y = water.Y - 1, up = 0, along = 0, under = 0;
            for (int n = 0; n < 6000; n++, t += step)
            {
                sea.At(0, z, t, 20, null, out water);
                var speed = new V3(0, up, along);
                double ay = -G, az = 0;
                foreach (var (mass, at, part) in Body)
                {
                    double share = PeopleRules.Share(water.Y, y + at, PeopleRules.HalfHeight(part));
                    if (share <= 0) continue;
                    var flow = BoatRules.Flow(water, water.Y - (y + at), sea.Height, sea.CrestSpeed, along);
                    var push = PeopleRules.Push(share, flow, PeopleRules.Rise(water, speed), speed, G);
                    ay += mass / Mass * push.Y;
                    az += mass / Mass * push.Z;
                }
                up += ay * step;
                along += az * step;
                y += up * step;
                z += along * step;
                under = n * step > 5 && water.Y - (y + 1.635) > 1 ? under + step : 0;
                longest = Math.Max(longest, under);
            }
            farthest = Math.Max(farthest, z - z0);
        }
        _check("B447 120 s afloat in 12 m waves: never 3 s deep under, carried under 160 m", longest < 3 && farthest < 160 && farthest > 10,
               $"{longest:F2} s at most, {farthest:F0} m");

        var still = BoatRules.Flow(default, 1, 0, 0, 0);
        var rest = PeopleRules.Push(0.7, still, 0, default, G);
        var none = PeopleRules.Stroke(1, still, default);
        _check("B448 flat water and no stick: no push sideways at all", rest.X == 0 && rest.Z == 0 && none.X == 0 && none.Z == 0 && rest.Y > 0,
               $"{rest.X} {rest.Z}, {rest.Y:F1} up");
        var swum = new V3(0, 0, 8) + PeopleRules.Stroke(1, still, new V3(0, 0, 8));
        var torrent = PeopleRules.Push(1, new V3(30, 0, 40), 50, default, G);
        _check("B448 swimming is 40 % of walking, and one part's push has its limits",
               Math.Abs(swum.Z - 3.2) < 1e-9 && Math.Abs(torrent.Flat.Length - 0.5 * G) < 1e-9 && torrent.Y == 2.5 * G,
               $"{swum.Z:F1} m/s, {torrent.Flat.Length:F1} and {torrent.Y:F1} m/s2");

        V3 lowest = new V3(-2, -1, -5), highest = new V3(2, 1.5, 5);
        bool deck = PeopleRules.Within(new V3(0, 2, 0), lowest, highest), beside = PeopleRules.Within(new V3(3, 0, 0), lowest, highest),
             above = PeopleRules.Within(new V3(0, 4.1, 0), lowest, highest), below = PeopleRules.Within(new V3(0, -1.5, 0), lowest, highest);
        // Capsized, the box isn't asked: SeaPeople takes only upright hulls.
        _check("B449 on deck dry, beside, above and below the hull wet", deck && !beside && !above && !below, $"{deck} {beside} {above} {below}");

        bool Wakes(bool down, double share, bool holding, bool dead, bool locked)
        {
            var waking = default(Waking);
            for (int i = 0; i < 210; i++)
                if (waking.Step(0.02, down, share, false, holding, dead, locked)) return true;
            return false;
        }
        var early = default(Waking);
        bool soon = false;
        for (int i = 0; i < 190; i++) soon |= early.Step(0.02, true, 1, false, false, false, false);
        _check("B450 knocked out and afloat wakes after 4 s, not holding, dead, locked, shallow or up",
               Wakes(true, 0.5, false, false, false) && !soon && !Wakes(true, 0.5, true, false, false) && !Wakes(true, 0.5, false, true, false)
               && !Wakes(true, 0.5, false, false, true) && !Wakes(true, 0.2, false, false, false) && !Wakes(false, 1, false, false, false), "");
        Tossed();
        Hulls();
        _check("B450 a drowned body rises 2 m/s and the surface's speed, then stays on it",
               PeopleRules.Follow(0, 10, 3, 0.02) == 0.1 && PeopleRules.Follow(9.99, 10, 0, 0.02) == 10, "");
    }

    // When each wake comes, in seconds, for a body as told at every 0.02 s step.
    private static System.Collections.Generic.List<double> Woken(Func<double, (double Share, bool Deck, bool Holding, bool Dead, bool Locked)> at,
                                                                   double seconds = 12)
    {
        var waking = default(Waking);
        var wakes = new System.Collections.Generic.List<double>();
        for (int i = 1; i * 0.02 <= seconds + 1e-9; i++)
        {
            var now = at(i * 0.02);
            if (waking.Step(0.02, true, now.Share, now.Deck, now.Holding, now.Dead, now.Locked)) wakes.Add(i * 0.02);
        }
        return wakes;
    }

    private static double First(System.Collections.Generic.List<double> wakes) => wakes.Count == 0 ? double.PositiveInfinity : wakes[0];

    private static void Tossed()
    {
        static bool About(double a, double b) => Math.Abs(a - b) < 0.05;
        int step = 0;
        double tossed = First(Woken(_ => (++step % 10 == 0 ? 0 : 1, false, false, false, false)));
        double deck = First(Woken(_ => (0, true, false, false, false))), dry = First(Woken(_ => (0, false, false, false, false)));
        var held = Woken(_ => (1, false, true, false, false));
        double locked = First(Woken(t => (1, false, false, false, t > 1 && t <= 4)));
        double dead = First(Woken(_ => (1, false, false, true, false)));
        var twice = Woken(_ => (1, false, false, false, false), 7);
        _check("B455 waking: tossed clear of the water it goes on, on a deck too; holding takes 8 s, a lock waits, a second try follows",
               tossed > 4 && tossed < 6 && About(deck, 4) && double.IsInfinity(dry) && About(First(held), 8) && About(locked, 7)
               && double.IsInfinity(dead) && twice.Count == 2 && About(twice[1] - twice[0], 2),
               $"tossed {tossed:F2}, deck {deck:F2}, holding {First(held):F2}, locked {locked:F2}, {twice.Count} tries");
    }

    private static void Hulls()
    {
        // The two boats' hull boxes, as measured in the game.
        V3 motorLow = new V3(-1.55, 0.27, -4.07), motorHigh = new V3(1.55, 1.68, 4.39),
           fishingLow = new V3(-3.5, -2.53, -5.35), fishingHigh = new V3(3.65, 3.47, 9.73);
        double motorSeat = PeopleRules.OffHull(new V3(0, 0.65, -3.25), motorLow, motorHigh),
               fishingSeat = PeopleRules.OffHull(new V3(0, 0.07, 4.9), fishingLow, fishingHigh),
               beside = PeopleRules.OffHull(new V3(fishingHigh.X + 2, 0, 0), fishingLow, fishingHigh);
        // The small fishing boat's own button, a 0.5 m ball in the wheelhouse: out of reach from anywhere beside the hull.
        var button = new V3(0.02, 0.92, 5.14);
        double nearest = Math.Min(button.X - fishingLow.X, fishingHigh.X - button.X) - 0.5;
        _check("B456 metres off the hull: 0 in the seats, 2 beside it; the fishing boat's button is over 2 m in from its sides",
               motorSeat == 0 && fishingSeat == 0 && Math.Abs(beside - 2) < 1e-9 && nearest > 2, $"{motorSeat} {fishingSeat} {beside} {nearest:F2}");
        // By the fishing boat's tapered bow: off the hull itself, inside its box.
        var byBow = new V3(3, 0, 9);
        _check("B458 a swimmer inside the hull's box by a tapered bow is not on deck; anyone else there is",
               !PeopleRules.OnDeck(true, byBow, fishingLow, fishingHigh) && PeopleRules.OnDeck(false, byBow, fishingLow, fishingHigh)
               && !PeopleRules.OnDeck(false, new V3(fishingHigh.X + 2, 0, 0), fishingLow, fishingHigh), "");
    }

    // A tornado takes an anchored boat away: the old anchor never pulls it back.
    private static void Carried()
    {
        var mooring = default(Mooring);
        bool first = mooring.Step(0.02, false, false, 5) && mooring.State == Anchor.Down;
        bool held = !mooring.Step(0.02, false, false, 5, true) && mooring.State == Anchor.None;
        bool land = !mooring.Step(60, false, false, 200, false, false) && mooring.State == Anchor.None;
        bool down = mooring.Step(0.02, false, false, 5) && mooring.State == Anchor.Down;
        mooring.Step(0.02, false, false, 5, true);
        bool sat = !mooring.Step(0.02, true, false, 0, false, false) && !mooring.Step(0.02, true, false, 0) && mooring.State == Anchor.None;
        bool parked = mooring.Step(0.02, false, false, 0) && mooring.State == Anchor.Down;
        _check("B443 a boat someone else held anchors where it next floats, not on land", first && held && land && down && sat && parked,
               $"{first} {held} {land} {down} {sat} {parked}");
    }

    private static void Things()
    {
        // Twenty things, the farthest first.
        var found = new System.Collections.Generic.List<(float, int)>();
        for (int i = 20; i > 0; i--) found.Add((i, 100 + i));
        var chosen = new System.Collections.Generic.HashSet<int>();
        ThingRules.Choose(found, chosen);
        bool nearest = chosen.Count == 16 && chosen.Contains(101) && chosen.Contains(116) && !chosen.Contains(117);
        bool window = ThingRules.Near(9, 6.5) && ThingRules.Near(4, 6.5) && !ThingRules.Near(10, 6.5) && !ThingRules.Near(3, 6.5);
        _check("B451 loose things: the nearest 16, within 3 m of the surface", nearest && window, $"{chosen.Count} {nearest} {window}");
    }

    private static void Sound()
    {
        var calm = StormMix.Loops(0, 1, 1, false, false, 0);
        bool rises = true;
        var was = calm;
        for (double h = 0.1; h <= 20; h += 0.1)
        {
            var now = StormMix.Loops(h, 1, 1, false, false, 0);
            rises &= now.Wind >= was.Wind && now.Sea >= was.Sea && now.Pitch <= was.Pitch;
            was = now;
        }
        var open = StormMix.Loops(12, 1, 1, false, false, 0);
        var room = StormMix.Loops(12, 1, 1, true, false, 0);
        var under = StormMix.Loops(12, 1, 1, false, true, 0);
        var ducked = StormMix.Loops(12, 1, 1, false, false, 1);
        _check("B452 silent in calm water, never quieter as the waves grow, quieter inside and under water",
               calm.Wind == 0 && calm.Sea == 0 && rises && open.Wind == 1 && open.Sea == 1 && was.Pitch == 0.9
               && room.Wind < open.Wind && room.Sea < open.Sea && under.Wind < room.Wind && under.Pitch == 0.8
               && Math.Abs(ducked.Wind - 0.15) < 1e-9 && ducked.Sea == 1, $"{open.Wind} {room.Wind} {under.Wind} {ducked.Wind}");
        _check("B452 near the sea: all water and low is 1, high up is quieter",
               StormMix.Near(1, 2) == 1 && StormMix.Near(0, 2) == 0 && Math.Abs(StormMix.Near(1, 200) - 0.2) < 1e-9, "");

        var splashes = new System.Collections.Generic.List<double>[2];
        foreach (int which in new[] { 0, 1 })
        {
            var sea = new SeaShape(which == 0 ? 12 : 1, 1);
            var crests = new Crests(12);
            splashes[which] = new System.Collections.Generic.List<double>();
            for (int n = 0; n < 600; n++)
                for (int i = 0; i < 12; i++)
                {
                    double turn = i % 6 * Math.PI / 3, far = i < 6 ? 15 : 40;
                    sea.At(-900 + far * Math.Cos(turn), -900 + far * Math.Sin(turn), n * 0.1, 20, null, out var water);
                    if (crests.Step(i, water.White, n * 0.1)) splashes[which].Add(n * 0.1);
                }
        }
        double closest = 60;
        for (int i = 1; i < splashes[0].Count; i++) closest = Math.Min(closest, splashes[0][i] - splashes[0][i - 1]);
        _check("B453 a minute at 12 m: 3 to 40 splashes, none within 0.7 s; none at 1 m",
               splashes[0].Count >= 3 && splashes[0].Count <= 40 && closest >= 0.7 - 1e-9 && splashes[1].Count == 0,
               $"{splashes[0].Count} and {splashes[1].Count}, {closest:F1} s apart at least");
        bool never = true;
        for (double w = 0.05; w <= 2; w += 0.05) never &= StormMix.Loud(w) >= StormMix.Loud(w - 0.05);
        _check("B457 the loops take all of wavesound up to 1 and 1.4 of 2, never falling",
               StormMix.Loud(0) == 0 && StormMix.Loud(1) == 1 && Math.Abs(StormMix.Loud(2) - 1.4) < 1e-9 && never, $"{StormMix.Loud(2)}");
        _check("B454 another wind counts for 2 frames after it was last told",
               StormMix.Other(1, 0) == 1 && StormMix.Other(1, 1) == 1 && StormMix.Other(1, 2) == 0, "");
    }
}
