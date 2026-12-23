using System;
using System.Collections.Generic;
using FMOD.Studio;
using FMODUnity;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters
{
    /// <summary>The storm's own lightning: a line and a thunder, one schedule for the whole event. It is look and sound
    /// only. Never the game's strike calls: those explode.</summary>
    internal static class StormBolts
    {
        private const string ThunderPath = "event:/Ambience/Amb_LightningStrike";
        private const float Width = 1.2f, Volume = 0.6f, MinDistance = 30f, MaxDistance = 4000f, PulledDistance = 8f;
        private const float LowestCloud = 80f, Lean = 30f, Jag = 7f;
        private const int Points = 14;

        /// <summary>For the self-test: strikes so far, thunders started, and the closest any came to a player.</summary>
        internal static int Strikes, Thunders;
        internal static double Closest = double.MaxValue;

        /// <summary>A bolt is on its way through its on, off, on.</summary>
        internal static bool Flashing => _flashFrom.HasValue && Engine.Clock.Now - _flashFrom.Value < BoltPlan.FlashSeconds;

        private static Rng _rng;
        private static double _next;
        private static double? _flashFrom, _thunderAt;
        private static Vector3 _at;
        /// <summary>Where the last one struck.</summary>
        internal static Vector3 At => _at;
        private static LineRenderer _line;
        private static Material _material;
        private static bool _noLine, _noThunder, _broken;

        internal static void Tick()
        {
            if (_broken) return;
            try { Step(Engine.Clock.Now); }
            catch (Exception e)
            {
                // The tornado goes on without lightning.
                _broken = true;
                Plugin.Write.LogWarning("no lightning in the storm: " + e);
                End();
            }
        }

        /// <summary>The storm is over: nothing stays shown or waiting.</summary>
        internal static void End()
        {
            _rng = null;
            _flashFrom = _thunderAt = null;
            if (_line) Object.Destroy(_line.gameObject);
            if (_material) Object.Destroy(_material);
            _line = null;
            _material = null;
        }

        private static void Step(double now)
        {
            if (_rng == null)
            {
                _rng = new Rng((Engine.Vortexes.Count > 0 ? Engine.Vortexes[0].Vortex.Entry.Plan.Seed : 1u) ^ 0x2c1b3c6du);
                _next = now + BoltPlan.Gap(_rng);
            }
            if (_line) _line.enabled = _flashFrom.HasValue && BoltPlan.Lit(now - _flashFrom.Value);
            if (_thunderAt.HasValue && now >= _thunderAt.Value)
            {
                _thunderAt = null;
                Thunder();
            }
            if (now < _next) return;
            _next = now + BoltPlan.Gap(_rng);
            Strike(now);
        }

        private static void Strike(double now)
        {
            var players = new List<Point2>();
            foreach (var player in Net.LocalPlayers)
            {
                var position = player.Position;
                if (position.HasValue) players.Add(new Point2(position.Value.x, position.Value.z));
            }
            if (!BoltPlan.Place(_rng, players, out var at, out var nearest)) return;
            double ground = Ground.Terrain(at.X, at.Z, out var h) ? Math.Max(h, PathBuilder.SeaLevel) : PathBuilder.SeaLevel;
            _at = new Vector3((float)at.X, (float)ground, (float)at.Z);
            Strikes++;
            Closest = Math.Min(Closest, nearest);
            _thunderAt = now + nearest / BoltPlan.SoundSpeed;
            if (Draw(_at)) _flashFrom = now;
        }

        private static bool Draw(Vector3 bottom)
        {
            if (_noLine) return false;
            if (!_line)
            {
                var shader = Shader.Find("Sprites/Default");
                if (!shader)
                {
                    _noLine = true;
                    Plugin.Write.LogWarning("no lightning to see: the shader is missing");
                    return false;
                }
                _material = new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset };
                _line = new GameObject("disasters bolt").AddComponent<LineRenderer>();
                _line.material = _material;
                _line.widthMultiplier = Width;
                _line.startColor = _line.endColor = new Color(0.85f, 0.9f, 1f);
                _line.positionCount = Points;
                _line.enabled = false;
            }
            // From the tallest tornado's cloud down.
            float height = LowestCloud;
            foreach (var live in Engine.Vortexes) height = Mathf.Max(height, (float)live.Vortex.Entry.Plan.Height);
            var top = bottom + new Vector3(Spread(Lean), height, Spread(Lean));
            for (int i = 0; i < Points; i++)
            {
                var point = Vector3.Lerp(top, bottom, i / (Points - 1f));
                if (i > 0 && i < Points - 1) point += new Vector3(Spread(Jag), 0f, Spread(Jag));
                _line.SetPosition(i, point);
            }
            _line.enabled = true;
            return true;
        }

        private static float Spread(float by) => (float)_rng.Range(-by, by);

        private static void Thunder()
        {
            if (_noThunder) return;
            try
            {
                var instance = RuntimeManager.CreateInstance(ThunderPath);   // throws when there is no such event
                var at = _at;
                if (instance.setProperty(EVENT_PROPERTY.MINIMUM_DISTANCE, MinDistance) != FMOD.RESULT.OK
                    || instance.setProperty(EVENT_PROPERTY.MAXIMUM_DISTANCE, MaxDistance) != FMOD.RESULT.OK)
                    at = Pulled(at);
                instance.setVolume(Volume);
                instance.set3DAttributes(RuntimeUtils.To3DAttributes(at));
                instance.start();
                instance.release();
                Thunders++;
            }
            catch (Exception e)
            {
                _noThunder = true;
                Plugin.Write.LogWarning("no thunder: " + e.Message);
            }
        }

        // Without a distance range the source comes in toward a camera, as the wind does.
        private static Vector3 Pulled(Vector3 at)
        {
            foreach (var camera in ModCameras.All)
            {
                if (!camera.IsValid) continue;
                var eye = camera.Camera.transform.position;
                return eye + (at - eye).normalized * Mathf.Min(Vector3.Distance(at, eye), PulledDistance);
            }
            return at;
        }
    }
}
