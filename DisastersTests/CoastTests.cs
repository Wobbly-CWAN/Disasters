using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Disasters;

/// <summary>The outer beaches, the open sea and boats (B280 to B290): where a tornado can be called, that it comes there, and
/// that nothing it moves goes through a wall.</summary>
internal static class CoastTests
{
    private const double G = 19.62, Dt = 1.0 / 60;
    private static Action<string, bool, string> _check;

    // The driest points farthest out on each side, from the game's terrain, and the sea's corners and sides by the walls.
    private static readonly Point2[] Outermost = { new Point2(1355, 790), new Point2(-1340, 685), new Point2(-555, 1415), new Point2(-1155, -1370) };
    private static readonly Point2[] ByTheWalls =
    {
        new Point2(1470, 1470), new Point2(-1470, 1470), new Point2(1470, -1470), new Point2(-1470, -1470),
        new Point2(1485, 0), new Point2(-1485, 0), new Point2(0, 1485), new Point2(0, -1485),
    };

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Messages();
        Places();
        var coast = Coast();
        var sea = Sea();
        Paths("the coast", coast, 0);
        Paths("the sea", sea, 0.05);
        Paths("the outermost beaches", Outermost.SelectMany(p => Enumerable.Repeat(p, 25)).ToList(), 0);
        Paths("by the walls", ByTheWalls.SelectMany(p => Enumerable.Repeat(p, 25)).ToList(), 0.3);
        Followed();
        Cost(coast.Concat(sea).ToList());
        var edge = Outermost.Concat(ByTheWalls).Concat(coast.Where(p => Far(p) > 1250)).ToList();
        foreach (var kind in new[] { TornadoKind.Normal, TornadoKind.Super })
        {
            Taken("the game's walls", kind, edge);
            Borders.At = 3000;
            try
            {
                Taken("walls moved out to 3,000 m", kind, new[] { new Point2(2900, 0), new Point2(-2900, 2900), new Point2(1600, -1600), new Point2(0, 2985),
                                                                  new Point2(1355, 790), new Point2(-555, 1415) }.SelectMany(p => Enumerable.Repeat(p, 5)).ToList());
            }
            finally { Borders.At = Borders.GameWalls; }
        }
        Unmoved();
        BoatRules();
        BoatLandings();
        BoatsFly();
    }

    private static double Far(Point2 p) => Math.Max(Math.Abs(p.X), Math.Abs(p.Z));

    private static bool Terrain(double x, double z, out double h)
    {
        h = Island.Land(new Point2(x, z)) ? Math.Max(7.5, Island.Height(x, z)) : -15;
        return Math.Abs(x) <= 1500 && Math.Abs(z) <= 1500;
    }

    private static List<Point2> Grid(Func<Point2, bool> wanted, double step)
    {
        var all = new List<Point2>();
        for (double x = -1450; x <= 1450; x += step)
            for (double z = -1450; z <= 1450; z += step)
                if (wanted(new Point2(x, z))) all.Add(new Point2(x, z));
        return all;
    }

    private static List<Point2> Coast() => Grid(p => Island.Land(p) && new[] { (50, 0), (-50, 0), (0, 50), (0, -50) }
        .Any(d => !Island.Land(new Point2(p.X + d.Item1, p.Z + d.Item2))), 50);

    private static List<Point2> Sea() => Grid(p => !Island.Land(p), 100);

    // ------------------------------------------------------------------ what it says

    private static void Messages()
    {
        int looked = 0;
        var fine = new SummonFacts
        {
            Active = true, Island = true, Tornados = true, LoadFailed = false, Loaded = true, Super = false, Supertornados = true, Online = null,
            Running = 0, Most = 5, Asked = true,
            Player = new TargetPlayer { HasPosition = true, Y = 8 }, Place = () => { looked++; return Place.Open; },
        };
        string With(Func<SummonFacts, SummonFacts> change) => Refusals.Of(change(fine));
        _check("B280 nothing in the way", Refusals.Of(fine) == null, "");
        var mode = fine;
        mode.WhyOff = "Off while Race is running.";
        var on = Refusals.Of(mode);
        mode.Active = false;
        _check("B280 in a game mode the refusal names it", on == null && Refusals.Of(mode) == mode.WhyOff, on + " / " + Refusals.Of(mode));
        int refused = 0;
        foreach (var p in Outermost.Concat(ByTheWalls).Concat(new[] { new Point2(0, 0), new Point2(5000, -9000) }))
            foreach (double y in new[] { -19.0, 5, 8, 480 })
                if (With(f => { f.Player.X = p.X; f.Player.Z = p.Z; f.Player.Y = y; return f; }) != null) refused++;
        _check("B280 works on every beach, at sea, on the seabed, high in the air and past the walls", refused == 0, $"{refused} of 56 refused");
        looked = 0;
        var said = new Dictionary<string, string>
        {
            ["space"] = With(f => { f.Island = false; return f; }),
            ["space, dead in a cave"] = With(f => { f.Island = false; f.Player.Dead = true; f.Place = () => Place.Cave; return f; }),
            ["online"] = With(f => { f.Online = "Not in online games yet"; return f; }),
            ["five"] = With(f => { f.Running = 5; return f; }),
            ["dead"] = With(f => { f.Player.Dead = true; return f; }),
            ["cutscene"] = With(f => { f.Player.InCutscene = true; return f; }),
            ["no position"] = With(f => { f.Player.HasPosition = false; return f; }),
        };
        bool none = looked == 0;
        said["cave"] = With(f => { f.Place = () => Place.Cave; return f; });
        said["closed room"] = With(f => { f.Place = () => Place.Closed; return f; });
        _check("B280 Space refuses first", said["space"] == "Only on the island" && said["space, dead in a cave"] == "Only on the island", said["space"]);
        _check("B280 a cave and a closed room", said["cave"] == Refusals.Indoors && said["closed room"] == Refusals.Indoors, Refusals.Indoors);
        _check("B280 each reason has its own words", said.Values.Distinct().Count() == 7 && said.Values.All(s => s != null && s.Length <= 40 && !s.Contains("outside first")),
               string.Join("; ", said.Values.Distinct()));
        _check("B280 the look round is only taken when nothing else refuses", none, "");
    }

    // ------------------------------------------------------------------ what kind of place

    // Boxes to stand among; the ground is flat at 0 but for what is under a hill.
    private sealed class Site
    {
        private readonly List<(double X0, double X1, double Y0, double Y1, double Z0, double Z1)> _boxes = new List<(double, double, double, double, double, double)>();
        internal double Hill = double.NaN;
        internal bool Tunnel;
        internal int Rays;

        internal Site Box(double x0, double x1, double y0, double y1, double z0, double z1) { _boxes.Add((x0, x1, y0, y1, z0, z1)); return this; }

        // Four walls and a roof, with a doorway in the wall at +x from gap0 to gap1.
        internal Site Room(double half, double gap0 = 0, double gap1 = 0, double height = 4)
        {
            Box(-half, half, height, height + 0.3, -half, half);
            Box(-half - 0.3, -half, 0, height, -half, half);
            Box(-half, half, 0, height, half, half + 0.3);
            Box(-half, half, 0, height, -half - 0.3, -half);
            if (gap1 <= gap0) return Box(half, half + 0.3, 0, height, -half, half);
            return Box(half, half + 0.3, 0, height, -half, gap0).Box(half, half + 0.3, 0, height, gap1, half).Box(half, half + 0.3, 2.2, height, gap0, gap1);
        }

        private double Ray(V3 from, V3 way, double reach)
        {
            Rays++;
            double nearest = reach;
            foreach (var b in _boxes)
            {
                double near = 0, far = nearest;
                bool Slab(double at, double along, double lo, double hi)
                {
                    if (Math.Abs(along) < 1e-9) return at > lo && at < hi;
                    double a = (lo - at) / along, c = (hi - at) / along;
                    near = Math.Max(near, Math.Min(a, c));
                    far = Math.Min(far, Math.Max(a, c));
                    return near < far;
                }
                if (Slab(from.X, way.X, b.X0, b.X1) && Slab(from.Y, way.Y, b.Y0, b.Y1) && Slab(from.Z, way.Z, b.Z0, b.Z1)) nearest = Math.Min(nearest, near);
            }
            return nearest;
        }

        internal Place At(double x, double y, double z)
        {
            Rays = 0;
            return Enclosure.Of(new V3(x, y, z), Tunnel, p => Hill > p.Y + 1, p => Ray(p, new V3(0, 1, 0), 60) >= 60, Ray);
        }
    }

    private static void Places()
    {
        void Is(string what, Place want, Site site, double x = 0, double y = 1.7, double z = 0)
        {
            var got = site.At(x, y, z);
            _check($"B281 {what}: {want}", got == want && site.Rays < 5000, $"{got}, {site.Rays} rays");
        }
        Is("a beach, the sea, a boat's deck", Place.Open, new Site());
        Is("on a roof", Place.Open, new Site().Room(5), 0, 6);
        Is("in the air", Place.Open, new Site().Room(5), 0, 300);
        Is("diving", Place.Open, new Site { Hill = -20 }, 0, -10);
        Is("under a porch", Place.Open, new Site().Box(-2, 2, 3, 3.3, -4, 4).Box(-2.3, -2, 0, 3, -4, 4));
        Is("under a bridge", Place.Open, new Site().Box(-8, 8, 6, 7, -200, 200));
        Is("in a car park with open sides", Place.Open, new Site().Box(-25, 25, 4, 4.4, -25, 25).Box(-25, 25, 0, 1, 25, 25.3).Box(-25, 25, 0, 1, -25.3, -25));
        Is("in a room with its door shut", Place.Closed, new Site().Room(5));
        Is("in a room with its door open", Place.Open, new Site().Room(5, 1, 2.2));
        Is("by the wall of a room", Place.Closed, new Site().Room(5), 4.95);
        Is("in the corner farthest from an open door", Place.Open, new Site().Room(8, 5, 6.2), -7.5, 1.7, -7.5);
        Is("in a big shop with its doors shut", Place.Closed, new Site().Room(35, 0, 0, 12), 10, 1.7, -20);
        Is("in a big shop with its doors open", Place.Open, new Site().Room(20, -1.5, 1.5, 12), -15, 1.7, 14);
        // A back room, its door to the front room round a corner from the open front door.
        Is("in a back room of an open house", Place.Open, new Site().Room(6, 3, 4.5).Box(-0.1, 0.1, 0, 4, -6, 3).Box(-0.1, 0.1, 0, 4, 4.5, 6), -4, 1.7, -4);
        Is("in a back room with its door shut", Place.Closed, new Site().Room(6, 3, 4.5).Box(-0.1, 0.1, 0, 4, -6, 6), -4, 1.7, -4);
        Is("in a cave", Place.Cave, new Site { Hill = 40, Tunnel = true }.Room(10));
        Is("in a cave without the game's mark", Place.Cave, new Site { Hill = 40 }.Room(10, -2, 2));
        Is("in a road tunnel", Place.Cave, new Site { Tunnel = true }.Box(-6, 6, 6, 7, -30, 30));
        Is("in front of a tunnel's mouth", Place.Open, new Site { Tunnel = true }.Box(-6, 6, 6, 7, 3, 30));
    }

    // ------------------------------------------------------------------ whether it comes

    // Close to a wall some come from behind it, or it would have to be refused there: a tornado passes a wall, and lifts once inside.
    private static void Paths(string where, List<Point2> points, double over)
    {
        foreach (var kind in new[] { TornadoKind.Normal, TornadoKind.Super })
        {
            int outside = 0, wild = 0, missed = 0, broken = 0;
            double farthest = 0;
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                uint seed = (uint)(i * 7 + 3);
                var all = new[] { p };
                var summon = TornadoPlan.Summon(seed, kind, p, seed * 37 % 360, Terrain, null, null, all);
                var natural = TornadoPlan.Natural(seed, kind, p, Terrain, null, all);
                if (!PathBuilder.InBounds(summon.Path, p)) outside++;
                if (!PathBuilder.InBounds(natural.Path, p)) wild++;
                foreach (var plan in new[] { summon, natural })
                {
                    if (Math.Abs(plan.Path.At(plan.Path.ArrivalAge).DistanceTo(p) - plan.Miss) > 3) missed++;
                    if (plan.Path.Faults >= PathBuilder.TooCloseFault || !(plan.Life > plan.Path.ArrivalAge) || double.IsNaN(plan.Path.Start.X)
                        || LifeCurve.At(plan, plan.Path.ArrivalAge).Power < 0.94) broken++;
                    farthest = Math.Max(farthest, Far(plan.Path.Start));
                }
            }
            _check($"B282 {kind}, {where}: comes to the player", missed == 0 && broken == 0 && outside <= over * points.Count && wild <= (over + 0.1) * points.Count,
                $"{points.Count} places; {missed} miss, {broken} broken, {outside} summoned and {wild} by themselves pass outside; starts at most {farthest:F0} m out");
        }
    }

    // Aimed again at touchdown at someone who has walked to the beach, or sailed on.
    private static void Followed()
    {
        int aimed = 0, outside = 0, missed = 0;
        for (uint seed = 1; seed <= 400; seed++)
        {
            var p = Outermost[seed % 4];
            var plan = TornadoPlan.Summon(seed, TornadoKind.Normal, new Point2(p.X * 0.95, p.Z * 0.95), seed, Terrain);
            if (!plan.ReAim(p, true)) continue;
            aimed++;
            if (!PathBuilder.InBounds(plan.Path, p)) outside++;
            if (Math.Abs(plan.Path.At(plan.Path.ArrivalAge).DistanceTo(p) - plan.Miss) > 3) missed++;
        }
        _check("B283 follows a player to the outermost beaches", aimed > 200 && missed == 0 && outside <= aimed / 10, $"{aimed} aimed again, {missed} miss, {outside} pass farther out");
    }

    private static void Cost(List<Point2> far)
    {
        double Time(IReadOnlyList<Point2> at)
        {
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 300; i++) TornadoPlan.Summon((uint)i, TornadoKind.Super, at[i * 13 % at.Count], i, Terrain);
            return watch.Elapsed.TotalMilliseconds / 300;
        }
        var inland = Grid(p => Island.Land(p) && Island.OutsideIn(p) > 400, 100);
        Time(inland);
        double before = Math.Min(Time(inland), Time(inland)), now = Math.Min(Time(far), Time(far));
        _check("B284 planning one by the sea costs about what it does inland", now < 3 * before + 1, $"{now:F2} ms a plan, inland {before:F2}");
    }

    // ------------------------------------------------------------------ what it does there

    private static Twister At(TornadoPlan plan, double age)
    {
        var s = LifeCurve.At(plan, age);
        Point2 a = plan.Path.At(age), b = plan.Path.At(age + 0.1);
        return LifeCurve.Forces(s, new V3(a.X, 6.5, a.Z), new V3((b.X - a.X) * 10, 0, (b.Z - a.Z) * 10), plan.Kind == TornadoKind.Super);
    }

    // Someone who stands there, someone in a car, a heavy empty car and a barrel: each by the mod's own steps.
    private static void Taken(string walls, TornadoKind tornado, List<Point2> points)
    {
        foreach (var kind in new[] { CatchKind.Player, CatchKind.Occupied, CatchKind.Heavy, CatchKind.Prop })
        {
            int lifted = 0, thrown = 0, through = 0, stuck = 0, runs = 0;
            double farthest = 0;
            for (int i = 0; i < points.Count; i++)
                for (uint n = 1; n <= 2; n++)
                {
                    var p0 = points[i];
                    var plan = TornadoPlan.Summon((uint)i * 5 + n, tornado, p0, 0, Terrain, null, null, new[] { p0 });
                    var luck = new Rng(n + (uint)i);
                    double draw = luck.Next01(), after = luck.Next01(), spread = luck.Range(1, 1.25), since = -1, rest = 0, atWall = 0;
                    V3 p = new V3(p0.X, 7.5, p0.Z), v = default;
                    bool up = false, was = false, flew = false;
                    runs++;
                    for (double age = 0; age < plan.Life; age += Dt)
                    {
                        var t = At(plan, age);
                        double d = Catch.Distance(t, p);
                        var a = default(V3);
                        if (up && (Borders.Leaving(t) || Catch.HighEnough(kind, t, p, draw) || age - since >= Catch.HoldFor(kind, t, after)))
                        {
                            up = false;
                            flew = true;
                            rest = age + Catch.Row(kind).Rest;
                            var throwing = Catch.Throw(kind, t.Strength, Catch.Outward(t, p));
                            v += kind == CatchKind.Player || kind == CatchKind.Occupied
                                ? Catch.Landing(p, v, throwing, G, Terrain, t.Super ? Catch.FallMost : double.PositiveInfinity, kind == CatchKind.Occupied)
                                : Catch.Inside(p, v, throwing, G);
                        }
                        else if (!up && age >= rest && d <= Catch.LiftRadius(kind, t) && !Borders.Leaving(t) && !Borders.Outside(p)) { up = was = true; since = age; }
                        if (up) a = Catch.Lifted(kind, t, p, v, 2, spread, G);
                        else if (age >= rest && p.Y <= 8) a = Catch.Outer(kind, t, p, v, G);
                        v += (a - new V3(0, G, 0)) * Dt;
                        if (was) v.Y = Math.Max(v.Y, -Catch.FallMost);
                        p += v * Dt;
                        // The water or the sand takes the speed away.
                        if (p.Y <= 7.5) { p.Y = 7.5; v.Y = Math.Max(0, v.Y); double k = 1 - 1.5 * Dt; v.X *= k; v.Z *= k; }
                        double far = Math.Max(Math.Abs(p.X), Math.Abs(p.Z));
                        farthest = Math.Max(farthest, far);
                        if (far > Borders.At)
                        {
                            if (p.Y > 7.5) { through++; break; }
                            // What drifts on the water stops at it: a wall is solid.
                            p = new V3(Math.Min(Borders.At, Math.Max(-Borders.At, p.X)), p.Y, Math.Min(Borders.At, Math.Max(-Borders.At, p.Z)));
                            v = default;
                        }
                        atWall = p.Y > 9 && far > Borders.At - 8 ? atWall + Dt : 0;
                        if (atWall > 3) { stuck++; break; }
                        if (flew && age > rest + 10 && kind != CatchKind.Player) break;
                    }
                    if (was) lifted++;
                    if (flew) thrown++;
                }
            // A path that passes wide of someone doesn't lift them, here as anywhere.
            _check($"B285 {tornado} {kind}, {walls}: taken, thrown, and inside the walls", through == 0 && stuck == 0 && lifted >= runs * 0.4 && thrown == lifted,
                $"{runs} runs, {lifted} lifted, {thrown} thrown, {through} through a wall, {stuck} held at one; farthest out {farthest:F0} of {Borders.At:F0} m");
        }
    }

    // Away from the walls not one number is another than before.
    private static void Unmoved()
    {
        var rng = new Rng(5);
        int changed = 0;
        for (int i = 0; i < 20000; i++)
        {
            var p = new V3(rng.Range(-1300, 1300), rng.Range(0, 200), rng.Range(-1300, 1300));
            var v = new V3(rng.Range(-40, 40), rng.Range(-35, 35), rng.Range(-40, 40));
            var a = new V3(rng.Range(-60, 60), rng.Range(-60, 60), rng.Range(-60, 60));
            if ((Borders.Hold(p, v, a) - a).Length > 0 || (Borders.Inward(p, a, 60) - a).Length > 0) changed++;
        }
        _check("B286 away from the walls the forces are what they were", changed == 0, $"{changed} of 20,000");
    }

    // ------------------------------------------------------------------ boats

    private static void BoatRules()
    {
        int boats = 0, hover = 0;
        var wrong = new List<string>();
        using (var gzip = new GZipStream(typeof(CoastTests).Assembly.GetManifestResourceStream("loose.tsv.gz"), CompressionMode.Decompress))
        using (var reader = new StreamReader(gzip))
        {
            reader.ReadLine();
            for (string line; (line = reader.ReadLine()) != null;)
            {
                var c = line.Split('\t');
                bool craft = c[3].Contains("PlayerHoverCraft") || c[3].Contains("PlayerBumperBoat"), boat = !craft && c[3].Contains("PlayerVehicleSea");
                if (!boat && !craft) continue;
                Verdict As(bool aboard) => CatchRules.Judge(new ObjectFacts
                {
                    Name = c[1], HasOwner = true, WorldsOwn = true, Vehicle = true, Occupied = aboard,
                    Above = new HashSet<string>(c[3].Split('+')), Below = new HashSet<string>(c[4].Split('+')), Own = new HashSet<string>(c[5].Split('+')),
                });
                if (craft) hover++; else boats++;
                if (As(true) != (craft ? Verdict.Ride : Verdict.Driven) || As(false) != (craft ? Verdict.Ride : Verdict.Car)) wrong.Add($"{c[1]}: driven {As(true)}, empty {As(false)}");
            }
        }
        _check("B287 every boat placed on the island is taken, driven or empty; hovercraft and bumper boats are left alone", boats > 0 && wrong.Count == 0,
               $"{boats} boats, {hover} hovercraft and bumper boats; {string.Join("; ", wrong.Distinct().Take(6))}");
    }

    private static void BoatLandings()
    {
        // A shore along x = 0: land to the west.
        bool Shore(double x, double z, out double h) { h = x < 0 ? 9 : -15; return true; }
        int ashore = 0, beached = 0;
        var rng = new Rng(9);
        for (int i = 0; i < 2000; i++)
        {
            var from = new V3(rng.Range(-25, 40), rng.Range(40, 100), rng.Range(-50, 50));
            var v = new V3(rng.Range(-15, 15), rng.Range(0, 10), rng.Range(-15, 15));
            double a = rng.Range(0, 2 * Math.PI);
            var thrown = Catch.Throw(CatchKind.Occupied, 1, new V3(Math.Cos(a), 0, Math.Sin(a)));
            double Lands(V3 t) { double up = v.Y + t.Y; return from.X + (v.X + t.X) * (up + Math.Sqrt(up * up + 2 * G * (from.Y - (from.X < 0 ? 9 : 6.5)))) / G; }
            bool could = Enumerable.Range(0, 12).Any(k => Lands(new V3(8 * Math.Cos(a + k * Math.PI / 6), thrown.Y, 0)) > 0);
            if (could && Lands(Catch.Landing(from, v, thrown, G, Shore, double.PositiveInfinity, true)) < 0) beached++;
            if (Lands(Catch.Landing(from, v, thrown, G, Shore)) < 0) ashore++;
        }
        _check("B288 a driven boat is thrown onto the water, a car onto the land", beached <= 150 && ashore > 1000, $"{beached} of 2000 boats beached with water in reach, {ashore} cars ashore");
    }

    private sealed class Boat
    {
        internal string Name;
        /// <summary>From the prefabs: its engine (m/s², and the speed in m/s it would reach), and how hard the water brakes it upward,
        /// sideways and ahead, per second with the whole hull under.</summary>
        internal double Engine, Up, Side, Ahead, Half;
    }

    private static readonly Boat[] Fleet =
    {
        new Boat { Name = "jet ski", Engine = 40, Up = 15.6, Side = 7.8, Ahead = 3.0, Half = 2.1 },
        new Boat { Name = "speedboat", Engine = 32, Up = 7.7, Side = 2.6, Ahead = 0.6, Half = 7.7 },
        new Boat { Name = "super yacht", Engine = 25, Up = 5.8, Side = 8.2, Ahead = 0.8, Half = 8 },
        new Boat { Name = "motorboat", Engine = 12, Up = 26, Side = 8.7, Ahead = 2.6, Half = 4.2 },
        new Boat { Name = "small fishing boat", Engine = 15, Up = 2.5, Side = 2.7, Ahead = 0.4, Half = 7.5 },
        new Boat { Name = "fishing boat", Engine = 15, Up = 2.5, Side = 2.1, Ahead = 0.1, Half = 8 },
        new Boat { Name = "yacht", Engine = 12, Up = 3, Side = 3, Ahead = 0.4, Half = 8 },
        new Boat { Name = "tug", Engine = 8, Up = 1.5, Side = 1.5, Ahead = 0.2, Half = 8 },
        new Boat { Name = "transport boat", Engine = 6, Up = 2.3, Side = 1.2, Ahead = 0.4, Half = 8 },
    };

    private struct Sailed { internal bool Lifted, Thrown, Away; internal double Top, Floats, Closest; }

    // The game's water: it carries the boat at its waterline and brakes it by how much of the hull is under; the engine pushes toward a
    // speed, only while the boat is in the water. The driver steers straight away from the tornado, sits still, or heads into it.
    private static Sailed Sail(Boat boat, bool aboard, int throttle, double from, Twister t, double middle, bool old = false)
    {
        var kind = aboard ? CatchKind.Occupied : CatchKind.Car;
        var r = new Sailed { Closest = double.PositiveInfinity };
        double sea = 6.5, since = 0, thrown = -1;
        V3 p = new V3(middle - from, sea, 0), v = default;
        t.Foot = new V3(middle, sea, 0);
        bool up = false;
        for (double now = 0; now < 90; now += Dt)
        {
            double d = Catch.Distance(t, p), under = Math.Min(2, Math.Max(0, 1 - (p.Y - sea) / 1.5));
            r.Closest = Math.Min(r.Closest, d);
            var inward = (t.Foot - p).Flat * (1 / Math.Max(1e-6, d));
            double along = v.X * inward.X + v.Z * inward.Z, across = v.X * inward.Z - v.Z * inward.X, wet = Math.Min(1, under);
            var a = new V3(0, G * under - G - boat.Up * wet * v.Y, 0) - inward * (boat.Ahead * wet * along) - new V3(inward.Z, 0, -inward.X) * (boat.Side * wet * across);
            if (aboard && throttle != 0 && under > 0.2) a += inward * (-throttle * boat.Engine) - v;
            if (!aboard && !up && thrown < 0) a -= v * 3;
            if (up && Catch.HighEnough(kind, t, p, 0.5))
            {
                up = false;
                r.Thrown = true;
                thrown = now;
                v += Catch.Landing(p, v, Catch.Throw(kind, t.Strength, Catch.Outward(t, p)), G, (double x, double z, out double h) => { h = -15; return true; }, 35, true);
            }
            else if (thrown < 0 && !up && d <= Catch.LiftRadius(kind, t)) { up = r.Lifted = true; since = now; }
            // 0.1.0 let go of whoever it lifted past 1,250 m, in the same step.
            if (old && up && aboard && Math.Abs(p.X) > 1250) { up = false; thrown = now; }
            if (up) a += Catch.Lifted(kind, t, p, v, boat.Half, 1.1, G);
            else if (thrown < 0) a += Catch.Outer(kind, t, p, v, G, 0, !old);
            v += a * Dt;
            p += v * Dt;
            r.Top = Math.Max(r.Top, p.Y - sea);
            if (thrown >= 0 && now > thrown + 20) break;
            if (thrown < 0 && !up && d > Catch.PullRadius(kind, t) + 20) { r.Away = true; break; }
        }
        r.Floats = p.Y - sea;
        return r;
    }

    private static void BoatsFly()
    {
        Twister Tornado(double height, bool super) => new Twister { Height = height, Width = 0.82, Power = 1, Strength = super ? 1.6 : Math.Sqrt(0.82 * height / 70), Super = super };
        foreach (var (name, t) in new[] { ("small", Tornado(80, false)), ("normal", Tornado(120, false)), ("super", Tornado(440, true)) })
            foreach (double middle in new[] { 700.0, 1330 })
            {
                double lift = Catch.LiftRadius(CatchKind.Occupied, t), win = Catch.WinRadius(CatchKind.Occupied, t), pull = Catch.PullRadius(CatchKind.Occupied, t);
                var bad = new List<string>();
                double lowest = double.PositiveInfinity;
                void Flies(Boat b, string how, Sailed s)
                {
                    lowest = Math.Min(lowest, s.Top);
                    if (!s.Lifted || !s.Thrown || s.Top < 20 || Math.Abs(s.Floats) > 1.5) bad.Add($"{b.Name} {how}: up {s.Top:F0} m, closest {s.Closest:F0}, ends {s.Floats:F1}");
                }
                foreach (var b in Fleet)
                {
                    Flies(b, "empty", Sail(b, false, 0, Math.Min(pull, Catch.PullRadius(CatchKind.Car, t)) * 0.9, t, middle));
                    Flies(b, "stopped", Sail(b, true, 0, pull * 0.95, t, middle));
                    Flies(b, "heading in", Sail(b, true, -1, pull * 0.95, t, middle));
                    Flies(b, "full speed away from near it", Sail(b, true, 1, win * 0.98, t, middle));
                    Flies(b, "full speed away in the lift", Sail(b, true, 1, lift * 0.95, t, middle));
                }
                _check($"B289 every boat flies out of the water and floats again: {name} tornado, {middle:F0} m out", bad.Count == 0, bad.Count == 0 ? $"45 rides, at least {lowest:F0} m up" : string.Join("; ", bad.Take(5)));
                var kept = Fleet.Where(b => !Sail(b, true, 1, pull * 0.97, t, middle).Away).Select(b => b.Name).ToList();
                _check($"B290 full speed away at the edge gets every boat out: {name} tornado, {middle:F0} m out", kept.Count == 0, string.Join(", ", kept));
            }
        var normal = Tornado(120, false);
        var ran = Fleet.Where(b => Sail(b, true, 1, Catch.WinRadius(CatchKind.Occupied, normal) * 0.98, normal, 700, true).Away).Select(b => b.Name).ToList();
        int dropped = Fleet.Count(b => Sail(b, true, 0, 100, normal, 1330, true).Top < 3), empty = Fleet.Count(b => Sail(b, false, 0, 100, normal, 1330, true).Top > 20);
        _check("B289 the model shows both faults of 0.1.0", ran.Count > 0 && dropped == Fleet.Length && empty == Fleet.Length,
               $"outran it from near the funnel: {string.Join(", ", ran)}; past 1,250 m {dropped} of 9 driven stayed down, {empty} of 9 empty flew");
    }
}
