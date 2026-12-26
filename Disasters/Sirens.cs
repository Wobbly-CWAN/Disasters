using System;
using System.Collections.Generic;
using FMOD;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>The island's air raid sirens: they wind up one after another when a tornado's or a flood's warning starts, and
    /// wind down when that warning ends, as the tornado starts to form or the sea to rise. Then they pause (<see cref="SirenPause"/>).</summary>
    internal static class Sirens
    {
        // Brings the three recordings to one loudness.
        private static readonly float[] Even = { 0.95f, 1.1f, 1f };
        // A level of 1 is loud for the wind; this is one siren close by.
        private const float Full = 0.25f;
        private const float Indoors = 0.45f, Fade = 0.7f, LagPerSecond = 0.4f, Spread = 60f;

        private sealed class Siren
        {
            internal SirenPlan Plan;
            internal Vector3 At;
            internal int Tone;
            internal Channel Near, Far;
            internal double Lag = -1, Gain, FarShare;
            /// <summary>Eased: 1 among the loudest ones, else 0.</summary>
            internal float Weight;
            internal float Heard;
        }

        private static readonly List<Siren> All = new List<Siren>();
        private static readonly List<Siren> Loudest = new List<Siren>();
        private static ModScope _scope;
        private static float _on;
        private static bool _broken;
        private static readonly SirenPause Pause = new SirenPause();

        /// <summary>For the self-test: the state, how many are heard now, and the loudest one's share of full level.</summary>
        internal static bool Sounding => Pause.Sounding;
        internal static int Heard { get; private set; }
        internal static float Level { get; private set; }
        internal static int Voices { get; private set; }

        internal static bool Wanted => Settings.Sirens.Value && Tuning.Sirens > 0;

        /// <summary>Whether they will be heard when ordered on.</summary>
        internal static bool Audible => Wanted && OwnSounds.Ready && !_broken;

        /// <summary>Whether a tornado whose warning starts now gets them.</summary>
        internal static bool Free => Pause.Free(Engine.Clock.Now, World, Engine.Warned, Wanted);

        private static int World
        {
            get
            {
                var world = UnitySingleton<WorldManager>.Instance;
                return world ? world.GetInstanceID() : 0;
            }
        }

        internal static void Tick(float seconds)
        {
            if (!OwnSounds.Ready || _broken) return;
            try
            {
                double now = Engine.Clock.Now;
                bool danger = Danger(out var foot);
                if (danger && !Sounding) Begin(now, foot);
                else if (!danger && Sounding)
                {
                    foreach (var siren in All) siren.Plan.Stop(now);
                    Plugin.Write.LogInfo("sirens: winding down");
                }
                Pause.Tick(now, World, danger, Wanted);
                if (_scope == null) return;
                _on = Mathf.MoveTowards(_on, Wanted ? 1f : 0f, Fade * seconds);
                Listen(seconds);
                bool turning = false;
                Heard = Voices = 0;
                Level = 0f;
                foreach (var siren in All)
                {
                    siren.Plan.Step(now, siren.Lag, seconds);
                    turning |= siren.Plan.Speed > 0.05;
                    Play(siren);
                }
                if (!Sounding && !turning) Silence();
            }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Write.LogWarning("no more sirens: " + e);
                Silence();
            }
        }

        // While any warning runs; the foot is where the tornado warned of will form, or whoever called the flood.
        private static bool Danger(out Vector3 foot)
        {
            foot = Vector3.zero;
            foreach (var live in Engine.Vortexes)
            {
                var v = live.Vortex;
                if (!Warning.Running(v.Entry, Engine.Clock.Now)) continue;
                foot = v.Foot;
                return true;
            }
            if (!Flood.FloodEvent.Warned || !Flood.FloodEvent.Siren) return false;
            foot = Flood.FloodEvent.From;
            return true;
        }

        private static void Begin(double now, Vector3 foot)
        {
            if (_scope == null)
            {
                All.Clear();
                for (int i = 0; i < SirenPlan.Sites.Length; i++)
                {
                    var site = SirenPlan.Sites[i];
                    All.Add(new Siren { Plan = new SirenPlan(i), Tone = site.Tone, At = new Vector3((float)site.X, (float)site.Y, (float)site.Z) });
                }
                _on = Wanted ? 1f : 0f;
                _scope = ModScope.Begin(Plugin.Instance, "sirens");
                // Also reached when the world unloads: quiet at once.
                _scope.OnEnd(StopAll);
            }
            foreach (var siren in All)
                siren.Plan.Start(now, new Vector2(siren.At.x - foot.x, siren.At.z - foot.z).magnitude);
            Plugin.Write.LogInfo($"sirens: winding up{(Wanted ? "" : " (switched off, so not heard)")}");
        }

        // How loud, how dull and how late each one is for whoever hears it best.
        private static void Listen(float seconds)
        {
            var cameras = ModCameras.All;
            Loudest.Clear();
            foreach (var siren in All)
            {
                double best = -1, lag = 0;
                for (int i = 0; i < cameras.Count; i++)
                {
                    var camera = cameras[i];
                    if (!camera.IsValid || !camera.Camera.isActiveAndEnabled) continue;
                    double d = Vector3.Distance(camera.Camera.transform.position, siren.At);
                    double gain = SirenPlan.Gain(d) * siren.Plan.Loud * (camera.InAmbientTrigger ? Indoors : 1f);
                    if (gain <= best) continue;
                    best = gain;
                    siren.FarShare = SirenPlan.Far(d, camera.InAmbientTrigger);
                    lag = Math.Min(SirenPlan.MostLag, d / SirenPlan.SoundSpeed);
                }
                // With no camera everything stays as it was.
                if (best < 0) return;
                siren.Gain = best;
                // Eased, so its time never runs backwards when the camera jumps.
                siren.Lag = siren.Lag < 0 ? lag : Mathf.MoveTowards((float)siren.Lag, (float)lag, LagPerSecond * seconds);
                int place = 0;
                while (place < Loudest.Count && Loudest[place].Gain >= best) place++;
                Loudest.Insert(place, siren);
            }
            for (int i = 0; i < Loudest.Count; i++)
                Loudest[i].Weight = Mathf.MoveTowards(Loudest[i].Weight, i < SirenPlan.MostHeard ? 1f : 0f, Fade * seconds);
        }

        private static void Play(Siren siren)
        {
            siren.Heard = (float)(SirenPlan.Level(siren.Plan.Speed) * siren.Gain) * siren.Weight * _on;
            if (siren.Heard > 0.003f) Heard++;
            Level = Mathf.Max(Level, siren.Heard);
            float level = Full * siren.Heard * Even[siren.Tone] * (float)(SirenPlan.UnderWind(TornadoSound.Level) * Tuning.Sirens);
            float pitch = (float)(siren.Plan.Speed * siren.Plan.Tune), far = (float)siren.FarShare;
            // Equal power, as the two are never in step.
            OwnSounds.Set(ref siren.Near, OwnSounds.Siren + siren.Tone, false, siren.At, level * Mathf.Sqrt(1f - far), pitch, Spread);
            OwnSounds.Set(ref siren.Far, OwnSounds.Siren + siren.Tone, true, siren.At, level * Mathf.Sqrt(far), pitch, Spread);
            if (siren.Near.hasHandle()) Voices++;
            if (siren.Far.hasHandle()) Voices++;
        }

        /// <summary>Quiet at once: the mod is going.</summary>
        internal static void Silence() => _scope?.End();

        private static void StopAll()
        {
            _scope = null;
            Pause.Cut();
            Heard = Voices = 0;
            Level = 0f;
            foreach (var siren in All)
            {
                OwnSounds.Stop(ref siren.Near);
                OwnSounds.Stop(ref siren.Far);
            }
            All.Clear();
        }

        internal static string Debug()
        {
            var heard = new List<string>();
            foreach (var siren in All)
                if (siren.Heard > 0.003f)
                    heard.Add($"{SirenPlan.Sites[siren.Plan.Index].Name} {siren.Heard:F2} speed {siren.Plan.Speed:F2} far {siren.FarShare:F2} lag {siren.Lag:F1}");
            return $"sirens: {(_broken ? "broken" : !OwnSounds.Ready ? "not loaded" : Sounding ? "on" : "off")}, {heard.Count} heard, {Voices} voices: {string.Join("; ", heard)}";
        }
    }
}
