using System;
using System.Collections.Generic;
using Disasters.Weather;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Water
{
    /// <summary>A swimmer can't jump, so what floats level and holds a person offers a hop onto it.</summary>
    internal static class ClimbOn
    {
        private const float Every = 0.2f, Keep = 1f, Below = 1f, Offered = 2.5f;
        private const float Level = 0.906f; // 25 degrees

        private sealed class Offer
        {
            internal ModPlayer Player;
            internal PlayerController Controller;
            internal Buoyant Thing;
            internal GameObject Object;
            internal ModInteractable Interact;
            internal float Wanted;
        }

        private static readonly Dictionary<ModPlayer, Offer> Offers = new Dictionary<ModPlayer, Offer>();
        private static readonly List<ModPlayer> Over = new List<ModPlayer>();
        private static float _next;
        private static bool _failed;

        /// <summary>The player's "Climb on" while there is one, for the self-test.</summary>
        internal static ModInteractable Of(ModPlayer player) => Offers.TryGetValue(player, out var offer) ? offer.Interact : null;

        /// <summary>Once a physics step, after what floats.</summary>
        internal static void Step()
        {
            if (_failed) return;
            try
            {
                if (Time.fixedTime >= _next)
                {
                    _next = Time.fixedTime + Every;
                    Look();
                }
                foreach (var offer in Offers.Values) Follow(offer);
            }
            catch (Exception e)
            {
                _failed = true;
                Plugin.Write.LogError($"climbing on stopped after an error: {e}");
                End();
            }
        }

        /// <summary>Safe to call twice.</summary>
        internal static void End()
        {
            foreach (var offer in Offers.Values)
            {
                try { Remove(offer); }
                catch (Exception e) { Plugin.Write.LogError($"climbing on: not removed: {e}"); }
            }
            Offers.Clear();
            _next = 0;
        }

        /// <summary>The world is going.</summary>
        internal static void Forget()
        {
            End();
            _failed = false;
        }

        private static void Look()
        {
            foreach (var player in Net.LocalPlayers)
            {
                var controller = ModInterop.As<PlayerController>(player.GameController);
                var character = controller != null ? controller.GetPlayerCharacter() : null;
                var thing = character && Swims(player, character) ? Nearest(character) : null;
                if (thing == null) continue;
                Offers.TryGetValue(player, out var offer);
                if (offer != null && (offer.Thing != thing || offer.Controller != controller || !offer.Object))
                {
                    Remove(offer);
                    Offers.Remove(player);
                    offer = null;
                }
                if (offer == null) Offers[player] = offer = Make(player, controller, thing);
                offer.Wanted = Time.fixedTime;
            }
            foreach (var offer in Offers.Values)
                if (Time.fixedTime - offer.Wanted >= Keep)
                {
                    Remove(offer);
                    Over.Add(offer.Player);
                }
            foreach (var player in Over) Offers.Remove(player);
            Over.Clear();
        }

        // Afloat and awake.
        private static bool Swims(ModPlayer player, PlayerCharacter character)
        {
            if (!ModSea.Swims(player)) return false;
            var ragdoll = character.GetRagdollController();
            return ragdoll && ragdoll.IsActiveRagdoll();
        }

        private static bool Usable(Buoyant thing) =>
            thing.Body && thing.Body.gameObject.activeInHierarchy && !ModPhysics.IsClaimed(thing.Body)
            && (thing.Body.rotation * new Vector3((float)thing.F.Up.X, (float)thing.F.Up.Y, (float)thing.F.Up.Z)).y >= Level;

        // Metres from a place to the thing's box.
        private static float Off(Buoyant thing, Vector3 at)
        {
            var p = Quaternion.Inverse(thing.Body.rotation) * (at - thing.Body.position);
            var f = thing.F;
            var off = new Vector3(Mathf.Max(0f, Mathf.Abs(p.x - (float)f.Middle.X) - (float)f.Half.X),
                                  Mathf.Max(0f, Mathf.Abs(p.y - (float)f.Middle.Y) - (float)f.Half.Y),
                                  Mathf.Max(0f, Mathf.Abs(p.z - (float)f.Middle.Z) - (float)f.Half.Z));
            return off.magnitude;
        }

        private static Buoyant Nearest(PlayerCharacter character)
        {
            var hip = character.GetHipRigidbody();
            if (!hip) return null;
            var at = hip.position;
            Buoyant nearest = null;
            float best = Offered;
            void Consider(Buoyant thing)
            {
                if (!Usable(thing)) return;
                float off = Off(thing, at);
                if (off > best) return;
                nearest = thing;
                best = off;
            }
            foreach (var thing in Floaters.All)
                if (thing.Ride != null) Consider(thing);
            foreach (var piece in Debris.All)
                if (piece.Root && (piece.Kind.Name == "couch" || piece.Kind.Name == "picnic bench")) Consider(piece.Float);
            return nearest;
        }

        private static Offer Make(ModPlayer player, PlayerController controller, Buoyant thing)
        {
            var offer = new Offer { Player = player, Controller = controller, Thing = thing };
            var at = new GameObject("Disasters climb on") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            // Sized before it is anywhere in the physics world. Its own object, so the thing's scripts and mass never see it.
            at.SetActive(false);
            var f = thing.F;
            var low = new Vector3((float)(f.Middle.X - f.Half.X), (float)(f.Middle.Y - f.Half.Y) - Below, (float)(f.Middle.Z - f.Half.Z));
            var high = new Vector3((float)(f.Middle.X + f.Half.X), (float)(f.Middle.Y + f.Half.Y), (float)(f.Middle.Z + f.Half.Z));
            var box = at.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = (low + high) * 0.5f;
            box.size = high - low;
            offer.Object = at;
            Follow(offer);
            at.SetActive(true);
            offer.Interact = ModInteract.Add(Plugin.Instance, "climb on", at, who => Climb(offer, who), new ModInteractOptions
            {
                CanUse = who => May(offer, who),
                Prompt = _ => "Climb on",
                PriorityRange = Offered,
                Highlight = false,
            });
            return offer;
        }

        private static void Follow(Offer offer)
        {
            var body = offer.Thing.Body;
            if (body && offer.Object) offer.Object.transform.SetPositionAndRotation(body.position, body.rotation);
        }

        private static void Remove(Offer offer)
        {
            offer.Interact?.Dispose();
            if (offer.Object) Object.Destroy(offer.Object);
        }

        private static bool May(Offer offer, ModPlayer who)
        {
            if (who != offer.Player || !Usable(offer.Thing) || !offer.Controller) return false;
            var character = offer.Controller.GetPlayerCharacter();
            return character && Swims(who, character);
        }

        // A hop, never a teleport: every body of the person gets the same speed.
        private static void Climb(Offer offer, ModPlayer who)
        {
            if (!May(offer, who)) return;
            var character = offer.Controller.GetPlayerCharacter();
            var hip = character.GetHipRigidbody();
            if (!hip) return;
            var body = offer.Thing.Body;
            var f = offer.Thing.F;
            var turn = body.rotation;
            var middle = body.position + turn * new Vector3((float)f.Middle.X, (float)f.Middle.Y, (float)f.Middle.Z);
            float top = middle.y + Mathf.Abs((turn * Vector3.right).y) * (float)f.Half.X + Mathf.Abs((turn * Vector3.up).y) * (float)f.Half.Y
                        + Mathf.Abs((turn * Vector3.forward).y) * (float)f.Half.Z;
            var from = hip.position;
            var hop = FloatRules.Hop(top, new V3(from.x, from.y, from.z), new V3(middle.x, middle.y, middle.z), Physics.gravity.magnitude);
            var speed = new Vector3((float)hop.X, (float)hop.Y, (float)hop.Z);
            foreach (var part in ModInterop.Items<RagdollPart>(character.GetPlayerBody().GetRagdollParts()))
            {
                var one = part ? part.GetRigidbody() : null;
                if (one && !one.isKinematic) one.velocity = speed;
            }
        }
    }
}
