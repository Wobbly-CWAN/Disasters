// Mode = jobs2, six minutes at most: a patient, a taxi and the fire engine lying still on a roof come back by the mod, and wrecked
// ambulances stand at their places again, by the mod with a player near and by the game once everyone was away. Test copies only.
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
            _jobTimer = ModPatches.Group(this, "test job timer", g => g.Patch(g.Method(typeof(JobMissionTimer), "OnServerUpdate"),
                prefix: new HarmonyMethod(typeof(SelfTest), nameof(StopTheTimer))));
            Check("B312 the timer patch applies", _jobTimer.Active, _jobTimer.Error);
            var cases = new (string Name, Func<string, IEnumerator> Run, float Most)[]
            {
                ("B312 hospital", PatientAndAmbulances, 170f), ("B313 taxi", TaxiOnRoof, 70f), ("B314 fire engine", EngineOnRoof, 70f),
            };
            foreach (var one in cases)
            {
                if (_intruder != null) { Skip(one.Name, $"{Intruder}: {_intruder}"); continue; }
                yield return Calm(one.Name);
                yield return Guard(one.Name, one.Run(one.Name), one.Most);
                _mustSit = false;
                if (JobNow()) JobNow().QuitJob(LocalPc(0));
                yield return DrivenDone();
            }
            Engine.End();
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
            internal bool Came;
            internal Vector3 Was;
            internal float Lay;
        }

        // Lifts it as a tornado would, lays it down on a flat roof and keeps it from sliding, then waits for the mod to fetch it. A tornado
        // has to be running, and is stopped. The clock starts when it lies there.
        private IEnumerator LieOnRoof(string id, GameObject thing, PlayerVehicle vehicle, float wide, Func<bool> flies, RoofStay got)
        {
            // Still on its way back from the tornado before.
            for (float t = 0; t < 30f && flies(); t += Time.deltaTime) yield return null;
            var body = vehicle ? vehicle.GetComponent<Rigidbody>() : thing ? thing.GetComponentInChildren<Rigidbody>() : null;
            var near = Character().GetPlayerPosition();
            var roof = HighRoof(near, wide) ?? HighRoof(near, 2.5f);
            if (!body || roof == null) { Check($"{id}: there is a flat roof to lie on", false, body ? "none within 160 m" : "nothing to lay there"); yield break; }
            got.Was = thing.transform.position;
            var com = body.worldCenterOfMass;
            float high = Physics.Raycast(com, Vector3.down, out var floor, 4f, Ground.Solid, QueryTriggerInteraction.Ignore) ? floor.distance : 1f;
            Jobs.Move(thing, body, roof.Value + Vector3.up * (high + 6f), Quaternion.identity, vehicle);
            for (float t = 0; t < 3f && body && !flies(); t += Time.fixedDeltaTime) { Hold(body); yield return new WaitForFixedUpdate(); }
            Check($"{id}: the mod sees it in the air", body && flies(), Jobs.Debug());
            if (!body) yield break;
            var lies = roof.Value + Vector3.up * high;
            Jobs.Move(thing, body, lies + Vector3.up * 0.1f, Quaternion.identity, vehicle);
            Engine.StopAll();
            for (; got.Lay < 45f && body; got.Lay += Time.fixedDeltaTime)
            {
                var off = body.worldCenterOfMass - lies;
                if (off.magnitude > 4f) { got.Came = true; break; }
                Hold(body);
                yield return new WaitForFixedUpdate();
            }
            yield return Wait(3f);
        }

        private static void Hold(Rigidbody body)
        {
            if (body.isKinematic) return;
            body.velocity = new Vector3(0f, Mathf.Clamp(body.velocity.y, -1f, 0f), 0f);
            body.angularVelocity = Vector3.zero;
        }

        // It lay there for the 20 s, not less, and is back where it was, on the same level.
        private void CameBack(string id, string what, GameObject thing, RoofStay got, float within)
        {
            var now = thing ? thing.transform.position : Vector3.zero;
            var off = now - got.Was;
            Check($"{id}: {what} on a roof is put back where the tornado took it, without the clock", thing && got.Came && got.Lay >= 15f
                  && new Vector2(off.x, off.z).magnitude <= within && Mathf.Abs(off.y) <= 2f,
                  $"lay there {got.Lay:F0} s, came {got.Came}, from {got.Was}, now {(thing ? now.ToString() : "gone")}, {Jobs.Debug()}");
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
            yield return TakeJob(id, typeof(HospitalJobDispensor), Hospital);
            var delivery = JobNow() ? ModInterop.As<DeliveryJobMission>(JobNow()) : null;
            var first = delivery != null ? delivery.GetFirstDeliveryObjectInstance() : null;
            var patient = first ? first.gameObject : null;
            Check($"{id}: the job starts with a patient", patient, JobNow() ? JobNow().name : "no job");
            var places = Ambulances().Select(v => v.transform.position).ToList();
            Check($"{id}: the world's ambulances stand there", places.Count > 0, Names(Ambulances()));
            var street = StreetSpot(Character().GetPlayerPosition());
            Check($"{id}: a place in the street for the patient", street != null);
            if (!patient || places.Count == 0 || street == null) yield break;
            Jobs.Move(patient, patient.GetComponentInChildren<Rigidbody>(), street.Value + Vector3.up * 0.8f, Quaternion.identity, null);
            yield return Wait(4f);

            // One that is still some way off: it only has to be there.
            Begin(Aim(places[0], 70, 21, 22, out _));
            var owner = patient.GetComponent<WorldDynamicObject>();
            var known = new Outcome();
            yield return Until(() => Jobs.IsGoods(owner), 6f, known);
            Check($"{id}: the patient is known", known.Ok, Jobs.Debug());
            yield return Wait(1.5f);

            // B: all of them up in the air and wrecked there.
            var up = Ambulances();
            foreach (var one in up) Shift(one, one.transform.position + Vector3.up * 25f);
            for (float t = 0; t < 2f && !up.All(v => Jobs.Flies(v)); t += Time.fixedDeltaTime)
            {
                foreach (var one in up) if (one) Hold(one.GetComponent<Rigidbody>());
                yield return new WaitForFixedUpdate();
            }
            Check($"{id}: the mod sees the ambulances in the air", up.All(v => Jobs.Flies(v)), Jobs.Debug());
            foreach (var one in up) if (one) one.DestroyGameObject();
            yield return Wait(0.5f);
            float wrecked = Time.time;
            Check($"{id}: every ambulance is wrecked", Ambulances().Count == 0, Names(Ambulances()));

            // A: the patient on a roof meanwhile.
            var got = new RoofStay();
            yield return LieOnRoof(id, patient, null, 2.5f, () => Jobs.Flies(owner), got);
            CameBack(id, "a patient", patient, got, 5f);
            Check($"{id}: the patient can be reached on foot from the street", patient && WalksToStreet(patient.transform.position), patient ? $"{patient.transform.position}" : "gone");
            Check($"{id}: the job still runs", JobNow());

            var there = new Outcome();
            yield return Until(() => AllStand(places), 40f, there);
            Check($"{id}: wrecked ambulances stand at their places again with a player near", there.Ok && Jobs.Renewed == places.Count,
                  $"after {Time.time - wrecked:F0} s, {Names(Ambulances())}, {Jobs.Debug()}");
            var mine = Ambulances().OrderBy(v => (v.transform.position - Character().GetPlayerPosition()).sqrMagnitude).FirstOrDefault();
            if (mine)
            {
                yield return Wait(2f);
                Character().SetPlayerPositionAndRotation(mine.transform.position + Vector3.up * 2.5f, mine.transform.rotation, true);
                yield return Wait(0.5f);
                mine.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
                var seated = new Outcome();
                yield return Until(() => Presser.IsSeated == true, 8f, seated);
                Check($"{id}: the new ambulance can be driven", seated.Ok);
            }

            // Wrecked with no tornado about, as a player would: the game's own way, once that part of the island was away.
            if (JobNow()) JobNow().QuitJob(LocalPc(0));
            Engine.End();
            yield return Wait(1f);
            foreach (var one in Ambulances()) one.DestroyGameObject();
            yield return Wait(6f);
            Check($"{id}: every ambulance is wrecked again", Ambulances().Count == 0, Names(Ambulances()));
            yield return Teleport(Far);
            bool Loaded() => places.Any(p => UnitySingleton<WorldManager>.Instance.IsChunkLoaded(WorldManager.WorldToChunkSpace(p)));
            var away = new Outcome();
            yield return Until(() => !Loaded(), 15f, away);
            Check($"{id}: their part of the island is unloaded with the player 400 m away", away.Ok);
            yield return Teleport(Hospital);
            there = new Outcome();
            yield return Until(() => AllStand(places), 20f, there);
            Check($"{id}: the game itself brings the ambulances back with that part", there.Ok && Jobs.Renewed == 0, $"loaded {Loaded()}, {Names(Ambulances())}");
        }

        private IEnumerator TaxiOnRoof(string id)
        {
            yield return Teleport(TaxiBooth);
            yield return TakeJob(id, typeof(TaxiJobDispensor), TaxiBooth);
            _driven = NearestCar(Character().GetPlayerPosition(), true);
            Check($"{id}: the job starts with the player in a taxi", JobNow() && _driven && Presser.IsSeated == true, _driven ? _driven.name : "no taxi");
            if (!JobNow() || !_driven) yield break;
            Sat();
            Begin(Aim(_driven.transform.position, 70, 21, 22, out _));
            yield return Wait(3f);
            yield return StuckTaxi(id);
        }

        private IEnumerator EngineOnRoof(string id) => StuckFireEngine(id);
    }
}
