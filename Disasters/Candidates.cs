using System;
using System.Collections.Generic;
using System.Linq;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters
{
    /// <summary>Reads an object in the world into the facts <see cref="CatchRules"/> judges.</summary>
    internal static class Candidates
    {
        private const float RoofReach = 60f;
        private const double RoofKeeps = 1, JointsKeep = 2;

        private sealed class Scripts
        {
            internal HashSet<string> Above, Below, Own;
        }

        // By the object's instance ID: scripts don't change, so they are read once.
        private static readonly Dictionary<int, Scripts> Read = new Dictionary<int, Scripts>();
        private static readonly Dictionary<int, (double At, bool Under)> Roofs = new Dictionary<int, (double, bool)>();
        // Bodies held by a joint on something else, those a player's hand holds and those a player sits on.
        private static readonly HashSet<int> HeldByJoint = new HashSet<int>(), HeldByPlayer = new HashSet<int>(),
                                             SatOn = new HashSet<int>();
        private static double _nextJoints;

        /// <summary>A swap copy's instance ID to the name its original was judged by: a copy has its prefab's name, which
        /// can differ.</summary>
        internal static readonly Dictionary<int, string> KnownAs = new Dictionary<int, string>();
        /// <summary>How often each reason kept something where it was, for the log.</summary>
        internal static readonly SortedDictionary<string, int> Refused = new SortedDictionary<string, int>(StringComparer.Ordinal);

        /// <summary>The names of scripts that kept something loose on the ground, for the log.</summary>
        internal static readonly SortedSet<string> Unknown = new SortedSet<string>(StringComparer.Ordinal);
        /// <summary>The names of things kept on the ground for not being on the harmless list, for the log.</summary>
        internal static readonly SortedSet<string> Unlisted = new SortedSet<string>(StringComparer.Ordinal);

        internal static void Forget()
        {
            Read.Clear();
            Roofs.Clear();
            HeldByJoint.Clear();
            HeldByPlayer.Clear();
            SatOn.Clear();
            Unknown.Clear();
            Unlisted.Clear();
            KnownAs.Clear();
            Refused.Clear();
            _nextJoints = 0;
        }

        private static string TypeName(Component c)
        {
#if NET6_0_OR_GREATER
            return c.GetIl2CppType().Name;
#else
            return c.GetType().Name;
#endif
        }

        // The script's name and its base classes'.
        private static void AddLineage(Component c, HashSet<string> into)
        {
#if NET6_0_OR_GREATER
            for (var t = c.GetIl2CppType(); t != null && t.Name != "MonoBehaviour"; t = t.BaseType) into.Add(t.Name);
#else
            for (var t = c.GetType(); t != null && t != typeof(MonoBehaviour); t = t.BaseType) into.Add(t.Name);
#endif
        }

        private static Scripts ScriptsOf(WorldDynamicObject owner)
        {
            int id = owner.GetInstanceID();
            if (Read.TryGetValue(id, out var scripts)) return scripts;
            scripts = new Scripts { Above = new HashSet<string>(), Below = new HashSet<string>(), Own = new HashSet<string>() };
            foreach (var m in owner.GetComponentsInParent<MonoBehaviour>(true))
                if (m) AddLineage(m, scripts.Above);
            foreach (var m in owner.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (!m) continue;
                AddLineage(m, scripts.Below);
                scripts.Own.Add(TypeName(m));
            }
            return Read[id] = scripts;
        }

        internal static bool JointsDue(double now) => now >= _nextJoints;

        /// <summary>Looks at who and what holds what, every two seconds. The look round calls it in a step of its own.</summary>
        internal static void Joints(double now)
        {
            if (now < _nextJoints) return;
            _nextJoints = now + JointsKeep;
            HeldByJoint.Clear();
            HeldByPlayer.Clear();
            SatOn.Clear();
            foreach (var joint in Object.FindObjectsOfType<Joint>())
            {
                var other = joint.connectedBody;
                if (!other) continue;
                if (joint.GetComponentInParent<PlayerCharacter>())
                {
                    (joint.GetComponent<PlayerAttach>() ? SatOn : HeldByPlayer).Add(other.GetInstanceID());
                    continue;
                }
                // A keyhole's joint holds its key from outside the key: the holder need not be a loose thing itself.
                var theirs = other.GetComponentInParent<WorldDynamicObject>();
                if (theirs && joint.GetComponentInParent<WorldDynamicObject>() != theirs) HeldByJoint.Add(other.GetInstanceID());
            }
        }

        private static bool JointOut(WorldDynamicObject owner)
        {
            foreach (var joint in owner.GetComponentsInChildren<Joint>())
            {
                var other = joint.connectedBody;
                if (!other || other.isKinematic) return true;
                var theirs = other.GetComponentInParent<WorldDynamicObject>();
                if (theirs && theirs != owner) return true;
            }
            return false;
        }

        /// <summary>The driver script of a traffic car nobody has ever driven, or null.</summary>
        internal static PlayerVehicleRoadAI TrafficDriver(PlayerVehicle vehicle)
        {
            var ai = vehicle.GetComponentInChildren<PlayerVehicleRoadAI>();
            var owner = vehicle.GetWorldDynamicObject();
            return ai && ai.enabled && owner && !owner.IsMoveSceneOnChunkChanged() && !vehicle.IsPersonalVehicle() ? ai : null;
        }

        internal static bool Occupied(PlayerVehicle vehicle)
        {
            var seats = vehicle.GetActionEnterExitInteract();
            return seats && seats.GetControllersInVehicleCount() > 0;
        }

        internal static bool AnyJob()
        {
            var players = Net.Players;
            for (int i = 0; i < players.Count; i++)
            {
                var controller = ModInterop.As<PlayerController>(players[i].GameController);
                if (!controller) continue;
                var employment = controller.GetPlayerControllerEmployment();
                if (employment && employment.GetActiveJob()) return true;
            }
            return false;
        }

        /// <param name="main">The object's main body.</param>
        /// <param name="vehicle">The vehicle it is, or null.</param>
        internal static Verdict Judge(WorldDynamicObject owner, Rigidbody main, PlayerVehicle vehicle, bool anyJob, double now)
        {
            var scripts = ScriptsOf(owner);
            int id = owner.GetInstanceID();
            bool copy = KnownAs.TryGetValue(id, out var was);
            var facts = new ObjectFacts
            {
                Name = copy ? was : owner.gameObject.name,
                WorldsOwn = owner.IsAllowedToBeReplaced() || copy,
                Kinematic = main.isKinematic,
                Above = scripts.Above,
                Below = scripts.Below,
                Own = scripts.Own,
                AnyJob = anyJob,
            };
            if (vehicle)
            {
                facts.Vehicle = true;
                facts.Occupied = Occupied(vehicle);
                facts.NoKnockout = facts.Occupied && PlayerCatch.NoKnockout.On(now);
                // The game's own pin of a parked vehicle reads as locked too, until our hold has taken it off.
                facts.Locked = ObjectCatch.Holding(vehicle) && vehicle.IsLockedMovement();
                facts.Traffic = TrafficDriver(vehicle);
            }
            else
            {
                var loose = owner.GetComponentInChildren<DynamicObject>();
                facts.Grabbed = loose && loose.HasGrabbers();
                facts.SceneChangeAllowed = owner.IsAllowedSceneChange();
                facts.JointOut = JointOut(owner);
                facts.JointIn = HeldByJoint.Contains(main.GetInstanceID());
            }
            facts.HeldByPlayer = CatchRules.PlayerHolds(HeldByPlayer.Contains(main.GetInstanceID()),
                                                        SatOn.Contains(main.GetInstanceID()), facts.Occupied);
            var verdict = CatchRules.Judge(facts);
            if (verdict == Verdict.UnknownScript) Unknown.UnionWith(facts.Own.Where(n => !CatchRules.Allowed.Contains(n)));
            if (verdict == Verdict.UnknownProp) Unlisted.Add(CatchRules.Plain(facts.Name));
            if (!CatchRules.Takes(verdict)) Refuse(verdict.ToString(), facts.Vehicle);
            return verdict;
        }

        internal static void Refuse(string why, bool vehicle)
        {
            if (vehicle) why += " vehicle";
            Refused.TryGetValue(why, out int n);
            Refused[why] = n + 1;
        }

        /// <summary>Whether whoever is aboard is under cover, by the players' own rule, taken at the vehicle's centre.</summary>
        internal static string Shelter(WorldDynamicObject owner, Rigidbody main, double now)
        {
            var at = main.worldCenterOfMass;
            return PlayerRules.Signal(Roofed(owner, main, now) ? PlayerRules.RoofRaysNeeded : 0,
                                         Ground.InAmbient(at), Ground.InTunnel(at));
        }

        /// <summary>One ray up: anything solid that isn't loose or a tree is a roof.</summary>
        internal static bool Roofed(WorldDynamicObject owner, Rigidbody main, double now)
        {
            int id = owner.GetInstanceID();
            if (Roofs.TryGetValue(id, out var known) && now - known.At < RoofKeeps) return known.Under;
            int mask = LayerMask.GetMask("Building", "World", "WorldLarge", "Road", "Terrain");
            bool under = false;
            // Not owner.transform: the game's class hides it with a field that is null until the object is networked.
            var self = owner.gameObject.transform;
            foreach (var hit in Physics.RaycastAll(main.worldCenterOfMass, Vector3.up, RoofReach, mask, QueryTriggerInteraction.Ignore))
            {
                var c = hit.collider;
                if (!c || c.attachedRigidbody || c.GetComponent<TerrainCollider>() || c.transform.IsChildOf(self)) continue;
                under = true;
                break;
            }
            Roofs[id] = (now, under);
            return under;
        }
    }
}
