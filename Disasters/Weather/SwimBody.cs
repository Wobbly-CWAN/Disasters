using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Weather
{
    /// <summary>The swim pose (<see cref="SwimState"/>) on this PC's swimmers: written into the joints' targets in the physics
    /// step, so the body's own springs follow it. Stopped, the game's next update puts its own pose back by itself.</summary>
    internal static class SwimBody
    {
        // The weakest arm spring that follows the stroke (the spike: 120 and 300 lag over a quarter turn).
        private const RagdollAnimTarget.DriveType ArmDrive = RagdollAnimTarget.DriveType.Drive500;
        private const double GroundEvery = 0.05;

        private sealed class Body
        {
            internal int Character;
            internal PlayerCharacter Player;
            internal PlayerCharacterMovement Movement;
            internal RagdollController Ragdoll;
            internal Rigidbody Hip;
            internal PlayerCharacterAnimController Anim;
            internal RagdollHandJoint LeftHand, RightHand;
            // In SwimJoint's order. Null: this character gets no animation.
            internal RagdollAnimTarget[] Parts;
            internal readonly SwimState State = new SwimState();
            internal double LeftOwn = 1, RightOwn = 1, GroundIn;
            internal bool Ground, Fed;
        }

        private static readonly Dictionary<ModPlayer, Body> Bodies = new Dictionary<ModPlayer, Body>();
        private static readonly List<ModPlayer> Done = new List<ModPlayer>();
        private static readonly Turn[] Pose = new Turn[SwimState.Joints];
        private static bool _off;

        internal static int Count => Bodies.Count;

        /// <summary>How much of the pose stands, 0 to 1.</summary>
        internal static double Weight(ModPlayer player) => Bodies.TryGetValue(player, out var body) ? body.State.Weight : 0;

        /// <summary>For the self-test: the stroke's phases.</summary>
        internal static SwimState Of(ModPlayer player) => Bodies.TryGetValue(player, out var body) ? body.State : null;

        /// <summary>In the physics step of someone afloat, climbing out, or just no longer either.</summary>
        internal static void Step(ModPlayer player, PlayerCharacter character, PlayerCharacterMovement movement, RagdollController ragdoll,
                                  Rigidbody hip, bool swimming)
        {
            if (_off) return;
            // The pose is only looks: no failure of it may reach the sea's step, which would stop the whole sea.
            try { Feed(player, character, movement, ragdoll, hip, swimming); }
            catch (Exception e) { Fail(e); }
        }

        /// <summary>After everybody's step: those not fed in it blend out.</summary>
        internal static void Finish()
        {
            if (Bodies.Count == 0) return;
            try { Rest(); }
            catch (Exception e) { Fail(e); }
        }

        /// <summary>At once: the game's springs and pose are back.</summary>
        internal static void Drop(ModPlayer player)
        {
            if (!Bodies.TryGetValue(player, out var body)) return;
            Bodies.Remove(player);
            Restore(body);
        }

        internal static void Prune(Predicate<ModPlayer> here)
        {
            foreach (var player in Bodies.Keys)
                if (!here(player)) Done.Add(player);
            foreach (var player in Done) Drop(player);
            Done.Clear();
        }

        internal static void End()
        {
            Done.AddRange(Bodies.Keys);
            foreach (var player in Done) Drop(player);
            Done.Clear();
        }

        // Off for the session, said once, and every swimmer's springs given back as far as they can be.
        private static void Fail(Exception e)
        {
            if (_off) return;
            _off = true;
            foreach (var body in Bodies.Values) Restore(body);
            Bodies.Clear();
            WeatherModule.Write.LogWarning(e is MissingFieldException || e is MissingMethodException
                ? "waves: no swim animation on this game version: " + e.Message
                : "waves: the swim animation is off after an error: " + e);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Feed(ModPlayer player, PlayerCharacter character, PlayerCharacterMovement movement, RagdollController ragdoll,
                                 Rigidbody hip, bool swimming)
        {
            int id = character.GetInstanceID();
            Bodies.TryGetValue(player, out var body);
            if (body != null && body.Character != id)
            {
                Drop(player);
                if (_off) return;
                body = null;
            }
            // Knocked out: at once, no blend.
            if (!ragdoll.IsActiveRagdoll())
            {
                Drop(player);
                return;
            }
            if (body == null)
            {
                if (!swimming || Tuning.SwimPose < 0.5) return;
                Bodies[player] = body = Make(character);
            }
            body.Player = character;
            body.Movement = movement;
            body.Ragdoll = ragdoll;
            body.Hip = hip;
            body.Fed = true;
            Move(player, body, swimming);
        }

        private static Body Make(PlayerCharacter character)
        {
            var body = new Body { Character = character.GetInstanceID() };
            var anim = character.GetComponentInChildren<PlayerCharacterAnimController>(true);
            var skin = character.GetPlayerBody();
            if (anim && skin)
            {
                var parts = new[]
                {
                    anim.hipAnimTarget, anim.chestAnimTarget, anim.headAnimTarget, anim.leftUpperArmAnimTarget, anim.leftLowerArmAnimTarget,
                    anim.rightUpperArmAnimTarget, anim.rightLowerArmAnimTarget, anim.leftUpperLegAnimTarget, anim.leftLowerLegAnimTarget,
                    anim.rightUpperLegAnimTarget, anim.rightLowerLegAnimTarget,
                };
                if (Array.TrueForAll(parts, part => part && part.joint && part.target))
                {
                    body.Parts = parts;
                    body.Anim = anim;
                    body.LeftHand = skin.GetLeftHand();
                    body.RightHand = skin.GetRightHand();
                }
            }
            if (body.Parts == null) WeatherModule.Write.LogInfo("waves: a character without the joints for the swim animation");
            return body;
        }

        private static void Rest()
        {
            foreach (var pair in Bodies)
            {
                var body = pair.Value;
                if (body.Fed)
                {
                    body.Fed = false;
                    continue;
                }
                if (body.State.Off || !body.Player || body.Player.IsDead() || !body.Hip || !body.Ragdoll || !body.Ragdoll.IsActiveRagdoll())
                    Done.Add(pair.Key);
                else Move(pair.Key, body, false);
            }
            foreach (var player in Done) Drop(player);
            Done.Clear();
        }

        private static void Move(ModPlayer player, Body body, bool swimming)
        {
            if (body.Parts == null) return;
            var movement = body.Movement;
            var hip = body.Hip;
            var state = body.State;
            double dt = Time.fixedDeltaTime;
            bool climbing = ClimbOut.Busy(player);
            bool leftFixed = body.LeftHand && body.LeftHand.IsGrabbing() && body.LeftHand.IsGrabbingStaticObject();
            bool rightFixed = body.RightHand && body.RightHand.IsGrabbing() && body.RightHand.IsGrabbingStaticObject();
            bool wanted = swimming && Tuning.SwimPose >= 0.5 && body.Anim.IsAllowedToMove() && !body.Anim.bPlayingEmote
                          && !(leftFixed && rightFixed);
            if (wanted || !state.Off)
            {
                body.GroundIn -= dt;
                if (body.GroundIn <= 0 || state.Off)
                {
                    body.GroundIn = GroundEvery;
                    // The ray the game would send from upright feet.
                    var from = hip.position + Vector3.down * 0.36f;
                    body.Ground = Physics.Raycast(from, Vector3.down, 1.2f, movement.slopeMask, QueryTriggerInteraction.Ignore);
                }
                if (body.Ground) wanted = false;
            }
            if (!wanted && state.Off) return;

            var input = Read(player, body, leftFixed || rightFixed);
            var shape = new SwimShape { Lean = Tuning.SwimLean, Rate = Tuning.SwimRate, Arms = Tuning.SwimArms };
            state.Step(dt, wanted, input, shape);
            state.Pose(input, shape, Pose);

            body.LeftOwn = Own(body.LeftOwn, body.LeftHand, dt);
            body.RightOwn = Own(body.RightOwn, body.RightHand, dt);
            double weight = state.Weight;
            for (int i = 0; i < body.Parts.Length; i++)
            {
                var part = body.Parts[i];
                var joint = (SwimJoint)i;
                double w = weight;
                if (joint == SwimJoint.ArmL || joint == SwimJoint.ElbowL) w *= SwimState.Ease(body.LeftOwn);
                if (joint == SwimJoint.ArmR || joint == SwimJoint.ElbowR) w *= SwimState.Ease(body.RightOwn);
                var game = part.target.localRotation * part.startingRotation;
                var turn = new Quaternion((float)Pose[i].X, (float)Pose[i].Y, (float)Pose[i].Z, (float)Pose[i].W);
                if (joint == SwimJoint.Hip) turn = game * turn;
                if (w > 0) part.joint.targetRotation = Quaternion.Slerp(game, turn, (float)w);
            }
            bool on = !state.Off;
            Springs(body.Parts, SwimJoint.ArmL, on && Free(body.LeftHand));
            Springs(body.Parts, SwimJoint.ArmR, on && Free(body.RightHand));
        }

        private static bool Free(RagdollHandJoint hand) => !hand || !hand.IsPointing() && !hand.IsGrabbing();

        private static double Own(double from, RagdollHandJoint hand, double dt) =>
            Free(hand) ? Math.Min(1, from + dt / SwimState.Blend) : Math.Max(0, from - dt / SwimState.Blend);

        // The upper arm and the elbow after it.
        private static void Springs(RagdollAnimTarget[] parts, SwimJoint arm, bool ours)
        {
            for (int i = (int)arm; i <= (int)arm + 1; i++) Spring(parts[i], ours);
        }

        // A spring the game has turned off (grabbed by another) stays off.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Spring(RagdollAnimTarget part, bool ours)
        {
            if (!part || !part.bTargeting) return;
            if (ours) { if (part.previousSetDrive != ArmDrive) part.StartTargeting(ArmDrive, false); }
            // What StartTargeting() does, without its nullable argument, which Game Pass can't pass (Il2CppInterop #240).
            else if (part.previousSetDrive == ArmDrive) part.StartTargeting(part.defaultDrive, false);
        }

        private static SwimInput Read(ModPlayer player, Body body, bool holding)
        {
            var movement = body.Movement;
            var hip = body.Hip;
            var source = movement.playerInput;
            float forward = 0, side = 0;
            if (source && !holding)
            {
                var latest = source.GetLatestInput();
                forward = Mathf.Clamp(latest.vertical, -1f, 1f);
                side = Mathf.Clamp(latest.horizontal, -1f, 1f);
            }
            var at = hip.position;
            var sea = WaveField.Shape;
            Sea.At(at.x, at.z, Sea.StepTime, null, out var water);
            var flow = BoatRules.Flow(water, Sea.Level + water.Y - at.y, sea.Height, sea.CrestSpeed, hip.velocity.z) + Sea.DriftAt(at.x, at.z);
            if (Sea.Surging != null && Sea.Surging.Left > 0) flow = PeopleRules.Capped(flow);
            var speed = hip.velocity;
            var head = movement.head.transform.position;
            var chest = body.Parts[(int)SwimJoint.Chest];
            return new SwimInput
            {
                // Holding something fixed with one hand: treading.
                Forward = forward,
                Side = side,
                Speed = new V3(speed.x - flow.X, 0, speed.z - flow.Z).Length,
                Weary = ModSea.Weary?.Invoke(body.Player) ?? 0,
                Lift = Sea.Swim?.Invoke(body.Player) ?? 1,
                Under = Sea.Surface(head.x, head.z, Sea.StepTime) - head.y > 0.3,
                Reach = ClimbOut.Reaching(player, out _),
                Pull = ClimbOut.Pulling(player),
                Chest = Mathf.DeltaAngle(0f, (chest.target.localRotation * chest.startingRotation).eulerAngles.x),
            };
        }

        // Never throws: each of the arms' four joints is tried by itself.
        private static void Restore(Body body)
        {
            if (body.Parts == null || !body.Player) return;
            for (int i = (int)SwimJoint.ArmL; i <= (int)SwimJoint.ElbowR; i++)
            {
                try { Spring(body.Parts[i], false); }
                catch (Exception e) { Fail(e); }
            }
        }
    }
}
