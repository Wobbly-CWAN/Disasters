using System;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>Paper and leaves that a gust blows past each camera in the wind zone: look only, nothing real. In town almost
    /// everything loose is indoors, so this is what shows the wind there.</summary>
    internal static class WindLitter
    {
        private const int Cameras = 4, Each = 90;
        private const float Near = 5f, Far = 32f, GroundEvery = 0.25f;

        private struct Bit { internal Vector3 At; internal float Ground, Size, Speed, Hop, Phase, Turn, Age, Life, NextGround; internal int Colour; }

        private static readonly Bit[] Bits = new Bit[Cameras * Each];
        internal static readonly Color[] Colours =
        {
            new Color(0.95f, 0.95f, 0.90f), new Color(0.95f, 0.95f, 0.90f), new Color(0.72f, 0.56f, 0.34f), new Color(0.42f, 0.52f, 0.22f), new Color(0.80f, 0.50f, 0.18f),
        };
        internal static readonly Color Night = new Color(0.62f, 0.65f, 0.80f);
        private static readonly System.Random Luck = new System.Random();
        private static GameObject _holder;
        private static Puffs _puffs;
        private static Material _material;
        private static bool _noShader;

        /// <summary>For the self-test.</summary>
        internal static int Shown => _puffs?.Shown ?? 0;

        internal static void Tick(float seconds)
        {
            if (!_holder)
            {
                if (Engine.Vortexes.Count == 0 || _noShader) return;
                var shader = Shader.Find("Sprites/Default");
                if (!shader) { _noShader = true; Plugin.Write.LogWarning("no litter in the wind: the shader is missing"); return; }
                _material = new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset };
                // Plain squares, turning: paper and leaves at this size. They fade by size.
                var look = new PuffLook { Material = _material, Mode = ParticleSystemRenderMode.Billboard, Cutout = true };
                _holder = new GameObject("Disasters wind litter");
                _puffs = new Puffs(_holder.transform, "litter", look, Bits.Length);
            }
            var tint = Color.Lerp(Color.white, Night, SkyColours.NightShare());
            bool any = false;
            var cameras = ModCameras.All;
            for (int c = 0; c < cameras.Count && c < Cameras; c++)
            {
                var camera = cameras[c];
                if (!camera.IsValid || !camera.Camera.isActiveAndEnabled) continue;
                var eye = camera.Camera.transform.position;
                double level = camera.InAmbientTrigger || Sheltered(camera) ? 0 : Level(eye, out _way);
                int most = (int)Math.Min(Each, Each * Math.Min(1, Tuning.Debris));
                for (int i = c * Each; i < c * Each + Each; i++)
                {
                    if (Bits[i].Age >= Bits[i].Life)
                    {
                        // A gust starts them over about half a second, more of them the stronger it is.
                        if (i - c * Each >= most * Math.Min(1, 1.5 * level) || level < 0.1 || Luck.NextDouble() > 2 * seconds) continue;
                        Bits[i] = New(eye, camera.Camera.transform.eulerAngles.y, level);
                        if (Bits[i].Life <= 0) continue;
                    }
                    any = true;
                    Move(ref Bits[i], level, seconds);
                    var b = Bits[i];
                    double fade = Math.Min(1, Math.Min(b.Age / 0.3, (b.Life - b.Age) / 0.5));
                    float hop = 0.15f + b.Hop * Mathf.Abs(Mathf.Sin(b.Phase + b.Age * 4f));
                    _puffs.Add(new Vector3(b.At.x, b.Ground + hop, b.At.z), b.Size * fade, 1, Colours[b.Colour] * tint, b.Turn + b.Age * 500f);
                }
            }
            _puffs.Flush();
            if (!any && Engine.Vortexes.Count == 0) End();
        }

        internal static void End()
        {
            if (_holder) UnityEngine.Object.Destroy(_holder);
            if (_material) UnityEngine.Object.Destroy(_material);
            _material = null;
            _holder = null;
            _puffs = null;
            Array.Clear(Bits, 0, Bits.Length);
        }

        private static Vector3 _way;

        private static bool Sheltered(ModCamera camera) =>
            NearView.Views.TryGetValue(camera.LocalPlayerId, out var view) && view.Sheltered;

        // The strongest gust here now, and its way.
        private static double Level(Vector3 at, out Vector3 way)
        {
            double most = 0;
            way = _way;
            foreach (var live in Engine.Vortexes)
            {
                var v = live.Vortex;
                bool own = v.Age >= 0 && v.Life.Power > 0;
                if (v.Entry.EndedAt.HasValue || (!own && v.Life.Breeze <= 0)) continue;
                var t = ObjectCatch.Twister(live);
                var here = new V3(at.x, at.y, at.z);
                double level = own ? v.Gust * Catch.WindShare(t, Catch.Distance(t, here)) : 0;
                // Paper and leaves are the first to blow in a warning.
                var ring = Warning.Ring(t, v.Entry.Plan);
                level = Math.Max(level, v.Gusts.Level(v.Age) * v.Life.Breeze * Catch.WindShare(ring, Catch.Distance(ring, here)));
                if (v.Life.Breeze > 0 && !own) t = ring;
                if (level <= most) continue;
                most = level;
                var w = Catch.WindWay(t, here);
                way = new Vector3((float)w.X, 0f, (float)w.Z);
            }
            return most;
        }

        private static float Range(double from, double to) => (float)(from + (to - from) * Luck.NextDouble());

        private static Bit New(Vector3 eye, float yaw, double level)
        {
            // Three of four start where the camera looks, or hardly any would ever be seen.
            float angle = Luck.NextDouble() < 0.75 ? yaw * Mathf.Deg2Rad + Range(-0.8, 0.8) : Range(0, 2 * Math.PI), far = Range(Near, Far);
            // Mostly paper and leaves, some sheets of cardboard.
            bool sheet = Luck.NextDouble() < 0.15;
            var at = eye + new Vector3(Mathf.Sin(angle) * far, 0f, Mathf.Cos(angle) * far) - _way * Range(0, 8);
            if (!Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 40f, Ground.Solid, QueryTriggerInteraction.Ignore)) return default;
            // None starts in a room.
            if (Rooms.Fit(hit.point + Vector3.up * 0.3f, 0.5f) <= 0) return default;
            return new Bit
            {
                At = at, Ground = hit.point.y, Size = sheet ? Range(0.5, 0.8) : Range(0.2, 0.45), Speed = Range(0.7, 1.3), Hop = Range(0.3, 2.2),
                Phase = Range(0, 6), Turn = Range(0, 360), Life = Range(1.8, 3.5), Colour = sheet ? 2 : Luck.Next(Colours.Length),
            };
        }

        private static void Move(ref Bit b, double level, float seconds)
        {
            b.Age += seconds;
            b.At += _way * (b.Speed * (1.5f + 11f * (float)Math.Min(1, level)) * seconds);
            if (b.Age < b.NextGround) return;
            b.NextGround = b.Age + GroundEvery;
            if (Physics.Raycast(new Vector3(b.At.x, b.Ground + 3f, b.At.z), Vector3.down, out var hit, 12f, Ground.Solid, QueryTriggerInteraction.Ignore))
                b.Ground = hit.point.y;
        }
    }
}
