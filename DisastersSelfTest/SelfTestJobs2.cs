// Mode = jobs2, under four minutes: the tornado lifts a patient, a taxi with its driver and the fire engine, each is laid on a flat roof
// and then only watched, a line a second with what the mod sees; and both ambulances, wrecked in the air, stand at their places again
// with the player near. The patient starts in a part of the island that isn't loaded, and is dropped in one later. "jobs2 taxi" runs only
// that case. Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static readonly Vector3 Hospital = new Vector3(-208.5f, 44.6f, 14.5f), TaxiBooth = new Vector3(245f, 28f, 264f), Station = new Vector3(-30.7f, 39.6f, -226.3f);

        private IEnumerator Jobs2Run()
        {
            yield return Ready();
            HookLog(null);
            GuardOn();
            float began = Time.time;
            _jobTimer = ModPatches.Group(this, "test job timer " + (++_groups), g => g.Patch(g.Method(typeof(JobMissionTimer), "OnServerUpdate"),
                prefix: new HarmonyMethod(typeof(SelfTest), nameof(StopTheTimer))));
            Check("B312 the timer patch applies", _jobTimer.Active, _jobTimer.Error);
            var cases = new (string Name, Func<string, IEnumerator> Run, float Most)[]
            {
                ("B312 hospital", PatientAndAmbulances, 170f), ("B313 taxi", TaxiOnRoof, 110f), ("B314 fire engine", EngineOnRoof, 110f),
            };
            var only = _mode.Value.Substring(5).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            // The player stays where the test puts them; the taxi is the vehicles' business.
            var stays = ModPatches.Group(this, "test player stays " + (++_groups), g => g.Patch(g.Method(typeof(PlayerCatch), "Step", typeof(double)),
                prefix: new HarmonyMethod(typeof(SelfTest), nameof(StopTheTimer))));
            Check("B312 the player patch applies", stays.Active, stays.Error);
            foreach (var one in cases)
            {
                if (only.Length > 0 && !only.Any(o => one.Name.Contains(o))) continue;
                if (Time.time - began > 175f) { Skip(one.Name, "no time left in the four minutes"); continue; }
                if (_intruder != null) { Skip(one.Name, $"{Intruder}: {_intruder}"); continue; }
                yield return Calm(one.Name);
                yield return Guard(one.Name, one.Run(one.Name), one.Most);
                _mustSit = false;
                if (JobNow()) JobNow().QuitJob(LocalPc(0));
                yield return DrivenDone();
            }
            Engine.End();
            stays.Harmony.UnpatchSelf();
            GuardOff();
            RestoreJobTimer();
            UnhookLog();
            Check("B312 no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            Info($"DATA B312 the section took {Time.time - began:F0} s");
        }

        // By their script: in the world they are called "Amblance", a copy "Vehicle_Ambulance(Clone)".
        private static List<PlayerVehicle> Ambulances() =>
            ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && v.GetComponent<PlayerVehicleAmbulance>()).ToList();

        private static string Names(List<PlayerVehicle> all) => all.Count == 0 ? "none" : string.Join(", ", all.Select(v => $"{v.name} at {v.transform.position}"));

        private static bool AllStand(List<Vector3> places) =>
            places.All(p => Ambulances().Any(v => (v.transform.position - p).magnitude < 6f && v.transform.up.y > 0.7f));

        private sealed class RoofStay
        {
            internal bool Lifted, Came, Jumped;
            internal float Wrecked, Again = -1f;
            internal Vector3 Was, Roof, Now;
            internal float Lay;
            internal GameObject Thing;
        }

        // The tornado swaps the world's things for a copy before it lifts them.
        private static GameObject Latest(GameObject thing)
        {
            for (int i = 0; i < 4 && thing; i++)
            {
                var owner = thing.GetComponent<WorldDynamicObject>();
                if (!owner || !ObjectCatch.Copies.TryGetValue(owner.GetInstanceID(), out var copy) || !copy) break;
                thing = copy;
            }
            return thing;
        }

        private static Rigidbody BodyOf(GameObject thing) => thing ? thing.GetComponent<Rigidbody>() ? thing.GetComponent<Rigidbody>() : thing.GetComponentInChildren<Rigidbody>() : null;

        private static ObjectCatch.Held HeldNow(GameObject thing) =>
            thing && thing.GetComponent<WorldDynamicObject>() is var owner && owner && ObjectCatch.Entries.TryGetValue(owner.GetInstanceID(), out var held) ? held : null;

        // Until the running tornado itself has it eight metres up.
        private IEnumerator TornadoLifts(string id, GameObject thing, RoofStay got)
        {
            got.Thing = thing;
            string name = thing.name;
            got.Was = thing.transform.position;
            float next = 0f, t = 0f;
            for (; t < 45f && _intruder == null; t += Time.deltaTime)
            {
                got.Thing = Latest(got.Thing);
                if (!got.Thing || !got.Thing.activeInHierarchy) break;
                var held = HeldNow(got.Thing);
                if (held != null && held.Lifted && got.Thing.transform.position.y - got.Was.y >= 8f) { got.Lifted = true; break; }
                if (t >= next) { next += 2f; Info($"DATA {id}: {t:F0} s, {got.Thing.transform.position}, {Jobs.Tell(got.Thing.GetComponent<WorldDynamicObject>())}"); }
                yield return null;
            }
            Check($"{id}: the tornado itself lifts {name}", got.Lifted, $"after {t:F1} s, {(got.Thing ? got.Thing.transform.position.ToString() : "gone")}, {Jobs.Debug()}");
        }

        // Laid on a flat roof at rest, straight out of the tornado, which is stopped. From then on nothing touches it: a line a second
        // says where it is and what the mod makes of it.
        private IEnumerator LieOnRoof(string id, PlayerVehicle vehicle, float wide, RoofStay got)
        {
            var body = BodyOf(got.Thing);
            // Its rays go out in a star, so another middle finds other roofs.
            Vector3? roof = null;
            foreach (float flat in new[] { wide, 2.5f })
                for (int i = 0; i < 9 && roof == null; i++)
                    roof = HighRoof(got.Was + (i == 0 ? Vector3.zero : Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * 12f), flat);
            Check($"{id}: there is a flat roof to lie on", body && roof != null);
            if (!body || roof == null) yield break;
            // From the centre of mass to the lowest collider, with the thing upright.
            float low = float.PositiveInfinity;
            var upright = Quaternion.Euler(0f, got.Thing.transform.eulerAngles.y, 0f) * Quaternion.Inverse(got.Thing.transform.rotation);
            Engine.StopAll();
            Jobs.Move(got.Thing, body, roof.Value + Vector3.up * 8f, upright, vehicle);
            Physics.SyncTransforms();
            foreach (var c in got.Thing.GetComponentsInChildren<Collider>())
                if (c && c.enabled && !c.isTrigger) low = Mathf.Min(low, c.bounds.min.y);
            float high = float.IsInfinity(low) ? 1f : Mathf.Clamp(body.worldCenterOfMass.y - low, 0.2f, 3f);
            got.Roof = roof.Value + Vector3.up * (high + 0.1f);
            Jobs.Move(got.Thing, body, got.Roof, Quaternion.identity, vehicle);
            Physics.SyncTransforms();
            float from = Time.time, next = 0f;
            var last = body.worldCenterOfMass;
            Check($"{id}: it lies on the roof", (body.worldCenterOfMass - got.Roof).magnitude < 0.5f, $"{body.worldCenterOfMass}, meant {got.Roof}");
            while (got.Thing && body && _intruder == null && (got.Lay = Time.time - from) < 45f)
            {
                var off = body.worldCenterOfMass - got.Roof;
                if (got.Lay >= next)
                {
                    next += 1f;
                    Info($"DATA {id}: {got.Lay:F0} s, {body.worldCenterOfMass}, {off.magnitude:F1} m from where it was laid, {Jobs.Tell(got.Thing.GetComponent<WorldDynamicObject>())}");
                }
                // The way down by itself is a fall; the mod's is a jump.
                got.Jumped |= (body.worldCenterOfMass - last).magnitude > 5f;
                last = body.worldCenterOfMass;
                if (off.magnitude > 6f) { got.Came = true; break; }
                yield return new WaitForFixedUpdate();
            }
            yield return Wait(4f);
            got.Now = got.Thing ? got.Thing.transform.position : Vector3.zero;
        }

        // Fetched by the mod, not fallen down; after the 20 s; near where the tornado took it, on the same level, and a way out on foot.
        private void CameBack(string id, string what, RoofStay got, float within)
        {
            var off = got.Now - got.Was;
            Check($"{id}: {what} on a roof is put back where the tornado took it, without the clock", got.Thing && got.Came && got.Jumped && got.Lay >= 15f && got.Lay <= 40f
                  && new Vector2(off.x, off.z).magnitude <= within && Mathf.Abs(off.y) <= 2f,
                  $"lay there {got.Lay:F1} s, came {got.Came}, in one jump {got.Jumped}, from {got.Was} by {got.Roof} to {(got.Thing ? got.Now.ToString() : "gone")}, {Jobs.Debug()}");
            Check($"{id}: {what} can be reached on foot from the street", got.Thing && WalksToStreet(got.Now), $"{got.Now}");
        }

        // On foot from there to a road or the island's ground at least ten metres away, a metre at a time: no wall, no step over 0.9 m.
        private static bool WalksToStreet(Vector3 from)
        {
            bool Floor(Vector3 at, out RaycastHit hit) => Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out hit, 2.4f, Ground.Solid, QueryTriggerInteraction.Ignore);
            if (!Floor(from, out var first)) return false;
            int road = LayerMask.NameToLayer("Road"), terrain = LayerMask.NameToLayer("Terrain");
            var seen = new HashSet<(int, int)> { (0, 0) };
            var next = new Queue<(int X, int Z, float Y, int Steps)>();
            next.Enqueue((0, 0, first.point.y, 0));
            while (next.Count > 0 && seen.Count < 6000)
            {
                var here = next.Dequeue();
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int x = here.X + dx, z = here.Z + dz;
                    if (Math.Abs(x) > 40 || Math.Abs(z) > 40 || seen.Contains((x, z))) continue;
                    if (!Floor(new Vector3(from.x + x, here.Y, from.z + z), out var hit) || Mathf.Abs(hit.point.y - here.Y) > 0.9f
                        || Physics.CheckCapsule(hit.point + Vector3.up * 1.2f, hit.point + Vector3.up * 1.5f, 0.25f, Ground.Solid, QueryTriggerInteraction.Ignore)) continue;
                    seen.Add((x, z));
                    int layer = hit.collider.gameObject.layer;
                    if (here.Steps + 1 >= 10 && (layer == road || layer == terrain)) return true;
                    next.Enqueue((x, z, hit.point.y, here.Steps + 1));
                }
            }
            return false;
        }

        // Under the open sky beside the player, with a way to the street.
        private static Vector3? StreetSpot(Vector3 near)
        {
            for (float far = 4f; far <= 40f; far += 3f)
                for (int turn = 0; turn < 12; turn++)
                {
                    var at = near + Quaternion.Euler(0f, turn * 30f, 0f) * Vector3.forward * far;
                    if (!Physics.Raycast(at + Vector3.up * 60f, Vector3.down, out var hit, 90f, Ground.Solid, QueryTriggerInteraction.Ignore)) continue;
                    if (Ground.Terrain(at.x, at.z, out var h) && hit.point.y - h < 4 && Mathf.Abs(hit.point.y - near.y) < 8f && hit.normal.y > 0.95f && WalksToStreet(hit.point)) return hit.point;
                }
            return null;
        }

        private IEnumerator PatientAndAmbulances(string id)
        {
            yield return Teleport(Hospital);
            yield return TakeJob(id, typeof(HospitalJobDispensor), Hospital, FarPatient);
            var delivery = JobNow() ? ModInterop.As<DeliveryJobMission>(JobNow()) : null;
            var first = delivery != null ? delivery.GetFirstDeliveryObjectInstance() : null;
            var patient = first ? first.gameObject : null;
            Check($"{id}: the job starts with a patient", patient, JobNow() ? JobNow().name : "no job");
            var places = Ambulances().Select(v => v.transform.position).ToList();
            Check($"{id}: the world's ambulances stand there", places.Count > 0, Names(Ambulances()));
            if (!patient || places.Count == 0) yield break;
            var starts = patient.transform.position;
            Check($"{id}: the patient starts pinned in a part of the island that isn't loaded", !PartLoaded(starts) && Pinned(patient), $"{starts}, loaded {PartLoaded(starts)}, pinned {Pinned(patient)}");
            // The patient beside the ambulances, as someone had carried it there.
            var spots = new[] { Vector3.zero, Vector3.forward * 8f };
            if (!AimOpen(id, places[0], 110, 21, 12, spots, out var plan, out var meets)) yield break;
            var beside = OnGround(meets + spots[1], 0.8f);
            bool moved = Jobs.Move(patient, BodyOf(patient), beside, Quaternion.identity, null);
            Check($"{id}: it is moved at once", moved && (BodyOf(patient).worldCenterOfMass - beside).magnitude < 0.5f, $"{moved}, {BodyOf(patient).worldCenterOfMass}");
            yield return Wait(4f);
            var cars = Ambulances();
            Check($"{id}: the patient lies beside them", patient && (BodyOf(patient).worldCenterOfMass - beside).magnitude < 4f && cars.Count == 2,
                  $"{(patient ? patient.transform.position.ToString() : "gone")}, wanted {beside}, {Names(cars)}");
            var lifts = new List<RoofStay>();
            Begin(plan);
            var lies = new RoofStay();
            var waits = new List<Coroutine> { StartCoroutine(TornadoLifts(id, patient, lies)) };
            foreach (var one in cars)
            {
                var up = new RoofStay();
                lifts.Add(up);
                waits.Add(StartCoroutine(LiftAndWreck(id, one.gameObject, up)));
            }
            StartCoroutine(StandAgain(places, lifts));
            foreach (var one in waits) yield return one;
            float wrecked = Time.time;
            yield return Wait(0.5f);
            Check($"{id}: both ambulances are wrecked in the air", lifts.All(l => l.Lifted) && Ambulances().Count == 0, $"{Names(Ambulances())}, {Jobs.Debug()}");
            if (lies.Lifted)
            {
                yield return LieOnRoof(id, null, 2.5f, lies);
                CameBack(id, "a patient", lies, 5f);
                yield return DroppedFar(id, lies.Thing, starts);
            }
            else Engine.StopAll();
            Check($"{id}: the job still runs", JobNow());

            var there = new Outcome();
            yield return Until(() => AllStand(places), Mathf.Max(5f, 60f - (Time.time - wrecked)), there);
            yield return Wait(0.5f);
            Check($"{id}: wrecked ambulances stand at their places again with a player near", there.Ok,
                  $"after {string.Join(", ", lifts.Select(l => $"{l.Again:F0} s"))}, {Names(Ambulances())}, wanted {string.Join(", ", places)}, {Jobs.Debug()}");
            var mine = Ambulances().FirstOrDefault();
            if (!mine) yield break;
            Character().SetPlayerPositionAndRotation(mine.transform.position + Vector3.up * 2.5f, mine.transform.rotation, true);
            yield return Wait(1f);
            mine.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            var seated = new Outcome();
            yield return Until(() => Presser.IsSeated == true, 8f, seated);
            Check($"{id}: the new ambulance can be driven", seated.Ok);
            _driven = NearestCar(Character().GetPlayerPosition(), true);
            if (JobNow()) JobNow().QuitJob(LocalPc(0));
            if (_driven) _driven.GetActionEnterExitInteract().RequestExit(LocalPc(0));
            yield return Wait(3f);
        }

        // Hospital Delivery Job 5: its patient starts 660 m from the hospital.
        private const string FarPatient = "9a8c650f305c81f4293b469ab977d15c";

        private static bool PartLoaded(Vector3 at) => UnitySingleton<WorldManager>.Instance.IsChunkLoaded(WorldManager.WorldToChunkSpace(at));

        private static bool Pinned(GameObject thing) => thing.GetComponentsInChildren<FixedJoint>().Any(j => j.name == "Physics Holder");

        // Thrown to where nothing is loaded: the game pins it in the air there, the mod fetches it.
        private IEnumerator DroppedFar(string id, GameObject patient, Vector3 far)
        {
            if (!patient || !JobNow()) { Check($"{id}: the patient is there to be dropped far away", false); yield break; }
            var body = BodyOf(patient);
            var home = body.worldCenterOfMass;
            Jobs.Move(patient, body, far + Vector3.up * 15f, Quaternion.identity, null);
            float from = Time.time, next = 0f, lowest = float.PositiveInfinity, pinnedAt = -1f, back = -1f;
            while (patient && body && Time.time - from < 45f)
            {
                float t = Time.time - from;
                var at = body.worldCenterOfMass;
                if ((at - home).magnitude < 100f) { back = t; break; }
                lowest = Mathf.Min(lowest, at.y);
                if (pinnedAt < 0f && Pinned(patient)) pinnedAt = t;
                if (t >= next) { next += 2f; Info($"DATA {id} far: {t:F0} s, {at}, pinned {Pinned(patient)}, {Jobs.Tell(patient.GetComponent<WorldDynamicObject>())}"); }
                yield return new WaitForFixedUpdate();
            }
            yield return Wait(2f);
            Check($"{id}: a patient dropped in a part that isn't loaded hangs there pinned", pinnedAt >= 0f && lowest > far.y - 40f, $"pinned after {pinnedAt:F1} s, lowest {lowest:F1}");
            Check($"{id}: and is put back, and the job runs", back >= 0f && patient && JobNow() && (body.worldCenterOfMass - home).magnitude < 5f && WalksToStreet(patient.transform.position),
                  $"after {back:F1} s, {(patient ? patient.transform.position.ToString() : "gone")}, home {home}, {Jobs.Debug()}");
        }

        // How long after its wreck another one stood at each place.
        private IEnumerator StandAgain(List<Vector3> places, List<RoofStay> lifts)
        {
            for (float t = 0; t < 130f && lifts.Any(l => l.Again < 0f); t += Time.deltaTime)
            {
                for (int i = 0; i < places.Count; i++)
                    if (lifts[i].Again < 0f && lifts[i].Wrecked > 0f && Time.time - lifts[i].Wrecked > 6f && Ambulances().Any(v => (v.transform.position - places[i]).magnitude < 6f))
                        lifts[i].Again = Time.time - lifts[i].Wrecked;
                yield return null;
            }
        }

        // Wrecked up there, the way the game wrecks one whose health is gone.
        private IEnumerator LiftAndWreck(string id, GameObject thing, RoofStay got)
        {
            yield return TornadoLifts(id, thing, got);
            var car = got.Thing ? got.Thing.GetComponent<PlayerVehicle>() : null;
            if (!got.Lifted || !car) yield break;
            got.Wrecked = Time.time;
            car.DestroyGameObject();
        }

        private IEnumerator TaxiOnRoof(string id)
        {
            yield return Teleport(TaxiBooth);
            yield return TakeJob(id, typeof(TaxiJobDispensor), TaxiBooth);
            _driven = NearestCar(Character().GetPlayerPosition(), true);
            Check($"{id}: the job starts with the player in a taxi", JobNow() && _driven && Presser.IsSeated == true, _driven ? _driven.name : "no taxi");
            if (!JobNow() || !_driven) yield break;
            if (!AimOpen(id, _driven.transform.position, 110, 21, 12, new[] { Vector3.zero }, out var plan, out var meets)) yield break;
            Shift(_driven, OnGround(meets, 1.5f));
            yield return Wait(4f);
            Sat();
            Begin(plan);
            yield return StuckTaxi(id);
        }

        private IEnumerator EngineOnRoof(string id) => StuckFireEngine(id);
    }
}
