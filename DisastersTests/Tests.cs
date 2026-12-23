using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;

internal static partial class Tests
{
    // First of all, while the rules are untouched: the call Plugin.Awake makes must leave nothing to build for the first
    // look round (limit 3 ms).
    private static void WarmRules()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        CatchRules.Judge(new ObjectFacts { Name = "Barrel (1)" });
        double first = clock.Elapsed.TotalMilliseconds;
        clock.Restart();
        var car = CatchRules.Judge(new ObjectFacts { Name = "Car_2.001", Vehicle = true, HasOwner = true,
            Above = new HashSet<string> { "PlayerVehicleRoad" }, Below = new HashSet<string>(), Own = new HashSet<string>() });
        var prop = CatchRules.Judge(new ObjectFacts { Name = "Barrel (2)", HasOwner = true, SceneChangeAllowed = true,
            Above = new HashSet<string>(), Below = new HashSet<string>(), Own = new HashSet<string>() });
        double next = clock.Elapsed.TotalMilliseconds;
        Check("B56 warm: the rules' lists are built by the first call", next < 3,
              $"first call {first:F1} ms, then {next:F2} ms ({car}, {prop})");
    }

    private const int Seeds = 2000;
    private const double Frame = 1.0 / 30, RunSpeed = 8;
    private static TornadoKind Kind = TornadoKind.Normal;
    private static KindSpec Spec => KindSpec.Of(Kind);
    private static int _failed;

    private static int Main()
    {
                WarmRules();
        SpawnTests.Run(Check);
        Rolls();
        B4();
        B43();
        CatchTests.Run(Check);
        PlayerTests.Run(Check);
        B49();
        B50B51();
        B52();
        B11B12();
        Spin();
        EventTests.Run(Check);
        StormTests.Run(Check);
        Loudness();
        Unchanged();
        foreach (var kind in new[] { TornadoKind.Normal, TornadoKind.Super })
        {
            Kind = kind;
            Console.WriteLine($"--- {kind}");
            B1B2();
            Summoned();
            B3();
            Rebuild();
            ReAim();
            Escape();
            B5();
        }
        Kind = TornadoKind.Normal;
        Console.WriteLine("---");
        Terrain();
        Kind = TornadoKind.Super;
        SuperSpare();
        StartRule();
        Console.WriteLine(_failed == 0 ? "RESULT PASS" : "RESULT FAIL " + _failed);
        return _failed == 0 ? 0 : 1;
    }

    private static void B43()
    {
        // Levels at full power for a 45 m tornado, and the shape of the curve for every size and kind.
        var at = new[] { 5.0, 60, 100, 150 };
        var want = new[] { 0.90, 0.63, 0.48, 0.37 };
        var got = at.Select(d => TornadoSound.Gain(d, 45, 1, false)).ToArray();
        Check("B43 45 m levels", Enumerable.Range(0, at.Length).All(i => Math.Abs(got[i] - want[i]) <= 0.02),
            string.Join(" / ", got.Select(g => g.ToString("F3"))));
        bool never = true, falls = true;
        foreach (var super in new[] { false, true })
            foreach (var h in new[] { 15.0, 25, 45, 70, 110, 160 })
                for (int d = 0; d < 600; d++)
                {
                    double here = TornadoSound.Gain(d, h, 1, super), next = TornadoSound.Gain(d + 1, h, 1, super);
                    never &= next <= here;
                    if (d >= 0.5 * h) falls &= next < here;
                }
        Check("B43 never rises from 0 to 600 m", never, "both kinds, 15 to 160 m");
        Check("B43 falls everywhere beyond half the height", falls, "both kinds, 15 to 160 m");
    }

    // Offline loudness (the game's banks through FMOD, median of three reruns): the design value minus 1 LU is the limit.
    // FMOD isn't here, so each worst measured reading is moved by how far Gain is now from the level it was measured at.
    private static void Loudness()
    {
        var scenes = new[]
        {
            (name: "forming 240 m", d: 240.0, h: 27.0, wind: 0.61, gain: 0.13445, measured: -31.9, limit: -34.0),
            (name: "touchdown 180 m", d: 180.0, h: 27.0, wind: 0.66, gain: 0.1825, measured: -30.3, limit: -31.0),
            (name: "full size 100 m", d: 100.0, h: 45.0, wind: 1.0, gain: 0.4811, measured: -21.9, limit: -22.5),
        };
        foreach (var s in scenes)
        {
            double lufs = s.measured + 20 * Math.Log10(TornadoSound.Gain(s.d, s.h, s.wind, false) / s.gain);
            Check($"offline loudness {s.name}", lufs >= s.limit, $"{lufs:F1} LUFS, limit {s.limit}");
        }
    }

    private static void B4()
    {
        TargetPlayer P(int key, double y = 30, double ground = 29, bool cover = false, bool seated = false) => new TargetPlayer
            { Key = key, HasPosition = true, X = 0, Y = y, Z = 0, Ground = ground, UnderCover = cover, Seated = seated };
        var open = P(1);
        var cover = P(2, cover: true);
        var sea = P(3, ground: 2);
        var flying = P(4, y: 80, seated: true);
        Check("B4 tiers", Targets.Tier(open) == TargetTier.A && Targets.Tier(cover) == TargetTier.B
            && Targets.Tier(sea) == TargetTier.C && Targets.Tier(flying) == TargetTier.C, "A, B, sea, flying");
        var away = new List<TargetPlayer> { open, open, open, open, open, open };
        var dead = away[0]; dead.Dead = true;
        var cut = away[1]; cut.InCutscene = true;
        var lost = away[3]; lost.HasPosition = false;
        var low = away[4]; low.Y = -16;
        var far = away[5]; far.X = 1301;
        var left = new[] { dead, cut, lost, low, far };
        Check("B4 left out", left.All(p => Targets.Tier(p) == TargetTier.None), "dead, cutscene, none, low, edge");
        Check("B4 best tier only", Targets.Best(new[] { sea, cover, open }).Single().Key == 1
            && Targets.Best(new[] { sea, cover }).Single().Key == 2 && Targets.Best(new[] { flying, dead }).Single().Key == 4, "A, then B, then C");
        bool two = Enumerable.Range(1, 200).All(seed =>
            Targets.Deal(new[] { P(1), P(5), cover }, 2, new Rng((uint)seed)).Select(p => p.Key).OrderBy(k => k).SequenceEqual(new[] { 1, 5 }));
        Check("B4 two tornados, two players", two, "200 seeds");
        Check("B4 one player takes all", Targets.Deal(new[] { open }, 3, new Rng(1)).All(p => p.Key == 1)
            && Targets.Deal(new[] { open }, 3, new Rng(1)).Count == 3, "3 of 3");
        Check("B4 nobody", Targets.Best(left).Count == 0 && Targets.Deal(left, 2, new Rng(1)).Count == 0, "empty");
    }

    private static void Check(string name, bool ok, string detail)
    {
        if (!ok) _failed++;
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}: {detail}");
    }

    // A player somewhere in the middle of the island, well inside the walls.
    private static Point2 Target(uint seed)
    {
        var rng = new Rng(seed + 100000);
        return new Point2(rng.Range(-800, 800), rng.Range(-800, 800));
    }

    private static TornadoPlan Natural(uint seed) => TornadoPlan.Natural(seed, Kind, Target(seed));

    private static TornadoPlan Summon(uint seed, out double yaw)
    {
        yaw = new Rng(seed + 200000).Range(0, 360);
        return TornadoPlan.Summon(seed, Kind, Target(seed), yaw);
    }

    // Closest approach of the path to a point, sampled every 0.1 s of its life.
    private static (double distance, double age) Closest(TornadoPlan plan, Point2 p)
    {
        double best = double.MaxValue, age = 0;
        for (double t = 0; t <= plan.Life; t += 0.1)
        {
            double d = plan.Path.At(t).DistanceTo(p);
            if (d < best) { best = d; age = t; }
        }
        return (best, age);
    }

    private sealed class Range
    {
        private readonly List<double> _v = new List<double>();
        internal void Add(double v) => _v.Add(v);
        internal int Count => _v.Count;
        internal double Min => _v.DefaultIfEmpty(1).Min();
        internal double Max => _v.DefaultIfEmpty(0).Max();
        internal double Median => _v.DefaultIfEmpty(0).OrderBy(x => x).ElementAt(_v.Count / 2);
        public override string ToString() => $"{Min:0.##} / {Median:0.##} / {Max:0.##}";
    }

    private static void B1B2()
    {
        Range height = new Range(), speed = new Range(), arrival = new Range(), power = new Range(), start = new Range(),
              closest = new Range(), missError = new Range(), ageError = new Range();
        int direct = 0, near = 0, close = 0, outside = 0;
        for (uint seed = 0; seed < Seeds; seed++)
        {
            var plan = Natural(seed);
            var target = Target(seed);
            height.Add(plan.Height);
            speed.Add(plan.Path.Speed);
            arrival.Add(plan.Path.ArrivalAge);
            power.Add(LifeCurve.At(plan, plan.Path.ArrivalAge).Power);
            start.Add(plan.Path.Start.DistanceTo(target));
            var c = Closest(plan, target);
            closest.Add(c.distance);
            missError.Add(c.distance - plan.Miss);
            ageError.Add(c.age - plan.PlannedArrival);
            double share = plan.Miss / plan.Height;
            if (share <= Spec.DirectMissMax) direct++;
            else if (share <= Spec.NearMissMax) near++;
            else close++;
            if (!PathBuilder.InBounds(plan.Path)) outside++;
        }
        Console.WriteLine("natural, min / median / max over " + Seeds + " seeds");
        Check("B1 peak height", height.Min >= Spec.HeightMin && height.Max <= Spec.HeightMin + Spec.HeightRange, height + " m");
        Check("B1 speed", speed.Min >= Spec.SpeedMinRandom && speed.Max <= Spec.SpeedMaxRandom, speed + " m/s");
        Check("B1 power at arrival", power.Min >= 0.94, power.ToString());
        if (Kind == TornadoKind.Normal)
            Check("M1 arrival", arrival.Min >= Spec.ArrivalMin - 1e-6 && arrival.Max <= Spec.ArrivalMax + 1e-6, arrival + " s after touchdown");
        else Console.WriteLine($"info arrival {arrival} s after touchdown");
        Check("B2 start distance", start.Min >= Spec.StartMinRandom - 1e-6 && start.Max <= Spec.StartMaxRandom + 1e-6, start + " m");
        Check("B2 closest minus planned miss", missError.Min > -3 && missError.Max < 3, missError + " m, closest " + closest);
        Check("B2 age of closest minus planned", ageError.Min > -2 && ageError.Max < 2, ageError + " s");
        double d = 100.0 * direct / Seeds, n = 100.0 * near / Seeds, cl = 100.0 * close / Seeds;
        Check("B2 shares", Math.Abs(d - 100 * Spec.DirectShare) <= 4 && Math.Abs(n - 100 * Spec.NearShare) <= 4
              && Math.Abs(cl - 100 * (1 - Spec.DirectShare - Spec.NearShare)) <= 4, $"{d:0.0}/{n:0.0}/{cl:0.0} %");
        Check("path stays in the world", outside == 0, outside + " leave it");
    }

    private static void Summoned()
    {
        Range speed = new Range(), arrival = new Range(), power = new Range(), start = new Range(), angle = new Range(),
              missError = new Range(), ageError = new Range(), life = new Range();
        for (uint seed = 0; seed < Seeds; seed++)
        {
            var plan = Summon(seed, out var yaw);
            var p = Target(seed);
            var s = plan.Path.Start;
            speed.Add(plan.Path.Speed);
            arrival.Add(plan.Path.ArrivalAge);
            life.Add(plan.Life);
            power.Add(LifeCurve.At(plan, plan.Path.ArrivalAge).Power);
            start.Add(s.DistanceTo(p));
            double bearing = Math.Atan2(s.X - p.X, s.Z - p.Z) * 180 / Math.PI;
            angle.Add(Math.Abs(((bearing - yaw) % 360 + 540) % 360 - 180));
            var c = Closest(plan, p);
            missError.Add(c.distance - plan.Miss);
            ageError.Add(c.age - plan.PlannedArrival);
        }
        Console.WriteLine("summoned");
        Check("B1 speed", speed.Min >= Spec.SpeedMinSummoned && speed.Max <= Spec.SpeedMaxSummoned, speed + " m/s");
        Check("B1 power at arrival", power.Min >= 0.94, power.ToString());
        Check("B7 start distance", start.Min >= Spec.StartMinSummoned - 1e-6 && start.Max <= Spec.StartMaxSummoned + 1e-6, start + " m");
        Check("B7 angle off the view goes all the way round", angle.Min < 5 && angle.Max > 175 && Math.Abs(angle.Median - 90) < 6, angle + " deg");
        Check("B2 closest minus planned miss", missError.Min > -3 && missError.Max < 3, missError + " m");
        Check("B2 age of closest minus planned", ageError.Min > -2 && ageError.Max < 2, ageError + $" s; arrival {arrival}, life {life}");
    }

    private static void B3()
    {
        int different = 0;
        for (uint seed = 0; seed < Seeds; seed++)
        {
            foreach (bool summoned in new[] { false, true })
            {
                var a = summoned ? Summon(seed, out _) : Natural(seed);
                var b = summoned ? Summon(seed, out _) : Natural(seed);
                var moved = new Point2(Target(seed).X + 25, Target(seed).Z - 40);
                a.ReAim(moved, true);
                b.ReAim(moved, true);
                if (!a.Path.Points.SequenceEqual(b.Path.Points) || !a.Path.Arc.SequenceEqual(b.Path.Arc)
                    || a.Life != b.Life || a.Height != b.Height
                    || !LifeCurve.At(a, a.Life * 0.7).Equals(LifeCurve.At(b, b.Life * 0.7))) different++;
            }
        }
        Check("B3 same seed, same tornado", different == 0, different + " differ");
    }

    private static void ReAim()
    {
        // Walking, running, driving and faster, for the whole buildup.
        foreach (double pace in new[] { 3.0, RunSpeed, 12, 16 })
        foreach (bool summoned in new[] { false, true })
        {
            Range power = new Range(), soon = new Range();
            Range over = new Range(), live = new Range(), shift = new Range(), arrival = new Range();
            int kept = 0, outside = 0, late = 0, unwanted = 0;
            for (uint seed = 0; seed < Seeds; seed++)
            {
                var plan = summoned ? Summon(seed, out _) : Natural(seed);
                var p = Target(seed);
                double way = new Rng(seed + 300000).Range(0, 2 * Math.PI);
                double walked = pace * plan.Buildup;
                var at = new Point2(p.X + walked * Math.Cos(way), p.Z + walked * Math.Sin(way));
                var start = plan.Path.Start;
                double distance = start.DistanceTo(at);
                bool wanted = distance <= Spec.RetargetMax && distance > plan.Miss
                              && distance >= (summoned ? Spec.RetargetMinSummoned : Spec.RetargetMin);
                bool aimed = plan.ReAim(at, true);
                if (!aimed) kept++;
                if (aimed != wanted) unwanted++;
                shift.Add(plan.Path.Start.DistanceTo(start));
                var c = Closest(plan, at);
                if (aimed) over.Add(c.distance - plan.Miss);
                arrival.Add(plan.Path.ArrivalAge);
                if (plan.Path.ArrivalAge > plan.Life - plan.Dissipation) late++;
                // under 10 s after touchdown there is no time to grow
                (plan.Path.ArrivalAge >= 10 ? power : soon).Add(LifeCurve.At(plan, plan.Path.ArrivalAge).Power);
                if (!PathBuilder.InBounds(plan.Path)) outside++;
                // and to a player who never stops walking
                double best = double.MaxValue;
                for (double t = 0; t <= plan.Life; t += 0.1)
                {
                    double w = pace * (plan.Buildup + t);
                    best = Math.Min(best, plan.Path.At(t).DistanceTo(new Point2(p.X + w * Math.Cos(way), p.Z + w * Math.Sin(way))));
                }
                live.Add(best);
            }
            string name = $"{(summoned ? "summoned" : "natural")} {pace} m/s";
            Check($"M1 {name} never arrives while dissipating", late == 0, $"{late} of {Seeds}, re-aimed {Seeds - kept}");
            Check($"M1 {name} full power on arrival", power.Min >= 0.94,
                  $"{power}; {soon.Count} arrive within 10 s" + (soon.Count > 0 ? $", power {soon}" : ""));
            Check($"M1 {name} closest minus miss, to the place at touchdown", over.Max <= 15 && unwanted == 0, over + " m");
            Check($"M1 {name} start unchanged", shift.Max < 1e-6, $"moved at most {shift.Max:0.######} m; old path kept {kept}");
            Console.WriteLine($"info {name} re-aimed arrival {arrival} s, {outside} leave the world; " +
                              $"closest to a player still walking {live} m");
        }
        var one = Natural(1);
        var far = new Point2(one.Path.Start.X + Spec.RetargetMax + 1, one.Path.Start.Z);
        var old = one.Path;
        Check("M1 over 400 m keeps the path", !one.ReAim(far, true) && one.Path == old, Spec.RetargetMax + 1 + " m");
        Check("M1 only once", !one.ReAim(Target(1), true) && one.Path == old, "second call");
        var two = Natural(2);
        old = two.Path;
        Check("M1 invalid target keeps the path", !two.ReAim(Target(2), false) && two.Path == old, "invalid");
    }

    // For a player who stands where they were: when the pull first reaches them, and how long running out takes if they
    // wait for the axis to be nearest (the deepest they get).
    private static void Escape()
    {
        foreach (bool summoned in new[] { false, true })
        {
            Range warning = new Range(), run = new Range(), best = new Range();
            int never = 0;
            for (uint seed = 0; seed < Seeds; seed++)
            {
                var plan = summoned ? Summon(seed, out _) : Natural(seed);
                var p = Target(seed);
                double reached = double.NaN;
                for (double t = 0; t <= plan.Life && double.IsNaN(reached); t += 0.1)
                {
                    var s = LifeCurve.At(plan, t);
                    if (plan.Path.At(t).DistanceTo(p) <= LifeCurve.PullRadius(plan, s)) reached = t;
                }
                if (double.IsNaN(reached)) { never++; continue; }
                warning.Add(plan.Buildup + reached);
                reached = Math.Max(reached, Closest(plan, p).age);
                // Run one way until outside the pull: straight away from the axis, or the best of 16 ways.
                var from = plan.Path.At(reached);
                run.Add(RunOut(plan, p, reached, Math.Atan2(p.Z - from.Z, p.X - from.X)));
                double quickest = 60;
                for (int i = 0; i < 16; i++) quickest = Math.Min(quickest, RunOut(plan, p, reached, i * Math.PI / 8));
                best.Add(quickest);
            }
            string name = summoned ? "summoned" : "natural";
            // The plan sets no limit; this only says nobody who runs is held.
            Check($"escape {name}", run.Max < (Kind == TornadoKind.Super ? 40 : 30), $"pull arrives {warning} s after the start; from the deepest point at " +
                  $"{RunSpeed} m/s, out in {run} s running away from the axis, {best} s the best way; never reached {never}");
        }
    }

    // To the numbers and points the wire would carry (floats, and points to 0.1 m) and back.
    private static void Rebuild()
    {
        double worst = 0, worstState = 0;
        int longest = 0;
        for (uint seed = 0; seed < Seeds; seed++)
        {
            foreach (bool summoned in new[] { false, true })
            {
                var plan = summoned ? Summon(seed, out _) : Natural(seed);
                if (seed % 2 == 0) plan.ReAim(new Point2(Target(seed).X + 40, Target(seed).Z + 30), true);
                var v = plan.Values();
                v.Height = (float)v.Height; v.Buildup = (float)v.Buildup; v.Life = (float)v.Life; v.Growth = (float)v.Growth;
                v.Dissipation = (float)v.Dissipation; v.Speed = (float)v.Speed; v.Arrival = (float)v.Arrival;
                var samples = plan.Path.Sample()
                    .Select(p => new Point2((short)Math.Round(p.X * 10) / 10.0, (short)Math.Round(p.Z * 10) / 10.0)).ToArray();
                longest = Math.Max(longest, samples.Length);
                var other = TornadoPlan.FromValues(v, samples);
                for (double age = -plan.Buildup; age <= plan.Life; age += 0.5)
                {
                    worst = Math.Max(worst, plan.Path.At(age).DistanceTo(other.Path.At(age)));
                    foreach (var (x, y) in Values(plan, LifeCurve.At(plan, age))
                                 .Zip(Values(other, LifeCurve.At(other, age)), (x, y) => (x, y)))
                        worstState = Math.Max(worstState, Math.Abs(x.value - y.value));
                }
            }
        }
        Check("rebuilt from values and points", worst <= 0.5 && worstState < 0.001,
              $"position off at most {worst:0.00} m, curves {worstState:0.000000}; up to {longest} points");
    }

    private static void Rolls()
    {
        foreach (double chance in new[] { KindRoll.RandomEventChance })
        {
            int supers = 0;
            for (uint seed = 0; seed < Seeds; seed++)
                if (KindRoll.Pick(seed, chance) == TornadoKind.Super) supers++;
            double share = 100.0 * supers / Seeds;
            Check("KindRoll share", Math.Abs(share - 100 * chance) <= 1.5, $"{share:0.0} % for {100 * chance:0} %");
        }
    }

    // A normal tornado is the same whether or not its kind was rolled.
    private static void Unchanged()
    {
        int different = 0;
        for (uint seed = 0; seed < Seeds; seed++)
        {
            var before = Natural(seed).Path.Points;
            KindRoll.Pick(seed, KindRoll.RandomEventChance);
            if (!before.SequenceEqual(Natural(seed).Path.Points)) different++;
        }
        Check("normal plans unchanged by KindRoll", different == 0, different + " differ");
    }

    // Standing still for 10 s after touchdown, then leaving sideways at 5 m/s, gets a player out of a supertornado.
    private static void SuperSpare()
    {
        foreach (bool summoned in new[] { false, true })
        {
            var spare = new Range();
            for (uint seed = 0; seed < Seeds; seed++)
            {
                var plan = summoned ? Summon(seed, out _) : Natural(seed);
                // The lift: someone moving is not pushed outside it.
                double r = plan.Spec.InnerFactor * plan.Height;
                spare.Add((plan.Path.Start.DistanceTo(Target(seed)) - r) / plan.Path.Speed - 10 - (r + 10) / 5);
            }
            Check($"escape formula {(summoned ? "summoned" : "natural")}", spare.Min >= 0, $"spare {spare} s");
        }
    }

    // No supertornado starts near any player, and a summon that can't avoid it says so.
    private static void StartRule()
    {
        int near = 0, told = 0;
        for (uint seed = 0; seed < 200; seed++)
        {
            var p = Target(seed);
            var players = new[] { p, new Point2(p.X + 320, p.Z) };
            var natural = TornadoPlan.Natural(seed, TornadoKind.Super, p, players: players);
            if (natural.Path.Faults < PathBuilder.TooCloseFault && natural.Path.Start.DistanceTo(players[1]) < 250) near++;
            var summon = TornadoPlan.Summon(seed, TornadoKind.Super, p, 90, players: players);
            if (summon.Path.Faults < PathBuilder.TooCloseFault && summon.Path.Start.DistanceTo(players[1]) < 210) near++;
            var ring = new List<Point2>();
            for (int i = 0; i < 8; i++)
                ring.Add(new Point2(p.X + 280 * Math.Cos(i * Math.PI / 4), p.Z + 280 * Math.Sin(i * Math.PI / 4)));
            if (TornadoPlan.Summon(seed, TornadoKind.Super, p, 90, players: ring).Path.Faults >= PathBuilder.TooCloseFault) told++;
        }
        Check("start rule", near == 0 && told == 200, $"{near} near starts unflagged; {told} of 200 boxed-in summons flagged");
    }

    private static double RunOut(TornadoPlan plan, Point2 p, double from, double way)
    {
        for (double t = 0; t <= 60; t += 0.1)
        {
            var q = new Point2(p.X + Math.Cos(way) * RunSpeed * t, p.Z + Math.Sin(way) * RunSpeed * t);
            var s = LifeCurve.At(plan, from + t);
            if (plan.Path.At(from + t).DistanceTo(q) > LifeCurve.PullRadius(plan, s)) return t;
        }
        return 60;
    }

    private static void Terrain()
    {
        // Sea west of x = 0: no start should be there when there's land to start on.
        TerrainProbe coast = (double x, double z, out double h) => { h = x < 0 ? 0 : 20; return true; };
        int wet = 0, edge = 0;
        for (uint seed = 0; seed < 200; seed++)
        {
            var plan = TornadoPlan.Natural(seed, Kind, new Point2(60, 0), coast);
            if (plan.Path.Start.X < 0) wet++;
            var corner = TornadoPlan.Natural(seed, Kind, new Point2(1280, 1280));
            // only the stretch past the player may be cut, so the pass itself is still there
            if (!PathBuilder.InBounds(corner.Path)) edge++;
            if (corner.Path.Arc[corner.Path.Arc.Length - 1] < corner.Path.ClosestArc) _failed++;
        }
        Check("starts on land by a coast", wet == 0, wet + " of 200 at sea");
        Console.WriteLine($"info player 20 m from the walls' margin: {edge} of 200 paths leave it before reaching them");
        int calls = 0;
        var seen = TornadoPlan.Summon(1, TornadoKind.Normal, new Point2(0, 0), 0, null, path => { calls++; return false; });
        Check("nothing clear: 32 variants, then the best", calls == 32 && seen.Path.Faults == 1, $"{calls} calls, faults {seen.Path.Faults}");
    }

    private static IEnumerable<(string name, double value)> Values(TornadoPlan plan, LifeState s)
    {
        yield return ("height", s.Height / plan.Height);
        yield return ("length", s.Length);
        yield return ("width", s.Width);
        yield return ("power", s.Power);
        yield return ("cloud", s.Cloud);
        yield return ("wind", s.Wind);
        yield return ("wobble", s.Wobble / 2.5);
        yield return ("tint", s.Tint);
        yield return ("cow", s.Cow);
        yield return ("rings2", s.Rings2);
        yield return ("rings", s.Rings);
        yield return ("ringsTop", s.RingsTop);
        yield return ("rings3", s.Rings3);
        yield return ("lift", s.FunnelLift / LifeState.MeshTop);
    }

    private static double _worstStep;
    private static string _worstName = "";
    private static int _badSwitch;
    private static double _worstTop;

    private static void Step(TornadoPlan plan, LifeState a, LifeState b)
    {
        foreach (var (x, y) in Values(plan, a).Zip(Values(plan, b), (x, y) => (x, y)))
        {
            double step = Math.Abs(x.value - y.value);
            if (step > _worstStep) { _worstStep = step; _worstName = x.name; }
        }
        // A renderer may only switch where there's nothing to see: a stub in the cloud, or a ring at its smallest.
        if (a.FunnelVisible != b.FunnelVisible && Math.Max(a.Length, b.Length) > 0.03 + 0.05) _badSwitch++;
        foreach (var (x, y) in new[] { (a.Rings2, b.Rings2), (a.Rings, b.Rings), (a.RingsTop, b.RingsTop), (a.Rings3, b.Rings3) })
            if (LifeState.RingVisible(x) != LifeState.RingVisible(y) && Math.Max(x, y) > 0.05) _badSwitch++;
        double top = b.FunnelLift + LifeState.MeshTop * b.Length;
        _worstTop = Math.Max(_worstTop, Math.Abs(top / LifeState.MeshTop - 1));
    }

    private static void B5()
    {
        int left = 0;
        for (uint seed = 0; seed < 400; seed++)
        {
            foreach (var (summoned, pace) in new[] { (false, 0.0), (true, 0.0), (false, 3), (true, 3), (false, 8), (true, 8), (false, 12), (true, 12) })
            {
                var plan = summoned ? Summon(seed, out _) : Natural(seed);
                if (pace > 0)
                {
                    double way = new Rng(seed + 300000).Range(0, 2 * Math.PI), walked = pace * plan.Buildup;
                    plan.ReAim(new Point2(Target(seed).X + walked * Math.Cos(way), Target(seed).Z + walked * Math.Sin(way)), true);
                }
                var previous = LifeCurve.At(plan, -plan.Buildup - Frame);
                for (double age = -plan.Buildup; age <= plan.Life + 1; age += Frame)
                {
                    var now = LifeCurve.At(plan, age);
                    Step(plan, previous, now);
                    previous = now;
                }
                if (Left(previous)) left++;

                // Stopped at buildup x 0.5, growth q 0.5, in the hold, and dissipation z 0.3.
                double hold = plan.Life - plan.Dissipation;
                foreach (double age in new[] { -plan.Buildup / 2, plan.Growth / 2, (plan.Growth + hold) / 2,
                                               hold + 0.3 * plan.Dissipation })
                {
                    var from = LifeCurve.At(plan, age);
                    var last = from;
                    for (double t = 0; t <= LifeCurve.EndSeconds(plan) + Frame; t += Frame)
                    {
                        var now = LifeCurve.EndEarly(plan, from, t);
                        Step(plan, last, now);
                        last = now;
                    }
                    if (Left(last) || last.Phase != TornadoPhase.Gone) left++;
                }
            }
        }
        Check("B5 largest step between frames at 30 fps", _worstStep <= 0.05, $"{_worstStep * 100:0.00} % ({_worstName})");
        Check("B5 renderers switch only when small", _badSwitch == 0, _badSwitch + " bad switches");
        Check("B5 funnel top", _worstTop <= 0.01, $"{_worstTop * 100:0.000} % off");
        Check("B5 nothing left at the end", left == 0, left + " with something left");
    }

    private static bool Left(LifeState s) =>
        s.FunnelVisible || s.Power > 0 || s.Cloud > 1e-9 || s.Wind > 1e-9 || s.Rings2 + s.Rings + s.RingsTop + s.Rings3 > 0;
}
