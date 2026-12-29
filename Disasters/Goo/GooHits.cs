using System;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>What a landing does to the players near it.</summary>
    internal static class GooHits
    {
        /// <summary>For the self-test.</summary>
        internal static int Tinted, Knocked;

        private static bool _tintBroken, _knockBroken;

        internal static void Land(Vector3 at, GooBlob blob)
        {
            foreach (var player in Net.LocalPlayers)
            {
                var character = Character(player);
                if (!character) continue;
                var hip = character.GetHipRigidbody();
                if (!hip) continue;
                double d = Vector3.Distance(hip.position, at);
                if (d <= GooPlan.TintRadius) Tint(character);
                if (d > GooPlan.KnockRadius || player.IsSeated == true || player.IsDead == true || player.InCutscene == true) continue;
                if (Engine.Read(player).UnderCover) continue;
                Knock(character, hip.position, at, d);
                // GooPlan.Deadly: nothing is behind it. Nobody dies of goo.
            }
        }

        /// <summary>The players within <see cref="GooPlan.TintRadius"/> turn green: for a splash on water.</summary>
        internal static void TintNear(Vector3 at)
        {
            foreach (var player in Net.LocalPlayers)
            {
                var character = Character(player);
                if (!character) continue;
                var hip = character.GetHipRigidbody();
                if (hip && Vector3.Distance(hip.position, at) <= GooPlan.TintRadius) Tint(character);
            }
        }

        internal static void Clear() => Tinted = Knocked = 0;

        private static PlayerCharacter Character(ModPlayer player)
        {
            var controller = ModInterop.As<PlayerController>(player.GameController);
            var character = controller != null ? controller.GetPlayerCharacter() : null;
            return character ? character : null;
        }

        private static void Tint(PlayerCharacter character)
        {
            if (_tintBroken) return;
            try
            {
                Colour(character);
                Tinted++;
            }
            catch (Exception e)
            {
                _tintBroken = true;
                Plugin.Write.LogWarning("goo turns nobody green: " + e);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Colour(PlayerCharacter character) =>
            character.GetPlayerCharacterCustomize().SetCharacterColor(new Color(0.105f, 1f, 0f), true, (float)GooPlan.TintSeconds);

        private static void Knock(PlayerCharacter character, Vector3 hip, Vector3 at, double d)
        {
            if (_knockBroken) return;
            try
            {
                Over(character, hip, at, d);
            }
            catch (Exception e)
            {
                _knockBroken = true;
                Plugin.Write.LogWarning("goo knocks nobody over: " + e);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Over(PlayerCharacter character, Vector3 hip, Vector3 at, double d)
        {
            var ragdoll = character.GetRagdollController();
            if (!ragdoll) return;
            ragdoll.Knockout();
            // "No knockout" refuses it, and then nobody is thrown.
            if (!ragdoll.IsKnockedout()) return;
            Knocked++;
            float k = (float)(0.5 + 0.5 * (1 - d / GooPlan.KnockRadius));
            var away = new Vector3(hip.x - at.x, 0f, hip.z - at.z);
            away = d < 0.2 ? Vector3.up : away.normalized;
            var push = away * 6f * k + Vector3.up * 4f * k;
            foreach (var part in ModInterop.Items<RagdollPart>(character.GetPlayerBody().GetRagdollParts()))
            {
                var body = part ? part.GetRigidbody() : null;
                if (body && !body.isKinematic) body.AddForce(push, ForceMode.VelocityChange);
            }
        }
    }
}
