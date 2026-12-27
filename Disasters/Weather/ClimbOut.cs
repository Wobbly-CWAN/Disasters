using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Weather
{
    /// <summary>A swimmer gets out at a ledge: on jump or grab the body is steered up beside its edge and onto it, step by
    /// step, so a wave or a snag doesn't spoil it. A fixed ledge in reach offers "Climb out" too. To put back: the stop on
    /// the stick and that offer.</summary>
    internal static class ClimbOut
    {
        private const float LookEvery = 0.1f, Step0 = 0.3f, Far = 1.5f, Over = 0.3f, Lower = 0.5f;
        private const float Pushed = 0.3f, Under = 0.15f, Standing = 0.9f, BlendIn = 0.25f;
        private const int Samples = 5, Starts = 3;
        private const float OfferEvery = 0.2f, Keep = 1f, Offered = 1.5f;

        private sealed class State
        {
            internal ModPlayer Player;
            internal int Character;
            internal PlayerCharacterMovement Movement;
            internal ClimbRules.Press Press;
            internal ClimbRules.Climbing Climb;
            internal bool Climbing, OnBody;
            internal Rigidbody Ledge;
            // Where to land, at the height to get over: in the ledge body's space, or the world's without one.
            internal Vector3 Point;
            internal Rigidbody[] Bodies;
            internal float NextLook, Blocked;
            internal GameObject Offer;
            internal ModInteractable Interact;
            internal float NextOffer, Wanted;
        }

        // A ledge found.
        private struct Spot
        {
            internal Vector3 Point;
            internal Rigidbody Body;
        }

        private static readonly Dictionary<ModPlayer, State> States = new Dictionary<ModPlayer, State>();
        private static readonly Dictionary<ModPlayer, float> SteadyUntil = new Dictionary<ModPlayer, float>();
        private static readonly List<ModPlayer> Gone = new List<ModPlayer>();
        // What the stick is stopped under; Game Pass wants an object of the game's own kind.
#if NET6_0_OR_GREATER
        private static Il2CppSystem.Object _handle;
        private static Il2CppSystem.Object Handle => _handle ?? (_handle = new Il2CppSystem.Object());
#else
        private static readonly object Handle = new object();
#endif
        private static readonly ClimbRules.Sample[] Seen = new ClimbRules.Sample[Samples];
        private static readonly Rigidbody[] SeenBodies = new Rigidbody[Samples];
        private static int _mask;
        private static bool _noMember;

        /// <summary>Somebody may be in the middle of a climb.</summary>
        internal static bool Any => States.Count > 0;

        internal static bool Busy(ModPlayer player) => States.TryGetValue(player, out var state) && state.Climbing;

        /// <summary>Just out: the waves don't push them sideways yet.</summary>
        internal static bool Steady(ModPlayer player) => SteadyUntil.TryGetValue(player, out var until) && Time.fixedTime < until;

        /// <summary>For an animation: 0 to 1 while climbing, and the ledge it is at.</summary>
        internal static float Reaching(ModPlayer player, out Vector3 ledge)
        {
            ledge = default;
            if (!States.TryGetValue(player, out var state) || !state.Climbing || state.OnBody && !state.Ledge) return 0;
            ledge = At(state);
            return Mathf.Clamp01((Time.fixedTime - (float)state.Climb.Since) / BlendIn);
        }

        /// <summary>The climb has got up and moves onto the ledge.</summary>
        internal static bool Pulling(ModPlayer player) =>
            States.TryGetValue(player, out var state) && state.Climbing && state.Climb.Phase == ClimbRules.Phase.On;

        /// <summary>The player's "Climb out" while there is one, for the self-test.</summary>
        internal static ModInteractable Of(ModPlayer player) => States.TryGetValue(player, out var state) ? state.Interact : null;

        /// <summary>For the self-test: how often a climb has begun and ended well, and how the last one ended.</summary>
        internal static int Started { get; private set; }
        internal static int Landed { get; private set; }
        internal static string Last { get; private set; }

        /// <summary>One physics step of a player in the water. True: they are being climbed, the sea leaves them be.</summary>
        /// <param name="share">The mean share under of their parts, as of the step before.</param>
        internal static bool Step(ModPlayer player, PlayerCharacter character, PlayerCharacterMovement movement,
                                  RagdollController ragdoll, Rigidbody hip, double share)
        {
            if (_noMember) return false;
            try { return Move(player, character, movement, ragdoll, hip, share); }
            catch (MissingFieldException e) { Lack(e); }
            catch (MissingMethodException e) { Lack(e); }
            return false;
        }

        /// <summary>Out of the waves' hands: the stick is theirs again. Safe to call at any time.</summary>
        internal static void Stop(ModPlayer player)
        {
            if (!States.TryGetValue(player, out var state)) return;
            Release(state);
            Withdraw(state);
            States.Remove(player);
        }

        internal static void End()
        {
            foreach (var state in States.Values)
            {
                Release(state);
                Withdraw(state);
            }
            States.Clear();
            SteadyUntil.Clear();
        }

        /// <summary>Those who are no longer here.</summary>
        internal static void Prune(Func<ModPlayer, bool> here)
        {
            if (States.Count == 0) return;
            foreach (var player in States.Keys)
                if (!here(player)) Gone.Add(player);
            foreach (var player in Gone)
            {
                Stop(player);
                SteadyUntil.Remove(player);
            }
            Gone.Clear();
        }

        private static void Lack(Exception e)
        {
            _noMember = true;
            End();
            WeatherModule.Write.LogWarning("waves: no climbing out on this game version: " + e.Message);
        }

        // The game's members are named in methods of their own: a missing one fails there.
        private static void Release(State state)
        {
            state.Climbing = false;
            if (state.Movement) LetGo(state.Movement);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void LetGo(PlayerCharacterMovement movement) => movement.RemoveStopMovement(Handle);

        // The level a ledge's reach and depth are counted from.
        private static double Calm(double x, double z) => Sea.LevelAt(x, z, Sea.StepTime);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Move(ModPlayer player, PlayerCharacter character, PlayerCharacterMovement movement,
                                 RagdollController ragdoll, Rigidbody hip, double share)
        {
            int id = character.GetInstanceID();
            if (States.TryGetValue(player, out var state) && state.Character != id)
            {
                Stop(player);
                state = null;
            }
            if (state == null) States[player] = state = new State { Player = player, Character = id, Movement = movement };
            var input = movement.playerInput;
            if (!input)
            {
                if (state.Climbing) Release(state);
                return false;
            }
            var latest = input.GetLatestInput();
            bool controls = input.IsControlsEnabled();
            float now = Time.fixedTime;
            state.Press.Step(controls && latest.bJump, now);
            if (state.Offer && now - state.Wanted >= Keep) Withdraw(state);
            if (state.Climbing) return Drive(state, character, movement, ragdoll, hip);

            if (Tuning.WaveClimb < 0.5 || now < state.Blocked || !controls || ragdoll.IsKnockedout() || ragdoll.IsRagdollStateLocked())
                return false;
            var body = character.GetPlayerBody();
            var left = body ? body.GetLeftHand() : null;
            var right = body ? body.GetRightHand() : null;
            bool holdsFixed = left && left.IsGrabbingNonPlayerMoveable() || right && right.IsGrabbingNonPlayerMoveable();
            if (share <= Under && !holdsFixed) return false;
            bool active = ragdoll.IsActiveRagdoll(), pressed = state.Press.On(now);
            // Limp and hanging: the jump wakes them.
            if (!active && !(holdsFixed && pressed)) return false;
            var way = Way(latest, hip, out bool pushed);
            var at = hip.position;
            if (pushed && active && share > Under && now >= state.NextOffer)
            {
                state.NextOffer = now + OfferEvery;
                // Floats and boats have prompts of their own.
                if (Find(at, way, Carried(left), Carried(right), out var seen) && (!seen.Body || seen.Body.isKinematic)) Offer(state, seen.Point, way, now);
            }
            bool reaching = left && (left.IsPointing() || left.GetGrabbingObject())
                            || right && (right.IsPointing() || right.GetGrabbingObject());
            if (!pressed && !(pushed && reaching) || now < state.NextLook) return false;
            state.NextLook = now + LookEvery;
            if (!Find(at, way, Carried(left), Carried(right), out var spot)) return false;
            // What the game's own jump can do is left to it.
            if (movement.CanJump() && spot.Point.y - (at.y - ClimbRules.HipOverFeet) < Standing) return false;
            if (!active) ragdoll.Wakeup(true);
            Begin(state, character, movement, spot);
            return Drive(state, character, movement, ragdoll, hip);
        }

        private static void Offer(State state, Vector3 landing, Vector3 way, float now)
        {
            state.Wanted = now;
            // At the edge: a step short of where they would land.
            var middle = landing - way * Step0;
            var turn = Quaternion.LookRotation(way);
            if (state.Offer)
            {
                state.Offer.transform.SetPositionAndRotation(middle, turn);
                return;
            }
            var at = new GameObject("Disasters climb out") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            // Sized and placed before it is anywhere in the physics world.
            at.SetActive(false);
            at.transform.SetPositionAndRotation(middle, turn);
            var box = at.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(1.2f, 1.6f, 1.2f);
            at.SetActive(true);
            state.Offer = at;
            // Its button counts as a jump press.
            state.Interact = ModInteract.Add(WeatherModule.Mod, "climb out", at, who => state.Press.Step(May(state, who), Time.fixedTime),
                new ModInteractOptions
                {
                    CanUse = who => May(state, who),
                    Prompt = _ => "Climb out",
                    PriorityRange = Offered,
                    Highlight = false,
                });
        }

        private static bool May(State state, ModPlayer who) => who == state.Player && !state.Climbing && state.Offer && SeaPeople.Floats(who);

        private static void Withdraw(State state)
        {
            state.Interact?.Dispose();
            state.Interact = null;
            if (state.Offer) Object.Destroy(state.Offer);
            state.Offer = null;
        }

        // The stick, turned by the hip's heading; without it, where the hip faces.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector3 Way(PlayerInput latest, Rigidbody hip, out bool pushed)
        {
            var forward = hip.transform.forward;
            forward.y = 0;
            forward = forward.sqrMagnitude > 1e-4f ? forward.normalized : Quaternion.Euler(0, latest.yRotationAngle, 0) * Vector3.forward;
            var stick = new Vector2(latest.horizontal, latest.vertical);
            pushed = stick.magnitude > Pushed;
            return pushed ? (forward * stick.y + new Vector3(forward.z, 0, -forward.x) * stick.x).normalized : forward;
        }

        // Everything solid: people's bodies, water, wheels, triggers and the like are looked through.
        private static int Mask()
        {
            if (_mask != 0) return _mask;
            int mask = ~0;
            // TransparentFX, Ignore Raycast, Water, UI, Ragdoll, CameraCollide, Wheel, OnlyRagdoll, Audio, WaterCollide,
            // Weather, Invisible.
            foreach (int layer in new[] { 1, 2, 4, 5, 9, 11, 13, 18, 20, 21, 23, 31 }) mask &= ~(1 << layer);
            foreach (var name in new[] { "Player1", "Player2", "Player3", "Player4" })
            {
                int layer = LayerMask.NameToLayer(name);
                if (layer >= 0) mask &= ~(1 << layer);
            }
            return _mask = mask;
        }

        // The body of a thing in a hand; a fixed thing or a vehicle held is a ledge to climb, not a load.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Rigidbody Carried(RagdollHandJoint hand) =>
            hand && hand.GetGrabbingObject() && !hand.IsGrabbingNonPlayerMoveable() ? hand.GetGrabbingObjectRigidbody() : null;

        // A hold that would undo the climb: on anything fixed, or on the very thing being climbed.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Hinders(State state, RagdollHandJoint hand) =>
            hand && (hand.IsGrabbingNonPlayerMoveable()
                     || state.OnBody && hand.GetGrabbingObject() && hand.GetGrabbingObjectRigidbody() == state.Ledge);

        // Looks from three heights, the highest first: a lower one goes in under the top of an open window.
        private static bool Find(Vector3 hip, Vector3 way, Rigidbody left, Rigidbody right, out Spot spot)
        {
            spot = default;
            int mask = Mask();
            const QueryTriggerInteraction solid = QueryTriggerInteraction.Ignore;
            double calm = Calm(hip.x, hip.z), now = Sea.Surface(hip.x, hip.z, Sea.StepTime);
            double highest = ClimbRules.Highest(calm, now, Tuning.ClimbReach, hip.y);
            float low = (float)(calm - ClimbRules.Deep);
            for (int k = 0; k < Starts; k++)
            {
                float start = (float)highest + Over - Lower * k;
                if (start <= low) break;
                float rise = start - hip.y;
                if (rise > 0 && Physics.SphereCast(hip, 0.25f, Vector3.up, out _, rise, mask, solid)) continue;
                var from = new Vector3(hip.x, start, hip.z);
                // A wall ahead ends the looking: nothing behind it is reached.
                float far = Physics.Raycast(from, way, out var wall, Far + 0.05f, mask, solid) ? wall.distance : Far + 0.05f;
                for (int i = 0; i < Samples; i++)
                {
                    float out_ = Step0 * (i + 1);
                    Seen[i] = default;
                    SeenBodies[i] = null;
                    if (out_ >= far || !Physics.Raycast(from + way * out_, Vector3.down, out var hit, start - low, mask, solid)) continue;
                    // What they carry is no ledge: climbing what is in one's own hands flies off.
                    var under = hit.rigidbody;
                    if (under && (under == left || under == right)) continue;
                    var foot = hit.point;
                    Seen[i] = new ClimbRules.Sample
                    {
                        Hit = true, Top = foot.y, Up = hit.normal.y,
                        Room = !Physics.CheckCapsule(foot + Vector3.up * 0.4f, foot + Vector3.up * 1.2f, 0.3f, mask, solid),
                    };
                    SeenBodies[i] = hit.rigidbody;
                }
                int pick = ClimbRules.Pick(Seen, Samples, highest, calm, out double over);
                if (pick < 0 || SeenBodies[pick] && ModPhysics.IsClaimed(SeenBodies[pick])) continue;
                var point = hip + way * (Step0 * (pick + 1));
                point.y = (float)over;
                spot = new Spot { Point = point, Body = SeenBodies[pick] };
                return true;
            }
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Begin(State state, PlayerCharacter character, PlayerCharacterMovement movement, Spot spot)
        {
            var bodies = new List<Rigidbody>();
            foreach (var part in ModInterop.Items<RagdollPart>(character.GetPlayerBody().GetRagdollParts()))
            {
                var one = part ? part.GetRigidbody() : null;
                if (one) bodies.Add(one);
            }
            state.Bodies = bodies.ToArray();
            state.Ledge = spot.Body;
            state.OnBody = spot.Body;
            state.Point = spot.Body ? Quaternion.Inverse(spot.Body.rotation) * (spot.Point - spot.Body.position) : spot.Point;
            state.Climb = ClimbRules.Climbing.At(Time.fixedTime);
            state.Press.Clear();
            state.Movement = movement;
            state.Climbing = true;
            Withdraw(state);
            movement.AddStopMovement(Handle);
            Started++;
            WeatherModule.Write.LogInfo($"waves: a player climbs out, ledge at {spot.Point.y:F2}, level {Calm(spot.Point.x, spot.Point.z):F2}");
        }

        private static Vector3 At(State state) =>
            state.OnBody ? state.Ledge.position + state.Ledge.rotation * state.Point : state.Point;

        // One step of the climb. True also for its last.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Drive(State state, PlayerCharacter character, PlayerCharacterMovement movement,
                                  RagdollController ragdoll, Rigidbody hip)
        {
            if (Tuning.WaveClimb < 0.5 || ragdoll.IsKnockedout()) return Finish(state, false, "stopped");
            if (state.OnBody && (!state.Ledge || !state.Ledge.gameObject.activeInHierarchy || ModPhysics.IsClaimed(state.Ledge)))
                return Finish(state, false, "the ledge is gone");
            // Fixed things in both hands would turn them limp again, or hold them down. What they carry stays.
            var body = character.GetPlayerBody();
            var left = body ? body.GetLeftHand() : null;
            var right = body ? body.GetRightHand() : null;
            if (Hinders(state, left)) left.ForceUngrab();
            if (Hinders(state, right)) right.ForceUngrab();
            var sum = default(V3);
            double mass = 0;
            foreach (var one in state.Bodies)
            {
                if (!one || one.isKinematic) continue;
                var v = one.velocity;
                sum += new V3(v.x, v.y, v.z) * one.mass;
                mass += one.mass;
            }
            if (mass <= 0) return Finish(state, false, "no body to move");
            var to = At(state);
            var at = hip.position;
            var want = state.Climb.Want(new V3(at.x, at.y, at.z), new V3(to.x, to.y, to.z), to.y, Time.fixedTime, out bool done, out bool failed);
            if (done) return Finish(state, true, "out");
            if (failed) return Finish(state, false, state.Climb.Phase == ClimbRules.Phase.Up ? "stuck on the way up" : "stuck on the way onto it");
            if (state.OnBody)
            {
                var moving = state.Ledge.GetPointVelocity(to);
                want += new V3(moving.x, moving.y, moving.z);
            }
            var change = ClimbRules.Change(want, sum * (1 / mass), Physics.gravity.magnitude, Time.fixedDeltaTime);
            var add = new Vector3((float)change.X, (float)change.Y, (float)change.Z);
            foreach (var one in state.Bodies)
                if (one && !one.isKinematic) one.AddForce(add, ForceMode.VelocityChange);
            // A climb is over in 1.8 s: nobody lives under water by it.
            movement.bDrowning = false;
            return true;
        }

        private static bool Finish(State state, bool out_, string how)
        {
            Release(state);
            Last = how;
            if (out_)
            {
                Landed++;
                SteadyUntil[state.Player] = Time.fixedTime + (float)ClimbRules.Steady;
                SeaPeople.Climbed(state.Player);
            }
            else state.Blocked = Time.fixedTime + (float)ClimbRules.Again;
            WeatherModule.Write.LogInfo($"waves: the climb ends: {how}");
            return true;
        }
    }
}
