using System;
using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;
using Object = UnityEngine.Object;

namespace Disasters
{
    /// <summary>What a tornado does to a view: the fog pushed out so it shows, a darker sky while its storm is on, and
    /// shakes for the player near it. The air near it looks as it does everywhere else in that weather. Each camera on its own, so the other half of a split screen stays as it was.</summary>
    internal static class NearView
    {
        private const float ShelterEvery = 0.25f;
        private static readonly Color StormTint = new Color(0.74f, 0.78f, 0.86f);

        /// <summary>One camera's state.</summary>
        internal sealed class View
        {
            /// <summary>0 to 1: how far the fog is pushed.</summary>
            internal float Push;
            internal double Distance;
            /// <summary>The farthest any tornado needs the fog and the far plane to reach.</summary>
            internal double FogEnd, Far;
            internal bool Super;
            /// <summary>0 to 1: how far the storm has darkened the sky.</summary>
            internal float Dark;
            internal bool Sheltered;
            internal float NextShelter;
            /// <summary>The place the camera is in has its own fog, so the fog is not pushed there.</summary>
            internal bool Held;
            internal float NextHeld;
            internal readonly ShakeGate Shakes = new ShakeGate();
            /// <summary>The last gust and life seen of each tornado, by its number.</summary>
            internal readonly Dictionary<int, int> LastGust = new Dictionary<int, int>();
            internal readonly HashSet<int> Landed = new HashSet<int>();
            internal bool WasLifted;
            /// <summary>This warning has had its one soft jolt.</summary>
            internal bool Warned;
            internal double NextFlyby, NextJolt;
            internal int Jolt = Aircraft.Jolts;
            internal int Thunder = StormBolts.Thunders, Bang = Bangs.Bigs;
        }

        /// <summary>Shakes given so far, over all views; for the log.</summary>
        internal static int Shaken;

        internal static readonly Dictionary<int, View> Views = new Dictionary<int, View>();
        internal static ModVolume StormVolume { get; private set; }

        private static ModScope _scope;
        private static ModCameraHook _farPlane, _before, _after;
        private static PostProcessProfile _stormProfile;
        private static bool _saved, _broken;
        internal static bool FogPushed => _saved;
        private static float _savedEnd;

        internal static bool Active => _scope != null;

        internal static void Tick(float seconds)
        {
            if (_broken) return;
            try { Step(seconds); }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Write.LogError($"The tornado's fog and dark sky stopped after an error: {e}");
                End();
            }
        }

        /// <summary>Puts everything back at once.</summary>
        internal static void End() => _scope?.End();

        private static void Step(float seconds)
        {
            if (_scope == null)
            {
                if (Engine.Vortexes.Count == 0) return;
                Begin();
                if (_scope == null) return;
            }
            bool anything = Engine.Vortexes.Count > 0;
            double level = Engine.WarningLevel;
            foreach (var camera in ModCameras.All)
            {
                if (!camera.IsValid) continue;
                if (!Views.TryGetValue(camera.LocalPlayerId, out var view)) Views[camera.LocalPlayerId] = view = new View();
                Follow(camera, view, seconds);
                bool storm = Storm.State == StormState.Ours || Storm.State == StormState.Borrowed;
                // In a warning the sky darkens with it, before the storm's own weather is set.
                bool warning = level > 0 && level < 1 && Storm.State != StormState.Refused && !Storm.Off;
                float dark = warning ? (float)level : storm ? 1f : 0f;
                view.Dark = Mathf.MoveTowards(view.Dark, dark, seconds / (float)(warning ? BoltPlan.DarkenSeconds / 3 : BoltPlan.DarkenSeconds));
                StormVolume?.SetWeight(camera, camera.InAmbientTrigger ? 0f
                    : BoltPlan.StormWeight(view.Dark, SkyColours.NightShare(), StormBolts.Flashing) * (1 - Rooms.Indoors(camera.LocalPlayerId)));
                anything |= view.Push > 0 || view.Dark > 0;
            }
            if (!anything) End();
        }

        // Many of the game's shops and halls have an ambient box for their light alone. Only one that sets the fog keeps it
        // from being pushed, so a tornado shows from the windows of the others.
        private static bool Held(ModCamera camera, View view)
        {
            if (!camera.InAmbientTrigger) return false;
            if (!Rooms.On) return true;
            if (Time.unscaledTime < view.NextHeld) return view.Held;
            view.NextHeld = Time.unscaledTime + ShelterEvery;
            foreach (var c in Physics.OverlapSphere(camera.Camera.transform.position, 0.2f, ~0, QueryTriggerInteraction.Collide))
            {
                var trigger = c ? c.GetComponentInParent<AmbientTrigger>() : null;
                if (trigger && (trigger.IsOverrideFogDistance() || trigger.IsOverrideFogColor())) return true;
            }
            return false;
        }

        private static void Follow(ModCamera camera, View view, float seconds)
        {
            view.Held = Held(camera, view);
            var player = camera.Player;
            var position = player?.Position;
            var at = position ?? camera.Camera.transform.position;
            double nearest = double.MaxValue, far = 0, fog = 0;
            bool super = false, dusty = false;
            foreach (var live in Engine.Vortexes)
            {
                var v = live.Vortex;
                var plan = v.Entry.Plan;
                // Not yet begun, or already over.
                if (v.Life.Phase == TornadoPhase.Gone || v.Life.Unseen) continue;
                double d = new Vector2(at.x - v.Foot.x, at.z - v.Foot.z).magnitude;
                bool isSuper = plan.Kind == TornadoKind.Super;
                if (d < nearest) { nearest = d; super = isSuper; }
                dusty |= v.Life.Power > 0 && d < DustField.Edge * plan.Spec.PullFactor * v.Life.Height * Tuning.Drag;
                // One the fog hides needs no far plane of its own.
                if (d < NearMath.Shown(0, isSuper, v.Life.Height, v.Life.Tall)) far = Math.Max(far, NearMath.FarPlane(d, v.Life.Height, v.Life.Tall));
                fog = Math.Max(fog, NearMath.PushedFogEnd(0, d, isSuper, v.Life.Height, v.Life.Tall));
            }
            bool there = nearest < double.MaxValue;
            if (there)
            {
                view.Distance = nearest;
                view.Super = super;
                view.Far = far;
                // Eased, so that one more starting doesn't move the fog in one frame. Before Push moves.
                view.FogEnd = view.Push <= 0 ? fog : Mathf.MoveTowards((float)view.FogEnd, (float)fog, 400f * seconds);
            }
            view.Push = Mathf.MoveTowards(view.Push, there ? 1f : 0f, seconds / (float)NearMath.PushEaseSeconds);

            if (!dusty) view.Sheltered = false;
            else if (player != null && Time.unscaledTime >= view.NextShelter)
            {
                view.NextShelter = Time.unscaledTime + ShelterEvery;
                var read = Engine.Read(player);
                // Once in the air a roof overhead is no shelter: the lift ignores it too.
                view.Sheltered = read.UnderCover
                    && !(PlayerCatch.Entries.TryGetValue(player.NetworkId, out var one) && one.State.State == PlayerState.Lifted);
            }

            if (player != null) Shakes(player, view, at, view.Sheltered || camera.InAmbientTrigger);
        }

        // Short shakes, each for something that happens: a gust, a touchdown, being lifted, thunder, a car going by.
        private static void Shakes(ModPlayer player, View view, Vector3 at, bool inside)
        {
            double now = Engine.Clock.Now;
            bool lifted = PlayerCatch.Entries.TryGetValue(player.NetworkId, out var one) && one.State.State == PlayerState.Lifted;
            if (lifted && !view.WasLifted) Shake(player, view, NearMath.Lifted(view.Super), true);
            view.WasLifted = lifted;
            double level = Engine.WarningLevel;
            bool warning = level > 0 && level < 1;
            if (!warning) view.Warned = false;
            foreach (var live in Engine.Vortexes)
            {
                var v = live.Vortex;
                int id = v.Entry.Id;
                bool super = v.Entry.Plan.Kind == TornadoKind.Super;
                double d = new Vector2(at.x - v.Foot.x, at.z - v.Foot.z).magnitude;
                bool ended = v.Entry.EndedAt.HasValue;
                if (v.Age >= 0 && view.Landed.Add(id) && v.Age < 1 && !ended && !inside)
                    Shake(player, view, NearMath.Touchdown(d, super));
                int gust = v.Gusts.Index(v.Age);
                bool begins = !view.LastGust.TryGetValue(id, out int last) || gust != last;
                view.LastGust[id] = gust;
                if (!begins || gust < 0 || ended || inside) continue;
                if (v.Waiting)
                {
                    // One soft jolt, with a late gust, and no other.
                    if (!warning || view.Warned || v.Life.Breeze < Warning.PlayerFrom) continue;
                    view.Warned = true;
                    Shake(player, view, NearMath.WarningJolt());
                    continue;
                }
                var g = v.Gusts.All[gust];
                double near = NearMath.Nearness(d, LifeCurve.PullRadius(v.Entry.Plan, v.Life) / Math.Max(1e-6, v.Life.Power), v.Life.Power);
                Shake(player, view, NearMath.Gust(g.Strength, g.Length, near, super));
            }
            if (view.Thunder != StormBolts.Thunders)
            {
                view.Thunder = StormBolts.Thunders;
                if (!inside && !warning) Shake(player, view, NearMath.Thunder(new Vector2(at.x - StormBolts.At.x, at.z - StormBolts.At.z).magnitude));
            }
            if (view.Bang != Bangs.Bigs)
            {
                view.Bang = Bangs.Bigs;
                if (!inside) Shake(player, view, NearMath.Flyby(Vector3.Distance(Bangs.BigAt, at), BangPlan.BigReach));
            }
            if (view.Jolt != Aircraft.Jolts)
            {
                view.Jolt = Aircraft.Jolts;
                bool own = player.IsSeated == true && Vector3.Distance(Aircraft.JoltAt, at) < 8f;
                if (own && now >= view.NextJolt)
                {
                    view.NextJolt = now + NearMath.BlowEvery;
                    Shake(player, view, NearMath.Blow(Aircraft.JoltHard), Aircraft.JoltInside);
                }
            }
            if (lifted || inside || now < view.NextFlyby) return;
            foreach (var held in ObjectCatch.Entries.Values)
            {
                if (!held.Lifted || !held.Main || (!held.Vehicle && held.Half < 1.5)) continue;
                double d = Vector3.Distance(held.Main.position, at);
                if (d >= NearMath.FlybyReach) continue;
                view.NextFlyby = now + NearMath.FlybyEvery;
                Shake(player, view, NearMath.Flyby(d, NearMath.FlybyReach));
                break;
            }
        }

        private static void Shake(ModPlayer player, View view, NearMath.Jolt jolt, bool urgent = false)
        {
            // The game fades it out for as long again as it took to build up.
            if (!view.Shakes.Ask(Engine.Clock.Now, jolt.Strength, jolt.Seconds, urgent)) return;
            player.ShakeCamera((float)jolt.Hold, (float)jolt.Strength, (float)jolt.Fade);
            Shaken++;
        }

        private static void Begin()
        {
            // The mod's scope: the view has to live until the funnel has faded, in a game mode too.
            var scope = ModScope.Begin(Plugin.Instance, "tornado view");
            _scope = scope;
            scope.OnEnd(() =>
            {
                _scope = null;
                _farPlane?.Dispose();
                _before?.Dispose();
                _after?.Dispose();
                Restore();
                StormVolume?.Dispose();
                StormVolume = null;
                Destroy(_stormProfile);
                _stormProfile = null;
                Views.Clear();
            });
            // Before every graphics mod's hooks: their passes keep the far plane to work out where each pixel is.
            _farPlane = ModCameras.OnBeforeRender(Plugin.Instance, "disasters far plane", FarPlane, -30);
            // After every writer of the game's and of the graphics mods' hooks.
            _before = ModCameras.OnBeforeRender(Plugin.Instance, "disasters fog", Before, 20);
            _after = ModCameras.OnAfterRender(Plugin.Instance, "disasters fog back", _ => Restore(), 20);
            try { Tinting(); }
            catch (Exception e) { Plugin.Write.LogWarning("no dark sky in a tornado's storm: " + e.Message); }
        }

        private static void Tinting()
        {
            _stormProfile = Filter(StormTint);
            StormVolume = ModPostFx.AddVolume(Plugin.Instance, "disasters storm", 99f, _ => _stormProfile);
            // A camera's weight is 1 until set.
            foreach (var camera in ModCameras.All) Unweighted(camera);
        }

        private static PostProcessProfile Filter(Color colour)
        {
            var profile = ScriptableObject.CreateInstance<PostProcessProfile>();
            profile.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var grading = profile.AddSettings<ColorGrading>();
            grading.hideFlags = HideFlags.DontUnloadUnusedAsset;
            grading.enabled.Override(true);
            grading.colorFilter.Override(colour);
            return profile;
        }

        private static void Destroy(PostProcessProfile profile)
        {
            if (!profile) return;
            foreach (var setting in ModInterop.Items<PostProcessEffectSettings>(profile.settings))
                if (setting) Object.Destroy(setting);
            Object.Destroy(profile);
        }

        private static void Unweighted(ModCamera camera) => StormVolume?.SetWeight(camera, 0f);

        // Where a place sets its own fog, as caves do, the game's view is left as it is.
        private static void FarPlane(ModCamera camera)
        {
            if (!Views.TryGetValue(camera.LocalPlayerId, out var view) || view.Held) return;
            if (view.Push <= 0) return;
            // The game sets the far plane again every frame, so there is nothing to put back.
            camera.Camera.farClipPlane = Mathf.Max(camera.Camera.farClipPlane, (float)view.Far);
        }

        private static void Before(ModCamera camera)
        {
            // Caves and some buildings have their own fog.
            if (!Views.TryGetValue(camera.LocalPlayerId, out var view))
            {
                // A player who just joined: no tint until their camera has been looked at.
                Unweighted(camera);
                return;
            }
            if (view.Held) return;
            if (view.Push <= 0) return;
            _savedEnd = RenderSettings.fogEndDistance;
            _saved = true;
            double pushed = Math.Max(_savedEnd, view.FogEnd);
            RenderSettings.fogEndDistance = Mathf.Lerp(_savedEnd, (float)pushed, view.Push);
        }

        // The game doesn't.
        private static void Restore()
        {
            if (!_saved) return;
            _saved = false;
            RenderSettings.fogEndDistance = _savedEnd;
        }
    }
}
