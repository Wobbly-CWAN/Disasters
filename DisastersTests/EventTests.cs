// Slices 5 and 6 without the game: B36 (when random events come), B37 (how many and what kind), B38 (who, from where and
// when), the near-view numbers behind B39 to B42, and the flashes.
using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;

internal static class EventTests
{
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Gaps();
        Conditions();
        NaturalStorms();
        Counts();
        Members();
        ReAimed();
        HoldLimit();
        Near();
        Flashes();
    }

    // Seconds of ticking until the schedule fires, or -1.
    private static double Until(EventSchedule s, Frequency f, double limit, bool eligible = true, bool busy = false)
    {
        for (double t = 1; t <= limit; t++)
            if (s.Tick(1, f, eligible, busy, false) != EventTrigger.None) return t;
        return -1;
    }

    private static void Gaps()
    {
        foreach (var f in new[] { Frequency.Rare, Frequency.Sometimes, Frequency.Often })
        {
            var s = new EventSchedule(1);
            var gaps = new List<double>();
            for (int i = 0; i < 2000; i++)
            {
                gaps.Add(Until(s, f, 10000));
                s.Started();
            }
            double average = EventSchedule.AverageGap(f);
            _check($"B36 {f}: gaps of 0.6 to 1.4 times {average / 60:F0} min",
                gaps.Min() >= 0.6 * average - 1 && gaps.Max() <= 1.4 * average + 1 && Math.Abs(gaps.Average() - average) < 0.03 * average,
                $"{gaps.Min():F0} to {gaps.Max():F0} s, mean {gaps.Average():F0}");
        }
    }

    private static void Conditions()
    {
        _check("B36 none with Off", Until(new EventSchedule(2), Frequency.Off, 20000) < 0, "20000 s");
        var off = new EventSchedule(2);
        Until(off, Frequency.Off, 1800);
        _check("B36 time with Off doesn't count", off.Tick(1, Frequency.Sometimes, true, false, false) == EventTrigger.None, "after 30 min Off");
        _check("B36 none on a job or the menu", Until(new EventSchedule(2), Frequency.Often, 20000, eligible: false) < 0, "20000 s");
        _check("B36 none while one is live", Until(new EventSchedule(2), Frequency.Often, 20000, busy: true) < 0, "20000 s");

        // Time on a job doesn't count.
        var plain = new EventSchedule(3);
        double whole = Until(plain, Frequency.Sometimes, 10000);
        var split = new EventSchedule(3);
        Until(split, Frequency.Sometimes, 300);
        Until(split, Frequency.Sometimes, 5000, eligible: false);
        double rest = Until(split, Frequency.Sometimes, 10000);
        _check("B36 only eligible time counts", Math.Abs(300 + rest - whole) <= 1, $"{300 + rest:F0} against {whole:F0} s");

        var nobody = new EventSchedule(4);
        Until(nobody, Frequency.Often, 10000);
        nobody.Nobody();
        double again = Until(nobody, Frequency.Often, 1000);
        _check("B36 nobody to head for: again after 60 s", again >= 60 && again <= 61, $"{again:F0} s");
    }

    // Ticks a natural storm for 40 s; the second it fired on, or -1.
    private static int Storm(EventSchedule s, bool eligible = true, bool busy = false)
    {
        s.Tick(1, Frequency.Sometimes, eligible, busy, false);
        for (int t = 1; t <= 40; t++)
            if (s.Tick(1, Frequency.Sometimes, eligible, busy, true) == EventTrigger.NaturalStorm) return t;
        return -1;
    }

    private static void NaturalStorms()
    {
        int fired = 0;
        var when = new HashSet<int>();
        for (uint seed = 1; seed <= 2000; seed++)
        {
            int t = Storm(new EventSchedule(seed));
            if (t < 0) continue;
            fired++;
            when.Add(t);
        }
        _check("B36 half the natural storms bring one, 20 s in", Math.Abs(fired - 1000) <= 70 && when.SetEquals(new[] { 20 }),
            $"{fired} of 2000, at {string.Join(",", when)} s");
        _check("B36 a natural storm brings none on a job or while one is live",
            Enumerable.Range(1, 200).All(i => Storm(new EventSchedule((uint)i), eligible: false) < 0
                                              && Storm(new EventSchedule((uint)i), busy: true) < 0), "200 seeds each");
        int early = 0;
        for (uint seed = 1; seed <= 200; seed++)
        {
            var s = new EventSchedule(seed);
            s.Started();
            if (Storm(s) >= 0) early++;
        }
        _check("B36 no storm event within 5 min of a random one", early == 0, $"{early} of 200");
    }

    private static List<TargetPlayer> Players(int count)
    {
        var list = new List<TargetPlayer>();
        for (int i = 0; i < count; i++)
            list.Add(new TargetPlayer { Key = i + 1, HasPosition = true, X = 100 * i, Y = 20, Z = -50 * i, Ground = 19 });
        return list;
    }

    private static void Counts()
    {
        var counts = new int[6];
        for (uint seed = 1; seed <= 2000; seed++) counts[RandomEvent.Count(seed, 5)]++;
        _check("B37 70/18/7/3/2 within 3 points",
            Math.Abs(counts[1] - 1400) <= 60 && Math.Abs(counts[2] - 360) <= 60 && Math.Abs(counts[3] - 140) <= 60
            && Math.Abs(counts[4] - 60) <= 40 && Math.Abs(counts[5] - 40) <= 30, string.Join("/", counts.Skip(1)) + " of 2000");
        _check("B37 capped by the setting",
            Enumerable.Range(1, 500).All(i => RandomEvent.Count((uint)i, 1) == 1 && RandomEvent.Count((uint)i, 2) <= 2), "1 and 2");

        int supers = 0, alone = 0, off = 0;
        var players = Players(2);
        for (uint seed = 1; seed <= 2000; seed++)
        {
            bool super = KindRoll.Pick(seed, KindRoll.RandomEventChance) == TornadoKind.Super;
            if (super) supers++;
            // Building a path takes a while, so every super and one seed in ten of the rest.
            if (!super && seed % 10 != 0) continue;
            var three = RandomEvent.Build(seed, players, 3, true);
            if (super && three.Count == 1 && three[0].Plan.Kind == TornadoKind.Super
                && RandomEvent.Build(seed, players, 1, true)[0].Plan.Kind == TornadoKind.Super) alone++;
            if (RandomEvent.Build(seed, players, 3, false).Any(m => m.Plan.Kind == TornadoKind.Super)) off++;
        }
        _check("B37 8% supertornados, at any setting", Math.Abs(supers - 160) <= 30, $"{supers} of 2000");
        _check("B37 a supertornado is alone", alone == supers, $"{alone} of {supers}");
        _check("B37 none with supertornados off", off == 0, $"{off}");
        _check("B37 nobody to head for: nothing", RandomEvent.Build(1, new List<TargetPlayer>(), 3, true).Count == 0, "no players");
    }

    private static void Members()
    {
        foreach (int count in new[] { 1, 2 })
        {
            var players = Players(count);
            int groups = 0, targets = 0, heading = 0, arrival = 0, steps = 0;
            double latest = 0;
            for (uint seed = 1; seed <= 600; seed++)
            {
                var members = RandomEvent.Build(seed, players, 3, false);
                if (members.Count < 2) continue;
                groups++;
                if (members.Select(m => m.Target).Distinct().Count() != Math.Min(count, members.Count)) targets++;
                for (int i = 0; i < members.Count; i++)
                {
                    latest = Math.Max(latest, members[i].Delay);
                    if (i > 0 && members[i].Delay - members[i - 1].Delay < RandomEvent.MinStep - 1e-6) steps++;
                    for (int j = 0; j < i; j++)
                    {
                        if (members[i].Target != members[j].Target) continue;
                        var at = players[members[i].Target - 1].Point;
                        if (RandomEvent.Between(RandomEvent.Heading(members[i].Plan, at), RandomEvent.Heading(members[j].Plan, at))
                            < RandomEvent.HeadingApart) heading++;
                        if (Math.Abs(RandomEvent.Arrival(members[i].Plan, members[i].Delay)
                                     - RandomEvent.Arrival(members[j].Plan, members[j].Delay)) < RandomEvent.ArrivalApart - 1e-6) arrival++;
                    }
                }
            }
            _check($"B38 {count} player(s): different targets while there are some", targets == 0, $"{targets} of {groups}");
            _check($"B38 {count} player(s): headings 40 degrees apart at one target", heading == 0, $"{heading} of {groups}");
            _check($"B38 {count} player(s): arrivals 20 s apart at one target", arrival == 0, $"{arrival} of {groups}");
            _check($"B38 {count} player(s): touchdowns at least 5 s apart, in order", steps == 0, $"{steps}, last starts {latest:F0} s in");
        }
    }

    // Three at once, the players on the move: each is aimed again at its touchdown, in the order the game would.
    private static void ReAimed()
    {
        int events = 0, broken = 0, unchecked_ = 0, aimed = 0, could = 0;
        for (uint seed = 1; events < 2000; seed++)
        {
            if (RandomEvent.Count(seed, 3) != 3) continue;
            events++;
            var players = Players(1 + events % 2);
            var rng = new Rng(seed);
            var velocity = players.Select(_ =>
            {
                double a = rng.Range(0, 2 * Math.PI), v = rng.Range(0, 8);
                return new Point2(v * Math.Cos(a), v * Math.Sin(a));
            }).ToList();
            foreach (bool kept in new[] { true, false })
            {
                var group = RandomEvent.Build(seed, players, 3, false);
                if (group.Count < 3) { broken++; continue; }
                var live = group.Select(m => new Neighbour { Plan = m.Plan, Born = m.Delay, Target = m.Target }).ToArray();
                foreach (int i in Enumerable.Range(0, 3).OrderBy(i => live[i].Born + live[i].Plan.Buildup))
                {
                    var me = live[i];
                    double t = me.Born + me.Plan.Buildup;
                    var p = players[me.Target - 1];
                    var at = new Point2(p.X + velocity[me.Target - 1].X * t, p.Z + velocity[me.Target - 1].Z * t);
                    var others = live.Where((_, j) => j != i).ToList();
                    bool again = kept ? RandomEvent.ReAim(me.Plan, me.Born, me.Target, me.Target, at, true, others)
                                      : me.Plan.ReAim(at, true);
                    if (again) { if (kept) aimed++; else could++; }
                }
                bool close = false;
                for (int i = 0; i < 3; i++)
                    for (int j = 0; j < i; j++)
                        close |= live[i].Target == live[j].Target
                                 && !RandomEvent.Spaced(live[i].Plan, live[i].Plan.Path, live[i].Plan.Aim, live[i].Born, live[j]);
                if (close) { if (kept) broken++; else unchecked_++; }
            }
        }
        _check("B38 spacing holds after the re-aims, three at once", broken == 0, $"{broken} of {events}");
        _check("B38 the re-aim still happens, and unchecked it would break the spacing", aimed > could / 2 && unchecked_ > 0,
            $"{aimed} aimed again against {could} unchecked; unchecked {unchecked_} events too close");
    }

    // The game's scan adds to one set, whichever tornado's turn it is.
    private static void HoldLimit()
    {
        var held = new HeldSet<int>();
        int next = 0, most = 0;
        for (int turn = 0; turn < 30; turn++)
        {
            int tornado = turn % 3;
            for (int i = 0; i < 25; i++) held.TryHold(next++, tornado);
            most = Math.Max(most, held.Count);
        }
        _check("B38 75 objects between three tornados", most == 75 && held.Count == 75 && held.Full, $"{most}");
        held.Remove(held.Keys.First());
        bool room = held.TryHold(next++, 2), no = held.TryHold(next, 0);
        _check("B38 one let go makes room for one", room && !no && held.Count == 75, $"{held.Count}");
    }

    private static void Near()
    {
        _check("B39 fog pushed at least 120 m past the tornado, at most 550 and 800",
            NearMath.PushedFogEnd(175, 100, false, 70) == 220 && NearMath.PushedFogEnd(175, 600, false, 70) == 550
            && NearMath.PushedFogEnd(2000, 100, false, 70) == 2000
            && Math.Abs(NearMath.PushedFogEnd(175, 200, false, 120) - 368) < 1e-9
            && Math.Abs(NearMath.PushedFogEnd(175, 300, true, 260) - 664) < 1e-9
            && NearMath.PushedFogEnd(175, 900, true, 260) == 800, "normal and super, 120 and 260 m");
        _check("the near fog ends farther for a farther or taller tornado",
            NearMath.NearFogEnd(20, false, 40) == 70 && NearMath.NearFogEnd(20, false, 120) == 120
            && NearMath.NearFogEnd(100, false, 120) == 200 && NearMath.NearFogEnd(50, true, 260) == 260
            && NearMath.NearFogEnd(125, true, 260) == 312.5, "70, 120, 200, 260 and 312.5 m");
        _check("B39 closeness is full inside the pull radius and gone at three radii",
            NearMath.Closeness(0, 30, 1, false) == 1 && NearMath.Closeness(30, 30, 1, false) == 1
            && Math.Abs(NearMath.Closeness(60, 30, 1, false) - 0.5) < 1e-9 && NearMath.Closeness(90, 30, 1, false) == 0
            && NearMath.Closeness(75, 30, 1, true) == 0 && NearMath.Closeness(0, 0, 0, false) == 0, "R = 30 m");
        _check("B39 the fade past a big one's pull is at most 100 m, a super's 160 m",
            Math.Abs(NearMath.Closeness(139, 89, 1, false) - 0.5) < 1e-9 && NearMath.Closeness(189, 89, 1, false) == 0
            && Math.Abs(NearMath.Closeness(236, 156, 1, true) - 0.5) < 1e-9 && NearMath.Closeness(316, 156, 1, true) == 0,
            "R = 89 and 156 m");
        _check("B39 shake only near, stronger for a super",
            NearMath.Shake(0.3, false) == 0 && Math.Abs(NearMath.Shake(1, false) - 0.12) < 1e-9
            && Math.Abs(NearMath.Shake(1, true) - 0.18) < 1e-9, "0.12 and 0.18");
    }

    private static void Flashes()
    {
        var spot = new Point2(0, 0);
        bool inside = true, cloud = true;
        var gaps = new List<double>();
        for (uint seed = 1; seed <= 100; seed++)
        {
            var plan = TornadoPlan.Natural(seed, TornadoKind.Normal, spot);
            var sky = new SkyPlan(plan);
            bool was = false;
            double last = double.NaN;
            for (double age = -plan.Buildup; age < plan.Life; age += 0.05)
            {
                bool on = sky.Flash(age, out var at);
                if (on && !was)
                {
                    var life = LifeCurve.At(plan, age);
                    var centre = plan.Path.At(age);
                    double off = Math.Sqrt(Math.Pow(at.X - centre.X, 2) + Math.Pow(at.Z - centre.Z, 2));
                    if (age >= 0) inside &= off < 1e-6 && Math.Abs(at.Y - 0.4 * life.Height) < 1e-6 && Math.Abs(at.Size - 1.5 * life.Height) < 1e-6;
                    else cloud &= Math.Abs(at.Y - 0.97 * life.Height) < 1e-6;
                    if (!double.IsNaN(last)) gaps.Add(age - last);
                    last = age;
                }
                was = on;
            }
        }
        _check("flashes: in the cloud while forming, then inside the funnel at 0.4 h", inside && cloud, "100 seeds");
        _check("flashes: every 3 to 8 s", gaps.Count > 0 && gaps.Min() >= 2.9 && gaps.Max() <= 8.1, $"{gaps.Min():F1} to {gaps.Max():F1} s");
    }
}
