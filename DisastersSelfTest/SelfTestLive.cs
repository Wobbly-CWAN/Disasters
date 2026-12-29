// Slice 1b's run: the real tornado from the menu to its end. Mode = live (B6 to B10) or super (the same with a forced
// 208 m supertornado). B1 to B5 are DisastersTests, which need no game.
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
        private PatchGroup _mooLive;
        private bool _activated, _left;

        private static readonly List<double> _mooAges = new List<double>();
        private static readonly List<LifeState> _mooStates = new List<LifeState>();

        private static void AfterMoo(AnimationSound __instance, string soundName)
        {
            foreach (var live in Engine.Vortexes)
            {
                var root = live.View?.Model.Root;
                if (!root || !__instance.transform.IsChildOf(root.transform)) continue;
                _mooAges.Add(live.Vortex.Age);
                _mooStates.Add(live.Vortex.Life);
            }
        }

        private void RestoreLive()
        {
            OnlineGate.Forced = null;
            TornadoSound.Muted = false;
            Engine.End();
            CleanSpawned();
            if (_activated && Settings.File != null && Settings.File.CanEdit) Settings.Active.Value = false;
        }

        private static void ShowUi(bool on)
        {
            foreach (var pc in LocalPcs()) pc.SetAllUIVisible(on);
        }

        // Game Pass: getMeteringInfo can end the game (see SelfTestWind.cs), so nothing is metered there.
#if NET6_0_OR_GREATER
        private static float Rms(FMOD.ChannelGroup group) => -1f;
#else
        private static float Rms(FMOD.ChannelGroup group)
        {
            if (group.getDSP(FMOD.CHANNELCONTROL_DSP_INDEX.HEAD, out var dsp) != FMOD.RESULT.OK) return -1f;
            dsp.setMeteringEnabled(true, true);
            if (dsp.getMeteringInfo(IntPtr.Zero, out var output) != FMOD.RESULT.OK) return -1f;
            float sum = 0f;
            for (int i = 0; i < output.numchannels; i++) sum += output.rmslevel[i] * output.rmslevel[i];
            return output.numchannels > 0 ? Mathf.Sqrt(sum / output.numchannels) : 0f;
        }
#endif

        // A camera is put by the foot's or the player's height, which can be under the ground where it stands.
        private static Vector3 Lifted(Vector3 eye)
        {
            if (Ground.Terrain(eye.x, eye.z, out var h)) eye.y = Mathf.Max(eye.y, (float)h + 8f);
            // Above a roof too, not inside the house.
            if (Physics.Raycast(eye + Vector3.up * 150f, Vector3.down, out var hit, 500f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                eye.y = Mathf.Max(eye.y, hit.point.y + 6f);
            return eye;
        }

        private static ModPlayer Presser => Net.LocalPlayers.First();

        private static Vector3 Flat(float yaw) => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

        // The heading from the player with the longest clear sight, for the summon.
        private static float ClearYaw(Vector3 player, float reach)
        {
            float best = 0f, longest = -1f;
            var from = player + Vector3.up * 3f;
            for (int i = 0; i < 12; i++)
            {
                var to = player + Flat(i * 30f) * reach + Vector3.up * 20f - from;
                float clear = Physics.Raycast(from, to.normalized, out var hit, to.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    ? hit.distance : to.magnitude;
                if (clear > longest) { longest = clear; best = i * 30f; }
            }
            return best;
        }

        private static bool Holders() => Object.FindObjectsOfType<Transform>().Any(t => t.name == TornadoModel.HolderName);

        private IEnumerator Live(bool super)
        {
            var file = Settings.File;
            Check("B0 the world is the island", ModWorld.Kind == WorldKind.Island, ModWorld.Kind.ToString());
            Settings.Active.Value = true;
            _activated = true;
            var ready = new Outcome();
            yield return Until(() => Settings.ActiveHere && TornadoModel.Prefab, 60f, ready);
            Check("B0 active here and the model loaded", ready.Ok, $"activeHere={Settings.ActiveHere}");
            if (!ready.Ok) yield break;
            HookLog(null);
            // Once a launch: the toolkit keeps a group's name, so a second one of it throws. AfterMoo ignores cows that aren't ours.
            if (_mooLive == null) _mooLive = ModPatches.Group(this, "moo count " + (++_groups), g => g.Patch(g.Method(typeof(AnimationSound), "OnPlaySound", typeof(string)),
                postfix: new HarmonyMethod(typeof(SelfTest), nameof(AfterMoo))));
            Check("B9 the sound patch applies", _mooLive.Active, _mooLive.Error);

            yield return Guard("B7 summon", Summons(super), 230f);
            yield return Guard("B10 stop", Stops(super), 280f);
            yield return Guard("B6 B8 B9 a whole life", WholeLife(super), 600f);
            yield return Guard("B10 leave", Leaves(), 120f);
            UnhookLog();
            CheckShaders(super ? "J1 super:" : "J1 normal:");
            Check("B10 no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
        }

        // ------------------------------------------------------------------ B7 and the sheet

        private IEnumerator Summons(bool super)
        {
            var player = Character().GetPlayerPosition();
            float yaw = ClearYaw(player, super ? 260f : 100f);
            yield return Pin(player - Flat(yaw) * 6f + Vector3.up * 5f, player + Flat(yaw) * 40f + Vector3.up * 14f);
            yield return Wait(1f);
            var camera = ModCameras.All.First(c => c.LocalPlayerId == Presser.LocalPlayerId).Camera.transform;

            TornadoPlan plan;
            if (!super)
            {
                // The real button. The pinned pictures hide the UI, which the menu needs.
                ShowUi(true);
                ModMenu.Open(Presser);
                yield return Wait(1f);
                bool opened = KitProbe.OpenEntry(Presser, "Disasters");
                yield return Wait(0.5f);
                yield return Shot("menu");
                bool pressed = KitProbe.Press(Presser, SummonPages.NormalName);
                yield return Wait(0.5f);
                pressed &= KitProbe.Press(Presser, "Start");
                yield return Wait(0.5f);
                Check("B7 the menu has the page and the button", opened && pressed, $"open={opened} press={pressed}");
                Check("B7 the menu is closed afterwards", !ModMenu.IsOpen(Presser));
                if (ModMenu.IsOpen(Presser)) ModMenu.Close(Presser);
                ShowUi(false);
                plan = Engine.Vortexes.Count == 1 ? Engine.Vortexes[0].Vortex.Entry.Plan : null;
            }
            else plan = DisasterMenu.Summon(Presser, 4242u, TornadoKind.Super, 208);
            Check("B7 one tornado started", plan != null && Engine.Vortexes.Count == 1, $"{Engine.Vortexes.Count}");
            if (plan == null) yield break;
            if (super) Check("B7 it is a supertornado of 208 m", plan.Kind == TornadoKind.Super && Math.Abs(plan.Height - 208) < 0.1, $"{plan.Kind} {plan.Height:F0} m");
            CheckStart(plan, camera.position, camera.eulerAngles.y);

            var live = Engine.Vortexes[0];
            yield return Until(() => live.Vortex.Age >= 0, 130f);
            for (int i = 0; i <= 2; i++)
            {
                yield return Until(() => live.Vortex.Age >= i * 10, 15f);
                Info($"DATA B7 shot view+{i * 10} age={live.Vortex.Age:F1} foot={live.Vortex.Foot} h={live.Vortex.Life.Height:F1} w={live.Vortex.Life.Width:F2}");
                yield return Shot("view-" + i * 10);
            }
        }

        private void CheckStart(TornadoPlan plan, Vector3 eye, float yaw)
        {
            var player = Character().GetPlayerPosition();
            var at = plan.Path.Start;
            float dx = (float)at.X - player.x, dz = (float)at.Z - player.z;
            float distance = Mathf.Sqrt(dx * dx + dz * dz);
            float angle = Mathf.Abs(Mathf.DeltaAngle(yaw, Mathf.Atan2(dx, dz) * Mathf.Rad2Deg));
            Ground.Terrain(at.X, at.Z, out var h);
            var target = new Vector3((float)at.X, (float)Math.Max(double.IsNaN(h) ? 0 : h, 6.5) + 15f, (float)at.Z);
            bool clear = !Physics.Linecast(eye, target, LayerMask.GetMask("Building", "World", "WorldLarge", "Road", "Terrain"), QueryTriggerInteraction.Ignore);
            float low = plan.Kind == TornadoKind.Super ? 245f : 105f, high = plan.Kind == TornadoKind.Super ? 315f : 175f;
            Info($"DATA B7 distance={distance:F1} angle={angle:F1} clear={clear} faults={plan.Path.Faults} kind={plan.Kind}");
            Check($"B7 starts {low:F0} to {high:F0} m from the presser", distance >= low && distance <= high, $"{distance:F1} m");
        }

        // ------------------------------------------------------------------ B10

        private IEnumerator Gone(string what, float limit)
        {
            float t0 = Time.time;
            var gone = new Outcome();
            yield return Until(() => Engine.Vortexes.Count == 0, limit + 5f, gone);
            float seconds = Time.time - t0;
            yield return Frames(2);
            Info($"DATA B10 {what} seconds={seconds:F2} holders={Holders()}");
            Check($"B10 {what}: nothing left within {limit:F1} s", gone.Ok && seconds <= limit && !Holders(), $"{seconds:F2} s");
        }

        private static TornadoKind Kind(bool super) => super ? TornadoKind.Super : TornadoKind.Normal;

        private static bool Stopped(FMOD.Studio.EventInstance instance, out string state)
        {
            var playback = FMOD.Studio.PLAYBACK_STATE.STOPPED;
            if (instance.isValid()) instance.getPlaybackState(out playback);
            state = playback.ToString();
            return playback == FMOD.Studio.PLAYBACK_STATE.STOPPED;
        }

        private static void CheckStopped(string what, FMOD.Studio.EventInstance gusts, FMOD.Studio.EventInstance roar)
        {
            bool a = Stopped(gusts, out var first), b = Stopped(roar, out var second);
            Check($"B48 {what}: both layers are stopped", a && b, $"gusts {first}, roar {second}");
        }

        private static List<string> Shown(TornadoModel model) =>
            model.Root.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy).Select(r => r.name).ToList();

        // The funnel's and rings' scales; 1 on an axis is full size.
        private static Dictionary<string, Vector3> Scales(TornadoModel model) =>
            model.Root.GetComponentsInChildren<Transform>(true)
                .Where(t => t.name == "Tornado" || t.name.StartsWith("Tornado Rings", StringComparison.Ordinal))
                .ToDictionary(t => t.name, t => t.localScale);

        // Read two frames after a stop against what was there just before it.
        private void CheckNoPop(string what, TornadoModel model, List<string> shown, Dictionary<string, Vector3> scales)
        {
            var after = Shown(model);
            Check($"B10 {what} hides nothing at once", shown.All(after.Contains), $"{shown.Count} then {after.Count} parts");
            var now = Scales(model);
            float worst = 0f;
            foreach (var pair in scales)
            {
                var d = now[pair.Key] - pair.Value;
                worst = Mathf.Max(worst, Mathf.Abs(d.x), Mathf.Abs(d.y), Mathf.Abs(d.z));
            }
            Check($"B10 {what} shrinks nothing at once", scales.Count > 0 && worst <= 0.05f, $"{worst * 100:F1} % of full size at most");
        }

        private IEnumerator Stops(bool super)
        {
            float seconds = super ? 9f : 6f;
            // Stop all, pressed in the menu while the first one is full size.
            if (Engine.Vortexes.Count == 0) DisasterMenu.Summon(Presser, 11u, Kind(super));
            var live = Engine.Vortexes[0];
            yield return Until(() => live.Vortex.Life.Phase == TornadoPhase.Hold, 170f);
            var model = live.View.Model;
            var gusts = live.View.Sound.Gusts;
            var roar = live.View.Sound.Roar;
            Check("B48 both layers play before the stop", !Stopped(gusts, out _) && !Stopped(roar, out _));
            ShowUi(true);
            ModMenu.Open(Presser);
            yield return Wait(0.5f);
            KitProbe.OpenEntry(Presser, "Disasters");
            yield return Wait(0.3f);
            var shown = Shown(model);
            var scales = Scales(model);
            bool pressed = KitProbe.Press(Presser, "Stop all");
            yield return Frames(2);
            CheckNoPop("Stop all", model, shown, scales);
            ModMenu.Close(Presser);
            Check("B10 Stop all can be pressed", pressed);
            yield return Gone("Stop all", seconds);
            // Gone waits two frames: a silent wind has no tail to sit out.
            CheckStopped("Stop all, at once", gusts, roar);
            yield return Wait(1.5f);
            CheckStopped("Stop all, 1.5 s later", gusts, roar);

            // A friend joining, during the buildup.
            DisasterMenu.Summon(Presser, 12u, Kind(super));
            yield return Wait(super ? 12f : 7f);
            live = Engine.Vortexes[0];
            model = live.View.Model;
            gusts = live.View.Sound.Gusts;
            roar = live.View.Sound.Roar;
            OnlineGate.Forced = "test: a friend joined";
            // The gate is only asked once a second, so keep the last look from before it stops.
            float asked = Time.time;
            while (!live.Vortex.Entry.EndedAt.HasValue && Time.time - asked < 3f)
            {
                shown = Shown(model);
                scales = Scales(model);
                yield return null;
            }
            yield return Frames(2);
            CheckNoPop("a friend joining", model, shown, scales);
            yield return Gone("a friend joining", seconds);
            CheckStopped("a friend joining", gusts, roar);
            Check("B10 none starts while they are there", DisasterMenu.Summon(Presser, 13u) == null && Engine.Vortexes.Count == 0);
            OnlineGate.Forced = null;

            DisasterMenu.Summon(Presser, 14u, Kind(super));
            yield return Wait(14f);
            gusts = Engine.Vortexes[0].View.Sound.Gusts;
            roar = Engine.Vortexes[0].View.Sound.Roar;
            Settings.Active.Value = false;
            yield return Gone("mod off", super ? 10f : 7f);
            CheckStopped("mod off", gusts, roar);
            Settings.Active.Value = true;
            yield return WaitFor(() => Settings.ActiveHere, 10f);
        }

        // ------------------------------------------------------------------ B6, B8, B9

#if NET6_0_OR_GREATER
        private static float Level(FMOD.Studio.EventInstance instance) => -1f;
#else
        private static float Level(FMOD.Studio.EventInstance instance)
        {
            if (!instance.isValid() || instance.getChannelGroup(out var group) != FMOD.RESULT.OK) return -1f;
            if (group.getDSP(FMOD.CHANNELCONTROL_DSP_INDEX.HEAD, out var dsp) != FMOD.RESULT.OK) return -1f;
            dsp.setMeteringEnabled(true, true);
            if (dsp.getMeteringInfo(IntPtr.Zero, out var output) != FMOD.RESULT.OK) return -1f;
            float sum = 0f;
            for (int i = 0; i < output.numchannels; i++) sum += output.rmslevel[i] * output.rmslevel[i];
            return output.numchannels > 0 ? Mathf.Sqrt(sum / output.numchannels) : 0f;
        }
#endif

        // Pins the camera (and so the listener) this far from the funnel and reads the whole mix with the wind silenced
        // and with it, so the difference is the tornado's own.
        private IEnumerator Listen(Engine.Live live, float distance, Action<float, float, float> result)
        {
            FMODUnity.RuntimeManager.CoreSystem.getMasterChannelGroup(out var master);
            var player = Character().GetPlayerPosition();
            var side = player - live.Vortex.Foot;
            side.y = 0f;
            var means = new float[2];
            float own = 0f;
            for (int pass = 0; pass < 2; pass++)
            {
                TornadoSound.Muted = pass == 0;
                var levels = new List<float>();
                float until = Time.time + 3f;
                while (Time.time < until)
                {
                    var foot = live.Vortex.Foot;
                    yield return Pin(foot + side.normalized * distance + Vector3.up * 4f, foot + Vector3.up * (float)(0.5 * live.Vortex.Life.Height));
                    float level = Rms(master);
                    float wind = Level(live.View.Sound.Roar);
                    if (Time.time > until - 2f)
                    {
                        levels.Add(level * level);
                        if (pass == 1) own = Mathf.Max(own, wind);
                    }
                    yield return null;
                }
                means[pass] = levels.Count > 0 ? Mathf.Sqrt(levels.Average()) : -1f;
            }
            TornadoSound.Muted = false;
            float added = Mathf.Sqrt(Mathf.Max(0f, means[1] * means[1] - means[0] * means[0]));
            Info($"DATA B8 distance={distance:F0} masterWithout={means[0]:F5} masterWith={means[1]:F5} added={added:F5} ownPeak={own:F5}");
            result(means[0], means[1], added);
        }

        private static void Describe(string path)
        {
            var d = FMODUnity.RuntimeManager.GetEventDescription(path);
            d.is3D(out bool is3D);
            d.isOneshot(out bool oneShot);
            d.getLength(out int length);
            d.getMinMaxDistance(out float min, out float max);
            d.getParameterDescriptionCount(out int count);
            var parameters = new List<string>();
            for (int i = 0; i < count; i++)
            {
                d.getParameterDescriptionByIndex(i, out var p);
                parameters.Add($"{(string)p.name}[{p.minimum}..{p.maximum} default {p.defaultvalue} flags {p.flags}]");
            }
            Info($"DATA B8 event={path} is3D={is3D} oneShot={oneShot} lengthMs={length} distance={min}..{max} parameters={string.Join(", ", parameters)}");
        }

        private IEnumerator WholeLife(bool super)
        {
            _mooAges.Clear();
            _mooStates.Clear();
            var plan = Engine.StartNatural(super ? 4243u : 7u, super ? TornadoKind.Super : TornadoKind.Normal, super ? 208 : (double?)null);
            Check("B6 one that comes by itself starts", plan != null);
            if (plan == null) yield break;
            var live = Engine.Vortexes[0];
            yield return Frames(3);
            Check("B8 both wind layers can be used", live.View.Sound.Gusts.isValid() && live.View.Sound.Roar.isValid(),
                $"{TornadoSound.GustsEvent ?? "no gusts"}, {TornadoSound.RoarEvent ?? "no roar"}");
            if (TornadoSound.GustsEvent != null) Describe(TornadoSound.GustsEvent);
            if (TornadoSound.RoarEvent != null) Describe(TornadoSound.RoarEvent);

            int samples = 0, near = 0;
            float nextSample = 0f, nextLog = 0f, worst = 0f;
            bool ropeShot = false, farShot = false, listened = false, animated = false;
            float? normalized = null;
            var states = new List<string>();
            var animator = live.View.Model.Root.GetComponentsInChildren<Animator>(true).FirstOrDefault();
            var playback = FMOD.Studio.PLAYBACK_STATE.STOPPED;
            double lastAge = -100;
            var player = Character().GetPlayerPosition();
            var side = Vector3.zero;
            while (Engine.Vortexes.Count > 0 && live.Vortex.Age < plan.Life + 5)
            {
                var vortex = live.Vortex;
                lastAge = vortex.Age;
                var root = live.View?.Model.Root;
                if (!root) break;
                if (animator)
                {
                    float t = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
                    if (normalized.HasValue && t != normalized.Value) animated = true;
                    normalized = t;
                }
                if (Time.time >= nextSample && vortex.Age >= 0)
                {
                    nextSample = Time.time + 0.25f;
                    var at = root.transform.position;
                    if (Ground.Terrain(at.x, at.z, out var h) && h >= 6.5)
                    {
                        samples++;
                        float off = Mathf.Abs(at.y - (float)h);
                        worst = Mathf.Max(worst, off);
                        if (off <= 2f) near++;
                    }
                }
                if (Time.time >= nextLog)
                {
                    nextLog = Time.time + 10f;
                    live.View.Sound.Roar.getPlaybackState(out var s);
                    live.View.Sound.Roar.getTimelinePosition(out int position);
                    states.Add($"{vortex.Age:F0}s:{s}@{position}");
                }
                // The wind still sounds shortly before the funnel breaks from the ground.
                if (vortex.Age < plan.Life - plan.Dissipation * 0.5) live.View.Sound.Roar.getPlaybackState(out playback);

                if (!ropeShot && vortex.Age > -plan.Buildup * 0.05)
                {
                    ropeShot = true;
                    side = player - vortex.Foot;
                    side.y = 0f;
                    var foot = vortex.Foot;
                    yield return Pin(Lifted(foot + side.normalized * 70f + Vector3.up * 20f), foot + Vector3.up * (float)(0.5 * vortex.Life.Height));
                    yield return Shot("rope");
                }
                if (!listened && vortex.Life.Phase == TornadoPhase.Hold)
                {
                    listened = true;
#if NET6_0_OR_GREATER
                    Skip("B8 the wind in the mix", "not metered on Game Pass");
#else
                    float without = 0f, with = 0f, close = 0f, away = 0f;
                    yield return Listen(live, 20f, (a, b, c) => { without = a; with = b; close = c; });
                    yield return Listen(live, 200f, (a, b, c) => away = c);
                    Check("B8 the wind at least doubles the mix at 20 m", with >= 2f * without && close > 0.02f,
                        $"{with:F5} with, {without:F5} without");
                    Check("B8 it adds less at 200 m", away < close * 0.7f, $"{away:F5} against {close:F5}");
#endif
                }
                if (!farShot && listened)
                {
                    farShot = true;
                    var foot = vortex.Foot;
                    side = player - foot;
                    side.y = 0f;
                    var look = foot + Vector3.up * (float)(0.5 * vortex.Life.Height);
                    foreach (var distance in super ? new[] { 280f, 100f } : new[] { 100f })
                    {
                        yield return Pin(Lifted(foot + side.normalized * distance + Vector3.up * 12f), look);
                        Info($"DATA B6 shot far-{distance:F0} age={vortex.Age:F1} h={vortex.Life.Height:F1} w={vortex.Life.Width:F2}");
                        yield return Shot("far-" + (int)distance);
                    }
                }
                yield return null;
            }
            yield return Wait(1f);
            Info($"DATA B6 samples={samples} within2m={near} worst={worst:F2} lastAge={lastAge:F1} life={plan.Life:F1} reAimed={plan.ReAimed}");
            Info($"DATA B8 playback {string.Join(" ", states)}");
            Check("B6 the base is within 2 m of the ground in 95% of samples on land", samples > 0 && near >= 0.95f * samples, $"{near} of {samples}, worst {worst:F2} m");
            Check("B6 the animator runs", animated);
            Check("B6 it ends by itself", Engine.Vortexes.Count == 0 && !Holders(), $"age {lastAge:F1} of {plan.Life:F1}");
            Check("B8 still playing near the end of a full life", playback == FMOD.Studio.PLAYBACK_STATE.PLAYING, $"{playback} after {plan.Buildup + plan.Life - plan.Dissipation * 0.5:F0} s");
            var gaps = _mooAges.Skip(1).Select((a, i) => a - _mooAges[i]).ToList();
            Info($"DATA B9 moos={_mooAges.Count} ages={string.Join(",", _mooAges.Select(a => a.ToString("F1")))} growth={plan.Growth:F1}");
            Check("B9 no moo before full size, then at most 1 in 25 s",
                _mooStates.All(s => s.Phase == TornadoPhase.Hold) && _mooAges.All(a => a >= plan.Growth) && gaps.All(g => g >= 24.9),
                $"{_mooAges.Count} moos, shortest gap {(gaps.Count > 0 ? gaps.Min() : 0):F1} s");
        }

        private IEnumerator Leaves()
        {
            DisasterMenu.Summon(Presser, 15u, TornadoKind.Normal);
            yield return Wait(14f);
            Check("B10 one is running before leaving", Engine.Vortexes.Count == 1);
            var gusts = Engine.Vortexes[0].View.Sound.Gusts;
            var roar = Engine.Vortexes[0].View.Sound.Roar;
            Unpin();
            LeaveToMainMenu();
            _left = true;
            yield return Gone("leaving the world", 15f);
            CheckStopped("leaving the world", gusts, roar);
        }
    }
}
