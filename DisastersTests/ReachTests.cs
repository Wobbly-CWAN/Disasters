using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;

/// <summary>The three zones round a tornado on real paths: who is dragged, who is lifted, how soon and how often (B140 to
/// B144), and the gusts and shakes (B145).</summary>
internal static class ReachTests
{
    private const double G = 19.62, Dt = 1.0 / 60, Friction = 0.6;
    // A runner's speed measured in the game, against the 8 m/s it is given.
    private const double RunSpeed = 6.3, RunShare = 6.3 / 8;
    private static Action<string, bool, string> _check;

    internal static readonly (TornadoKind kind, double height)[] Sizes =
    {
        (TornadoKind.Normal, 50), (TornadoKind.Normal, 78), (TornadoKind.Normal, 120),
        (TornadoKind.Super, 208), (TornadoKind.Super, 360), (TornadoKind.Super, 440), (TornadoKind.Super, 520),
    };

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Radii();
        FogForAll();
        ShortDistance();
        Arrives();
        Finding();
        OnFoot();
        Driving();
        Search();
        Shaking();
        WindZone();
        Banging();
        ThrowTests.Run(check);
        Wind();
    }

    // The view takes the farthest of what each tornado needs, so a super behind a normal one stays in sight.
    private static void FogForAll()
    {
        double near = NearMath.PushedFogEnd(0, 100, false, 120), far = NearMath.PushedFogEnd(0, 450, true, 440);
        _check("B171 the nearest tornado's fog alone would hide a super behind it", near < 450 && far > 450 && NearMath.FarPlane(450, 440) > 450,
               $"fog end {near:F0} m for the near one, {far:F0} m for the super 450 m off");
    }

    // The start is scaled by "distance", so the clearance from players is too.
    private static void ShortDistance()
    {
        int refused = 0;
        var players = new[] { new Point2(0, 0) };
        Tuning.Distance = 0.5;
        try
        {
            for (uint seed = 1; seed <= 60; seed++)
                if (TornadoPlan.Summon(seed, TornadoKind.Super, players[0], seed * 37, null, null, 440, players).Path.Faults
                    >= PathBuilder.TooCloseFault) refused++;
        }
        finally { Tuning.Distance = 1; }
        _check("B172 supers still start at distance 0.5", refused == 0, $"{refused} of 60 too close");
    }

    // "ending" reaches the ones that come by themselves, and a slow one is not over before it arrives.
    private static void Arrives()
    {
        foreach (var (ending, speed) in new[] { (1.0, 1.0), (0.3, 1.0), (4.0, 1.0), (1.0, 0.3), (4.0, 0.3) })
        {
            int early = 0, short_ = 0;
            var dying = new List<double>();
            for (uint seed = 1; seed <= 100; seed++)
            {
                Tuning.Ending = ending;
                Tuning.Speed = speed;
                try
                {
                    var plan = TornadoPlan.Natural(seed, TornadoKind.Normal, new Point2(0, 0));
                    if (plan.Life < plan.PlannedArrival + 30 + plan.Dissipation - 1e-6) early++;
                    // A path that leaves the world is cut at the edge, and may be shorter.
                    var last = plan.Path.Points[plan.Path.Points.Length - 1];
                    if (plan.Path.Arc[plan.Path.Arc.Length - 1] < plan.Path.Speed * plan.Life - 10
                        && Math.Abs(last.X) < PathBuilder.Edge - 10 && Math.Abs(last.Z) < PathBuilder.Edge - 10) short_++;
                    dying.Add(plan.Dissipation / plan.Life);
                }
                finally { Tuning.Ending = 1; Tuning.Speed = 1; }
            }
            var one = TornadoPlan.Natural(1, TornadoKind.Normal, new Point2(0, 0));
            Tuning.Ending = ending;
            double with = TornadoPlan.Natural(1, TornadoKind.Normal, new Point2(0, 0)).Dissipation;
            Tuning.Ending = 1;
            _check($"B173 ending {ending}, speed {speed}: a random one arrives before it dies, and dies as long as set",
                   early == 0 && short_ == 0 && Math.Abs(with - ending * one.Dissipation) < 1e-6,
                   $"{early} over too early, {short_} paths too short, dies {with:F0} s");
        }
    }

    private static Twister Still(TornadoKind kind, double height) => new Twister
    {
        Height = height, Width = kind == TornadoKind.Super ? 1.05 : 0.82, Power = 1, Super = kind == TornadoKind.Super,
        Strength = Math.Sqrt((kind == TornadoKind.Super ? 0.84 : 0.82) * height / 70),
    };

    private static void Radii()
    {
        double last = 0;
        bool grows = true, order = true;
        foreach (var (kind, height) in Sizes)
        {
            var t = Still(kind, height);
            double lift = Catch.LiftRadius(CatchKind.Player, t), win = Catch.WinRadius(CatchKind.Player, t),
                   drag = Catch.PullRadius(CatchKind.Player, t), wind = Catch.WindRadius(t);
            order &= lift < win && win < drag && drag < wind && Catch.Pace(t, win, 0) > 9.6 && Catch.Pace(t, drag - 0.01, 0) >= 2.4
                     && Catch.Pace(t, drag + 1, 1) <= 4.01 && Catch.Pace(t, drag + 1, 0) == 0;
            if (height != 208) { grows &= lift > last; last = lift; }
            Console.WriteLine($"info {height} m: lift {lift:F0}, beats a runner {win:F0}, drag {drag:F0}, wind {wind:F0} m; " +
                $"things lift {Catch.LiftRadius(CatchKind.Prop, t):F0}, drag {Catch.PullRadius(CatchKind.Prop, t):F0}; driven car " +
                $"lift {Catch.LiftRadius(CatchKind.Occupied, t):F0}, drag {Catch.PullRadius(CatchKind.Occupied, t):F0} m; " +
                $"wind sound at 500 m {TornadoSound.Gain(500, height * 0.83, 1, kind == TornadoKind.Super):F2}, at 1000 m " +
                $"{TornadoSound.Gain(1000, height * 0.83, 1, kind == TornadoKind.Super):F2}");
        }
        _check("B140 lift, win, drag and wind follow each other at every size", order, "7 sizes");
        _check("B140 a bigger one reaches farther", grows, "50 to 520 m");
    }

    // What a look round takes: a super looks for drivers as far as it drags them, for the rest near its lift ring.
    private static void Finding()
    {
        bool drivers = true, rest = true;
        foreach (var (kind, height) in Sizes)
        {
            var t = Still(kind, height);
            double driven = Catch.FindReach(CatchKind.Occupied, t), loose = Catch.FindReach(CatchKind.Prop, t);
            drivers &= Math.Abs(driven - (t.Super ? 0.60 : 1.2) * height) < 1e-6;
            rest &= loose == (t.Super ? Catch.LiftRadius(CatchKind.Prop, t) : Catch.PullRadius(CatchKind.Prop, t));
        }
        _check("B157 a car with a driver is looked for from where its drag starts", drivers, "0.6 heights for a super, 1.2 otherwise");
        _check("B157 a super looks for the rest only near its lift ring", rest, "7 sizes");
    }

    private static Twister At(TornadoPlan plan, double age)
    {
        var s = LifeCurve.At(plan, age);
        Point2 a = plan.Path.At(age), b = plan.Path.At(age + 0.1);
        return new Twister
        {
            Foot = new V3(a.X, 0, a.Z), Velocity = new V3((b.X - a.X) * 10, 0, (b.Z - a.Z) * 10), Height = s.Height, Width = s.Width,
            Power = s.Power, Strength = LifeCurve.Strength(s), Super = plan.Kind == TornadoKind.Super,
        };
    }

    // Getting away is allowed, not a goal: most runners are caught all the same.
    // Someone who stands, or who runs straight away from the first tug on, over the whole life. Flat ground, no walls.
    private static void OnFoot()
    {
        foreach (var (kind, height) in Sizes)
            foreach (bool runs in new[] { false, true })
            {
                List<double> liftedAt = new List<double>(), dragged = new List<double>(), moved = new List<double>(), waits = new List<double>(), highest = new List<double>(), lands = new List<double>();
                int most = 0, stuck = 0, far = 0;
                const int Seeds = 60;
                for (uint seed = 1; seed <= Seeds; seed++)
                {
                    var plan = TornadoPlan.Summon(seed, kind, new Point2(0, 0), 0, null, null, height);
                    var gusts = new Gusts(seed, -plan.Buildup);
                    var e = new PlayerEntry(seed);
                    V3 p = new V3(0, 1, 0), v = default;
                    bool down = false;
                    double tug = -1, from = 0, wakes = 0, top = 0;
                    int lifts = 0;
                    for (double age = 0; age < plan.Life; age += Dt)
                    {
                        var t = At(plan, age);
                        bool ground = p.Y <= 1.001;
                        if (down && ground && e.State != PlayerState.Lifted && age > wakes) down = false;
                        bool moving = runs && tug >= 0 && !down && lifts == 0;
                        var running = new List<Pulling> { new Pulling { Id = 1, Twister = t, Gust = gusts.Level(age) * t.Power } };
                        if (e.State == PlayerState.Thrown && t.Super) v.Y = Math.Max(v.Y, -Catch.FallMost);
                        var move = PlayerRules.Step(e, new PlayerFacts { Position = p, Grounded = ground, Moving = moving, KnockedOut = down },
                                                    running, age, () => down = true);
                        double d = Catch.Distance(t, p);
                        if (move.Act == PlayerAct.Outer && tug < 0 && d <= Catch.PullRadius(CatchKind.Player, t)) { tug = age; from = d; }
                        if (move.Grabbed)
                        {
                            if (lifts++ == 0) { liftedAt.Add(d); dragged.Add(from); waits.Add(age - tug); }
                            top = 0;
                        }
                        if (moving && move.Act != PlayerAct.Lift)
                        {
                            var away = (p - t.Foot).Flat;
                            v = away * (RunSpeed / Math.Max(1e-6, away.Length)) + (move.Act == PlayerAct.Outer ? Catch.Drift(t, p, move.Gust) * RunShare : default);
                            p += v * Dt;
                            continue;
                        }
                        var a = move.Act == PlayerAct.Outer ? Catch.Outer(CatchKind.Player, t, p, v, G, move.Gust)
                              : move.Act == PlayerAct.Lift ? Catch.Lifted(CatchKind.Player, t, p, v, 1, e.Spread, G) : default;
                        if (move.Act == PlayerAct.Throw) { v += Catch.Throw(CatchKind.Player, t.Strength, Catch.Outward(t, p)); highest.Add(p.Y); wakes = age + 4; }
                        v += (a - new V3(0, G, 0)) * Dt;
                        if (ground)
                        {
                            v.Y = Math.Max(0, v.Y);
                            double flat = v.Flat.Length;
                            if (flat > 0) { double scale = Math.Max(0, flat - Friction * G * Dt) / flat; v.X *= scale; v.Z *= scale; }
                        }
                        bool air = !ground;
                        p += v * Dt;
                        p.Y = Math.Max(1, p.Y);
                        if (air && p.Y <= 1 && e.State == PlayerState.Thrown) lands.Add(d);
                        top = Math.Max(top, p.Y);
                    }
                    if (e.State == PlayerState.Lifted) stuck++;
                    most = Math.Max(most, lifts);
                    moved.Add(lifts);
                    if (lifts == 0) far++;
                }
                string who = runs ? "runs away" : "stands";
                _check($"B141 {height} m, someone who {who} is lifted", far <= (runs ? Seeds * 2 / 5 : Seeds / 20), $"{Seeds - far} of {Seeds}; first tug at {Mid(dragged):F0} m, " +
                    $"off the ground at {Mid(liftedAt):F0} m, {Mid(waits):F1} s later (longest {waits.DefaultIfEmpty(-1).Max():F0} s)");
                if (runs) continue;
                _check($"B142 {height} m: never juggled, never kept", most <= 5 && stuck == 0, $"lifted {moved.Average():F1} times on average, {most} at most");
                // A super throws far higher (B153).
                double from_ = kind == TornadoKind.Super ? 60 : 15, to = kind == TornadoKind.Super ? 160 : 47;
                _check($"B142 {height} m: thrown at {from_} to {to} m, and lands", highest.Count > 0 && highest.Max() <= to && Mid(highest) >= from_ && lands.Count >= highest.Count - Seeds / 10,
                    $"thrown at {Mid(highest):F0} m, {highest.DefaultIfEmpty(0).Max():F0} at most; lands {Mid(lands):F0} m from the axis");
            }
    }

    private static double Mid(List<double> all) => all.Count == 0 ? -1 : all.OrderBy(x => x).ElementAt(all.Count / 2);

    // A car standing with its driver in it: drives straight away from the first tug on. Tyres hold sideways.
    private static void Driving()
    {
        foreach (var (kind, height) in Sizes)
        {
            var part = new List<string>();
            int parked = 0;
            foreach (double engine in new[] { 0.0, 5, 9 })
            {
                int lifted = 0;
                for (uint seed = 1; seed <= 60; seed++)
                {
                    var plan = TornadoPlan.Summon(seed, kind, new Point2(0, 0), 0, null, null, height);
                    V3 p = new V3(0, 1, 0), v = default;
                    V3? way = null;
                    for (double age = 0; age < plan.Life; age += Dt)
                    {
                        var t = At(plan, age);
                        double d = Catch.Distance(t, p);
                        if (d <= Catch.LiftRadius(CatchKind.Occupied, t)) { lifted++; break; }
                        if (d <= Catch.PullRadius(CatchKind.Occupied, t) && way == null) way = Catch.Outward(t, p);
                        if (way == null) continue;
                        var a = Catch.Outer(CatchKind.Occupied, t, p, v, G);
                        double grip = Math.Max(0, G - a.Y) * Dt, along = v.X * way.Value.X + v.Z * way.Value.Z;
                        a += way.Value * Math.Max(-engine, Math.Min(engine, (20 - along) * 3));
                        v += a.Flat * Dt;
                        along = v.X * way.Value.X + v.Z * way.Value.Z;
                        var side = v.Flat - way.Value * along;
                        double skid = side.Length;
                        if (skid > 0) side = side * (Math.Max(0, skid - grip) / skid);
                        if (engine == 0) along = Math.Sign(along) * Math.Max(0, Math.Abs(along) - 0.3 * grip);
                        v = way.Value * along + side;
                        p += v * Dt;
                    }
                }
                if (engine == 0) parked = lifted;
                part.Add($"{engine} m/s2: {lifted}");
            }
            _check($"B143 {height} m: a car that stops with its driver in it is lifted", parked >= 55, "of 60 lifted, by engine: " + string.Join(", ", part));
        }
    }

    // The discs together cover the whole ring that is searched.
    private static void Search()
    {
        int missed = 0;
        foreach (double reach in new[] { 60.0, 100, 154, 166 })
            for (double r = 1; r < reach; r += 4)
                for (int a = 0; a < 90; a++)
                {
                    double x = r * Math.Cos(a * Math.PI / 45), z = r * Math.Sin(a * Math.PI / 45);
                    if (!Enumerable.Range(0, 8).Any(i =>
                        {
                            var (cx, cz, radius) = Catch.Search(reach, i);
                            return radius <= 80 && (x - cx) * (x - cx) + (z - cz) * (z - cz) <= radius * radius;
                        })) missed++;
                }
        _check("B144 eight looks cover the ring", missed == 0, $"{missed} spots missed");
        _check("B144 a lift comes before a drag, whichever is bigger",
            Catch.Hold(30, 39, 117) > Catch.Hold(140, 132, 308) && Catch.Hold(200, 132, 308) > 0 && Catch.Hold(309, 132, 308) == 0, "");
    }

    private static void Shaking()
    {
        double quietest = double.MaxValue, longest = 0, share = 0, farShare = 0, blowing = 0;
        const double Watch = 120;
        for (uint seed = 1; seed <= 200; seed++)
        {
            var gusts = new Gusts(seed, 0);
            foreach (double near in new[] { 0.8, 0.2 })
            {
                var gate = new ShakeGate();
                int last = -1;
                double until = -1, total = 0;
                for (double now = 0; now < Watch; now += Dt)
                {
                    int i = gusts.Index(now);
                    if (near == 0.8 && gusts.Level(now) > 0.1) blowing += Dt;
                    if (i == last) continue;
                    last = i;
                    var jolt = NearMath.Gust(gusts.All[i].Strength, gusts.All[i].Length, near, false);
                    if (!gate.Ask(now, jolt.Strength, jolt.Seconds)) continue;
                    if (until >= 0) quietest = Math.Min(quietest, now - until);
                    until = now + jolt.Seconds;
                    longest = Math.Max(longest, jolt.Seconds);
                    total += jolt.Seconds;
                }
                if (near == 0.8) share += total / Watch / 200; else farShare += total / Watch / 200;
            }
        }
        _check("B145 the camera is still most of the time", share < 0.12 && share > 0.03 && quietest >= 3 - 1e-6 && longest <= 0.9,
            $"shakes {100 * share:F0}% of the time close by, {100 * farShare:F1}% far off; quiet for {quietest:F1} s at least, a shake lasts {longest:F1} s at most");
        _check("B145 far off almost nothing", farShare < 0.2 * share, "");
        _check("B145 gusts blow a sixth of the time", blowing / 200 / Watch > 0.08 && blowing / 200 / Watch < 0.3, $"{100 * blowing / 200 / Watch:F0}%");
        var g = new ShakeGate();
        _check("B145 being lifted is always felt", g.Ask(0, 0.1, 0.8) && !g.Ask(1, 0.1, 0.8) && g.Ask(1, 0.2, 0.8, true) && !g.Ask(4, 0.1, 0.5), "");
    }

    private static void Wind()
    {
        double Db(double times) => 20 * Math.Log10(times);
        double Depth(double gust, double d) => Db(TornadoSound.GustLevel(gust, d) / TornadoSound.GustLevel(0, d));
        bool near = new[] { 10.0, 100, 200 }.All(d => Depth(0.675, d) >= 6 && Depth(1, d) <= 8.1);
        _check("B147 the wind drops 6 to 8 dB between gusts close by, less far off", near && Depth(1, 1000) < 5 && Depth(1, 1000) > 2,
            $"{Depth(0.675, 100):F1} and {Depth(1, 100):F1} dB close by, {Depth(1, 1000):F1} dB at 1000 m");
        _check("B147 a taller one carries farther", new[] { 100.0, 500, 1000, 1500, 3000 }.All(d =>
            TornadoSound.Gain(d, 440, 1, true) > TornadoSound.Gain(d, 208, 1, true) && TornadoSound.Gain(d, 208, 1, true) > TornadoSound.Gain(d, 78, 1, false)), "");
        _check("B147 far off the hiss is gone and the roar is low", TornadoSound.Hiss(800, 440) == 0 && TornadoSound.FarPitch(2000, 440) < 0.75, "");
    }

    // The wind zone, on flat ground with grip 0.6: things slide farther the nearer they are, and stop between gusts; and a
    // player down a hillside is reached, one far under the foot is not.
    private static void WindZone()
    {
        const double Grip = 0.6, G = 19.62;
        double Slide(double level, out double top)
        {
            double v = 0, x = 0;
            top = 0;
            var gust = new Gusts(7, 0);
            for (double now = 0; now < 60; now += Dt)
            {
                var a = Catch.Blown(1, 0, new V3(v, 0, 0), gust.Level(now) * level, G);
                double grip = Grip * (G - a.Y);
                v = v <= 0 && a.X <= grip ? 0 : Math.Max(0, v + (a.X - grip) * Dt);
                x += v * Dt;
                top = Math.Max(top, v);
            }
            return x;
        }
        foreach (var (kind, height, near, far) in new[] { (TornadoKind.Normal, 78.0, 150.0, 250.0), (TornadoKind.Super, 440.0, 350.0, 600.0) })
        {
            var t = Still(kind, height);
            double close = Slide(Catch.WindShare(t, near), out var fast), off = Slide(Catch.WindShare(t, far), out _);
            _check($"B190 {height} m: the wind slides things, more the nearer", close > 8 && off > 3 && close > 1.3 * off && fast < 8,
                $"in a minute {close:F0} m at {near} m and {off:F0} m at {far} m, {fast:F1} m/s at most");
            _check($"B190 {height} m: past the zone nothing moves", Catch.WindShare(t, Catch.WindRadius(t) + 1) == 0, "");
        }
        var still = Still(TornadoKind.Normal, 78);
        PlayerAct Act(double d, double y) => PlayerRules.Step(new PlayerEntry(190), new PlayerFacts { Position = new V3(d, y, 0), Grounded = true },
            new[] { new Pulling { Id = 1, Twister = still } }, 0, () => true).Act;
        _check("B191 someone down the hill is dragged", Act(100, -30) == PlayerAct.Outer && Act(100, -60) == PlayerAct.Nothing, "");
    }

    // Two minutes at 30 m and at 400 m: irregular, denser close by, a big one now and then.
    private static void Banging()
    {
        double close = 0, far = 0, big = 0, least = 99, spread = 0;
        for (uint seed = 1; seed <= 200; seed++)
            foreach (double d in new[] { 30.0, 300 })
            {
                var plan = new BangPlan(seed);
                var gusts = new Gusts(seed, 0);
                double last = -1, sum = 0, squares = 0;
                int n = 0;
                for (double now = 0; now < 120; now += Dt)
                {
                    if (!plan.Ask(now, d, 78, gusts.Level(now), out var kind)) continue;
                    if (kind == BangKind.Big && d < 100) big++;
                    if (last >= 0) { double gap = now - last; least = Math.Min(least, gap); sum += gap; squares += gap * gap; n++; }
                    last = now;
                }
                if (d < 100) { close += n; spread += Math.Sqrt(squares / n - sum / n * sum / n) / (sum / n) / 200; } else far += n;
            }
        close /= 200; far /= 200; big /= 200;
        _check("B146 bangs come irregularly, more of them close by", close > 20 && close < 60 && far < 0.5 * close && spread > 0.5 && least >= 0.2,
            $"in 2 minutes {close:F0} at 30 m, {far:F0} at 300 m; gaps vary by {100 * spread:F0}%, {least:F2} s at least");
        _check("B146 a big one now and then", big > 2 && big < 7, $"{big:F1} in 2 minutes");
        _check("B146 quieter far off, silent past its reach", BangPlan.Volume(BangKind.Junk, 30, 78) > 4 * BangPlan.Volume(BangKind.Junk, 250, 78)
            && BangPlan.Volume(BangKind.Big, 400, 78) == 0 && BangPlan.Volume(BangKind.Big, 400, 440) > 0.2, "");
    }
}
