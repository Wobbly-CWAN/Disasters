using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Disasters
{
    /// <summary>A tornado on water: the spray torn up at its foot, its louder hiss, and the ring and dent in the sea.</summary>
    internal static class Spout
    {
        private static readonly List<SpoutSource> Sources = new List<SpoutSource>();
        private static readonly Func<double, double, double> Depth = Weather.ModSea.Water, Surface = Weather.ModSea.Surface;
        private static readonly Func<V3, bool> Lake = Inland;
        private static GameObject _holder;
        private static Puffs _puffs;
        private static SpoutField _field;
        private static bool _broken;

        /// <summary>For the self-test.</summary>
        internal static int Shown => _puffs?.Shown ?? 0;
        internal static double Cover => _field?.Cover ?? 0;
        internal static SpoutField Field => _field;
        /// <summary>The main thread's time, all frames together.</summary>
        internal static double Ms { get; private set; }
        internal static int Frames { get; private set; }

        internal static void ResetTimes() => (Ms, Frames) = (0, 0);

        internal static double Wet(int id) => _field?.Wet(id) ?? 0;

        internal static void Tick(float seconds)
        {
            if (_broken) return;
            try
            {
                long from = Stopwatch.GetTimestamp();
                Show(seconds);
                if (_field == null) return;
                Ms += (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency;
                Frames++;
            }
            catch (Exception e) { Fail(e); }
        }

        /// <summary>In each physics step: the sea's places.</summary>
        internal static void Step()
        {
            if (_broken || _field == null) return;
            try
            {
                for (int place = 0; place < _field.Stirs.Length; place++)
                {
                    var s = _field.Stirs[place];
                    Weather.ModSea.Stir(place, s.Foot.X, s.Foot.Z, s.Radius, s.Strength, FlyingPlan.Spin);
                }
            }
            catch (Exception e) { Fail(e); }
        }

        private static void Fail(Exception e)
        {
            _broken = true;
            Plugin.Write.LogError($"The water at the tornado's foot stopped after an error: {e}");
            End();
        }

        private static void Show(float seconds)
        {
            // Also after the world has unloaded and taken the holder with it.
            if (_field != null && (!_holder || Engine.Vortexes.Count == 0 && _field.Live == 0)) End();
            if (!_holder)
            {
                if (Engine.Vortexes.Count == 0 || !LookAssets.Done || LookAssets.Puff == null) return;
                var look = LookAssets.Dust;
                if (look == null) { _broken = true; return; }
                _holder = new GameObject("Disasters spout");
                _puffs = new Puffs(_holder.transform, "spout", new PuffLook { Material = look.Material, Mode = ParticleSystemRenderMode.Stretch }, SpoutField.Most);
                _field = new SpoutField((uint)Environment.TickCount);
            }
            Read();
            _field.Tick(seconds, Sources, GroundDust.Eyes, Tuning.Spout, Time.smoothDeltaTime > 0.03f, Depth, Surface, Lake);
            foreach (var live in Engine.Vortexes)
                if (live.View?.Sound != null) live.View.Sound.Wet = (float)_field.Wet(live.Vortex.Entry.Id);
            float dark = 0;
            foreach (var view in NearView.Views.Values) dark = Mathf.Max(dark, view.Dark);
            var colour = SkyColours.Of(DustGround.Water) * SkyColours.DustLight(dark);
            foreach (var p in _field.Puffs)
                if (p.Live && p.Alpha >= DustField.Faintest)
                    _puffs.Add(At(p.At), p.Size, p.Alpha, colour * (float)p.Shade, p.Turn, false, At(p.Velocity));
            _puffs.Flush();
        }

        private static void Read()
        {
            Sources.Clear();
            foreach (var live in Engine.Vortexes)
            {
                var v = live.Vortex;
                var life = v.Life;
                var t = ObjectCatch.Twister(live);
                double h = v.Entry.Plan.Height;
                Sources.Add(new SpoutSource
                {
                    Id = v.Entry.Id, Foot = t.Foot, Radius = Math.Max(4, life.Width * h * FlyingPlan.Funnel(0) * 1.15),
                    Funnel = life.Width * life.Height, Tall = life.Tall, Super = t.Super, Stopped = v.Entry.EndedAt.HasValue,
                    Power = v.Age >= -v.Entry.Plan.Buildup ? life.Power : 0,
                });
            }
        }

        private static bool Inland(V3 foot) => Ground.Lake(foot.X, foot.Z);

        internal static void End()
        {
            Weather.ModSea.Still();
            foreach (var live in Engine.Vortexes)
                if (live.View?.Sound != null) live.View.Sound.Wet = 0f;
            if (_holder) UnityEngine.Object.Destroy(_holder);
            _holder = null;
            _puffs = null;
            _field = null;
        }

        private static Vector3 At(V3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);
    }
}
