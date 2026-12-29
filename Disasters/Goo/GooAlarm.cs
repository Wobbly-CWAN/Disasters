using System;
using FMOD;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>The plant's own alarm, from six speakers on its walls. The town's sirens aren't touched.</summary>
    internal static class GooAlarm
    {
        private const float Full = 0.40f, Indoors = 0.45f, Up = 0.7f, Down = 0.5f, Spread = 40f;

        private static readonly Channel[] Near = new Channel[6], Far = new Channel[6];
        private static readonly double[] Gains = new double[6], Shares = new double[6];
        private static float _on;
        private static bool _broken;

        /// <summary>For the self-test: the loudest speaker's level now, and the loudest it has been; channels playing.</summary>
        internal static float Level { get; private set; }
        internal static float Peak { get; private set; }

        internal static int Voices
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Near.Length; i++)
                {
                    if (OwnSounds.Playing(Near[i])) n++;
                    if (OwnSounds.Playing(Far[i])) n++;
                }
                return n;
            }
        }

        internal static void Tick(float seconds)
        {
            if (_broken) return;
            try
            {
                bool wanted = GooEvent.Alarming;
                _on = Mathf.MoveTowards(_on, wanted ? 1f : 0f, (wanted ? Up : Down) * seconds);
                if (_on <= 0f)
                {
                    Silence();
                    return;
                }
                Listen();
            }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Write.LogWarning("no plant alarm: " + e);
                Silence();
            }
        }

        // Each speaker for the camera that hears it best.
        private static void Listen()
        {
            var speakers = GooPlan.Speakers;
            var cameras = ModCameras.All;
            bool heard = false;
            for (int s = 0; s < speakers.Length; s++)
            {
                var at = new Vector3((float)speakers[s].X, (float)speakers[s].Y, (float)speakers[s].Z);
                double best = -1;
                for (int i = 0; i < cameras.Count; i++)
                {
                    var camera = cameras[i];
                    if (!camera.IsValid || !camera.Camera.isActiveAndEnabled) continue;
                    double d = Vector3.Distance(camera.Camera.transform.position, at);
                    double gain = GooPlan.AlarmGain(d) * (camera.InAmbientTrigger ? Indoors : 1f);
                    if (gain <= best) continue;
                    best = gain;
                    Shares[s] = GooPlan.AlarmFar(d, camera.InAmbientTrigger);
                }
                heard |= best >= 0;
                Gains[s] = Math.Max(0, best);
            }
            // With no camera everything stays as it was.
            if (!heard) return;
            float scale = (float)(GooPlan.AlarmScale(Gains) * _on * Tuning.Sirens) * GooEvent.AlarmShare;
            Level = 0f;
            for (int s = 0; s < speakers.Length; s++)
            {
                var at = new Vector3((float)speakers[s].X, (float)speakers[s].Y, (float)speakers[s].Z);
                float level = Full * (float)Gains[s] * scale, far = (float)Shares[s];
                float tune = (float)speakers[s].Tune;
                uint start = (uint)(speakers[s].Delay * 1000);
                Level = Mathf.Max(Level, level);
                OwnSounds.Set(ref Near[s], OwnSounds.Alarm, false, at, level * Mathf.Sqrt(1f - far), tune, Spread, start);
                OwnSounds.Set(ref Far[s], OwnSounds.Alarm, true, at, level * Mathf.Sqrt(far), tune, Spread, start);
            }
            Peak = Mathf.Max(Peak, Level);
        }

        /// <summary>Quiet at once.</summary>
        internal static void Silence()
        {
            _on = 0f;
            Level = 0f;
            for (int i = 0; i < Near.Length; i++)
            {
                OwnSounds.Stop(ref Near[i]);
                OwnSounds.Stop(ref Far[i]);
            }
        }
    }
}
