// Part "goopool": the ground puddles drawn as one sheet a tile (scratch/disasters/nuclear/plan-goo-7a.md section 8), about
// 9 minutes. Each step ends with one "DATA goopool <step> yes|no <facts>" line; pictures goopool-a to goopool-g.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Goo;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private void GooPoolSay(string step, bool yes, string facts)
        {
            Info($"DATA goopool {step} {(yes ? "yes" : "no")} {facts}");
            Check($"goopool {step}", yes, facts);
        }

        private IEnumerator GooPoolSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goopool the weathers and the looks are there", w != null && looks.Ok);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            PatchGroup patch = null;
            double rate = GooClean.Rate;
            var copies = new Dictionary<string, string>();
            _goo23Said.Clear();
            HookLog(null);
            try
            {
                patch = ModPatches.Group(this, "test goo pool keys " + (++_groups), g => g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"),
                    postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
                Check("goopool the input patch applies", patch.Active, patch.Error);
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                yield return GooGroundReady();
                GooClean.Rate = 0;
                yield return Snapshot("pool a", copies);
                yield return Wait(8f);
                yield return Snapshot("pool b", copies);
                Info($"DATA goopool numbers: wide {PoolRules.WideBy}, melt {PoolRules.Melt}, rim {PoolRules.RimDepth}, dome {PoolRules.DomeDepth}, " +
                     $"high {PoolRules.EdgeHigh}+{PoolRules.DomeHigh}+{PoolRules.StackHigh}");

                var five = new List<Puddle>();
                yield return Guard("goopool P1", GooPoolJoined(five), 90f);
                yield return Guard("goopool P2", GooPoolMopped(five), 60f);
                yield return Goo23Step("9r-mop-real", Goo23MopReal(new[] { (0.85f, false) }), 70f);
                yield return Goo23Step("11-hose", Goo23Hose(), 60f);
                GooPoolSay("P3-hose", _goo23HosePooled && _goo23HoseWet && _goo23HoseGone,
                           $"the hose's puddle pooled {_goo23HosePooled}, had its water's cap {_goo23HoseWet}, went {_goo23HoseGone}");
                Goo23UnwatchPopups();
                Goo23LetGo();
                GooClean.Rate = 0;
                yield return Guard("goopool P4", GooPoolParked(), 40f);
                Time.timeScale = 1f;
                yield return Guard("goopool P5", GooPoolOwed(), 80f);
                yield return Guard("goopool P6", GooPoolLeak(), 460f);
                yield return Snapshot("pool c", copies);
                GooPoolSaves(copies);
                Check("goopool no exception from the mod or the test", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                Time.timeScale = 1f;
                GooClean.Rate = rate;
                Goo23UnwatchPopups();
                Goo23LetGo();
                foreach (var keys in ClimbKeys.Values) { keys.Stick = 0; keys.Jump = keys.Grab = keys.OneHand = false; }
                patch?.Harmony.UnpatchSelf();
                GooEvent.Stop(false);
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }

        // Three along the road, one 5 m to the kerb's side of the middle one, one 16 m on.
        private bool GooPoolFive(List<Puddle> five)
        {
            var g = _gooGround;
            float side = g.Kerbed && Vector3.Dot(g.Kerb - g.Road, g.Side) < 0f ? -5f : 5f;
            five.Clear();
            foreach (var (along, across) in new[] { (10f, 0f), (14.5f, 0f), (19f, 0f), (14.5f, side), (35f, 0f) })
                five.Add(Goo23Road(along, 1.7f, across));
            return five.All(p => p != null);
        }

        private static string GooPoolSays() =>
            $"{GooPool.Tiles} tiles, {GooPool.LastVertices} vertices last, {GooPool.Rays} rays, {GooPool.Rebuilds} rebuilds, mean " +
            $"{(GooPool.Rebuilds > 0 ? GooPool.MsSum / GooPool.Rebuilds : 0):F2} ms, worst {GooPool.MsWorst:F2} ms, coarse {GooPool.Coarse}";

        private static int GooPoolObjects() => Object.FindObjectsOfType<GameObject>().Count(o => o.name == "Disasters goo pool");

        private IEnumerator GooPoolJoined(List<Puddle> five)
        {
            var g = _gooGround;
            GooPlace(g.Road + g.Side * 10f + Vector3.up * 1.2f, GooHeading(g.Way));
            yield return Wait(3f);
            Puddles.Clear();
            if (!GooPoolFive(five)) { GooPoolSay("P1-joined", false, $"not all five lie: {string.Join(" ", five.Select(p => p != null))}"); yield break; }
            yield return Wait(2f);
            Vector3 Mid(int a, int b) => (five[a].Place.Point + five[b].Place.Point) / 2f;
            bool pooled = five.All(p => p.Pooled);
            bool joined = GooPool.Covered(Mid(0, 1)) && GooPool.Covered(Mid(1, 2)) && GooPool.Covered(Mid(1, 3));
            bool kerb = GooPool.Covered(five[3].Place.Point), apart = !GooPool.Covered(Mid(2, 4));
            int objects = GooPoolObjects();
            Info($"DATA goopool P1: {GooPoolSays()}, {objects} tile objects, kerb found {g.Kerbed}");
            GooPoolSay("P1-joined", pooled && joined && kerb && apart && objects > 0 && GooView.SplatsBuilt == 0,
                       $"pooled {string.Join(" ", five.Select(p => p.Pooled))}, joined {joined}, kerb one {kerb}, far one apart {apart}, " +
                       $"{GooView.SplatsBuilt} splats built");
            var middle = five[1].Place.Point;
            yield return GooShot("goopool-a", middle - g.Way * 12f + Vector3.up * 6f, middle);
            yield return GooShot("goopool-b", middle + Vector3.up * 25f - g.Way * 0.3f, middle);
            var at = five[3].Place.Point;
            var out_ = Goo23Flat(at - middle).normalized;
            yield return GooShot("goopool-c", at + out_ * 5f + Vector3.up * 2f, middle);
            Unpin();
        }

        private IEnumerator GooPoolMopped(List<Puddle> five)
        {
            if (five.Count < 5 || five.Any(p => p == null || p.Gone || !p.Pooled)) { GooPoolSay("P2-mopped", false, "no five pooled puddles"); yield break; }
            var g = _gooGround;
            var second = five[1];
            var open = -Goo23Flat(five[3].Place.Point - second.Place.Point).normalized;
            // A way out of the open side where the rim reaches past nine tenths.
            Vector3 edge = default;
            bool found = false;
            foreach (float turn in new[] { 0f, 15f, -15f, 30f, -30f, 45f, -45f, 60f, -60f })
            {
                edge = second.Place.Point + Quaternion.Euler(0f, turn, 0f) * open * (0.9f * second.Place.Radius);
                if (found = GooPool.Covered(edge)) break;
            }
            double body = second.Body, left = GooClean.Ledger.Left;
            Puddles.Clean(second, 0.5, CleanRules.NoPlayer);
            double took = left - GooClean.Ledger.Left;
            yield return Wait(1.5f);
            bool smaller = second.Body < body, bare = !GooPool.Covered(edge);
            var middle = second.Place.Point;
            yield return GooShot("goopool-d", middle - g.Way * 8f + Vector3.up * 8f, middle);
            Puddles.Clean(second, 1, CleanRules.NoPlayer);
            yield return Wait(1.5f);
            bool gone = !Puddles.List.Contains(second), hole = !GooPool.Covered(middle);
            bool kept = GooPool.Covered(five[0].Place.Point) && GooPool.Covered(five[2].Place.Point);
            yield return GooShot("goopool-e", middle - g.Way * 8f + Vector3.up * 8f, middle);
            Unpin();
            GooPoolSay("P2-mopped", found && smaller && bare && Math.Abs(took - 0.5 * second.Weight) < 1e-6 && gone && hole && kept,
                       $"edge covered before {found}, body {body:F2} to {body * 0.7:F2} smaller {smaller}, edge bare {bare}, ledger took {took:F2} " +
                       $"(weight {second.Weight}); at nothing: gone {gone}, hole {hole}, neighbours kept {kept}");
        }

        private IEnumerator GooPoolParked()
        {
            var g = _gooGround;
            GooPlace(g.Road + g.Side * 10f + Vector3.up * 1.2f, GooHeading(g.Way));
            Puddles.Clear();
            var five = new List<Puddle>();
            if (!GooPoolFive(five) || five.Any(p => !p.Pooled)) { GooPoolSay("P4-parked", false, "not five pooled puddles"); yield break; }
            yield return Wait(1f);
            int on = GooPoolObjects();
            // With the clock stopped no physics step unparks them.
            Time.timeScale = 0f;
            foreach (var p in five) { p.Parked = true; GooPool.Show(p, false); }
            yield return Frames(1.5f);
            int off = GooPoolObjects();
            foreach (var p in five) { p.Parked = false; GooPool.Show(p, true); }
            yield return Frames(1.5f);
            int back = GooPoolObjects();
            Time.timeScale = 1f;
            GooPoolSay("P4-parked", on > 0 && off == 0 && back == on, $"tile objects on {on}, parked {off}, back {back}");
        }

        // A point so far from here where nothing is loaded.
        private static bool GooPoolFar(Vector3 from, out Vector3 at)
        {
            foreach (var site in SirenPlan.Sites)
            {
                at = new Vector3((float)site.X, (float)site.Y, (float)site.Z);
                if (Vector3.Distance(from, at) >= 400f && !Puddles.Ground(at)) return true;
            }
            for (float r = 450f; r <= 900f; r += 50f)
                for (int a = 0; a < 360; a += 30)
                {
                    at = from + Quaternion.Euler(0f, a, 0f) * Vector3.forward * r;
                    at.y = (float)Island.Height(at.x, at.z);
                    if (at.y > 8f && !Puddles.Ground(at)) return true;
                }
            at = default;
            return false;
        }

        private static Puddle GooPoolOwe(Vector3 at, double weight, uint seed) =>
            Puddles.Owe(new SplatPlace { Point = at, Normal = Vector3.up, Travel = Vector3.down, Radius = 1.7f, Seed = seed, Layer = -1 }, weight);

        private IEnumerator GooPoolOwed()
        {
            var g = _gooGround;
            Puddles.Clear();
            var keeper = Goo23Road(10f, 1.2f);
            if (keeper == null || !GooPoolFar(g.Road, out var at)) { GooPoolSay("P5-owed", false, $"no puddle ({keeper != null}) or no place far off"); yield break; }
            double laid = GooClean.Ledger.Laid;
            var p = GooPoolOwe(at, 0.6, 99u);
            if (p == null) { GooPoolSay("P5-owed", false, "not taken"); yield break; }
            bool counted = Math.Abs(GooClean.Ledger.Laid - laid - 0.6) < 1e-9, waits = p.Unplaced && !Puddles.Loaded(p);
            float away = Vector3.Distance(Character().GetPlayerPosition(), at);
            GooPlace(at + Vector3.up * 3f, 0f);
            var loaded = new Outcome();
            yield return Until(() => Puddles.Ground(at), 30f, loaded);
            float from = Time.time;
            var done = new Outcome();
            yield return Until(() => !p.Unplaced, 8f, done);
            float took = Time.time - from;
            string how = p.Amount > 0 ? (p.Pooled ? "placed in the pool" : $"placed as a splat ({p.View})") : "taken off";
            GooPoolSay("P5-owed", counted && waits && loaded.Ok && done.Ok && took <= 3f,
                       $"{away:F0} m off: counted at once {counted}, unplaced and not loaded {waits}; chunk loaded {loaded.Ok}, {how} {took:F1} s later");
            yield return Wait(3f);
        }

        private IEnumerator GooPoolLeak()
        {
            var g = _gooGround;
            var player = Net.LocalPlayers[0];
            Puddles.Clear();
            GooEvent.Stop(false);
            yield return Teleport(g.Road);
            yield return Until(() => !GooEvent.Live && GooEvent.Refusal(player) == null, 30f);
            var lines = GooHear(out var stop);
            try
            {
                Disasters.Cost.Reset();
                if (!GooEvent.Summon(player, GooSize.Normal, 4321u)) { GooPoolSay("P6-leak", false, "no leak: " + GooEvent.LastRefusal); yield break; }
                var cleaning = new Outcome();
                yield return Until(() => GooEvent.Cleaning, 300f, cleaning);
                double mean = Disasters.Cost.Of(Disasters.Cost.Slot.Goo).Ms / Math.Max(1, Disasters.Cost.Of(Disasters.Cost.Slot.Goo).Calls);
                double worst = Disasters.Cost.WorstOf(Disasters.Cost.Slot.Goo);
                bool kinds = lines.Any(l => l.Contains("210 blobs (42 leaders, 126 near, 42 strays)"));
                string report = lines.FirstOrDefault(l => l.StartsWith("goo pool:"));
                Info($"DATA goopool P6 at the clean-up: {report}; {GooEvent.Debug()}");
                GooPoolSay("P6-leak", cleaning.Ok && kinds && report != null && GooPool.Pooled > 0,
                           $"clean-up {cleaning.Ok}, 210 blobs by kind {kinds}, {GooPool.Pooled} pooled, {Puddles.Count} puddles, " +
                           $"{Puddles.List.Count(p => p.Unplaced)} still owed");
                GooPoolSay("P6-cost", mean < 1.0 && worst < 4.0, $"goo mean {mean:F3} ms, worst {worst:F2} ms (targets 1.0 and 4.0)");

                // The street where the player stood through the leak: from high over it both ways, and at eye level.
                var stood = Character().GetPlayerPosition();
                // On the test's road when they are still near it: a player in an alley shows the cameras only roofs.
                if (Vector3.Distance(stood, g.Road) <= 35f) stood = g.Road + g.Way * Vector3.Dot(stood - g.Road, g.Way);
                stood = OnGround(stood);
                int round = Puddles.List.Count(p => p.Pooled && !p.Gone && Vector3.Distance(p.Place.Point, stood) <= 40f);
                Info($"DATA goopool P6 street: stood at {stood}, {round} pooled puddles within 40 m, " +
                     $"{Puddles.List.Count(p => !p.Pooled && !p.Unplaced && !p.Gone && Vector3.Distance(p.Place.Point, stood) <= 40f)} splats");
                // The two most open of eight ways from there: the cameras look along them.
                Vector3 open = g.Way, second = -g.Way;
                float widest = -1f, next = -1f;
                for (int a = 0; a < 360; a += 45)
                {
                    var way = Quaternion.Euler(0f, a, 0f) * g.Way;
                    float free = Physics.Raycast(stood + Vector3.up * 1.9f, way, out var wall, 60f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                        ? wall.distance : 60f;
                    if (free > widest) { second = open; next = widest; open = way; widest = free; }
                    else if (free > next) { second = way; next = free; }
                }
                Info($"DATA goopool P6 street: open {widest:F0} m and {next:F0} m");
                yield return GooShot("goopool-h", stood - open * 14f + Vector3.up * 26f, stood + open * 12f, 3.6f);
                yield return GooShot("goopool-i", stood - second * 14f + Vector3.up * 26f, stood + second * 12f, 3.6f);
                yield return GooShot("goopool-j", stood + Vector3.up * 70f - g.Way * 0.5f, stood, 3.6f);
                yield return GooShot("goopool-k", stood + Vector3.up * 1.9f, stood + open * 14f + Vector3.up * 0.3f, 3.6f);
                yield return GooShot("goopool-l", stood + Vector3.up * 1.9f, stood + second * 14f + Vector3.up * 0.3f, 3.6f);
                Unpin();

                // 150 m on foot, in steps, so that what was parked or owed there comes.
                var walk = Character().GetPlayerPosition();
                for (int i = 0; i < 5; i++)
                {
                    walk += g.Way * 30f;
                    GooPlace(OnGround(walk) + Vector3.up * 1.5f, GooHeading(g.Way));
                    yield return Wait(3f);
                }
                Info($"DATA goopool P6 after 150 m: {GooPool.Report()}");

                // The busiest pooled place, on a road where there is one.
                Puddle best = null;
                int most = -1;
                foreach (var p in Puddles.List)
                {
                    if (!p.Pooled || p.Gone) continue;
                    int near = Puddles.List.Count(o => o.Pooled && Vector3.Distance(o.Place.Point, p.Place.Point) <= 8f);
                    if (p.Place.Layer == LayerMask.NameToLayer("Road")) near += 100;
                    if (near <= most) continue;
                    most = near;
                    best = p;
                }
                if (best == null) { GooPoolSay("P6-pictures", false, "no pooled puddle"); yield break; }
                var spot = best.Place.Point;
                yield return Teleport(spot - g.Way * 12f);
                yield return Wait(3f);
                var eye = GooEye(spot - g.Way * 6f + Vector3.up * 1.7f, null, spot + Vector3.up * 0.2f);
                yield return GooShot("goopool-f", eye, spot);
                yield return GooShot("goopool-g", spot - g.Way * 6f + Vector3.up * 8f, spot);
                Unpin();
                GooPoolSay("P6-pictures", true, $"at {spot}, {(most >= 100 ? "on a road" : "no road puddle")}, {most % 100} pooled within 8 m");

                Engine.StopAll();
                var cleared = new Outcome();
                yield return Until(() => GooPool.Tiles == 0, 5f, cleared);
                GooPoolSay("P6-stop", cleared.Ok && Puddles.Count == 0, $"{GooPool.Tiles} tiles and {Puddles.Count} puddles after {cleared.Seconds:F1} s");
            }
            finally { stop(); }
        }

        private void GooPoolSaves(Dictionary<string, string> copies)
        {
            string Copy(string name) => copies.TryGetValue("pool " + name, out var path) ? path : null;
            if (Copy("a") == null || Copy("b") == null || Copy("c") == null) { Check("goopool save: three copies", false); return; }
            var control = SaveDiff.Folders(Copy("a"), Copy("b"));
            var changed = SaveDiff.Folders(Copy("b"), Copy("c"));
            var bad = SaveDiff.Unexplained(changed, control);
            foreach (var one in bad.Take(20)) Info($"DATA goopool save UNEXPLAINED {one}");
            Check("goopool save: differs only by its clocks and weather", bad.Count == 0,
                  bad.Count == 0 ? $"{changed.Count} changes, all ordinary" : string.Join("; ", bad.Take(6)));
        }
    }
}
#endif
