// Part "gootrucks": the power plant's green fire engines and its workers with mops (plan-goo-trucks.md section 8), about
// 3 minutes. Each step ends with one "DATA gootrucks <step> yes|no <facts>" line; pictures are judged by looking at them.
// Test only, never in the mod.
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
        private readonly HashSet<string> _gtSaid = new HashSet<string>();
        private float _gtShotAt;

        private void Gt(string step, bool yes, string facts)
        {
            _gtSaid.Add(step);
            Info($"DATA gootrucks {step} {(yes ? "yes" : "no")} {facts}");
            Check($"gootrucks {step}", yes, facts);
        }

        private IEnumerator GtStep(string step, IEnumerator run, float limit)
        {
            yield return Guard("gootrucks " + step, run, limit);
            Unpin();
            _floor = false;
            if (!_gtSaid.Contains(step)) Gt(step, false, "the step did not finish (see the log)");
        }

        private IEnumerator GooTrucksSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("gootrucks the weathers and the looks are there", w != null && looks.Ok);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            PatchGroup patch = null;
            double rate = GooClean.Rate, cap = TruckRules.TruckCap;
            _gtSaid.Clear();
            _gtShotAt = -10f;
            GooTrucks.Off = false;
            HookLog(null);
            try
            {
                patch = ModPatches.Group(this, "test gootrucks keys " + (++_groups), g => g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"),
                    postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
                Check("gootrucks the input patch applies", patch.Active, patch.Error);
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);

                // The save with nothing of the goo leak yet, twice: what changes by itself.
                var copies = new Dictionary<string, string>();
                yield return Snapshot("trucks a", copies);
                yield return Wait(8f);
                yield return Snapshot("trucks b", copies);
                yield return GtStep("T1", GtPlant(), 80f);
                // No town truck comes to the forecourt.
                TruckRules.TruckCap = 2;
                yield return GtStep("T2", GtCrew(), 70f);
                yield return GtStep("T3", GtHose(), 60f);
                yield return Guard("gootrucks release", GooRelease(), 10f);
                yield return Wait(2f);
                Info($"DATA gootrucks save c: {GooTrucks.Count} trucks, {GooCrew.Count} workers, {GooMops.Count} mops standing");
                Check("gootrucks trucks and workers stand at save c", GtTrucks(true).Count == 2 && GooCrew.Count >= 2,
                      $"{GtTrucks(true).Count} plant trucks, {GooCrew.Count} workers");
                yield return Snapshot("trucks c", copies);
                yield return GtStep("T4", GtDriven(), 90f);
                TruckRules.TruckCap = cap;
                yield return GtStep("T5", GtTown(), 100f);
                yield return GtStep("T6", GtEnd(), 40f);
                yield return Snapshot("trucks d", copies);
                yield return GtStep("T7", GtReload(copies), 420f);
                GtSaves(copies);
                Check("gootrucks no exception from the mod or the test", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                GooClean.Rate = rate;
                TruckRules.TruckCap = cap;
                Goo23UnwatchPopups();
                foreach (var keys in ClimbKeys.Values) { keys.Stick = 0; keys.Jump = keys.Grab = keys.OneHand = false; }
                _floor = false;
                _pedal?.Harmony.UnpatchSelf();
                _pedal = null;
                patch?.Harmony.UnpatchSelf();
                GooEvent.Stop(false);
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }

        // ------------------------------------------------------------------ helpers

        // Pictures start at least 3.6 s apart: one takes about 3 s.
        private IEnumerator GtSpace()
        {
            while (Time.realtimeSinceStartup - _gtShotAt < 3.6f) yield return null;
            _gtShotAt = Time.realtimeSinceStartup;
        }

        private IEnumerator GtShot(string name, Vector3 eye, Vector3 look)
        {
            yield return GtSpace();
            yield return Pin(eye, look);
            yield return Wait(0.5f);
            yield return PinnedShot(name);
        }

        private static List<GooTrucks.Made> GtTrucks(bool plant)
        {
            int count = GooTrucks.Count;
            return GooTrucks.Trucks.Take(count).Where(t => t.Plant == plant).ToList();
        }

        private static List<Transform> GtSigns(GooTrucks.Made truck) =>
            truck.Object.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Disasters goo sign").ToList();

        private static string GtLayer(Vector3 at) =>
            Physics.Raycast(at + Vector3.up * 0.3f, Vector3.down, out var hit, 4f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                ? LayerMask.LayerToName(hit.collider.gameObject.layer) : "none";

        // The meshes' size in the engine's own frame.
        private static Vector3 GtSize(GameObject engine)
        {
            Vector3 least = Vector3.one * float.MaxValue, most = Vector3.one * float.MinValue;
            foreach (var filter in engine.GetComponentsInChildren<MeshFilter>())
            {
                if (!filter.sharedMesh) continue;
                var mesh = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = mesh.center + Vector3.Scale(mesh.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                    var at = engine.transform.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    least = Vector3.Min(least, at);
                    most = Vector3.Max(most, at);
                }
            }
            return most - least;
        }

        private void GtLog(string step, GooTrucks.Made truck)
        {
            var at = truck.Object.transform.position;
            Info($"DATA gootrucks {step} {(truck.Plant ? "plant" : "town")} truck at {at} (spot {truck.Post}), heading {truck.Object.transform.eulerAngles.y:F0}, " +
                 $"size {GtSize(truck.Object)}, on layer {GtLayer(at)}, {Vector3.Distance(at, Character().GetPlayerPosition()):F1} m from the player, " +
                 $"{GtSigns(truck).Count} plates; paint ready={TruckPaint.Ready} broken={TruckPaint.Broken} async={TruckPaint.Async} " +
                 $"worst {TruckPaint.WorstMs:F2} ms, swapped {TruckPaint.Swapped}");
        }

        // ------------------------------------------------------------------ T1: at the alarm

        private IEnumerator GtPlant()
        {
            yield return Teleport(new Vector3(-736f, 74f, -161f));
            yield return Wait(8f);
            var player = Net.LocalPlayers[0];
            yield return Until(() => GooEvent.Refusal(player) == null, 20f);
            float began = Time.time;
            if (!GooEvent.Summon(player, GooSize.Small, 1234)) { Gt("T1", false, "no leak: " + GooEvent.LastRefusal); yield break; }
            yield return Until(() => GtTrucks(true).Count == 2, 10f);
            float took = Time.time - began;
            yield return Until(() => TruckPaint.Ready || TruckPaint.Broken, 5f);
            yield return Wait(0.5f);
            var trucks = GtTrucks(true);
            foreach (var truck in trucks) GtLog("T1", truck);
            if (trucks.Count < 2) { Gt("T1", false, $"{trucks.Count} trucks after {took:F1} s, paint broken={TruckPaint.Broken}"); yield break; }
            var types = trucks[0].Object.GetComponentsInChildren<Component>(true).Where(c => c).Select(c => c.GetType().Name).Distinct().ToList();
            Info($"DATA gootrucks T1 components under an engine: {string.Join(", ", types)}");

            var middle = (trucks[0].Object.transform.position + trucks[1].Object.transform.position) / 2f;
            var up = Vector3.up * 3.5f;
            var eye = GooEye(middle + new Vector3(12f, 6f, 22f), null, trucks[0].Object.transform.position + up, trucks[1].Object.transform.position + up);
            yield return GtShot("trucks-plant", eye, middle + Vector3.up * 2f);
            var signs = GtSigns(trucks[0]);
            if (signs.Count > 0)
            {
                var sign = signs[0];
                eye = GooEye(sign.position + sign.forward * 7f + Vector3.up * 0.5f, trucks[0].Object.transform, sign.position + sign.forward * 0.2f);
                yield return GtShot("truck-side", eye, sign.position);
            }
            var engine = trucks[0].Object.transform;
            eye = GooEye(engine.position - engine.forward * 9f + engine.right * 5f + Vector3.up * 3f, engine, engine.position + Vector3.up * 1.5f);
            yield return GtShot("truck-back", eye, engine.position + Vector3.up * 1.5f);
            Unpin();

            bool placed = trucks.All(t => Vector3.Distance(t.Post, Character().GetPlayerPosition()) >= 12f
                && !(t.Post.x >= -773f && t.Post.x <= -713f && t.Post.z >= -284f && t.Post.z <= -166f));
            Gt("T1", took <= 5f && placed && TruckPaint.Swapped >= 10 && trucks.All(t => GtSigns(t).Count == 2)
                     && !types.Any(t => t.StartsWith("UnlockWhen")),
               $"2 trucks after {took:F1} s, placed {placed}, swapped {TruckPaint.Swapped}, plates {string.Join(",", trucks.Select(t => GtSigns(t).Count))}, " +
               $"paint worst {TruckPaint.WorstMs:F2} ms (only a number under load), async {TruckPaint.Async}");
        }

        // ------------------------------------------------------------------ T2: the workers

        // Something that is not ground, road or building stands there: a bus, a car, a thing.
        private static bool GtCrowded(Vector3 at, float radius) =>
            Physics.CheckSphere(at, radius, Physics.DefaultRaycastLayers & ~Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);

        private static bool GtForecourt(Vector3 from, float far, float turn, out RaycastHit hit)
        {
            for (int i = 0; i < 24; i++)
            {
                var at = from + Quaternion.Euler(0f, turn + i * 15f, 0f) * Vector3.forward * far;
                if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out hit, 6f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                    && hit.normal.y > 0.95f && !(at.x >= -773f && at.x <= -713f && at.z >= -284f && at.z <= -166f)
                    && !GtCrowded(hit.point + Vector3.up * 1.2f, 3f)) return true;
            }
            hit = default;
            return false;
        }

        private IEnumerator GtCrew()
        {
            var trucks = GtTrucks(true);
            if (trucks.Count == 0) { Gt("T2", false, "no plant trucks"); yield break; }
            // T1 says how many came; the workers are looked at with one as well.
            yield return Until(() => GooCrew.Count >= 2 * trucks.Count, 4f);
            int workers = GooCrew.Count;
            bool template = GooCrew.Template;
            Info($"DATA gootrucks T2 {GooCrew.Debug()}");
            GooEvent.Plug();
            var post = trucks[0].Post;
            var away = trucks.Count > 1 ? post - trucks[1].Post : trucks[0].Side;
            float turn = GooHeading(away.sqrMagnitude > 0.1f ? away : Vector3.forward);
            var puddles = new List<Puddle>();
            foreach (var (far, from) in new[] { (10f, turn + 60f), (16f, turn - 60f), (40f, turn) })
                puddles.Add(GtForecourt(post, far, from, out var on) ? GooEvent.TestPuddle(on.point, on.normal, Vector3.forward, 1.2f) : null);
            if (puddles.Any(p => p == null)) { Gt("T2", false, $"puddles laid: {puddles.Count(p => p != null)} of 3"); yield break; }
            GooClean.Rate = 8;

            var near = puddles[0].Place.Point;
            var eye = Vector3.zero;
            for (int i = 0; i < 12; i++)
            {
                eye = GooEye(near + Quaternion.Euler(0f, turn + 150f + i * 30f, 0f) * Vector3.forward * 6f + Vector3.up * 2.5f, null, near + Vector3.up * 0.6f);
                if (!GtCrowded(eye, 1f)) break;
            }
            yield return GtSpace();
            yield return Pin(eye, near + Vector3.up * 0.5f);
            var animator = GooCrew.Workers.Count > 0 ? GooCrew.Workers[0].Object.GetComponentInChildren<Animator>() : null;
            float animated = animator ? animator.GetCurrentAnimatorStateInfo(0).normalizedTime : -1f;
            int exceptions = _allExceptions + _exceptions.Count;
            var last = GooCrew.Workers.Select(x => x.Object.transform.position).ToList();
            float began = Time.time, next = 0f, moved = 0f, first = -1f, mopped = 0f, idle = 0f, at = 0f;
            Puddle worked = null;
            int picture = 0;
            while (Time.time - began < 20f)
            {
                float t = Time.time - began;
                if (picture < 3 && t >= 6f + 4f * picture)
                {
                    _gtShotAt = Time.realtimeSinceStartup;
                    StartCoroutine(PinnedShot($"crew-{++picture}"));
                }
                if (worked == null && GooCrew.Working() != null)
                {
                    worked = GooCrew.Working();
                    first = t;
                    mopped = (float)worked.Amount;
                    idle = (float)puddles[2].Amount;
                }
                // Four seconds after the first mopping.
                if (worked != null && at == 0f && t >= first + 4f)
                {
                    at = t;
                    mopped -= (float)worked.Amount;
                    idle -= (float)puddles[2].Amount;
                }
                if (t >= next)
                {
                    next += 1f;
                    Info($"DATA gootrucks T2 at {t:F0} s: amounts {string.Join(" ", puddles.Select(p => p.Amount.ToString("F2")))}; {GooCrew.Debug()}");
                    var now = GooCrew.Workers.Select(x => x.Object.transform.position).ToList();
                    for (int i = 0; i < Math.Min(now.Count, last.Count); i++) moved = Mathf.Max(moved, Vector3.Distance(now[i], last[i]));
                    last = now;
                }
                yield return null;
            }
            bool runs = animator && animator.GetCurrentAnimatorStateInfo(0).normalizedTime != animated;
            bool quiet = _allExceptions + _exceptions.Count == exceptions;
            Gt("T2", template && workers >= 2 * trucks.Count && first >= 0f && first <= 12f && at > 0f && mopped > 0.02f && idle < 0.01f && moved > 1f && runs && quiet,
               $"template {template}, {workers} workers, mopping after {first:F1} s, then the mopped puddle lost {mopped:F2} and the far one {idle:F2}, " +
               $"most moved in a second {moved:F1} m, animator runs {runs}, no new error {quiet}");
        }

        // ------------------------------------------------------------------ T3: a hose

        private IEnumerator GtHose()
        {
            var trucks = GtTrucks(true);
            var hosed = trucks.LastOrDefault();
            var hose = hosed != null ? hosed.Object.GetComponentsInChildren<FireTruckHose>().FirstOrDefault() : null;
            if (!hose) { Gt("T3", false, "no plant truck with a hose"); yield break; }
            GooClean.Rate = 1;
            var player = Net.LocalPlayers[0];
            if (!GooEvent.Live)
            {
                if (!GooEvent.Summon(player, GooSize.Small, 1234)) { Gt("T3", false, "no leak"); yield break; }
                GooEvent.Plug();
            }
            var out_ = Vector3.ProjectOnPlane(hose.transform.position - hosed.Object.transform.position, Vector3.up).normalized;
            Character().GetRagdollController().Wakeup(true);
            GooPlace(GooHit(hose.transform.position + out_ * 1.5f) + Vector3.up * 0.5f, GooHeading(out_));
            yield return Wait(3f);
            Character().GetPlayerBody().GetLeftHand().ForceGrab(hose.gameObject, null, true);
            _gooHose = hose;
            _gooHolding = true;
            var keys = KeysOf(0);
            keys.OneHand = keys.Grab = true;
            yield return Wait(1.5f);
            var spray = hose.IsPlayersGrabbing() ? GooSpray(hose, "waterParticleSystem") : null;
            if (!spray) { Gt("T3", false, $"held {hose.IsPlayersGrabbing()}, no spray"); yield break; }
            var nozzle = spray.transform.position;
            var flat = Vector3.ProjectOnPlane(spray.transform.forward, Vector3.up).normalized;
            if (!Physics.Raycast(nozzle + flat * 2f + Vector3.up, Vector3.down, out var below, 10f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
            {
                Gt("T3", false, $"no ground 2 m along the nozzle at {nozzle}");
                yield break;
            }
            var eye = GooEye(below.point + Vector3.Cross(Vector3.up, flat) * 4f + Vector3.up * 2.2f, hosed.Object.transform, below.point + Vector3.up * 0.3f);
            yield return GtSpace();
            yield return Pin(eye, Vector3.Lerp(nozzle, below.point, 0.6f));
            var p = GooEvent.TestPuddle(below.point, below.normal, flat, 1.2f);
            if (p == null) { Gt("T3", false, "no puddle there"); yield break; }
            double credit = GooClean.Ledger.Share(player.NetworkId);
            _goo23Popped = _goo23Popups = 0;
            Goo23WatchPopups();
            float began = Time.time, gone = -1f;
            bool shot = false;
            while (Time.time - began < 6f && (gone < 0f || !shot))
            {
                if (!shot && Time.time - began >= 1f)
                {
                    shot = true;
                    _gtShotAt = Time.realtimeSinceStartup;
                    StartCoroutine(PinnedShot("truck-hose"));
                }
                if (gone < 0f && (p.Gone || p.Amount <= 0)) gone = Time.time - began;
                yield return null;
            }
            yield return Wait(3f);
            credit = GooClean.Ledger.Share(player.NetworkId) - credit;
            bool flashed = _goo23Popups > 0;
            Goo23UnwatchPopups();
            Gt("T3", gone >= 1.5f && gone <= 2.5f && credit > 0.5 && flashed, $"gone after {gone:F1} s, credited {credit:F2}, popup flashed {flashed}");
        }

        // ------------------------------------------------------------------ T4: driven, then left

        private IEnumerator GtDriven()
        {
            var trucks = GtTrucks(true);
            if (trucks.Count == 0) { Gt("T4", false, "no plant trucks"); yield break; }
            int plant = trucks.Count;
            var truck = trucks[0];
            var engine = truck.Object.transform;
            Character().GetRagdollController().Wakeup(true);
            GooPlace(engine.position + engine.right * 3f + Vector3.up * 1.5f, GooHeading(engine.forward));
            yield return Wait(2f);
            truck.Vehicle.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            var seated = new Outcome();
            yield return Until(() => Presser.IsSeated == true, 10f, seated);
            if (!seated.Ok) { Gt("T4", false, "the player does not sit in the truck"); yield break; }
            _pedal = ModPatches.Group(this, "test gootrucks pedal " + (++_groups), g => g.Patch(
                g.Method(typeof(PlayerVehicleRoadMovement), "SimulateVehicleInput", typeof(VehicleRoadInput)),
                prefix: new HarmonyMethod(typeof(SelfTest), nameof(Pedal))));
            Check("gootrucks the drive patch applies", _pedal.Active, _pedal.Error);
            var from = engine.position;
            string blocked = GtAhead(engine);
            _wheel = 0f;
            _floor = true;
            var body = engine.GetComponentInChildren<Rigidbody>();
            float began = Time.time, next = 1f;
            while (Time.time - began < 8f && engine && Vector3.Distance(engine.position, from) < 15f)
            {
                if (Time.time - began >= next)
                {
                    next += 1f;
                    Info($"DATA gootrucks T4 at {Time.time - began:F0} s: speed {(body ? body.velocity.magnitude : -1f):F1} m/s, place {engine.position}");
                }
                yield return null;
            }
            _floor = false;
            _pedal.Harmony.UnpatchSelf();
            _pedal = null;
            float driven = engine ? Vector3.Distance(engine.position, from) : -1f;
            GooClean.Rate = 2000;
            yield return Until(() => !GooEvent.Live, 20f);
            bool clean = !GooEvent.Live;
            GooClean.Rate = 1;
            int had = GooCrew.Count;
            yield return Wait(6f);
            bool kept = GtTrucks(true).Count == plant && GooCrew.Count > 0 && Presser.IsSeated == true;
            Info($"DATA gootrucks T4 seated after all clean: {GooTrucks.Count} trucks, {GooCrew.Count} of {had} workers");
            truck.Vehicle.GetActionEnterExitInteract().RequestExit(LocalPc(0));
            yield return Wait(2f);
            yield return Teleport(new Vector3(-40f, 40f, -227f));
            float left = Time.time;
            yield return Until(() => GooTrucks.Count == 0 && GooCrew.Count == 0, 8f);
            Gt("T4", clean && driven >= 5f && kept && GooTrucks.Count == 0 && GooCrew.Count == 0 && TruckPaint.Green && GooCrew.Template,
               $"{blocked}driven {driven:F0} m, all clean {clean}, kept while seated {kept}; away: {GooTrucks.Count} trucks, {GooCrew.Count} workers after " +
               $"{Time.time - left:F1} s, paint kept {(bool)TruckPaint.Green}, template kept {(bool)GooCrew.Template}");
        }

        // What stands in the truck's way, logged; "" for nothing within 20 m.
        private string GtAhead(Transform engine)
        {
            var hits = Physics.SphereCastAll(engine.position + Vector3.up * 1.5f, 1.5f, engine.forward, 25f, Physics.DefaultRaycastLayers,
                                             QueryTriggerInteraction.Ignore);
            // Distance 0: what the sphere starts in, the ground it sits on among them.
            var first = hits.Where(h => h.distance > 0f && !h.collider.transform.IsChildOf(engine)).OrderBy(h => h.distance).FirstOrDefault();
            if (!first.collider) { Info("DATA gootrucks T4 nothing within 25 m ahead"); return ""; }
            Info($"DATA gootrucks T4 ahead: {first.collider.name}, layer {LayerMask.LayerToName(first.collider.gameObject.layer)}, {first.distance:F1} m");
            return first.distance <= 20f ? $"lane blocked by {first.collider.name}; " : "";
        }

        // ------------------------------------------------------------------ T5: in town

        private IEnumerator GtTown()
        {
            yield return GooGroundReady();
            var g = _gooGround;
            GooPlace(g.Road + Vector3.up * 1.2f, GooHeading(g.Way));
            yield return Wait(3f);
            var player = Net.LocalPlayers[0];
            if (GooEvent.Live) Engine.StopAll();
            yield return Until(() => GooEvent.Refusal(player) == null, 20f);
            int headlines = GooTrucks.Headlines;
            GooClean.Rate = 0;
            if (!GooEvent.Summon(player, GooSize.Small, 1234)) { Gt("T5", false, "no leak: " + GooEvent.LastRefusal); yield break; }
            GooEvent.Plug();
            int laid = 0;
            foreach (float along in new[] { 15f, 22f, 30f })
                if (GooDown(g.Road + g.Way * along + Vector3.up * 4f, out var on) && GooEvent.TestPuddle(on.point, on.normal, g.Way, 1.2f) != null) laid++;
            yield return Until(() => GtTrucks(false).Count == 2, 15f);
            yield return Until(() => TruckPaint.Ready, 5f);
            yield return Wait(3f);
            var trucks = GtTrucks(false);
            foreach (var truck in trucks) GtLog("T5", truck);
            Info($"DATA gootrucks T5 {GooCrew.Debug()}");
            if (trucks.Count < 2) { Gt("T5", false, $"{trucks.Count} trucks in town, {laid} puddles"); yield break; }

            var here = Character().GetPlayerPosition();
            bool road = trucks.All(t => GtLayer(t.Post) == "Road" || GtLayer(t.Post) == "World");
            Info($"DATA gootrucks T5 spots on {string.Join(", ", trucks.Select(t => GtLayer(t.Post)))}");
            bool apart = Vector3.Distance(trucks[0].Post, trucks[1].Post) >= 11f;
            bool clear = trucks.All(t => Vector3.Distance(t.Post, here) >= 12f
                && Puddles.List.All(p => Vector3.Distance(p.Place.Point, t.Post) >= p.Body + 3));
            var mops = trucks.Select(t => GooMops.Mops.Count(m => m.Object && Vector3.Distance(m.Object.transform.position, t.Post) <= 9f)).ToList();
            int workers = trucks.Sum(t => GooCrew.Workers.Count(x => x.Truck == t));

            // The station's own engine, if one stands about.
            var station = Object.FindObjectsOfType<PlayerVehicle>()
                .Where(v => v.name.Contains("FireTruck") && GooTrucks.Trucks.All(t => t.Object != v.gameObject))
                .OrderBy(v => (v.transform.position - here).sqrMagnitude).FirstOrDefault();
            bool red = !station || station.GetComponentsInChildren<MeshRenderer>(true).All(r => r.sharedMaterials.All(m => m != TruckPaint.Green));
            Info($"DATA gootrucks T5 station engine {(station ? station.transform.position.ToString() : "none")}, untouched {red}");

            var ordered = trucks.OrderBy(t => (t.Post - here).sqrMagnitude).ToList();
            var a = ordered[0].Object.transform.position;
            var b = ordered[1].Object.transform.position;
            var up = Vector3.up * 3.5f;
            bool both = Vector3.Distance(a, b) <= 35f;
            var look = both ? (a + b) / 2f + Vector3.up : a + Vector3.up * 1.5f;
            var side = Vector3.Cross(Vector3.up, both ? (b - a).normalized : g.Way).normalized;
            var wanted = look + side * (both ? Mathf.Max(14f, Vector3.Distance(a, b)) : 11f) + Vector3.up * 5f;
            var eye = both ? GooEye(wanted, null, a + up, b + up) : GooEye(wanted, ordered[0].Object.transform, a + up);
            yield return GtShot("trucks-town", eye, look);
            yield return SetTimeAndWait(NightTime);
            yield return GtShot("truck-town-night", eye, look);
            Unpin();
            yield return SetTimeAndWait(DayTime);

            Gt("T5", road && apart && clear && mops.All(n => n >= 3) && workers >= 4 && GooTrucks.Headlines - headlines == 1 && red,
               $"on road {road}, apart {apart}, clear of player and goo {clear}, mops {string.Join(",", mops)}, workers {workers}, " +
               $"headlines {GooTrucks.Headlines - headlines}, station's engine untouched {red}");
        }

        // ------------------------------------------------------------------ T6: the end

        private IEnumerator GtEnd()
        {
            Engine.StopAll();
            yield return Teleport(GooMuseum);
            GooPlace(GooMuseum + Vector3.up * 1.2f, 0f);
            yield return Until(() => GooTrucks.Count == 0 && GooCrew.Count == 0 && GooMops.Count == 0, 8f);
            // What was destroyed goes at the end of the frame.
            yield return Wait(1f);
            int objects = Object.FindObjectsOfType<GameObject>().Count(o => o.name == "Disasters goo sign" || o.name == "Disasters goo worker");
            Gt("T6", GooTrucks.Count == 0 && GooCrew.Count == 0 && GooMops.Count == 0 && objects == 0,
               $"{GooTrucks.Count} trucks, {GooCrew.Count} workers, {GooMops.Count} mops, {objects} plates and worker objects");
        }

        // ------------------------------------------------------------------ T7: saved, quit and loaded with trucks standing

        private IEnumerator GtReload(Dictionary<string, string> copies)
        {
            yield return Teleport(new Vector3(-736f, 74f, -161f));
            yield return Wait(8f);
            var player = Net.LocalPlayers[0];
            yield return Until(() => GooEvent.Refusal(player) == null, 20f);
            GooClean.Rate = 0;
            if (!GooEvent.Summon(player, GooSize.Small, 1234)) { Gt("T7", false, "no leak: " + GooEvent.LastRefusal); yield break; }
            yield return Until(() => GtTrucks(true).Count == 2, 15f);
            // Shut off and two puddles laid in one frame: the clean-up, with its town trucks and mops.
            GooEvent.Plug();
            int laid = 0;
            var near = GtTrucks(true).FirstOrDefault();
            var from = near != null ? near.Post : Character().GetPlayerPosition();
            foreach (var (far, turn) in new[] { (12f, 0f), (18f, 180f) })
                if (GtForecourt(from, far, turn, out var on) && GooEvent.TestPuddle(on.point, on.normal, Vector3.forward, 1.2f) != null) laid++;
            yield return Until(() => GtTrucks(false).Count == 2 && GooMops.Count > 0 && GooCrew.Count > 0, 20f);
            yield return Wait(5f);
            var trucks = GooTrucks.Trucks.Take(GooTrucks.Count).Select(t => t.Object.transform.position).ToList();
            var mops = GooMops.Mops.Where(m => m.Object).Select(m => (m.Object.name, At: m.Object.transform.position)).ToList();
            int plant = GtTrucks(true).Count, workers = GooCrew.Count;
            Info($"DATA gootrucks T7 standing: {plant} plant and {trucks.Count - plant} town trucks, {workers} workers, {mops.Count} mops, {laid} puddles");
            yield return Snapshot("trucks standing", copies);

            // The sky and the clock are the old world's: put back before it goes.
            RestoreClock();
            RestoreSky();
            LeaveToMainMenu();
            var menu = new Outcome();
            yield return Until(() => OnMainMenu, 120f, menu);
            if (!menu.Ok) { Gt("T7", false, "no main menu after 120 s"); yield break; }
            yield return Wait(3f);
            // As quitting left it, before anything is loaded.
            var quit = ModSaves.BackupMyWorld(this, "self-test trucks quit");
            if (quit != null) copies["trucks quit"] = quit;
            else Info("DATA gootrucks T7 no copy of the save on the main menu");
            var back = new Outcome();
            yield return EnterWorld(SaveSlot.Value, back);
            if (!back.Ok) { Gt("T7", false, "the world does not load again: " + back.Detail); yield break; }
            _spawned.Clear();
            yield return Wait(10f);
            yield return Teleport(new Vector3(-736f, 74f, -161f));
            yield return Wait(8f);
            var objects = Object.FindObjectsOfType<GameObject>();
            int ours = objects.Count(o => o.name.StartsWith("Disasters goo"));
            int engines = Object.FindObjectsOfType<PlayerVehicle>()
                .Count(v => v.name.Contains("FireTruck") && trucks.Any(at => Vector3.Distance(v.transform.position, at) <= 8f));
            int left = objects.Count(o => mops.Any(m => m.name == o.name && Vector3.Distance(o.transform.position, m.At) <= 3f));
            yield return Snapshot("trucks e", copies);
            Gt("T7", plant == 2 && workers > 0 && mops.Count > 0 && !GooEvent.Live && GooTrucks.Count == 0 && GooCrew.Count == 0 && GooMops.Count == 0
                     && ours == 0 && engines == 0 && left == 0,
               $"before quitting {trucks.Count} trucks, {workers} workers, {mops.Count} mops; after loading: live {GooEvent.Live}, {GooTrucks.Count} trucks, " +
               $"{GooCrew.Count} workers, {GooMops.Count} mops, {ours} objects of ours, {engines} fire engines and {left} mops where ours stood");
        }

        // The save with the leak's things standing, after them, and after quitting and loading, against what changes by itself.
        private void GtSaves(Dictionary<string, string> copies)
        {
            string Copy(string name) => copies.TryGetValue("trucks " + name, out var path) ? path : null;
            if (Copy("a") == null || Copy("b") == null) { Check("gootrucks save: two copies before", false); return; }
            var control = SaveDiff.Folders(Copy("a"), Copy("b"));
            foreach (var one in control) Info($"DATA gootrucks save control {one.Key} {one.Value}");
            foreach (var name in new[] { "c", "d", "standing", "quit", "e" })
            {
                if (Copy(name) == null)
                {
                    // Without a copy on the main menu, "e" still covers quitting.
                    if (name != "quit") Check($"gootrucks save {name}: copied", false);
                    continue;
                }
                var changed = SaveDiff.Folders(Copy("b"), Copy(name));
                foreach (var one in changed) Info($"DATA gootrucks save {name} {one.Key} {one.Value}");
                var bad = SaveDiff.Unexplained(changed, control);
                foreach (var one in bad.Take(20)) Info($"DATA gootrucks save {name} UNEXPLAINED {one}");
                Check($"gootrucks save {name}: differs only by its clocks and weather", bad.Count == 0,
                      bad.Count == 0 ? $"{changed.Count} changes, all ordinary" : string.Join("; ", bad.Take(6)));
            }
        }
    }
}
#endif
