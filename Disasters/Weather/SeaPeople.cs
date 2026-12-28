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
            internal bool[] Limbs;
        }

        /// <summary>Where the last step left a player.</summary>
        internal enum Left { Unseen, Aboard, Dead, NotSea, NoHip, Sitting, Still, Masked, Noclip, Claimed, NoDepth, SwimOff, Deck, NoRagdoll, Dry, Stands, Floats, Climbs }

        private struct Note
        {
            internal Left Left;
            internal double Share, Down;
            internal bool Deck, Holding;
        }

        // Those the waves have taken: still carried when these have died down.
        private static readonly Dictionary<ModPlayer, Swimmer> Floating = new Dictionary<ModPlayer, Swimmer>();
        private static readonly HashSet<ModPlayer> Dead = new HashSet<ModPlayer>();
        // Kept apart from those afloat: a body tossed clear of the water, or lying on a deck, goes on waking.
        private static readonly Dictionary<ModPlayer, Waking> Down = new Dictionary<ModPlayer, Waking>();
        private static readonly Dictionary<ModPlayer, Note> Notes = new Dictionary<ModPlayer, Note>();
        private static readonly List<ModPlayer> Gone = new List<ModPlayer>();
        private static bool _noMember, _noBody;

        internal static int Count => Floating.Count;

        internal static bool Floats(ModPlayer player) => Floating.ContainsKey(player);

        /// <summary>How many knocked-out players have been woken, for the self-test.</summary>
        internal static int Woken { get; private set; }

        /// <summary>For the self-test: what the waking goes by.</summary>
        internal static string DownLine(ModPlayer player)
        {
            Notes.TryGetValue(player, out var note);
            var controller = ModInterop.As<PlayerController>(player.GameController);
            var character = controller != null ? controller.GetPlayerCharacter() : null;
            var movement = character ? character.GetPlayerCharacterMovement() : null;
            var ragdoll = character ? character.GetRagdollController() : null;
            return $"down {note.Down:F1} s, share {note.Share:F2}, deck {note.Deck}, holding {note.Holding}, "
                   + $"locked {(ragdoll ? ragdoll.IsRagdollStateLocked().ToString() : "-")}, grounded {(movement ? movement.IsGrounded().ToString() : "-")}, "
                   + $"claimed {ModPhysics.IsClaimed(player)}, {note.Left}";
        }

        /// <summary>In the physics step, after the boats.</summary>
        /// <param name="waves">Off: nobody new is taken.</param>
        internal static void Step(bool waves)
        {
            if (!waves && Floating.Count == 0 && Dead.Count == 0 && Down.Count == 0 && WaveBoats.Aboard.Count == 0 && !ClimbOut.Any
                && SwimBody.Count == 0) return;
            WaveBoats.ReadPlayers();
            if (_noMember) return;
            try
            {
                foreach (var (player, character, controller, _) in WaveBoats.Players) Meet(waves, player, character, controller);
                ForgetGone();
                SwimBody.Finish();
            }
            catch (MissingFieldException e) { Lack(e); }
            catch (MissingMethodException e) { Lack(e); }
        }

        /// <summary>Out of the water over a ledge: the deck rule may take them from here.</summary>
        internal static void Climbed(ModPlayer player) => Floating.Remove(player);

        internal static void End()
        {
            ClimbOut.End();
            SwimBody.End();
            Floating.Clear();
            Dead.Clear();
            Down.Clear();
            Notes.Clear();
        }

        private static bool Here(ModPlayer player)
        {
            foreach (var (other, _, _, _) in WaveBoats.Players)
                if (other == player) return true;
            return false;
        }

        private static void ForgetGone()
        {
            ClimbOut.Prune(Here);
            SwimBody.Prune(Here);
            if (Down.Count == 0) return;
            foreach (var player in Down.Keys)
                if (!Here(player)) Gone.Add(player);
            foreach (var player in Gone) Down.Remove(player);
            Gone.Clear();
        }

        // Out of the waves' hands altogether, and why.
        private static void Drop(ModPlayer player, Left why)
        {
            ClimbOut.Stop(player);
            SwimBody.Drop(player);
            Floating.Remove(player);
            Down.Remove(player);
            Notes[player] = new Note { Left = why };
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
                Drop(player, Left.Aboard);
                if (at.y > Sea.Surface(at.x, at.z, Sea.StepTime)) movement.bDrowning = false;
                return;
            }
            var water = movement.water;
            bool ours = !water || Sea.IsSea(water);
            if (character.IsDead())
            {
                ClimbOut.Stop(player);
                SwimBody.Drop(player);
                Down.Remove(player);
                Notes[player] = new Note { Left = Left.Dead };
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
            bool masked = movement.bInWaterMask || hip && Sea.IsDry(hip.position);
            // Mid-climb, dry ground under the hip and no sea there are what success looks like.
            bool climbing = ClimbOut.Busy(player);
            if (!ours && !climbing || !hip || sitting || !waves && !Floating.ContainsKey(player) || masked && !climbing || movement.bNoClip
                || ModPhysics.IsClaimed(player) || !climbing && Bare(hip.position.x, hip.position.z))
            {
                Drop(player, !ours ? Left.NotSea : !hip ? Left.NoHip : sitting ? Left.Sitting : !waves && !Floating.ContainsKey(player) ? Left.Still
                    : masked ? Left.Masked : movement.bNoClip ? Left.Noclip : ModPhysics.IsClaimed(player) ? Left.Claimed : Left.NoDepth);
                return;
            }
            // The game would drown them at the flat level: its three seconds only run when the real wave is over them.
            if (at.y > Sea.Surface(at.x, at.z, Sea.StepTime) - 1) movement.bDrowning = false;
            if (Tuning.WaveSwim < 0.5)
            {
                Drop(player, Left.SwimOff);
                return;
            }
            var ragdoll = character.GetRagdollController();
            if (!climbing && OnDeck(Floating.ContainsKey(player), hip.position))
            {
                // No buoyancy on a deck, but one knocked out there wakes too.
                ClimbOut.Stop(player);
                Floating.Remove(player);
                if (ragdoll) Wake(player, character, ragdoll, Left.Deck, 0, waves);
                return;
            }
            if (!ragdoll)
            {
                Drop(player, Left.NoRagdoll);
                return;
            }
            Notes.TryGetValue(player, out var last);
            if (ClimbOut.Step(player, character, movement, ragdoll, hip, last.Share))
            {
                Down.Remove(player);
                last.Left = Left.Climbs;
                Notes[player] = last;
                SwimBody.Step(player, character, movement, ragdoll, hip, true);
                return;
            }
            var swimmer = Of(player, character, head, hip);
            double share = Buoy(swimmer, hip, Sea.Swim == null ? 1 : Sea.Swim(character), ClimbOut.Steady(player), SwimBody.Weight(player));
            bool active = ragdoll.IsActiveRagdoll(), grounded = movement.IsGrounded();
            var left = share <= 0 ? Left.Dry : !waves && active && grounded ? Left.Stands : Left.Floats;
            // Before the dry return: a hop out of the water only drains the time down.
            Wake(player, character, ragdoll, left, share, false);
            // Also when they only stopped floating: the pose blends out. Never started by that.
            if (left == Left.Floats || SwimBody.Weight(player) > 0) SwimBody.Step(player, character, movement, ragdoll, hip, left == Left.Floats);
            bool leaning = SwimBody.Weight(player) > 0;
            if (active && movement.bPlayerMoved && (left == Left.Floats && !grounded || leaning))
                Swim(movement, hip, share, leaning, left == Left.Floats && !grounded);
            if (left != Left.Floats)
            {
                Floating.Remove(player);
                return;
            }
            Floating[player] = swimmer;
        }

        private static void Wake(ModPlayer player, PlayerCharacter character, RagdollController ragdoll, Left left, double share, bool deck)
        {
            Notes.TryGetValue(player, out var note);
            note.Left = left;
            note.Share = share;
            note.Deck = deck;
            if (ragdoll.IsActiveRagdoll())
            {
                Down.Remove(player);
                note.Down = 0;
                note.Holding = false;
                Notes[player] = note;
                return;
            }
            var body = character.GetPlayerBody();
            var leftHand = body ? body.GetLeftHand() : null;
            var rightHand = body ? body.GetRightHand() : null;
            note.Holding = leftHand && leftHand.GetGrabbingObject() || rightHand && rightHand.GetGrabbingObject();
            bool first = !Down.TryGetValue(player, out var waking);
            note.Down = (first ? 0 : note.Down) + Time.fixedDeltaTime;
            bool wake = waking.Step(Time.fixedDeltaTime, true, share, deck, note.Holding, false, ragdoll.IsRagdollStateLocked());
            Down[player] = waking;
            Notes[player] = note;
            if (!wake) return;
            ragdoll.Wakeup(true);
            Woken++;
            WeatherModule.Write.LogInfo($"waves: woke a player after {note.Down:F1} s down, {(deck ? "in a boat" : "in the water")}");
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
            var limbs = Array.ConvertAll(parts, part => part == BodyPart.Arm || part == BodyPart.UpperLeg || part == BodyPart.LowerLeg);
            return new Swimmer { Character = id, Bodies = bodies.ToArray(), Halves = halves, Limbs = limbs, Shares = new double[parts.Length] };
        }

        // The sea is asked once, at the hip; the other parts lie on its slope there. Returns the mean share under.
        /// <param name="posed">The swim pose's weight: by it the moving limbs meet the water with the swimmer's mean speed.</param>
        private static double Buoy(Swimmer swimmer, Rigidbody hip, double lift, bool steady, double posed)
        {
            var mean = new V3(0, 0, 0);
            if (posed > 0)
            {
                int count = 0;
                foreach (var part in swimmer.Bodies)
                {
                    if (!part) continue;
                    var v = part.velocity;
                    mean += new V3(v.x, v.y, v.z);
                    count++;
                }
                if (count > 0) mean *= 1.0 / count;
            }
            var at = hip.position;
            var sea = WaveField.Shape;
            Sea.At(at.x, at.z, Sea.StepTime, null, out var water);
            double gravity = Physics.gravity.magnitude, sum = 0;
            var drift = Sea.DriftAt(at.x, at.z);
            var now = Sea.Surging;
            bool surging = now != null && now.Left > 0, front = surging && now.Surge.InFront(at.x, at.z, now.At(Sea.StepTime));
            double ground = surging ? now.Surge.Ground.At(at.x, at.z) : 0;
            double most = PeopleRules.Most(front, ground), hold = PeopleRules.Hold(front, ground);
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
                if (posed > 0 && swimmer.Limbs[i]) moving = PeopleRules.Limb(moving, mean, posed);
                var flow = BoatRules.Flow(water, surface - p.y, sea.Height, sea.CrestSpeed, speed.z) + drift;
                double rise = PeopleRules.Rise(water, moving);
                if (surging)
                {
                    flow = PeopleRules.Capped(flow);
                    rise += PeopleRules.Surfaces(front, ground, surface - p.y);
                }
                var push = PeopleRules.Push(share, flow, rise, moving, gravity, most, hold);
                // A tired swimmer's lift is what goes. Just climbed out, the next crest doesn't sweep them off.
                double side = steady ? 0 : 1;
                body.AddForce(new Vector3((float)(push.X * side), (float)(push.Y * lift), (float)(push.Z * side)), ForceMode.Acceleration);
            }
            return swimmer.Bodies.Length == 0 ? 0 : sum / swimmer.Bodies.Length;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Swim(PlayerCharacterMovement movement, Rigidbody hip, double share, bool leaning, bool afloat)
        {
            // The input as the game reads it: its own copy is wiped while nobody stands on anything.
            var input = movement.playerInput;
            if (!input) return;
            var latest = input.GetLatestInput();
            var stick = movement.GetMovement(latest.horizontal, latest.vertical);
            var led = hip.transform.forward * stick.y + hip.transform.right * stick.x;
            var to = new V3(led.x, 0, led.z);
            var add = new V3(0, 0, 0);
            // A leaning swimmer's hip leads down and ahead: what that takes of the speed is given back.
            if (leaning)
            {
                var ahead = hip.transform.forward;
                var f = new V3(ahead.x, 0, ahead.z);
                if (f.Length > 0.1)
                {
                    f *= 1 / f.Length;
                    var flat = f * stick.y + new V3(f.Z, 0, -f.X) * stick.x;
                    add = PeopleRules.Upright(flat, to, movement.GetSpeedMultiplier());
                    to = flat;
                }
            }
            if (afloat)
            {
                var at = hip.position;
                var sea = WaveField.Shape;
                Sea.At(at.x, at.z, Sea.StepTime, null, out var water);
                var flow = BoatRules.Flow(water, Sea.Level + water.Y - at.y, sea.Height, sea.CrestSpeed, hip.velocity.z)
                           + (Sea.DriftAt(at.x, at.z));
                if (Sea.Surging != null && Sea.Surging.Left > 0) flow = PeopleRules.Capped(flow);
                add += PeopleRules.Stroke(share, flow, to);
            }
            hip.AddForce(new Vector3((float)add.X, 0f, (float)add.Z), ForceMode.VelocityChange);
        }

        private static bool OnDeck(bool swimmer, Vector3 at)
        {
            foreach (var boat in WaveBoats.All)
            {
                if (!boat.Handed || boat.Points == null || !boat.Body || boat.Body.transform.up.y <= 0.5f) continue;
                var p = Quaternion.Inverse(boat.Body.rotation) * (at - boat.Body.position);
                if (PeopleRules.OnDeck(swimmer, new V3(p.x, p.y, p.z), new V3(boat.Low.X, boat.DeckLow, boat.Low.Z), boat.High)) return true;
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

        // Dry ground that no wave is over. Never by the water's thickness alone: drawn back over wet ground it is still the sea,
        // and the line that stops the game's drowning must run.
        private static bool Bare(double x, double z) => Sea.Depth(x, z) <= 0 && Sea.Surface(x, z, Sea.StepTime) <= Sea.Ground(x, z) + 0.05;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Follow(PlayerCharacterMovement movement)
        {
            var body = movement.fakeDeathBody;
            if (!body) return;
            var at = body.position;
            if (Bare(at.x, at.z)) return;
            Sea.At(at.x, at.z, Sea.StepTime, null, out var water);
            at.y = (float)PeopleRules.Follow(at.y, Sea.Level + water.Y, water.Uy, Time.fixedDeltaTime);
            body.MovePosition(at);
        }
    }
}
