using System.Collections.Generic;
using System;
using System.Linq;
using Disasters;
using Disasters.Goo;

namespace DisastersTests
{
    /// <summary>The plant's fire engines and workers (plan-goo-trucks 7).</summary>
    internal static class TruckTests
    {
        internal static void Run(Action<string, bool, string> check)
        {
            Paint(check);
            Plate(check);
            Dry(check);
            Places(check);
            Sites(check);
            Lean(check);
            CrewAhead(check);
            Theirs(check);
            EngineCrew(check);
            Fetching(check);
            Appear(check);
            check("N-next what a crew does after a look round, and three on a big patch",
                  SiteRules.Next(true, 0, 0, 0) == 0 && SiteRules.Next(true, 3, 3, 1) == 0 && SiteRules.Next(false, 1, 0, 0) == 1
                  && SiteRules.Next(false, 0, 1, 0) == 2 && SiteRules.Next(false, 0, 0, 1) == 2 && SiteRules.Next(false, 0, 0, 0) == 3
                  && SiteRules.Hands(2.9) == 2 && SiteRules.Hands(3) == 3, "");
        }

        // The one rule for making and removing things (fix-5 B0).
        private static void Appear(Action<string, bool, string> check)
        {
            int asked = 0;
            bool Rule(double d, bool front, bool hidden) => SiteRules.MayAppear(d, front, () =>
            {
                asked++;
                return hidden;
            });
            bool near = !Rule(10, false, true) && !Rule(14.9, false, true) && Rule(17, false, true) && !Rule(17, false, false);
            bool middle = Rule(25, false, false) && !Rule(25, true, false) && Rule(25, true, true) && !Rule(49, true, false);
            asked = 0;
            bool far = Rule(50, true, false) && Rule(25, false, false) && asked == 0;
            check("N-appear never under 15 m, hidden only to 20, behind or hidden to 50, anything from there; no ray where none is needed",
                  near && middle && far, $"near {near}, middle {middle}, far {far}, {asked} asked");
            check("N-appear in front is 100 degrees to each side, flat",
                  SiteRules.InFront(10, 0, 1, 0) && SiteRules.InFront(-1, 10, 1, 0) && !SiteRules.InFront(-3, 10, 1, 0) && !SiteRules.InFront(-10, 0, 1, 0)
                  && SiteRules.InFront(-10, 0, 0, 0), "");
        }

        // The crew ahead of a walker (fix-leftovers3 1).
        // Which engines of ours may be taken away.
        private static void Theirs(Action<string, bool, string> check)
        {
            double alone = TruckRules.TheirsAlone;
            check("N119 an engine in use never goes; a player's only after a minute alone",
                  !TruckRules.MayRemoveEngine(true, false, 0) && !TruckRules.MayRemoveEngine(true, true, 1000)
                  && TruckRules.MayRemoveEngine(false, false, 0) && !TruckRules.MayRemoveEngine(false, true, 0)
                  && !TruckRules.MayRemoveEngine(false, true, alone - 0.1) && TruckRules.MayRemoveEngine(false, true, alone)
                  && TruckRules.TheirsFar == 150 && alone == 60, "");
        }

        private static void EngineCrew(Action<string, bool, string> check)
        {
            check("N120 every engine gets three workers, and the limits leave none short",
                  TruckRules.CrewEach == 3 && TruckRules.CrewCap >= (TruckRules.TruckCap + 2) * TruckRules.CrewEach
                  && SiteRules.SiteWorkers >= SiteRules.SiteEngines * 4 + 2 * (SiteRules.SiteMost - SiteRules.SiteEngines),
                  $"each {TruckRules.CrewEach}, cap {TruckRules.CrewCap}, sites {SiteRules.SiteWorkers}");
            bool may = TruckRules.MayMakeEngine(true, true, false, 15, 18, 3, 2) && !TruckRules.MayMakeEngine(true, true, false, 16, 18, 3, 3)
                       && !TruckRules.MayMakeEngine(true, false, false, 0, 18, 3, 3) && !TruckRules.MayMakeEngine(true, true, false, 0, 18, 3, 1)
                       && TruckRules.MayMakeEngine(false, false, false, 99, 0, 3, 0) && TruckRules.MayMakeEngine(true, false, true, 0, 18, 3, 0);
            check("N121 no engine whose crew can't be made, and two of a crew keep by it",
                  may && TruckRules.Keeps(0) && TruckRules.Keeps(1) && !TruckRules.Keeps(2) && TruckRules.KeepNear <= 10, "");
        }

        // The plant's chunk borrowed for the worker (fix-8).
        private static void Fetching(Action<string, bool, string> check)
        {
            TruckRules.Fetch F(bool template = false, bool live = true, bool held = false, bool there = false, bool spent = false,
                               double heldFor = 0, double backFor = 1000, int asked = 0) =>
                TruckRules.Fetching(template, live, held, there, spent, heldFor, backFor, asked);
            double looks = TruckRules.FetchLooks * 0.25;
            check("B950 a slow PC has 10 s or more to find the worker, and both tries fit in the 40 s of the alarm",
                  looks >= 10 && looks < TruckRules.FetchMost && TruckRules.FetchTries * looks + TruckRules.FetchAgain < 40, $"{looks} s a try");
            var idle = TruckRules.Fetch.Idle;
            var ask = TruckRules.Fetch.Ask;
            var wait = TruckRules.Fetch.Wait;
            var back = TruckRules.Fetch.Back;
            var failed = TruckRules.Fetch.Failed;
            bool nothing = F(live: false) == idle && F(template: true, live: false) == idle && F(there: true) == idle;
            bool far = F() == ask && F(held: true, asked: 1) == wait && F(held: true, heldFor: 19.9, asked: 1) == wait;
            bool given = F(held: true, heldFor: 20, asked: 1) == back
                         && F(held: true, spent: true, asked: 1) == back && F(held: true, live: false, asked: 1) == back;
            bool again = F(asked: 1, backFor: 0) == idle && F(asked: 1, backFor: 9.9) == idle && F(asked: 1, backFor: 10) == ask;
            bool over = F(asked: 2, backFor: 0) == failed && F(there: true, spent: true, asked: 2) == failed;
            var keep = TruckRules.Fetch.Keep;
            bool kept = F(template: true, there: true) == keep && F(template: true) == keep && F(template: true, asked: 2) == keep
                        && F(held: true, template: true, spent: true, heldFor: 1000, asked: 1) == wait && F(held: true, template: true, live: false, asked: 1) == back;
            check("N122 the plant's chunk is asked for only when far and needed, 20 s at most and twice at most without a worker, and kept with one",
                  nothing && far && given && again && over && kept, $"nothing {nothing}, far {far}, given {given}, again {again}, over {over}, kept {kept}");

            // A leak with no worker ever.
            int asks = 0, backs = 0, asked = 0;
            bool held = false, pairs = true;
            double askedAt = 0, backAt = -1000, failedAt = -1;
            for (double now = 0; now < 120; now += 0.25)
            {
                var what = F(held: held, heldFor: now - askedAt, backFor: now - backAt, asked: asked);
                if (what == ask)
                {
                    pairs &= !held;
                    asks++;
                    asked++;
                    held = true;
                    askedAt = now;
                }
                else if (what == back)
                {
                    pairs &= held;
                    backs++;
                    held = false;
                    backAt = now;
                }
                else if (what == failed && failedAt < 0) failedAt = now;
            }
            check("N123 no worker ever: two asks, each given back, failed before 55 s, nothing held",
                  asks == 2 && backs == 2 && pairs && failedAt >= 0 && failedAt < 55 && !held,
                  $"{asks} asks, {backs} back, failed at {failedAt:F2} s, held {held}");
        }

        private static void CrewAhead(Action<string, bool, string> check)
        {
            bool falls = true;
            for (double d = 10, was = SiteRules.Most(0), hands = SiteRules.WorkersMost(0); d <= 2000; d += 10)
            {
                falls &= SiteRules.Most(d) <= was && SiteRules.WorkersMost(d) <= hands;
                was = SiteRules.Most(d);
                hands = SiteRules.WorkersMost(d);
            }
            check("N-way 14 sites, 52 workers and 6 engines at the plant, 10, 40 and 4 from 350 m, never rising",
                  new[] { 0.0, 250, 300, 350, 1000 }.Select(SiteRules.Most).SequenceEqual(new[] { 14, 14, 12, 10, 10 })
                  && new[] { 0.0, 250, 300, 350, 1000 }.Select(SiteRules.WorkersMost).SequenceEqual(new[] { 52, 52, 46, 40, 40 })
                  && new[] { 0.0, 250, 300, 350, 1000 }.Select(SiteRules.EnginesMost).SequenceEqual(new[] { 6, 6, 5, 4, 4 }) && falls,
                  $"{SiteRules.Most(0)} {SiteRules.Most(300)} {SiteRules.Most(400)}, {SiteRules.WorkersMost(0)} {SiteRules.WorkersMost(300)} {SiteRules.WorkersMost(400)}");
            check("N-way the near and the far slot",
                  SiteRules.WaySlot(60, 0) == 0 && SiteRules.WaySlot(150, 10) == 1 && SiteRules.WaySlot(30, 0) == -1 && SiteRules.WaySlot(100, 45) == -1
                  && SiteRules.WaySlot(100, 0) == 1 && SiteRules.WaySlot(100, 0, 30) == 0, "");
            int far = 0, farIn = 0, near = 0, nearIn = 0, led = 0;
            while (SiteRules.WayTry(1, far, out var along, out var aside))
            {
                if (along >= 105 && along <= 135) farIn++;
                if (SiteRules.WayTry(1, far, out var further, out var same, 30) && further == along + 30 && same == aside) led++;
                far++;
            }
            while (SiteRules.WayTry(0, near, out var along, out var aside))
            {
                if (along >= 54 && along <= 68) nearIn++;
                if (SiteRules.WayTry(0, near, out var further, out var same, 30) && further == along + 30 && same == aside) led++;
                near++;
            }
            SiteRules.WayTry(0, 0, out var firstNear, out var firstAside);
            check("N-way 15 places for each slot, the near ones from 54 m straight ahead, all further by a driver's lead",
                  far == 15 && farIn == 15 && near == 15 && nearIn == 15 && firstNear == 54 && firstAside == 0 && led == 30,
                  $"{far} far ({farIn}), {near} near ({nearIn}), first {firstNear} and {firstAside} aside, {led} further");
            var rules = new CoverRules(1u, GooSize.Normal);
            string bad = null;
            int had = 0;
            for (int cx = -30; cx < 0 && bad == null; cx++)
                for (int cz = -15; cz < 0 && bad == null; cz++)
                {
                    if (!SiteRules.At(rules, 1u, cx, cz, out var site)) continue;
                    had++;
                    var on = SiteRules.AtPoint(1u, site.X, site.Z);
                    if (on.Cx != cx || on.Cz != cz || on.Kind != site.Kind || on.Workers != site.Workers) bad = $"{cx},{cz}";
                }
            check("N-way a site at a point has its cell's kind and workers", had > 20 && bad == null, $"{had} cells, {bad}");
            var into = new System.Collections.Generic.List<SiteRules.Site>();
            SiteRules.Choose(new[] { Row(0, 9, SiteRules.Mops) }, 0, 0, 0, into, 5, 10, SiteRules.SiteEngines);
            check("N-way the lottery leaves a way site its room", into.Count <= 5 && into.Sum(s => s.Workers) <= 10,
                  $"{into.Count} sites, {into.Sum(s => s.Workers)} workers");
            // A walker at 6 m/s 300 m along +z from z = -171, the ground loaded as the game streams it.
            var four = Walk(200);
            check("N-way a walker has a crew within 110 m ahead at every metre from 100 m on, at least 3 made in 300 m",
                  four.Gaps == 0 && four.Made >= 3, $"{four.Gaps} metres without, {four.Made} made, {four.Far} of them for the far slot");
            var three = Walk(150);
            check("N-way with chunk distance 3 places of the far slot are loaded too",
                  three.Far > 0, $"{three.Far} far of {three.Made} made");
        }

        // Ground is loaded up to the chunk below the walker's place plus the streaming reach; a near place counts as hidden on
        // every second try; a site goes 80 m behind.
        private static (int Gaps, int Made, int Far) Walk(double reach)
        {
            var sites = new System.Collections.Generic.List<(double Z, double Aside)>();
            int gaps = 0, made = 0, far = 0, tried = 0;
            for (int m = 0; m <= 300; m++)
            {
                double z = -171 + m, loaded = 100 * Math.Floor((z + reach) / 100);
                sites.RemoveAll(s => s.Z < z - 80);
                for (int slot = 1; slot >= 0; slot--)
                {
                    if (sites.Any(s => SiteRules.WaySlot(s.Z - z, s.Aside) == slot)) continue;
                    for (int k = 0; SiteRules.WayTry(slot, k, out var along, out var aside); k++)
                    {
                        if (!(z + along < loaded) || slot == 0 && tried++ % 2 == 0) continue;
                        sites.Add((z + along, aside));
                        made++;
                        if (slot == 1) far++;
                        break;
                    }
                }
                if (m >= 100 && !sites.Any(s => s.Z >= z && s.Z - z <= 110)) gaps++;
            }
            return (gaps, made, far);
        }

        private static void Lean(Action<string, bool, string> check)
        {
            double level = TruckRules.Lean(0.1, 0.1, 0.1, 0.1, 9, 3.2, out _, out _, out var off0);
            // Up 0.45 m from back to front: nearly 3 degrees.
            double pitch = TruckRules.Lean(0.225, 0.225, -0.225, -0.225, 9, 3.2, out var forward, out var right, out var off1);
            double roll = TruckRules.Lean(0.2, -0.2, 0.2, -0.2, 9, 3.2, out _, out var across, out _);
            TruckRules.Lean(0.2, 0, 0, 0.2, 9, 3.2, out _, out _, out var twisted);
            check("N-lean an engine's corners: flat, pitched, rolled and twisted ground",
                  level == 0 && off0 == 0 && Math.Abs(pitch - 2.862) < 0.01 && Math.Abs(forward - 0.05) < 1e-9 && right == 0 && off1 < 1e-9
                  && roll > TruckRules.LeanMost && Math.Abs(across - 0.125) < 1e-9 && Math.Abs(twisted - 0.1) < 1e-9,
                  $"{level:F2}, {pitch:F2}, {roll:F2} degrees, twist {twisted:F2} m");
            var ring = new float[] { 0f, -1f, 0.5f, 3f, -0.9f, 0f, 0f, 0f };
            bool even = !TruckRules.Edge(ring);
            ring[5] = -1.5f;
            bool drop = TruckRules.Edge(ring);
            ring[5] = float.NaN;
            bool miss = TruckRules.Edge(ring);
            check("N-edge a spot by a drop or by nothing is refused", even && drop && miss, $"even {even}, drop {drop}, miss {miss}");
        }

        // The crew sites (plan-goo-16 6).
        private static void Sites(Action<string, bool, string> check)
        {
            double at0 = SiteRules.Chance(0), bank = SiteRules.Chance(460), far = SiteRules.Chance(1500), was = at0;
            bool falls = true;
            for (double d = 0; d <= 3000; d += 25)
            {
                falls &= SiteRules.Chance(d) <= was;
                was = SiteRules.Chance(d);
            }
            check("N97 crew sites: 1.0 at the plant, about 0.8 at the bank, under 0.71 far out, never rising",
                  Math.Abs(at0 - 1.0) < 1e-9 && bank >= 0.79 && bank <= 0.82 && far < 0.71 && falls, $"{at0:F3}, {bank:F3}, {far:F3}");

            var rings = new[] { (From: 0.0, To: 200.0), (From: 400.0, To: 600.0), (From: 1000.0, To: 1400.0) };
            var count = new int[3];
            int[] kinds = new int[3];
            int all = 0, off = 0, differ = 0, odd = 0, lines = 0, engineWorkers = 0;
            var said = new System.Collections.Generic.List<int>();
            for (uint seed = 1; seed <= 20; seed++)
            {
                var rules = new CoverRules(seed, GooSize.Normal);
                var again = new CoverRules(seed, GooSize.Normal);
                int near = 0;
                for (int cx = -70; cx <= 24; cx++)
                    for (int cz = -56; cz <= 40; cz++)
                    {
                        if (!SiteRules.At(rules, seed, cx, cz, out var site)) continue;
                        double d = site.Far;
                        for (int r = 0; r < 3; r++)
                            if (d >= rings[r].From && d < rings[r].To) count[r]++;
                        all++;
                        kinds[site.Kind]++;
                        if (!(rules.Field(site.X, site.Z, 1) >= 0.5) || site.X < cx * SiteRules.Cell || site.X > (cx + 1) * SiteRules.Cell || site.Z < cz * SiteRules.Cell || site.Z > (cz + 1) * SiteRules.Cell) off++;
                        if (!SiteRules.At(again, seed, cx, cz, out var same) || same.X != site.X || same.Z != site.Z || same.Kind != site.Kind
                            || same.Workers != site.Workers) differ++;
                        if (site.Kind == SiteRules.Mops && (site.Workers < 2 || site.Workers > 3)) odd++;
                        if (site.Kind == SiteRules.Engine && site.Workers != 3 || site.Kind == SiteRules.Both && site.Workers != 4) engineWorkers++;
                        // The line runs east and west 460 m along z from the plant.
                        double along = Math.Max(0, Math.Abs(site.X - GooPlan.PlantX) - 150), aside = site.Z - (GooPlan.PlantZ + 460);
                        if (along * along + aside * aside <= 40 * 40) near++;
                    }
                said.Add(near);
                if (near >= 3) lines++;
            }
            var density = Enumerable.Range(0, 3)
                .Select(r => count[r] / 20.0 / (Math.PI * (rings[r].To * rings[r].To - rings[r].From * rings[r].From) / 1e6)).ToArray();
            check("N98 crew sites: thinner ring by ring from the plant, and still some far out", density[0] > density[1] && density[1] > density[2]
                  && count[2] / 20.0 >= 25, $"{density[0]:F0}, {density[1]:F0}, {density[2]:F0} per km2; {count[2] / 20.0:F1} in the far ring");
            var share = kinds.Select(k => 100.0 * k / Math.Max(1, all)).ToArray();
            check("N99 crew sites: on goo in their cell, the same seed the same, kinds 55 / 20 / 25, two or three moppers, three by an engine and four with mops too",
                  off == 0 && differ == 0 && odd == 0 && engineWorkers == 0 && all >= 8000 && Math.Abs(share[0] - 55) <= 4
                  && Math.Abs(share[1] - 20) <= 4 && Math.Abs(share[2] - 25) <= 4,
                  $"{all} sites, off {off}, differ {differ}, {share[0]:F1} / {share[1]:F1} / {share[2]:F1}");

            Dense(check);
            Streets(check);
            Thinning(check);
            Chosen(check);
            Giving(check);
            Leading(check);
            Grid(check);
            Way(check);
            Patches(check);
            Parks(check);
            Bar(check);
            check("N102 crew sites: a 300 m line through the city ring passes three sites within 40 m in 16 of 20 leaks", lines >= 16,
                  $"{lines} of 20; {string.Join(" ", said)}");
        }

        // fix-5 B2: the mix of kinds, and enough cells near any place.
        private static void Dense(Action<string, bool, string> check)
        {
            var kinds = new int[3];
            int workers = 0;
            for (int cx = 0; cx < 100; cx++)
                for (int cz = 0; cz < 100; cz++)
                {
                    var site = SiteRules.AtPoint(4321u, (cx + 0.5) * SiteRules.Cell, (cz + 0.5) * SiteRules.Cell);
                    kinds[site.Kind]++;
                    workers += site.Workers;
                }
            double mean = workers / 10000.0;
            check("N-dense over 10 000 cells 55 / 20 / 25 of mops, engines and both, 2.8 to 3.1 workers a site",
                  Math.Abs(kinds[0] / 100.0 - 55) <= 2 && Math.Abs(kinds[1] / 100.0 - 20) <= 2 && Math.Abs(kinds[2] / 100.0 - 25) <= 2
                  && mean >= 2.8 && mean <= 3.1, $"{kinds[0] / 100.0:F1} / {kinds[1] / 100.0:F1} / {kinds[2] / 100.0:F1}, mean {mean:F2}");
            // By cell centres: 3 at nearly every place, never under 2.
            int least = int.MaxValue, places = 0, full = 0;
            for (double x = GooPlan.PlantX - 600; x <= GooPlan.PlantX + 600; x += 17)
                for (double z = GooPlan.PlantZ - 600; z <= GooPlan.PlantZ + 600; z += 17)
                {
                    int near = 0;
                    for (int cx = (int)Math.Floor((x - 60) / SiteRules.Cell); cx <= (int)Math.Floor((x + 60) / SiteRules.Cell); cx++)
                        for (int cz = (int)Math.Floor((z - 60) / SiteRules.Cell); cz <= (int)Math.Floor((z + 60) / SiteRules.Cell); cz++)
                        {
                            double dx = (cx + 0.5) * SiteRules.Cell - x, dz = (cz + 0.5) * SiteRules.Cell - z;
                            if (dx * dx + dz * dz <= 3600 && SiteRules.Rolls(4321u, cx, cz)) near++;
                        }
                    least = Math.Min(least, near);
                    places++;
                    if (near >= 3) full++;
                }
            check("N-dense with goo everywhere 3 cells with a site lie within 60 m of 99.5 % of places, never under 2",
                  least >= 2 && full >= places * 0.995, $"at least {least}, 3 or more at {full} of {places}");
        }

        // fix-6 F2: the thinning of the traffic network's points, and a cell with 16 of them.
        private static void Thinning(Action<string, bool, string> check)
        {
            var kept = new List<SiteRules.RoadPoint>();
            for (int lane = 0; lane < 2; lane++)
                for (int d = 0; d <= 80; d += 8) SiteRules.Thin(kept, d, 10, lane * 3.5);
            bool apart = true;
            for (int i = 0; i < kept.Count; i++)
                for (int k = i + 1; k < kept.Count; k++)
                    apart &= (kept[i].X - kept[k].X) * (kept[i].X - kept[k].X) + (kept[i].Z - kept[k].Z) * (kept[i].Z - kept[k].Z) >= 36;
            var bridge = new List<SiteRules.RoadPoint>();
            SiteRules.Thin(bridge, 0, 10, 0);
            bool over = SiteRules.Thin(bridge, 1, 16, 0);
            check("N-thin two lanes 3.5 m apart come to one line 6 m apart, a bridge 6 m over a street keeps both",
                  kept.Count >= 8 && kept.Count <= 14 && apart && over && bridge.Count == 2, $"{kept.Count} points, apart {apart}, bridge {bridge.Count}");
            var rules = new CoverRules(4321u, GooSize.Normal);
            var xz = new double[32];
            int made = 0;
            int c0 = (int)Math.Floor(GooPlan.PlantX / SiteRules.Cell), d0 = (int)Math.Floor(GooPlan.PlantZ / SiteRules.Cell);
            for (int cx = c0 - 5; cx < c0 + 5; cx++)
                for (int cz = d0 - 5; cz < d0 + 5; cz++)
                {
                    for (int i = 0; i < 16; i++)
                    {
                        xz[2 * i] = cx * SiteRules.Cell + 2 + i % 4 * 6;
                        xz[2 * i + 1] = cz * SiteRules.Cell + 2 + i / 4 * 6;
                    }
                    if (SiteRules.AtRoad(rules, 4321u, cx, cz, xz, 16, out var site, out bool onRoad) && onRoad) made++;
                }
            check("N-thin a cell with 16 road points takes one of them", made > 0, $"{made} of 100 cells");
        }

        // fix-5 B3: roads 8 m wide every 64 m both ways, their points on the cache's 12.5 m lattice.
        private static void Streets(Action<string, bool, string> check)
        {
            const uint seed = 4321u;
            var rules = new CoverRules(seed, GooSize.Normal);
            bool Road(double x, double z) => x - 64 * Math.Floor(x / 64) < 8 || z - 64 * Math.Floor(z / 64) < 8;
            var xz = new double[18];
            int sites = 0, near = 0, off = 0, missed = 0, differ = 0, bare = 0, lots = 0;
            int c0 = (int)Math.Floor(GooPlan.PlantX / SiteRules.Cell) - 20, d0 = (int)Math.Floor(GooPlan.PlantZ / SiteRules.Cell) - 20;
            for (int cx = c0; cx < c0 + 40; cx++)
                for (int cz = d0; cz < d0 + 40; cz++)
                {
                    int n = 0;
                    bool gooRoad = false;
                    for (int i = 0; i < 9 && n < 9; i++)
                        for (int k = 0; k < 9 && n < 9; k++)
                        {
                            double x = 12.5 * (Math.Floor(cx * SiteRules.Cell / 12.5) + i) + 6.25, z = 12.5 * (Math.Floor(cz * SiteRules.Cell / 12.5) + k) + 6.25;
                            if (x < cx * SiteRules.Cell || x >= (cx + 1) * SiteRules.Cell || z < cz * SiteRules.Cell || z >= (cz + 1) * SiteRules.Cell || !Road(x, z)) continue;
                            xz[2 * n] = x;
                            xz[2 * n++ + 1] = z;
                            gooRoad |= rules.Field(x, z, 1) >= 0.5;
                        }
                    bool has = SiteRules.AtRoad(rules, seed, cx, cz, xz, n, out var site, out bool onRoad);
                    if (SiteRules.AtRoad(rules, seed, cx, cz, xz, n, out var same, out _) != has || same.X != site.X || same.Z != site.Z) differ++;
                    if (gooRoad && SiteRules.Rolls(seed, cx, cz) && !(has && onRoad)) missed++;
                    if (has)
                    {
                        sites++;
                        double ax = site.X - 64 * Math.Floor(site.X / 64), az = site.Z - 64 * Math.Floor(site.Z / 64);
                        if (Math.Min(Math.Max(0, ax - 8), 64 - ax) <= 12 || Math.Min(Math.Max(0, az - 8), 64 - az) <= 12) near++;
                        if (!onRoad) off++;
                    }
                    if (SiteRules.At(rules, seed, cx, cz, out _))
                    {
                        lots++;
                        if (SiteRules.AtRoad(rules, seed, cx, cz, xz, 0, out var open, out bool none) && !none && open.OffRoad) bare++;
                    }
                }
            check("N-road 5 in 6 sites within 12 m of a road, at most 1 in 6 off it, and no lot with goo on a road without its site there",
                  sites > 200 && near * 6 >= sites * 5 && off * 6 <= sites && missed == 0 && differ == 0,
                  $"{sites} sites, {near} near a road, {off} off, {missed} missed, {differ} differ");
            check("N-road with no road point about 1 lot in 6 gets its open-ground site", lots > 200 && Math.Abs(bare / (double)lots - 1.0 / 6) < 0.05,
                  $"{bare} of {lots}");
        }

        private static void Leading(Action<string, bool, string> check)
        {
            var leads = new[] { 5.0, 8, 10, 15, 30 }.Select(SiteRules.DriveLead).ToArray();
            check("N-lead a driver's places lie further ahead: nothing to 8 m/s, three seconds' way, 45 m at most",
                  leads.SequenceEqual(new double[] { 0, 0, 30, 45, 45 }), string.Join(", ", leads));
            check("N-clear mops keep 28 m from an engine and a site, a new engine 50 m from an engine",
                  SiteRules.Clear(28, 100, false) && !SiteRules.Clear(27, 100, false) && SiteRules.Clear(50, 100, true)
                  && !SiteRules.Clear(49, 100, true) && !SiteRules.Clear(100, 27, false) && !SiteRules.Clear(100, 27, true), "");
        }

        // A model, not the game (fix9-sim/dense.py): streets every 80 m, the player stands on one and looks along it, the town
        // truck beside him; the two way sites first, then the lottery's nearest.
        private static void Grid(Action<string, bool, string> check)
        {
            const double street = 80;
            var points = new System.Collections.Generic.HashSet<(double X, double Z)>();
            for (int g = -2; g <= 2; g++)
                for (int k = -25; k <= 25; k++)
                {
                    points.Add((g * street, k * 8));
                    points.Add((k * 8, g * street));
                }
            int city = SiteRules.Most(1000) - SiteRules.WaySites + 2;
            bool ok = true;
            var said = new System.Collections.Generic.List<string>();
            for (int z0 = -40; z0 <= 40; z0 += 10)
            {
                var sites = new System.Collections.Generic.List<(double X, double Z, bool Engine)>();
                double truckX = 3, truckZ = z0 - 10, row = Math.Round(z0 / street) * street;
                double Away(double x, double z, double px, double pz) => Math.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz));
                bool Put(double x, double z)
                {
                    bool engine = sites.Count % 2 == 1 && sites.Count(s => s.Engine) < SiteRules.EnginesMost(1000);
                    double toEngine = Away(x, z, truckX, truckZ), toSite = double.MaxValue;
                    foreach (var s in sites)
                    {
                        double d = Away(x, z, s.X, s.Z);
                        toSite = Math.Min(toSite, d);
                        if (s.Engine) toEngine = Math.Min(toEngine, d);
                    }
                    if (engine && !SiteRules.Clear(toEngine, toSite, true)) engine = false;
                    // Hidden: off his own two streets.
                    bool may = SiteRules.MayAppear(Away(x, z, 0, z0), SiteRules.InFront(x, z - z0, 0, 1),
                                                   () => !(Math.Abs(x) < 6 || Math.Abs(z0 - row) < 6 && Math.Abs(z - row) < 6));
                    if (!may || !SiteRules.Clear(toEngine, toSite, engine)) return false;
                    sites.Add((x, z, engine));
                    return true;
                }
                for (int slot = 1; slot >= 0; slot--)
                    for (int k = 0; SiteRules.WayTry(slot, k, out var along, out var aside); k++)
                        if (aside == 0 && Put(0, z0 + along)) break;
                foreach (var p in points.OrderBy(p => Away(p.X, p.Z, 0, z0)).ThenBy(p => p.X).ThenBy(p => p.Z))
                {
                    if (sites.Count >= city) break;
                    if (Away(p.X, p.Z, 0, z0) <= SiteRules.ShowReach) Put(p.X, p.Z);
                }
                int near = sites.Count(s => Away(s.X, s.Z, 0, z0) <= 80), round = sites.Count(s => Away(s.X, s.Z, 0, z0) <= 130);
                bool ahead = sites.Any(s => Math.Abs(s.X) < 1 && s.Z - z0 >= SiteRules.AppearFar && s.Z - z0 <= SiteRules.AppearFar + 20);
                ok &= near >= 5 && round >= 6 && ahead;
                said.Add($"{near}/{round}{(ahead ? "" : " none ahead")}");
            }
            check("N-dense on a street grid 5 sites stand within 80 m, 6 within 130 m and one 50 to 70 m ahead", ok, string.Join(", ", said));
        }

        private static void Giving(System.Action<string, bool, string> check)
        {
            // Walking east: what is west of the player is behind.
            bool behind = SiteRules.Behind(-100, 20, 1, 0) && !SiteRules.Behind(100, 20, 1, 0) && !SiteRules.Behind(-100, 0, 0, 0);
            bool far = SiteRules.GivesUp(false, 181, 0, false) && !SiteRules.GivesUp(false, 179, 0, false) && !SiteRules.GivesUp(true, 400, 60, true)
                       && SiteRules.GivesUp(false, 151, 0, true) && !SiteRules.GivesUp(false, 151, 0, false);
            bool back = SiteRules.GivesUp(false, 81, 3, true) && !SiteRules.GivesUp(false, 81, 3, false) && !SiteRules.GivesUp(false, 81, 2.9, true)
                        && !SiteRules.GivesUp(false, 79, 60, true) && !SiteRules.GivesUp(true, 120, 60, true);
            bool wanted = SiteRules.Wanted(130, false) && !SiteRules.Wanted(100, true) && !SiteRules.Wanted(181, false);
            check("N103 crew sites: unseen ones give up past 180 m, and with the caps nearly full past 150 m or 80 m once behind for 3 s; seen ones never, and none is taken behind a walker",
                  behind && far && back && wanted, $"behind {behind}, far {far}, back {back}, wanted {wanted}");
            bool cone = SiteRules.Ahead(100, 0, 1, 0) && SiteRules.Ahead(52, 85, 1, 0) && !SiteRules.Ahead(48, 88, 1, 0) && !SiteRules.Ahead(-100, 0, 1, 0)
                        && !SiteRules.Ahead(59, 0, 1, 0) && !SiteRules.Ahead(141, 0, 1, 0) && !SiteRules.Ahead(100, 0, 0, 0);
            var row = Row(0, 4, SiteRules.Mops);
            // The row is given farthest first: its first is the farthest, Cx 3.
            var farthest = row[0];
            farthest.Rank = 1;
            row[0] = farthest;
            var into = new System.Collections.Generic.List<SiteRules.Site>();
            SiteRules.Choose(new[] { row }, 0, 0, 0, into, SiteRules.SiteMost, SiteRules.SiteWorkers, SiteRules.SiteEngines);
            check("N104 crew sites: one within 60 degrees ahead, 60 to 140 m, is taken first",
                  cone && into.Count > 1 && into[0].Cx == 3 && into[1].Cx == 0, $"cone {cone}, first {(into.Count > 0 ? into[0].Cx : -1)}");
        }

        private static void Way(Action<string, bool, string> check)
        {
            bool ranks = SiteRules.Rank(100, 0, 1, 0) == 0 && SiteRules.Rank(100, 40, 1, 0) == 0 && SiteRules.Rank(100, 41, 1, 0) == 1
                         && SiteRules.Rank(165, 0, 1, 0) == 0 && SiteRules.Rank(171, 0, 1, 0) == 2 && SiteRules.Rank(49, 0, 1, 0) == 2
                         && SiteRules.Rank(-100, 0, 1, 0) == 2 && SiteRules.Rank(100, 0, 0, 0) == 2;
            var row = new System.Collections.Generic.List<SiteRules.Candidate>();
            foreach (var (cx, rank, away) in new[] { (2, 2, 20.0), (1, 1, 70.0), (0, 0, 160.0) })
                row.Add(new SiteRules.Candidate { Site = new SiteRules.Site { Cx = cx, Kind = SiteRules.Mops, Workers = 2 }, Rank = rank, Away = away });
            var into = new System.Collections.Generic.List<SiteRules.Site>();
            SiteRules.Choose(new[] { row }, 0, 0, 0, into, SiteRules.SiteMost, SiteRules.SiteWorkers, SiteRules.SiteEngines);
            check("N105 crew sites: on the way before ahead before the rest", ranks && into.Select(s => s.Cx).SequenceEqual(new[] { 0, 1, 2 }),
                  $"ranks {ranks}, order {string.Join(" ", into.Select(s => s.Cx))}");
        }

        private static void Patches(Action<string, bool, string> check)
        {
            bool big = SiteRules.PatchKey(10, 3) < SiteRules.PatchKey(3, 1), near = SiteRules.PatchKey(3, 1) < SiteRules.PatchKey(10, 1);
            bool idle = !SiteRules.Idle(19.9, true) && SiteRules.Idle(20, true) && !SiteRules.Idle(60, false);
            check("N106 crew sites: a big patch before a small near one, and a site nobody works at for 20 s goes unseen",
                  big && near && idle, $"big {big}, near {near}, idle {idle}");
            var away = new double[] { 9, 1, 4, 2 };
            var reach = new[] { true, true, true, false };
            int best = SiteRules.NearestDirty(away, new[] { false, true, false, false }, reach, 4),
                none = SiteRules.NearestDirty(away, new[] { true, true, true, false }, reach, 4);
            check("N106b crew sites: the hose takes the nearest dirty patch it reaches", best == 2 && none == -1, $"{best}, {none}");
        }

        private static void Parks(Action<string, bool, string> check)
        {
            var cases = new[]
            {
                (0.5, 0.5, 0.0, 0, true, 0), (2.0, 0.2, 0.0, 0, true, 0), (2.0, 0.5, 2.0, 0, true, 2), (2.0, 0.5, 10.0, 0, true, 1),
                (2.0, 0.5, 10.0, 2, true, 2), (2.0, 0.5, 10.0, 0, false, 2), (6.0, 0.0, 10.0, 0, true, 1), (6.0, 0.0, 1.0, 0, false, 2),
                // Off its spot counts as 90 degrees askew.
                (2.0, 1.0, 90.0, 0, true, 1), (2.0, 1.0, 90.0, 2, true, 2),
            };
            var got = cases.Select(c => TruckRules.Parking(c.Item1, c.Item2, c.Item3, c.Item4, c.Item5)).ToArray();
            check("N107 crew sites: an engine waits until it stands, is set upright twice at most and unseen only, else parks",
                  got.SequenceEqual(cases.Select(c => c.Item6)), string.Join(" ", got));
        }

        private static System.Collections.Generic.List<SiteRules.Candidate> Row(int first, int many, params int[] kinds)
        {
            var row = new System.Collections.Generic.List<SiteRules.Candidate>();
            // Given farthest first: Choose sorts them.
            for (int i = many - 1; i >= 0; i--)
                row.Add(new SiteRules.Candidate
                {
                    Site = new SiteRules.Site { Cx = first + i, Kind = kinds[i % kinds.Length], Workers = kinds[i % kinds.Length] == SiteRules.Engine ? 0 : 2 },
                    Away = 60 + i,
                    Rank = 2,
                });
            return row;
        }

        private static void Chosen(Action<string, bool, string> check)
        {
            var into = new System.Collections.Generic.List<SiteRules.Site>();
            SiteRules.Choose(new[] { Row(0, 30, SiteRules.Mops) }, 0, 0, 0, into, SiteRules.SiteMost, SiteRules.SiteWorkers, SiteRules.SiteEngines);
            bool one = into.Count == 14 && into.Select(s => s.Cx).SequenceEqual(Enumerable.Range(0, 14));
            SiteRules.Choose(new[] { Row(0, 15, SiteRules.Mops), Row(100, 15, SiteRules.Mops) }, 0, 0, 0, into, SiteRules.SiteMost, SiteRules.SiteWorkers, SiteRules.SiteEngines);
            bool two = into.Count(s => s.Cx < 100) == 7 && into.Count(s => s.Cx >= 100) == 7;
            SiteRules.Choose(new[] { Row(0, 4, SiteRules.Mops), Row(0, 4, SiteRules.Mops) }, 0, 0, 0, into, SiteRules.SiteMost, SiteRules.SiteWorkers, SiteRules.SiteEngines);
            bool shared = into.Count == 4 && into.Select(s => s.Cx).Distinct().Count() == 4;
            SiteRules.Choose(new[] { Row(0, 30, SiteRules.Both, SiteRules.Engine, SiteRules.Mops) }, 0, 0, 0, into, SiteRules.SiteMost, SiteRules.SiteWorkers, SiteRules.SiteEngines);
            int engines = into.Count(s => s.Kind != SiteRules.Mops), workers = into.Sum(s => s.Workers);
            SiteRules.Choose(new[] { Row(0, 9, SiteRules.Both) }, 1, 2, SiteRules.SiteWorkers - 2, into, SiteRules.SiteMost, SiteRules.SiteWorkers, SiteRules.SiteEngines);
            bool standing = into.Count == 1;
            check("N100 crew sites: dealt out nearest first in turn, a shared one once, within the caps",
                  one && two && shared && engines <= SiteRules.SiteEngines && workers <= SiteRules.SiteWorkers && standing,
                  $"one {one}, two {two}, shared {shared}, {engines} engines, {workers} workers, with some standing {standing}");
        }

        // A leak's bar after 300 s with crews wiping the cover, and without.
        private static void Bar(Action<string, bool, string> check)
        {
            double Run(bool sites, out int wiped)
            {
                var ledger = new Ledger();
                for (int i = 0; i < 40; i++) ledger.Add(1, false);
                var pieces = Enumerable.Range(0, 5).Select(i => new BlobRules.Piece { X = i * 3, R = 3, Ny = 1, Slot = (byte)i }).ToArray();
                var bytes = new byte[5];
                BlobRules.Full(bytes);
                for (int step = 0; step < 600; step++)
                {
                    ledger.Take(CleanRules.Dry(0.5, ledger.Laid), false);
                    if (sites)
                        for (int i = 0; i < 5; i++) BlobRules.Take(pieces, 5, bytes, pieces[i].X, 0, 0, pieces[i].R, SiteRules.MopAmount, out _);
                }
                wiped = bytes.Count(b => b == 0);
                return ledger.Left;
            }
            double without = Run(false, out _), with = Run(true, out int gone);
            check("N101 crew sites: crews that wipe the cover leave the bar as it was", without == with && gone == 5, $"{without:F3} and {with:F3}, {gone} pieces gone");
        }

        private static void Paint(Action<string, bool, string> check)
        {
            var rng = new Rng(77u);
            var given = Enumerable.Range(0, 400).Select(_ => (byte)(rng.Next01() * 256)).ToArray();
            var work = (byte[])given.Clone();
            TruckRules.SwapRedGreen(work, 0, 100);
            bool swapped = Enumerable.Range(0, 100).All(i => work[4 * i] == given[4 * i + 1] && work[4 * i + 1] == given[4 * i]
                && work[4 * i + 2] == given[4 * i + 2] && work[4 * i + 3] == given[4 * i + 3]);
            TruckRules.SwapRedGreen(work, 0, 100);
            check("N60 truck paint: red and green swap, twice gives it back, blue and alpha stay", swapped && work.SequenceEqual(given), "");
            TruckRules.SwapRedGreen(work, 10, 5);
            bool only = Enumerable.Range(0, 400).All(i => i / 4 >= 10 && i / 4 < 15 || work[i] == given[i]);
            TruckRules.SwapRedGreen(work, 98, 50);
            check("N60 truck paint: a slice touches only its pixels and stops at the end", only, "");
        }

        private static void Plate(Action<string, bool, string> check)
        {
            var whole = new byte[256 * 128 * 4];
            TruckRules.Sign(256, 128, 0, 128, whole);
            bool Black(int x, int y) => whole[4 * (y * 256 + x)] == 0;
            bool Yellow(int x, int y) => whole[4 * (y * 256 + x)] == 255 && whole[4 * (y * 256 + x) + 1] == 204 && whole[4 * (y * 256 + x) + 2] == 0;
            check("N61 truck plate: border, ground, hub, the gap above and the blade below",
                  Black(0, 0) && Yellow(20, 20) && Black(64, 64) && Yellow(64, 94) && Black(64, 34), "");
            var rng = new Rng(61u);
            int wrong = 0;
            for (int i = 0; i < 200; i++)
            {
                double r = rng.Range(0, 45.9), a = rng.Range(0, 2 * Math.PI), b = a + 2 * Math.PI / 3;
                if (TruckRules.Black(64 + r * Math.Cos(a), 64 + r * Math.Sin(a)) != TruckRules.Black(64 + r * Math.Cos(b), 64 + r * Math.Sin(b))) wrong++;
            }
            check("N61 truck plate: the trefoil is the same turned by a third", wrong == 0, $"{wrong} of 200 differ");
            double least = 1, most = 0;
            foreach (int row in new[] { 68, 16 })
                for (int cell = 0; cell < 5; cell++)
                {
                    int n = 0;
                    for (int y = row; y < row + 44; y++)
                        for (int x = 132 + 22 * cell; x < 154 + 22 * cell; x++)
                            if (Black(x, y)) n++;
                    least = Math.Min(least, n / 968.0);
                    most = Math.Max(most, n / 968.0);
                }
            check("N61 truck plate: each of the ten letters is 8 to 60 % black", least >= 0.08 && most <= 0.6, $"{least:P0} to {most:P0}");
            var sliced = new byte[whole.Length];
            for (int row = 0; row < 128; row += 32) TruckRules.Sign(256, 128, row, 32, sliced);
            check("N61 truck plate: four slices equal one fill", sliced.SequenceEqual(whole), "");
        }

        private static void Dry(Action<string, bool, string> check)
        {
            var parked = new[] { true, false, false };
            var far = new[] { 1.0, 30, 2 };
            check("N62 truck crew: a mopped puddle before a parked one, of two the one with less left",
                  TruckRules.NextToDry(parked, far, new[] { -1.0, -1, 0.9 }, 3) == 2
                  && TruckRules.NextToDry(parked, far, new[] { -1.0, 0.4, 0.9 }, 3) == 1, "");
            var rng = new Rng(62u);
            int wrong = 0;
            for (int i = 0; i < 1000; i++)
            {
                int n = (int)(rng.Next01() * 8);
                var p = Enumerable.Range(0, n).Select(_ => rng.Next01() < 0.2).ToArray();
                var f = Enumerable.Range(0, n).Select(_ => Math.Floor(rng.Next01() * 5)).ToArray();
                if (TruckRules.NextToDry(p, f, Enumerable.Repeat(-1.0, n).ToArray(), n) != CleanRules.NextToDry(p, f, n)) wrong++;
            }
            check("N62 truck crew: with nothing mopped the old rule", wrong == 0, $"{wrong} of 1000 differ");

            foreach (int count in new[] { 1, 10, 24, 48 })
            {
                var left = Enumerable.Repeat(1.0, count).ToArray();
                var parkedNone = new bool[count];
                var farness = Enumerable.Range(0, count).Select(i => (double)i).ToArray();
                var crewed = new double[count];
                var ledger = new Ledger();
                ledger.Add(count, false);
                double time = 0;
                while (ledger.Left > 1e-6 && time < 2000)
                {
                    // A worker always mops some puddle that has goo left.
                    int some = Array.FindIndex(left, x => x > 0);
                    for (int i = 0; i < count; i++) crewed[i] = i == some ? left[i] : -1;
                    int next = TruckRules.NextToDry(parkedNone, farness, crewed, count);
                    double take = Math.Min(left[next], CleanRules.Dry(0.02, ledger.Laid));
                    left[next] -= take;
                    ledger.Take(take, false);
                    time += 0.02;
                }
                // A step's rest is lost as each puddle goes.
                check($"N62 truck crew: {count} puddles alone still take 450 s", Math.Abs(time - 450) <= 0.5 + 0.02 * count, $"{time:F1}");
            }
        }

        private static void Places(Action<string, bool, string> check)
        {
            check("N63 truck spot: to the kerb", TruckRules.Kerb(k => k >= -2 && k <= 3, 5) == 3 && TruckRules.Kerb(k => k == 0, 5) == 0
                && TruckRules.Kerb(k => k >= 0 && k != 2, 5) == 1 && TruckRules.Kerb(k => Math.Abs(k) <= 2, 5) == 2
                && TruckRules.Kerb(k => k <= 1, 5) == -5, "");
            var (s0, a0) = TruckRules.Post(0, 2);
            var (s1, a1) = TruckRules.Post(1, 2);
            check("N64 truck crew: two posts 1.8 m apart, 2.6 m to the goo's side", s0 == 2.6 && s1 == 2.6 && Math.Abs(a1 - a0 - 1.8) < 1e-9
                && Math.Abs(a0 + a1) < 1e-9, $"{a0}, {a1}");
            check("N64 truck crew: rim and step", TruckRules.Rim(1.5) == 1.8 && TruckRules.StepOk(70, 70.5) && !TruckRules.StepOk(70, 69.4), "");
            int removed = 0;
            for (int i = 0; i < 8; i++) if (CleanRules.MayRemove((i & 1) != 0, (i & 2) != 0, (i & 4) != 0)) removed += 1 + i;
            var angles = Enumerable.Range(0, 13).Select(k => TruckRules.Offset(k)).ToArray();
            check("N67 truck spot: the angles fan out from the first way, right then left",
                  90 + angles[0] == 90 && 90 + angles[1] == 120 && 90 + angles[2] == 60 && 90 + angles[3] == 150
                  && angles.Select(a => ((a % 360) + 360) % 360).Distinct().Count() == 12 && angles[11] == 180, string.Join(" ", angles));

            check("N65 a truck goes only unused, far and unseen", removed == 1, $"{removed}");
        }
    }
}
