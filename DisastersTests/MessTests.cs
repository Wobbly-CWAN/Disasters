using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Disasters;
using Disasters.Flood;
using Disasters.Water;

namespace DisastersTests;

/// <summary>What the water leaves and how it is cleaned up, without the game: B667 to B682.</summary>
internal static partial class MessTests
{
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Clock();
        Thresholds();
        Watched();
        Turns();
        Stains();
        Shapes();
        Sizes();
        Counts();
        Paper();
        Sources();
        Home();
        PickedUp();
        Flags();
        PutBack();
        Reasons();
        Wired();
    }

    private static void Reasons()
    {
        var wrong = new List<string>();
        var said = new[] { "not dry long enough", "held", "at home", "part not loaded", "doubled", "home not dry long enough",
                           "near a player", "in view", "not clear long enough", "no room" };
        for (int i = 0; i < said.Length; i++)
        {
            // It and everything after it holds: it is the one named, and nothing after it is asked.
            int asked = 0;
            var got = MessRules.First(h => { asked++; return (int)h >= i; });
            if (MessRules.Said(got) != said[i] || asked != i + 1) wrong.Add($"{said[i]}: got {MessRules.Said(got)}, asked {asked}");
        }
        if (MessRules.First(_ => false) != null) wrong.Add("a reason with nothing holding");
        _check("B906 why a due thing stays: each reason, the first in order", wrong.Count == 0, string.Join("; ", wrong));
    }

    private static void Clock()
    {
        const double Step = 1.0 / 60;
        double worst = 0, peaks = 0;
        var wrong = new List<string>();
        for (uint seed = 1; seed <= 100; seed++)
        {
            var plan = new FloodPlan(seed, FloodSize.Random);
            // Every fifth is stopped, in each phase in turn.
            if (seed % 5 == 0)
            {
                var phase = (FloodPhase)(seed / 5 % 5);
                plan = plan.Fall(plan.Begins(phase) + 7, 30);
            }
            var clock = new LevelClock();
            var last = new double[LevelClock.Heights];
            for (int i = 0; i < last.Length; i++) last[i] = double.NegativeInfinity;
            double now = 0, peak = 0, end = plan.Begins(FloodPhase.After) + 1;
            for (double age = 0; age < end; age += Step * 4)
            {
                now += Step * 4;
                double level = plan.LevelAt(age);
                peak = Math.Max(peak, level);
                clock.Step(level, now);
                for (int m = 0; m < last.Length; m++)
                    if (level >= m) last[m] = now;
            }
            peaks = Math.Max(peaks, Math.Abs(clock.Highest - peak));
            for (int m = 7; m < 59; m++)
            {
                double y = m + 0.5, dry = clock.DryFor(y, now);
                bool wet = !double.IsNegativeInfinity(last[m]);
                if (clock.WasWet(y) != wet) { wrong.Add($"seed {seed}: {y} wet {wet}"); continue; }
                if (!wet) continue;
                // Between the water's leaving of the metre over it and of its own.
                double soonest = now - last[m], latest = double.IsNegativeInfinity(last[m + 1]) ? double.PositiveInfinity : now - last[m + 1];
                double off = Math.Max(soonest - dry, dry - latest);
                worst = Math.Max(worst, off);
            }
        }
        var never = new LevelClock();
        never.Step(20, 5);
        _check("B667 the level clock over 100 floods: each metre's dry time, and the highest level",
               wrong.Count == 0 && worst <= Step * 4 + 1e-9 && peaks < 1e-9 && double.IsPositiveInfinity(never.DryFor(30, 100))
               && never.DryFor(10.5, 100) == 95 && never.DryFor(70, 100) > 1e9,
               $"worst {worst:F3} s, peak off {peaks:F3}; {string.Join("; ", wrong.Take(3))}");
    }

    private static void Thresholds()
    {
        var wrong = new List<string>();
        foreach (double speed in new[] { 1.0, 0.2, 20 })
        {
            MessRules.Wait At(double dry) => MessRules.At(dry / speed, speed);
            if (At(59).May) wrong.Add($"x{speed}: may at 59");
            var early = At(61);
            var still = At(299);
            var late = At(301);
            if (!early.May || early.InView || early.Near != 25 || Math.Abs(early.ClearFor - 5 / speed) > 1e-9) wrong.Add($"x{speed}: 61");
            if (!still.May || still.InView || still.Near != 25) wrong.Add($"x{speed}: 299");
            if (!late.May || !late.InView || late.Near != 10 || Math.Abs(late.ClearFor - 1 / speed) > 1e-9) wrong.Add($"x{speed}: 301");
        }
        if (MessRules.At(double.NegativeInfinity, 1).May || !MessRules.At(double.PositiveInfinity, 1).InView) wrong.Add("never wet");
        _check("B668 the thresholds at 59, 61, 299 and 301 s, all scaled by the clean-up's speed", wrong.Count == 0, string.Join("; ", wrong));
    }

    // ------------------------------------------------------------------ B669, B670: players and what lies about

    private sealed class Thing
    {
        internal MessKind Kind;
        internal double X, Z;
        internal float ClearFor, ClearAt, Fading;
        internal bool Gone;
        internal bool Solid => Kind >= MessKind.Debris;
    }

    private sealed class Watcher
    {
        internal double X, Z, Yaw;

        internal bool Sees(double x, double z, double radius)
        {
            double dx = x - X, dz = z - Z, sin = Math.Sin(Yaw), cos = Math.Cos(Yaw);
            double high = Math.Tan(60 * Math.PI / 360);
            return Sight.InView(dx * cos - dz * sin, -1.6, dx * sin + dz * cos, high * 16 / 9, high, radius);
        }

        internal double Away(Thing t) => Math.Sqrt((t.X - X) * (t.X - X) + (t.Z - Z) * (t.Z - Z));
    }

    /// <summary>The game's clean-up with plain things: the rotation of the looks, the turns and the second look before taking.
    /// </summary>
    private sealed class Street
    {
        internal readonly List<Thing> Things = new List<Thing>();
        internal readonly List<Watcher> Watchers = new List<Watcher>();
        internal readonly List<string> Wrong = new List<string>();
        private double _nextLook, _nextTurn;
        private int _dirt, _due, _bits;
        internal double Now = 1;

        internal void Fill(Func<(double X, double Z)> place)
        {
            var many = new[] { 80, 60, 24, 5, 40, 8 };
            for (int kind = 0; kind < many.Length; kind++)
                for (int i = 0; i < many[kind]; i++)
                {
                    var (x, z) = place();
                    Things.Add(new Thing { Kind = (MessKind)kind, X = x, Z = z });
                }
        }

        private bool Unseen(Thing t) => !Watchers.Any(w => w.Sees(t.X, t.Z, MessRules.Size(t.Kind).Radius));

        private bool Clear(Thing t, float near) => Unseen(t) && Watchers.All(w => w.Away(t) >= near);

        // The place went dry at time 1.
        private MessRules.Wait Rules => MessRules.At(Now - 1, 1);

        private void Looked(Thing t) => MessRules.Looked(ref t.ClearFor, ref t.ClearAt, (float)Now, Clear(t, Rules.Near));

        private void Rotate(List<Thing> list, ref int at, int most)
        {
            for (int n = 0; n < most && n < list.Count; n++) Looked(list[at++ % list.Count]);
        }

        private void Look()
        {
            var left = Things.Where(t => !t.Gone).ToList();
            Rotate(left.Where(t => t.Kind == MessKind.Dirt).ToList(), ref _dirt, MessRules.Stains);
            Rotate(left.Where(t => t.Kind == MessKind.Thing || t.Kind == MessKind.Car).ToList(), ref _due, MessRules.Due);
            Rotate(left.Where(t => t.Kind == MessKind.Bits).ToList(), ref _bits, MessRules.Groups);
            foreach (var t in left)
                if (t.Kind == MessKind.Debris || t.Kind == MessKind.Wreck) Looked(t);
        }

        private int Take(MessKind kind, int most)
        {
            var rules = Rules;
            int taken = 0;
            foreach (var t in Things)
            {
                if (taken >= most) break;
                if (t.Gone || t.Kind != kind || t.Fading > 0 || !rules.May) continue;
                bool ready = MessRules.Ready(rules, t.ClearFor) && Clear(t, rules.Near);
                if (ready) Remove(t, rules);
                else if (rules.InView && !t.Solid) t.Fading = (float)Now;
                else continue;
                taken++;
            }
            return taken;
        }

        private void Remove(Thing t, in MessRules.Wait rules)
        {
            t.Gone = true;
            if (!t.Solid) return;
            if (!Unseen(t)) Wrong.Add($"{t.Kind} taken in view at {Now:F0}");
            float near = rules.Near;
            if (Watchers.Any(w => w.Away(t) < near)) Wrong.Add($"{t.Kind} taken within {rules.Near} m at {Now:F0}");
        }

        internal void Step()
        {
            Now += 0.5;
            foreach (var t in Things)
                if (t.Fading > 0 && Now - t.Fading >= MessRules.Fade) t.Gone = true;
            if (Now >= _nextLook) { _nextLook = Now + MessRules.Look; Look(); }
            if (Now >= _nextTurn) { _nextTurn = Now + MessRules.Every; MessRules.Turn(Take); }
        }
    }

    private static void Watched()
    {
        var wrong = new List<string>();
        int before = 0, left = 0;
        for (uint seed = 1; seed <= 200; seed++)
        {
            var rng = new Rng(seed);
            var street = new Street();
            street.Fill(() => (rng.Range(-60, 60), rng.Range(-60, 60)));
            for (int i = 0; i < 2; i++) street.Watchers.Add(new Watcher { X = rng.Range(-30, 30), Z = rng.Range(-30, 30), Yaw = rng.Range(0, 6) });
            var turn = new[] { rng.Range(-0.3, 0.3), rng.Range(-0.3, 0.3) };
            while (street.Now < 250)
            {
                for (int i = 0; i < 2; i++)
                {
                    var w = street.Watchers[i];
                    if (rng.Next01() < 0.05) turn[i] = rng.Range(-1, 1);
                    w.Yaw += turn[i] * 0.5;
                    w.X = Math.Max(-60, Math.Min(60, w.X + Math.Sin(w.Yaw) * 1.5));
                    w.Z = Math.Max(-60, Math.Min(60, w.Z + Math.Cos(w.Yaw) * 1.5));
                }
                street.Step();
            }
            before += street.Things.Count(t => t.Gone);
            double gone = street.Now;
            foreach (var w in street.Watchers) { w.X = 1000; w.Z = 1000; w.Yaw = Math.PI / 4; }
            while (street.Now < gone + 300) street.Step();
            left += street.Things.Count(t => !t.Gone);
            wrong.AddRange(street.Wrong.Take(2));
        }
        _check("B669 two players walking and turning: nothing solid taken in view or near, all gone 300 s after they left",
               wrong.Count == 0 && left == 0 && before > 0, $"{before} gone while there, {left} left; {string.Join("; ", wrong.Take(4))}");

        var still = new Street();
        var draw = new Rng(7);
        still.Watchers.Add(new Watcher());
        still.Fill(() => (draw.Range(-8, 8), draw.Range(14, 40)));
        double loose = 0;
        while (still.Now < 3600)
        {
            still.Step();
            if (loose == 0 && still.Things.All(t => t.Solid || t.Gone)) loose = still.Now - 1;
        }
        int solid = still.Things.Count(t => t.Solid), there = still.Things.Count(t => t.Solid && !t.Gone);
        // 8 turns of paper and 30 of stains.
        double most = MessRules.Late + MessRules.Fade + 38 * MessRules.Every + 2;
        _check("B670 one who never looks away: every solid thing is there after an hour, stains and paper are gone",
               solid == there && loose > MessRules.Late && loose <= most,
               $"{there} of {solid} solid there; loose gone at {loose:F0} s, at most {most:F0}");
    }

    private static void Turns()
    {
        var wrong = new List<string>();
        var want = new[] { 10, 2, 1, 1, 4, 1 };
        for (int mask = 0; mask < 64; mask++)
        {
            var asked = new List<(MessKind, int)>();
            var got = MessRules.Turn((kind, most) =>
            {
                asked.Add((kind, most));
                return (mask & 1 << (int)kind) != 0 ? most : 0;
            });
            int first = Enumerable.Range(0, 6).Where(i => (mask & 1 << i) != 0).DefaultIfEmpty(-1).First();
            if ((got.HasValue ? (int)got.Value : -1) != first) wrong.Add($"mask {mask}: {got}");
            if (asked.Count != (first < 0 ? 6 : first + 1) || asked.Any(a => a.Item2 != want[(int)a.Item1])) wrong.Add($"mask {mask}: asked");
        }
        _check("B671 a turn goes to the first kind that takes something, never more than its number", wrong.Count == 0,
               string.Join("; ", wrong.Take(4)));
    }

    // The cells a player walking this way asks for, with the stains they get.
    private static Dictionary<(int, int), DirtRules.Patch> Walk(uint seed, double x, double z, double dx, double dz,
                                                                ICollection<(int, int)> cleaned)
    {
        var found = new Dictionary<(int, int), DirtRules.Patch>();
        for (int i = 0; i < 40; i++, x += dx, z += dz)
            foreach (var (cx, cz) in DirtRules.Offsets)
            {
                var cell = (DirtRules.CellOf(x) + cx, DirtRules.CellOf(z) + cz);
                if (DirtRules.Lay(seed, cell.Item1, cell.Item2, cleaned, out var patch)) found[cell] = patch;
            }
        return found;
    }

    private static void Stains()
    {
        var none = new HashSet<(int, int)>();
        var east = Walk(5, 0, 0, 3, 0, none);
        var north = Walk(5, 120, -100, 0, 3, none);
        var both = east.Keys.Intersect(north.Keys).ToList();
        bool same = both.Count > 50 && both.All(c => east[c].X == north[c].X && east[c].Z == north[c].Z && east[c].R == north[c].R
                                                     && east[c].Turn == north[c].Turn && east[c].Shape == north[c].Shape);
        var cleaned = new HashSet<(int, int)>(both);
        bool stays = !Walk(5, 0, 0, 3, 0, cleaned).Keys.Any(cleaned.Contains);
        int used = 0;
        for (int x = -100; x < 100; x++)
            for (int z = -100; z < 100; z++)
                if (DirtRules.At(9, x, z, out var p)
                    && (p.R < DirtRules.Smallest || p.R > DirtRules.Largest || DirtRules.CellOf(p.X) != x || DirtRules.CellOf(p.Z) != z)) used = -100000;
                else if (DirtRules.At(9, x, z, out _)) used++;
        bool other = Walk(6, 0, 0, 3, 0, none).Keys.Except(east.Keys).Any();
        var near = DirtRules.Offsets.Select(o => o.X * o.X + o.Z * o.Z).ToList();
        _check("B672 the same seed, the same stains whatever way the player walks; a cleaned cell stays clean",
               same && stays && other && used > 11000 && used < 13000 && near.SequenceEqual(near.OrderBy(n => n)),
               $"{both.Count} shared, {used} of 40000 cells used, {near.Count} offsets");
    }

    private static void Shapes()
    {
        var wrong = new List<string>();
        var x = new double[DirtRules.Points];
        var z = new double[DirtRules.Points];
        var faces = DirtRules.Triangles;
        if (faces.Distinct().Count() != DirtRules.Points) wrong.Add("a point in no triangle");
        int patches = 0;
        var seen = new HashSet<DirtRules.Outline>();
        double longest = 0;
        for (int i = 0; i < 2000 && patches < 600; i++)
        {
            if (!DirtRules.At(3, i, -i * 7, out var patch)) continue;
            patches++;
            var shape = DirtRules.Shape(patch, 1, x, z);
            seen.Add(shape);
            longest = Math.Max(longest, DirtRules.Stretch(patch.Shape));
            for (int f = 0; f + 2 < faces.Length; f += 3)
            {
                int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                // An unused splash is left at the middle by the game, and has no alpha.
                if (a >= DirtRules.Main && (a - DirtRules.Main) / DirtRules.PerSplash >= shape.Splashes) continue;
                if ((z[b] - z[a]) * (x[c] - x[a]) - (x[b] - x[a]) * (z[c] - z[a]) <= 0) { wrong.Add($"patch {i}: triangle {f / 3} faces down"); break; }
            }
        }
        if (seen.Count != 4 || longest > DirtRules.Stretched || longest < 1.5) wrong.Add($"{seen.Count} shapes used, stretch {longest:F2}");
        _check("B673 a stain's triangles face up, all four shapes are used, stretched 1.6 at most", wrong.Count == 0 && patches > 50,
               $"{patches} patches; {string.Join("; ", wrong.Take(4))}");

        wrong.Clear();
        var spreads = new List<double>();
        for (int n = 0; n < DirtRules.Prepared.Length; n++)
        {
            var shape = DirtRules.Prepared[n];
            double Far(int p) => Math.Sqrt(shape.U[p] * shape.U[p] + shape.V[p] * shape.V[p]);
            var rim = Enumerable.Range(1 + DirtRules.Mid, DirtRules.Rim).ToList();
            var radius = rim.Select(Far).ToList();
            spreads.Add(radius.Max() - radius.Min());
            if (radius.Min() < 0.7 || radius.Max() > 1.3 || radius.Max() - radius.Min() < 0.2) wrong.Add($"shape {n}: radius {radius.Min():F2} to {radius.Max():F2}");
            var turns = new List<double>();
            for (int i = 0; i < rim.Count; i++)
            {
                int a = rim[i], b = rim[(i + 1) % rim.Count], c = rim[(i + 2) % rim.Count];
                // Neighbours never as far out as each other, three never in a straight line.
                if (Math.Abs(Far(a) - Far(b)) < 0.003) wrong.Add($"shape {n}: points {i} and next on a circle");
                double turn = Math.Atan2(shape.U[c] - shape.U[b], shape.V[c] - shape.V[b]) - Math.Atan2(shape.U[b] - shape.U[a], shape.V[b] - shape.V[a]);
                turn = Math.IEEERemainder(turn, 2 * Math.PI) * 180 / Math.PI;
                if (Math.Abs(turn) < 0.5) wrong.Add($"shape {n}: straight at {i}");
                turns.Add(turn);
            }
            if (turns.Max() - turns.Min() < 20) wrong.Add($"shape {n}: regular corners");
            if (rim.Any(p => shape.Alpha[p] != 0)) wrong.Add($"shape {n}: alpha at the rim");
            if (shape.Splashes < 2 || shape.Splashes > 4) wrong.Add($"shape {n}: {shape.Splashes} splashes");
            for (int s = 0; s < DirtRules.Splashes; s++)
                for (int k = 0; k < DirtRules.PerSplash; k++)
                {
                    float alpha = shape.Alpha[DirtRules.Main + s * DirtRules.PerSplash + k];
                    if (k > 0 ? alpha != 0 : (alpha > 0) != (s < shape.Splashes)) wrong.Add($"shape {n}: splash {s} point {k} alpha {alpha}");
                }
            var inner = Enumerable.Range(0, 1 + DirtRules.Mid).ToList();
            if (inner.Any(p => shape.Alpha[p] < 0.5 || shape.Alpha[p] > 1) || inner.Select(p => shape.Alpha[p]).Distinct().Count() < 8
                || inner.Max(p => shape.Tone[p]) - inner.Min(p => shape.Tone[p]) < 0.3) wrong.Add($"shape {n}: one flat colour");
            var width = Enumerable.Range(0, DirtRules.Mid).Select(j => Far(1 + j) / Far(1 + DirtRules.Mid + 2 * j)).ToList();
            if (width.Max() - width.Min() < 0.1) wrong.Add($"shape {n}: an even fade");
            for (int p = 0; p < DirtRules.Points; p++)
                foreach (double share in new[] { 0, 0.3, 1 })
                {
                    DirtRules.Colour(shape.Alpha[p], shape.Tone[p], share, out byte r, out byte g, out byte b);
                    bool white = r == 255 && g == 255 && b == 255;
                    if ((share == 0 || shape.Alpha[p] == 0) != white) wrong.Add($"shape {n}: point {p} at {share} white {white}");
                    if (!white && !(r > g && g > b)) wrong.Add($"shape {n}: point {p} isn't brown: {r} {g} {b}");
                }
        }
        _check("B683 four irregular outlines: no straight side or regular corner, alpha 0 at the rim and uneven inside",
               wrong.Count == 0 && DirtRules.Prepared.Length == 4, $"spread {string.Join(", ", spreads.Select(v => v.ToString("F2")))}; {string.Join("; ", wrong.Take(4))}");
        int vertices = 2 * Tiers.Dirt.Max() * DirtRules.Points;
        _check("B684 the stains' one mesh: 7500 vertices at most, within 16-bit indices",
               vertices <= 7500 && DirtRules.Main >= 1 + DirtRules.Mid + 22, $"{DirtRules.Points} a stain, {vertices} in all, {faces.Length / 3} triangles");
    }

    // A stain appears and goes by its size, and its two colours are two lists of triangles.
    private static void Sizes()
    {
        var wrong = new List<string>();
        var x = new double[DirtRules.Points];
        var z = new double[DirtRules.Points];
        var patch = new DirtRules.Patch { X = 100, Z = -40, R = 2, Turn = 1, Shape = 5 };
        DirtRules.Shape(patch, 1, x, z);
        foreach (var points in new[] { x, z })
            for (int p = 0; p < DirtRules.Points; p++)
            {
                double middle = points[0], was = 0;
                if (DirtRules.Drawn(middle, points[p], 0) != middle) wrong.Add($"point {p} isn't the middle at 0");
                if (Math.Abs(DirtRules.Drawn(middle, points[p], 1) - points[p]) > 1e-9) wrong.Add($"point {p} isn't itself at 1");
                for (double share = 0; share <= 1.2; share += 0.1)
                {
                    double out1 = Math.Abs(DirtRules.Drawn(middle, points[p], share) - middle);
                    if (out1 < was - 1e-9 || out1 > Math.Abs(points[p] - middle) + 1e-9) wrong.Add($"point {p} at {share:F1}");
                    was = out1;
                }
            }
        _check("B904 a stain grows from its middle to its shape and never past it", wrong.Count == 0, string.Join("; ", wrong.Take(4)));

        wrong.Clear();
        var all = new List<(int, int, int)>();
        for (int n = 0; n < DirtRules.Prepared.Length; n++)
        {
            patch.Shape = (uint)n;
            var shape = DirtRules.Shape(patch, 1, x, z);
            foreach (var faces in new[] { DirtRules.Inner, DirtRules.Outer })
                for (int f = 0; f + 2 < faces.Length; f += 3)
                {
                    int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                    if (n == 0) all.Add((a, b, c));
                    if (a >= DirtRules.Main && (a - DirtRules.Main) / DirtRules.PerSplash >= shape.Splashes) continue;
                    if ((z[b] - z[a]) * (x[c] - x[a]) - (x[b] - x[a]) * (z[c] - z[a]) <= 0) wrong.Add($"shape {n}: triangle at {f} faces down");
                }
        }
        int wanted = 4 * DirtRules.Mid + DirtRules.Splashes * (DirtRules.PerSplash - 1);
        _check("B905 every triangle is the wet middle's or the dry ring's, not both, and faces up",
               wrong.Count == 0 && all.Count == wanted && all.Distinct().Count() == wanted && DirtRules.Triangles.Length == 3 * wanted,
               $"{all.Count} of {wanted}; {string.Join("; ", wrong.Take(4))}");
    }

    private static void Counts()
    {
        var tiers = Enumerable.Range(0, 4).ToList();
        // "Few" keeps the tier at 1 or less.
        int fewDirt = tiers.Max(t => DirtRules.Cap(Math.Min(t, 1), false, 1)), fewBits = tiers.Max(t => BitRules.Cap(Math.Min(t, 1), false, 1));
        var none = tiers.Select(t => (DirtRules.Cap(t, true, 1), BitRules.Cap(t, true, 1))).ToList();
        _check("B674 the tiers: 'Few' never over 40 stains and 50 bits, 'None' 24 and none",
               fewDirt == 40 && fewBits == 50 && none.All(n => n == (24, 0)) && Tiers.Dirt.SequenceEqual(new[] { 24, 40, 60, 60 })
               && Tiers.Bits.SequenceEqual(new[] { 30, 50, 80, 100 }) && DirtRules.Cap(3, false, 0) == 0 && BitRules.Cap(3, false, 2) == 200,
               $"few {fewDirt}/{fewBits}");
    }

    private static void Paper()
    {
        var wrong = new List<string>();
        int lay = 0, slid = 0;
        for (uint seed = 1; seed <= 300; seed++)
        {
            var rng = new Rng(seed);
            var bit = new BitRules.Bit { Floor = rng.Range(38, 41), Normal = rng.Range(0.85, 1), Born = 0, Phase = rng.Range(0, 6) };
            BitRules.Draw(rng, ref bit);
            bit.Surface = bit.Floor + rng.Range(0.3, 2);
            bit.Uy = -rng.Range(0.05, 0.4);
            bit.FlowX = rng.Range(-0.2, 0.2);
            bit.FlowZ = rng.Range(-0.2, 0.2);
            bit.Turned = seed % 3 == 0;
            float now = 1;
            for (int step = 0; step < 3000; step++, now += 1f / 60)
            {
                BitRules.Float(ref bit, 0.3, -0.2, now, 1.0 / 60);
                BitRules.Settle(ref bit, now);
                if (bit.Y < bit.Floor + BitRules.Rest - 1e-9) { wrong.Add($"seed {seed}: under the floor"); break; }
            }
            if (!bit.Lies) wrong.Add($"seed {seed}: not lying");
            else if (bit.Normal < BitRules.Flat) { slid++; if (BitRules.Shown(bit, now) > 0) wrong.Add($"seed {seed}: stays on a slope"); }
            else { lay++; if (Math.Abs(BitRules.Shown(bit, now) - bit.Size) > 1e-6) wrong.Add($"seed {seed}: gone from level ground"); }
        }
        // A still sea: its height stays, and only the slow swirl moves it. Lying, nothing moves it.
        var still = new BitRules.Bit { Floor = 39, Surface = 40, Normal = 1 };
        BitRules.Settle(ref still, 1);
        double y = still.Y, far = 0;
        for (int step = 0; step < 600; step++)
        {
            double x = still.X, z = still.Z;
            BitRules.Float(ref still, 0, 0, 1 + step / 60.0, 1.0 / 60);
            BitRules.Settle(ref still, 1 + step / 60f);
            far = Math.Max(far, Math.Sqrt((still.X - x) * (still.X - x) + (still.Z - z) * (still.Z - z)) * 60);
        }
        if (still.Y != y || far > BitRules.Swirl + 1e-6) wrong.Add($"still sea: {still.Y - y} up, {far} m/s");
        still.Surface = 38;
        BitRules.Settle(ref still, 12);
        double restX = still.X;
        BitRules.Float(ref still, 1, 1, 13, 1);
        if (!still.Lies || still.X != restX || Math.Abs(still.Y - 39.03) > 1e-9) wrong.Add("a lying one moves");
        still.Surface = 39.5;
        BitRules.Settle(ref still, 14);
        if (still.Lies) wrong.Add("water again: still lying");
        bool turns = Enumerable.Range(0, 100).All(i => Enumerable.Range(7, 4).Count(s => BitRules.Asks(i, s)) == 1
                                                       && Enumerable.Range(7, 4).Count(s => BitRules.Looks(i, s)) == 1
                                                       && Enumerable.Range(0, 8).All(s => !(BitRules.Asks(i, s) && BitRules.Looks(i, s))));
        _check("B682 paper: never under its floor or lying on a slope, still on a still sea, each asked in 4 steps",
               wrong.Count == 0 && turns && lay > 50 && slid > 50, $"{lay} lie, {slid} slid off; {string.Join("; ", wrong.Take(4))}");
    }

    // ------------------------------------------------------------------ B675 to B681: the sources, and the rules with fakes

    private static string Source(string name) => Regex.Replace(FloatTests.Source(name.Replace('/', '.')) ?? "", @"//[^\n]*", "");

    private static string Water(string file) => Source("rule.outside.Water." + file);

    private static string Method(string source, string head) =>
        Regex.Match(source, Regex.Escape(head) + @"[\s\S]*?\n        \}").Value;

    private static void Sources()
    {
        string debris = Water("Debris.cs");
        var timers = new[] { "Debris.cs", "WetTraffic.cs", "Guard.cs", "HighWater.cs" }
            .Where(f => Regex.IsMatch(Water(f), @"\b_nextClean\b|\b_nextTurn\b|\bCleanAfter\b|\bCleanEvery\b|MessRules\.Every")).ToList();
        _check("B675 only the one clean-up has a timer: none left in the debris",
               debris.Length > 0 && !debris.Contains("CleanAfter") && !debris.Contains("CleanEvery") && timers.Count == 0
               && Water("Mess.cs").Contains("MessRules.Every"), string.Join(", ", timers));

        var named = new[] { "Mess.cs", "MessRules.cs", "Views.cs", "Dirt.cs", "DirtRules.cs", "Bits.cs", "BitRules.cs" }
            .Where(f => Regex.IsMatch(Water(f), "(?i)flood(?!mess|clean)|tsunami|tornado|meteor")).ToList();
        var weather = typeof(MessTests).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("rule/inside/", StringComparison.Ordinal))
            .Where(n => Regex.IsMatch(Source(n), @"\bWater\.(Mess|Dirt|Bits|Views)\b|\b(Mess|MessRules|DirtRules|BitRules)\b")).ToList();
        _check("B676 the new code names no disaster, and the weather knows nothing of it",
               Water("Mess.cs").Length > 0 && named.Count == 0 && weather.Count == 0, string.Join(", ", named.Concat(weather)));
    }

    /// <summary>A car as the put-back sees it: where it is, and its home.</summary>
    private sealed class FakeCar
    {
        internal GuardRules.Lot At, Home;
        internal bool Due = true;
        internal int Tried;
        internal bool Displaced => Math.Abs(At.X - Home.X) + Math.Abs(At.Z - Home.Z) > 0.3;
    }

    private static void Home()
    {
        GuardRules.Lot Lot(double x) => new GuardRules.Lot { X = x, Y = 39.5, Fz = 1, Long = 3, Wide = 1.4 };
        var cars = new[] { new FakeCar { At = Lot(10), Home = Lot(0) }, new FakeCar { At = Lot(0), Home = Lot(10) } };
        var met = new List<string>();
        int turns = 0;
        for (int turn = 1; turn <= 4 && cars.Any(c => c.Displaced); turn++, turns++)
        {
            var clear = cars.Where(c => c.Due && c.Displaced).ToList();
            // One car a turn; it goes only if no car that stays for now is on its home.
            void Send(List<FakeCar> go)
            {
                var goes = go.Where(c => !cars.Any(o => !go.Contains(o) && GuardRules.Meets(c.Home, o.At))).ToList();
                foreach (var c in goes) c.At = c.Home;
            }
            var chosen = clear.Take(MessRules.Most(MessKind.Car)).ToList();
            Send(chosen);
            bool all = false;
            foreach (var c in chosen) all |= MessRules.Stuck(ref c.Tried, !c.Displaced);
            if (all) Send(clear);
            if (GuardRules.Meets(cars[0].At, cars[1].At)) met.Add($"turn {turn}");
        }
        string clean = Method(Water("Guard.cs"), "internal static int CleanSome(");
        _check("B677 two due cars on each other's places are both home by the fourth turn, never on each other",
               cars.All(c => !c.Displaced) && met.Count == 0 && clean.Contains("MessRules.Stuck(ref r.Tried, r.Sent)")
               && clean.Contains("Send(list, Clearing)"), $"{turns} turns, met {string.Join(", ", met)}");
    }

    private static void PickedUp()
    {
        bool Due(bool owned, bool dry, bool car, double up, double away) =>
            MessRules.Displaced(true, true, false, owned, dry, car, up, away);
        // A crate and a car that are due; then taken in hand or driven off.
        bool due = Due(false, true, false, 1, 8) && Due(false, true, true, 1, 8);
        bool held = Due(true, true, false, 0.2, 8), driven = Due(true, true, true, 0.99, 60);
        bool toppled = Due(true, true, true, 0.1, 8), wet = Due(true, false, false, 1, 8), home = Due(false, true, true, 1, 0.1);
        float clearFor = 0, clearAt = 0;
        var rules = MessRules.At(100, 1);
        for (float now = 1; now < 9; now += 0.5f) MessRules.Looked(ref clearFor, ref clearAt, now, false);
        bool waits = !MessRules.Ready(rules, clearFor);
        for (float now = 9; now < 15; now += 0.5f) MessRules.Looked(ref clearFor, ref clearAt, now, true);
        bool goes = MessRules.Ready(rules, clearFor);
        string look = Method(Water("Guard.cs"), "private static void LookDue(Record r)");
        _check("B678 picked up or driven off while due it is the player's and stays; toppled it goes only when clear",
               due && !held && !driven && toppled && wet && !home && waits && goes && look.Contains("r.Facts.Owned = true")
               && look.IndexOf("r.Facts.Owned = true", StringComparison.Ordinal) < look.IndexOf("Displaced(r", StringComparison.Ordinal), "");
    }

    private static void Flags()
    {
        var safe = GuardRules.Ready(true, false, false, true, 39, 5);
        string work = Method(Water("Guard.cs"), "private static void Work(Record r)"),
               none = Method(Water("Guard.cs"), "private static void NoMoreDue(List<Record> list)");
        _check("B679 no flags back while a thing is due, and they are after the clean-up gives up",
               safe == GuardRules.Give.Back && MessRules.Flags(safe, true) == GuardRules.Give.Wait && MessRules.Flags(safe, false) == safe
               && MessRules.Flags(GuardRules.Give.Place, true) == GuardRules.Give.Place
               && work.Contains("MessRules.Flags(GuardRules.Ready(") && work.Contains("r.Due)") && none.Contains("r.Due = false"), "");
    }

    private static void PutBack()
    {
        var wrong = new List<string>();
        var order = Enum.GetValues(typeof(PutBackRules.Step)).Cast<PutBackRules.Step>().Where(s => s != PutBackRules.Step.Exits).ToList();
        foreach (var from in order.TakeWhile(s => s <= PutBackRules.Step.MoveBack))
            foreach (bool atOnce in new[] { false, true })
            {
                bool enough = false, ended = false;
                int moved = 0, asked = 0;
                var steps = new List<PutBackRules.Step>();
                var back = new PutBackRules(step =>
                {
                    if (steps.Count == 0 || steps[steps.Count - 1] != step) steps.Add(step);
                    if (step != PutBackRules.Step.MoveBack) return true;
                    asked++;
                    if (atOnce) { moved = 40; return true; }
                    // Something is never home: only the time limit ends the wait.
                    return enough;
                }, (s, e) => ended = true);
                for (int i = 0; i < 100 && !back.Done; i++)
                {
                    back.Run();
                    if (i == 20) enough = true;
                }
                if (!back.Done || ended || !steps.SequenceEqual(order) || moved != (atOnce ? 40 : 0) || atOnce != (asked == 1))
                    wrong.Add($"from {from}, at once {atOnce}: {moved} moved, asked {asked}");
            }
        string take = Method(Water("HighWater.cs"), "private static bool Take(");
        _check("B680 the put-back: its time limit moves nothing, at once moves all, its steps in the old order",
               wrong.Count == 0 && take.Contains("if (_atOnce) return Guard.MoveBack(true);")
               && take.Contains("return _enough || !Guard.AnyDisplaced();"), string.Join("; ", wrong));
    }

    private static void Wired()
    {
        string high = Water("HighWater.cs");
        string drop = Method(high, "private static void Drop(bool quitting)");
        int mess = drop.IndexOf("Try(Mess.Clear);", StringComparison.Ordinal), debris = drop.IndexOf("Try(Debris.Clear);", StringComparison.Ordinal);
        string forget = Method(Water("Floaters.cs"), "internal static void Forget()");
        _check("B681 the clean-up is cleared with the world, all weights come back, the gate and the button ask for it",
               mess >= 0 && debris > mess && forget.Contains("UnweighAll();") && drop.Contains("Try(Floaters.Forget);")
               && Source("rule.outside.Engine.cs").Contains("!Water.Mess.Any") && Source("source.DisasterMenu.cs").Contains("Water.Mess.Any"), "");
    }
}
