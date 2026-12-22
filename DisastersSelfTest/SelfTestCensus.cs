// Slice 1c's census (Mode = census): every loose body near five places and beside an active job, with the rule slice 4a
// would keep or skip it by. It reads only; the player is moved there so the world loads. Run it on a copy of a save.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using Disasters;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const float CensusRadius = 150f, NearRadius = 40f, RoofReach = 60f;

        // Review M13.
        private static readonly string[] Precious = { "MoneyBag", "MuseumArtifact", "GUIDComponent", "HandTool", "Bomb" };
        private static readonly string[] Allowed =
        {
            "DynamicObject", "DestructableDynamicObject", "WorldDynamicObject", "HawkTransformSync", "ToolChunkSorter", "GrabStat",
            "VanishComponent", "WobblySurfaceMaterial", "Food", "PropColour", "PropColourSelection", "BaseParticle", "WaterObject",
            "Umbrella", "PlayImpactOnMove", "PlayImpactOnGrab", "DynamicObjectImpactMovementSound", "RespawnPropWhenDestroyed",
        };
        // Plan v1 1.1.
        private static readonly string[] Puzzle = { "PuzzleKeyOrb", "PuzzleFallingFloorDynamic", "Wire", "ToxicBarrel", "PortableHosePipe" };
        private static readonly string[] Rides = { "PlayerTrain", "PlayerTrainCart", "PlayerBumperCar", "PlayerBumperBoat", "PlayerBobSled", "PlayerFrog" };
        private static readonly string[] PlayerParts = { "PlayerCharacter", "RagdollPart" };

        private static string TypeName(Component c)
        {
#if NET6_0_OR_GREATER
            return c.GetIl2CppType().Name;
#else
            return c.GetType().Name;
#endif
        }

        // The script's name and its base classes'.
        private static IEnumerable<string> Lineage(Component c)
        {
#if NET6_0_OR_GREATER
            for (var t = c.GetIl2CppType(); t != null && t.Name != "MonoBehaviour"; t = t.BaseType) yield return t.Name;
#else
            for (var t = c.GetType(); t != null && t != typeof(MonoBehaviour); t = t.BaseType) yield return t.Name;
#endif
        }

        private static List<MonoBehaviour> Below(Component c) => c.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m).ToList();
        private static List<MonoBehaviour> Above(Component c) => c.GetComponentsInParent<MonoBehaviour>(true).Where(m => m).ToList();
        private static string Names(IEnumerable<MonoBehaviour> scripts) => string.Join("+", scripts.Select(TypeName).Distinct().OrderBy(n => n, StringComparer.Ordinal));
        private static bool Has(IEnumerable<MonoBehaviour> scripts, string[] names) => scripts.Any(s => Lineage(s).Any(names.Contains));
        private static string Clean(string s) => s.Replace('\t', ' ').Replace('\n', ' ');

        private static bool Roofed(Rigidbody body, Transform root)
        {
            int mask = LayerMask.GetMask("Building", "World", "WorldLarge", "Road", "Terrain");
            foreach (var hit in Physics.RaycastAll(body.worldCenterOfMass, Vector3.up, RoofReach, mask, QueryTriggerInteraction.Ignore))
            {
                var c = hit.collider;
                if (c && !c.attachedRigidbody && !c.GetComponent<TerrainCollider>() && !c.transform.IsChildOf(root)) return true;
            }
            return false;
        }

        private static bool Foreign(Joint joint, WorldDynamicObject owner)
        {
            var other = joint.connectedBody;
            if (!other || other.isKinematic) return true;
            var theirs = other.GetComponentInParent<WorldDynamicObject>();
            return theirs && theirs != owner;
        }

        private IEnumerator Census()
        {
            Check("C0 the world is the island", ModWorld.Kind == WorldKind.Island, ModWorld.Kind.ToString());
            yield return Wait(5f);
            var spawn = Character().GetPlayerPosition();
            var places = new[]
            {
                // The game's own teleport places, but the spawn.
                new KeyValuePair<string, Vector3>("spawn", spawn),
                new KeyValuePair<string, Vector3>("city", new Vector3(-315.3f, 41.94f, -166.42f)),
                new KeyValuePair<string, Vector3>("docks", new Vector3(-729.71f, 12.64f, -536.91f)),
                new KeyValuePair<string, Vector3>("farm", new Vector3(-1023.61f, 59.31f, 364.27f)),
                new KeyValuePair<string, Vector3>("airport", new Vector3(-182.78f, 249.23f, 661.13f)),
            };
            foreach (var place in places)
                yield return Guard("C " + place.Key, Place(place.Key, place.Value), 150f);
            yield return Guard("C job", Job(new Vector3(-11.84f, 41.63f, -336.25f)), 180f);
        }

        private IEnumerator MoveTo(Vector3 at)
        {
            var character = Character();
            character.SetPlayerPositionAndRotation(at + Vector3.up * 1.5f, character.GetPlayerRotation(), true);
            yield return Wait(15f);
        }

        private IEnumerator Place(string name, Vector3 at)
        {
            if (name != "spawn") yield return MoveTo(at);
            var traffic = new List<int>();
            for (int i = 0; i < 60; i++)
            {
                traffic.Add(UnitySingleton<TrafficManager>.Instance.GetTrafficCount());
                yield return Wait(1f);
            }
            Take(name, traffic);
        }

        private IEnumerator Job(Vector3 at)
        {
            yield return MoveTo(at);
            var controller = LocalPc(0);
            var employment = controller.GetPlayerControllerEmployment();
            var here = Character().GetPlayerPosition();
            var dispensers = Object.FindObjectsOfType<JobDispensorBehaviour>()
                .OrderBy(d => (d.transform.position - here).sqrMagnitude).Take(4).ToList();
            Info($"DATA census job dispensers: {string.Join(", ", dispensers.Select(d => $"{d.name} {(d.transform.position - here).magnitude:F0} m"))}");
            foreach (var dispenser in dispensers)
            {
                dispenser.StartJob(controller, null);
                var started = new Outcome();
                yield return Until(() => employment.GetActiveJob(), 10f, started);
                if (started.Ok) break;
            }
            var job = employment.GetActiveJob();
            Check("C a job is active", job, job ? job.name : "none started");
            if (!job) yield break;
            yield return Wait(10f);
            var traffic = new List<int> { UnitySingleton<TrafficManager>.Instance.GetTrafficCount() };
            Take("job", traffic);
            employment.RequestQuitJob(false);
            yield return Wait(3f);
        }

        private void Take(string place, List<int> traffic)
        {
            var player = Character().GetPlayerPosition();
            var held = new Dictionary<int, List<string>>();
            foreach (var joint in Object.FindObjectsOfType<Joint>())
            {
                if (!joint.connectedBody) continue;
                int id = joint.connectedBody.GetInstanceID();
                if (!held.TryGetValue(id, out var list)) held[id] = list = new List<string>();
                list.Add($"{joint.name}:{joint.GetType().Name}");
            }
            var job = LocalPc(0).GetPlayerControllerEmployment().GetActiveJob();

            var table = new StringBuilder("place\trule\tdist\tobject\tbody\tlayer\tkinematic\tsceneChange\tjoints\theldByOthers\troof\tnotAllowed\tscripts\tvehicle\n");
            var seen = new HashSet<int>();
            var kept = new HashSet<int>();
            var near = new HashSet<int>();
            int bodies = 0;
            foreach (var body in Object.FindObjectsOfType<Rigidbody>())
            {
                if (body.isKinematic) continue;
                var p = body.position;
                float d = new Vector2(p.x - player.x, p.z - player.z).magnitude;
                if (d > CensusRadius) continue;
                bodies++;
                var owner = body.GetComponentInParent<WorldDynamicObject>();
                var vehicle = body.GetComponentInParent<PlayerVehicle>();
                var root = owner ? owner.transform : body.transform;
                var parents = Above(body);
                var scripts = owner ? Below(owner) : Below(body);
                // Only what sits on a loose thing counts against the list: a child object's scripts included.
                var outside = scripts.Select(TypeName).Where(n => !Allowed.Contains(n)).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
                var joints = body.GetComponentsInChildren<Joint>();
                var dynamic = body.GetComponentInParent<DynamicObject>();
                bool roof = Roofed(body, root);
                string about = "";
                if (vehicle)
                {
                    var seats = vehicle.GetActionEnterExitInteract();
                    var ai = vehicle.GetComponentInChildren<PlayerVehicleRoadAI>();
                    about = $"{(ai && ai.enabled ? "traffic" : "parked")} inside={(seats ? seats.GetControllersInVehicleCount() : -1)} " +
                            $"locked={vehicle.IsLockedMovement()} movementLockChild={vehicle.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Movement Lock")}";
                }

                string rule;
                if (Has(parents, PlayerParts)) rule = "skip: player";
                else if (!owner) rule = "skip: no WorldDynamicObject";
                else if (Has(parents, Rides)) rule = "skip: ride or rail";
                else if (vehicle)
                {
                    var seats = vehicle.GetActionEnterExitInteract();
                    if (seats && seats.GetControllersInVehicleCount() > 0) rule = "skip: occupied vehicle";
                    else if (vehicle.IsLockedMovement()) rule = "skip: locked vehicle";
                    else if (job && !(about.StartsWith("traffic"))) rule = "skip: parked vehicle during a job";
                    else rule = roof ? "skip: under a roof" : "keep: vehicle";
                }
                else if (dynamic && dynamic.HasGrabbers()) rule = "skip: held";
                else if (!owner.IsAllowedSceneChange()) rule = "skip: protected by the game";
                else if (Has(scripts, Precious)) rule = "skip: precious (M13)";
                else if (Has(parents, Puzzle)) rule = "skip: puzzle or utility";
                else if (owner.GetComponentsInChildren<Joint>().Any(j => Foreign(j, owner))) rule = "skip: attached";
                else if (roof) rule = "skip: under a roof";
                else if (outside.Count > 0) rule = "skip: not on the allowlist";
                else if (job) rule = "skip: prop during a job (M16)";
                else rule = "keep: loose prop";

                held.TryGetValue(body.GetInstanceID(), out var holders);
                table.Append(string.Join("\t", place, rule, d.ToString("F1"), Clean(root.name) + "#" + root.GetInstanceID(), Clean(body.name),
                    LayerMask.LayerToName(body.gameObject.layer), body.isKinematic, owner ? owner.IsAllowedSceneChange().ToString() : "-",
                    Clean(string.Join(",", joints.Select(j => $"{j.GetType().Name}>{(j.connectedBody ? j.connectedBody.name + (j.connectedBody.isKinematic ? "(kinematic)" : "") : "world")}"))),
                    Clean(holders == null ? "" : string.Join(",", holders)), roof, string.Join("+", outside), Names(scripts), about)).Append('\n');
                seen.Add(root.GetInstanceID());
                if (rule.StartsWith("keep"))
                {
                    kept.Add(root.GetInstanceID());
                    if (d <= NearRadius) near.Add(root.GetInstanceID());
                }
            }

            // Every vehicle the game knows of, loaded near here, whether or not it has a free body.
            var vehicles = new StringBuilder("place\tdist\tname\tactive\tlocked\tkinematic\tscripts\n");
            foreach (var v in ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles()))
            {
                if (!v) continue;
                var p = v.transform.position;
                float d = new Vector2(p.x - player.x, p.z - player.z).magnitude;
                if (d > CensusRadius) continue;
                var body = v.GetComponentInChildren<Rigidbody>();
                vehicles.Append(string.Join("\t", place, d.ToString("F1"), Clean(v.name), v.gameObject.activeInHierarchy, v.IsLockedMovement(),
                    body ? body.isKinematic.ToString() : "-", Names(v.GetComponents<MonoBehaviour>()))).Append('\n');
            }

            // People and animals, for a later slice.
            var people = new StringBuilder("place\tkind\tdist\tname\tscripts\n");
            foreach (var c in Object.FindObjectsOfType<MonoBehaviour>())
            {
                var type = TypeName(c);
                if (type != "PlayerNPCController" && type != "AnimalAi") continue;
                var p = c.transform.position;
                float d = new Vector2(p.x - player.x, p.z - player.z).magnitude;
                if (d <= CensusRadius) people.Append(string.Join("\t", place, type, d.ToString("F1"), Clean(c.name), Names(c.GetComponents<MonoBehaviour>()))).Append('\n');
            }

            var folder = Path.Combine(Paths.GameRootPath, "DisastersSelfTest-shots");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, $"census-{place}-bodies.tsv"), table.ToString());
            File.WriteAllText(Path.Combine(folder, $"census-{place}-vehicles.tsv"), vehicles.ToString());
            File.WriteAllText(Path.Combine(folder, $"census-{place}-people.tsv"), people.ToString());
            Info($"DATA census {place} player={player} bodies={bodies} objects={seen.Count} liftable={kept.Count} liftableWithin40={near.Count} " +
                 $"traffic min={traffic.Min()} max={traffic.Max()} mean={traffic.Average():F1} job={(job ? job.name : "none")}");
            Check($"C {place}: the census is written", bodies > 0, $"{bodies} bodies, {seen.Count} objects");
        }
    }
}
