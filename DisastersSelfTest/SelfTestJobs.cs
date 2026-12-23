// Mode = jobs: pizza delivery, the hospital job and taxi, each started by the game's own start, a tornado over its vehicle and goods, then
// given up and started again. Ten minutes at most: what doesn't fit is skipped and says so. Test copies only.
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
        private const float JobsMost = 600f, JobNeeds = 170f;

        private static JobMission JobNow()
        {
            var employment = LocalPc(0).GetPlayerControllerEmployment();
            return employment ? employment.GetActiveJob() : null;
        }

        private IEnumerator JobsRun()
        {
            yield return Ready();
            HookLog(null);
            float began = Time.time;
            // Its clock runs out while the tornado is still on its way.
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
                if (Time.time - began + JobNeeds > JobsMost) { Skip("B300 " + job.Name, "no time left in the ten minutes"); continue; }
                yield return Guard("B300 " + job.Name, OneJob("B300 " + job.Name, job.Dispenser, job.At, job.Name == "taxi"), JobNeeds);
                if (JobNow()) JobNow().QuitJob(LocalPc(0));
                yield return DrivenDone();
            }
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
                _driven = NearestCar(Character().GetPlayerPosition(), true);
            }
            if (!_driven) { Check($"{id}: the vehicle with the player in it", false); yield break; }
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
            bool lifted = false, known = false;
            int put = Jobs.PutBack;
            Engine.Start(plan, _lead);
            yield return Watching(50f, () =>
            {
                if (body) top = Mathf.Max(top, body.worldCenterOfMass.y - from);
                var held = HeldCar();
                lifted |= held != null && held.Lifted;
                if (!goods) return;
                goodsTop = Mathf.Max(goodsTop, goods.transform.position.y - goodsFrom);
                known |= Jobs.IsGoods(goods.GetComponent<WorldDynamicObject>());
            }, () => lifted && HeldCar() == null && (!body || body.velocity.magnitude < 2f) && !Jobs.Waits(Engine.Clock.Now));
            int back = Jobs.PutBack - put;
            Check($"{id}: the vehicle is lifted", lifted && top >= 8f, $"{top:F1} m");
            Engine.StopAll();
            yield return Wait(10f);
            Info($"DATA {id}: vehicle up {top:F1} m, {(Gone(_driven) ? "gone" : "there")}; goods up {goodsTop:F1} m, {(goods ? $"at {goods.transform.position}" : "gone")}, "
                 + $"put back {back} times; job {(JobNow() ? "running" : "over")}");
            if (!taxi) Check($"{id}: the goods are known and fly", known && goodsTop >= 5f, $"known {known}, {goodsTop:F1} m");
            if (JobNow())
            {
                if (goods) Check($"{id}: the goods can be reached", InsideWalls(goods.transform.position) && !Ground.Underground(
                    new V3(goods.transform.position.x, goods.transform.position.y + 1, goods.transform.position.z)), $"{goods.transform.position}");
                if (taxi) Check($"{id}: the job runs only with its taxi", !Gone(_driven));
                else if (!goods) Check($"{id}: without its goods the job is over", false, "still running");
                JobNow().QuitJob(LocalPc(0));
            }
            else Info($"DATA {id}: the job failed by itself");
            yield return Wait(4f);
            Check($"{id}: the job is over", !JobNow());
            Engine.End();
            // The world's ambulance, wrecked as the mod blows a vehicle up (by hand if the tornado left it whole).
            bool world = type == typeof(HospitalJobDispensor);
            if (world)
            {
                Info($"DATA {id}: before the wreck {Cars(car, home)}; the tornado {(Gone(_driven) ? "wrecked it" : "left it whole")}");
                if (!Gone(_driven)) _driven.DestroyGameObject();
                yield return Wait(5f);
                Check($"{id}: the vehicle is wrecked", Gone(_driven));
                Info($"DATA {id}: after the wreck {Cars(car, home)}");
            }
            yield return Teleport(at);
            yield return TakeJob(id + " again", type, at);
            Check($"{id}: it can be started again", JobNow(), JobNow() ? JobNow().name : "none");
            if (world) Info($"DATA {id}: after starting again {Cars(car, home)}");
        }
    }
}
