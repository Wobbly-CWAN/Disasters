using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Disasters;
using Disasters.Flood;

namespace DisastersTests;

/// <summary>One summon's choices, and the flood and tornado numbers behind them (B780 to B795).</summary>
internal static class SummonTests
{
    private static Action<string, bool, string> _check;
    private static readonly double[] Lengths = { 0.5, 1, 2 }, Stays = { 90, 180, 300, 600 };

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Floods();
        Unchanged();
        Beach();
        Waves();
        Stops();
        Longer();
        Several();
        Saved();
        Choices();
        Fits();
        Mountain();
        // The toolkit cuts a longer row name off.
        var names = new[] { ("SummonPages.cs", "NormalName"), ("SummonPages.cs", "SuperName"), ("Flood/FloodTexts.cs", "Button") }
            .Select(n => Regex.Match(Source(n.Item1), n.Item2 + " = \"([^\"]*)\"").Groups[1].Value).ToList();
        _check("B903 the three rows' names have at most 14 letters", names.All(n => n.Length is > 0 and <= 14), string.Join(", ", names));
    }

    // B791 to B795, slice B.
    private static void Mountain()
    {
        var wrong = new List<string>();
        double fastest = 0, others = 0, rise = 0, whole = 0;
        for (uint seed = 1; seed <= 500; seed++)
        {
            var plan = new FloodPlan(seed, FloodSize.Mountain, Lengths[seed % 3], Stays[seed / 3 % 4], 3);
            var usual = new FloodPlan(seed, FloodSize.Mountain);
            if (plan.Peak < 200 || plan.Peak > 225) wrong.Add($"{seed}: peak {plan.Peak:F2}");
            rise = Math.Max(rise, (usual.Begins(FloodPhase.High) - FloodPlan.Warning) / 60);
            whole = Math.Max(whole, usual.Begins(FloodPhase.After) / 60);
            double end = plan.Begins(FloodPhase.After), before = 6.5;
            for (double t = 0.5; t <= end + 1; t += 0.5)
            {
                double level = plan.LevelAt(t);
                fastest = Math.Max(fastest, Math.Abs(level - before) / 0.5);
                before = level;
            }
            if (before != 6.5) wrong.Add($"{seed}: ends at {before:F2}");
            var drawn = new FloodPlan(seed, FloodSize.Random);
            if (drawn.Size == FloodSize.Mountain) wrong.Add($"{seed}: Random drew it");
            others = Math.Max(others, drawn.Peak);
            // Taken over in its rise or its fall, by a lower one and by another Mountain; and a lower one by it.
            double at = usual.Begins(FloodPhase.Streets) + (seed % 97) / 97.0 * (usual.Begins(FloodPhase.After) - usual.Begins(FloodPhase.Streets));
            double stopTakes = Math.Max(30, (usual.LevelAt(at) - 6.5) / 3), share = seed % 89 / 89.0;
            var froms = new[]
            {
                new FloodStart(usual.LevelAt(at), usual.RateAt(at)),
                new FloodStart(Disasters.Water.PutBackRules.Eased(usual.LevelAt(at), share),
                               Disasters.Water.PutBackRules.EasedSpeed(usual.LevelAt(at), share, stopTakes)),
                new FloodStart(20 + seed % 40, -0.3),
            };
            foreach (var from in froms)
                foreach (var size in new[] { FloodSize.Mountain, FloodSize.Big, FloodSize.Beach })
                {
                    var next = new FloodPlan(seed + 1, size, 1, 90, 2, from);
                    string what = $"{seed} {size} from {from.Level:F1}/{from.Speed:F2}";
                    if (Math.Abs(next.LevelAt(0) - from.Level) > 0.001) wrong.Add($"{what}: a jump");
                    double was = next.LevelAt(0), most = Math.Max(size == FloodSize.Mountain ? 1 : Math.Max(0.8, 0.4), -from.Speed) + 0.01;
                    for (double t = 0.1; t < next.Begins(FloodPhase.After); t += 0.1)
                    {
                        double level = next.LevelAt(t);
                        if (Math.Abs(level - was) / 0.1 > most || level < 6.5 - 1e-6) { wrong.Add($"{what}: {(level - was) * 10:F2} m/s at {t:F1}"); break; }
                        was = level;
                    }
                }
        }
        double tested = new FloodPlan(330u, FloodSize.Mountain).Peak;
        if (tested < 224.9) wrong.Add($"the round part's seed peaks at {tested:F2}");
        _check("B792 Mountain is only ever asked for: Random never draws it, the world's settings don't offer it, the console's word gives it",
               others <= 70 && !Regex.IsMatch(Source("Settings.cs"), "FloodSize\\.Mountain")
               && FloodWords.TryRead(new[] { "mountain" }, out var words) && words.Size == FloodSize.Mountain, $"Random's highest {others:F1}");
        _check("B793 Mountain: up to 200-225 at no more than 1 m/s, about 9 minutes up, and every hand-over goes on from the sea as it is",
               wrong.Count == 0 && fastest <= FloodPlan.MountainSpeed + 1e-9 && rise is > 7.5 and < 10 && whole < 18,
               $"fastest {fastest:F3}, up in {rise:F1} min, over in {whole:F1}; {wrong.Count} " + string.Join("; ", wrong.Take(4)));

        var cellars = new[]
        {
            "WobblyIsland_Special_HauntedHouse_Basement/Mission Lights/Off/AmbientTrigger",
            "WobblyIsland_Special_Sewer_Puzzle_MountainWaterTap/AmbientCollider", "WobblyIsland_Special_Mine/Ambient_Light",
        };
        _check("B795 the three cellars over the farm are on the dry list, the other Mission Lights aren't",
               cellars.All(Disasters.Water.DryBoxes.Listed) && !Disasters.Water.DryBoxes.Listed("WobblyIsland_-8,7/Mission Lights/Off/Ambient Trigger"), "");

        const string name = "B791 at 225 every road point has a stop over peak + 3, and no water or run-up reaches it";
        var roads = FloodTests.Roads();
        if (roads == null || roads.Count == 0)
        {
            Console.WriteLine($"SKIP {name}: WW_SCAN names no scan of the island");
            return;
        }
        var all = Disasters.Water.SafeGround.Stops;
        var used = new HashSet<int>();
        int bad = 0;
        for (double peak = 200; peak <= 225.0001; peak += 0.5)
            foreach (var p in roads)
            {
                int i = Disasters.Water.SafeGround.Choose(p.X, p.Y, p.Z, peak);
                if (p.Y >= peak + 3) bad += i < 0 ? 0 : 1;
                else if (i < 0 || !(all[i].Y > peak + 3)) bad++;
                else used.Add(i);
            }
        Disasters.Weather.SeaDepth.Load();
        // The ground at both is over the level; a wave runs up 2 m at most, and both stand more than that over it.
        double wet = used.Count == 0 ? 99 : used.Max(i => Disasters.Weather.SeaDepth.At(all[i].X, all[i].Z, 225));
        _check(name, bad == 0 && used.Count > 0 && wet <= 0 && used.All(i => all[i].Y - 225 > 2),
               $"{bad} wrong, to {string.Join(" and ", used.Select(i => $"y {all[i].Y:F0}"))}, water there at 225: {wet:F2} m");
    }

    private static string Source(string name)
    {
        using var stream = typeof(SummonTests).Assembly.GetManifestResourceStream("source/" + name);
        return stream == null ? "" : new System.IO.StreamReader(stream).ReadToEnd();
    }

    private static void Choices()
    {
        var writes = new[] { "SummonPages.cs", "SummonChoice.cs" }.Select(Source).ToArray();
        _check("B785 the pages and the choices write no setting", writes.All(s => s.Length > 500 && !Regex.IsMatch(s, @"\.Value\s*=(?!=)")), "");

        var one = SummonChoices.Flood(1001);
        var two = SummonChoices.Flood(1002);
        bool fresh = !one.Changed && one.Wish(FloodSize.Big, 1) is { Size: FloodSize.Big, Length: 1, High: 90, Waves: 2 };
        one.Pick(1, FloodSize.Big);
        one.Waves = 2;
        one.Pace = 2;
        one.Stay = 1;
        var wish = one.Wish(FloodSize.Big, 1);
        bool chosen = one.Changed && wish is { Size: FloodSize.Beach, Length: 0.5, High: 180, Waves: 3 } && !two.Changed
                      && SummonChoices.Flood(1001) == one && one.Wish(FloodSize.Big, 0.5).Length == 0.5;
        one.Pick(3, FloodSize.Big);
        bool own = one.Size == null;
        one.Reset();
        var normal = SummonChoices.Tornado(1001, TornadoKind.Normal);
        normal.Size = 4;
        normal.Count = 3;
        normal.Stay = 3;
        bool tornado = normal.Changed && normal.Height(TornadoKind.Normal) == 260 && normal.StaySeconds == 600
                       && !SummonChoices.Tornado(1001, TornadoKind.Super).Changed && !SummonChoices.Tornado(1002, TornadoKind.Normal).Changed;
        normal.Reset();
        bool back = !one.Changed && !normal.Changed && normal.Count == 1 && normal.Height(TornadoKind.Normal) == null && normal.StaySeconds == null;
        _check("B785 changed and back to normal; the world's own height is no choice; two players' and two kinds' choices are apart",
               fresh && chosen && own && tornado && back, $"{fresh} {chosen} {own} {tornado} {back}");
    }

    // A row's label and value are cut when long, and its help is one line.
    private static void Fits()
    {
        string pages = Source("SummonPages.cs");
        var wrong = new List<string>();
        var labels = Regex.Matches(pages, @"page\.Add(?:Choice|Button)\(\x22([^\x22]*)\x22").Select(m => m.Groups[1].Value)
            .Concat(FloodChoice.Sizes.Select(FloodTexts.SizeName)).ToList();
        wrong.AddRange(labels.Where(l => l.Length > 15));
        var values = Regex.Matches(pages, @"string\[\] \w+ = \{([^}]*)\}").SelectMany(m => Regex.Matches(m.Groups[1].Value, @"\x22([^\x22]*)\x22"))
            .Select(m => m.Groups[1].Value).ToList();
        wrong.AddRange(values.Where(v => v.Length > 8));
        var helps = Regex.Matches(pages, @"(?:\.Help = |Help = \x22|refusal \?\? )[^\r\n]*").SelectMany(m => Regex.Matches(m.Value, @"\x22([^\x22]*)\x22"))
            .Select(m => m.Groups[1].Value.Replace("{most}", "5")).ToList();
        wrong.AddRange(helps.Where(h => h.Length > 40));
        _check("B786 the pages' labels, values and help lines fit", wrong.Count == 0 && labels.Count >= 12 && values.Count >= 25 && helps.Count >= 12,
               $"{labels.Count} labels, {values.Count} values, {helps.Count} help lines; too long: {string.Join(" | ", wrong)}");
    }

    // The setting is stored by name, and the toolkit gives the default (Random) for a name it can't read.
    private static void Saved()
    {
        string got = string.Join(" ", new[] { "Random", "Small", "Medium", "Big", "Beach" }
            .Select(word => word + ">" + FloodChoice.CarriedOver(Enum.Parse<FloodSize>(word))));
        _check("B787 saved sizes: Small becomes Medium, the others stay",
               got == "Random>Random Small>Medium Medium>Medium Big>Big Beach>Beach", got);
        var names = FloodChoice.Sizes.Select(FloodTexts.SizeName).ToArray();
        _check("B787 the sizes' names", string.Join(", ", names) == "Random, Beach (small), City (medium), Farm (big), Mountain (huge)", string.Join(", ", names));
    }

    private static void Longer()
    {
        var wrong = new List<string>();
        int plans = 0;
        double shortest = double.MaxValue;
        foreach (var kind in new[] { TornadoKind.Normal, TornadoKind.Super })
            foreach (double stay in new double[] { 180, 300, 600 })
                for (uint seed = 1; seed <= 500; seed++)
                {
                    var at = new Point2((int)(seed % 37) * 20 - 360, (int)(seed % 53) * 20 - 500);
                    var own = TornadoPlan.Summon(seed * 7919, kind, at, seed * 37 % 360);
                    var plan = TornadoPlan.Summon(seed * 7919, kind, at, seed * 37 % 360, stay: stay);
                    plans++;
                    string what = $"{kind} {stay} {seed}";
                    shortest = Math.Min(shortest, plan.Life - stay);
                    if (plan.Life < stay) wrong.Add($"{what}: lives {plan.Life:F0} s");
                    var end = plan.Path.At(plan.Path.OutAge);
                    if (!(plan.Path.OutAge < double.MaxValue) || double.IsNaN(end.X)) wrong.Add($"{what}: never leaves");
                    // All that was drawn besides how long it stays.
                    if (plan.Height != own.Height || plan.Miss != own.Miss || plan.Side != own.Side || plan.Buildup != own.Buildup
                        || plan.BreathePeriod != own.BreathePeriod || plan.Path.Speed != own.Path.Speed || plan.Dissipation != own.Dissipation)
                        wrong.Add($"{what}: a draw changed");
                }
        _check("B789 a stay of 180, 300 and 600 s: it lives that long, its path leaves the map, the other draws are the same",
               wrong.Count == 0, wrong.Count == 0 ? $"{plans} plans, {shortest:F0} s over at the least" : $"{wrong.Count}: {string.Join("; ", wrong.Take(4))}");
    }

    // As Engine.Summon's loop does it: each starts away from those before and arrives at its own time.
    private static void Several()
    {
        var wrong = new List<string>();
        var time = System.Diagnostics.Stopwatch.StartNew();
        double closest = double.MaxValue;
        foreach (var kind in new[] { TornadoKind.Normal, TornadoKind.Super })
            for (uint run = 1; run <= 20; run++)
            {
                var at = new Point2((int)(run * 31 % 400) - 200, (int)(run * 17 % 400) - 200);
                var avoid = new List<Point2>();
                var heights = new List<double>();
                var arrivals = new List<double>();
                for (uint i = 0; i < 5; i++)
                {
                    var plan = TornadoPlan.Summon(run * 100 + i * 2654435761u, kind, at, run * 37 % 360, null, null, null,
                                                  new[] { at }, avoid.ToArray(), arrivals.ToArray(), heights.ToArray());
                    if (avoid.Count > 0)
                    {
                        double near = avoid.Min(p => p.DistanceTo(plan.Path.Start));
                        closest = Math.Min(closest, near);
                        if (near < 1) wrong.Add($"{kind} {run}: two start at one place");
                    }
                    avoid.Add(plan.Path.Start);
                    heights.Add(plan.Height);
                    arrivals.Add(plan.Buildup + plan.Path.ArrivalAge);
                }
            }
        _check("B790 5 summons in a row, as the loop does: each start a place of its own",
               wrong.Count == 0, $"{string.Join("; ", wrong.Take(3))} nearest two {closest:F0} m apart; {time.Elapsed.TotalMilliseconds / 200:F1} ms each");
    }

    private static void Floods()
    {
        var wrong = new List<string>();
        double fastest = 0;
        for (uint seed = 1; seed <= 2000; seed++)
            foreach (var size in new[] { FloodSize.Random, FloodSize.Small, FloodSize.Medium, FloodSize.Big, FloodSize.Beach })
            {
                double length = Lengths[seed % 3], stay = Stays[seed / 3 % 4];
                var plan = new FloodPlan(seed, size, length, stay, 3);
                string what = $"{seed} {size} {length} {stay}";
                var (low, top) = FloodPlan.Peaks(plan.Size);
                if (plan.Peak < low || plan.Peak > top) wrong.Add($"{what}: peak {plan.Peak:F2}");
                double high = plan.Begins(FloodPhase.High), fall = plan.Begins(FloodPhase.Fall), over = plan.Begins(FloodPhase.After);
                if (Math.Abs(fall - high - stay) > 1e-6) wrong.Add($"{what}: stays {fall - high:F1}");
                if (plan.LevelAt(0) != 6.5 || plan.LevelAt(over) != 6.5) wrong.Add($"{what}: ends");
                double before = 6.5;
                for (double t = 0.5; t <= over + 1; t += 0.5)
                {
                    double level = plan.LevelAt(t);
                    fastest = Math.Max(fastest, Math.Abs(level - before) / 0.5);
                    if (level > plan.Peak + 0.01) wrong.Add($"{what}: over the peak at {t}");
                    if (t >= high && t <= fall && level < plan.Peak - 0.16) wrong.Add($"{what}: {level:F2} at {t}, not held");
                    before = level;
                }
                // No step from the top into the fall.
                if (Math.Abs(plan.LevelAt(fall - 1e-6) - plan.LevelAt(fall)) > 0.001) wrong.Add($"{what}: a step at the fall");
            }
        _check("B780 2,000 seeds, all sizes, lengths and stays: from 6.5 and back, the peak in its range, held for the stay",
               wrong.Count == 0, string.Join("; ", wrong.Take(4)));
        _check("B780 never over 0.4 m/s", fastest <= FloodPlan.MostSpeed + 1e-9, $"{fastest:F3}");
    }

    // Recorded with the sizes' ranges: seed, size, length, age, level. A change here moves every flood a player knows.
    private static readonly string[] Before =
    {
        "1 0 0.5 0 6.5; 2 1 2 83.43459 10.604463128571428; 3 2 1 92.7051 17.060711714285716; 5 0 1 139.05765 31.319639",
        "6 1 1 185.4102 39.63239634049856; 7 2 0.5 156.13083924999998 40.33050736474102; 8 0 2 500.60754 45.9232767212266; 9 1 1 324.46785 42.8317735140844",
        "10 2 1 370.8204 48.2398558170637; 11 0 1 417.17295 43.05233606401502; 12 1 0.5 312.26167849999996 44.61311645929624; 13 2 2 917.7804900000001 46.30347586708689",
        "14 0 1 556.2306 41.10993991387237; 15 1 1 602.58315 39.53931445829791; 16 2 1 648.9357 37.108045142857144; 17 0 0.5 468.39251775 21.242992899999987",
        "18 1 2 1334.95344 8.778479085714288; 19 2 1 37.99334999999998 6.5; 21 0 1 84.34590000000003 14.48926257142858; 22 1 1 130.69845000000007 28.748189857142876",
        "23 2 0.5 119.27335699999998 30.709342799999995; 25 0 2 402.12639 41.14691560476646; 26 1 1 269.75610000000006 41.25435382683407; 27 2 1 316.1086500000001 46.20973377048261",
        "28 0 1 362.46119999999996 43.8064404748648; 29 1 0.5 275.40419625000004 44.43528160105714; 30 2 2 819.2993400000001 48.65814877389082; 31 0 1 501.51885 42.516903985376004",
        "32 1 1 547.8714 41.41858249085865; 33 2 1 594.2239500000001 42.08225541908252; 34 0 0.5 431.53503550000005 35.98598579999998; 35 1 2 1236.47229 23.69133894285715",
        "36 2 1 733.2816 11.563286857142845; 37 0 1 29.634149999999913 6.5; 38 1 1 75.98669999999996 11.917813428571414; 39 2 0.5 82.41587475 15.9663499",
        "40 0 2 303.6452400000001 39.83463095105246; 41 1 1 215.0443500000001 40.04314817105522; 42 2 1 261.39690000000013 45.225578990370096; 46 0 1 307.7494500000002 41.85313523176784",
        "47 1 0.5 238.54671399999995 43.21618683889539; 48 2 2 720.81819 45.8271553718233; 49 0 1 446.8071 43.38778229122597; 50 1 1 493.15965000000006 42.732245253318204",
        "51 2 1 539.5122000000001 47.223663538539455; 52 0 0.5 394.67755325000013 40.38238149928291; 53 1 2 1137.9911400000003 38.32967316210052; 54 2 1 678.56985 28.13313114285715",
        "55 0 1 724.9223999999999 14.094930285714305; 56 1 1 21.274950000000015 6.5; 57 2 0.5 45.55839250000004 6.638959812500001; 58 0 2 205.1640900000002 29.32761955714288",
        "59 1 1 160.33260000000016 37.8642188571429; 60 2 1 206.6851500000002 40.49845918222292; 62 0 1 253.03769999999992 40.46006642200174; 63 1 0.5 201.68923174999998 41.30214128379372",
        "64 2 2 622.33704 44.408506444298915; 67 0 1 392.09535000000005 42.977747022188616; 68 1 1 438.4479000000001 43.678250478283076; 69 2 1 484.8004500000002 46.682016923742445",
        "70 0 0.5 357.82007100000015 42.21609539465661; 71 1 2 1039.5099899999998 39.62711655168251; 72 2 1 623.8580999999999 39.73624210387914; 73 0 1 670.21065 30.664774571428573",
        "74 1 1 716.5632 16.626573714285698; 75 2 0.5 8.700910250000078 6.5; 76 0 2 106.68293999999969 14.180280771428523; 77 1 1 105.62085000000022 21.033842428571493",
        "78 2 1 151.9733999999999 35.29276971428568; 79 0 1 198.32595000000032 39.716741010829494; 80 1 0.5 164.8317495 39.91697861774903; 81 2 2 523.8558900000007 44.55311365676013",
        "82 0 1 337.3836000000001 43.48278194435137; 83 1 1 383.73614999999984 44.034967796346116; 84 2 1 430.0887000000002 45.77699890612932; 85 0 0.5 320.96258874999995 47.459736789038",
        "86 1 2 941.0288400000005 41.10453166489292; 87 2 1 569.14635 41.990008467936775; 89 0 1 615.4989000000004 39.53342965463194; 90 1 1 661.8514500000001 33.196417999999966",
        "91 2 0.5 477.0934279999999 17.762628800000034; 92 0 2 8.201790000000386 6.5; 93 1 1 50.90909999999993 6.7727274999999985; 94 2 1 97.26165000000032 18.46239328571438",
        "95 0 1 143.61420000000004 32.72132057142858; 96 1 0.5 127.97426725000027 34.18970690000011; 97 2 2 425.3747400000002 42.82248027888681; 99 0 1 282.67184999999984 41.54246490418536",
        "100 1 1 329.02440000000024 43.594545799400606; 101 2 1 375.3769499999999 54.20814304394922; 102 0 0.5 284.1051065000002 44.973571578026856; 103 1 2 842.5476900000001 42.9676211324305",
        "104 2 1 514.4346000000004 48.52570215781234; 105 0 1 560.7871500000001 44.885268988862485; 106 1 1 607.1396999999998 39.55078099163118; 107 2 0.5 440.23594575000016 32.505621699999935",
        "108 0 2 1259.7206399999998 20.170874514285746; 109 1 1 746.1973500000004 7.6516597142856035; 110 2 1 42.54990000000003 6.563747500000001; 111 0 1 88.90245000000041 15.89094414285727",
        "112 1 0.5 91.11678500000008 19.446714000000032; 113 2 2 326.89358999999973 39.79057476744429; 114 0 1 227.9601000000002 40.53722948516304; 115 1 1 274.31264999999996 41.41772128154596",
        "116 2 1 320.6652000000003 44.030798728620496; 117 0 0.5 247.24762425000003 43.04634975514002; 118 1 2 744.0665400000007 44.12180903055784; 119 2 1 459.7228500000001 47.776396217986566",
        "121 0 1 506.07539999999983 43.06237057130333; 122 1 1 552.4279500000002 40.82751112523642; 123 2 0.5 403.37846349999995 40.07583674055802; 124 0 2 1161.2394900000006 35.08373437142848",
        "125 1 1 691.4856 24.221504000000007; 126 2 1 737.8381500000004 10.183303142857028; 127 0 1 34.19070000000013 6.5; 128 1 0.5 54.2593027499999 6.856482568749997",
        "129 2 2 228.4124400000004 32.903437200000056; 132 0 1 173.24834999999993 39.47505057792925; 133 1 1 219.6009000000003 40.169253770850595; 134 2 1 265.95345000000003 43.7709007950697",
        "135 0 0.5 210.39014200000028 48.001692188070685; 136 1 2 645.5853900000002 43.594867107344555; 137 2 1 405.01109999999983 46.755958346911726; 138 0 1 451.36365000000023 51.29589459239563",
        "139 1 1 497.71619999999996 42.173853913928085; 140 2 0.5 366.5209812500002 45.845622933917305; 141 0 2 1062.75834 39.339274189719724; 142 1 1 636.7738500000004 38.535709088024916",
        "143 2 1 683.1264000000001 26.753147428571395; 144 0 1 729.4789499999998 12.714946571428623; 145 1 0.5 17.401820500000156 6.5; 146 2 2 129.9312900000011 17.756098414285884",
        "147 0 1 118.53659999999965 25.006973142857035; 148 1 1 164.88915000000003 39.265900428571435; 149 2 1 211.24170000000044 41.41212042893592; 150 0 0.5 173.53265975000053 42.84866346785923",
        "151 1 2 547.1042399999998 42.24113319913359; 152 2 1 350.29935000000023 49.54134532147907; 153 0 1 396.65190000000064 43.4495166193793; 154 1 1 443.0044499999997 43.48911712542574",
        "155 2 0.5 329.663499 51.29403077717642; 156 0 2 964.2771900000008 40.71540796828799; 157 1 1 582.0621000000008 39.81720487675221; 158 2 1 628.4146499999998 39.17564832807709",
        "159 0 1 674.7672000000002 29.284790857142788; 160 1 0.5 485.7943382500004 14.282264699999832; 161 2 2 31.450139999999394 6.5; 162 0 1 63.82485000000004 8.176596714285727",
        "163 1 1 110.17740000000043 22.435524000000132; 164 2 1 156.5299500000008 36.69445128571453; 165 0 0.5 136.6751774999999 37.670070999999965; 166 1 2 448.62309000000045 40.76676587807329",
        "167 2 1 295.58760000000063 44.86057283716358; 168 0 1 341.9401499999997 46.4860524246853; 169 1 1 388.2927 43.80950869024668; 170 2 0.5 292.8060167500003 53.074174247719895",
        "171 0 2 865.7960400000014 42.67264151130789; 172 1 1 527.3503499999998 42.12699755416106; 173 2 1 573.7029000000002 43.49427194823477; 174 0 1 620.0554500000006 38.92573766586359",
        "175 1 0.5 448.93685599999975 29.025257600000096; 176 2 2 1282.96899 16.650410085714274; 177 0 1 9.11310000000043 6.5; 178 1 1 55.46565000000081 6.88664125000002",
        "179 2 1 101.81819999999986 19.864074857142814; 180 0 0.5 99.81769525000016 22.927078100000063; 181 1 2 350.1419400000011 39.95332851379726; 182 2 1 240.87584999999967 43.301408877083425",
        "183 0 1 287.2284000000001 42.01876298553605; 184 1 1 333.5809500000004 42.79767731304009; 185 2 0.5 255.94853450000053 46.987585748407156; 186 0 2 767.3148899999998 42.82733494234895",
        "187 1 1 472.6386000000002 43.50986733822411; 188 2 1 518.9911500000006 45.2096034966156; 189 0 1 565.3436999999997 40.87597589752798; 190 1 0.5 412.07937375000006 39.111606488489805",
        "191 2 2 1184.4878400000007 31.563269942857037; 192 0 1 704.4013500000008 20.309876857142623; 193 1 1 0.753899999999863 6.5; 194 2 1 47.106450000000244 6.677661250000006",
        "195 0 0.5 62.96021300000042 8.184085200000169; 196 1 2 251.66078999999942 36.479254842857046; 197 2 1 186.16410000000005 39.77266937774265; 198 0 1 232.51665000000042 40.13340411858901",
        "199 1 1 278.86920000000083 41.113695346798; 200 2 0.5 219.0910522499999 48.84637169763818; 201 0 2 668.8337400000005 53.1416770967077; 202 1 1 417.9268500000006 44.03982315363432",
        "203 2 1 464.27939999999967 46.07475070063915; 204 0 1 510.6319500000001 42.88340473549338; 205 1 0.5 375.2218915000003 41.203012541807524; 206 2 2 1086.0066900000015 39.44464757084662",
        "207 0 1 649.6895999999998 36.87972114285719; 208 1 1 696.0421500000002 22.841520285714218; 209 2 1 742.3947000000006 8.803319428571239; 211 0 0.5 26.102730749999782 6.5",
        "212 1 2 153.17964000000012 21.331916057142877; 213 2 1 131.45235000000045 28.980103857142993; 214 0 1 177.80490000000083 39.506718857114315; 215 1 1 224.15744999999987 40.10565080185216",
    };

    private static void Unchanged()
    {
        var wrong = new List<string>();
        int rows = 0;
        foreach (var row in Before.SelectMany(l => l.Split("; ")))
        {
            var v = row.Split(' ').Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            double level = new FloodPlan((uint)v[0], (FloodSize)(int)v[1], v[2]).LevelAt(v[3]);
            rows++;
            if (level != v[4]) wrong.Add($"{row}: {level:R}");
        }
        _check("B781 Random's small and medium ones, Small and Medium are as recorded to the last digit", rows == 200 && wrong.Count == 0,
               $"{rows} rows; {string.Join("; ", wrong.Take(3))}");

        var drawn = new int[5];
        for (uint seed = 1; seed <= 20000; seed++) drawn[(int)new FloodPlan(seed * 2654435761u, FloodSize.Random).Size]++;
        double small = drawn[(int)FloodSize.Small] / 200.0, medium = drawn[(int)FloodSize.Medium] / 200.0, big = drawn[(int)FloodSize.Big] / 200.0;
        _check("B782 Random never gives Beach; the shares stay 60, 25 and 15 %",
               drawn[(int)FloodSize.Beach] == 0 && Math.Abs(small - 60) < 1.5 && Math.Abs(medium - 25) < 1.5 && Math.Abs(big - 15) < 1.5,
               $"{small:F1} / {medium:F1} / {big:F1}, Beach {drawn[(int)FloodSize.Beach]}");
    }

    private static void Beach()
    {
        double first = double.MaxValue, last = 0, top = 0;
        for (uint seed = 1; seed <= 500; seed++)
        {
            var plan = new FloodPlan(seed, FloodSize.Beach);
            double wet = 0;
            while (plan.LevelAt(wet) < FloodPlan.BeachStreets - 1e-6 && wet < 1000) wet += 0.5;
            first = Math.Min(first, wet);
            last = Math.Max(last, wet);
            for (double t = 0; t <= plan.Begins(FloodPhase.After); t += 1) top = Math.Max(top, plan.LevelAt(t));
        }
        _check("B783 Beach: the resort's streets are wet 100 to 110 s after the press, never over 20.3",
               first >= 100 && last <= 110 && top <= 20.3, $"wet at {first:F0} to {last:F0} s, top {top:F2}");
        const string name = "B783 Beach leaves every village road point (21 and up) dry";
        var village = FloodTests.Roads()?.Where(p => p.X >= 230 && p.X <= 600 && p.Z >= -60 && p.Z <= 290).ToList();
        if (village == null || village.Count == 0) Console.WriteLine($"SKIP {name}: WW_SCAN names no scan of the island");
        else _check(name, village.Min(p => p.Y) > top, $"{village.Count} points, the lowest at {village.Min(p => p.Y):F1}");
    }

    private static void Waves()
    {
        var usual = new FloodPlan(7, FloodSize.Big);
        double high = usual.Begins(FloodPhase.High);
        var longer = new FloodPlan(7, FloodSize.Big, 1, 600, 3);
        double until = longer.Begins(FloodPhase.Fall) - 90;
        var low = new FloodPlan(7, FloodSize.Beach, 1, 90, 1.3);
        _check("B784 the storm is 2 until the top as usual, until 90 s before the fall with a longer stay, and as chosen",
               usual.Storm(0) == 2 && usual.Storm(high - 0.01) == 2 && usual.Storm(high) == null
               && longer.Storm(longer.Begins(FloodPhase.High) + 100) == 3 && longer.Storm(until - 0.01) == 3 && longer.Storm(until + 0.01) == null
               && low.Storm(0) == 1.3 && longer.Fall(50, 30).Storm(60) == null, $"to {high:F0} s; 600 s stay: to {until:F0} s");
    }

    private static void Stops()
    {
        const string name = "B788 for every size's lowest and highest peak each road point has a stop over peak + 3, its ground out of the water";
        var roads = FloodTests.Roads();
        if (roads == null || roads.Count == 0)
        {
            Console.WriteLine($"SKIP {name}: WW_SCAN names no scan of the island");
            return;
        }
        var all = Disasters.Water.SafeGround.Stops;
        Disasters.Weather.SeaDepth.Load();
        var notes = new List<string>();
        int bad = 0;
        foreach (var size in new[] { FloodSize.Beach, FloodSize.Small, FloodSize.Medium, FloodSize.Big, FloodSize.Mountain })
            foreach (double peak in new[] { FloodPlan.Peaks(size).Low, FloodPlan.Peaks(size).High })
            {
                var used = new HashSet<int>();
                double farthest = 0;
                int moved = 0;
                foreach (var p in roads)
                {
                    int i = Disasters.Water.SafeGround.Choose(p.X, p.Y, p.Z, peak);
                    if (p.Y >= peak + 3) { bad += i < 0 ? 0 : 1; continue; }
                    moved++;
                    if (i < 0 || !(all[i].Y > peak + 3)) { bad++; continue; }
                    used.Add(i);
                    farthest = Math.Max(farthest, Math.Sqrt(Math.Pow(all[i].X - p.X, 2) + Math.Pow(all[i].Z - p.Z, 2)));
                }
                // A wave runs up 2 m at most, under the 3 m a stop has; here the ground at each stop against the level itself.
                var wet = used.Where(i => Disasters.Weather.SeaDepth.At(all[i].X, all[i].Z, peak)
                                          - Disasters.Weather.SeaDepth.Paving(all[i].X, all[i].Z) > 0.05).ToList();
                bad += wet.Count + (moved == 0 ? 1 : 0);
                notes.Add($"{size} {peak}: {used.Count} stops, farthest {farthest:F0} m" + string.Join("", wet.Select(i => $", wet at y {all[i].Y:F0}")));
            }
        _check(name, bad == 0, string.Join("; ", notes));
    }
}
