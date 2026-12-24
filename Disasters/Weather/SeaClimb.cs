using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Weather
{
    /// <summary>Back aboard from the water. A boat's own button can be out of a swimmer's reach, so the whole hull offers the
    /// game's own way in while one of this PC's players swims at it.</summary>
    internal static class SeaClimb
    {
        private const float Every = 0.2f, Keep = 1f, Below = 1f, Offered = 1.5f;
        private const double Near = 4;

        // One for each local player at a hull. Its object is not a child of the boat: the boat's scripts, floats and mass
        // never see it.
        private sealed class Hull
        {
            internal ModPlayer Player;
            internal PlayerController Controller;
            internal WaveBoats.Boat Boat;
            internal GameObject Object;
            internal ModInteractable Interact;
            internal float Wanted;
        }

        private static readonly Dictionary<ModPlayer, Hull> Hulls = new Dictionary<ModPlayer, Hull>();
        private static readonly List<ModPlayer> Over = new List<ModPlayer>();
        private static float _next;
        private static bool _noMember;

        /// <summary>The player's "Climb aboard" while there is one, for the self-test.</summary>
        internal static ModInteractable Of(ModPlayer player) => Hulls.TryGetValue(player, out var hull) ? hull.Interact : null;

        /// <summary>In the physics step, after the people.</summary>
        internal static void Step()
        {
            if (Hulls.Count == 0 && SeaPeople.Count == 0) return;
            if (Tuning.WaveSwim < 0.5 || !WeatherModule.ActiveHere)
            {
                End();
                return;
            }
            if (_noMember) return;
            try
            {
                if (Time.fixedTime >= _next)
                {
                    _next = Time.fixedTime + Every;
                    Look();
                }
                foreach (var hull in Hulls.Values) Follow(hull);
            }
            catch (MissingFieldException e) { Lack(e); }
            catch (MissingMethodException e) { Lack(e); }
        }

        internal static void End()
        {
            foreach (var hull in Hulls.Values) Remove(hull);
            Hulls.Clear();
            _next = 0;
        }

        private static void Lack(Exception e)
        {
            _noMember = true;
            End();
            WeatherModule.Write.LogWarning("waves: no climbing aboard on this game version: " + e.Message);
        }

        private static void Look()
        {
            foreach (var (player, character, controller, _) in WaveBoats.Players)
            {
                var boat = Swims(player, character) ? Nearest(character) : null;
                Hulls.TryGetValue(player, out var hull);
                if (boat == null) continue;
                if (hull != null && (hull.Boat != boat || hull.Controller != controller || !hull.Object))
                {
                    Remove(hull);
                    Hulls.Remove(player);
                    hull = null;
                }
                if (hull == null) Hulls[player] = hull = Make(player, controller, boat);
                hull.Wanted = Time.fixedTime;
            }
            foreach (var hull in Hulls.Values)
                if (Time.fixedTime - hull.Wanted >= Keep)
                {
                    Remove(hull);
                    Over.Add(hull.Player);
                }
            foreach (var player in Over) Hulls.Remove(player);
            Over.Clear();
        }

        // Afloat and awake.
        private static bool Swims(ModPlayer player, PlayerCharacter character)
        {
            if (!SeaPeople.Floats(player) || !character) return false;
            var ragdoll = character.GetRagdollController();
            return ragdoll && ragdoll.IsActiveRagdoll();
        }

        private static bool Usable(WaveBoats.Boat boat) =>
            boat.Handed && boat.Points != null && boat.Vehicle && boat.Body && boat.Body.transform.up.y > 0.5f
            && !ModPhysics.IsClaimed(boat.Body);

        private static WaveBoats.Boat Nearest(PlayerCharacter character)
        {
            var hip = character.GetHipRigidbody();
            if (!hip) return null;
            WaveBoats.Boat nearest = null;
            double best = Near;
            foreach (var boat in WaveBoats.All)
            {
                if (!Usable(boat)) continue;
                var p = Quaternion.Inverse(boat.Body.rotation) * (hip.position - boat.Body.position);
                double off = PeopleRules.OffHull(new V3(p.x, p.y, p.z), boat.Low, boat.High);
                if (off > best) continue;
                nearest = boat;
                best = off;
            }
            return nearest;
        }

        private static Hull Make(ModPlayer player, PlayerController controller, WaveBoats.Boat boat)
        {
            var hull = new Hull { Player = player, Controller = controller, Boat = boat };
            var at = new GameObject("Disasters climb aboard") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            // Sized before it is anywhere in the physics world.
            at.SetActive(false);
            var low = new Vector3((float)boat.Low.X, (float)boat.Low.Y - Below, (float)boat.Low.Z);
            var high = new Vector3((float)boat.High.X, (float)boat.High.Y, (float)boat.High.Z);
            var box = at.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = (low + high) * 0.5f;
            box.size = high - low;
            hull.Object = at;
            Follow(hull);
            at.SetActive(true);
            hull.Interact = ModInteract.Add(WeatherModule.Mod, "climb aboard", at, who => Climb(hull, who), new ModInteractOptions
            {
                CanUse = who => May(hull, who),
                Prompt = _ => "Climb aboard",
                PriorityRange = Offered,
                Highlight = false,
            });
            return hull;
        }

        private static void Follow(Hull hull)
        {
            var body = hull.Boat.Body;
            if (body && hull.Object) hull.Object.transform.SetPositionAndRotation(body.position, body.rotation);
        }

        private static void Remove(Hull hull)
        {
            hull.Interact?.Dispose();
            if (hull.Object) Object.Destroy(hull.Object);
        }

        private static bool May(Hull hull, ModPlayer who)
        {
            if (who != hull.Player || !Usable(hull.Boat) || !hull.Controller) return false;
            return Swims(who, hull.Controller.GetPlayerCharacter()) && Seats(hull);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Seats(Hull hull)
        {
            var seats = hull.Boat.Vehicle.GetActionEnterExitInteract();
            return seats && seats.IsAvaliableToEnter(hull.Controller);
        }

        // The game's own request: as a client it goes to the host.
        private static void Climb(Hull hull, ModPlayer who)
        {
            if (May(hull, who)) Enter(hull);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Enter(Hull hull) => hull.Boat.Vehicle.GetActionEnterExitInteract().RequestEnter(hull.Controller);
    }
}
