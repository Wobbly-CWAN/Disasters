using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Weather
{
    /// <summary>The people on this PC in our waves: they float, ride them and can swim; who drowns does so on our surface. Only
    /// forces, so nothing needs putting back.</summary>
    internal static class SeaPeople
    {
        private sealed class Swimmer
        {
            internal int Character;
            internal Rigidbody[] Bodies;
            internal double[] Halves, Shares;
            internal Waking Waking;
        }

        // Those the waves have taken: still carried when these have died down.
        private static readonly Dictionary<ModPlayer, Swimmer> Floating = new Dictionary<ModPlayer, Swimmer>();
        private static readonly HashSet<ModPlayer> Dead = new HashSet<ModPlayer>();
        private static bool _noMember, _noBody;

        internal static int Count => Floating.Count;

        internal static bool Floats(ModPlayer player) => Floating.ContainsKey(player);

        /// <summary>In the physics step, after the boats.</summary>
        /// <param name="waves">Off: nobody new is taken.</param>
        internal static void Step(bool waves)
        {
            if (!waves && Floating.Count == 0 && Dead.Count == 0 && WaveBoats.Aboard.Count == 0) return;
            WaveBoats.ReadPlayers();
            if (_noMember) return;
            try
            {
                foreach (var (player, character, controller, _) in WaveBoats.Players) Meet(waves, player, character, controller);
            }
            catch (MissingFieldException e) { Lack(e); }
            catch (MissingMethodException e) { Lack(e); }
        }

        internal static void End()
        {
            Floating.Clear();
            Dead.Clear();
        }

        private static void Lack(Exception e)
        {
            _noMember = true;
            End();
            WeatherModule.Write.LogWarning("waves: people sink on this game version: " + e.Message);
        }

        // Kept out of line: an older build's missing field fails here and nowhere else.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Meet(bool waves, ModPlayer player, PlayerCharacter character, PlayerController controller)
        {
            var movement = character.GetPlayerCharacterMovement();
            var head = movement ? movement.head : null;
            if (!head) return;
            var at = head.transform.position;
            // Drivers keep the stricter rule: a low boat in a trough, their head over our surface.
            if (WaveBoats.Aboard.Contains(player))
            {
                Floating.Remove(player);
                if (at.y > Sea.Surface(at.x, at.z, Sea.StepTime)) movement.bDrowning = false;
                return;
            }
            var water = movement.water;
            bool ours = !water || Sea.IsSea(water);
            if (character.IsDead())
            {
                // Only who died while the waves had them.
                if (ours && (waves || Floating.ContainsKey(player) || Dead.Contains(player)))
                {
                    Floating.Remove(player);
                    Dead.Add(player);
                    Carry(movement);
                }
                return;
            }
            Dead.Remove(player);
            var hip = character.GetHipRigidbody();
            var interactor = controller.GetPlayerControllerInteractor();
            bool sitting = interactor && ModInterop.As<ActionEnterExitInteract>(interactor.GetEnteredAction()) != null;
            if (!ours || !hip || sitting || !waves && !Floating.ContainsKey(player) || movement.bInWaterMask || movement.bNoClip
                || ModPhysics.IsClaimed(player) || Sea.Depth(hip.position.x, hip.position.z) <= 0)
            {
                Floating.Remove(player);
                return;
            }
            // The game would drown them at the flat level: its three seconds only run when the real wave is over them.
            if (at.y > Sea.Surface(at.x, at.z, Sea.StepTime) - 1) movement.bDrowning = false;
            if (Tuning.WaveSwim < 0.5 || OnDeck(hip.position))
            {
                Floating.Remove(player);
                return;
            }
            var ragdoll = character.GetRagdollController();
            if (!ragdoll) return;
            var swimmer = Of(player, character, head, hip);
            double share = Buoy(swimmer, hip);
            bool active = ragdoll.IsActiveRagdoll(), grounded = movement.IsGrounded();
            if (share <= 0 || !waves && active && grounded)
            {
                Floating.Remove(player);
                return;
            }
            Floating[player] = swimmer;
            if (active && !grounded && movement.bPlayerMoved) Swim(movement, hip, share);
            var body = character.GetPlayerBody();
            var left = body ? body.GetLeftHand() : null;
            var right = body ? body.GetRightHand() : null;
            bool holding = left && left.GetGrabbingObject() || right && right.GetGrabbingObject();
            if (swimmer.Waking.Step(Time.fixedDeltaTime, !active, share, holding, false, ragdoll.IsRagdollStateLocked())) ragdoll.Wakeup(true);
        }

        private static Swimmer Of(ModPlayer player, PlayerCharacter character, RagdollPart head, Rigidbody hip)
        {
            int id = character.GetInstanceID();
            if (Floating.TryGetValue(player, out var known) && known.Character == id) return known;
            var bodies = new List<Rigidbody>();
            foreach (var part in ModInterop.Items<RagdollPart>(character.GetPlayerBody().GetRagdollParts()))
            {
                var body = part ? part.GetRigidbody() : null;
                if (body) bodies.Add(body);
            }
            int Index(Rigidbody body) => body ? bodies.FindIndex(b => b.GetInstanceID() == body.GetInstanceID()) : -1;
            var joined = new int[bodies.Count];
            for (int i = 0; i < joined.Length; i++)
            {
                var joint = bodies[i].GetComponent<Joint>();
                joined[i] = joint ? Index(joint.connectedBody) : -1;
            }
            var parts = PeopleRules.Parts(joined, Index(head.GetRigidbody()), Index(hip));
            var halves = new double[parts.Length];
            for (int i = 0; i < parts.Length; i++) halves[i] = PeopleRules.HalfHeight(parts[i]);
            return new Swimmer { Character = id, Bodies = bodies.ToArray(), Halves = halves, Shares = new double[parts.Length] };
        }

        // The sea is asked once, at the hip; the other parts lie on its slope there. Returns the mean share under.
        private static double Buoy(Swimmer swimmer, Rigidbody hip)
        {
            var at = hip.position;
            var sea = WaveField.Shape;
            sea.At(at.x, at.z, Sea.StepTime, SeaDepth.At(at.x, at.z), null, out var water);
            double gravity = Physics.gravity.magnitude, sum = 0;
            for (int i = 0; i < swimmer.Bodies.Length; i++)
            {
                var body = swimmer.Bodies[i];
                if (!body || body.isKinematic) continue;
                var p = body.position;
                double surface = Sea.Level + water.Y + water.Gx * (p.x - at.x) + water.Gz * (p.z - at.z);
                double share = PeopleRules.Share(surface, p.y, swimmer.Halves[i]);
                sum += share;
                if (share <= 0) continue;
                var speed = body.velocity;
                var moving = new V3(speed.x, speed.y, speed.z);
                var flow = BoatRules.Flow(water, surface - p.y, sea.Height, sea.CrestSpeed, speed.z);
                var push = PeopleRules.Push(share, flow, PeopleRules.Rise(water, moving), moving, gravity);
                body.AddForce(new Vector3((float)push.X, (float)push.Y, (float)push.Z), ForceMode.Acceleration);
            }
            return swimmer.Bodies.Length == 0 ? 0 : sum / swimmer.Bodies.Length;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Swim(PlayerCharacterMovement movement, Rigidbody hip, double share)
        {
            // The input as the game reads it: its own copy is wiped while nobody stands on anything.
            var input = movement.playerInput;
            if (!input) return;
            var latest = input.GetLatestInput();
            var stick = movement.GetMovement(latest.horizontal, latest.vertical);
            var to = hip.transform.forward * stick.y + hip.transform.right * stick.x;
            var at = hip.position;
            var sea = WaveField.Shape;
            sea.At(at.x, at.z, Sea.StepTime, SeaDepth.At(at.x, at.z), null, out var water);
            var flow = BoatRules.Flow(water, Sea.Level + water.Y - at.y, sea.Height, sea.CrestSpeed, hip.velocity.z);
            var add = PeopleRules.Stroke(share, flow, new V3(to.x, 0, to.z));
            hip.AddForce(new Vector3((float)add.X, 0f, (float)add.Z), ForceMode.VelocityChange);
        }

        private static bool OnDeck(Vector3 at)
        {
            foreach (var boat in WaveBoats.All)
            {
                if (!boat.Handed || boat.Points == null || !boat.Body || boat.Body.transform.up.y <= 0.5f) continue;
                var p = Quaternion.Inverse(boat.Body.rotation) * (at - boat.Body.position);
                if (PeopleRules.Within(new V3(p.x, p.y, p.z), boat.Low, boat.High)) return true;
            }
            return false;
        }

        // A drowned body rises to the game's flat level and bobs there; ours comes after the game's own move.
        private static void Carry(PlayerCharacterMovement movement)
        {
            if (_noBody) return;
            try { Follow(movement); }
            catch (MissingFieldException e)
            {
                _noBody = true;
                WeatherModule.Write.LogWarning("waves: the drowned stay at the flat level on this game version: " + e.Message);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Follow(PlayerCharacterMovement movement)
        {
            var body = movement.fakeDeathBody;
            if (!body) return;
            var at = body.position;
            if (Sea.Depth(at.x, at.z) <= 0) return;
            var sea = WaveField.Shape;
            sea.At(at.x, at.z, Sea.StepTime, SeaDepth.At(at.x, at.z), null, out var water);
            at.y = (float)PeopleRules.Follow(at.y, Sea.Level + water.Y, water.Uy, Time.fixedDeltaTime);
            body.MovePosition(at);
        }
    }
}
