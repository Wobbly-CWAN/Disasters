using System;
using System.Collections.Generic;
using System.Linq;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Water
{
    /// <summary>Swimmers in high water tire: after a while the sea no longer lifts them. Holding on, sitting, standing or a
    /// dry place rests them.</summary>
    internal static class Tired
    {
        private sealed class Swimmer
        {
            internal int Character;
            internal SwimClock Clock;
            internal double Lift = 1;
        }

        private static readonly Dictionary<uint, Swimmer> Swimmers = new Dictionary<uint, Swimmer>();

        /// <summary>0 to 1; 1 for anyone unknown. What the last step stored.</summary>
        internal static double Lift(PlayerCharacter character)
        {
            int id = character.GetInstanceID();
            foreach (var swimmer in Swimmers.Values)
                if (swimmer.Character == id) return swimmer.Lift;
            return 1;
        }

        private static double _limit;

        /// <summary>0 to 1, how tired the swimming looks; 0 for anyone unknown.</summary>
        internal static double Weary(PlayerCharacter character)
        {
            int id = character.GetInstanceID();
            foreach (var swimmer in Swimmers.Values)
                if (swimmer.Character == id) return swimmer.Clock.Weary(_limit);
            return 0;
        }

        internal static void Clear()
        {
            Swimmers.Clear();
            Weather.ModSea.Weary = null;
        }

        /// <summary>Once a physics step.</summary>
        /// <param name="limit">Seconds of swimming; 0 is never tired.</param>
        /// <param name="say">Told of a swimmer who is getting tired (false), and of one about spent (true).</param>
        internal static void Step(float seconds, double limit, Action<ModPlayer, bool> say)
        {
            _limit = limit;
            Weather.ModSea.Weary = Weary;
            foreach (var player in Net.LocalPlayers)
            {
                var controller = ModInterop.As<PlayerController>(player.GameController);
                var character = controller != null ? controller.GetPlayerCharacter() : null;
                var movement = character ? character.GetPlayerCharacterMovement() : null;
                if (!movement) continue;
                if (!Swimmers.TryGetValue(player.NetworkId, out var swimmer) || swimmer.Character != character.GetInstanceID())
                    Swimmers[player.NetworkId] = swimmer = new Swimmer { Character = character.GetInstanceID() };
                bool afloat = Weather.ModSea.Swims(player);
                var interactor = controller.GetPlayerControllerInteractor();
                var body = character.GetPlayerBody();
                var hip = character.GetHipRigidbody();
                bool resting = character.IsDead()
                    || interactor && ModInterop.As<ActionEnterExitInteract>(interactor.GetEnteredAction()) != null
                    || movement.bInWaterMask || hip && Weather.ModSea.Dry?.Invoke(hip.position) == true
                    || body && (Holds(body.GetLeftHand()) || Holds(body.GetRightHand()));
                swimmer.Lift = swimmer.Clock.Step(seconds, afloat, !afloat && movement.IsGrounded(), resting, limit);
                if (swimmer.Clock.Says != 0) say(player, swimmer.Clock.Says == 2);
            }
        }

        // Anything but another player's or person's body.
        private static bool Holds(RagdollHandJoint hand)
        {
            var held = hand ? hand.GetGrabbingObject() : null;
            return held && !held.GetComponentInParent<PlayerCharacter>() && !held.GetComponentInParent<PlayerNPCController>();
        }

        internal static string Debug() =>
            string.Join(", ", Swimmers.Select(s => $"player {s.Key}: {s.Value.Clock.For:F0} s, lift {s.Value.Lift:F2}"));
    }
}
