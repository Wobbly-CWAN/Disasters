using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Disasters;
using Disasters.Goo;

namespace DisastersTests
{
    /// <summary>The goo's sounds that need no game (plan-goo-sound 5).</summary>
    internal static class GooSoundTests
    {
        private static IEnumerable<GooShotSpec> Specs()
        {
            foreach (GooSize size in new[] { GooSize.Small, GooSize.Normal, GooSize.Big })
            {
                yield return GooSoundRules.Fall(size);
                yield return GooSoundRules.Splat(size);
            }
            for (int blobs = 1; blobs <= 5; blobs++)
            {
                yield return GooSoundRules.Burst(blobs, false);
                yield return GooSoundRules.Burst(blobs, true);
            }
            foreach (float s in new[] { 0f, 1f })
            {
                yield return GooSoundRules.Gurgle(s);
                yield return GooSoundRules.Strain(s);
                yield return GooSoundRules.Burp(s);
            }
            foreach (var spec in new[] { GooSoundRules.Blow, GooSoundRules.Splash, GooSoundRules.Step, GooSoundRules.Car, GooSoundRules.Mop })
                yield return spec;
        }

        internal static void Run(Action<string, bool, string> check)
        {
            Files(check);
            Choices(check);
            Caps(check);
            Blow(check);
            Masses(check);
            Pops(check);
        }

        // A pop's length from its Ogg: the last page's sample count at 32 kHz.
        private static double PopSeconds(int file)
        {
            using (var stream = typeof(GooSoundTests).Assembly.GetManifestResourceStream("sound/" + OwnSounds.Files[OwnSounds.Pop + file]))
            using (var copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                var data = copy.ToArray();
                for (int i = data.Length - 14; i >= 0; i--)
                    if (data[i] == 'O' && data[i + 1] == 'g' && data[i + 2] == 'g' && data[i + 3] == 'S')
                        return BitConverter.ToInt64(data, i + 6) / 32000.0;
                return 0;
            }
        }

        private struct Run1
        {
            internal List<(double At, GooPop Pop)> Pops;
            internal int Most;
            internal double Share, Longest;
        }

        // Ten minutes of frames, four sources.
        private static Run1 Simulate(uint seed, bool little, int sources = 4)
        {
            var held = new BubbleSpot[GooSoundRules.MostMasses];
            var away = new[] { 5.0, 12, 20, 35 };
            for (int i = 0; i < sources; i++) held[i] = new BubbleSpot { Used = true, Away = away[i] };
            var clock = new PopClock();
            clock.Seed(seed);
            var ends = new double[GooSoundRules.MostPops];
            var run = new Run1 { Pops = new List<(double, GooPop)>() };
            const double frame = 1.0 / 60;
            double quiet = 0, heard = 0;
            for (int f = 0; f < 36000; f++)
            {
                double now = f * frame;
                int sounding = ends.Count(e => e > now);
                if (clock.Next(frame, sounding, held, little, out var pop))
                {
                    ends[Array.FindIndex(ends, e => e <= now)] = now + PopSeconds(pop.File) / pop.Pitch;
                    run.Pops.Add((now, pop));
                    sounding++;
                }
                run.Most = Math.Max(run.Most, sounding);
                if (sounding > 0) { heard += frame; quiet = 0; }
                else run.Longest = Math.Max(run.Longest, quiet += frame);
            }
            run.Share = heard / 600;
            return run;
        }

        private static void Pops(Action<string, bool, string> check)
        {
            var lengths = Enumerable.Range(0, OwnSounds.Pops).Select(PopSeconds).ToList();
            check("N52 goo pops: eight singles of 0.15 to 0.6 s and four clusters of 0.4 to 0.9 s",
                new[] { 0, 1, 6, 7, 8, 9, 10, 11 }.All(i => lengths[i] >= 0.149 && lengths[i] <= 0.601)
                && new[] { 2, 3, 4, 5 }.All(i => lengths[i] >= 0.4 && lengths[i] <= 0.901),
                string.Join(" ", lengths.Select(l => l.ToString("F2"))));

            foreach (uint seed in new uint[] { 1, 4321, 99999 })
            {
                var run = Simulate(seed, false);
                var p = run.Pops;
                int twice = Enumerable.Range(1, p.Count - 1).Count(i => p[i].Pop.Source == p[i - 1].Pop.Source || p[i].Pop.File == p[i - 1].Pop.File);
                int fewest = Enumerable.Range(0, 580).Min(from => p.Where(x => x.At >= from && x.At < from + 20).Select(x => x.Pop.Source).Distinct().Count());
                check($"N53 goo pops, seed {seed}: never the same place or file twice running, two at once at most, 3 places in any 20 s",
                    twice == 0 && run.Most == 2 && fewest >= 3, $"{twice} twice, {run.Most} at once, {fewest} places");
                var gaps = Enumerable.Range(1, p.Count - 1).Select(i => p[i].At - p[i - 1].At).ToList();
                double pairs = gaps.Count(g => g <= 0.27) / (double)gaps.Count, hushes = gaps.Count(g => g >= 1.95) / (double)gaps.Count;
                check($"N54 goo pops, seed {seed}: heard 20 to 45 % of the time, no silence over 4 s, uneven gaps",
                    run.Share >= 0.2 && run.Share <= 0.45 && run.Longest <= 4 && pairs > 0.15 && pairs < 0.25 && hushes > 0.08 && hushes < 0.17,
                    $"{p.Count} pops, heard {run.Share:P1}, longest silence {run.Longest:F2} s, pairs {pairs:P0}, long gaps {hushes:P0}");
                check($"N55 goo pops, seed {seed}: pitch, tone and level vary within their ranges",
                    p.All(x => x.Pop.Pitch >= 0.85f && x.Pop.Pitch <= 1.18f && x.Pop.Cutoff >= 1200 && x.Pop.Cutoff <= 3500
                        && x.Pop.Gain >= 0.707f && x.Pop.Gain <= 1.413f)
                    && p.Max(x => x.Pop.Pitch) - p.Min(x => x.Pop.Pitch) > 0.3 && p.Select(x => x.Pop.File).Distinct().Count() == OwnSounds.Pops
                    && p.Count(x => x.Pop.Source == 0) > p.Count(x => x.Pop.Source == 3), "");
            }

            var a = Simulate(7, false).Pops;
            check("N56 goo pops: the same seed, the same pops", a.SequenceEqual(Simulate(7, false).Pops) && !a.SequenceEqual(Simulate(8, false).Pops), "");
            int little = Simulate(7, true).Pops.Count, lone = Simulate(7, false, 1).Pops.Count;
            check("N56 goo pops: with little goo near half as often; one place alone still pops",
                little > 0.45 * a.Count && little < 0.55 * a.Count && lone > 200, $"{a.Count}, little {little}, lone {lone}");

            var held = new BubbleSpot[GooSoundRules.MostMasses];
            var pieces = new int[held.Length];
            held[0].Used = held[1].Used = true;
            pieces[0] = 1;
            bool thin = GooSoundRules.LittleGoo(held, pieces);
            pieces[1] = 3;
            bool thick = GooSoundRules.LittleGoo(held, pieces);
            held[0].Used = false;
            check("N56 goo pops: little goo is one mass, or none over a piece", thin && !thick && GooSoundRules.LittleGoo(held, pieces), "");
        }

        // The sources on the goo masses: which places they take, and how loud.
        private static void Masses(Action<string, bool, string> check)
        {
            BubbleSpot At(double x, double away, int player = 0) => new BubbleSpot { X = x, Y = 0, Z = 0, Away = away, Player = player };
            string Held(BubbleSpot[] held) => string.Join(" ", held.Where(h => h.Used).Select(h => h.X + (h.Leaving ? "-" : "")));

            var one = new BubbleSpot[GooSoundRules.MostMasses];
            GooSoundRules.PickMasses(one, new List<BubbleSpot> { At(30, 30), At(5, 5), At(16, 16), At(11, 11), At(17, 17) }, 1);
            check("N50 goo sound: the nearest places are taken, each 12 m from the others", Held(one) == "5 17 30", Held(one));

            GooSoundRules.PickMasses(one, new List<BubbleSpot> { At(-8, 1), At(5, 1), At(-20, 2), At(-40, 3) }, 1);
            check("N50 goo sound: held ones don't move, and 4 round one player are all", Held(one) == "5 17 30 -8", Held(one));

            one[1].Leaving = true;
            GooSoundRules.PickMasses(one, new List<BubbleSpot> { At(18, 1) }, 1);
            check("N50 goo sound: a leaving one keeps its source and doesn't hold others off", Held(one) == "5 17- 30 -8 18", Held(one));

            var two = new BubbleSpot[GooSoundRules.MostMasses];
            var found = Enumerable.Range(0, 8).Select(i => At(20 * i, i)).Concat(Enumerable.Range(0, 8).Select(i => At(1000 + 20 * i, 10 + i, 1))).ToList();
            GooSoundRules.PickMasses(two, found, 2);
            check("N50 goo sound: split screen has 6, at most 4 of them round one player", Held(two) == "0 20 40 60 1000 1020", Held(two));
            GooSoundRules.PickMasses(two, new List<BubbleSpot>(), 1);
            check("N50 goo sound: over the cap the last are let go", Held(two) == "0 20 40 60 1000- 1020-", Held(two));

            check("N50 goo sound: a source stays while there is goo and a player within 50 m", GooSoundRules.MassStays(true, 50)
                && !GooSoundRules.MassStays(true, 50.1) && !GooSoundRules.MassStays(false, 1), "");
            var volumes = Enumerable.Range(0, 9).Select(GooSoundRules.MassVolume).ToList();
            check("N51 goo sound: more goo is a little louder, capped, from 0.10 to 0.15 and under the splats",
                Math.Abs(volumes[0] - 0.1) < 1e-6 && volumes.Zip(volumes.Skip(1), (a, b) => b >= a).All(x => x)
                && Math.Abs(volumes[8] - 0.15) < 1e-6 && volumes[8] < GooSoundRules.Splat(GooSize.Small).Level,
                string.Join(" ", volumes.Select(v => v.ToString("F3"))));
            var levels = Enumerable.Range(0, 9).SelectMany(pieces => new[] { 0.707, 1, 1.413, 3 }.Select(g => GooSoundRules.PopLevel(pieces, g))).ToList();
            check("N57 goo sound: no pop is louder than 0.15, whatever the goo and its own loudness", levels.Max() <= 0.15 + 1e-6 && levels.Min() > 0.05,
                $"{levels.Min():F3} to {levels.Max():F3}");
        }

        private static void Files(Action<string, bool, string> check)
        {
            var assembly = typeof(GooSoundTests).Assembly;
            var shipped = assembly.GetManifestResourceNames().Where(n => n.StartsWith("sound/", StringComparison.Ordinal))
                .Select(n => n.Substring("sound/".Length)).ToList();
            var named = OwnSounds.Files;
            var missing = named.Except(shipped).ToList();
            var unnamed = shipped.Except(named).ToList();
            check("N40 goo sound: every file named in code ships, and no other", missing.Count == 0 && unnamed.Count == 0
                && named.Distinct().Count() == named.Length && named.Length == 51,
                $"{named.Length} named, missing {string.Join(",", missing)}, unnamed {string.Join(",", unnamed)}");

            var bad = shipped.Where(n =>
            {
                using (var stream = assembly.GetManifestResourceStream("sound/" + n))
                {
                    var head = new byte[4];
                    return stream.Read(head, 0, 4) != 4 || head[0] != 'O' || head[1] != 'g' || head[2] != 'g' || head[3] != 'S';
                }
            }).ToList();
            check("N40 goo sound: every file is an Ogg", bad.Count == 0, string.Join(",", bad));

            using (var project = new StreamReader(assembly.GetManifestResourceStream("source/Disasters.csproj")))
                check("N40 goo sound: the mod embeds them", project.ReadToEnd().Contains("Sounds/*.ogg"), "");

            var loops = string.Join(" ", Enumerable.Range(0, named.Length).Where(OwnSounds.Loops).Select(i => named[i]));
            check("N40 goo sound: the loops are the sirens, the wind, the alarm, the goo's rumble",
                loops == "siren-a.ogg siren-b.ogg siren-c.ogg rumble-a.ogg rumble-b.ogg alarm-a.ogg goo-rumble.ogg", loops);

            var groups = new (int First, int Count, string Name)[]
            {
                (OwnSounds.Gurgle, 1, "gurgle"), (OwnSounds.Strain, 1, "strain"), (OwnSounds.Burp, 2, "burp"), (OwnSounds.Blow, 1, "blow"),
                (OwnSounds.Burst, 3, "burst"), (OwnSounds.GooRumble, 1, "rumble"), (OwnSounds.Fall, 1, "fall"),
                (OwnSounds.SplatSmall, 3, "splat-s"), (OwnSounds.SplatMedium, 3, "splat-m"), (OwnSounds.SplatBig, 4, "splat-b"),
                (OwnSounds.Splash, 2, "splash"), (OwnSounds.Step, 6, "step"), (OwnSounds.Car, 2, "car"), (OwnSounds.Mop, 3, "mop"),
                (OwnSounds.Pop, OwnSounds.Pops, "pop"),
            };
            var wrong = groups.Where(g => Enumerable.Range(g.First, g.Count)
                .Any(i => named[i] != "goo-" + g.Name + (g.Count > 1 ? "-" + (g.Name == "pop" ? (i - g.First + 1).ToString() : ((char)('a' + i - g.First)).ToString()) : "") + ".ogg")).Select(g => g.Name).ToList();
            check("N40 goo sound: each group's numbers are its files", wrong.Count == 0 && groups.Sum(g => g.Count) == named.Length - OwnSounds.Gurgle,
                string.Join(",", wrong));
        }

        private static void Choices(Action<string, bool, string> check)
        {
            var rng = new Rng(1);
            int repeats = 0, outside = 0;
            foreach (int count in new[] { 2, 3, 4, 6 })
            {
                int last = 0;
                var seen = new HashSet<int>();
                for (int i = 0; i < 10000; i++)
                {
                    int was = last, pick = GooSoundRules.Pick(20, count, ref last, i % 100 == 0 ? 1.0 : rng.Next01());
                    if (pick == was) repeats++;
                    if (pick < 20 || pick >= 20 + count) outside++;
                    seen.Add(pick);
                }
                outside += count - seen.Count;
            }
            int only = 0;
            check("N41 goo sound: Pick never repeats and uses the whole group", repeats == 0 && outside == 0
                && GooSoundRules.Pick(5, 1, ref only, 0.5) == 5 && GooSoundRules.Pick(5, 1, ref only, 0.5) == 5,
                $"{repeats} repeats, {outside} wrong");

            var specs = Specs().ToList();
            check("N42 goo sound: nothing is played beyond its far", specs.All(s => GooSoundRules.Reaches(s.Far, s.Far)
                && !GooSoundRules.Reaches(s.Far + 0.01, s.Far) && s.Near > 0 && s.Near < s.Far), "");
            check("N42 goo sound: levels over 0 and at most 1, pitches in order", specs.All(s => s.Level > 0 && s.Level <= 1
                && s.LeastPitch > 0 && s.LeastPitch <= s.MostPitch), "");
            check("N42 goo sound: the rumble ends at its reach",
                Math.Abs(GooSoundRules.Rumble(0) - 0.12) < 1e-6 && GooSoundRules.Rumble(1500) == 0 && GooSoundRules.Rumble(5000) == 0, "");
            // The longest fall must be shorter than the shortest flight, or it could not end at its landing.
            double longest = new[] { GooSize.Small, GooSize.Normal, GooSize.Big }
                .Max(s => GooSoundRules.FallLength / GooSoundRules.Fall(s).LeastPitch);
            check("N42 goo sound: every fall fits in the shortest flight", longest < GooPlan.Flight(0), $"{longest:F2} s");
        }

        // The mop's order, the hush before the blow and the alarm's share round it (plan-goo-sound "Round 2").
        private static void Blow(Action<string, bool, string> check)
        {
            var strokes = string.Join("", Enumerable.Range(0, 9).Select(i => (char)('a' + GooSoundRules.MopFile(i) - OwnSounds.Mop)));
            check("N44 goo sound: a mop pushes and pulls in a fixed order", strokes == "abcbabcba", strokes);

            double inf = double.PositiveInfinity;
            check("N45 goo sound: nothing starts in the last 0.6 s before the blow", GooSoundRules.Hushed(39.4, 40, inf)
                && GooSoundRules.Hushed(39.999, 40, inf) && !GooSoundRules.Hushed(39.39, 40, inf) && !GooSoundRules.Hushed(40, 40, inf)
                && !GooSoundRules.Hushed(39.5, 40, 20), "");

            double Share(double sinceBlow) => GooSoundRules.AlarmShare(40 + sinceBlow, 8, 40, inf);
            var at = new[] { -33.0, -30, -0.6, -0.475, -0.4, -0.001, 0, 0.5, 1, 2.5, 4, 10 };
            var wanted = new[] { 1.0, 0.85, 0.85, 0.85 * 0.575, 0.85 * 0.15, 0.85 * 0.15, 0.15, 0.375, 0.6, 0.8, 1, 1 };
            var off = Enumerable.Range(0, at.Length).Where(i => Math.Abs(Share(at[i]) - wanted[i]) > 1e-6)
                .Select(i => $"{at[i]}: {Share(at[i]):F3}").ToList();
            check("N46 goo sound: the alarm is lower while clogged, dips round the blow and comes back", off.Count == 0
                && GooSoundRules.AlarmShare(25, 8, 40, 20) == 1, string.Join(", ", off));
        }

        // 10,000 starts of any group at random times: no second holds more than allowed.
        private static void Caps(Action<string, bool, string> check)
        {
            var firsts = new[]
            {
                OwnSounds.Blow, OwnSounds.Burst, OwnSounds.SplatSmall, OwnSounds.SplatMedium, OwnSounds.SplatBig, OwnSounds.Splash,
                OwnSounds.Step, OwnSounds.Mop,
            };
            var rng = new Rng(7);
            var caps = new SoundCaps();
            var started = new List<(double At, int First)>();
            var refused = new List<(double At, int First)>();
            double now = 0;
            for (int i = 0; i < 10000; i++)
            {
                now += rng.Next01() * 0.05;
                int first = firsts[(int)(rng.Next01() * firsts.Length)];
                (caps.Take(first, now) ? started : refused).Add((now, first));
            }
            bool Splat(int f) => f == OwnSounds.SplatSmall || f == OwnSounds.SplatMedium || f == OwnSounds.SplatBig;
            int Most(Func<int, bool> which) => started.Where(s => which(s.First))
                .Select(s => started.Count(o => which(o.First) && o.At <= s.At && s.At - o.At < 1)).DefaultIfEmpty().Max();
            int splats = Most(Splat), bursts = Most(f => f == OwnSounds.Burst);
            int others = started.Where(s => !GooSoundRules.Important(s.First))
                .Select(s => started.TakeWhile(o => o.At <= s.At).Count(o => s.At - o.At < 1)).Max();
            bool blowAlways = refused.All(r => r.First != OwnSounds.Blow);
            check("N43 goo sound: 6 splats, 4 bursts and 20 of all in any second", splats == 6 && bursts == 4 && others == 20 && blowAlways,
                $"{splats} splats, {bursts} bursts, {others} of all, {started.Count} started, blow {(blowAlways ? "always" : "refused")}");

            var falls = new SoundCaps();
            int heard = 0;
            for (int i = 0; i < 6; i++)
                if (!falls.FallsFull(0))
                {
                    falls.Fell(2);
                    heard++;
                }
            check("N43 goo sound: 4 falls at once", heard == 4 && !falls.FallsFull(2), $"{heard}");
        }
    }
}
