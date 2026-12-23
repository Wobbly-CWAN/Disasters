using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>The jobs the players are on, and the goods of delivery jobs, which fly and are never left where nobody gets
    /// to.</summary>
    internal static class Jobs
    {
        private const double FindEvery = 1, LookEvery = 0.25;
        private const float Below = 3f;

        private sealed class Cargo
        {
            internal WorldDynamicObject Owner;
            internal Rigidbody Main;
            internal readonly CargoWatch Watch = new CargoWatch();
        }

        private static readonly Dictionary<int, Cargo> Goods = new Dictionary<int, Cargo>();
        private static readonly List<int> Gone = new List<int>();
        private static readonly List<JobMission> Active = new List<JobMission>();
        private static double _nextFind, _nextLook;

        /// <summary>For the self-test: how often something was put back.</summary>
        internal static int PutBack { get; private set; }

        private static void Read()
        {
            Active.Clear();
            var players = Net.Players;
            for (int i = 0; i < players.Count; i++)
            {
                var controller = ModInterop.As<PlayerController>(players[i].GameController);
                if (!controller) continue;
                var employment = controller.GetPlayerControllerEmployment();
                var job = employment ? employment.GetActiveJob() : null;
                if (job && !Active.Contains(job)) Active.Add(job);
            }
        }

        private static JobKind Of(JobMission job)
        {
            var dispenser = job.GetJobDispensor();
            return JobRules.Of(new JobFacts
            {
                Name = Candidates.TypeName(job),
                Allowed = Settings.DuringJobs.Value,
                Timed = job.GetComponent<JobMissionTimer>(),
                MayQuit = job.IsAllowedToQuit(),
                // Only a story task that wants this very job listens there, and while it does the place gives out no other job.
                Story = dispenser && dispenser.onClientJobCompleted != null,
            });
        }

        /// <summary>The strictest of the jobs the players are on.</summary>
        internal static JobKind Now()
        {
            Read();
            var kind = JobKind.None;
            foreach (var job in Active) kind = JobRules.Stricter(kind, Of(job));
            return kind;
        }

        internal static string Debug()
        {
            var kind = Now();
            return $"jobs: {kind}" + (Active.Count == 0 ? "" : $" ({string.Join(", ", Active.ConvertAll(j => Candidates.TypeName(j)))})") + $", goods {Goods.Count}, put back {PutBack}";
        }

        internal static bool IsGoods(WorldDynamicObject owner) => Goods.ContainsKey(owner.GetInstanceID());

        /// <summary>A delivery job marks its goods with this, some of them before they are known here.</summary>
        internal static bool MayBeGoods(WorldDynamicObject owner) => owner.GetComponent<GrabStat>();

        /// <summary>It lies in or on a vehicle, which carries it.</summary>
        internal static bool InVehicle(Rigidbody body) =>
            Under(body, LayerMask.GetMask("Vehicle"), Below, out var hit) && hit.collider.GetComponentInParent<PlayerVehicle>();

        // The closest thing below that isn't the body itself.
        private static bool Under(Rigidbody body, int mask, float reach, out RaycastHit closest)
        {
            closest = default;
            bool any = false;
            foreach (var hit in Physics.RaycastAll(body.worldCenterOfMass, Vector3.down, reach, mask, QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider || hit.collider.attachedRigidbody == body || (any && hit.distance >= closest.distance)) continue;
                closest = hit;
                any = true;
            }
            return any;
        }

        private static bool Delivering()
        {
            Read();
            foreach (var job in Active)
                if (ModInterop.As<DeliveryJobMission>(job) != null && Of(job) == JobKind.Good) return true;
            return false;
        }

        // The game gives each of a delivery's goods a grab counter and an icon in the world. Nothing else loose has both.
        private static void Find()
        {
            if (!Delivering()) return;
            foreach (var mark in Object.FindObjectsOfType<GrabStat>())
            {
                if (!mark.GetComponent<WorldIcon>()) continue;
                var owner = mark.GetComponent<WorldDynamicObject>();
                var main = mark.GetComponent<Rigidbody>();
                if (owner && main && !Goods.ContainsKey(owner.GetInstanceID())) Goods[owner.GetInstanceID()] = new Cargo { Owner = owner, Main = main };
            }
        }

        /// <summary>In the physics step, while a tornado is there or something is still coming down.</summary>
        internal static void Step(double now, bool tornado)
        {
            if (tornado && now >= _nextFind)
            {
                _nextFind = now + FindEvery;
                Find();
            }
            if (Goods.Count == 0 || now < _nextLook) return;
            _nextLook = now + LookEvery;
            Gone.Clear();
            foreach (var pair in Goods)
            {
                var goods = pair.Value;
                // Delivered, eaten by the sea, or its job is over.
                if (!goods.Owner || !goods.Main || !goods.Owner.gameObject.activeInHierarchy) { Gone.Add(pair.Key); continue; }
                Look(goods, now, tornado);
            }
            foreach (int id in Gone) Goods.Remove(id);
        }

        private static void Look(Cargo goods, double now, bool tornado)
        {
            var body = goods.Main;
            var com = body.worldCenterOfMass;
            var at = new V3(com.x, com.y, com.z);
            var loose = goods.Owner.GetComponentInChildren<DynamicObject>();
            bool inside = InVehicle(body);
            if (!goods.Watch.Look(new CargoLook
            {
                Now = now, At = at, Speed = body.velocity.magnitude, Tornado = tornado,
                InVehicle = inside, Supported = Under(body, Ground.Solid, inside ? Below * 2 : Below, out _),
                Grabbed = loose && loose.HasGrabbers(),
                PlayerNear = AnyoneNear(com),
                OverGround = Ground.Terrain(com.x, com.z, out var ground) ? com.y - ground : double.NaN,
                OutsideWalls = Borders.Outside(at),
            })) return;
            var home = goods.Watch.Home;
            var move = new Vector3((float)home.X, (float)home.Y + 0.5f, (float)home.Z) - com;
            body.velocity = body.angularVelocity = Vector3.zero;
            // All of it by the same way: jelly is two bodies on a joint.
            foreach (var part in goods.Owner.GetComponentsInChildren<Rigidbody>())
            {
                part.velocity = part.angularVelocity = Vector3.zero;
                if (part != body && !part.transform.IsChildOf(body.transform)) part.transform.position += move;
            }
            body.transform.position += move;
            PutBack++;
            Plugin.Write.LogInfo($"{goods.Owner.gameObject.name} was out of reach at {com}, put back to {home.X:F0}, {home.Y:F0}, {home.Z:F0}");
        }

        private static bool AnyoneNear(Vector3 at)
        {
            foreach (var player in Net.LocalPlayers)
                if (player.Position is Vector3 p && Vector3.Distance(p, at) <= CargoWatch.Near) return true;
            return false;
        }

        /// <summary>Something thrown isn't down yet where a player gets to it.</summary>
        internal static bool Waits(double now)
        {
            foreach (var goods in Goods.Values)
                if (goods.Owner && goods.Watch.Waits(now)) return true;
            return false;
        }

        internal static void Forget()
        {
            Goods.Clear();
            Active.Clear();
            PutBack = 0;
            _nextFind = _nextLook = 0;
        }
    }
}
