// Mode = jobs: pizza delivery, the hospital job, taxi and the fire brigade, each started by the game's own start, a tornado over its vehicle and
// goods, then something it needs lost for good with its clock stopped, as a cheat stops it, and started again. Fourteen minutes at
// most: what doesn't fit is skipped and says so. Test copies only.
using System;
using System.Collections;
using System.Linq;
using Disasters;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const float JobsMost = 840f, JobNeeds = 250f, FireNeeds = 110f;

        private static JobMission JobNow()
        {
            var employment = LocalPc(0).GetPlayerControllerEmployment();
            return employment ? employment.GetActiveJob() : null;
        }

        private IEnumerator JobsRun()
        {
            yield return Ready();
            HookLog(null);
            GuardOn();
            float began = Time.time;
            // An expired clock then ends nothing, as with the cheat for it: every job here has to end without.
            _jobTimer = ModPatches.Group(this, "test job timer", g => g.Patch(g.Method(typeof(JobMissionTimer), "OnServerUpdate"),
                prefix: new HarmonyMethod(typeof(SelfTest), nameof(StopTheTimer))));
            Check("B300 the timer patch applies", _jobTimer.Active, _jobTimer.Error);
            // Beside where the game gives them out.
            var jobs = new (string Name, Type Dispenser, Vector3 At)[]
            {
                ("pizza", typeof(PizzaShopJobDispensor), new Vector3(-11.84f, 41.63f, -336.25f)),
                ("hospital", typeof(HospitalJobDispensor), new Vector3(-208.5f, 44.6f, 14.5f)),
                ("taxi", typeof(TaxiJobDispensor), new Vector3(245f, 28f, 264f)),
            };
            foreach (var job in jobs)
            {
                if (_intruder != null) { Skip("B300 " + job.Name, $"{Intruder}: {_intruder}"); continue; }
                if (Time.time - began + JobNeeds > JobsMost) { Skip("B300 " + job.Name, "no time left in the fourteen minutes"); continue; }
                yield return Calm("B300 " + job.Name);
                yield return Guard("B300 " + job.Name, OneJob("B300 " + job.Name, job.Dispenser, job.At, job.Name == "taxi"), JobNeeds);
                if (JobNow()) JobNow().QuitJob(LocalPc(0));
                yield return DrivenDone();
            }
            yield return Calm("B300 fire engine");
            if (_intruder != null) Skip("B300 fire engine", $"{Intruder}: {_intruder}");
            else if (Time.time - began + FireNeeds > JobsMost) Skip("B300 fire engine", "no time left in the fourteen minutes");
            else yield return Guard("B300 fire engine", StuckFireEngine("B300 fire engine"), FireNeeds);
            if (JobNow()) JobNow().QuitJob(LocalPc(0));
            Engine.End();
            GuardOff();
            RestoreJobTimer();
            UnhookLog();
            Check("B300 no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            Info($"DATA B300 the section took {Time.time - began:F0} s");
        }

        private IEnumerator TakeJob(string id, Type type, Vector3 at)
        {
            var dispenser = Object.FindObjectsOfType<JobDispensorBehaviour>()
                .Where(d => type.Name == Candidates.TypeName(d)).OrderBy(d => (d.transform.position - at).sqrMagnitude).FirstOrDefault();
            Check($"{id}: its place is loaded", dispenser);
            if (!dispenser) yield break;
            dispenser.StartJob(LocalPc(0), null);
            yield return Until(() => JobNow(), 10f, new Outcome());
            yield return Wait(3f);
        }

        private static PlayerVehicle NearestCar(Vector3 at, bool occupied) =>
            ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && Candidates.Occupied(v) == occupied && ModInterop.As<PlayerVehicleRoad>(v) != null
                            && !Candidates.TrafficDriver(v))
                .OrderBy(v => (v.transform.position - at).sqrMagnitude).FirstOrDefault();

        private static string Cars(string name, Vector3 home)
        {
            var away = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && v.name == name).Select(v => (v.transform.position - home).magnitude).OrderBy(d => d).ToList();
            return $"{away.Count} of {name}" + (away.Count > 0 ? $", the nearest {away[0]:F0} m from where the first one stood" : "");
        }

        // 400 m from the hospital: further than the game keeps loaded.
        private static readonly Vector3 Far = new Vector3(-11.84f, 41.63f, -336.25f);

        private static bool StandsAt(Vector3 at) =>
            ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Any(v => v && v.gameObject.activeInHierarchy && v.name.Contains("Ambulance") && (v.transform.position - at).magnitude < 6f);

        // A flat roof near the player that is too high to reach, or null.
        private static Vector3? HighRoof(Vector3 near)
        {
            for (float far = 20f; far <= 90f; far += 5f)
                for (int turn = 0; turn < 24; turn++)
                {
                    var at = near + Quaternion.Euler(0f, turn * 15f, 0f) * Vector3.forward * far;
                    if (!Ground.Terrain(at.x, at.z, out var h)) continue;
                    float? level = null;
                    bool flat = true;
                    foreach (var side in new[] { Vector3.zero, Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                    {
                        if (!Physics.Raycast(new Vector3(at.x, (float)h + 80f, at.z) + side * 2.5f, Vector3.down, out var hit, 76f, LayerMask.GetMask("Building"),
                                             QueryTriggerInteraction.Ignore) || (level.HasValue && Mathf.Abs(hit.point.y - level.Value) > 0.1f)) { flat = false; break; }
                        level = hit.point.y;
                    }
                    if (flat && level.Value > h + 5) return new Vector3(at.x, level.Value, at.z);
                }
            return null;
        }

        private IEnumerator SunkGoods(string id, GameObject goods)
        {
            _mustSit = false;
            // With the player, so that part of the sea is there and the goods sink.
            yield return Teleport(Whole(OpenSea));
            if (!goods) { Info($"DATA {id}: the goods went on the way"); yield break; }
            goods.transform.position = Whole(OpenSea) + Vector3.right * 10f;
            var over = new Outcome();
            yield return Until(() => !JobNow(), 25f, over);
            Check($"{id}: goods in the sea end the job without its clock", over.Ok, goods ? $"goods at {goods.transform.position}" : "goods gone");
        }

        private IEnumerator StuckGoods(string id, GameObject goods)
        {
            var roof = HighRoof(Character().GetPlayerPosition());
            if (roof == null) { Skip($"{id}: goods on a roof", "no flat roof near"); yield break; }
            int put = Jobs.PutBack;
            // From a little above it, as thrown there: the look round has to see it in the air.
            goods.transform.position = roof.Value + Vector3.up * 5f;
            var back = new Outcome();
            yield return Until(() => Jobs.PutBack > put || !JobNow(), 45f, back);
            yield return Wait(3f);
            Check($"{id}: goods on a roof come back without its clock", back.Ok && JobNow() && goods && !Ground.Underground(new V3(goods.transform.position.x,
                  goods.transform.position.y + 1, goods.transform.position.z)), $"from {roof} to {(goods ? goods.transform.position.ToString() : "nowhere")}, {Jobs.Debug()}");
        }

        private IEnumerator StuckTaxi(string id)
        {
            var roof = HighRoof(Character().GetPlayerPosition());
            if (roof == null || !_driven) Skip($"{id}: a taxi on a roof", "no flat roof near");
            else
            {
                int put = Jobs.PutBack;
                Shift(_driven, roof.Value + Vector3.up * 5f);
                var back = new Outcome();
                yield return Until(() => Jobs.PutBack > put || !JobNow(), 45f, back);
                yield return Wait(3f);
                Check($"{id}: a taxi on a roof comes back with its driver, without the clock", back.Ok && JobNow() && Candidates.Occupied(_driven)
                      && Presser.IsSeated == true && (Character().GetPlayerPosition() - _driven.transform.position).magnitude < 6f && _driven.transform.position.y < roof.Value.y,
                      $"from {roof} to {_driven.transform.position}, player at {Character().GetPlayerPosition()}, {Jobs.Debug()}");
            }
            if (!JobNow() || !_driven) yield break;
            _mustSit = false;
            _driven.DestroyGameObject();
            var over = new Outcome();
            yield return Until(() => !JobNow(), 10f, over);
            Check($"{id}: a wrecked taxi ends the job without its clock", over.Ok);
        }

        // The world's fire engine, whole and with nobody in it, on a roof during a fire job.
        private IEnumerator StuckFireEngine(string id)
        {
            var station = new Vector3(-30.7f, 39.6f, -226.3f);
            yield return Teleport(station + Vector3.right * 6f);
            yield return TakeJob(id, typeof(FireFighterJobDispensor), station);
            Check($"{id}: the job starts", JobNow(), JobNow() ? JobNow().name : "none");
            PlayerVehicle Nearest() => ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && v.GetComponentInChildren<FireTruckHose>())
                .OrderBy(v => (v.transform.position - station).sqrMagnitude).FirstOrDefault();
            var truck = Nearest();
            Check($"{id}: it stands at the station", truck && (truck.transform.position - station).magnitude < 8f, truck ? $"{truck.name} at {truck.transform.position}" : "none");
            var roof = HighRoof(Character().GetPlayerPosition());
            if (!truck || roof == null) { Skip($"{id}: on a roof", "no engine or no flat roof near"); yield break; }
            var stood = truck.transform.position;
            // One that is still some way off: it only has to be there.
            var plan = Aim(stood, 70, 21, 14, out _);
            Begin(plan);
            yield return Wait(3f);
            Engine.StopAll();
            yield return Wait(0.3f);
            truck = Nearest();
            int put = Jobs.PutBack;
            Shift(truck, roof.Value + Vector3.up * 5f);
            var back = new Outcome();
            yield return Until(() => Jobs.PutBack > put, 45f, back);
            yield return Wait(3f);
            Check($"{id}: from a roof it comes back to its place, without the clock", back.Ok && truck && (truck.transform.position - stood).magnitude < 15f
                  && truck.transform.up.y > 0.7f, $"from {roof} to {(truck ? truck.transform.position.ToString() : "nowhere")}, stood at {stood}, {Jobs.Debug()}");
            Check($"{id}: the job still runs and can be done", JobNow());
        }

        private static void Shift(PlayerVehicle vehicle, Vector3 to) =>
            Jobs.Move(vehicle.gameObject, vehicle.GetComponent<Rigidbody>(), to, Quaternion.identity, vehicle);

        private IEnumerator OneJob(string id, Type type, Vector3 at, bool taxi)
        {
            yield return Teleport(at);
            yield return TakeJob(id, type, at);
            var job = JobNow();
            Check($"{id}: the job starts", job, job ? job.name : "none");
            if (!job) yield break;
            Check($"{id}: goes together with tornados", Jobs.Now() == JobKind.Good && RandomEvents.Eligible(), Jobs.Debug());
            Settings.DuringJobs.Value = false;
            Check($"{id}: left alone with the setting off", Jobs.Now() == JobKind.Alone && !RandomEvents.Eligible(), Jobs.Debug());
            Settings.DuringJobs.Value = true;

            _driven = NearestCar(Character().GetPlayerPosition(), taxi);
            Check($"{id}: it has a vehicle", _driven, _driven ? $"{_driven.name}, {(_driven.transform.position - Character().GetPlayerPosition()).magnitude:F0} m" : "none");
            if (!_driven) yield break;
            var stood = _driven.transform.position;
            if (!AimOpen(id, _driven.transform.position, 70, 21, 14, new[] { Vector3.right * 5f }, out var plan, out var meets)) yield break;
            if (!taxi)
            {
                Character().SetPlayerPositionAndRotation(_driven.transform.position + Vector3.up * 2.5f, _driven.transform.rotation, true);
                yield return Wait(0.5f);
                _driven.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
                var seated = new Outcome();
                yield return Until(() => Presser.IsSeated == true, 8f, seated);
                Check($"{id}: the player sits in it", seated.Ok);
                if (!seated.Ok) yield break;
                // The game swaps the vehicle for its own copy when the driver gets in.
                yield return Wait(3f);
                _driven = NearestCar(Character().GetPlayerPosition(), true);
            }
            if (!_driven) { Check($"{id}: the vehicle with the player in it", false); yield break; }
            Sat();
            var home = _driven.transform.position;
            string car = _driven.name;
            _driven.transform.position = OnGround(meets, 1f);
            // The goods lie on the road beside it, as if they had just fallen out.
            var delivery = ModInterop.As<DeliveryJobMission>(job);
            var goods = delivery != null ? delivery.GetFirstDeliveryObjectInstance() : null;
            if (!taxi) Check($"{id}: it has goods", goods, goods ? goods.name : "none");
            if (goods) goods.transform.position = OnGround(meets + Vector3.right * 5f, 1f);
            yield return Wait(1f);

            var body = _driven.GetComponent<Rigidbody>();
            float from = body.worldCenterOfMass.y, top = 0f, goodsFrom = goods ? goods.transform.position.y : 0f, goodsTop = 0f;
            bool lifted = false, known = false, pictured = false;
            int put = Jobs.PutBack;
            Begin(plan);
            yield return Watching(50f, () =>
            {
                if (body) top = Mathf.Max(top, body.worldCenterOfMass.y - from);
                var held = HeldCar();
                lifted |= held != null && held.Lifted;
                if (!pictured && lifted && body && body.worldCenterOfMass.y - from >= 8f) { pictured = true; StartCoroutine(Shot($"jobs-{id.Substring(5)}")); }
                if (!goods) return;
                goodsTop = Mathf.Max(goodsTop, goods.transform.position.y - goodsFrom);
                known |= Jobs.IsGoods(goods.GetComponent<WorldDynamicObject>());
            }, () => lifted && HeldCar() == null && (!body || body.velocity.magnitude < 2f) && !Jobs.Waits());
            int back = Jobs.PutBack - put;
            Check($"{id}: the vehicle is lifted", lifted && top >= 8f, $"{top:F1} m");
            Engine.StopAll();
            bool world = type == typeof(HospitalJobDispensor);
            if (JobNow() && taxi) yield return StuckTaxi(id);
            else if (JobNow() && goods && world) yield return StuckGoods(id, goods.gameObject);
            else if (JobNow() && goods) yield return SunkGoods(id, goods.gameObject);
            else Info($"DATA {id}: nothing left to lose, the tornado did it");
            yield return Wait(3f);
            Info($"DATA {id}: vehicle up {top:F1} m, {(Gone(_driven) ? "gone" : "there")}; goods up {goodsTop:F1} m, {(goods ? $"at {goods.transform.position}" : "gone")}, "
                 + $"put back {back} times; job {(JobNow() ? "running" : "over")}");
            if (!taxi) Check($"{id}: the goods are known and fly", known && goodsTop >= 5f, $"known {known}, {goodsTop:F1} m");
            if (JobNow())
            {
                if (goods) Check($"{id}: the goods can be reached", InsideWalls(goods.transform.position) && !Ground.Underground(
                    new V3(goods.transform.position.x, goods.transform.position.y + 1, goods.transform.position.z)), $"{goods.transform.position}");
                if (taxi) Check($"{id}: the job runs only with its taxi", !Gone(_driven));
                else if (!goods) Check($"{id}: without its goods the job is over", false, "still running");
                _mustSit = false;
                JobNow().QuitJob(LocalPc(0));
            }
            else Info($"DATA {id}: the job failed by itself");
            yield return Wait(4f);
            _mustSit = false;
            Check($"{id}: the job is over", !JobNow());
            Engine.End();
            // The world's ambulance, wrecked as the mod blows a vehicle up (by hand if the tornado left it whole).
            if (world)
            {
                Info($"DATA {id}: before the wreck {Cars(car, home)}; the tornado {(Gone(_driven) ? "wrecked it" : "left it whole")}");
                if (!Gone(_driven)) _driven.DestroyGameObject();
                yield return Wait(5f);
                Check($"{id}: the vehicle is wrecked", Gone(_driven));
                Info($"DATA {id}: after the wreck {Cars(car, home)}");
                // The game takes its part of the island away behind the player and brings it again, with all that stands there.
                yield return Teleport(Far);
                yield return Wait(10f);
                yield return Teleport(at);
                var there = new Outcome();
                yield return Until(() => StandsAt(stood), 20f, there);
                Check($"{id}: an ambulance stands at its place again after the player was away", there.Ok, $"{stood}, {Cars(car, home)}");
            }
            yield return Teleport(at);
            yield return TakeJob(id + " again", type, at);
            Check($"{id}: it can be started again", JobNow(), JobNow() ? JobNow().name : "none");
            if (world) Info($"DATA {id}: after starting again {Cars(car, home)}");
        }
    }
}
