using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Disasters;
using Disasters.Flood;
using Disasters.Water;

namespace DisastersTests;

/// <summary>What the flood and the tsunami share, without the game (B477). The scan of the island's objects is the game's own
/// data: WW_SCAN names it, without it a check that needs it is a skip.</summary>
internal static class WaterTests
{
    private static Action<string, bool, string> _check;

    private sealed class Thing
    {
        internal string Scene, Path;
        internal double X, Y, Z;
        internal string[] Hit, On;
        /// <summary>0: saved inactive.</summary>
        internal int Act;
    }

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        var scan = Scan();
        Dry(scan);
        SavedInactive(scan);
        Sorted(scan);
        Edges();
        Shallow();
        Loads();
        Slices();
        Spots();
        Waits();
        PutBack();
        Timer();
        Hidden();
        Faults();
        Whys();
        Spawned();
        Emptied();
        Stops();
        Reaches();
        AsksAgain();
        TakenApart();
        Drove();
        Whose();
        NoFire();
        Sunk();
        SetDown();
        SeaSources();
        SlowSpells();
        EverKept();
        Hangs();
    }

    // Frames of one length, and totals that grow by the same in each, with what was said and when.
    private sealed class Spells
    {
        internal readonly SlowRules Rules = new SlowRules(2);
        internal readonly long[] Totals = new long[2];
        internal readonly List<(SlowRules.Say Say, double At, double Length, double Mean, long First, long Second, int Frames)> Said = new();
        internal double Now;

        internal void Run(double seconds, double ms)
        {
            double until = Now + seconds;
            while (Now < until - 1e-9)
            {
                Now += ms / 1000;
                Totals[0] += 3;
                Totals[1] += 7;
                var say = Rules.Frame(Now, ms, Totals);
                if (say != SlowRules.Say.Nothing)
                    Said.Add((say, Now, Rules.Length, Rules.Mean, Rules.Since(0), Rules.Since(1), Rules.Count));
            }
        }
    }

    // B583
    private static void SlowSpells()
    {
        var wrong = new List<string>();
        var fine = new Spells();
        fine.Run(20, 16);
        fine.Run(3, 3000);
        fine.Run(5, 16);
        fine.Run(1, 120);
        fine.Run(5, 16);
        if (fine.Said.Count != 0) wrong.Add($"fine times, one long frame or 1 s slow: {fine.Said.Count} said");
        var one = new Spells();
        one.Run(10, 120);
        one.Run(10, 16);
        if (one.Said.Count != 2 || one.Said[0].Say != SlowRules.Say.Began || Math.Abs(one.Said[0].At - 2) > 0.121
            || one.Said[1].Say != SlowRules.Say.Ended || Math.Abs(one.Said[1].Length - 10) > 1.2 || Math.Abs(one.Said[1].Mean - 120) > 5)
            wrong.Add("10 s slow: " + string.Join(" ", one.Said.Select(s => $"{s.Say} at {s.At:F2}, {s.Length:F2} s, {s.Mean:F0} ms")));
        // The first frame's own growth isn't known: the totals begin with it.
        if (one.Said.Any(s => Math.Abs(s.First - 3 * s.Frames) > 3 || Math.Abs(s.Second - 7 * s.Frames) > 7))
            wrong.Add("totals: " + string.Join(" ", one.Said.Select(s => $"{s.First}/{s.Second} over {s.Frames} frames")));
        var after = new Spells();
        after.Run(3, 120);
        after.Run(20, 50);
        if (after.Said.Count != 1) wrong.Add($"50 ms after a slow start: {after.Said.Count} said");
        var many = new Spells();
        for (int i = 0; i < 10; i++)
        {
            many.Run(3, 120);
            many.Run(3, 16);
        }
        if (many.Said.Count(s => s.Say == SlowRules.Say.Began) != 3 || many.Said.Count(s => s.Say == SlowRules.Say.Ended) != 3 || many.Rules.Untold != 7)
            wrong.Add($"ten spells: {many.Said.Count(s => s.Say == SlowRules.Say.Began)} begun, {many.Said.Count(s => s.Say == SlowRules.Say.Ended)} ended told, {many.Rules.Untold} untold");
        many.Run(10, 16);
        many.Run(3, 120);
        if (many.Rules.Named != 7 || many.Rules.Untold != 0) wrong.Add($"the next line names {many.Rules.Named}");
        var still = new Spells();
        still.Run(5, 16);
        var totals = new long[2];
        long made = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100000; i++) still.Rules.Frame(still.Now + i * 0.016, 16, totals);
        made = GC.GetAllocatedBytesForCurrentThread() - made;
        if (made != 0) wrong.Add($"{made} bytes made in fine times");
        _check("B583 a slow spell begins after 2 s and ends after 2 fine ones, 3 are told a minute, nothing is made in fine times",
               wrong.Count == 0, string.Join("; ", wrong));
    }

    // B584: the self-tests reset the timers, the slow spells' line goes on.
    private static void EverKept()
    {
        bool kept = true;
        foreach (var name in new[] { "rule.outside.Cost.cs", "rule.inside.SeaCost.cs" })
        {
            var reset = Method(Code(name), "internal static void Reset");
            kept &= reset.Contains("Array.Clear(Total") && !reset.Contains("Ever");
        }
        _check("B584 a reset of the timers leaves the sums since the start", kept, "");
    }

    // B577: what a tornado has carried is kept, and isn't a player's for it.
    private static void Whose()
    {
        var thrown = new GuardRules.Kept();
        var todo = GuardRules.Look(thrown, true, true, false, false, true, 0.5, carried: true);
        var held = new GuardRules.Kept();
        GuardRules.Look(held, true, true, false, false, true, 0.5);
        _check("B577 a tornado's hold keeps a thing without making it a player's, a hand's makes it one",
               !thrown.Owned && thrown.Thrown && todo.HasFlag(GuardRules.Todo.Hold) && held.Owned && !held.Thrown,
               $"carried: owned {thrown.Owned}, thrown {thrown.Thrown}, {todo}; held: owned {held.Owned}");
    }

    // B578: thirty of the game's hardest hits, the sea's look between them, from any health a car starts with.
    private static void NoFire()
    {
        var wrong = new List<string>();
        foreach (short start in new short[] { 100, 21, 5, 0 })
        {
            short health = GuardRules.Unburnt(start);
            for (int hit = 0; hit < 30; hit++)
            {
                health = (short)Math.Max(0, health - 10);
                if (health == 0) { wrong.Add($"from {start}: 0 after {hit + 1} hits"); break; }
                health = GuardRules.Unburnt(health);
            }
        }
        _check("B578 a car in the sea never loses its last health", wrong.Count == 0 && GuardRules.Unburnt(80) == 80, string.Join("; ", wrong));
    }

    // B579
    private static void Sunk() =>
        _check("B579 a thing is the sea's 1.5 m under it, not 1.4 m", !CatchRules.Sunk(25.0, 23.6) && CatchRules.Sunk(25.0, 23.4), "");

    // B580: the game's side of the three, read from the sources.
    private static void SetDown()
    {
        double sea = GuardRules.Down(48, -5), land = GuardRules.Down(48, 9), roof = GuardRules.Down(48, 30), afloat = GuardRules.Down(6, -5);
        _check("B940 a boat held up with its chunk is set down just over the sea or the ground, one that is there stays",
               sea == 7.5 && land == 10 && roof == 31 && afloat == 6, $"{sea} {land} {roof} {afloat}");
    }

    private static void SeaSources()
    {
        string guard = Code("rule.outside.Water.Guard.cs"), catching = Code("rule.outside.ObjectCatch.cs");
        var missing = new List<string>();
        foreach (var head in new[] { "static void HoldCar", "static void HoldWaiting" })
            if (!Method(guard, head).Contains("NoFire(")) missing.Add($"NoFire in {head}");
        foreach (var head in new[] { "static void Judge", "static void Move", "static void Soften" })
            if (!Method(catching, head).Contains("Deep(")) missing.Add($"Deep in {head}");
        var floatable = Method(guard, "internal static void Floatable");
        if (!floatable.Contains("Carrying(") || floatable.Contains("Holding(r.Car)") || floatable.Contains("Holding(car)"))
            missing.Add("Carrying in Floatable");
        if (Code("rule.outside.Water.Floaters.cs").Contains("Holding(thing.Ride.Vehicle)")) missing.Add("Carrying in Floaters");
        int replaced = Regex.Matches(guard, @"\bReplaced\?\.Dispose\(\)").Count, burned = Regex.Matches(guard, @"\bBurned\?\.Dispose\(\)").Count;
        if (burned == 0 || burned != replaced) missing.Add($"Burned disposed {burned} times, Replaced {replaced}");
        _check("B580 cars in the sea are put out, the tornado leaves what is deep under, a wreck is followed", missing.Count == 0,
               string.Join("; ", missing));
    }

    private static string Code(string name) => Regex.Replace(Source(name), @"//[^\n]*|/\*[\s\S]*?\*/", "");

    // B555: five classes of the game have a field `transform` of their own, which the publicized build binds to instead of
    // Unity's: null until the game first fills it.
    private static void Hidden()
    {
        const string five = "(?:WorldDynamicObject|PlayerCharacterSpawnPoint|OcclusionComponent|RenderChunk|WobblySoundSingleTrigger)";
        var declared = new Regex($@"\b{five} (\w+)\s*[;,)=]");
        var taken = new Regex($@"\bvar (\w+) = [^;]*?(?:(?:GetComponent\w*<{five}>|GetWorldDynamicObject|GetSpawnPoint)\([^;()]*\)|\bAt\(stop\));");
        var hits = new List<string>();
        int files = 0, names = 0;
        foreach (var file in typeof(WaterTests).Assembly.GetManifestResourceNames().Select(n => n.Replace('/', '.').Replace('\\', '.'))
                     .Where(n => n.StartsWith("rule.", StringComparison.Ordinal)))
        {
            var code = Code(file);
            files++;
            foreach (var name in declared.Matches(code).Concat(taken.Matches(code)).Select(m => m.Groups[1].Value).Distinct())
            {
                names++;
                foreach (Match hit in Regex.Matches(code, $@"\b{name}\.transform\b")) hits.Add($"{file}: {hit.Value}");
            }
        }
        _check("B555 no `transform` is read off a game class that hides Unity's", hits.Count == 0 && files > 20 && names > 5,
               hits.Count == 0 ? $"{names} names in {files} files" : $"{hits.Count}: {string.Join("; ", hits)}");
    }

    // B556: a fault at a respawn or with one thing doesn't end the flood.
    private static void Faults()
    {
        var safe = Code("rule.outside.Water.SafeRespawn.cs");
        var entering = Regex.Match(Code("rule.outside.Water.Guard.cs"), @"void Entering\([\s\S]*?static Record Remember\(").Value;
        _check("B556 a fault at a respawn or in one thing's entering doesn't end high water",
               safe.Contains("catch") && !safe.Contains("Fired.Failed") && entering.Contains("catch") && !entering.Contains("Fired.Failed"), "");
    }

    // B557: why a remembered thing isn't there, all 32 cases: C comes back, U used up, E left with its chunk, X lost.
    private static void Whys()
    {
        // By spawned, scene loaded, switched off, place loaded, kept, the last counting fastest.
        const string want = "CCCCCCCC" + "CCCCCCUU" + "EXXXUUUU" + "EXXXUUUU";
        var got = new string(Enumerable.Range(0, 32).Select(i =>
            "CUEX"[(int)GuardRules.Missing((i & 16) != 0, (i & 8) != 0, (i & 4) != 0, (i & 2) != 0, (i & 1) != 0)]).ToArray());
        bool named = GuardRules.Missing(true, true, false, false, false) == GuardRules.Why.Left
                     && GuardRules.Missing(true, true, false, false, true) == GuardRules.Why.Lost
                     && GuardRules.Missing(true, true, false, true, false) == GuardRules.Why.Lost
                     && GuardRules.Missing(false, true, true, true, true) == GuardRules.Why.Used;
        for (int i = 0; i < 8; i++)
            named &= GuardRules.Missing(false, false, (i & 4) != 0, (i & 2) != 0, (i & 1) != 0) == GuardRules.Why.Comes;
        _check("B557 a missing thing comes back, was used up, left with its chunk or is lost (32 cases)", named && got == want, got);
    }

    // B558: a spawned thing is never looked for again, so nothing of the same name takes its record.
    private static void Spawned()
    {
        var guard = Code("rule.outside.Water.Guard.cs");
        int calls = Regex.Matches(guard, @"\bMiss\(r\);").Count, guarded = Regex.Matches(guard, @"if \(!r\.Spawned\) Miss\(r\);").Count;
        var take = Regex.Match(guard, @"static void Take\([\s\S]*?\n        \}").Value;
        _check("B558 only a scene's thing is missed and looked for, and every take says whether it is one",
               calls > 0 && calls == guarded && take.Contains("record.Spawned ="), $"{calls} calls, {guarded} guarded");
    }

    // B559: the log says when the waiting list is empty.
    private static void Emptied() =>
        _check("B559 an emptied waiting list is logged",
               Code("rule.outside.Water.Guard.cs").Contains("high water: nothing waits any more: "), "");

    private static string Method(string code, string head) => Regex.Match(code, head + @"\([\s\S]*?\n        \}").Value;

    // B560: a thing with no ground under its start goes to the nearest stop, however low that lies.
    private static void Stops()
    {
        var barrel = GuardRules.NearStop(849.9, -227.3);
        int own = SafeGround.Stops.Count(s => { var at = GuardRules.NearStop(s.X, s.Z); return at.X == s.X && at.Y == s.Y && at.Z == s.Z; });
        _check("B560 the bus stop for a sunk thing is the nearest one, also a low one",
               barrel.X == 819.9 && barrel.Y == 9.2 && barrel.Z == -227.3 && own == SafeGround.Stops.Length,
               $"({barrel.X}, {barrel.Y}, {barrel.Z}); {own} of {SafeGround.Stops.Length} at their own place");
    }

    // B561: a player's thing is moved even where nothing is loaded, and held there.
    private static void Reaches()
    {
        var guard = Code("rule.outside.Water.Guard.cs");
        _check("B561 a player's spawned thing is moved to an unloaded stop and held still there",
               Method(guard, "static void Place").Contains("Reach(") && Method(guard, "static void MoveOneSunk").Contains("Reach(")
               && Method(guard, "static bool Reach").Contains("Keep(r)") && Method(guard, "static void Move").Contains("Still(r)"), "");
    }

    // B562: whether a thing was spawned is asked at each look: at first it may have no network object yet.
    private static void AsksAgain()
    {
        var look = Method(Code("rule.outside.Water.Guard.cs"), "static bool LookAt");
        int asked = look.IndexOf("r.Spawned = Spawned(", StringComparison.Ordinal), gone = look.IndexOf("else if (!r.Worlds)", StringComparison.Ordinal);
        _check("B562 a thing that is there is asked again whether it was spawned", asked >= 0 && asked < gone, $"{asked} before {gone}");
    }

    // B563: a scene the game takes apart piece by piece still says it is loaded; what goes with it isn't lost.
    private static void TakenApart()
    {
        int Lost(Func<double, int> roots)
        {
            var kept = new GuardRules.Kept();
            int before = -1, lost = 0;
            for (double time = 0.5; time <= 15; time += 0.5)
            {
                int now = roots(time);
                bool leaving = GuardRules.Leaving(before, now);
                before = now;
                if ((GuardRules.Look(kept, false, !leaving, false, false, false, 0.5) & GuardRules.Todo.Lost) != 0) lost++;
            }
            return lost;
        }
        int going = Lost(t => 100 - 10 * Math.Min(10, (int)(t * 11 / 15))), staying = Lost(_ => 100);
        _check("B563 nothing of a scene that is being taken apart is lost, one gone from a staying scene is, once", going == 0 && staying == 1,
               $"{going} and {staying}");
    }

    // B564: a car a player sat in during the flood stays theirs after they got out.
    private static void Drove()
    {
        var guard = Code("rule.outside.Water.Guard.cs");
        _check("B564 a car driven during high water counts as the player's",
               Method(guard, "static void Gather").Contains("Driven.Add(") && Method(guard, "static Record Remember").Contains("Driven.Contains(id)")
               && Method(guard, "internal static void Clear").Contains("Driven.Clear()"), "");
    }

    private static string Source(string name)
    {
        var assembly = typeof(WaterTests).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(n => n.Replace('/', '.').Replace('\\', '.') == name);
        using var reader = new StreamReader(assembly.GetManifestResourceStream(resource));
        return reader.ReadToEnd();
    }

    // M3: what stands in the surf as the flood begins is kept; only what the game is deleting already is left to it.
    private static void Shallow()
    {
        bool kept = GuardRules.Sort(false, 6.0, Verdict.Car, false) == GuardRules.Care.Guarded
                    && GuardRules.Sort(false, 4.5, Verdict.Prop, false) == GuardRules.Care.Guarded
                    && GuardRules.Sort(true, 6.0, Verdict.Car, false) == GuardRules.Care.Left
                    && GuardRules.Sort(true, 9.0, Verdict.Prop, false) == GuardRules.Care.Left;
        _check("M3 a car or thing under 6.5 that the game isn't deleting is guarded, one it is deleting stays the game's", kept, "");
    }

    // M1: where a thing is put back to.
    private static void Spots()
    {
        var wrong = new List<string>();
        var rng = new Random(11);
        SafeGround.Stop Spot(bool car, double x, double y, double z, bool stood, double? bed) =>
            GuardRules.Spot(car, new SafeGround.Stop(x, y, z), stood, bed, GuardRules.NearStop(x, z));
        bool AtStop(SafeGround.Stop at) => SafeGround.Stops.Any(s => s.Y > 6.5 && s.X == at.X && s.Z == at.Z && s.Y + 0.5 == at.Y);
        if (!AtStop(Spot(false, -100, 41, -500, false, -5))) wrong.Add("dropped over open sea: not a stop");
        var street = Spot(false, -283, 41, -212, false, 39.3);
        if (Math.Abs(street.Y - 39.8) > 1e-9 || street.X != -283) wrong.Add($"over a street: {street.Y}");
        var own = Spot(false, -283, 39.4, -212, true, null);
        if (own.Y != 39.4 || own.X != -283) wrong.Add("stood isn't the start");
        if (!AtStop(Spot(false, 0, 5.9, 0, false, null))) wrong.Add("a low start with no ground: not a stop");
        for (int i = 0; i < 20000; i++)
        {
            bool car = i % 2 == 0, stood = i % 3 == 0;
            double? bed = i % 5 == 0 ? null : rng.NextDouble() * 80 - 20;
            var at = Spot(car, rng.NextDouble() * 2400 - 1200, rng.NextDouble() * 270 - 10, rng.NextDouble() * 2400 - 1200, stood, bed);
            if (at.Y < GuardRules.Low(car)) { wrong.Add($"under Low: {at.Y}"); break; }
        }
        if (!Regex.IsMatch(Source("rule.outside.Water.Guard.cs"), @"if \(!r\.Present \|\| r\.Boat \|\|")) wrong.Add("a boat can be moved out of the sea");
        _check("M1 a thing goes back to where it stood, the ground under where it was first seen or a bus stop, never under Low, a boat nowhere",
               wrong.Count == 0, string.Join("; ", wrong.Take(4)));
    }

    // M2 and M5: the flags of a waiting thing by GuardRules.Ready, as a table and on fakes.
    private static void Waits()
    {
        var wrong = new List<string>();
        int cases = 0;
        foreach (bool loaded in new[] { false, true })
        foreach (bool held in new[] { false, true })
        foreach (bool boat in new[] { false, true })
        foreach (bool car in new[] { false, true })
        foreach (bool low in new[] { false, true })
        foreach (bool calm in new[] { false, true })
        {
            var give = GuardRules.Ready(loaded, held, boat, car, low ? GuardRules.Low(car) - 0.1 : GuardRules.Low(car) + 0.1, calm ? 1 : 0.5);
            var want = !loaded ? GuardRules.Give.Wait : boat ? GuardRules.Give.Back
                : low ? held ? GuardRules.Give.Wait : GuardRules.Give.Place : held || calm ? GuardRules.Give.Back : GuardRules.Give.Wait;
            if (give != want) wrong.Add($"{loaded} {held} {boat} {car} {low} {calm}: {give}");
            cases++;
        }
        if (GuardRules.Low(true) != 4.0 || GuardRules.Low(false) != 6.5) wrong.Add("Low");

        // A thing falling from 41 into the flat sea: its flag stays until it is safe, so it is never in the water without it.
        double y = 41, speed = 0, calmFor = 0, ground = -5;
        bool flag = true;
        for (int step = 0; step < 2000 && flag; step++)
        {
            speed = y > 6.3 ? speed - 9.81 * 0.02 : speed * 0.9 - 0.02;
            y += speed * 0.02;
            if (y <= ground) { y = ground; speed = 0; }
            calmFor = Math.Abs(speed) < 0.5 ? calmFor + 0.02 : 0;
            var give = GuardRules.Ready(true, false, false, false, y, calmFor);
            if (give == GuardRules.Give.Back) flag = false;
            if (give == GuardRules.Give.Place) { y = 39.8; ground = 39.3; speed = 0; calmFor = 0; }
        }
        if (flag || y < 6.5) wrong.Add($"the falling thing: flag {flag} at {y:F1}");

        // An occupied car 10 m down: wait until the driver is out, then place, then give back.
        var said = new List<GuardRules.Give>();
        double deep = -3.5, still = 0;
        for (int look = 0; look < 12; look++)
        {
            still += 0.5;
            var give = GuardRules.Ready(true, look < 5, false, true, deep, still);
            if (said.Count == 0 || said[^1] != give) said.Add(give);
            if (give == GuardRules.Give.Place) { deep = 39.8; still = 0; }
            if (give == GuardRules.Give.Back) break;
        }
        if (!said.SequenceEqual(new[] { GuardRules.Give.Wait, GuardRules.Give.Place, GuardRules.Give.Wait, GuardRules.Give.Back }))
            wrong.Add("the car: " + string.Join(" ", said));

        // What the game would read after our flood must never replace what was first read, and a world change forgets all.
        var guard = Source("rule.outside.Water.Guard.cs");
        var takeOver = Regex.Match(guard, @"void TakeOver\(\)[\s\S]*?Waiting\.Clear\(\);").Value;
        if (takeOver.Length == 0 || Regex.IsMatch(takeOver, @"(WasOverride|WasAllowed|Start|Turn)\s*=[^=]")) wrong.Add("a taken over thing's first values change");
        if (!Regex.IsMatch(Source("rule.outside.Water.HighWater.cs"), @"\}\s*//[^\n]*\n\s*if \(quitting\) Try\(Guard\.Quit\);\s*Try\(Guard\.Forget\);"))
            wrong.Add("the waiting list reaches the next world");
        _check($"M2 M5 flags go back only to a thing that is safe ({cases} cases, a falling one, an occupied car), and a new flood keeps the first values",
               wrong.Count == 0 && cases == 64, string.Join("; ", wrong.Take(4)));
    }

    // M4: a scene that isn't there is never a loss, and a thing first seen away from its home is still itself.
    private static void Loads()
    {
        var wrong = new List<string>();
        // Asked for but not there for 60 s, the chunk or a building's own scene: away.
        var kept = new GuardRules.Kept();
        var todo = GuardRules.Todo.Nothing;
        for (int i = 0; i < 120; i++) todo |= GuardRules.Look(kept, false, false, false, false, false, 0.5);
        if (todo != GuardRules.Todo.Nothing || !kept.Away || kept.Lost) wrong.Add("a scene not loaded counts as lost");

        // Missing records with the same scene and path, by their starts; then the new objects.
        (List<(int Record, double Start)> Took, int Left) Join(double[] starts, double[] objects)
        {
            var gone = starts.Select((x, i) => (Record: i, Start: x)).ToList();
            var took = new List<(int, double)>();
            var free = objects.ToList();
            foreach (bool nearest in new[] { false, true })
                foreach (double x in free.ToList())
                {
                    int i = GuardRules.Match(gone.Count, n => Math.Abs(gone[n].Start - x), nearest, out bool there);
                    if (i < 0) continue;
                    took.Add((gone[i].Record, there ? gone[i].Start : x));
                    gone.RemoveAt(i);
                    free.Remove(x);
                }
            return (took, gone.Count);
        }
        var drifted = Join(new[] { 13.0 }, new[] { 10.0 });
        if (drifted.Left != 0 || drifted.Took.Single() != (0, 10.0)) wrong.Add("first seen 3 m from home: " + string.Join(" ", drifted.Took));
        var twins = Join(new[] { 10.0, 13.0 }, new[] { 13.05, 10.0 });
        if (twins.Left != 0 || !twins.Took.OrderBy(t => t.Record).Select(t => t.Record).SequenceEqual(new[] { 0, 1 })
            || twins.Took.Single(t => t.Record == 0).Start != 10.0 || twins.Took.Single(t => t.Record == 1).Start != 13.0)
            wrong.Add("twins: " + string.Join(" ", twins.Took));
        // The drifted twin is listed first: the other's own place is kept for it.
        var one = Join(new[] { 11.0, 20.0 }, new[] { 14.0, 20.0 });
        if (one.Took.Count != 2 || one.Took.Single(t => t.Record == 1).Start != 20.0 || one.Took.Single(t => t.Record == 0).Start != 14.0)
            wrong.Add("one drifted of two: " + string.Join(" ", one.Took));
        var guard = Source("rule.outside.Water.Guard.cs");
        if (!guard.Contains("GetSceneByName(r.Scene)") || !guard.Contains("if (!scene.isLoaded) return false;")) wrong.Add("a missing thing's scene isn't asked");
        _check("M4 a scene not there yet is no loss, and a thing seen first away from home is the same one, with that home", wrong.Count == 0,
               string.Join("; ", wrong.Take(4)));
    }

    // M7: the looks spread over the physics steps, and "lost" still after 10 s when they come unevenly.
    private static void Slices()
    {
        var wrong = new List<string>();
        foreach (int count in new[] { 0, 1, 24, 1300 })
        {
            var seen = new int[count];
            int index = 0;
            for (int step = 0; step < 26; step++)
            {
                int from = GuardRules.Slice(count, index, out int take);
                if (from == 0 && index > 0) break;
                for (int i = from; i < from + take; i++) seen[i]++;
                index = from + take;
                if (take > count / 25 + 1) wrong.Add($"{take} of {count} in one step");
            }
            if (seen.Any(n => n != 1)) wrong.Add($"of {count}: {seen.Count(n => n != 1)} not looked at once");
        }
        var rng = new Random(3);
        var kept = new GuardRules.Kept();
        double time = 0, lost = -1;
        while (time < 30 && lost < 0)
        {
            double seconds = 0.02 + rng.NextDouble() * 0.9;
            time += seconds;
            if (GuardRules.Look(kept, false, true, false, false, false, seconds) == GuardRules.Todo.Lost) lost = time;
        }
        if (lost < 10 || lost > 10.93) wrong.Add($"lost after {lost:F2} s");
        _check("M7 every remembered thing is looked at once in 26 physics steps, and lost still after 10 s", wrong.Count == 0,
               string.Join("; ", wrong.Take(4)));
    }

    // B478: the put-back's order on fakes, from every phase, with a fault in each step in turn.
    private static void PutBack()
    {
        var steps = Enum.GetValues<PutBackRules.Step>().Where(s => s != PutBackRules.Step.Exits).ToList();
        var wrong = new List<string>();
        foreach (var faulty in steps)
            // The phase: the step that makes the put-back wait, as a view or an unloaded chunk does.
            foreach (var slow in steps)
            {
                var taken = new List<PutBackRules.Step>();
                var told = new List<PutBackRules.Step>();
                int waits = 3, runs = 0;
                var back = new PutBackRules(step =>
                {
                    if (step == slow && waits > 0)
                    {
                        waits--;
                        return false;
                    }
                    taken.Add(step);
                    if (step == faulty) throw new InvalidOperationException("planted");
                    return true;
                }, (step, _) => told.Add(step));
                while (!back.Done && runs < 50)
                {
                    back.Run();
                    runs++;
                }
                back.Run();
                back.Run();
                // Two physics steps between the moves and the flags: two runs more than the waits.
                if (!taken.SequenceEqual(steps) || told.Count != 1 || told[0] != faulty || runs != 3 + 3 || !back.Done)
                    wrong.Add($"fault in {faulty}, slow {slow}: {string.Join(" ", taken)} in {runs} runs");
            }
        _check("B478 the put-back runs every step once and in order, past a fault in any, and doing it again is harmless", wrong.Count == 0,
               wrong.Count == 0 ? $"{string.Join(", ", Enum.GetNames<PutBackRules.Step>())}" : string.Join("; ", wrong.Take(3)));

        var missed = new List<string>();
        for (int bad = 0; bad < 7; bad++)
        {
            var all = Enumerable.Range(0, 7).ToList();
            var done = new List<int>();
            var told = new List<int>();
            PutBackRules.Each(all, i =>
            {
                if (i == bad) throw new InvalidOperationException("planted");
                done.Add(i);
                // As the giving back does: each takes itself out.
                all.Remove(i);
            }, (i, _) => told.Add(i));
            if (done.Count != 6 || done.Contains(bad) || told.Count != 1 || told[0] != bad) missed.Add($"fault at {bad}: {string.Join(" ", done)}");
        }
        var guard = Source("rule.outside.Water.Guard.cs");
        if (Regex.IsMatch(guard, @"foreach \(var r in Records\)[^;{]*(\{[^}]*)?\bMove\(")) missed.Add("a bare loop moves records");
        if (!Regex.IsMatch(Source("rule.outside.Water.HighWater.cs"), @"try \{ Guard\.Step\(\); \}")) missed.Add("the guard's step has no try of its own");
        _check("M6 one faulty thing stops none of the others, and the guard's step can't stop the put-back", missed.Count == 0, string.Join("; ", missed.Take(3)));

        bool curve = true;
        var plan = new FloodPlan(7, FloodSize.Big);
        foreach (double at in new[] { 100.0, 400, 700 })
        {
            var stop = plan.Fall(at, 30);
            for (double t = 0; t <= 31; t += 0.5)
                curve &= Math.Abs(PutBackRules.Eased(plan.LevelAt(at), t / 30) - stop.LevelAt(at + t)) < 1e-9;
        }
        _check("B478 \"Stop all\" brings the sea down on the same curve as an early end", curve, "");
    }

    // B492: the game deletes a car 2 s after it went deep; our step, before its check in every frame, holds that off.
    private static void Timer()
    {
        var frames = new Random(5);
        double held = 0, left = 0;
        // As the game's: the time is taken when the car is deep, and two seconds on it goes. Our step runs in the physics step,
        // the game's check once a frame, after the physics steps of that frame.
        bool Deleted(bool ours, Func<double, double> deep = null)
        {
            double time = 0, physics = 0, since = 0;
            bool ticking = false;
            while (time < 600)
            {
                time += time % 60 < 30 ? 5 : 0.005 + frames.NextDouble() * 0.05;
                // Unity runs at most a third of a second of physics steps in one frame.
                physics = Math.Max(physics, time - 0.334);
                while (physics + 0.02 <= time)
                {
                    physics += 0.02;
                    if (ours)
                    {
                        // In a physics step Time.time is the step's own time.
                        since = physics;
                    }
                }
                if (deep != null && deep(time) < GuardRules.CarGoes)
                {
                    ticking = false;
                    continue;
                }
                if (!ticking)
                {
                    ticking = true;
                    since = time;
                }
                if (time - since >= 2) return true;
                if (ours) held = Math.Max(held, time - since);
                else left = time - since;
            }
            return false;
        }
        bool with = Deleted(true), without = Deleted(false);
        _check("B492 with our step before the game's check no car is deleted in 10 minutes, frames of 5 s among them", !with && without,
               $"with ours at most {held:F2} s on the game's clock; without, deleted {without}");
        double Surf(double time) => time < 200 ? 0.5 + time / 200 * 34.5 : 35;
        bool surf = Deleted(true, Surf), bare = Deleted(false, Surf);
        _check("M3 B492 a car that starts 0.5 m deep and is 35 m deep after 200 s is not deleted", !surf && bare, $"without our step, deleted {bare}");
    }

    // Every scanned thing through the guard's rules, with the tornado's verdict from its scripts (B476). The scan has no base
    // classes and nobody aboard: the counts are a picture, the checks are what must never be.
    private static void Sorted(List<Thing> scan)
    {
        const string name = "B476 every scanned thing is left, guarded or movable, and what mustn't move doesn't";
        if (scan == null)
        {
            Console.WriteLine($"SKIP {name}: WW_SCAN names no scan of the island");
            return;
        }
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var wrong = new List<string>();
        foreach (var thing in scan)
        {
            var facts = new ObjectFacts
            {
                Name = thing.Path.Substring(thing.Path.LastIndexOf('/') + 1),
                HasOwner = thing.On.Contains("WorldDynamicObject"),
                Vehicle = thing.Hit.Contains("PlayerVehicle"),
                Above = thing.On, Below = thing.On, Own = thing.On,
            };
            var verdict = CatchRules.Judge(facts);
            var care = GuardRules.Sort(false, thing.Y, verdict, false);
            string key = $"{care} {verdict}";
            counts[key] = counts.GetValueOrDefault(key) + 1;
            bool never = thing.On.Contains("PlayerNPCController") || thing.On.Contains("MoneyBag") || thing.On.Contains("MuseumArtifact")
                         || thing.On.Contains("PuzzleKeyOrb") || thing.Y < GuardRules.Flat;
            if (never && care == GuardRules.Care.Movable) wrong.Add($"{thing.Path} would be moved");
            if (GuardRules.Sort(false, thing.Y, verdict, true) == GuardRules.Care.Movable) wrong.Add($"{thing.Path} would be moved from a job");
            if (GuardRules.Sort(true, thing.Y, verdict, false) != GuardRules.Care.Left) wrong.Add($"{thing.Path} already sinking, not left");
        }
        Console.WriteLine("B476 " + string.Join(", ", counts.Select(c => $"{c.Key}: {c.Value}")));
        int movable = counts.Where(c => c.Key.StartsWith("Movable", StringComparison.Ordinal)).Sum(c => c.Value);
        _check(name, wrong.Count == 0 && movable > 0, wrong.Count == 0 ? $"{scan.Count} things, {movable} movable" : string.Join("; ", wrong.Take(5)));
    }

    // B488 on fakes: a chunk that unloads and loads again, a floating car at the edge, the player's own.
    private static void Edges()
    {
        var wrong = new List<string>();
        var kept = new GuardRules.Kept();
        var todo = GuardRules.Todo.Nothing;
        for (int i = 0; i < 100; i++) todo |= GuardRules.Look(kept, false, false, false, false, false, 0.5);
        if (todo != GuardRules.Todo.Nothing || !kept.Away || kept.Lost) wrong.Add("unloaded counts as lost");
        for (int i = 0; i < 19; i++) todo |= GuardRules.Look(kept, false, true, false, false, false, 0.5);
        if (todo != GuardRules.Todo.Nothing) wrong.Add("lost before 10 s loaded");
        todo = GuardRules.Look(kept, true, true, false, false, false, 0.5);
        if (todo != GuardRules.Todo.Nothing || kept.Away || kept.Missing != 0) wrong.Add("back again isn't the same record");
        int lost = 0;
        for (int i = 0; i < 60; i++)
            if ((GuardRules.Look(kept, false, true, false, false, false, 0.5) & GuardRules.Todo.Lost) != 0) lost++;
        if (lost != 1) wrong.Add($"lost said {lost} times");

        var car = new GuardRules.Kept();
        bool West(double x, double z) => x < 100;
        if (!GuardRules.AtEdge(95, 0, West) || GuardRules.AtEdge(85, 0, West)) wrong.Add("the edge isn't 10 m");
        if (GuardRules.Look(car, true, true, false, true, false, 0.5) != GuardRules.Todo.Stop) wrong.Add("a floating car doesn't stop");
        if (GuardRules.Look(new GuardRules.Kept(), true, true, true, true, false, 0.5) != GuardRules.Todo.Nothing) wrong.Add("a sleeping one is stopped");

        // From every phase: owned from any look on, the switch is held on every look with it there, and a time away or lost
        // doesn't forget it.
        for (int from = 0; from < 6; from++)
        {
            var own = new GuardRules.Kept();
            bool had = false;
            for (int look = 0; look < 40; look++)
            {
                bool present = look % 13 < 9, held = look == from * 5;
                had |= held && present;
                var now = GuardRules.Look(own, present, look % 2 == 0, look % 3 == 0, look % 7 == 0, held, 0.5);
                if (present && had && (now & GuardRules.Todo.Hold) == 0) wrong.Add($"owned from {from * 5}: not held at {look}");
            }
        }
        var carried = new GuardRules.Kept();
        for (int look = 0; look < 40; look++)
            if ((GuardRules.Look(carried, true, true, false, false, false, 0.5, true) & GuardRules.Todo.Hold) == 0) wrong.Add($"M8 carried before: not held at {look}");
        var same = GuardRules.Key("A", "B/C", 1.01, 2, -3.02) == GuardRules.Key("A", "B/C", 0.99, 2.04, -2.98);
        if (!same || GuardRules.Key("A", "B/C", 1, 2, 3) == GuardRules.Key("A", "B/D", 1, 2, 3)) wrong.Add("the key");
        _check("B488 M8 unloaded isn't lost and comes back the same, a floating car stops at the edge, a player's own or once carried is always kept",
               wrong.Count == 0, string.Join("; ", wrong.Take(5)));
    }

    private static List<Thing> Scan()
    {
        string file = Environment.GetEnvironmentVariable("WW_SCAN");
        if (file == null || !File.Exists(file)) return null;
        using var scan = JsonDocument.Parse(File.ReadAllBytes(file));
        return scan.RootElement.EnumerateArray().Select(o => new Thing
        {
            Scene = o.GetProperty("scene").GetString(), Path = o.GetProperty("path").GetString(),
            X = o.GetProperty("pos")[0].GetDouble(), Y = o.GetProperty("pos")[1].GetDouble(), Z = o.GetProperty("pos")[2].GetDouble(),
            Hit = o.GetProperty("hit").EnumerateArray().Select(h => h.GetString()).ToArray(),
            On = o.GetProperty("on").EnumerateArray().Select(h => h.GetString()).ToArray(),
            Act = o.GetProperty("act").GetInt32(),
        }).ToList();
    }

    private static bool Boxed(double x, double y, double z)
    {
        var c = DryBoxes.Columns;
        for (int i = 0; i < c.Length; i += 4)
            if (x >= c[i] && x <= c[i] + DryBoxes.Wide && z >= c[i + 1] && z <= c[i + 2] && y >= DryBoxes.Bottom && y <= c[i + 3] * 0.1) return true;
        var r = DryBoxes.Rooms;
        for (int i = 0; i < r.Length; i += 6)
            if (x >= r[i] && x <= r[i + 1] && y >= r[i + 2] && y <= r[i + 3] && z >= r[i + 4] && z <= r[i + 5]) return true;
        return false;
    }

    // The underground scenes of plan-flood 3.4, by their names' ends.
    private static readonly string[] Underground =
    {
        "Cave_Coin", "Cave_Knight", "Cave_FallingStones", "Cave_Haunted", "Cave_Crystal", "Cave_Pond", "Cave_WhirlPool", "Cave_Louie",
        "Sewer_Main", "Sewer_OldSewer", "MuseumBasement", "Monkey_Room_Banana_Farm", "City_Underground", "Mall_Cheese_Room",
    };

    private static void Dry(List<Thing> scan)
    {
        const string name = "B477 every underground scene lies in a box or has a listed trigger, no street point in a box, none of the others matched";
        if (scan == null)
        {
            Console.WriteLine($"SKIP {name}: WW_SCAN names no scan of the island");
            return;
        }
        var wrong = new List<string>();
        var triggers = scan.Where(t => t.Hit.Contains("AmbientTrigger")).ToList();
        int listed = 0, things = 0;
        foreach (var scene in Underground)
        {
            var its = scan.Where(t => t.Scene.EndsWith("_Special_" + scene, StringComparison.Ordinal)).ToList();
            if (its.Count == 0) wrong.Add(scene + " isn't in the scan");
            things += its.Count;
            if (triggers.Any(t => its.Contains(t) && DryBoxes.Listed(t.Scene + "/" + t.Path))) { listed++; continue; }
            var out_ = its.Where(t => !Boxed(t.X, t.Y, t.Z)).ToList();
            if (out_.Count > 0) wrong.Add($"{scene}: {out_.Count} of {its.Count} outside its box, as {out_[0].Path} at ({out_[0].X:F0}, {out_[0].Y:F0}, {out_[0].Z:F0})");
        }
        int street = scan.Count(t => t.Hit.Contains("RoadNodeBase") && !t.Scene.Contains("Special") && Boxed(t.X, t.Y, t.Z));
        if (street > 0) wrong.Add($"{street} street points in a box");
        var others = new[] { "Ambient_Museum", "CinemaSystem", "Mission Lights", "MountainBasePlayerArea", "Easter Egg" };
        foreach (var other in others)
        {
            var found = triggers.Where(t => (t.Scene + "/" + t.Path).Contains(other) && !t.Scene.EndsWith("HauntedHouse_Basement")).ToList();
            if (found.Count == 0) wrong.Add(other + " isn't in the scan");
            if (found.Any(t => DryBoxes.Listed(t.Scene + "/" + t.Path))) wrong.Add(other + " is matched");
        }
        _check(name, wrong.Count == 0, wrong.Count == 0
            ? $"{Underground.Length} scenes ({listed} by trigger), {things} things; {triggers.Count(t => DryBoxes.Listed(t.Scene + "/" + t.Path))} of {triggers.Count} triggers listed"
            : string.Join("; ", wrong));
    }

    // Why the dry places are asked for by a scene's roots, inactive ones too. It can't prove the game's side of it.
    private static void SavedInactive(List<Thing> scan)
    {
        const string name = "B909 listed triggers the game saves inactive: seven caves and the water tap are among them";
        if (scan == null)
        {
            Console.WriteLine($"SKIP {name}: WW_SCAN names no scan of the island");
            return;
        }
        var listed = scan.Where(t => t.Hit.Contains("AmbientTrigger") && DryBoxes.Listed(t.Scene + "/" + t.Path)).ToList();
        var off = listed.Where(t => t.Act == 0).Select(t => t.Scene).Distinct().ToList();
        var missing = new[]
        {
            "Cave_Coin", "Cave_Crystal", "Cave_Zipline", "Cave_Knight", "Cave_Pond", "Cave_FallingStones", "Cave_WhirlPool",
            "Sewer_Puzzle_MountainWaterTap",
        }.Where(one => !off.Any(s => s.EndsWith("_Special_" + one, StringComparison.Ordinal))).ToList();
        var each = listed.Select(t => $"{t.Scene.Replace("WobblyIsland_Special_", "")} {(t.Act == 0 ? "inactive" : "active")}").Distinct();
        _check(name, missing.Count == 0, missing.Count == 0 ? string.Join(", ", each) : "not: " + string.Join(", ", missing));
    }

    // ------------------------------------------------------------------ B840 to B849: nothing hangs in the air

    private static void Hangs()
    {
        bool Loaded(double over, double speed = 0, bool busy = false) => HangRules.Hangs(true, false, false, 10 + over, 10, speed, busy);
        _check("B840 loaded: 1.4 m over its support doesn't hang, 1.6 m does; not at 0.3 m/s, not when busy",
               !Loaded(1.4) && Loaded(1.6) && !Loaded(1.6, 0.3) && !Loaded(1.6, 0, true), "");
        bool Unloaded(double over, bool boat = true, bool stilled = false) => HangRules.Hangs(false, boat, stilled, 10 + over, 10, 0, false);
        _check("B841 not loaded: a boat hangs at 6.5 m, not at 5.5; a car at 40 m and a stilled boat don't",
               Unloaded(6.5) && !Unloaded(5.5) && !Unloaded(40, false) && !Unloaded(40, true, true), "");

        double hung = 0;
        bool early = HangRules.Due(ref hung, true, 1.9), due = HangRules.Due(ref hung, true, 0.1);
        HangRules.Due(ref hung, false, 0.5);
        double after = hung;
        _check("B842 due at 2 s and not at 1.9; one look with support starts it over",
               !early && due && after == 0 && !HangRules.Due(ref hung, true, 1), $"{early} {due} {after}");

        double calm = 0, none = HangRules.Rest(double.NaN, double.NaN, double.NaN);
        _check("B843 where a fall stops: land, roof and water, NaN left out; nothing is pinned on NaN",
               HangRules.Rest(20, double.NaN, double.NaN) == 23 && HangRules.Rest(20, 30, double.NaN) == 33
               && HangRules.Rest(20, 30, 40) == 40.5 && double.IsNaN(none)
               && HangRules.Settled(false, -1000, none, false, ref calm, 0, 0.02, 100, false, false) == HangRules.End.No, "");

        // Loaded: seconds until it is freed, lying still with support; -1 if it isn't within 90 s.
        double Freed(bool onWater, bool seaMoves)
        {
            double still = 0;
            for (double t = 0.02; t <= 90; t += 0.02)
                if (HangRules.Settled(true, 0, 0, true, ref still, 0, 0.02, t, seaMoves, onWater) == HangRules.End.Free) return t;
            return -1;
        }
        double ground = Freed(false, true), water = Freed(true, true), flat = Freed(true, false);
        _check("B844 loaded: freed after 2 s of calm on ground; on water never while the sea moves, 2 s after it is flat",
               Math.Abs(ground - 2) < 0.03 && water < 0 && Math.Abs(flat - 2) < 0.03, $"ground {ground:F2}, water {water:F2}, flat {flat:F2}");

        double y = 60, speed = 0, pinned = double.NaN, rest = HangRules.Rest(20, double.NaN, double.NaN), c = 0;
        for (double t = 0; t < 10 && double.IsNaN(pinned); t += 0.02)
        {
            speed = Math.Min(35, speed + 9.81 * 0.02);
            y -= speed * 0.02;
            if (HangRules.Settled(false, y, rest, false, ref c, speed, 0.02, t, false, false) == HangRules.End.Pin) pinned = y;
        }
        double y2 = 200, at35 = double.NaN;
        for (double t = 0; t < 10 && double.IsNaN(at35); t += 0.02)
        {
            y2 -= 35 * 0.02;
            if (HangRules.Settled(false, y2, rest, false, ref c, 35, 0.02, t, false, false) == HangRules.End.Pin) at35 = y2;
        }
        _check("B845 not loaded: a fall at up to 35 m/s is pinned within 0.7 m under where it stops",
               rest - pinned >= 0 && rest - pinned <= 0.7 && rest - at35 >= 0 && rest - at35 <= 0.7, $"rest {rest}, {pinned:F2}, {at35:F2}");

        var free = Fallen(true, false);
        var kept = Fallen(true, true);
        _check("B846 a boat on the flood's own fall: without the keeper it ends over 40 m up, with it never 2.5 m over the sea and on it at the end",
               free.End > 40 && kept.Most <= HangRules.Gap + 1 && kept.End < 0.1,
               $"without {free.End:F1} m at the end; with {kept.Most:F2} m at most, {kept.End:F2} at the end");
        var far = Fallen(false, true);
        _check("B847 the same in an unloaded part: never more than 3 m over the sea",
               far.Most <= HangRules.OverWater + 1 && far.End <= HangRules.OverWater + 1, $"{far.Most:F2} m at most, {far.End:F2} at the end");

        _check("B900 an exhibit: the world's own that hangs is; a made one isn't, nor the world's own afloat",
               HangRules.Exhibit(true, true) && !HangRules.Exhibit(false, true) && !HangRules.Exhibit(true, false), "");
        bool Stuck(double over, double speed = 0, double moved = 0, bool taken = false) =>
            HangRules.Stuck(10 + over, 10, speed, moved, taken);
        _check("B910 stuck: over 3 m and still; not at 3 m, moving, shifted or taken",
               Stuck(3.1) && Stuck(42.8) && !Stuck(3) && !Stuck(10, 0.3) && !Stuck(10, 0, 0.6) && !Stuck(10, 0, 0, true), "");
        double since = -1;
        bool At(bool stuck, double now) => HangRules.StuckLong(ref since, stuck, now);
        _check("B911 put back only after 5 s stuck without a break",
               !At(true, 100) && !At(true, 104.9) && At(true, 105) && !At(false, 106) && !At(true, 107) && !At(true, 111) && At(true, 112), "");
        _check("B912 home only for the world's own that no player had, loaded, free and not sent before",
               HangRules.GoesHome(true, false, true, true, false) && !HangRules.GoesHome(false, false, true, true, false)
               && !HangRules.GoesHome(true, true, true, true, false) && !HangRules.GoesHome(true, false, false, true, false)
               && !HangRules.GoesHome(true, false, true, false, false) && !HangRules.GoesHome(true, false, true, true, true), "");
        bool Far(double over, bool onWater) => HangRules.Hangs(false, true, false, 10 + over, 10, 0, false, onWater);
        _check("B901 not loaded: over water 2.1 m hangs and 1.9 doesn't, over land 6.1 does and 5.9 doesn't",
               Far(2.1, true) && !Far(1.9, true) && Far(6.1, false) && !Far(5.9, false), "");
        var lone = Lone(true);
        var left = Lone(false);
        _check("B902 a boat pinned from the start 0.5 m over the water, never wet: with the keeper never over the gap + 1 m",
               lone.Most <= HangRules.Gap + 1 && lone.End < 0.1 && left.End > 5,
               $"{lone.Most:F2} m at most, {lone.End:F2} at the end; without {left.End:F1}");

        GuardRules.Todo Look(GuardRules.Kept facts, bool airborne) =>
            GuardRules.Look(facts, true, true, false, true, false, 0.5, false, true, false, airborne);
        Dropped();

        var wrong = new List<string>();
        for (int i = 0; i < 8; i++)
        {
            bool exists = (i & 4) != 0, rides = (i & 2) != 0, there = (i & 1) != 0;
            if (GuardRules.Excused(exists, rides, there) != (exists || rides && !there)) wrong.Add($"{exists} {rides} {there}");
        }
        _check("B908 no loss: switched off and still there, or gone with what it was a part of; all else is", wrong.Count == 0,
               string.Join("; ", wrong));

        var one = new GuardRules.Kept();
        var two = new GuardRules.Kept();
        var down = Look(one, true);
        var still = Look(two, false);
        _check("B848 what is let fall isn't stopped at the edge; it is held as before and becomes nobody's",
               (down & GuardRules.Todo.Stop) == 0 && (still & GuardRules.Todo.Stop) != 0 && (down & GuardRules.Todo.Hold) != 0
               && !one.Owned && !one.Stopped, $"{down}; {still}");

        var hungs = new double[1000];
        int turn = 0, fell = 0;
        var watch = Stopwatch.StartNew();
        const int Steps = 5000;
        for (int step = 0; step < Steps; step++)
        {
            int at = GuardRules.Slice(hungs.Length, turn, out int take);
            for (int n = 0; n < take; n++, at++)
                if (HangRules.Due(ref hungs[at], HangRules.Hangs(true, true, false, 7, 6.5, 0, false), 0.5)) fell++;
            turn = at;
        }
        double ms = watch.Elapsed.TotalMilliseconds / Steps;
        _check("B849 1000 things, none hanging: the rules' part of a step is under 0.1 ms", fell == 0 && ms < 0.1, $"{ms * 1000:F1} us");
    }

    // A boat our stop holds over an unloaded part while "Stop all" takes the sea from under it.
    private static void Dropped()
    {
        bool foreign = HangRules.Foreign(true, false) && !HangRules.Foreign(true, true) && !HangRules.Foreign(false, true)
                       && !HangRules.Foreign(false, false);
        (double Most, double Long, double End) Run(double from, double over, bool ours)
        {
            const double Step = 0.02, Look = 0.5;
            double y = from, speed = 0, hung = 0, calm = 0, most = 0, longest = 0, high = 0, since = 0, level = from;
            bool pinned = true, falling = false;
            int each = (int)Math.Round(Look / Step);
            for (int step = 0; step * Step < over + 90; step++)
            {
                double t = step * Step;
                level = PutBackRules.Eased(from, t / over);
                if (!pinned)
                {
                    speed = Math.Min(35, speed + 9.81 * Step);
                    y -= speed * Step;
                    if (y <= level) { y = level; speed = 0; }
                }
                most = Math.Max(most, y - level);
                high = y - level > 7 ? high + Step : 0;
                longest = Math.Max(longest, high);
                if (falling)
                {
                    if (HangRules.Settled(false, y, HangRules.Rest(double.NaN, double.NaN, level), false, ref calm, speed, Step, t - since,
                                          true, true) != HangRules.End.Pin) continue;
                    // The guard stops it again there.
                    falling = false;
                    pinned = true;
                    speed = hung = 0;
                    continue;
                }
                if (step % each != 0) continue;
                bool hangs = HangRules.Hangs(false, true, HangRules.Foreign(true, ours), y, level, 0, false, true);
                if (!HangRules.Due(ref hung, hangs, Look)) continue;
                falling = true;
                pinned = false;
                since = t;
            }
            return (most, longest, y - level);
        }
        var low = Run(38.2, 30, true);
        var top = Run(225, 72.8, true);
        var held = Run(38.2, 30, false);
        var said = $"38.2: {low.Most:F1} m at most, over 7 m {low.Long:F1} s, {low.End:F2} at the end; 225: {top.Most:F1}, {top.Long:F1} s, "
                   + $"{top.End:F2}; held by another {held.End:F1}";
        _check("B907 our own stop doesn't keep a boat up when Stop all takes the sea: never over 7 m for 5 s, at most 3 m over at the end",
               foreign && low.Long <= 5 && top.Long <= 5 && low.End <= 3 && top.End <= 3 && held.End > 30, said);
    }

    // An empty boat left alone on a big flood that ends by itself, with the game's rule: under 0.3 m/s for 3 s pins it, our
    // handle frees it. The most it was over the sea, and how much at the end.
    private static (double Most, double End) Lone(bool keeper) => Fallen(true, keeper, true);

    private static (double Most, double End) Fallen(bool loaded, bool keeper, bool lone = false)
    {
        const double Step = 0.02;
        var plan = new FloodPlan(1, FloodSize.Big);
        double from = plan.Begins(FloodPhase.Fall), y = plan.LevelAt(from), speed = 0, stillFor = 0, hung = 0, calm = 0, most = 0, since = 0;
        bool pinned = lone, falling = false;
        double level = y;
        if (lone) y += 0.5;
        for (double age = from; age < plan.Begins(FloodPhase.Fall) + 600; age += Step)
        {
            level = Math.Max(GuardRules.Flat, plan.LevelAt(age));
            bool moves = level > GuardRules.Flat + 0.01;
            double before = y;
            if (!pinned)
            {
                if (y > level + 1e-9) speed = Math.Min(35, speed + 9.81 * Step);
                else speed = 0;
                y = Math.Max(level, y - speed * Step);
            }
            double v = Math.Abs(y - before) / Step;
            stillFor = v < 0.3 ? stillFor + Step : 0;
            if (!falling && stillFor >= 3) pinned = true;
            most = Math.Max(most, y - level);
            if (!keeper) continue;
            if (!falling)
            {
                if (!HangRules.Due(ref hung, HangRules.Hangs(loaded, true, false, y, level, pinned ? 0 : v, false, true), Step)) continue;
                falling = true;
                pinned = false;
                since = age;
                hung = calm = 0;
                continue;
            }
            var end = HangRules.Settled(loaded, y, HangRules.Rest(double.NaN, double.NaN, level), y - level <= HangRules.Gap,
                                        ref calm, v, Step, age - since, moves, true);
            if (end == HangRules.End.No) continue;
            falling = false;
            pinned = end == HangRules.End.Pin;
            stillFor = 0;
        }
        return (most, y - level);
    }
}
