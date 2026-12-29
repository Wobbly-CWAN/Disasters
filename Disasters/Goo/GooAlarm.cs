using System;
using System.Text;
using FMOD;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>The plant's own alarm, from six speakers on its walls. The town's sirens aren't touched.</summary>
    internal static class GooAlarm
    {
        internal const float Full = 0.40f;
        private const float Indoors = 0.45f, Up = 0.7f, Down = 0.5f, Spread = 40f;

        private static readonly Channel[] Near = new Channel[6], Far = new Channel[6];
        private static readonly double[] Gains = new double[6], Shares = new double[6];
        private static float _on;
        private static bool _broken;

        // The loudest each view got this alarm, for the log: a quiet one can't be told from a missing one afterwards.
        private const int MostViews = 8;
        private static readonly double[] Sum = new double[MostViews];
        private static readonly float[] Away = new float[MostViews], Most = new float[MostViews], MostAt = new float[MostViews];
        private static bool _told = true;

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
                if (wanted && _told) NewAlarm();
                _on = Mathf.MoveTowards(_on, wanted ? 1f : 0f, (wanted ? Up : Down) * seconds);
                if (_on <= 0f)
                {
                    // Still wanted only while the game is paused at the very start: nothing plays yet, and the alarm isn't over.
                    if (!wanted) Silence();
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

        private static void NewAlarm()
        {
            _told = false;
            Array.Clear(Most, 0, Most.Length);
            Array.Clear(MostAt, 0, MostAt.Length);
            if (!OwnSounds.Ready) Plugin.Write.LogWarning("goo alarm: the recordings aren't loaded yet, so it is silent");
        }

        // Once per alarm, when it has gone quiet or the leak is stopped.
        private static void Tell()
        {
            if (_told) return;
            _told = true;
            var line = new StringBuilder("goo alarm: loudest per view:");
            bool any = false;
            for (int i = 0; i < MostViews; i++)
            {
                if (Most[i] <= 0f) continue;
                line.Append(any ? "; " : " ").Append(i).Append(": ").Append(Most[i].ToString("F3"))
                    .Append(" (").Append((20 * Math.Log10(Most[i])).ToString("F1")).Append(" dB) at ").Append(MostAt[i].ToString("F0")).Append(" m");
                any = true;
            }
            Plugin.Write.LogInfo(any ? line.ToString() : "goo alarm: no view heard it");
        }

        // Each speaker for the camera that hears it best.
        private static void Listen()
        {
            var speakers = GooPlan.Speakers;
            var cameras = ModCameras.All;
            bool heard = false;
            Array.Clear(Sum, 0, Sum.Length);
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
                    if (i < MostViews)
                    {
                        Sum[i] += gain * gain;
                        if (s == 0) Away[i] = (float)d;
                    }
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
            for (int i = 0; i < Math.Min(cameras.Count, MostViews); i++)
            {
                // All six together, as this view hears them.
                float level = Full * (float)Math.Sqrt(Sum[i]) * scale;
                if (level <= Most[i]) continue;
                Most[i] = level;
                MostAt[i] = Away[i];
            }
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
            Tell();
        }
    }
}
