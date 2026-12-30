// Parts "goo16crews" and "goo16b": the crews already at work round the island (scratch/disasters/nuclear/plan-goo-16-crews.md 6), one Normal
// leak with the bar standing still, about 9 minutes. Pictures crew-plant, crew-plant-hose, crew-shrink-0/-30/-60, crew-city,
// crew-air-plant, crew-air-city, crew-walk-1..4, crew-walk-met-1..6, crew-engine-level, and in SelfTestGoo16Everywhere.cs; "DATA goo16crews" lines carry the counts. Test only, never in the mod.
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

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private IEnumerator Goo16CrewsSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goo16crews the weathers and the looks are there", w != null && looks.Ok);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            _goo16Part = "goo16crews";
            _goo16Began = Time.time;
            Info("DATA goo16crews start");
            double rate = GooClean.Rate;
            _goo16Parked = _goo16Askew = _goo16Nozzles = _goo16Off = 0;
            _goo16Farthest = 0f;
            _goo16Engines.Clear();
            int edges = RoadSpot.Edges;
            PatchGroup patch = null;
            HookLog(null);
            var lines = GooHear(out var stop);
            try
            {
                patch = ModPatches.Group(this, "test goo16crews keys " + (++_groups), g => g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"),
                    postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
                Check("goo16crews the input patch applies", patch.Active, patch.Error);
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                GooClean.Rate = 0;
                GooEvent.Stop(false);
                yield return Teleport(GooGate);
                Puddles.Clear();
                var player = Net.LocalPlayers[0];
                yield return Until(() => !GooEvent.Live && GooEvent.Refusal(player) == null, 30f);
                Disasters.Cost.Reset();
                GooSlow.Reset();
                if (!GooEvent.Summon(player, GooSize.Normal, 4321u)) { Check("goo16crews leak", false, GooEvent.LastRefusal); yield break; }
                var tail = new Outcome();
                yield return Goo16Ready(tail);
                yield return Wait(25f);
                Check("goo16crews leak", tail.Ok && GooCover.Rules != null, $"tail {tail.Ok}, phase {GooEvent.Phase}, {GooCover.Since:F0} s since the blow");

                Goo16Time("C1");
                // ---- C1: at the plant
                var enough = new Outcome();
                yield return Until(() => Goo16Near(GooGate, 210f) >= 8 && GooSites.Standing.Count(c => c.Laid) >= 2, 90f, enough);
                Goo16Log("plant");
                var near = GooSites.Standing.Where(c => c.Patches.Count > 0).OrderBy(c => (c.Point - GooGate).sqrMagnitude).ToList();
                int water = GooSites.Standing.Count(c => c.Laid && c.Hose && GooSites.Ours(c.Hose.gameObject));
                int hands = GooCrew.Workers.Count(x => x.Site != null && Goo16Flat(x.Site.Point, GooGate) <= 210f);
                Check("goo16crews C1 crews at work round the plant", Goo16Near(GooGate, 210f) >= 8 && hands >= 20 && water >= 2 && GooSites.MadeInView == 0,
                      $"{Goo16Near(GooGate, 210f)} sites and {hands} workers within 210 m, {water} streaming, {GooSites.MadeInView} made in view; {GooSites.Report()}");
                var working = GooCrew.Workers.Where(x => x.Site != null && x.Object && x.State == GooCrew.State.Work && (x.Patch != null || x.Target != null))
                    .OrderBy(x => (x.Site.Point - GooGate).sqrMagnitude).FirstOrDefault();
                if (working != null || near.Count > 0)
                {
                    var point = working == null ? near[0].Patches[0].At : working.Patch != null ? working.Patch.At : working.Target.Place.Point;
                    var away = Goo23Flat(GooGate - point).normalized;
                    var eye = GooEye(point + away * 8f + Vector3.up * 3f, null, point + Vector3.up);
                    Info($"DATA goo16crews crew-plant: a worker at work there {working != null}");
                    yield return GtShot("crew-plant", eye, point + Vector3.up * 0.8f);
                    Goo16Log("crew-plant");
                }
                var hosed = GooSites.Standing.Where(c => c.Laid).OrderBy(c => (c.Point - GooGate).sqrMagnitude).FirstOrDefault();
                if (hosed != null)
                {
                    var along = Quaternion.Euler(0f, hosed.Aim, 0f) * Vector3.forward;
                    var mid = hosed.Nozzle + along * 1.5f;
                    var eye = GooEye(mid + Vector3.Cross(Vector3.up, along) * 9f + Vector3.up * 3f, null, mid);
                    yield return GtShot("crew-plant-hose", eye, mid);
                    Info($"DATA goo16crews crew-plant-hose: nozzle {hosed.Nozzle}, aim {hosed.Aim:F0}, engine {(hosed.Truck != null ? hosed.Truck.Post.ToString() : "none")}");
                }
                else Info("DATA goo16crews picture crew-plant-hose skipped: no laid hose");
                Unpin();

                Goo16Time("C2");
                // ---- C2: a patch shrinks
                yield return Goo16Shrink(player);
                var shrunk = _goo16Camp;

                Goo16Time("C3");
                // ---- C3: the city
                yield return Teleport(City);
                yield return Wait(30f);
                Goo16Log("city");
                Check("goo16crews C3 crews at work in the city", Goo16Near(City, 210f) >= 5 && GooSites.MadeInView == 0,
                      $"{Goo16Near(City, 210f)} sites within 210 m, {GooSites.MadeInView} made in view");
                var there = GooSites.Standing.Where(c => c.Patches.Count > 0).OrderBy(c => (c.Point - City).sqrMagnitude).FirstOrDefault();
                if (there != null)
                {
                    var point = there.Patches[0].At;
                    var eye = GooEye(point + Goo23Flat(City - point).normalized * 14f + Vector3.up * 5f, null, point + Vector3.up);
                    yield return GtShot("crew-city", eye, point + Vector3.up * 0.8f);
                    Unpin();
                }

                Goo16Time("C4");
                // ---- C4: from the air
                var forecourt = new Vector3(-736f, 70.7f, -152f);
                yield return Teleport(GooGate);
                yield return Wait(30f);
                int atPlant = Goo16Near(forecourt, 210f);
                yield return Goo16Air("crew-air-plant", forecourt);
                var centre = OnGround(City);
                yield return Teleport(City);
                yield return Wait(30f);
                int atCity = Goo16Near(centre, 210f);
                yield return Goo16Air("crew-air-city", centre);
                Check("goo16crews C4 more crews round the plant than in the city", atPlant > atCity, $"{atPlant} within 210 m of the plant, {atCity} of the city point");

                Goo16Time("C16 and C5");
                // ---- C5 and C6: walking the street
                yield return Goo16Walk();
                yield return Goo16EngineShot();
                Goo16Time("C15");
                yield return Goo16Spots();
                Goo16Time("C7");
                // ---- C7: far and back
                if (shrunk != null) yield return Goo16FarAndBack(shrunk);
                else Check("goo16crews C7 far and back", false, "no site from C2");

                Goo16Time("C8");
                // ---- C8: a crew's hose taken
                yield return Goo16Grab();

                Check("goo16crews the sites did not stop", !lines.Any(l => l.Contains("without crew sites") || l.Contains("has no stream") || l.Contains("without the plant's")
                                                                   || l.Contains("stays") && l.Contains("askew")));
                Check("goo16crews no exception from the mod or the test", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
                Goo16Time("the end");
            }
            finally
            {
                stop();
                GooClean.Rate = rate;
                foreach (var keys in ClimbKeys.Values) { keys.Stick = 0; keys.Grab = keys.OneHand = false; }
                patch?.Harmony.UnpatchSelf();
                GooEvent.Stop(false);
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }


        private IEnumerator Goo16bSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goo16b the weathers and the looks are there", w != null && looks.Ok);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            _goo16Part = "goo16b";
            _goo16Began = Time.time;
            Info("DATA goo16b start");
            double rate = GooClean.Rate;
            _goo16Parked = _goo16Askew = _goo16Nozzles = _goo16Off = 0;
            _goo16Farthest = 0f;
            _goo16Engines.Clear();
            int edges = RoadSpot.Edges;
            PatchGroup patch = null;
            HookLog(null);
            var lines = GooHear(out var stop);
            try
            {
                patch = ModPatches.Group(this, "test goo16b keys " + (++_groups), g => g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"),
                    postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
                Check("goo16b the input patch applies", patch.Active, patch.Error);
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                GooClean.Rate = 0;
                GooEvent.Stop(false);
                yield return Teleport(GooGate);
                Puddles.Clear();
                var player = Net.LocalPlayers[0];
                yield return Until(() => !GooEvent.Live && GooEvent.Refusal(player) == null, 30f);
                Disasters.Cost.Reset();
                GooSlow.Reset();
                if (!GooEvent.Summon(player, GooSize.Normal, 4321u)) { Check("goo16b leak", false, GooEvent.LastRefusal); yield break; }
                var tail = new Outcome();
                yield return Until(() => GooEvent.Live && GooEvent.Phase >= GooPhase.Tail, 360f, tail);
                yield return Wait(25f);
                Check("goo16b leak", tail.Ok && GooCover.Rules != null, $"tail {tail.Ok}, phase {GooEvent.Phase}, {GooCover.Since:F0} s since the blow");

                Goo16Time("C13");
                yield return Goo16Idle();
                Goo16Time("C14");
                yield return Goo16Wiped();
                Goo16Time("C23");
                yield return Goo16Taken();
                Goo16Time("C25");
                yield return Goo16Manned();
                Goo16Time("C24");
                yield return Goo16Sprayed("its site's goo wiped", true);
                yield return Goo16Sprayed("goo left at its site", false);
                Goo16Time("C10 and C9");
                int askew = lines.Count(l => l.Contains("degrees askew")), tilted = lines.Count(l => l.Contains("parked and now"));
                Check("goo16crews C10 engines stand level", _goo16Parked > 0 && _goo16Askew == 0 && askew == 0 && tilted == 0,
                      $"{_goo16Parked} looks at a parked plant or site engine (also once left by its site), {_goo16Askew} of them over 5 degrees or " +
                      $"over 0.6 m off its spot's height, {askew} log lines of one askew, {tilted} of one tilted after parking; " +
                      $"{_goo16Engines.Sum(t => t.Righted)} engines put back, {GooTrucks.TakenAway} taken away, {RoadSpot.Edges - edges} spots refused by edge, " +
                      $"{lines.Count(l => l.Contains("was driven away"))} driven away");

                int stuck = lines.Count(l => l.Contains("nozzle worker stuck") && !Goo16AtPlant(l));
                Check("goo16crews C12 the nozzle worker stays by the nozzle",
                      _goo16Nozzles > 0 && _goo16Off * 6 <= _goo16Nozzles && _goo16Farthest <= 4f && stuck == 0,
                      $"{_goo16Off} of {_goo16Nozzles} looks over 1.5 m, the farthest {_goo16Farthest:F1} m, {stuck} stuck lines away from the plant");

                // ---- C9: the end
                Info($"DATA goo16crews before the end: {GooSites.Report()}");
                var goo = Disasters.Cost.Of(Disasters.Cost.Slot.Goo);
                Info($"DATA goo16crews cost: goo mean {goo.Ms / Math.Max(1, goo.Calls):F3} ms, worst {Disasters.Cost.WorstOf(Disasters.Cost.Slot.Goo):F2} ms; " +
                     $"sites worst tick {GooSites.WorstMs:F2} ms, with a spawn {GooSites.WorstSpawnMs:F2} ms, {GooSites.Made} made; slowest: {GooSites.Slowest}");
                Info($"DATA goo16crews {GooSlow.Report()}");
                Info($"DATA goo16crews {GooCover.Report()}");
                Info($"DATA goo16crews ticks: first {GooSites.FirstMs:F2} ms, {GooSites.Over03} of {GooSites.Ticks} over 0.3 ms, {GooSites.Over1} over 1 ms, " +
                     $"worst {GooSites.WorstMs:F2} ms");
                double mean = GooSites.TickSum / Math.Max(1, GooSites.Ticks), crew = GooCrew.MsSum / Math.Max(1, GooCrew.Frames);
                Timed("goo16crews C11 the sites' and the workers' cost",
                      GooSites.Over1 <= 8 && GooSites.FirstMs < 3 && mean < 0.35 && crew < 0.6 && GooCrew.MsWorst < 2 && GooCrew.TakeWorst < 1
                      && !lines.Any(l => l.Contains("without crew sites")),
                      $"{GooSites.Over1} of {GooSites.Ticks} ticks over 1 ms, the first {GooSites.FirstMs:F2} ms, mean {mean:F3}; {GooCrew.Cost()}");
                Goo16Made(lines);
                int inView = GooSites.MadeInView;
                Engine.StopAll();
                yield return Wait(1f);
                yield return Teleport(GooMuseum);
                yield return Wait(2f);
                var gone = new Outcome();
                yield return Until(() => !GooTrucks.Trucks.Any(t => t.Object && t.Site != null), 20f, gone);
                foreach (var t in GooTrucks.Trucks.Where(t => t.Object && t.Site != null))
                {
                    var at = t.Object.transform.position;
                    Info($"DATA goo16crews engine at {at}: {Vector3.Distance(at, Character().GetPlayerPosition()):F0} m from the player, used {GooTrucks.Used(t)}, " +
                         $"unseen {GooSites.Unseen(at)}, seen by bounds {Spawned.Seen(t.Object)}");
                }
                int engines = GooTrucks.Trucks.Count(t => t.Object && t.Site != null), left = GooCrew.Workers.Count(x => x.Site != null);
                int handles = UnityEngine.Object.FindObjectsOfType<GameObject>().Count(g => g.name == "Disasters goo park handle");
                Check("goo16crews C9 nothing of the sites is left", engines == 0 && left == 0 && inView == 0 && handles == 0 && GooCrew.Spares == 0,
                      $"{engines} site engines, {left} site workers, {GooCrew.Spares} spare copies, {GooTrucks.Count} trucks and {GooCrew.Count} workers in all, {inView} sites made in view, " +
                      $"{handles} park handles");
                Check("goo16crews the sites did not stop", !lines.Any(l => l.Contains("without crew sites") || l.Contains("has no stream") || l.Contains("without the plant's")
                                                                   || l.Contains("stays") && l.Contains("askew")));
                Check("goo16crews no exception from the mod or the test", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
                Goo16Time("the end");
            }
            finally
            {
                stop();
                GooClean.Rate = rate;
                foreach (var keys in ClimbKeys.Values) { keys.Stick = 0; keys.Grab = keys.OneHand = false; }
                patch?.Harmony.UnpatchSelf();
                GooEvent.Stop(false);
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }

        // The part running, and since when: how long each check took shows the next overrun.
        private string _goo16Part;
        private float _goo16Began;

        private void Goo16Time(string at) => Info($"DATA {_goo16Part} at {at}: {Time.time - _goo16Began:F0} s");

        private GooSites.Camp _goo16Camp;
        private int _goo16Parked, _goo16Askew, _goo16Nozzles, _goo16Off;
        private float _goo16Farthest;
        private readonly HashSet<GooTrucks.Made> _goo16Engines = new HashSet<GooTrucks.Made>();

        // A log line's site lies at the plant.
        private static bool Goo16AtPlant(string line)
        {
            int from = line.IndexOf("goo site at (", StringComparison.Ordinal);
            if (from < 0) return false;
            var parts = line.Substring(from + 13).Split(',', ')');
            return parts.Length > 2 && float.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)
                   && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var z)
                   && Goo16Flat(new Vector3(x, 0f, z), GooGate) <= 210f;
        }
        private List<(Vector3 At, float R)> _goo16Clean = new List<(Vector3, float)>();

        private static float Goo16Flat(Vector3 a, Vector3 b) => Goo23Flat(a - b).magnitude;

        private static int Goo16Near(Vector3 at, float within) => GooSites.Standing.Count(c => Goo16Flat(c.Point, at) <= within);

        private void Goo16Log(string what)
        {
            Info($"DATA goo16crews {what}: {GooSites.Report()}; trucks {GooTrucks.Count}, workers {GooCrew.Count} ({GooCrew.Counts()})");
            foreach (var c in GooSites.Standing)
                Info($"DATA goo16crews {what} site kind {c.Kind} at {c.Point}, {c.Patches.Count(p => !p.Clean)} of {c.Patches.Count} patches, " +
                     $"first {(c.Patches.Count > 0 ? GooPool.CoverLeft(c.Patches[0].At, c.Patches[0].R) : 0f):F2} left, " +
                     $"{GooCrew.Workers.Count(x => x.Site == c)} workers, engine {(c.Truck != null ? $"{Goo16Flat(c.Truck.Post, c.Point):F0} m off" : "none")}, " +
                     $"stream {c.Laid}, finished {c.Finished}; workers: {GooCrew.Debug(c)}");
            bool counted = what == "plant" || what == "city" || what == "walk 300 m" || what.StartsWith("idle");
            foreach (var w in GooCrew.Workers)
            {
                if (w.Index != 0 || w.Site == null || !w.Site.Laid || !w.Object) continue;
                float off = Goo16Flat(w.Object.transform.position, w.Site.Nozzle);
                _goo16Nozzles++;
                if (off > 1.5f) _goo16Off++;
                _goo16Farthest = Mathf.Max(_goo16Farthest, off);
                Info($"DATA goo16crews {what} nozzle at {w.Site.Point}: its worker {off:F1} m off, {Time.time - w.Site.AimSince:F0} s on the patch, " +
                     $"{w.Site.HoseCleaned} patches cleaned by the hose");
            }
            foreach (var t in GooTrucks.Trucks)
            {
                if (!t.Object) continue;
                // Against the ground it was put on.
                float tilt = GooTrucks.Tilt(t);
                Info($"DATA goo16crews {what} truck at {t.Post}: {(t.Plant ? "plant" : t.Site != null ? "site" : "follower")}, tilt {tilt:F0}, " +
                     $"parked {t.Parked}, righted {t.Righted}");
                if (t.Plant || t.Site != null) _goo16Engines.Add(t);
            }
            if (!counted) return;
            foreach (var t in _goo16Engines)
            {
                if (!t.Object || !t.Parked) continue;
                _goo16Parked++;
                if (GooTrucks.Tilt(t) > 5f || Mathf.Abs(t.Object.transform.position.y - t.Post.y) > 0.6f) _goo16Askew++;
            }
        }

        // The nearest parked site engine, from its side.
        private IEnumerator Goo16EngineShot()
        {
            var here = Character().GetPlayerPosition();
            var truck = GooTrucks.Trucks.Where(t => t.Object && t.Site != null && t.Parked)
                .OrderBy(t => (t.Object.transform.position - here).sqrMagnitude).FirstOrDefault();
            if (truck == null)
            {
                Info("DATA goo16crews picture crew-engine-level skipped: no parked site engine");
                yield break;
            }
            var at = truck.Object.transform.position;
            var eye = GooEye(at + Goo23Flat(truck.Object.transform.right).normalized * 9f + Vector3.up * 2.5f, null, at + Vector3.up);
            yield return GtShot("crew-engine-level", eye, at + Vector3.up);
            Info($"DATA goo16crews crew-engine-level: engine at {at}, tilt {GooTrucks.Tilt(truck):F0}, stream {truck.Site.Laid}");
            Unpin();
        }

        // A mops site is watched for a minute from one eye.
        private IEnumerator Goo16Shrink(ModPlayer player)
        {
            List<GooSites.Camp> Ready() => GooSites.Standing.Where(c => !c.Finished && c.Patches.Count(p => !p.Clean) >= 2
                && GooCrew.Workers.Count(x => x.Site == c && x.State == GooCrew.State.Work && x.Patch != null) >= 2).ToList();
            var waited = new Outcome();
            yield return Until(() => Ready().Count > 0, 20f, waited);
            GooCrew.Patch Worked(GooSites.Camp c) => GooCrew.Workers.Where(x => x.Site == c && x.State == GooCrew.State.Work && x.Patch != null)
                .GroupBy(x => x.Patch).OrderByDescending(g => g.Count()).First().Key;
            var here = Character().GetPlayerPosition();
            _goo16Camp = Ready().OrderByDescending(c => Worked(c).R).ThenBy(c => (c.Point - here).sqrMagnitude).FirstOrDefault();
            var camp = _goo16Camp;
            if (camp == null) { Check("goo16crews C2 a patch shrinks", false, "no site with two workers at work on a patch in 20 s"); yield break; }
            var first = Worked(camp);
            var eye = GooEye(first.At + Goo23Flat(GooGate - first.At).normalized * 6f + Vector3.up * 3f, null, first.At + Vector3.up * 0.5f);
            yield return GtSpace();
            yield return Pin(eye, first.At);
            yield return Wait(0.5f);
            float left0 = GooPool.CoverLeft(first.At, first.R);
            double ledger = GooClean.Ledger.Left, sea = GooClean.Ledger.Sea;
            var on = new Dictionary<GooCrew.Worker, GooCrew.Patch>();
            int changed = 0, wipes = GooSites.Wipes;
            yield return PinnedShot("crew-shrink-0");
            float began = Time.time, next = 10f, left30 = -1f;
            while (Time.time - began < 60f)
            {
                foreach (var x in GooCrew.Workers)
                {
                    if (x.Site != camp || x.Patch == null) continue;
                    if (on.TryGetValue(x, out var was) && was != x.Patch) changed++;
                    on[x] = x.Patch;
                }
                float t = Time.time - began;
                if (left30 < 0f && t >= 30f)
                {
                    left30 = GooPool.CoverLeft(first.At, first.R);
                    // Stuck: what lies there, how high and how turned (fix-6, C2).
                    if (left30 >= left0 - 0.001f) Info($"DATA goo16crews shrink stuck at {first.At}, R {first.R:F1}: {GooPool.PiecesNear(first.At, first.R)}");
                    yield return PinnedShot("crew-shrink-30");
                }
                if (t >= next)
                {
                    next += 10f;
                    Info($"DATA goo16crews shrink at {t:F0} s: first patch {GooPool.CoverLeft(first.At, first.R):F2}, {GooSites.Wipes - wipes} wipes, {GooCrew.Counts()}; " +
                         GooCrew.Debug(camp));
                }
                yield return null;
            }
            float left60 = GooPool.CoverLeft(first.At, first.R);
            yield return PinnedShot("crew-shrink-60");
            Unpin();
            // What the sea took as its places loaded is not the crews'.
            double moved = ledger - GooClean.Ledger.Left - (GooClean.Ledger.Sea - sea);
            // C7 wants a patch that is all clean.
            var one = new Outcome();
            yield return Until(() => camp.Patches.Any(p => p.Clean), 40f, one);
            _goo16Clean = camp.Patches.Where(p => p.Clean).Select(p => (p.At, p.R)).ToList();
            Check("goo16crews C2 a patch shrinks under the mops", left60 < 0.3f && changed > 0 && Math.Abs(moved) < 1e-6,
                  $"first patch (R {first.R:F1}) {left0:F2}, {left30:F2} after 30 s, {left60:F2} after 60 s; {changed} changes of patch; {GooSites.Wipes - wipes} wipes; " +
                  $"the bar {ledger:F2} less {moved:F2} taken and {GooClean.Ledger.Sea - sea:F2} by the sea by 60 s; {_goo16Clean.Count} patches clean after {one.Seconds:F0} s more; kind {camp.Kind}, puddle by it {Puddles.Nearest(first.At, GooCrew.SiteReach) != null}");
        }

        // 160 m over a place, looking down at 55 degrees.
        private IEnumerator Goo16Air(string name, Vector3 at)
        {
            var eye = at + new Vector3(0f, 160f, -160f / Mathf.Tan(55f * Mathf.Deg2Rad));
            yield return GtSpace();
            yield return Pin(eye, at);
            var planes = GeometryUtility.CalculateFrustumPlanes(ModCameras.All[0].Camera);
            var shown = GooSites.Standing.Where(c => GeometryUtility.TestPlanesAABB(planes, new Bounds(c.Point, new Vector3(4f, 4f, 4f)))).ToList();
            Info($"DATA goo16crews {name}: {shown.Count} sites in the picture of {GooSites.Standing.Count} standing: " +
                 string.Join("; ", shown.Select(c => $"kind {c.Kind} at {c.Point}")));
            yield return PinnedShot(name);
            Unpin();
        }

        // 300 m along the street from the city point in 5 m steps, then 20 s standing.
        private IEnumerator Goo16Walk()
        {
            yield return Teleport(City);
            if (!GooFindStrip(City, 70f, out var from, out var way)) { from = OnGround(City); way = Vector3.right; }
            // A player who looks down the street before setting off.
            GooPlace(from + Vector3.up * 1.5f, GooHeading(way));
            yield return Wait(10f);
            var options = SaveGameManager.Instance.GetOptionsData();
            Info($"DATA goo16crews walk from {from} heading {GooHeading(way):F0}; the game's chunk distance option {(options != null ? options.chunkDistance.ToString("F0") : "unread")}");
            int wayBefore = GooSites.WayMade;
            var seen = new Dictionary<GooSites.Camp, (float First, float Least)>();
            // Within 80 m and in a camera's sight: in which thirds of the walk, at which step first, and whether unseen as it first stood.
            var inSight = new Dictionary<GooSites.Camp, (int Thirds, int Step, bool Hidden)>();
            int pictures = 0, crowded = 0, most = 0, mostWorkers = 0, mostEngines = 0;
            var last = from;
            var shot = new HashSet<GooSites.Camp>();
            for (int step = 0; step <= 60; step++)
            {
                var at = from + way * (5f * step);
                if (Physics.Raycast(new Vector3(at.x, 600f, at.z), Vector3.down, out var hit, 700f,
                                    Disasters.Ground.Solid & ~LayerMask.GetMask("Building"), QueryTriggerInteraction.Ignore))
                    at = hit.point;
                else at.y = last.y;
                last = at;
                GooPlace(at + Vector3.up * 1.5f, GooHeading(way));
                yield return Wait(0.8f);
                var here = Character().GetPlayerPosition();
                foreach (var c in GooSites.Standing)
                {
                    float d = Goo16Flat(c.Point, here);
                    seen[c] = seen.TryGetValue(c, out var had) ? (had.First, Mathf.Min(had.Least, d)) : (d, d);
                    bool now = GooSites.CanSee(c.Point, 80f);
                    if (!inSight.TryGetValue(c, out var sight)) sight = (0, -1, !now);
                    if (now)
                    {
                        sight.Thirds |= 1 << Math.Min(2, step / 20);
                        if (sight.Step < 0) sight.Step = step;
                    }
                    inSight[c] = sight;
                    if (GooTrucks.Trucks.Any(t => t.Object && !t.Plant && t.Site == null && Goo16Flat(t.Object.transform.position, c.Point) < 60f)) crowded++;
                }
                // A picture of each site as it is first met.
                var meets = GooSites.Standing.FirstOrDefault(c => !shot.Contains(c) && GooSites.CanSee(c.Point, 60f));
                if (meets != null && shot.Count < 6)
                {
                    shot.Add(meets);
                    GooPlace(at + Vector3.up * 1.5f, GooHeading(Goo23Flat(meets.Point - at).normalized));
                    yield return Wait(0.3f);
                    yield return Shot($"crew-walk-met-{shot.Count}");
                    Info($"DATA goo16crews crew-walk-met-{shot.Count}: site kind {meets.Kind} at {meets.Point}, {Goo16Flat(meets.Point, here):F0} m off");
                    GooPlace(at + Vector3.up * 1.5f, GooHeading(way));
                }
                most = Math.Max(most, GooSites.Standing.Count);
                mostWorkers = Math.Max(mostWorkers, GooCrew.Count);
                mostEngines = Math.Max(mostEngines, GooTrucks.Count);
                if (step > 0 && step % 15 == 0)
                {
                    yield return Shot($"crew-walk-{++pictures}");
                    Goo16Log($"walk {5 * step} m");
                }
            }
            var met = seen.Where(p => p.Value.Least <= 40f).ToList();
            foreach (var p in seen)
                Info($"DATA goo16crews walk site kind {p.Key.Kind} at {p.Key.Point}: first standing with the player {p.Value.First:F0} m off, nearest {p.Value.Least:F0} m, " +
                     $"first seen at step {inSight[p.Key].Step}, hidden as it stood {inSight[p.Key].Hidden}");
            int early = met.Count(p => p.Value.First >= 60f);
            var qualify = inSight.Where(p => p.Value.Step >= 0 && (seen[p.Key].First >= 60f || p.Value.Hidden)).ToList();
            var thirds = new int[3];
            for (int i = 0; i < 3; i++) thirds[i] = qualify.Count(p => (p.Value.Thirds & 1 << i) != 0);
            var streets = new int[3];
            for (int i = 0; i < 3; i++) streets[i] = inSight.Count(p => (p.Value.Thirds & 1 << i) != 0 && Goo16ByRoad(p.Key.Point, 15f));
            Check("goo16crews C16 crews on the street along the walk", streets.All(n => n >= 2), $"sites by a road seen per 100 m: {string.Join(", ", streets)}");
            var way5 = string.Join(", ", new[] { "unknown cover", "no goo", "taken cell", "in view", "chunk not loaded", "no ground hit", "no road" }.Select((n, i) => $"{n} {GooSites.WayRefused[i]}"));
            Check("goo16crews C5 a walker meets crews already at work",
                  thirds.All(n => n >= 3) && GooSites.MadeInView == 0 && crowded == 0,
                  $"crews seen within 80 m by 100 m of the walk: {thirds[0]}, {thirds[1]}, {thirds[2]}; DATA {seen.Count} sites stood on the way, {met.Count} came within 40 m, " +
                  $"{early} of them stood before the player was within 60 m; {GooSites.WayMade} way sites ({GooSites.WayMade - wayBefore} from the walk's start; near slot {GooSites.WayNear}, far {GooSites.WayFar}), refused: {way5}; {GooSites.MadeInView} made in view, " +
                  $"{GooSites.CameInView} engines taken back; a follower engine within 60 m of a site {crowded} times; at most {most} sites, {mostEngines} trucks, {mostWorkers} workers at once");

            // C6: standing among the goo.
            var before = GooTrucks.Trucks.Where(t => !t.Plant && t.Site == null).ToList();
            int both = 0, came = 0, cameBeside = 0;
            var counted = new HashSet<GooTrucks.Made>(before);
            float began = Time.time;
            while (Time.time - began < 20f)
            {
                var here = Character().GetPlayerPosition();
                bool site = GooTrucks.Trucks.Any(t => t.Object && t.Site != null && !t.Site.Finished && Vector3.Distance(t.Object.transform.position, here) <= TruckRules.NearFar);
                foreach (var t in GooTrucks.Trucks)
                {
                    if (!t.Object || t.Plant || t.Site != null) continue;
                    bool close = Vector3.Distance(t.Object.transform.position, here) <= TruckRules.NearFar;
                    if (close && site) both++;
                    if (counted.Add(t))
                    {
                        came++;
                        if (site) cameBeside++;
                    }
                }
                yield return Wait(0.5f);
            }
            Goo16Log("share");
            Check("goo16crews C6 a site's engine and a follower never stand side by side", both == 0 && cameBeside == 0,
                  $"cleaning {GooEvent.Cleaning}, goo near {Puddles.Nearest(Character().GetPlayerPosition(), (float)TruckRules.NearGoo) != null}; " +
                  $"{before.Count} followers before, {came} came, {cameBeside} beside a site engine, both within 50 m in {both} looks");
        }

        private IEnumerator Goo16FarAndBack(GooSites.Camp camp)
        {
            var point = camp.Point;
            long key = SiteRules.Key(camp.Def.Cx, camp.Def.Cz);
            var clean = _goo16Clean;
            bool finished = camp.Finished;
            bool allClean = camp.Patches.All(p => p.Clean);
            var way = Goo23Flat(City - point).normalized;
            yield return Teleport(point + way * 600f + Vector3.up * 10f);
            // The sites are looked at one a tick.
            var left = new Outcome();
            yield return Until(() => !GooSites.Standing.Contains(camp), 5f, left);
            bool gone = !GooSites.Standing.Contains(camp)
                        && !GooTrucks.Trucks.Any(t => t.Object && t.Site != null && Goo16Flat(t.Object.transform.position, point) < 40f);
            Goo16Log("far");
            yield return Teleport(OnGround(point + way * 100f));
            var again = new Outcome();
            yield return Until(() => GooSites.Standing.Any(c => SiteRules.Key(c.Def.Cx, c.Def.Cz) == key), 40f, again);
            float stood = Time.time;
            yield return Wait(5f);
            float after = Time.time - stood;
            var lefts = clean.Select(p => GooPool.CoverLeft(p.At, p.R)).ToList();
            Goo16Log("back");
            bool cell = GooSites.CellFinished(key);
            Check("goo16crews C7 a site goes when everyone is far and comes back cleaned",
                  gone && (again.Ok || finished || cell || allClean) && clean.Count > 0 && lefts.All(l => l <= 0f),
                  $"gone {gone}, stands again {again.Ok} (was finished {finished}, its cell {cell}, all clean as it was left {allClean}), " +
                  $"{clean.Count} cleaned patches with {string.Join(" ", lefts.Select(l => l.ToString("F2")))} left, looked at {after:F1} s after it stood again");
        }

        // A laid hose has nothing for a hand to take: a grab of it threw the player (run crews1).
        private IEnumerator Goo16Grab()
        {
            var laid = new Outcome();
            yield return Until(() => GooSites.Standing.Any(c => c.Laid), 30f, laid);
            if (!laid.Ok)
            {
                yield return Teleport(GooGate);
                yield return Until(() => GooSites.Standing.Any(c => c.Laid), 60f, laid);
            }
            var camp = GooSites.Standing.Where(c => c.Laid && c.Hose).OrderBy(c => (c.Point - Character().GetPlayerPosition()).sqrMagnitude).FirstOrDefault();
            if (camp == null) { Check("goo16crews C8 a crew's laid hose can't be taken", false, "no laid hose"); yield break; }
            var colliders = camp.Hose.GetComponentsInChildren<Collider>(true);
            int on = colliders.Count(c => c.enabled), off = camp.Untouchable.Count;
            Check("goo16crews C8 a crew's laid hose can't be taken", off > 0 && on == 0, $"{colliders.Length} colliders, {on} on, {off} turned off while laid");
        }
    }
}
#endif
