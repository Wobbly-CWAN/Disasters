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
            _jobTimer = ModPatches.Group(this, "test job timer " + (++_groups), g => g.Patch(g.Method(typeof(JobMissionTimer), "OnServerUpdate"),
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

        /// <param name="variant">The asset of the job's route, or null for whichever comes next.</param>
        private IEnumerator TakeJob(string id, Type type, Vector3 at, string variant = null)
        {
            var dispenser = Object.FindObjectsOfType<JobDispensorBehaviour>()
                .Where(d => type.Name == Candidates.TypeName(d)).OrderBy(d => (d.transform.position - at).sqrMagnitude).FirstOrDefault();
            Check($"{id}: its place is loaded", dispenser);
            if (!dispenser) yield break;
            if (variant != null) Check($"{id}: it has the route the test wants", StartRoute(dispenser, variant));
            else dispenser.StartJob(LocalPc(0), null);
            yield return Until(() => JobNow(), 10f, new Outcome());
            yield return Wait(3f);
        }

        // Out of line: game 0.9.6.5 can't do this.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static bool StartRoute(JobDispensorBehaviour dispenser, string variant)
        {
            foreach (var route in dispenser.GetAllJobMissions())
                if (route.AssetGUID == variant) { dispenser.StartJob(route, null, LocalPc(0)); return true; }
            return false;
        }

        private static PlayerVehicle NearestCar(Vector3 at, bool occupied) =>
            ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && Candidates.Occupied(v) == occupied && ModInterop.As<PlayerVehicleRoad>(v) != null
                            && !Candidates.TrafficDriver(v))
                .OrderBy(v => (v.transform.position - at).sqrMagnitude).FirstOrDefault();

        // 400 m from the hospital: further than the game keeps loaded.
        private static readonly Vector3 Far = new Vector3(-11.84f, 41.63f, -336.25f);

        // The nearest roof too high to reach that is flat for so many metres to all sides, or null.
        private static Vector3? HighRoof(Vector3 near, float wide)
        {
            for (float far = 20f; far <= 160f; far += 5f)
                for (int turn = 0; turn < 24; turn++)
                {
                    var at = near + Quaternion.Euler(0f, turn * 15f, 0f) * Vector3.forward * far;
                    if (!Ground.Terrain(at.x, at.z, out var h)) continue;
                    float? level = null;
                    bool flat = true;
                    foreach (var side in new[] { Vector3.zero, Vector3.right, Vector3.left, Vector3.forward, Vector3.back, new Vector3(0.7f, 0f, 0.7f), new Vector3(-0.7f, 0f, 0.7f),
                                                 new Vector3(0.7f, 0f, -0.7f), new Vector3(-0.7f, 0f, -0.7f) })
                    {
                        if (!Physics.Raycast(new Vector3(at.x, (float)h + 80f, at.z) + side * wide, Vector3.down, out var hit, 76f, LayerMask.GetMask("Building"),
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

        private IEnumerator StuckTaxi(string id)
        {
            if (!_driven) yield break;
            var got = new RoofStay();
            yield return TornadoLifts(id, _driven.gameObject, got);
            if (!got.Lifted) yield break;
            yield return LieOnRoof(id, _driven, 4f, got);
            CameBack(id, "a taxi", got, 15f);
            _driven = got.Thing ? got.Thing.GetComponent<PlayerVehicle>() : null;
            Check($"{id}: its driver came with it and the job runs", JobNow() && _driven && Candidates.Occupied(_driven) && Presser.IsSeated == true
                  && (Character().GetPlayerPosition() - _driven.transform.position).magnitude < 6f && _driven.transform.up.y > 0.7f, $"player at {Character().GetPlayerPosition()}");
            yield return WreckTaxi(id);
        }

        private IEnumerator WreckTaxi(string id)
        {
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
            var station = Station;
            yield return Teleport(station + Vector3.right * 6f);
            yield return TakeJob(id, typeof(FireFighterJobDispensor), station);
            Check($"{id}: the job starts", JobNow(), JobNow() ? JobNow().name : "none");
            PlayerVehicle Nearest() => ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && v.GetComponentInChildren<FireTruckHose>())
                .OrderBy(v => (v.transform.position - station).sqrMagnitude).FirstOrDefault();
            var truck = Nearest();
            var first = truck;
            Check($"{id}: it stands at the station", truck && (truck.transform.position - station).magnitude < 8f, truck ? $"{truck.name} at {truck.transform.position}" : "none");
            if (!truck) yield break;
            if (!AimOpen(id, truck.transform.position, 110, 21, 12, new[] { Vector3.zero, Vector3.right * 4f, Vector3.left * 4f }, out var plan, out var meets)) yield break;
            // Driven out of the station.
            ObjectCatch.Unpin(truck);
            yield return Wait(0.5f);
            Shift(truck, OnGround(meets, 2f));
            yield return Wait(4f);
            if (truck) ObjectCatch.Unhold(truck.GetInstanceID());
            // Two more stand at the station, so the nearest one is only asked for when the game has put a copy in its place.
            station = meets;
            if (!truck || !truck.gameObject.activeInHierarchy) truck = Nearest();
            bool open = truck && (truck.transform.position - meets).magnitude < 6f;
            Check($"{id}: it stands in the open", open, $"{(truck ? $"{truck.name} at {truck.transform.position}" : "none")}, {(first == truck ? "the same one" : "another one")}, wanted {meets}");
            if (!open) yield break;
            var got = new RoofStay();
            Begin(plan);
            yield return TornadoLifts(id, truck.gameObject, got);
            if (!got.Lifted) yield break;
            truck = got.Thing.GetComponent<PlayerVehicle>();
            yield return LieOnRoof(id, truck, 5.5f, got);
            CameBack(id, "a fire engine", got, 15f);
            Check($"{id}: it stands on its wheels", truck && truck.transform.up.y > 0.7f);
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
            var places = Ambulances().Select(v => v.transform.position).ToList();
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
            bool world = type == typeof(HospitalJobDispensor);
            // On a roof: Mode = jobs2.
            if (JobNow() && taxi) { Engine.StopAll(); yield return WreckTaxi(id); }
            else if (JobNow() && goods && world) Engine.StopAll();
            else if (JobNow() && goods) { Engine.StopAll(); yield return SunkGoods(id, goods.gameObject); }
            else Info($"DATA {id}: nothing left to lose, the tornado did it");
            Engine.StopAll();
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
                Info($"DATA {id}: before the wreck {Names(Ambulances())}; the tornado {(Gone(_driven) ? "wrecked it" : "left it whole")}");
                if (!Gone(_driven)) _driven.DestroyGameObject();
                yield return Wait(5f);
                foreach (var other in Ambulances()) other.DestroyGameObject();
                yield return Wait(1f);
                Check($"{id}: the vehicle is wrecked", Gone(_driven));
                Info($"DATA {id}: after the wreck {Names(Ambulances())}");
                // The game takes its part of the island away behind the player and brings it again, with all that stands there.
                yield return Teleport(Far);
                yield return Wait(10f);
                yield return Teleport(at);
                var there = new Outcome();
                yield return Until(() => AllStand(places), 20f, there);
                Check($"{id}: the ambulances stand at their places again after the player was away", there.Ok, Names(Ambulances()));
            }
            yield return Teleport(at);
            yield return TakeJob(id + " again", type, at);
            Check($"{id}: it can be started again", JobNow(), JobNow() ? JobNow().name : "none");
            if (world) Info($"DATA {id}: after starting again {Names(Ambulances())}");
        }
    }
}
