using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;

/// <summary>Players on foot and shelter, without the game: the forces (B70, B71), getting away (B72), the states (B74, B76),
/// the shelter (B75) and where a throw comes down (B77).</summary>
internal static class PlayerTests
{
    private const double G = 19.62, Dt = 0.02;
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        B70();
        B71();
        B72Ring();
        ReachTests.Run(check);
        SirenTests.Run(check);
        B74();
        B75();
        B76();
        B77();
        AtTheEdge();
        NoKnockout();
        ClaimedElsewhere();
        Occupied();
        Swimmers();
    }

    // In a flood (B700 to B707): floating counts as standing for the pull, and a rule that keeps them safe is told.
    private static void Swimmers()
    {
        var t = Twisting(45);
        double inner = Catch.LiftRadius(CatchKind.Player, t), drag = Catch.PullRadius(CatchKind.Player, t);
        var afloat = new PlayerFacts { Position = new V3((inner + drag) / 2, 1, 0), Afloat = true };
        var hanging = afloat;
        hanging.Afloat = false;
        PlayerMove Step(PlayerFacts f, PlayerEntry e = null, Func<bool> knockout = null) =>
            PlayerRules.Step(e ?? new PlayerEntry(700), f, One(t), 0, knockout ?? (() => true));

        _check("B700 afloat and still in the drag: pulled; in the air there, not",
               Step(afloat).Act == PlayerAct.Outer && Step(hanging).Act == PlayerAct.Nothing, $"{Step(afloat).Act}, {Step(hanging).Act}");

        var close = afloat;
        close.Position = new V3(inner / 2, 1, 0);
        var taken = Step(close);
        _check("B701 afloat inside the lift ring: lifted", taken.Act == PlayerAct.Lift && taken.Grabbed, $"{taken.Act}");

        var down = afloat;
        down.KnockedOut = true;
        var claimed = afloat;
        claimed.Claimed = true;
        var seated = afloat;
        seated.Seated = true;
        var roofed = new PlayerEntry(702);
        roofed.Read("a roof");
        _check("B702 afloat but knocked out, sheltered, claimed or seated: not pulled",
               new[] { Step(down), Step(afloat, roofed), Step(claimed), Step(seated) }.All(m => m.Act == PlayerAct.Nothing), "");

        double Closed(bool water)
        {
            var e = new PlayerEntry(703);
            var p = new V3(45, 1, 0);
            var v = default(V3);
            for (int step = 0; step < 100; step++)
            {
                var facts = new PlayerFacts { Position = p, Afloat = true };
                var a = default(V3);
                if (PlayerRules.Step(e, facts, One(t), step * Dt, () => true).Act == PlayerAct.Outer)
                    a = Catch.Outer(CatchKind.Player, t, p, v, G);
                if (water)
                {
                    var w = Disasters.Weather.PeopleRules.Push(0.7, default, 0, new Disasters.Weather.V3(v.X, 0, v.Z), G);
                    a += new V3(w.X, 0, w.Z);
                }
                v += a.Flat * Dt;
                p += v * Dt;
            }
            return 45 - Catch.Distance(t, p);
        }
        double dry = Closed(false), wet = Closed(true);
        _check("B703 still water takes little of the pull: 85 % and 8 m or more in 2 s", wet >= 0.85 * dry && wet >= 8,
               $"{wet:F1} m against {dry:F1} m");

        var trough = new PlayerFacts { Position = new V3(5, -8, 0), Afloat = true };
        var under = trough;
        under.Afloat = false;
        under.Grounded = true;
        _check("B704 afloat in a trough under the foot: lifted; on land that low, not",
               Step(trough).Act == PlayerAct.Lift && Step(under).Act == PlayerAct.Nothing, $"{Step(trough).Act}, {Step(under).Act}");

        var safe = new PlayerFacts { Position = new V3((inner + drag) / 2, 1, 0), Grounded = true, NoKnockout = true };
        var away = safe;
        away.Position = new V3(drag + 20, 1, 0);
        var told = Step(safe);
        _check("B705 No knockouts in the drag: nothing, and why; out of reach, no word",
               told.Act == PlayerAct.Nothing && told.Kept != null && told.Kept.Contains("No knockouts") && Step(away).Kept == null,
               $"{told.Act}, '{told.Kept}', '{Step(away).Kept}'");

        var refused = Step(new PlayerFacts { Position = new V3(5, 1, 0), Grounded = true }, knockout: () => false);
        _check("B706 a refused knockout moves nobody, and says why",
               refused.Act == PlayerAct.Nothing && refused.Kept != null && refused.Kept.Contains("refused"), $"{refused.Act}, '{refused.Kept}'");

        var ring = Warning.Ring(new Twister { Height = 0.6 * 78 }, TornadoPlan.Summon(7, TornadoKind.Normal, new Point2(0, 0), 0, height: 78));
        var still = new PlayerFacts { Position = new V3(60, 1, 0), Afloat = true };
        var light = PlayerRules.LightPush(new PlayerEntry(707), still, ring, 1);
        still.NoKnockout = true;
        _check("B707 the warning pushes a still swimmer a little, not with No knockouts",
               light.Length > 0 && light.Length <= 3.01 && PlayerRules.LightPush(new PlayerEntry(707), still, ring, 1).Length == 0,
               $"{light.Length:F2} m/s2");
    }

    private static void Occupied()
    {
        var super = Twisting(160);
        var car = Catch.Row(CatchKind.Occupied);
        _check("the occupied row: pull and lift", Math.Abs(Catch.PullRadius(CatchKind.Occupied, Twisting(45)) - 1.2 * 45) < 1e-9
            && Math.Abs(Catch.LiftRadius(CatchKind.Occupied, Twisting(45)) - 0.45 * 45) < 1e-9
            && Math.Abs(Catch.PullRadius(CatchKind.Occupied, super) - 0.60 * 160) < 1e-9 && Math.Abs(Catch.LiftRadius(CatchKind.Occupied, super) - 0.27 * 160) < 1e-9
            && car.Rest == 8 && car.SpinFrom == 0.5 && car.SpinTo == 1, "1.2 and 0.45 h, super 0.60 and 0.27 h");
        var thrown = Catch.Throw(CatchKind.Occupied, 2, new V3(1, 0, 0));
        _check("the occupied row: thrown 8 out, 2 up", Math.Abs(thrown.X - 8) < 1e-9 && Math.Abs(thrown.Y - 2) < 1e-9, $"({thrown.X}, {thrown.Y})");
        var tall = Twisting(520);
        _check("a super throws a car with a driver at 70 to 100 metres",
            !Catch.HighEnough(CatchKind.Occupied, super, new V3(0, 69, 0), 0) && Catch.HighEnough(CatchKind.Occupied, super, new V3(0, 70, 0), 0)
            && !Catch.HighEnough(CatchKind.Occupied, tall, new V3(0, 99, 0), 1) && Catch.HighEnough(CatchKind.Occupied, tall, new V3(0, 100.01, 0), 1), "");
        var strong = super;
        strong.Strength = 1;
        var at = new V3(50, 1, 0);
        var push = Catch.Outer(CatchKind.Occupied, super, at, default, G);
        _check("a super pulls a car with a driver no harder than a 70 m one, and takes 0.6 of its weight at most",
            (push - Catch.Outer(CatchKind.Occupied, strong, at, default, G)).Length < 1e-9 && push.Flat.Length <= 18 + 1e-9
            && push.Y <= 0.6 * G + 1e-9 && push.Y > 0, $"{push.Flat.Length:F1} m/s2 sideways, {push.Y:F1} up");
    }

    private static void NoKnockout()
    {
        var said = new List<string>();
        var rule = new NoKnockoutRule(() => typeof(FakeCheats), said.Add);
        FakeCheats.Value = false;
        FakeCheats.Asked = 0;
        bool off = rule.On(0);
        FakeCheats.Value = true;
        bool cached = rule.On(0.9), on = rule.On(1.0);
        _check("No knockout is read from the Cheats Menu's class, once a second",
            !off && !cached && on && FakeCheats.Asked == 2 && said.Count == 0, $"off {off}, at 0.9 s {cached}, at 1 s {on}, {FakeCheats.Asked} asks");

        foreach (var (name, find) in new (string, Func<Type>)[]
                 {
                     ("not installed", () => null), ("no such method", () => typeof(string)),
                     ("no such rule", () => typeof(FakeOtherCheats)), ("the lookup throws", () => throw new TypeLoadException("gone")),
                     ("the rule throws", () => typeof(FakeBrokenCheats)),
                 })
        {
            said.Clear();
            rule.Rules = find;
            bool any = rule.On(0) | rule.On(1.5) | rule.On(3);
            _check($"No knockout with {name}: off, logged once", !any && said.Count == 1, $"{said.Count} lines");
        }

        // Every place round a tornado, the outer ring first, without one knockout ever tried.
        int acts = 0, tries = 0;
        foreach (double height in new[] { 25.0, 45, 160 })
        {
            var t = Twisting(height);
            var e = new PlayerEntry(1);
            for (double d = Catch.PullRadius(CatchKind.Player, t) + 2, now = 0; d > 0; d -= 0.5, now += Dt)
                if (PlayerRules.Step(e, new PlayerFacts { Position = new V3(d, 1, 0), Grounded = true, NoKnockout = true }, One(t), now,
                                     () => { tries++; return true; }).Act != PlayerAct.Nothing) acts++;
        }
        _check("No knockout: never pushed, the outer ring included", acts == 0 && tries == 0, $"{acts} acts, {tries} knockouts tried");

        var near = new PlayerFacts { Position = new V3(5, 1, 0), Grounded = true };
        var up = Up(Twisting(45), near, out var air);
        air.NoKnockout = true;
        var move = PlayerRules.Step(up, air, One(Twisting(45)), 0.5, () => true);
        _check("No knockout switched on in mid-air: let go", move.Act == PlayerAct.Nothing && up.State == PlayerState.Free, move.Act.ToString());
    }

    // Another mod holds them, or "No knockout" does: what that means for a claim of ours.
    private static void ClaimedElsewhere()
    {
        int acts = 0, tries = 0, light = 0;
        foreach (double height in new[] { 25.0, 45, 160 })
        {
            var t = Twisting(height);
            var e = new PlayerEntry(1);
            for (double d = Catch.PullRadius(CatchKind.Player, t) + 2, now = 0; d > 0; d -= 0.5, now += Dt)
            {
                var facts = new PlayerFacts { Position = new V3(d, 1, 0), Grounded = true, Claimed = true };
                if (PlayerRules.Step(e, facts, One(t), now, () => { tries++; return true; }).Act != PlayerAct.Nothing) acts++;
                if (PlayerRules.LightPush(e, facts, t, 1).Length > 0) light++;
            }
        }
        _check("B379 a claimed player is never picked up or pushed", acts == 0 && tries == 0 && light == 0,
               $"{acts} acts, {tries} knockouts tried, {light} light pushes");

        var near = new PlayerFacts { Position = new V3(5, 1, 0), Grounded = true };
        var up = Up(Twisting(45), near, out var air);
        air.Claimed = true;
        var carried = PlayerRules.Step(up, air, One(Twisting(45)), 0.5, () => true);
        bool kept = carried.Act == PlayerAct.Lift && up.State == PlayerState.Lifted;
        var thrown = PlayerRules.Step(up, air, One(Twisting(45)), 100, () => true);
        _check("B380 claimed while already lifted: still carried and thrown", kept && thrown.Act == PlayerAct.Throw, $"{carried.Act}, then {thrown.Act}");

        var protectedOne = new PlayerEntry(2);
        bool lifted = false;
        for (double d = 20, now = 0; d > 0; d -= 0.5, now += Dt)
        {
            PlayerRules.Step(protectedOne, new PlayerFacts { Position = new V3(d, 1, 0), Grounded = true, NoKnockout = true }, One(Twisting(45)), now, () => true);
            lifted |= protectedOne.State == PlayerState.Lifted;
        }
        var aloft = Up(Twisting(45), near, out var off);
        off.NoKnockout = true;
        PlayerRules.Step(aloft, off, One(Twisting(45)), 0.5, () => true);
        _check("B381 No knockout: never lifted, and free in the step it comes on in the air",
               !lifted && aloft.State == PlayerState.Free, $"lifted {lifted}, then {aloft.State}");
    }

    private static Twister Twisting(double height, double x = 0, double z = 0) => new Twister
    {
        Foot = new V3(x, 0, z), Height = height, Width = 1, Power = 1, Strength = Math.Sqrt(height / 70), Super = height > 125,
    };

    private static List<Pulling> One(Twister t, int id = 1) => new List<Pulling> { new Pulling { Id = id, Twister = t } };

    // The edge of the map: nobody past it is picked up, and one carried across it is let go once.
    private static void AtTheEdge()
    {
        var out_ = new PlayerEntry(78);
        int grabs = 0, pushes = 0;
        for (int step = 0; step < 500; step++)
        {
            var move = PlayerRules.Step(out_, new PlayerFacts { Position = new V3(1500, 1, 0), Grounded = true },
                                        One(Twisting(45, 1470)), step * Dt, () => true);
            if (move.Grabbed) grabs++;
            if (move.Act == PlayerAct.Outer) pushes++;
        }
        _check("M1 past the edge: not grabbed, not pushed", grabs == 0 && pushes == 0, $"{grabs} grabs, {pushes} pushes");

        var e = new PlayerEntry(79);
        var facts = new PlayerFacts { Position = new V3(1470, 1, 0), Grounded = true };
        var tornado = One(Twisting(45, 1470));
        int picked = 0, freed = 0;
        if (PlayerRules.Step(e, facts, tornado, 0, () => true).Grabbed) picked++;
        facts.KnockedOut = true;
        facts.Position = new V3(1496, 1, 0);
        for (int step = 1; step < 500; step++)
        {
            var before = e.State;
            var move = PlayerRules.Step(e, facts, tornado, step * Dt, () => true);
            if (move.Grabbed) picked++;
            if (before == PlayerState.Lifted && e.State == PlayerState.Free) freed++;
        }
        _check("M1 carried over the edge: let go once, not grabbed again", picked == 1 && freed == 1 && e.State == PlayerState.Free,
               $"{picked} grabs, let go {freed} times, {e.State}");
    }

    private static void B70()
    {
        bool none = true;
        foreach (double height in new[] { 25.0, 45, 70, 160 })
        {
            var t = Twisting(height);
            double edge = Catch.PullRadius(CatchKind.Player, t);
            for (double d = 0.1; d < edge; d += edge / 17)
                foreach (double up in new[] { -15.0, 0, 8 })
                    none &= Catch.Outer(CatchKind.Player, t, new V3(d, 1, 0), new V3(3, up, -2), G).Y == 0;
        }
        _check("B70 no vertical force on a player in the outer ring", none, "rising, falling, standing; 25 to 160 m");

        var super = Twisting(160);
        var strong = super;
        strong.Strength = 1;
        var at = new V3(60, 1, 0);
        _check("B70 a super pushes a player no harder than a 70 m one",
            (Catch.Outer(CatchKind.Player, super, at, default, G) - Catch.Outer(CatchKind.Player, strong, at, default, G)).Length < 1e-9,
            $"strength {super.Strength:F2}");

        // The outer pull of props and cars as it was before the row fields.
        double worst = 0;
        var rng = new Rng(70);
        for (int i = 0; i < 3000; i++)
        {
            var t = Twisting(rng.Range(15, 160), rng.Range(-20, 20), rng.Range(-20, 20));
            var kind = (CatchKind)(i % 3);
            var p = new V3(rng.Range(-60, 60), 1, rng.Range(-60, 60));
            var v = new V3(rng.Range(-20, 20), rng.Range(-20, 20), rng.Range(-20, 20));
            var got = Catch.Outer(kind, t, p, v, G);
            double reach = Catch.PullRadius(kind, t);
            var to = (t.Foot - p).Flat;
            double d = to.Length, s = t.Strength;
            var want = default(V3);
            if (d <= reach)
            {
                var inward = to * (1 / d);
                var wanted = inward * (6 + 8 * s) + new V3(inward.Z, 0, -inward.X) * (8 * s);
                want = ((wanted - v.Flat) * 3).Clamped(10 + 18 * s);
                want.Y = G * 0.7 * Math.Min(1, Math.Max(0, 1.5 * (1 - d / reach)));
            }
            worst = Math.Max(worst, (got - want).Length);
        }
        _check("B70 prop and car pulls unchanged", worst < 1e-9, $"largest difference {worst:E1}");
    }

    // A point with ground friction under the shipped rules and forces, passed by a tornado, as sim/forces.py does.
    private static (double peak, double air, double land, double thrownAt, int caught) Fly(double height, double speed)
    {
        var rng = new Rng(5);
        List<double> peaks = new List<double>(), airs = new List<double>(), lands = new List<double>();
        double highest = 0, reach = Catch.PullRadius(CatchKind.Player, Twisting(height));
        for (int i = 0; i < 300; i++)
        {
            var p = new V3(60, 0, rng.Range(-reach, reach));
            var v = default(V3);
            double axis = -60 - reach, peak = 0, air = 0, land = double.NaN;
            var e = new PlayerEntry((uint)(i + 1));
            bool down = false, caught = false;
            for (int step = 0; step < 3000 && double.IsNaN(land); step++)
            {
                axis += speed * Dt;
                var t = Twisting(height, axis);
                t.Velocity = new V3(speed, 0, 0);
                var facts = new PlayerFacts { Position = p, KnockedOut = down, Grounded = p.Y <= 1e-3 };
                var move = PlayerRules.Step(e, facts, One(t), step * Dt, () => down = true);
                var a = default(V3);
                if (move.Act == PlayerAct.Outer) a = Catch.Outer(CatchKind.Player, t, p, v, G);
                else if (move.Act == PlayerAct.Lift) a = Catch.Lifted(CatchKind.Player, t, p, v, 1, e.Spread, G);
                else if (move.Act == PlayerAct.Throw)
                {
                    v += Catch.Throw(CatchKind.Player, t.Strength, Catch.Outward(t, p));
                    highest = Math.Max(highest, p.Y);
                }
                caught |= move.Grabbed;
                double pressed = p.Y <= 1e-3 ? Math.Max(0, G - a.Y) : 0;
                v += (a - new V3(0, G, 0)) * Dt;
                if (p.Y <= 1e-3 && v.Y < 0) v.Y = 0;
                double flat = v.Flat.Length;
                if (flat > 0)
                {
                    double scale = Math.Max(0, flat - 0.6 * pressed * Dt) / flat;
                    v.X *= scale;
                    v.Z *= scale;
                }
                p += v * Dt;
                p.Y = Math.Max(0, p.Y);
                peak = Math.Max(peak, p.Y);
                if (p.Y > 1) air += Dt;
                if (e.State == PlayerState.Thrown && p.Y <= 0.01) land = Catch.Distance(t, p);
            }
            if (!caught) continue;
            peaks.Add(peak);
            airs.Add(air);
            if (!double.IsNaN(land)) lands.Add(land);
        }
        return (Median(peaks), Median(airs), Median(lands), highest, peaks.Count);
    }

    private static double Median(List<double> v) => v.Count == 0 ? double.NaN : v.OrderBy(x => x).ElementAt(v.Count / 2);

    private static bool Within(double got, double want) => Math.Abs(got - want) <= 0.2 * want;

    private static void B71()
    {
        foreach (var (height, speed) in new[] { (25.0, 4.5), (45, 4.5), (70, 4.5), (120, 4.5), (360, 7), (440, 7), (520, 7) })
        {
            var got = Fly(height, speed);
            string detail = $"{got.caught} of 300 caught, up {got.peak:F0} m, {got.air:F1} s in the air, lands {got.land:F0} m out, " +
                            $"highest throw {got.thrownAt:F0} m";
            if (height == 45)
                _check("B71 45 m player row", Within(got.peak, 30) && Within(got.air, 5.4) && Within(got.land, 63), detail + " (want 30, 5.4, 63)");
            else if (height > 125)
                _check($"B71 {height} m super throws far up, never above 141 m", got.caught > 0 && got.thrownAt >= 100 && got.thrownAt <= 141, detail);
            else
                _check($"B71 {height} m player row", got.caught > 0 && got.peak > 10 && !double.IsNaN(got.land), detail);
        }
    }

    // The drag takes someone who stands and someone who runs, and so does the lift.
    private static void B72Ring()
    {
        var t = Twisting(45);
        double inner = Catch.LiftRadius(CatchKind.Player, t), outer = (inner + Catch.PullRadius(CatchKind.Player, t)) / 2;
        PlayerAct Act(double d, bool moving) => PlayerRules.Step(new PlayerEntry(72),
            new PlayerFacts { Position = new V3(d, 1, 0), Grounded = true, Moving = moving }, One(t), 0, () => true).Act;
        _check("B72 standing in the outer ring is pushed", Act(outer, false) == PlayerAct.Outer, $"{Act(outer, false)} at {outer:F0} m");
        _check("B72 moving in the outer ring is too", Act(outer, true) == PlayerAct.Outer, $"{Act(outer, true)}");
        _check("B72 moving inside the lift radius is still lifted", Act(inner / 2, true) == PlayerAct.Lift, $"{Act(inner / 2, true)}");
    }

    private static void B74()
    {
        var t = Twisting(45);
        var near = new PlayerFacts { Position = new V3(5, 1, 0), Grounded = true };

        var e = new PlayerEntry(74);
        var tries = new List<double>();
        int forces = 0;
        for (int step = 0; step < 1000; step++)
        {
            double now = step * Dt;
            var move = PlayerRules.Step(e, near, One(t), now, () => { tries.Add(now); return false; });
            if (move.Act != PlayerAct.Nothing) forces++;
        }
        double closest = tries.Skip(1).Select((at, i) => at - tries[i]).DefaultIfEmpty(0).Min();
        _check("B74 a refused knockout moves nobody", forces == 0 && tries.Count > 1 && closest >= 0.6 - 1e-9,
            $"{forces} force steps in 20 s, {tries.Count} tries at least {closest:F2} s apart");

        var outer = near;
        outer.Position = new V3(40, 1, 0);
        double last = tries.Last();
        bool within = PlayerRules.Step(e, outer, One(t), last + 4.9, () => false).Act == PlayerAct.Nothing;
        bool after = PlayerRules.Step(e, outer, One(t), last + 5.1, () => false).Act == PlayerAct.Outer;
        _check("B74 no outer push for 5 s after a refusal", within && after, $"at 4.9 s none {within}, at 5.1 s pushed {after}");

        var airborne = outer;
        airborne.Grounded = false;
        var down = outer;
        down.KnockedOut = true;
        _check("B74 the outer push only on the ground and awake",
            PlayerRules.Step(new PlayerEntry(1), airborne, One(t), 0, () => true).Act == PlayerAct.Nothing
            && PlayerRules.Step(new PlayerEntry(1), down, One(t), 0, () => true).Act == PlayerAct.Nothing, "");

        foreach (var (name, change) in new (string, Func<PlayerFacts, PlayerFacts>)[]
                 {
                     ("wakes", f => { f.KnockedOut = false; return f; }), ("dies", f => { f.Dead = true; return f; }),
                     ("sits", f => { f.Seated = true; return f; }), ("enters a cutscene", f => { f.InCutscene = true; return f; }),
                     ("is behind a wall", f => { f.Position = new V3(1496, 9, 0); return f; }),
                 })
        {
            var one = Up(t, near, out var air);
            var move = PlayerRules.Step(one, change(air), One(t), 0.5, () => true);
            _check($"B74 {name} in mid-air: let go that step", move.Act == PlayerAct.Nothing && one.State == PlayerState.Free,
                $"{move.Act}, {one.State}");
        }
        B75Open(t, near);
        var bridge = Up(t, near, out var aloft);
        bridge.Read("a roof");
        _check("B74 a roof in mid-air doesn't drop them", PlayerRules.Step(bridge, aloft, One(t), 0.5, () => true).Act == PlayerAct.Lift, "");
        var ended = Up(t, near, out aloft);
        _check("B74 the tornado ends: let go, no throw",
            PlayerRules.Step(ended, aloft, new List<Pulling>(), 0.5, () => true).Act == PlayerAct.Nothing && ended.State == PlayerState.Free, "");

        var thrown = Up(t, near, out aloft);
        var thrownMove = PlayerRules.Step(thrown, aloft, One(t), 30.1, () => true);
        int moved = 0;
        for (double now = 30.12; now < 40.09; now += Dt)
            if (PlayerRules.Step(thrown, near, One(t), now, () => true).Act != PlayerAct.Nothing) moved++;
        bool again = PlayerRules.Step(thrown, near, One(t), 40.12, () => true).Grabbed;
        _check("B74 rest is 10 s after a throw", thrownMove.Act == PlayerAct.Throw && moved == 0 && again,
            $"{thrownMove.Act}, {moved} acts during the rest, picked up after it {again}");

        var locked = near;
        locked.Locked = true;
        var low = near;
        low.Position = new V3(5, -6, 0);
        var high = near;
        high.Position = new V3(5, 46, 0);
        _check("B74 a locked ragdoll, below the foot or above the top: not touched",
            new[] { locked, low, high }.All(f => PlayerRules.Step(new PlayerEntry(1), f, One(t), 0, () => true).Act == PlayerAct.Nothing), "");
    }

    // A player picked up at time 0, with the facts they have in the air.
    private static PlayerEntry Up(Twister t, PlayerFacts near, out PlayerFacts air)
    {
        var e = new PlayerEntry(5);
        PlayerRules.Step(e, near, One(t), 0, () => true);
        air = near;
        air.KnockedOut = true;
        air.Grounded = false;
        air.Position = new V3(8, 6, 0);
        return e;
    }

    // A loading zone around a building says nothing: in the open beside one a player is taken. Under cover they are
    // skipped, and the entry says why.
    private static void B75Open(Twister t, PlayerFacts near)
    {
        var open = new PlayerEntry(75);
        open.Read(PlayerRules.Signal(0, false, false));
        var taken = PlayerRules.Step(open, near, One(t), 0, () => true);
        _check("B75 in the open: lifted, whatever scene is loading", taken.Act == PlayerAct.Lift && !taken.Skipped, $"{taken.Act}");

        foreach (var (rays, ambient, tunnel, says) in new[] { (5, false, false, "roof (5"), (1, true, false, "ambient box"), (0, false, true, "tunnel") })
        {
            var under = new PlayerEntry(75);
            under.Read(PlayerRules.Signal(rays, ambient, tunnel));
            var kept = PlayerRules.Step(under, near, One(t), 0, () => true);
            _check($"B75 skipped for {says}", kept.Act == PlayerAct.Nothing && kept.Skipped && under.Why.Contains(says), $"{kept.Act}, {under.Why}");
        }

        var far = near;
        far.Position = new V3(500, near.Position.Y, 0);
        var away = new PlayerEntry(75);
        away.Read("a tunnel");
        _check("B75 out of reach isn't a skip", !PlayerRules.Step(away, far, One(t), 0, () => true).Skipped, "");
    }

    private static void B75()
    {
        int wrong = 0, all = 0;
        foreach (bool ambient in new[] { false, true })
            foreach (bool tunnel in new[] { false, true })
                for (int rays = 0; rays <= 5; rays++, all++)
                    if (PlayerRules.Sheltered(rays, ambient, tunnel) != (tunnel || rays >= 3 || (ambient && rays >= 1)))
                        wrong++;
        _check("B75 shelter", wrong == 0, $"{wrong} of {all} wrong");

        // The ledge over the TV studio's front: 4 of 5 rays, open sky on three sides. It kept a super from lifting a player.
        string ledge = PlayerRules.Signal(4, false, false, () => 3), deep = PlayerRules.Signal(4, false, false, () => 2);
        _check("B200 a roof's edge is no shelter, a roof is", ledge == null && deep != null
               && PlayerRules.Signal(4, true, false, () => 3) != null && PlayerRules.Signal(0, false, true, () => 8) != null, $"{ledge}, {deep}");
        bool asked = false;
        PlayerRules.Signal(2, false, false, () => { asked = true; return 0; });
        _check("B200 the open sides are asked only under a roof", !asked, "");

        var e = new PlayerEntry(75);
        e.Read("a roof");
        bool held = true;
        for (int i = 0; i < 40; i++)
        {
            e.Read(i % 2 == 1 ? "a roof" : null);
            held &= e.Sheltered;
        }
        e.Read(null);
        e.Read(null);
        _check("B75 a doorway flicker never flips to unsheltered", held && !e.Sheltered, $"held {held}, gone after two readings {!e.Sheltered}");
    }

    // Two players, each listed first once: the same moves either way.
    private static void B76()
    {
        var far = new List<Pulling> { new Pulling { Id = 1, Twister = Twisting(45) }, new Pulling { Id = 2, Twister = Twisting(45, 200) } };
        foreach (var (name, second, cover) in new[]
                 {
                     ("one under cover", new V3(-5, 1, 0), true), ("in two tornados", new V3(206, 1, 0), false),
                 })
        {
            string Run(bool turned)
            {
                var entries = new[] { new PlayerEntry(11), new PlayerEntry(12) };
                entries[1].Read(cover ? "a roof" : null);
                var facts = new[]
                {
                    new PlayerFacts { Position = new V3(5, 1, 0), Grounded = true },
                    new PlayerFacts { Position = second, Grounded = true },
                };
                var log = new[] { "", "" };
                for (int step = 0; step < 400; step++)
                    foreach (int i in turned ? new[] { 1, 0 } : new[] { 0, 1 })
                    {
                        var move = PlayerRules.Step(entries[i], facts[i], far, step * Dt, () => true);
                        if (move.Grabbed) facts[i].KnockedOut = true;
                        log[i] += (int)move.Act;
                    }
                return $"{entries[0].Owner},{entries[1].Owner}|{log[0]}|{log[1]}";
            }
            string a = Run(false), b = Run(true);
            var parts = a.Split('|');
            bool right = cover ? parts[2].All(c => c == '0') && parts[1].Any(c => c != '0') : parts[0] == "1,2";
            _check($"B76 two players, {name}", a == b && right, $"owners {parts[0]}, same in both orders {a == b}");
        }

        var both = new List<Pulling> { new Pulling { Id = 1, Twister = Twisting(45) }, new Pulling { Id = 2, Twister = Twisting(45, 8) } };
        var deep = new PlayerEntry(1);
        PlayerRules.Step(deep, new PlayerFacts { Position = new V3(7, 1, 0) }, both, 0, () => true);
        _check("B76 the one they are deepest in owns them", deep.Owner == 2, $"owner {deep.Owner}");
    }

    private static void B77()
    {
        var rng = new Rng(77);
        int could = 0, missed = 0, kept = 0, none = 0;
        for (int i = 0; i < 4000; i++)
        {
            double side = rng.Range(-Math.PI, Math.PI), shore = rng.Range(-40, 40), nx = Math.Cos(side), nz = Math.Sin(side);
            var from = new V3(rng.Range(-20, 20), rng.Range(10, 45), rng.Range(-20, 20));
            bool Ground(double x, double z, out double h)
            {
                // Land on one side of a line, sea or nothing loaded on the other.
                double along = (x - from.X) * nx + (z - from.Z) * nz;
                h = along > shore ? 12 : i % 2 == 0 ? 2 : double.NaN;
                return !double.IsNaN(h);
            }
            var velocity = new V3(rng.Range(-20, 20), rng.Range(-5, 12), rng.Range(-20, 20));
            double turn = rng.Range(-Math.PI, Math.PI);
            var thrown = new V3(9 * Math.Cos(turn), 4, 9 * Math.Sin(turn));
            var got = Catch.Landing(from, velocity, thrown, G, Ground);

            bool Dry(V3 push)
            {
                double under = Ground(from.X, from.Z, out var below) ? Math.Max(6.5, below) : 6.5;
                double z = Math.Max(0, from.Y - under), up = velocity.Y + push.Y;
                var at = from + (velocity + push).Flat * ((up + Math.Sqrt(up * up + 2 * G * z)) / G);
                return Ground(at.X, at.Z, out var h) && h >= 7;
            }
            bool any = new[] { 0, 30, -30, 60, -60, 90, -90, 180 }.Any(degrees =>
            {
                double a = degrees * Math.PI / 180;
                return Dry(new V3(thrown.X * Math.Cos(a) - thrown.Z * Math.Sin(a), thrown.Y,
                                  thrown.X * Math.Sin(a) + thrown.Z * Math.Cos(a)));
            });
            if (any) { could++; if (!Dry(got)) missed++; }
            else { none++; if ((got - thrown).Length > 1e-9) kept++; }
        }
        _check("B77 lands on land whenever a direction has it", could > 0 && missed == 0, $"{missed} of {could} missed");
        _check("B77 keeps the first direction when none has land", none > 0 && kept == 0, $"{kept} of {none} turned");

        bool Flat(double x, double z, out double h) { h = 12; return true; }
        var edge = new V3(Borders.Line - 5, 20, 0);
        var out_ = new V3(9, 4, 0);
        var back = Catch.Landing(edge, default, out_, G, Flat);
        // Lands 1.13 s after the throw: along the edge is the first turn that stays inside.
        _check("B77 not past the line before the wall", edge.X + back.X * 1.13 <= Borders.Line, $"throw turned to ({back.X:F1}, {back.Z:F1})");
    }
}

// Stand-ins for the Cheats Menu's internal class, and for ways it could have changed.
internal enum FakeRule { InfiniteMoney, NoTimeLimits, NoKnockout }

internal static class FakeCheats
{
    internal static bool Value;
    internal static int Asked;
    internal static bool On(FakeRule rule) { Asked++; return Value && rule == FakeRule.NoKnockout; }
}

internal enum FakeOtherRule { InfiniteMoney }

internal static class FakeOtherCheats
{
    internal static bool On(FakeOtherRule rule) => rule == FakeOtherRule.InfiniteMoney;
}

internal static class FakeBrokenCheats
{
    internal static bool On(FakeRule rule) => throw new InvalidOperationException("not ready: " + rule);
}
