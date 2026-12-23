// How long tornados live and how they end (B260 to B269): for players who stand, watch, walk, drive after it or are indoors,
// on the coarse map of the island. Hills hide it here, buildings don't.
using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;

internal static class LongerTests
{
    private static Action<string, bool, string> _check;
    private const double Tick = 0.5;
    private enum Who { Stands, Watches, Walks, Follows, Indoors }

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Map();
        SeeingRules();
        foreach (var kind in new[] { TornadoKind.Normal, TornadoKind.Super }) { Paths(kind); Lives(kind); }
        Decision();
        Lifetime();
        Five();
    }

    private static string Spread(List<double> v, string unit = "")
    {
        v.Sort();
        return $"{v[0]:F0} / {v[v.Count / 2]:F0} / {v[v.Count - 1]:F0}{unit}";
    }

    private static Point2 OnLand(Rng rng)
    {
        while (true)
        {
            var p = new Point2(rng.Range(-1250, 1250), rng.Range(-1250, 1250));
            if (Island.Land(p)) return p;
        }
    }

    private static void Map()
    {
        _check("B260 the map: city, village and airport side are land, the far sea is outside",
            Island.Land(new Point2(-220, 15)) && Island.Land(new Point2(300, -141)) && !Island.Outside(new Point2(-220, 15))
            && Island.Outside(new Point2(-1000, -1200)) && Island.Outside(new Point2(0, 5000)) && !Island.Outside(new Point2(0, -650)),
            $"{Island.Exits.Length} ways out");
        _check("B260 heights: the sea's at sea, more on land", Island.Height(-1000, -1200) == PathBuilder.SeaLevel
            && Math.Abs(Island.Height(300, -141) - 38) < 8, $"village {Island.Height(300, -141):F0} m");
    }

    private static void SeeingRules()
    {
        double wide = Math.Tan(45 * Math.PI / 180), high = Math.Tan(29 * Math.PI / 180);
        bool At(double degrees, double r = 0) => Sight.InView(100 * Math.Sin(degrees * Math.PI / 180), 0, 100 * Math.Cos(degrees * Math.PI / 180), wide, high, r);
        _check("B261 in view: up to 12 degrees past the picture's edge, never behind", At(0) && At(56) && At(-56) && !At(58) && !At(180) && At(65, 20), "half width 45");
        _check("B261 near enough: a normal one to about 495 m, a super to 1260", Sight.Near(490, 150, false, 90) && !Sight.Near(500, 150, false, 90)
            && Sight.Near(1250, 150, true, 440) && !Sight.Near(1270, 150, true, 440), "in the storm's fog");
    }

    private static TornadoPlan Make(uint seed, TornadoKind kind, Point2 at) => seed % 2 == 0
        ? TornadoPlan.Summon(seed * 7919, kind, at, seed * 37 % 360) : TornadoPlan.Natural(seed * 7919, kind, at);

    private static void Paths(TornadoKind kind)
    {
        const int Seeds = 1500;
        var outs = new List<double>();
        var lands = new List<double>();
        int never = 0, early = 0, late = 0, back = 0, sharp = 0, still = 0, ashore = 0, shortTail = 0;
        for (uint seed = 1; seed <= Seeds; seed++)
        {
            var target = OnLand(new Rng(seed));
            var plan = Make(seed, kind, target);
            var path = plan.Path;
            double end = path.Arc[path.Arc.Length - 1];
            if (path.OutArc >= end) never++;
            outs.Add(path.OutAge);
            if (path.OutAge < plan.Leave * 0.75) early++;
            if (path.OutAge > plan.Leave * 1.5 + 60) late++;
            if (end < path.Speed * plan.Life) shortTail++;
            // Over land from the pass until it heads out.
            int land = 0, all = 0;
            double drag = plan.Spec.PullFactor * plan.Height;
            bool left = false, again = false;
            for (double s = path.ClosestArc; s < path.OutArc; s += 10)
            {
                var p = path.At(s / path.Speed);
                double d = p.DistanceTo(target);
                if (d > 1.3 * drag) left = true; else again |= left;
                if (s < 0.6 * path.OutArc) { all++; if (Island.Land(p)) land++; }
            }
            if (again) back++;
            if (all > 0) lands.Add(100.0 * land / all);
            for (double age = path.OutAge; age < plan.Life; age += 2) if (Island.Land(path.At(age))) { ashore++; break; }
            // Bends no tighter than the kind's, and it never circles on the spot.
            var points = path.Points;
            for (int i = 3; i < points.Length; i++)   // the first piece is cut short
            {
                double a = Math.Atan2(points[i].Z - points[i - 1].Z, points[i].X - points[i - 1].X)
                         - Math.Atan2(points[i - 1].Z - points[i - 2].Z, points[i - 1].X - points[i - 2].X);
                double step = 0.5 * (path.Arc[i] - path.Arc[i - 2]);
                if (step > 1 && Math.Abs(Math.IEEERemainder(a, 2 * Math.PI)) > 1.15 * step / plan.Spec.BendRadius + 1e-3) { sharp++; break; }
            }
            for (double age = 0; age + 120 < path.OutAge; age += 20)
                if (path.At(age).DistanceTo(path.At(age + 120)) < 0.2 * 120 * path.Speed) { still++; break; }
        }
        Console.WriteLine($"info {kind} over land until it heads out, share: {Spread(lands, " %")}");
        _check($"B262 {kind}: every path leads off the map", never == 0, $"{never} don't; at {Spread(outs, " s")}");
        _check($"B262 {kind}: not too early, not much too late", early <= Seeds / 50 && late <= Seeds / 50, $"{early} early, {late} late of {Seeds}");
        _check($"B262 {kind}: long enough for the whole life, and out there it stays", shortTail == 0 && ashore <= (kind == TornadoKind.Super ? Seeds * 7 / 100 : Seeds / 100), $"{shortTail} short, {ashore} back over land");
        _check($"B262 {kind}: comes by its player once", back <= Seeds / 50, $"{back} of {Seeds} come back");
        _check($"B262 {kind}: wide bends, no circling on the spot", sharp == 0 && still <= Seeds / 100, $"{sharp} too tight, {still} circling");
        _check($"B262 {kind}: mostly over land at first", lands[lands.Count / 2] >= 75 && lands[lands.Count / 10] >= (kind == TornadoKind.Super ? 30 : 65), $"a tenth under {lands[lands.Count / 10]:F0} %");
    }

    // The player, where they look, and whether they see it, every half second, as the game asks.
    private static (double life, EndCause cause) Live(TornadoPlan plan, Who who, Point2 at, uint seed)
    {
        var rng = new Rng(seed ^ 0x55aa11);
        double yaw = rng.Range(-Math.PI, Math.PI), turnAt = 0, way = yaw, seen = plan.Stay - Sight.Delay;
        double x = at.X, z = at.Z, wide = Math.Tan(45 * Math.PI / 180), high = Math.Tan(30 * Math.PI / 180);
        for (double age = -plan.Buildup; ; age += Tick)
        {
            var foot = plan.Path.At(age);
            double dx = foot.X - x, dz = foot.Z - z, d = Math.Sqrt(dx * dx + dz * dz), to = Math.Atan2(dx, dz);
            if (age >= turnAt) { turnAt = age + rng.Range(5, 25); if (who != Who.Walks || rng.Next01() < 0.5) yaw = rng.Range(-Math.PI, Math.PI); if (who == Who.Walks) way = yaw; }
            if (who == Who.Watches || who == Who.Follows) yaw = to;
            double pace = who == Who.Walks ? 4 : who == Who.Follows && d > 150 ? 15 : 0;
            if (who == Who.Follows) way = to;
            var next = new Point2(x + pace * Tick * Math.Sin(way), z + pace * Tick * Math.Cos(way));
            if (Island.Land(next) || who == Who.Follows) { x = next.X; z = next.Z; }
            else if (who == Who.Walks) way += 2;
            if (age >= plan.Stay - Sight.Delay)
            {
                var life = LifeCurve.At(plan, age);
                bool sees = d < LifeCurve.PullRadius(plan, life);
                double ground = Island.Height(x, z) + 3, foothold = Island.Height(foot.X, foot.Z);
                if (!sees && who != Who.Indoors && Sight.Near(d, 150, plan.Kind == TornadoKind.Super, life.Height, life.Tall))
                    foreach (double part in Sight.Parts)
                    {
                        double top = foothold + part * life.Tall, off = Math.IEEERemainder(to - yaw, 2 * Math.PI);
                        if (!Sight.InView(d * Math.Sin(off), top - ground, d * Math.Cos(off), wide, high, 0.3 * life.Height)) continue;
                        bool hidden = false;
                        for (double s = 50; s < d - 50 && !hidden; s += 25)
                            hidden = Island.Height(x + dx * s / d, z + dz * s / d) > ground + (top - ground) * s / d;
                        if (!hidden) { sees = true; break; }
                    }
                if (sees) seen = age;
                var cause = plan.Due(age, age - seen >= Sight.Delay);
                if (cause != EndCause.None)
                {
                    plan.BeginEnd(age);
                    return (plan.Life, cause);
                }
            }
        }
    }

    private static void Lives(TornadoKind kind)
    {
        const uint Seeds = 600;
        foreach (Who who in Enum.GetValues(typeof(Who)))
        {
            var lives = new List<double>();
            var by = new int[4];
            for (uint seed = 1; seed <= Seeds; seed++)
            {
                var at = OnLand(new Rng(seed + 9000));
                var (life, cause) = Live(Make(seed, kind, at), who, at, seed);
                lives.Add(life);
                by[(int)cause]++;
            }
            string spread = Spread(lives, " s");
            double middle = lives[lives.Count / 2];
            _check($"B263 {kind}, a player who {who}: lives 4 to 13 minutes from touchdown to its last wisp", lives[0] >= 240 && lives[lives.Count - 1] <= 1000
                   && middle >= (kind == TornadoKind.Super ? 380 : 340),
                $"{spread}; unseen {100 * by[1] / Seeds} %, off the map {100 * by[2] / Seeds} %, last limit {100.0 * by[3] / Seeds:F1} %");
            if (kind == TornadoKind.Super || who == Who.Follows)
                _check($"B263 {kind}, {who}: the usual end is off the map", by[2] > 0.6 * Seeds, $"{by[2]} of {Seeds}");
        }
    }

    // The decision itself: a glance away doesn't end it, it isn't taken back, and nothing jumps.
    private static void Decision()
    {
        bool waits = true, once = true, smooth = true, limit = true;
        double worst = 0;
        for (uint seed = 1; seed <= 200; seed++)
        {
            var plan = Make(seed, seed % 3 == 0 ? TornadoKind.Super : TornadoKind.Normal, OnLand(new Rng(seed)));
            waits &= plan.Due(plan.Stay - 1, true) == EndCause.None;
            waits &= plan.Stay >= plan.Path.OutAge || plan.Due(plan.Stay, false) == EndCause.None && plan.Due(plan.Stay, true) == EndCause.Unseen;
            limit &= plan.Due(Math.Min(plan.Path.OutAge, plan.Last), false) != EndCause.None;
            double age = Math.Min(plan.Path.OutAge, plan.Stay + seed % 7);
            var before = LifeCurve.At(plan, age);
            var sky = new SkyPlan(plan);
            var props = new FlyingPlan(plan, 0);
            var was = Enumerable.Range(0, props.Props).Select(i => props.At(i, age)).ToArray();
            var cloud = sky.Cloud(3, age);
            plan.BeginEnd(age);
            double life = plan.Life;
            plan.BeginEnd(age + 5);
            once &= plan.Life == life && plan.Settled && plan.Due(age + 500, true) == EndCause.None;
            var after = LifeCurve.At(plan, age);
            worst = Math.Max(worst, Math.Abs(after.Width - before.Width));
            smooth &= before.Phase == TornadoPhase.Hold && after.Phase == TornadoPhase.Hold && before.Power == after.Power;
            var moved = sky.Cloud(3, age);
            smooth &= Math.Abs(moved.X - cloud.X) + Math.Abs(moved.Y - cloud.Y) < 0.5;
            for (int i = 0; i < was.Length; i++) { var p = props.At(i, age); smooth &= Math.Abs(p.X - was[i].X) + Math.Abs(p.Y - was[i].Y) < 1 && p.Shown == was[i].Shown; }
            smooth &= LifeCurve.At(plan, plan.Life + 0.01).Phase == TornadoPhase.Gone;
        }
        _check("B264 only from its age on, and only unseen", waits, "200 seeds");
        _check("B264 decided once", once, "");
        _check("B264 nothing jumps when it is decided", smooth && worst < 0.03, $"width {worst:F3}");
        _check("B264 off the map or at its last limit it dies while watched", limit, "");
    }

    private static void Lifetime()
    {
        double Middle(double times, double speed)
        {
            Tuning.Lifetime = times;
            Tuning.Speed = speed;
            try
            {
                var all = new List<double>();
                for (uint seed = 1; seed <= 200; seed++)
                {
                    var at = OnLand(new Rng(seed));
                    var plan = Make(seed, TornadoKind.Normal, at);
                    all.Add(Live(plan, seed % 2 == 0 ? Who.Watches : Who.Indoors, at, seed).life);
                    if (all[all.Count - 1] > Math.Max(900 * times, plan.Path.ArrivalAge + 45) + 90) return -1;
                }
                all.Sort();
                return all[100];
            }
            finally { Tuning.Lifetime = 1; Tuning.Speed = 1; }
        }
        double one = Middle(1, 1), twice = Middle(2, 1), half = Middle(0.5, 1), slow = Middle(1, 0.3), fast = Middle(1, 3);
        _check("B265 lifetime 2 and 0.5, and speed 0.3 and 3: longer, shorter, never past the last limit",
               twice > 1.6 * one && half > 0 && half < 0.75 * one && slow > 0 && fast > 0, $"{half:F0} / {one:F0} / {twice:F0} s; slow {slow:F0}, fast {fast:F0} s");
    }

    // Five summoned a few seconds apart by someone who watches: they don't leave together, and the storm ends.
    private static void Five()
    {
        List<double> storms = new List<double>(), together = new List<double>();
        for (uint seed = 1; seed <= 200; seed++)
        {
            var at = OnLand(new Rng(seed));
            var ends = new List<double>();
            for (uint i = 0; i < 5; i++)
            {
                var plan = TornadoPlan.Summon(seed * 7919 + i * 2654435761u, i == 4 ? TornadoKind.Super : TornadoKind.Normal, at, 0);
                ends.Add(6 * i + 40 + plan.Buildup + Live(plan, seed % 2 == 0 ? Who.Watches : Who.Stands, at, seed + i).life);
            }
            ends.Sort();
            storms.Add(ends[4]);
            together.Add(ends[4] - ends[0]);
        }
        _check("B266 five at once: the storm is over within 18 minutes", storms.Max() < 18 * 60, $"{Spread(storms, " s")}; first to last {Spread(together, " s")}");
    }
}
