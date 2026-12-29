// The swim animation (Mode = round, part "swim"; plan-swim section 8): speed and depth as without it, the arms' springs, a
// hand that holds, a knockout, the shallows, waveswim 0 and big waves, and rows of pictures for an Opus to judge
// (DisastersSelfTest-shots: swim-side-0..7, swim-behind-0..7, swim-tread-0..7, swim-tired-0..7, swim-under-0..7).
// The rules are B830 to B839.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static int _swimSnaps;
        private static Transform _swimRoot;

        private static void SwimSnapped(RagdollPart __instance)
        {
            if (_swimRoot && __instance.transform.IsChildOf(_swimRoot)) _swimSnaps++;
        }

        private sealed class SwimRun
        {
            internal float Speed, Depth, Low = 99f, Neck = 99f;
            internal Vector3 Moved;
        }

        private static float Over(Vector3 at) => at.y - (float)Sea.Surface(at.x, at.z, Sea.StepTime);

        private static RagdollAnimTarget[] SwimArmTargets(PlayerCharacter c)
        {
            var anim = c.GetComponentInChildren<PlayerCharacterAnimController>(true);
            return new[] { anim.leftUpperArmAnimTarget, anim.leftLowerArmAnimTarget, anim.rightUpperArmAnimTarget, anim.rightLowerArmAnimTarget };
        }

        private static string SwimSprings(PlayerCharacter c) =>
            string.Join("/", SwimArmTargets(c).Select(a => a.joint.slerpDrive.positionSpring.ToString("F0")));

        private static bool SprungAt(PlayerCharacter c, float spring) =>
            SwimArmTargets(c).All(a => Mathf.Abs(a.joint.slerpDrive.positionSpring - spring) < 1f);

        // Afloat at a place, the stick and the heading set.
        private IEnumerator SwimStart(Vector3 at, float heading, float stick, float settle)
        {
            var keys = KeysOf(0);
            keys.Stick = 0;
            keys.Grab = keys.Jump = keys.OneHand = false;
            keys.Heading = heading;
            var character = Character();
            character.SetPlayerPositionAndRotation(at, Quaternion.Euler(0f, heading, 0f), true);
            IntoWater(character, at.x, at.z);
            character.GetRagdollController().Wakeup(true);
            yield return Wait(1f);
            keys.Stick = stick;
            yield return Wait(settle);
        }

        private IEnumerator SwimMeasure(float seconds, SwimRun run)
        {
            var character = Character();
            var head = character.GetPlayerCharacterMovement().head.transform;
            var from = character.GetHipRigidbody().position;
            float began = Time.time, depth = 0;
            int n = 0;
            while (Time.time - began < seconds)
            {
                yield return new WaitForFixedUpdate();
                float d = -Over(character.GetHipRigidbody().position);
                depth += d;
                n++;
                run.Low = Mathf.Min(run.Low, d);
                run.Neck = Mathf.Min(run.Neck, Over(head.position));
            }
            run.Moved = character.GetHipRigidbody().position - from;
            run.Moved.y = 0;
            run.Speed = run.Moved.magnitude / (Time.time - began);
            run.Depth = depth / Mathf.Max(1, n);
        }

        // Pictures at even steps of the phase, from beside (side 1) or behind, the camera held to the swimmer.
        private IEnumerator SwimFrames(string name, int count, bool behind, bool treading, float high)
        {
            var player = PlayerAt(0);
            Time.captureFramerate = 30;
            float began = Time.time;
            double last = double.NaN, turned = 0, next = 0;
            for (int taken = 0; taken < count && Time.time - began < 12f;)
            {
                yield return null;
                var state = SwimBody.Of(player);
                // Without the pose the pictures go by the clock.
                double phase = state == null ? (Time.time - began) * 2 * Math.PI : treading ? state.Tread : state.Stroke;
                if (!double.IsNaN(last))
                {
                    double d = Math.IEEERemainder(phase - last, 4 * Math.PI);
                    turned += Math.Abs(d);
                }
                last = phase;
                if (turned < next) continue;
                next += 2 * Math.PI / count;
                var hip = Character().GetHipRigidbody();
                var ahead = Vector3.ProjectOnPlane(hip.transform.forward, Vector3.up).normalized;
                var right = Vector3.Cross(Vector3.up, ahead);
                var at = hip.position;
                var eye = behind ? at - ahead * 2.8f + Vector3.up * 1.6f : at + right * 2.8f + Vector3.up * high;
                EyeShot($"{name}-{taken}", eye, at + Vector3.up * 0.2f, 45f);
                taken++;
            }
            Time.captureFramerate = 0;
        }

        // A gently shelving beach (the south one of the spout part; from the baked bed, 2 m deep 12 m out, 0.8 m up 12 m in):
        // from 12 m out of the first point the sea is under 0.7 m. The way straight from the open sea meets a cliff.
        private bool SwimShore(out Vector3 from, out float heading)
        {
            heading = 355f;
            var way = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            var beach = new Vector3(168f, 0f, -770f);
            from = default;
            for (float s = -60f; s < 60f; s += 1f)
            {
                var at = beach + way * s;
                if (Sea.Depth(at.x, at.z) > 0.7) continue;
                from = at - way * 12f;
                from.y = (float)Sea.Flat;
                return true;
            }
            return false;
        }

        private IEnumerator SwimSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("swim the weathers can be read", w != null);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            var tuning = (Disasters.Weather.Tuning.Waves, Disasters.Weather.Tuning.WaveNow, Disasters.Weather.Tuning.WaveTime,
                          Disasters.Weather.Tuning.WaveCalm, Disasters.Weather.Tuning.WaveRain, Disasters.Weather.Tuning.WaveSwim,
                          Disasters.Weather.Tuning.SwimPose);
            var lift = ModSea.Swim;
            var weary = ModSea.Weary;
            PatchGroup keysPatch = null;
            Tracked barrel = null;
            HookLog(null);
            try
            {
                keysPatch = ModPatches.Group(this, "test swim keys " + (++_groups), g =>
                {
                    g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"), postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput)));
                    g.Patch(g.Method(typeof(RagdollPart), "ResetPose"), postfix: new HarmonyMethod(typeof(SelfTest), nameof(SwimSnapped)));
                });
                Check("swim the patches apply", keysPatch.Active, keysPatch.Error);
                Disasters.Weather.Tuning.Waves = 1;
                Disasters.Weather.Tuning.WaveSwim = 1;
                Disasters.Weather.Tuning.WaveTime = 10;
                Disasters.Weather.Tuning.WaveCalm = 0.25;
                Disasters.Weather.Tuning.WaveNow = 0;
                Disasters.Weather.Tuning.SwimPose = 1;
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                KeepSea();
                var open = new Vector3(OpenSea.x, (float)Sea.Flat, OpenSea.z - 30f);
                yield return Teleport(open);
                var up = new Outcome();
                yield return Until(() => Sea.Waves && SeaPeople.Floats(PlayerAt(0)), 60f, up);
                Check("swim afloat in the calm raised sea", up.Ok, $"height {Sea.Height:F2}, depth {Sea.Depth(open.x, open.z):F1} m");

                // Speed and depth, without and with.
                var plain = new SwimRun();
                var posed = new SwimRun();
                foreach (var (pose, run) in new[] { (0.0, plain), (1.0, posed) })
                {
                    Disasters.Weather.Tuning.SwimPose = pose;
                    yield return SwimStart(open, 0f, 1f, 2f);
                    yield return SwimMeasure(6f, run);
                    Info($"DATA swim forward, swimpose {pose}: {run.Speed:F2} m/s, hip {run.Depth:F2} m under (least {run.Low:F2}), neck at least {run.Neck:F2} m over, "
                         + $"arm springs {SwimSprings(Character())}, weight {SwimBody.Weight(PlayerAt(0)):F2}");
                }
                Check("SW1 the speed is within 5 % of that without the animation",
                      plain.Speed > 1f && Mathf.Abs(posed.Speed - plain.Speed) <= 0.05f * plain.Speed, $"{plain.Speed:F2} without, {posed.Speed:F2} m/s with");
                Check("SW2 the hip's depth changes under 0.4 m and the neck is never under",
                      Mathf.Abs(posed.Depth - plain.Depth) < 0.4f && posed.Neck > -0.05f, $"hip {plain.Depth:F2} / {posed.Depth:F2} m, neck {posed.Neck:F2} m");
                Check("swim the arms are sprung at 500 while swimming", SwimBody.Weight(PlayerAt(0)) >= 1 && SprungAt(Character(), 500f), SwimSprings(Character()));
                yield return SwimFrames("swim-side", 8, false, false, 0.9f);
                yield return SwimFrames("swim-behind", 8, true, false, 0f);

                // Treading.
                var still = new SwimRun[2];
                for (int i = 0; i < 2; i++)
                {
                    Disasters.Weather.Tuning.SwimPose = i;
                    still[i] = new SwimRun();
                    yield return SwimStart(open, 0f, 0f, 2f);
                    yield return SwimMeasure(4f, still[i]);
                }
                Check("SW3 treading drifts within 0.1 m/s of floating without it", Mathf.Abs(still[1].Speed - still[0].Speed) <= 0.1f,
                      $"{still[0].Speed:F2} without, {still[1].Speed:F2} m/s with");
                yield return SwimFrames("swim-tread", 8, false, true, 0.9f);

                // Tired, then under water with just enough lift to stay there.
                ModSea.Weary = _ => 1;
                yield return SwimStart(open, 0f, 1f, 2f);
                yield return SwimFrames("swim-tired", 8, false, false, 0.9f);
                ModSea.Weary = weary;
                yield return SwimStart(open, 0f, 1f, 0.5f);
                ModSea.Swim = _ => 0.74;
                var character = Character();
                var down = character.GetComponentsInChildren<Rigidbody>().Select(b => (Body: b, At: b.transform.position + Vector3.down * 1.5f)).ToList();
                foreach (var (body, at) in down) { body.position = body.transform.position = at; body.velocity = Vector3.zero; }
                yield return Wait(0.4f);
                Info($"DATA swim under: neck {Over(character.GetPlayerCharacterMovement().head.transform.position):F2} m from the surface");
                yield return SwimFrames("swim-under", 8, false, false, 0.2f);
                ModSea.Swim = lift;

                // One hand on a floating barrel.
                yield return SwimStart(open, 0f, 1f, 2f);
                var made = new List<Tracked>();
                yield return Spawn(Barrel, Character().GetHipRigidbody().position + Vector3.forward * 1.5f + Vector3.up, made, "a floating barrel", asSceneObject: false);
                if (made.Count > 0)
                {
                    barrel = made[0];
                    var keys = KeysOf(0);
                    var held = barrel.Original.GetComponentInChildren<Rigidbody>();
                    keys.OneHand = keys.Grab = true;
                    held.position = held.transform.position = Character().GetHipRigidbody().position + Vector3.forward * 0.7f + Vector3.up * 0.2f;
                    held.velocity = Vector3.zero;
                    Physics.SyncTransforms();
                    yield return new WaitForFixedUpdate();
                    var hand = Character().GetPlayerBody().GetLeftHand();
                    hand.ForceGrab(held.gameObject, default, true);
                    yield return Wait(3f);
                    bool holds = hand.GetGrabbingObject();
                    string during = SwimSprings(Character());
                    var arms = SwimArmTargets(Character());
                    bool right = Mathf.Abs(arms[2].joint.slerpDrive.positionSpring - 500f) < 1f;
                    bool left = Mathf.Abs(arms[0].joint.slerpDrive.positionSpring - 500f) > 1f;
                    keys.Grab = keys.OneHand = false;
                    hand.ForceUngrab();
                    yield return Wait(0.5f);
                    Check("SW4 the hand holds, and its arm is back in the stroke within 0.5 s",
                          holds && left && right && SprungAt(Character(), 500f), $"held {holds}, springs {during} while held, {SwimSprings(Character())} after");
                }
                else Check("SW4 the hand holds, and its arm is back in the stroke within 0.5 s", false, "no barrel spawned");

                // Knocked out, and awake again without the animation.
                yield return SwimStart(open, 0f, 1f, 2f);
                Character().GetRagdollController().Knockout();
                yield return Wait(0.5f);
                string out_ = SwimSprings(Character());
                bool slack = SprungAt(Character(), 0f) && SwimBody.Weight(PlayerAt(0)) == 0;
                Disasters.Weather.Tuning.SwimPose = 0;
                Character().GetRagdollController().Wakeup(true);
                yield return Wait(1f);
                Check("SW5 the arm springs are 0 while knocked out and the game's after", slack && SprungAt(Character(), 120f),
                      $"out {out_}, awake {SwimSprings(Character())}");

                // Into the shallows, without and with.
                if (SwimShore(out var from, out float heading))
                {
                    // The ground there has to be loaded first.
                    yield return Teleport(from);
                    var stands = new double[] { -1, -1 };
                    for (int i = 0; i < 2; i++)
                    {
                        Disasters.Weather.Tuning.SwimPose = i;
                        yield return SwimStart(from, heading, 1f, 0f);
                        var movement = Character().GetPlayerCharacterMovement();
                        float began = Time.time;
                        while (Time.time - began < 9f && (SeaPeople.Floats(PlayerAt(0)) || !movement.IsGrounded())) yield return null;
                        var at = Character().GetHipRigidbody().position;
                        if (movement.IsGrounded() && !SeaPeople.Floats(PlayerAt(0))) stands[i] = Sea.Depth(at.x, at.z);
                        Info($"DATA swim shallows swimpose {i}: stands in {stands[i]:F2} m after {Time.time - began:F1} s, at {at.x:F0} {at.z:F0} from {from.x:F0} {from.z:F0}, floats {SeaPeople.Floats(PlayerAt(0))}, grounded {movement.IsGrounded()}, weight {SwimBody.Weight(PlayerAt(0)):F2}");
                    }
                    KeysOf(0).Stick = 0;
                    Check("SW6 one stands up in the same depth, 0.2 m either way",
                          stands[0] >= 0 && stands[1] >= 0 && Math.Abs(stands[0] - stands[1]) <= 0.2, $"{stands[0]:F2} m without, {stands[1]:F2} m with");
                }
                else Check("SW6 one stands up in the same depth, 0.2 m either way", false, "no shallows found toward the island");

                // waveswim 0: all the game's again at once.
                Disasters.Weather.Tuning.SwimPose = 1;
                yield return SwimStart(open, 0f, 1f, 2f);
                Disasters.Weather.Tuning.WaveSwim = 0;
                yield return Wait(0.1f);
                var anim = Character().GetComponentInChildren<PlayerCharacterAnimController>(true);
                float off = new[]
                {
                    anim.chestAnimTarget, anim.headAnimTarget, anim.leftUpperArmAnimTarget, anim.rightUpperArmAnimTarget,
                    anim.leftUpperLegAnimTarget, anim.rightLowerLegAnimTarget,
                }.Max(p => Quaternion.Angle(p.joint.targetRotation, p.target.localRotation * p.startingRotation));
                Check("SW7 with waveswim 0 the springs and targets are the game's within 0.1 s", off < 2f && SprungAt(Character(), 120f),
                      $"targets off by {off:F1} deg, springs {SwimSprings(Character())}");
                Disasters.Weather.Tuning.WaveSwim = 1;

                // 3 m waves.
                Disasters.Weather.Tuning.WaveRain = 3;
                Disasters.Weather.Tuning.WaveNow = 1;
                var big = new Outcome();
                yield return Until(() => Sea.Waves && Math.Abs(Sea.Height - 3) < 0.05, 60f, big);
                yield return SwimStart(open, 0f, 1f, 1f);
                _swimRoot = Character().transform;
                _swimSnaps = 0;
                int slot = Enumerable.Range(0, ModSea.CostSlots).First(i => ModSea.CostName(i) == "SeaPeople");
                long cost = ModSea.CostEver(slot);
                float start = Time.fixedTime;
                yield return Wait(5f);
                double each = (ModSea.CostEver(slot) - cost) * 1000.0 / System.Diagnostics.Stopwatch.Frequency
                              / Math.Max(1f, (Time.fixedTime - start) / Time.fixedDeltaTime);
                Check("SW8 in 3 m waves no part snaps back", big.Ok && _swimSnaps == 0,
                      $"{_swimSnaps} snaps, height {Sea.Height:F2}, people step {each:F3} ms (this PC's, not a budget)");

                Check("swim no exception of the mod's or the test's", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                Time.captureFramerate = 0;
                _swimRoot = null;
                ClimbKeys.Clear();
                keysPatch?.Harmony.UnpatchSelf();
                ModSea.Swim = lift;
                ModSea.Weary = weary;
                var behaviour = barrel != null && barrel.Original ? barrel.Original.GetComponent<HawkNetworking.HawkNetworkBehaviour>() : null;
                if (behaviour && behaviour.networkObject != null) behaviour.networkObject.Destroy();
                (Disasters.Weather.Tuning.Waves, Disasters.Weather.Tuning.WaveNow, Disasters.Weather.Tuning.WaveTime,
                 Disasters.Weather.Tuning.WaveCalm, Disasters.Weather.Tuning.WaveRain, Disasters.Weather.Tuning.WaveSwim,
                 Disasters.Weather.Tuning.SwimPose) = tuning;
                if (Character()) Teleport(Character(), home);
            }
        }
    }
}
