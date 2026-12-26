using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>Pushes, lifts and throws local players on foot, as <see cref="PlayerRules"/> says. Host only, in the physics
    /// step. It holds no lock, joint or hook on anyone, so letting go is forgetting them.</summary>
    internal static class PlayerCatch
    {
        private const double ShelterEvery = 0.25, Half = 1, FallCare = 20;
        private const float Down = 2.5f;

        internal sealed class Local
        {
            internal PlayerEntry State;
            internal double NextShelter;
            /// <summary>For the self-test: when last picked up and thrown, and how high over the foot.</summary>
            internal double ThrownAt = -1, ThrownHeight;
            internal int Lifts, Throws, Pushes;
            /// <summary>A super had them in the air: until then, or until they are down, their fall is held back.</summary>
            internal double FallUntil;
            internal ModClaim Claim;
            /// <summary>We hold them limp, as their knockout was refused.</summary>
            internal bool Limp;
            internal LimpRules Lies;
            internal RagdollController Ragdoll;
            /// <summary>For the self-test: how often they went limp, and when they last got up.</summary>
            internal int Limps;
            internal double UpAt = -1;
        }

        /// <summary>For the self-test: how many pick-ups and throws were logged.</summary>
        internal static int Picked, Threw;

        internal static readonly Dictionary<uint, Local> Entries = new Dictionary<uint, Local>();
        private static readonly List<Pulling> Running = new List<Pulling>();
        // The warnings far enough on to be felt: the wind ring, and the gust times the breeze.
        private static readonly List<(Twister Ring, double Level)> Breezes = new List<(Twister, double)>();
        private static readonly HashSet<uint> Here = new HashSet<uint>();
        private static readonly List<uint> Gone = new List<uint>();
        // Players an error was about: left alone until everyone is let go.
        private static readonly HashSet<uint> Bad = new HashSet<uint>();

        /// <summary>Someone is in the air, limp by our hold, or still falling from a super.</summary>
        internal static bool Busy
        {
            get
            {
                foreach (var one in Entries.Values)
                    if (one.State.State == PlayerState.Lifted || one.Limp || one.FallUntil > 0) return true;
                return false;
            }
        }

        internal static void Step(double now)
        {
            Running.Clear();
            foreach (var live in Engine.Vortexes)
                if (ObjectCatch.Active(live))
                    Running.Add(new Pulling { Id = live.Vortex.Entry.Id, Twister = ObjectCatch.Twister(live), Gust = live.Vortex.Blow });
            Breezes.Clear();
            foreach (var live in Engine.Vortexes)
            {
                var v = live.Vortex;
                if (v.Entry.EndedAt.HasValue || v.Life.Breeze < Warning.PlayerFrom) continue;
                Breezes.Add((Warning.Ring(ObjectCatch.Twister(live), v.Entry.Plan), v.Gusts.Level(v.Age) * v.Life.Breeze));
            }
            if (Running.Count == 0 && Entries.Count == 0 && Breezes.Count == 0) return;
            Here.Clear();
            foreach (var player in Net.LocalPlayers)
            {
                uint id = player.NetworkId;
                if (Bad.Contains(id)) continue;
                try
                {
                    var controller = ModInterop.As<PlayerController>(player.GameController);
                    var character = controller != null ? controller.GetPlayerCharacter() : null;
                    if (!character) continue;
                    Here.Add(id);
                    Step(id, player, controller, character, now);
                    // After it, as it has several returns.
                    if (!Entries.TryGetValue(id, out var local)) continue;
                    if (local.State.State != PlayerState.Lifted) Claims.Close(ref local.Claim);
                    else if (local.Claim == null) local.Claim = Claims.Open(player);
                }
                catch (Exception e)
                {
                    // One bad player is let go, not the whole event.
                    Plugin.Write.LogError($"Left a player alone after an error: {e}");
                    Drop(id);
                    Bad.Add(id);
                }
            }
            Gone.Clear();
            foreach (var id in Entries.Keys)
                if (!Here.Contains(id)) Gone.Add(id);
            foreach (var id in Gone) Drop(id);
        }

        // The only way an entry goes, so its claim goes with it.
        private static void Drop(uint id)
        {
            if (!Entries.TryGetValue(id, out var local)) return;
            Rise(local);
            Claims.Close(ref local.Claim);
            Entries.Remove(id);
        }

        private static V3 Plain(Vector3 v) => new V3(v.x, v.y, v.z);
        private static Vector3 Unity(V3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);

        private static void Step(uint id, ModPlayer player, PlayerController controller, PlayerCharacter character, double now)
        {
            if (!Entries.TryGetValue(id, out var local))
            {
                if (Running.Count == 0 && Breezes.Count == 0) return;
                Entries[id] = local = new Local { State = new PlayerEntry(unchecked((uint)DateTime.UtcNow.Ticks) ^ (id * 0x9e3779b9u)) };
            }
            var hip = character.GetHipRigidbody();
            var ragdoll = character.GetRagdollController();
            if (!hip || !ragdoll) { Drop(id); return; }
            var at = hip.position;
            bool seated = player.IsSeated == true;
            // A driver can leave the seat high up, so theirs is held back too.
            if (seated && ObjectCatch.FallingAt(at)) local.FallUntil = now + FallCare;
            if (local.FallUntil > 0) Soften(local, controller, character, hip, now);
            if (now >= local.NextShelter)
            {
                local.NextShelter = now + ShelterEvery;
                ReadShelter(local.State, character, at);
            }
            var movement = character.GetPlayerCharacterMovement();
            var facts = new PlayerFacts
            {
                Position = Plain(at),
                Seated = seated,
                Dead = player.IsDead == true,
                InCutscene = player.InCutscene == true,
                Locked = IsLocked(ragdoll),
                KnockedOut = ragdoll.IsKnockedout() || local.Limp,
                Grounded = movement && movement.IsGrounded(),
                Moving = movement && movement.bPlayerMoved,
                Claimed = Claims.Foreign(hip, out _),
                Afloat = Weather.ModSea.Swims(player),
            };
            var move = PlayerRules.Step(local.State, facts, Running, now, () =>
            {
                ragdoll.Knockout();
                return ragdoll.IsKnockedout() || GoLimp(id, local, character, ragdoll);
            });
            if (local.Limp) Lie(id, local, facts, hip, ragdoll, now);
            if (move.Skipped && !local.State.Told)
            {
                local.State.Told = true;
                Plugin.Write.LogInfo($"the tornado skips player {id}: sheltered by {local.State.Why}");
            }
            if (move.Kept != null && move.Kept != local.State.Kept)
            {
                local.State.Kept = move.Kept;
                Plugin.Write.LogInfo($"the tornado leaves player {id} alone: {move.Kept}");
            }
            if (move.Act == PlayerAct.Nothing)
            {
                var light = default(V3);
                foreach (var breeze in Breezes)
                {
                    var one = PlayerRules.LightPush(local.State, facts, breeze.Ring, breeze.Level);
                    if (one.Length > light.Length) light = one;
                }
                if (light.Length > 0.05) Push(character, Unity(light), ForceMode.Acceleration);
                return;
            }

            var t = move.Twister;
            if (move.Act == PlayerAct.Lift || move.Act == PlayerAct.Throw) local.FallUntil = now + FallCare;
            var velocity = Plain(hip.velocity);
            double gravity = -Physics.gravity.y;
            if (move.Grabbed)
            {
                local.Lifts++;
                Picked++;
                LetGoOf(character);
                Plugin.Write.LogInfo($"the tornado picked up player {id}");
            }
            if (move.Act == PlayerAct.Throw)
            {
                var thrown = Catch.Throw(CatchKind.Player, t.Strength, Catch.Outward(t, facts.Position));
                thrown = Catch.Landing(facts.Position, velocity, thrown, gravity, Ground.Terrain,
                                       t.Super ? Catch.FallMost : double.PositiveInfinity);
                Push(character, Unity(thrown), ForceMode.VelocityChange);
                local.Throws++;
                Threw++;
                local.ThrownAt = now;
                local.ThrownHeight = facts.Position.Y - t.Foot.Y;
                Plugin.Write.LogInfo($"the tornado threw player {id} at {local.ThrownHeight:F0} m after {now - local.State.LiftedAt:F1} s");
                return;
            }
            if (move.Act == PlayerAct.Outer && !local.State.Pulled)
            {
                local.State.Pulled = true;
                Plugin.Write.LogInfo($"the wind pulls player {id}, {Catch.Distance(t, facts.Position):F0} m from the tornado's foot{(facts.Afloat ? ", swimming" : "")}");
            }
            if (move.Act == PlayerAct.Outer && facts.Moving)
            {
                local.Pushes++;
                hip.AddForce(Unity(Catch.Drift(t, facts.Position, move.Gust)), ForceMode.VelocityChange);
                return;
            }
            // Everything from the hip's place and speed, so the body isn't pulled apart.
            var a = move.Act == PlayerAct.Lift
                ? Catch.Lifted(CatchKind.Player, t, facts.Position, velocity, Half, local.State.Spread, gravity,
                               local.State.Way, now, Ground.Feel)
                : Catch.Outer(CatchKind.Player, t, facts.Position, velocity, gravity, move.Gust);
            if (move.Act == PlayerAct.Outer) local.Pushes++;
            Push(character, Unity(a), ForceMode.Acceleration);
        }

        // Where the knockout is refused, the game's own ragdoll key does the throw: no knockout, and no knockout time.
        private static bool GoLimp(uint id, Local local, PlayerCharacter character, RagdollController ragdoll)
        {
            bool stands = ragdoll.IsActiveRagdoll();
            // The game's own short pause after a change: tried again shortly.
            if (stands && Time.time - ragdoll.GetTimeSinceWakeup() < 0.5f) return false;
            // An old game can't say that it has their pose locked, so one who already lies there is left alone.
            if (!stands && !_asks) return false;
            ragdoll.Ragdoll();
            if (ragdoll.IsActiveRagdoll()) return false;
            local.Limp = true;
            local.Limps++;
            local.Lies = new LimpRules();
            local.Ragdoll = ragdoll;
            // A knockout opens their hands; this doesn't, and they would hang on to what they hold.
            var body = character.GetPlayerBody();
            if (body)
            {
                var left = body.GetLeftHand();
                var right = body.GetRightHand();
                if (left) left.ForceUngrab();
                if (right) right.ForceUngrab();
            }
            Plugin.Write.LogInfo($"player {id} can't be knocked out: held limp instead");
            return true;
        }

        private static void Lie(uint id, Local local, PlayerFacts facts, Rigidbody hip, RagdollController ragdoll, double now)
        {
            var velocity = hip.velocity;
            bool down = LimpRules.Down(facts.Afloat, Physics.Raycast(hip.position, Vector3.down, LimpRules.Reach, Ground.Solid, QueryTriggerInteraction.Ignore),
                                       velocity.y, velocity.magnitude);
            switch (local.Lies.Step(local.State.State, facts, ragdoll.IsKnockedout(), down, now))
            {
                // Asked again every step, which starts the game's wait anew: the key can't end it meanwhile.
                case LimpDo.Hold:
                    ragdoll.Ragdoll();
                    break;
                case LimpDo.Rise:
                    Rise(local);
                    local.UpAt = now;
                    Plugin.Write.LogInfo($"player {id} gets up");
                    break;
                default:
                    local.Limp = false;
                    break;
            }
        }

        // Up at once, without the game's wait. A locked pose (dead, asleep) stays the game's.
        private static void Rise(Local local)
        {
            if (!local.Limp) return;
            local.Limp = false;
            try
            {
                if (local.Ragdoll && !local.Ragdoll.IsKnockedout()) local.Ragdoll.Wakeup(true);
            }
            catch (Exception e) { Plugin.Write.LogError($"a player wasn't helped up: {e}"); }
        }

        // The game has no fall damage, but from a super's height a body could go through the ground.
        private static void Soften(Local local, PlayerController controller, PlayerCharacter character, Rigidbody hip, double now)
        {
            if (local.State.State != PlayerState.Lifted
                && (now > local.FallUntil || Claims.Foreign(hip, out _) || (hip.velocity.y <= 0.5f
                    && Physics.Raycast(hip.position, Vector3.down, Down, Ground.Solid, QueryTriggerInteraction.Ignore))))
            {
                local.FallUntil = 0;
                return;
            }
            // In the seat they hang on the vehicle's body, so holding them back would hold back what a pilot flies.
            bool flown = Aircraft.FlownWith(controller);
            foreach (var part in ModInterop.Items<RagdollPart>(character.GetPlayerBody().GetRagdollParts()))
                Slow(part ? part.GetRigidbody() : null, flown);
        }

        /// <param name="flown">It hangs on an aircraft whose pilot has the controls.</param>
        internal static void Slow(Rigidbody body, bool flown = false)
        {
            if (!body || body.isKinematic) return;
            var v = body.velocity;
            float up = (float)Catch.Fall(v.y, flown);
            if (up == v.y) return;
            v.y = up;
            body.velocity = v;
        }

        // Game 0.9.6.5 can't be asked; there a locked pose shows only in a refused knockout. Kept out of line, so that only
        // the asking fails to compile there.
        private static bool _asks = true;

        private static bool IsLocked(RagdollController ragdoll)
        {
            if (!_asks) return false;
            try { return AskLocked(ragdoll); }
            catch (MissingMethodException) { _asks = false; }
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool AskLocked(RagdollController ragdoll) => ragdoll.IsRagdollStateLocked();

        private static void ReadShelter(PlayerEntry entry, PlayerCharacter character, Vector3 hip)
        {
            var head = hip + Vector3.up;
            var self = character.transform;
            entry.Read(PlayerRules.Signal(Ground.RoofRays(head, self), Ground.InAmbient(head), Ground.InTunnel(head), () => Ground.OpenSides(head, self)));
        }

        private static void Push(PlayerCharacter character, Vector3 force, ForceMode mode)
        {
            foreach (var part in ModInterop.Items<RagdollPart>(character.GetPlayerBody().GetRagdollParts()))
            {
                var body = part ? part.GetRigidbody() : null;
                if (body && !body.isKinematic) body.AddForce(force, mode);
            }
        }

        // A knockout opens their own hands; whoever on this machine holds them lets go here.
        private static void LetGoOf(PlayerCharacter held)
        {
            foreach (var player in Net.LocalPlayers)
            {
                var controller = ModInterop.As<PlayerController>(player.GameController);
                var other = controller != null ? controller.GetPlayerCharacter() : null;
                if (!other || other.GetInstanceID() == held.GetInstanceID()) continue;
                var body = other.GetPlayerBody();
                if (!body) continue;
                LetGo(body.GetLeftHand(), held);
                LetGo(body.GetRightHand(), held);
            }
        }

        private static void LetGo(RagdollHandJoint hand, PlayerCharacter held)
        {
            var grabbed = hand ? hand.GetGrabbingObject() : null;
            if (grabbed && grabbed.transform.IsChildOf(held.transform)) hand.ForceUngrab();
        }

        internal static void ReleaseAll()
        {
            foreach (var local in Entries.Values)
            {
                Rise(local);
                Claims.Close(ref local.Claim);
            }
            Entries.Clear();
            Bad.Clear();
        }
    }
}
