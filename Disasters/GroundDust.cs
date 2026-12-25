using System;
using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>Draws the dust that runs over the ground round the tornados. The air itself keeps the weather's look: brown air
    /// was taken for a sandstorm.</summary>
    internal static class GroundDust
    {
        private static readonly List<DustSource> Sources = new List<DustSource>();
        internal static readonly List<DustEye> Eyes = new List<DustEye>();
        private static readonly DustField.Probe Probe = Ground.Surface;
        // By local player: 0 to 1, eased, or the dust would blink at every door.
        private static readonly Dictionary<int, float> Indoors = new Dictionary<int, float>();
        private static GameObject _holder;
        private static Puffs _puffs;
        private static DustField _field;
        private static bool _broken;

        /// <summary>For the self-test.</summary>
        internal static int Shown => _puffs?.Shown ?? 0;
        internal static double Cover => _field?.Cover ?? 0;
        internal static ParticleSystem System => _puffs?.System;

        internal static void Tick(float seconds)
        {
            if (_broken) return;
            try { Step(seconds); }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Write.LogError($"The dust on the ground stopped after an error: {e}");
                End();
            }
        }

        private static void Step(float seconds)
        {
            if (!_holder)
            {
                if (Engine.Vortexes.Count == 0 || !LookAssets.Done || LookAssets.Puff == null) return;
                Begin();
                if (!_holder) return;
            }
            Read(seconds);
            _field.Tick(seconds, Sources, Eyes, Math.Min(2, Tuning.Debris), Probe);
            float dark = 0;
            foreach (var view in NearView.Views.Values) dark = Mathf.Max(dark, view.Dark);
            var light = SkyColours.DustLight(dark);
            foreach (var p in _field.Puffs)
                if (p.Live && p.Alpha >= DustField.Faintest)
                    _puffs.Add(At(p.At), p.Size, p.Alpha, SkyColours.Of(p.Ground) * light * (float)p.Shade, p.Turn, false, At(p.Velocity));
            _puffs.Flush();
            if (Engine.Vortexes.Count == 0 && _field.Live == 0) End();
        }

        private static void Begin()
        {
            var look = LookAssets.Dust;
            if (look == null) { _broken = true; return; }
            _holder = new GameObject("Disasters ground dust");
            int most = DustField.Most * 2;
            _puffs = new Puffs(_holder.transform, "ground dust", new PuffLook { Material = look.Material, Mode = ParticleSystemRenderMode.Stretch }, most);
            _field = new DustField(most, (uint)Environment.TickCount);
        }

        internal static void End()
        {
            if (_holder) UnityEngine.Object.Destroy(_holder);
            Indoors.Clear();
            _holder = null;
            _puffs = null;
            _field = null;
        }

        private static void Read(float seconds)
        {
            Sources.Clear();
            foreach (var live in Engine.Vortexes)
            {
                var v = live.Vortex;
                var life = v.Life;
                // A stopped one's dust thins out; a stopped warning has none.
                double breeze = v.Entry.EndedAt.HasValue ? 0 : life.Breeze;
                if (life.Power <= 0 && breeze <= 0) continue;
                var t = ObjectCatch.Twister(live);
                double h = v.Entry.Plan.Height;
                Sources.Add(new DustSource
                {
                    Id = v.Entry.Id, Foot = t.Foot, Velocity = t.Velocity, Super = t.Super,
                    Drag = v.Entry.Plan.Spec.PullFactor * h * Tuning.Drag, Inner = Math.Max(4, life.Width * h * FlyingPlan.Funnel(0) * 1.15),
                    Power = v.Age >= -v.Entry.Plan.Buildup ? life.Power : 0, Gust = v.Gusts.Level(v.Age), Breeze = breeze, Wet = Spout.Wet(v.Entry.Id),
                });
            }
            Eyes.Clear();
            foreach (var camera in ModCameras.All)
            {
                if (!camera.IsValid || !camera.Camera.isActiveAndEnabled) continue;
                var at = camera.Camera.transform;
                var forward = at.forward;
                int player = camera.LocalPlayerId;
                Indoors.TryGetValue(player, out var room);
                Indoors[player] = room = Mathf.MoveTowards(room, camera.InAmbientTrigger ? 1f : 0f, 2f * seconds);
                Eyes.Add(new DustEye
                {
                    At = new V3(at.position.x, at.position.y, at.position.z), Yaw = Math.Atan2(forward.x, forward.z),
                    Tan = Math.Tan(camera.Camera.fieldOfView * Math.PI / 360), Aspect = camera.Camera.aspect,
                    Inside = camera.InAmbientTrigger || NearView.Views.TryGetValue(player, out var view) && view.Sheltered,
                    Indoors = room,
                });
            }
        }

        private static Vector3 At(V3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);
    }
}
