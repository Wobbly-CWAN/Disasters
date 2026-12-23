// Mode = players (also a section of Mode = all): players on foot and shelter in the game (B14 to B20 without B80, B64,
// B79, B81). Each check puts the player on open ground, brings a tornado and cleans up after itself. Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private PatchGroup _noKnockout, _steering;
        private int _groups;   // a patch group's name can't be used twice in one launch
        private Func<Type> _cheats;
        private GameObject _roof;
        private static PlayerCharacterMovement _steered;
        private static Vector3 _steer;

        private IEnumerator Players()
        {
            yield return Ready();
            HookLog(null);
            PlayerCatch.Picked = PlayerCatch.Threw = 0;
            yield return Guard("B14 B15 on the path", OnThePath(), 200f);
            yield return PlayerDone();
            yield return Guard("B16 B17 cover", UnderCover(), 150f);
            yield return PlayerDone();
            yield return Guard("B18 no knockout", KnockoutBlocked(), 90f);
            yield return PlayerDone();
            yield return Guard("B18 no knockout rule, from afar", RuleFromAfar(), 120f);
            yield return PlayerDone();
            yield return Guard("B64 outer ring", OuterRing(), 90f);
            yield return PlayerDone();
            yield return Guard("B19 runs away", RunsAway(), 120f);
            yield return PlayerDone();
            yield return Guard("B147 drag changes a running tornado", DragSetting(), 90f);
            yield return PlayerDone();
            yield return Guard("B148 indoors, 30 m beside", IndoorsBeside(), 120f);
            yield return PlayerDone();
            yield return Guard("B149 lifted beside a building", BesideABuilding(), 120f);
            yield return PlayerDone();
            _aimKind = TornadoKind.Super;
            try { yield return Guard("B151 a super throws a player high", SuperThrow(), 200f); }
            finally { _aimKind = TornadoKind.Normal; }
            yield return PlayerDone();
            yield return Guard("B20 two players", TwoPlayers(), 220f);
            yield return PlayerDone();
            yield return Guard("B79 holding a prop", HoldingAProp(), 150f);
            yield return PlayerDone();
            yield return Guard("B81 mod off in the air", ModOffAloft(), 150f);
            yield return PlayerDone();
            UnhookLog();
            // B17 and B81 stop a tornado while the player is in the air, so up to three pick-ups may have no throw.
            int picked = PlayerCatch.Picked, threw = PlayerCatch.Threw;
            Info($"DATA players: picked up {picked}, threw {threw}");
            Check("M1 picked up and threw match about one to one", picked > 0 && threw <= picked && picked - threw <= 3, $"{picked} and {threw}");
            Check("D no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
        }

        private IEnumerator Several()
        {
            yield return Ready();
            HookLog(null);
            yield return Guard("B95 several tornados", Crowd(), 440f);
            yield return PlayerDone();
            UnhookLog();
            Check("D no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
        }

        private void RestorePlayers()
        {
            _noKnockout?.Harmony.UnpatchSelf();
            _steering?.Harmony.UnpatchSelf();
            _noKnockout = _steering = null;
            if (_cheats != null) PlayerCatch.NoKnockout.Rules = _cheats;
            _cheats = null;
            _steered = null;
            if (_roof) Object.Destroy(_roof);
        }

        private IEnumerator PlayerDone()
        {
            Engine.End();
            RestorePlayers();
            CleanSpawned();
            Unpin();
            ShowUi(true);
            yield return DropJoinedPlayers();
            // B81 turns the mod off; on again even when it didn't get that far.
            if (_activated) Settings.Active.Value = true;
            var character = Character();
            character.GetRagdollController().Wakeup(true);
            yield return Wait(3f);
        }

        // ------------------------------------------------------------------ where

        private static bool Open(Vector3 at) =>
            Ground.Terrain(at.x, at.z, out var h) && h > PathBuilder.SeaLevel + 1 && Mathf.Abs((float)h - at.y) < 1.5f
            && Ground.RoofRays(at + Vector3.up * 1.5f, null) == 0
            && !Physics.CheckSphere(at + Vector3.up * 1.6f, 0.8f, LayerMask.GetMask("Building", "World", "WorldLarge"), QueryTriggerInteraction.Ignore);

        private static Vector3 Floor(Vector3 at)
        {
            if (Ground.Terrain(at.x, at.z, out var h)) at.y = (float)h;
            return at;
        }

        // Nothing in the way of a run from here.
        private static bool Clear(Vector3 from, Vector3 along, float metres)
        {
            for (float d = 4f; d <= metres; d += 4f)
            {
                var at = Floor(from + along * d);
                if (Ground.RoofRays(at + Vector3.up * 1.5f, null) > 0) return false;
                if (Physics.CheckSphere(at + Vector3.up * 1.6f, 0.8f, LayerMask.GetMask("Building", "World", "WorldLarge"), QueryTriggerInteraction.Ignore))
                    return false;
            }
            return true;
        }

        private IEnumerator OpenSpot(Action<Vector3> found)
        {
            yield return Teleport(City);
            var centre = Character().GetPlayerPosition();
            for (float r = 0f; r <= 120f; r += 15f)
                for (int a = 0; a < 360; a += 30)
                {
                    var at = Floor(centre + Quaternion.Euler(0, a, 0) * Vector3.forward * r);
                    if (!Open(at)) continue;
                    found(at);
                    yield break;
                }
            Check("D open ground near the city", false);
            found(Floor(centre));
        }

        // A tornado that passes within maxMiss of the point, arriving lead seconds from its start; meets is where the path is
        // then, and good says the place will do.
        private TornadoPlan PlanAt(Vector3 point, double height, double lead, float maxMiss, Func<Vector3, TornadoPlan, bool> good,
                                          out Vector3 meets)
        {
            TornadoPlan plan = null;
            meets = point;
            bool found = false;
            for (uint seed = 1; seed <= 300 && !found; seed++)
            {
                plan = Aim(point, height, seed, lead, out var at);
                meets = Floor(at);
                found = Vector3.Distance(Floor(at), Floor(point)) <= maxMiss && (good == null || good(meets, plan));
            }
            // Seed 300 is returned either way; a wrong place must not pass silently.
            if (!found) Check("D a plan for this test", false, $"none of 300 near {point}");
            return plan;
        }

        // The tornado moved onto the spot: a path moves with its target, but on real ground it may choose another direction.
        private static TornadoPlan PlanOn(Vector3 spot, double height, double lead, uint seed)
        {
            var target = spot;
            for (int i = 0; i < 5; i++)
            {
                var plan = Aim(target, height, seed, lead, out var at);
                var off = spot - at;
                off.y = 0f;
                if (off.magnitude < 1f) return plan;
                target += off;
            }
            return null;
        }

        private static Vector3 Heading(TornadoPlan plan)
        {
            var path = plan.Path;
            Point2 a = path.At(path.ArrivalAge), b = path.At(path.ArrivalAge + 1);
            return new Vector3((float)(b.X - a.X), 0, (float)(b.Z - a.Z)).normalized;
        }

        private IEnumerator Stand(Vector3 at)
        {
            var character = Character();
            character.SetPlayerPositionAndRotation(at + Vector3.up * 1.2f, character.GetPlayerRotation(), true);
            character.GetRagdollController().Wakeup(true);
            yield return Wait(4f);
        }

        // ------------------------------------------------------------------ watching

        private static uint IdOfPlayer(int local)
        {
            var character = Character(local);
            foreach (var player in Net.LocalPlayers)
            {
                var controller = ModInterop.As<PlayerController>(player.GameController);
                if (controller != null && character && controller.GetPlayerCharacter()
                    && controller.GetPlayerCharacter().GetInstanceID() == character.GetInstanceID()) return player.NetworkId;
            }
            return 0;
        }

        private static PlayerCatch.Local Caught(uint id) => PlayerCatch.Entries.TryGetValue(id, out var one) ? one : null;

        private static Vector3 Hip(int local = 0) => Character(local).GetHipRigidbody().position;

        // The most a player was touched by while watching: the entry is gone once the tornado is.
        private sealed class Touched
        {
            internal int Lifts, Pushes, Throws;
            internal float Moved, Up;
            internal bool Knocked;

            internal void Look(uint id, int local, Vector3 from)
            {
                var one = Caught(id);
                if (one != null)
                {
                    Lifts = Math.Max(Lifts, one.Lifts);
                    Pushes = Math.Max(Pushes, one.Pushes);
                    Throws = Math.Max(Throws, one.Throws);
                }
                var at = Hip(local);
                var flat = at - from;
                flat.y = 0;
                Moved = Mathf.Max(Moved, flat.magnitude);
                Up = Mathf.Max(Up, at.y - from.y);
                Knocked |= Character(local).GetRagdollController().IsKnockedout();
            }

            public override string ToString() => $"lifts {Lifts}, pushed {Pushes} steps, moved {Moved:F1} m, up {Up:F1} m, knocked out {Knocked}";
        }

        private static IEnumerator Watching(float seconds, Action look, Func<bool> enough = null)
        {
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                if (_intruder != null) yield break;
                look();
                if (enough != null && enough()) yield break;
                yield return null;
            }
        }

        // Lying down, on the ground and alive, then up again as a jump gets them up.
        private IEnumerator StandsUp(string id, int local = 0)
        {
            var character = Character(local);
            var ragdoll = character.GetRagdollController();
            var hip = character.GetHipRigidbody();
            var landed = new Outcome();
            yield return Until(() => character.GetPlayerCharacterMovement().IsGrounded() && hip.velocity.magnitude < 3f, 20f, landed);
            Check($"{id} lands alive", landed.Ok && !character.IsDead(), $"grounded {landed.Ok}, dead {character.IsDead()}");
            for (float t = 0; t < 10f && ragdoll.IsKnockedout(); t += 0.5f)
            {
                ragdoll.Wakeup();
                yield return Wait(0.5f);
            }
            Check($"{id} stands up after jump", !ragdoll.IsKnockedout());
        }

        // ------------------------------------------------------------------ B14, B15

        private IEnumerator OnThePath()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return PathRun(spot, "players-out", true);
            yield return PlayerDone();
            yield return PathRun(spot, "players-own", false);
        }

        // One throw with five pictures, from a pinned camera (and with the checks) or from the player's own.
        private IEnumerator PathRun(Vector3 spot, string shots, bool outside)
        {
            var plan = PlanAt(spot, 45, 12, 30f, (at, p) => Open(at), out var meets);
            yield return Stand(meets);
            var character = Character();
            uint id = IdOfPlayer(0);
            var parts = ModInterop.Items<RagdollPart>(character.GetPlayerBody().GetRagdollParts()).ToList();
            var rest = parts.Select(p => p.transform.localPosition).ToArray();
            var head = character.GetPlayerBody().GetHead().GetRigidbody();
            var hip = character.GetHipRigidbody();
            float headHip = (head.position - hip.position).magnitude, change = 0f;
            int samples = 0, snaps = 0;
            var from = Hip();
            var seen = new Touched();
            if (outside) yield return Pin(meets + Vector3.Cross(Vector3.up, Heading(plan)) * 60f + Vector3.up * 20f, meets + Vector3.up * 14f);
            else ShowUi(false);
            Engine.Start(plan, _lead);
            yield return Watching(25f, () => seen.Look(id, 0, from), () => seen.Lifts > 0);
            var moments = new Queue<float>(new[] { 0f, 1.5f, 3f, 5f, 7f });
            int frame = 1;
            for (float t = 0; t < 9f; t += Time.deltaTime)
            {
                seen.Look(id, 0, from);
                for (int i = 0; i < parts.Count; i++)
                {
                    if (parts[i].bParent) continue;
                    samples++;
                    if ((parts[i].transform.localPosition - rest[i]).magnitude >= 0.3f) snaps++;
                }
                change = Mathf.Max(change, Mathf.Abs((head.position - hip.position).magnitude - headHip));
                if (moments.Count > 0 && t >= moments.Peek())
                {
                    moments.Dequeue();
                    yield return Shot($"{shots}-{frame++}");
                }
                yield return null;
            }
            var one = Caught(id);
            double took = one != null && one.ThrownAt >= 0 ? one.ThrownAt - one.State.LiftedAt : -1;
            double height = one != null ? one.ThrownHeight : 0;
            Engine.StopAll();
            if (!outside) yield break;
            Info($"DATA B14 {seen}, thrown after {took:F1} s at {height:F0} m");
            Check("B14 knocked out", seen.Lifts > 0 && seen.Knocked, seen.ToString());
            Check("B14 up 15 m or more", seen.Up >= 15f, $"{seen.Up:F1} m");
            Check("B14 thrown within 7 s", took >= 0 && took <= 7, $"{took:F1} s");
            float share = samples > 0 ? 100f * snaps / samples : 100f;
            Check("B15 the body holds together", samples > 0 && share < 5f && change < 0.3f,
                  $"{snaps} of {samples} part samples snapped ({share:F2}%), head to hip changed {change:F2} m");
            yield return StandsUp("B14");
        }

        // ------------------------------------------------------------------ B16, B17

        // A plain slab over the spot, on the layer buildings are on.
        private void Roof(Vector3 floor)
        {
            _roof = new GameObject("DisastersSelfTest roof") { layer = LayerMask.NameToLayer("Building") };
            _roof.transform.position = floor + Vector3.up * 5f;
            ModInterop.AddComponent<BoxCollider>(_roof).size = new Vector3(6f, 0.4f, 6f);
        }

        private static bool FindTree(out Vector3 under)
        {
            foreach (var terrain in Terrain.activeTerrains)
            {
                var data = terrain.terrainData;
                var trees = data.treeInstances;
                for (int i = 0; i < trees.Length; i++)
                {
                    var at = Floor(Vector3.Scale(trees[i].position, data.size) + terrain.transform.position + Vector3.right * 1.2f);
                    if (Vector3.Distance(at, City) > 250f) continue;
                    var head = at + Vector3.up * 1.5f;
                    if (Ground.RoofRays(head, null) > 0) continue;
                    if (!Physics.Raycast(head, Vector3.up, out var hit, 30f, LayerMask.GetMask("Terrain"), QueryTriggerInteraction.Ignore)
                        || !(hit.collider is TerrainCollider)) continue;
                    under = at;
                    return true;
                }
            }
            under = default;
            return false;
        }

        private IEnumerator UnderCover()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, 45, 4, 8f, (at, p) => Open(at), out var meets);
            yield return Stand(meets);
            Roof(Floor(meets));
            yield return Wait(1f);
            uint id = IdOfPlayer(0);
            var from = Hip();
            var seen = new Touched();
            Engine.Start(plan, _lead);
            yield return Watching(14f, () => seen.Look(id, 0, from));
            Check("B16 under a roof: not touched", seen.Lifts == 0 && seen.Pushes == 0 && !seen.Knocked && seen.Moved < 1.5f, seen.ToString());
            yield return PlayerDone();

            yield return Teleport(City);
            if (!FindTree(out var tree)) { Skip("B17 under a tree", "no tree near the city"); yield break; }
            plan = PlanAt(tree, 45, 8, 8f, null, out _);
            yield return Stand(tree);
            from = Hip();
            seen = new Touched();
            Engine.Start(plan, _lead);
            yield return Watching(20f, () => seen.Look(id, 0, from), () => seen.Lifts > 0);
            Check("B17 under a tree: taken", seen.Lifts > 0, seen.ToString());
            Engine.StopAll();
            yield return StandsUp("B17");
        }

        // ------------------------------------------------------------------ B18, B64, B19

        private static bool RefuseKnockout() => false;

        private IEnumerator KnockoutBlocked()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            // Already over the player when it starts: the outer ring before a first refusal is another matter.
            var plan = PlanAt(spot, 45, 0, 8f, (at, p) => Open(at), out var meets);
            yield return Stand(meets);
            _noKnockout = ModPatches.Group(this, "test no knockout", g => g.Patch(g.Method(typeof(RagdollController), "Knockout"),
                prefix: new HarmonyMethod(typeof(SelfTest), nameof(RefuseKnockout))));
            Check("B18 the knockout patch applies", _noKnockout.Active, _noKnockout.Error);
            uint id = IdOfPlayer(0);
            var from = Hip();
            var seen = new Touched();
            Engine.Start(plan, _lead);
            yield return Watching(10f, () => seen.Look(id, 0, from));
            Check("B18 no knockout: moved under 0.5 m", seen.Lifts == 0 && !seen.Knocked && seen.Moved < 0.5f, seen.ToString());
        }

        // Stands in for the Cheats Menu's class, which a test copy may not have, so the mod's own lookup is what runs.
        private enum TestRule { NoKnockout }

        private static class TestCheats
        {
            internal static bool On(TestRule rule) => rule == TestRule.NoKnockout;
        }

        private IEnumerator RuleFromAfar()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, 45, 16, 8f, (at, p) => Open(at), out var meets);
            yield return Stand(meets);
            _cheats = PlayerCatch.NoKnockout.Rules;
            PlayerCatch.NoKnockout.Rules = () => typeof(TestCheats);
            uint id = IdOfPlayer(0);
            var from = Hip();
            var seen = new Touched();
            Engine.Start(plan, _lead);
            float inRing = 0f;
            yield return Watching(30f, () =>
            {
                seen.Look(id, 0, from);
                if (Engine.Vortexes.Count == 0) return;
                var twister = ObjectCatch.Twister(Engine.Vortexes[0]);
                var at = Hip();
                if (ObjectCatch.Active(Engine.Vortexes[0])
                    && Catch.Distance(twister, new V3(at.x, at.y, at.z)) <= Catch.PullRadius(CatchKind.Player, twister)) inRing += Time.deltaTime;
            });
            Check("B18 the tornado came over the player", inRing > 2f, $"{inRing:F1} s inside its pull");
            Check("B18 no knockout rule: never pushed, moved under 0.5 m", seen.Lifts == 0 && seen.Pushes == 0 && !seen.Knocked && seen.Moved < 0.5f,
                  seen.ToString());
        }

        // Every layer but those the player's own colliders are on.
        private static int SolidButPlayer()
        {
            int mask = ~0;
            foreach (var c in Character().GetComponentsInChildren<Collider>()) mask &= ~(1 << c.gameObject.layer);
            return mask;
        }

        // Room for a standing player, from 0.3 m over the ground, and no step over 0.3 m on the way.
        private static bool FreeWay(Vector3 from, Vector3 along, float metres)
        {
            const float Radius = 0.4f, Height = 1.8f, Step = 0.3f;
            int mask = SolidButPlayer();
            Vector3 low = from + Vector3.up * (Step + Radius), high = from + Vector3.up * (Height - Radius);
            if (Physics.CheckCapsule(low, high, Radius, mask, QueryTriggerInteraction.Ignore)
                || Physics.CapsuleCast(low, high, Radius, along, metres, mask, QueryTriggerInteraction.Ignore)) return false;
            float last = from.y;
            for (float d = 0f; d <= metres; d += 0.25f)
            {
                if (!Physics.Raycast(from + along * d + Vector3.up * 1.5f, Vector3.down, out var hit, 4f, mask, QueryTriggerInteraction.Ignore)
                    || Mathf.Abs(hit.point.y - last) > Step) return false;
                last = hit.point.y;
            }
            return true;
        }

        private IEnumerator OuterRing()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            Vector3 side = Vector3.zero, inward = Vector3.zero;
            bool free = false;
            // 22 m beside the path: outside the lift radius (13.5 m), inside the pull (31.5 m). The way toward the tornado has
            // to be free too, or a step or a column holds the player.
            var plan = PlanAt(spot, 45, 0, 30f, (at, p) =>
            {
                var right = Vector3.Cross(Vector3.up, Heading(p));
                foreach (var beside in new[] { right, -right })
                {
                    side = Floor(at + beside * 22f);
                    inward = -beside;
                    if (free = Open(side) && FreeWay(side, inward, 8f)) return true;
                }
                return false;
            }, out _);
            Check("B64 free ground beside the path", free);
            yield return Stand(side);
            uint id = IdOfPlayer(0);
            var from = Hip();
            var seen = new Touched();
            Engine.Start(plan, _lead);
            yield return Watching(5f, () => seen.Look(id, 0, from));
            var went = Hip() - from;
            went.y = 0;
            var ahead = Physics.SphereCastAll(Hip(), 0.3f, inward, 3f, SolidButPlayer(), QueryTriggerInteraction.Ignore)
                .OrderBy(h => h.distance).Select(h => $"{h.collider.name} at {h.distance:F1} m").FirstOrDefault();
            Info($"DATA B64 at {side}, moved {went.magnitude:F1} m, {Vector3.Angle(went, inward):F0} degrees off the way to the path; " +
                 $"ahead within 3 m: {ahead ?? "nothing"}");
            Check("B64 standing in the outer ring: moved 3 m or more", seen.Moved >= 3f, seen.ToString());
        }

        private static void Steer(PlayerCharacterMovement __instance, ref Vector2 __result)
        {
            if (!_steered || __instance.GetInstanceID() != _steered.GetInstanceID()) return;
            var hip = Character().GetHipRigidbody().transform;
            __result = new Vector2(Vector3.Dot(_steer, hip.right), Vector3.Dot(_steer, hip.forward));
        }

        private IEnumerator RunsAway(double height = 70, double lead = 20)
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var away = Vector3.zero;
            var plan = PlanAt(spot, height, lead, 90f, (at, p) =>
            {
                if (!Open(at)) return false;
                away = Vector3.Cross(Vector3.up, Heading(p));
                if (!Clear(at, away, 72f)) away = -away;
                return Clear(at, away, 72f);
            }, out var meets);
            yield return Stand(meets);
            _steering = ModPatches.Group(this, "test steering " + (++_groups), g => g.Patch(
                g.Method(typeof(PlayerCharacterMovement), "GetMovement", typeof(float), typeof(float)),
                postfix: new HarmonyMethod(typeof(SelfTest), nameof(Steer))));
            Check("B19 the movement patch applies", _steering.Active, _steering.Error);
            uint id = IdOfPlayer(0);
            var from = Hip();
            var seen = new Touched();
            Engine.Start(plan, _lead);
            // Run until clear: he steers while he is near the pull, stops outside it and starts again when it comes back.
            float ran = 0f, ranFor = 0f, turned = 0f, logged = 0f;
            double axis = double.MaxValue;
            var last = Vector3.zero;
            bool steering = false;
            double until = plan.Path.ArrivalAge + 30;
            // Where the first drag and the first lift were, and where the plan's table puts them at that size and power.
            double dragged = -1, dragWant = 0, lifted = -1, liftWant = 0;
            int pushes = 0;
            yield return Watching(70f, () =>
            {
                seen.Look(id, 0, from);
                if (Engine.Vortexes.Count == 0) return;
                var live = Engine.Vortexes[0];
                var twister = ObjectCatch.Twister(live);
                var at = Hip();
                double distance = Catch.Distance(twister, new V3(at.x, at.y, at.z));
                double pull = Catch.PullRadius(CatchKind.Player, twister);
                if (ObjectCatch.Active(live))
                {
                    double size = twister.Height * twister.Power;
                    // Beyond the drag a gust pushes too: that isn't the drag.
                    if (dragged < 0 && seen.Pushes > pushes && (live.Vortex.Gust <= 0 || distance <= pull))
                    {
                        dragged = distance;
                        dragWant = (twister.Super ? 0.70 : 1.5) * size;
                    }
                    if (lifted < 0 && seen.Lifts > 0)
                    {
                        lifted = distance;
                        liftWant = (twister.Super ? 0.30 : 0.50) * size;
                    }
                }
                pushes = seen.Pushes;
                var went = at - last;
                went.y = 0;
                last = at;
                // Measured up to the first lift only: what the throw moves them says nothing about running.
                if (steering && seen.Lifts == 0)
                {
                    ran += went.magnitude;
                    ranFor += Time.deltaTime;
                    axis = distance;
                }
                steering = distance <= pull + 10;
                if (!steering)
                {
                    _steered = null;
                    turned = 0f;
                }
                else if (!_steered || Time.time >= turned)
                {
                    turned = Time.time + 0.25f;
                    _steered = Character().GetPlayerCharacterMovement();
                    _steer = RunFrom(at, live.Vortex.Foot) * 8f;
                }
                if (live.Vortex.Age >= 0 && Time.time >= logged)
                {
                    logged = Time.time + 1f;
                    var speed = Character().GetHipRigidbody().velocity;
                    speed.y = 0;
                    Info($"DATA B19 {height:F0} m at age {live.Vortex.Age:F0}: {distance:F0} m from the axis, lift {Catch.LiftRadius(CatchKind.Player, twister):F0}, " +
                         $"pull {pull:F0}, {speed.magnitude:F1} m/s, steering {steering}, lifts {seen.Lifts}");
                }
            }, () => seen.Throws > 0 || Engine.Vortexes.Count == 0 || Engine.Vortexes[0].Vortex.Age > until);
            _steered = null;
            float pace = ranFor > 0 ? ran / ranFor : 0;
            Info($"DATA B19 ran {ran:F1} m in {ranFor:F1} s ({pace:F1} m/s) before any lift, " +
                 $"{(axis < double.MaxValue ? axis : -1):F1} m from the axis at the end of it");
            Info($"DATA B19 {height:F0} m: first dragged {dragged:F0} m from the axis (table {dragWant:F0}), first lifted {lifted:F0} m (table {liftWant:F0}); {seen}");
            // The drag takes speed off a runner, so how far they got says nothing: only that they were running.
            Check("B19 the player ran", ranFor >= 2f, $"{ranFor:F1} s");
            // Some runners get away from the smallest and from supers (offline 13 to 33%): data, unless they were never dragged.
            if (lifted < 0) Info($"DATA B19 {height:F0} m: the runner got away; {seen}");
            Check($"B19 running from a {height:F0} m tornado: dragged", dragged >= 0, seen.ToString());
        }

        private static bool Near(double measured, double want) => measured >= 0 && Math.Abs(measured - want) <= 0.15 * want;

        // Straight away from the foot, or the nearest way to it with nothing in the next 12 m.
        private static Vector3 RunFrom(Vector3 at, Vector3 foot)
        {
            var away = at - foot;
            away.y = 0;
            away.Normalize();
            foreach (float turn in new[] { 0f, 30f, -30f, 60f, -60f, 90f, -90f })
            {
                var way = Quaternion.Euler(0, turn, 0) * away;
                if (Clear(Floor(at), way, 12f)) return way;
            }
            return away;
        }

        // ------------------------------------------------------------------ B147 to B149

        // The setting a player changes with "config disasters drag 2", on a tornado that is already running.
        private IEnumerator DragSetting()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot + Vector3.right * 250f, 78, 10, 120f, null, out _);
            bool there = Plugin.Instance.Config.TryGetEntry<float>(new BepInEx.Configuration.ConfigDefinition("Fine-tuning", "drag"), out var drag);
            Check("B147 the drag setting is there", there);
            if (!there) yield break;
            Engine.Start(plan, _lead);
            var active = new Outcome();
            yield return Until(() => Engine.Vortexes.Count > 0 && ObjectCatch.Active(Engine.Vortexes[0]) && ObjectCatch.Twister(Engine.Vortexes[0]).Power > 0, 30f, active);
            Check("B147 a tornado is running", active.Ok);
            if (!active.Ok) yield break;
            // Radius for each metre of height at full power, so its growing doesn't count.
            Func<double> share = () =>
            {
                var t = ObjectCatch.Twister(Engine.Vortexes[0]);
                return Catch.PullRadius(CatchKind.Player, t) / (t.Height * t.Power);
            };
            float before = drag.Value;
            double one = share(), two;
            try
            {
                drag.Value = 2f * before;
                two = share();
            }
            finally { drag.Value = before; }
            Check("B147 drag 2 doubles a running tornado's drag radius", Math.Abs(two / one - 2) < 0.01, $"{one:F2} to {two:F2} heights");
        }

        // Under a roof well inside the lift radius: the tornado goes by and nothing happens.
        private IEnumerator IndoorsBeside()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var side = Vector3.zero;
            var plan = PlanAt(spot, 78, 15, 30f, (at, p) =>
            {
                side = Floor(at + Vector3.Cross(Vector3.up, Heading(p)) * 30f);
                return Open(side);
            }, out _);
            yield return Stand(side);
            Roof(Floor(side));
            yield return Wait(1f);
            uint id = IdOfPlayer(0);
            var from = Hip();
            var seen = new Touched();
            double nearest = double.MaxValue;
            Engine.Start(plan, _lead);
            yield return Watching(30f, () =>
            {
                seen.Look(id, 0, from);
                if (Engine.Vortexes.Count == 0) return;
                var at = Hip();
                nearest = Math.Min(nearest, Catch.Distance(ObjectCatch.Twister(Engine.Vortexes[0]), new V3(at.x, at.y, at.z)));
            });
            Check("B148 the tornado came within 35 m", nearest <= 35, $"{nearest:F0} m");
            Check("B148 indoors 30 m away: nothing moves you", seen.Lifts == 0 && seen.Pushes == 0 && !seen.Knocked && seen.Moved < 1.5f, seen.ToString());
        }

        // A block of the buildings' layer between the player and the tornado's path: the lift goes over or round it.
        private IEnumerator BesideABuilding()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            Vector3 side = Vector3.zero, inward = Vector3.zero;
            var plan = PlanAt(spot, 78, 15, 30f, (at, p) =>
            {
                inward = -Vector3.Cross(Vector3.up, Heading(p));
                side = Floor(at - inward * 30f);
                return Open(side);
            }, out _);
            yield return Stand(side);
            _roof = new GameObject("DisastersSelfTest building") { layer = LayerMask.NameToLayer("Building") };
            _roof.transform.position = Floor(side + inward * 9f) + Vector3.up * 5f;
            var box = ModInterop.AddComponent<BoxCollider>(_roof);
            box.size = new Vector3(10f, 10f, 10f);
            yield return Wait(1f);
            uint id = IdOfPlayer(0);
            var from = Hip();
            var seen = new Touched();
            int within = 0;
            Engine.Start(plan, _lead);
            yield return Watching(45f, () =>
            {
                seen.Look(id, 0, from);
                var bounds = box.bounds;
                bounds.Expand(-0.6f);
                if (bounds.Contains(Hip())) within++;
            }, () => seen.Throws > 0);
            Check("B149 the player beside the building is lifted", seen.Lifts > 0, seen.ToString());
            Check("B149 and never ends up inside it", within == 0, $"{within} frames inside");
        }

        // ------------------------------------------------------------------ B151

        private IEnumerator SuperThrow()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, 440, 45, 30f, (at, p) => Open(at), out var meets);
            yield return Stand(meets);
            uint id = IdOfPlayer(0);
            var from = Hip();
            var seen = new Touched();
            float top = 0f, fastest = 0f, thrown = -1f, apexAt = -1f;
            bool sea = false;
            int shot = 0;
            Engine.Start(plan, _lead);
            yield return Watching(100f, () =>
            {
                seen.Look(id, 0, from);
                var at = Hip();
                top = Mathf.Max(top, at.y - Floor(at).y);
                fastest = Mathf.Max(fastest, -Character().GetHipRigidbody().velocity.y);
                var one = Caught(id);
                if (one != null && one.Throws > 0 && thrown < 0f) thrown = (float)one.ThrownHeight;
                sea |= seen.Throws > 0 && InSea(at);
                if (thrown >= 0f && apexAt < 0f && Character().GetHipRigidbody().velocity.y <= 0f) apexAt = Time.time;
                // In order: just lifted, thrown, at the top, on the way down, nearly or just down.
                bool due = shot == 0 && seen.Lifts > 0 || shot == 1 && thrown >= 0f || shot == 2 && apexAt >= 0f
                    || shot == 3 && apexAt >= 0f && Time.time >= apexAt + 2f || shot == 4 && apexAt >= 0f && at.y - Floor(at).y < 15f;
                if (due) StartCoroutine(Shot($"throw-player-{shot++}"));
            }, () => seen.Throws > 0 && Caught(id) != null && Caught(id).FallUntil == 0);
            Info($"DATA B151 thrown at {thrown:F0} m, highest {top:F0} m over the ground, fastest fall {fastest:F1} m/s; {seen}");
            Check("B151 a 440 m super throws a player 100 m up or higher", thrown >= 100f, $"{thrown:F0} m");
            Check("B151 and they never fall faster than 37 m/s", fastest <= 37f, $"{fastest:F1} m/s");
            var here = Hip();
            Check("B151 down inside the map", !Borders.Outside(new V3(here.x, here.y, here.z)), $"{here}");
            NotUnderGround("B151", here);
            sea |= InSea(here);
            Info($"DATA B151 ended {(sea ? "in the sea" : "on land")}, {(Character().IsDead() ? "dead" : "alive")}, {here.y - Floor(here).y:F1} m over the terrain");
            if (!sea) yield return StandsUp("B151");
        }

        // Being thrown into the sea is part of the risk. Under the seabed still doesn't count.
        private static bool InSea(Vector3 at)
        {
            bool known = Ground.Terrain(at.x, at.z, out var ground);
            return at.y < PathBuilder.SeaLevel + 3 && (!known || ground < PathBuilder.SeaLevel && at.y > ground - 0.5);
        }

        private void NotUnderGround(string id, Vector3 at)
        {
            if (InSea(at)) { Info($"DATA {id} landed in the sea at {at}"); return; }
            bool known = Ground.Terrain(at.x, at.z, out var ground);
            Check($"{id} not under the ground", known && at.y > ground - 0.5, known ? $"{at.y - ground:F1} m over the terrain" : "no terrain here");
        }

        // ------------------------------------------------------------------ B20, B79, B81

        private IEnumerator TwoPlayers()
        {
            var join = new Outcome();
            yield return JoinLocalPlayer(join);
            Check("B20 a second local player", join.Ok, join.Detail);
            if (!join.Ok) yield break;
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var covered = Vector3.zero;
            var plan = PlanAt(spot, 45, 8, 30f, (at, p) =>
            {
                covered = Floor(at + Vector3.Cross(Vector3.up, Heading(p)) * 8f);
                return Open(at) && Open(covered);
            }, out var meets);
            var second = Character(1);
            second.SetPlayerPositionAndRotation(covered + Vector3.up * 1.2f, second.GetPlayerRotation(), true);
            second.GetRagdollController().Wakeup(true);
            yield return Stand(meets);
            Roof(covered);
            yield return Wait(1f);
            uint first = IdOfPlayer(0), other = IdOfPlayer(1);
            Vector3 fromFirst = Hip(), fromOther = Hip(1);
            Touched open = new Touched(), under = new Touched();
            Engine.Start(plan, _lead);
            yield return Watching(25f, () =>
            {
                open.Look(first, 0, fromFirst);
                under.Look(other, 1, fromOther);
            });
            Check("B20 the one in the open is taken", open.Lifts > 0, open.ToString());
            Check("B20 the one under a roof is not", under.Lifts == 0 && under.Pushes == 0 && !under.Knocked, under.ToString());
        }

        // Two tornados arrive together and a third after them, over two players 6 m apart.
        private IEnumerator Crowd()
        {
            var join = new Outcome();
            yield return JoinLocalPlayer(join);
            Check("B95 a second local player", join.Ok, join.Detail);
            if (!join.Ok) yield break;
            // Two spots 4.8 m apart where a lift was seen, so both are open; the tornados are moved onto their middle.
            yield return Teleport(City);
            var spots = new[] { Floor(new Vector3(-343.8f, 42f, -161.2f)), Floor(new Vector3(-345.2f, 42f, -165.8f)) };
            // The first is against the Bank's front: the same 4.8 m from the second, in the first direction that is open.
            for (int turn = 0; turn < 360 && !Open(spots[0]); turn += 30) spots[0] = Floor(spots[1] + Quaternion.Euler(0, turn, 0) * Vector3.forward * 4.8f);
            var meets = Floor((spots[0] + spots[1]) * 0.5f);
            var plans = new List<TornadoPlan>();
            var leads = new List<double>();
            foreach (float after in new[] { 8f, 8f, 30f })
            {
                TornadoPlan plan = null;
                for (uint seed = 1; seed <= 20 && plan == null; seed++)
                    if (plans.All(other => other.Seed != seed)) plan = PlanOn(meets, 45, after, seed);
                Check("B95 a plan for each tornado", plan != null, $"lead {after}");
                if (plan == null) yield break;
                plans.Add(plan);
                leads.Add(_lead);
            }
            var first = plans[0];
            var second = Character(1);
            second.SetPlayerPositionAndRotation(spots[1] + Vector3.up * 1.2f, second.GetPlayerRotation(), true);
            second.GetRagdollController().Wakeup(true);
            yield return Stand(spots[0]);
            bool placed = true;
            for (int i = 0; i < 2; i++)
            {
                var off = Hip(i) - spots[i];
                off.y = 0f;
                var shelter = ShelterHere(i);
                bool good = Open(spots[i]) && off.magnitude < 2f && shelter == null;
                placed &= good;
                Check($"B95 player {i + 1} stands in the open", good,
                      $"spot open {Open(spots[i])}, {off.magnitude:F1} m from it at {Hip(i)}, shelter {shelter ?? "none"}");
            }
            if (!placed) yield break;

            var ids = new[] { IdOfPlayer(0), IdOfPlayer(1) };
            int[] lifts = new int[2], throws = new int[2], owner = new int[2], at_ = new int[2];
            int twice = 0;
            for (int i = 0; i < plans.Count; i++) Engine.Start(plans[i], leads[i]);
            Check("B95 three are live", Engine.Vortexes.Count == 3, $"{Engine.Vortexes.Count}");
            // A wide view, so the pictures have the tornados and both players in them.
            yield return Pin(meets + Vector3.Cross(Vector3.up, Heading(first)) * 80f + Vector3.up * 30f, meets + Vector3.up * 14f);
            var moments = new Queue<float>(new[] { 6f, 10f, 14f, 20f, 32f });
            float began = Time.time;
            int frame = 0;
            yield return Watching(75f, () =>
            {
                if (moments.Count > 0 && Time.time - began >= moments.Peek())
                {
                    moments.Dequeue();
                    StartCoroutine(Shot($"several-{++frame}"));
                }
                for (int i = 0; i < 2; i++)
                {
                    var one = Caught(ids[i]);
                    if (one == null) continue;
                    lifts[i] = Math.Max(lifts[i], one.Lifts);
                    throws[i] = Math.Max(throws[i], one.Throws);
                    // Picked up again while still held, or handed from one tornado to another in the air.
                    if (one.Lifts - one.Throws > 1) twice++;
                    if (one.State.State != PlayerState.Lifted) continue;
                    if (at_[i] == one.Lifts && owner[i] != one.State.Owner) twice++;
                    at_[i] = one.Lifts;
                    owner[i] = one.State.Owner;
                }
            }, () => Engine.Vortexes.Count == 0);
            for (int i = 0; i < 2; i++)
            {
                Info($"DATA B95 player {i + 1}: picked up {lifts[i]}, threw {throws[i]}");
                Check($"B95 player {i + 1} is picked up and thrown", throws[i] >= 1 && lifts[i] - throws[i] <= 1, $"{lifts[i]} and {throws[i]}");
            }
            Check("B95 one tornado at a time for each player", twice == 0, $"{twice} samples held twice");

            Engine.StopAll();
            var idle = new Outcome();
            yield return Until(() => Engine.Vortexes.Count == 0 && Engine.Phase == EnginePhase.Idle, 110f, idle);
            // An entry is the record of a player near a tornado; only a lifted one is held.
            int held = PlayerCatch.Entries.Values.Count(e => e.State.State == PlayerState.Lifted);
            Check("B95 everything ends", idle.Ok && held == 0,
                  $"tornados {Engine.Vortexes.Count}, {Engine.Phase}, players still held {held}");
            // The records go with the event, which lasts as long as something is still looked after.
            var looked = new Outcome();
            yield return Until(() => !ObjectCatch.Busy, 110f, looked);
            yield return Wait(1f);
            Check("B95 no player is remembered", looked.Ok && PlayerCatch.Entries.Count == 0,
                  $"records {PlayerCatch.Entries.Count}, things still looked after {ObjectCatch.Entries.Count}");
            yield return StandsUp("B95 player 1");
            yield return StandsUp("B95 player 2", 1);
        }

        private IEnumerator HoldingAProp()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, 45, 14, 30f, (at, p) => Open(at), out var meets);
            yield return Stand(meets);
            yield return Hold();
            uint id = IdOfPlayer(0);
            var from = Hip();
            var seen = new Touched();
            Engine.Start(plan, _lead);
            yield return Watching(30f, () => seen.Look(id, 0, from), () => seen.Lifts > 0);
            yield return Frames(5);
            Check("B79 the hand is empty", seen.Lifts > 0 && _hand && !_hand.IsGrabbing(), seen.ToString());
            yield return Watching(10f, () => seen.Look(id, 0, from), () => seen.Throws > 0);
            yield return Watching(2f, () => seen.Look(id, 0, from));
            Check("B79 thrown as without one", seen.Throws > 0 && seen.Up >= 15f, seen.ToString());
            Engine.StopAll();
            yield return StandsUp("B79");
        }

        private static bool SwitchedOff() => Engine.Vortexes.All(v => v.Vortex.Entry.EndedAt.HasValue)
            && PlayerCatch.Entries.Values.All(p => p.State.State != PlayerState.Lifted) && ObjectCatch.Entries.Count == 0;

        private static string Held() =>
            $"{Engine.Vortexes.Count(v => !v.Vortex.Entry.EndedAt.HasValue)} not ending, {PlayerCatch.Entries.Values.Count(p => p.State.State == PlayerState.Lifted)} players lifted, {ObjectCatch.Entries.Count} things held";

        private IEnumerator ModOffAloft()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, 45, 10, 30f, (at, p) => Open(at), out var meets);
            yield return Stand(meets);
            var from = Hip();
            Engine.Start(plan, _lead);
            var high = new Outcome();
            yield return Until(() => Hip().y - from.y >= 10f, 30f, high);
            Check("B81 the player is 10 m up", high.Ok, $"{Hip().y - from.y:F1} m");
            Settings.Active.Value = false;
            // The switch is looked at once a second; the tornado then ends over a few seconds, holding nothing.
            yield return Wait(1.5f);
            Info($"DATA B81 tornados {Engine.Vortexes.Count}, held {Held()}");
            Check("B81 1.5 s after the switch every tornado is ending and nobody is held", SwitchedOff(), Held());
            var parts = ModInterop.Items<RagdollPart>(Character().GetPlayerBody().GetRagdollParts()).Select(p => p.GetRigidbody()).ToList();
            float before = parts.Average(b => b.velocity.y), time = Time.fixedTime;
            for (int i = 0; i < 8; i++) yield return new WaitForFixedUpdate();
            float falls = (parts.Average(b => b.velocity.y) - before) / Mathf.Max(0.001f, Time.fixedTime - time);
            Check("B81 no force once the mod is off", falls < -12f, $"falling at {falls:F1} m/s2");
            yield return StandsUp("B81");
            Settings.Active.Value = true;
            var back = new Outcome();
            yield return Until(() => Settings.ActiveHere, 10f, back);
            Check("B81 the mod is on again", back.Ok);
        }
    }
}
