using System;
using System.Collections.Generic;
using System.Diagnostics;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
#if NET6_0_OR_GREATER
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#endif

namespace Disasters.Weather
{
    /// <summary>The spray on screen: one particle system of our own that we fill ourselves every frame.</summary>
    internal static class WaveSpray
    {
        private const int PictureSize = 64;
        /// <summary>A boat this far from every camera throws nothing.</summary>
        private const float FarBoat = 300f;

        private static readonly SprayField Field = new SprayField(17);
        private static readonly ParticleSystem.Particle[] Particles = new ParticleSystem.Particle[SprayField.Most];
        private static readonly List<ModCamera> Watching = new List<ModCamera>();
        // By watching camera, read once a frame: where its eye is and its fog.
        private static readonly V3[] Eyes = new V3[SprayField.Cameras];
        private static readonly WaveFog[] Fogs = new WaveFog[SprayField.Cameras];
        private static readonly FrontEdge[] Edges = new FrontEdge[SprayField.Cameras];
#if NET6_0_OR_GREATER
        // The game's own array, kept: ours would be copied whole into a new one every frame.
        private static Il2CppStructArray<ParticleSystem.Particle> _kept;
#endif
        // By boat: its five hull points.
        private static readonly Dictionary<int, HullPoint[]> Hulls = new Dictionary<int, HullPoint[]>();
        private static readonly Func<double, double, double> Height = (x, z) => WaveField.Height(x, z, Sea.PictureTime);
        private static readonly Func<double, double, double> Level = (x, z) => Sea.LevelAt(x, z, Sea.PictureTime);
        private static readonly Func<double, double, double> Ground = (x, z) => Sea.Ground(x, z);
        private static readonly Func<double, double, double> Pace = FrontPace;
        private static ParticleSystem _system;
        private static Material _material;
        private static Texture2D _picture;
        private static bool _failed, _saidNoShader;

        /// <summary>For the self-test: puffs shown now, and the main thread's time.</summary>
        internal static int Shown { get; private set; }
        internal static int Thrown { get; private set; }
        internal static int MostShown { get; private set; }
        internal static double Ms { get; private set; }
        internal static double MostMs { get; private set; }
        internal static int Frames { get; private set; }
        internal static int Watched => Watching.Count;

        internal static void ResetTimes()
        {
            Ms = MostMs = 0;
            Frames = MostShown = Thrown = 0;
        }

        /// <summary>Every frame. A fault stops the spray, not the waves.</summary>
        internal static void Tick(float seconds)
        {
            if (_failed) return;
            try
            {
                // A surge's front throws spray however low the sea's own waves are.
                if (!Sea.Waves || !WaveView.Ready || Tuning.WaveSpray <= 0 || !Sea.SurgeLive && SprayField.Share(Sea.Height, Tuning.WaveSpray) <= 0)
                {
                    Hide();
                    return;
                }
                long from = Stopwatch.GetTimestamp();
                if (!Show(seconds)) return;
                double ms = (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency;
                Ms += ms;
                MostMs = Math.Max(MostMs, ms);
                Frames++;
            }
            catch (Exception e)
            {
                _failed = true;
                WeatherModule.Write.LogError($"waves: the spray stopped after an error: {e}");
                try { Hide(); }
                catch (Exception) { }
            }
        }

        private static bool Show(float seconds)
        {
            if (!_system && !Make()) return false;
            Watching.Clear();
            foreach (var camera in ModCameras.All)
                if (camera.IsValid && !camera.InAmbientTrigger && !(camera.Camera && Sea.IsDry(camera.Camera.transform.position))
                    && Watching.Count < SprayField.Cameras) Watching.Add(camera);
            if (Watching.Count == 0)
            {
                Hide();
                return false;
            }
            double sea = Sea.Height, setting = Tuning.WaveSpray;
            Field.Move(seconds);
            for (int i = 0; i < Watching.Count; i++)
            {
                var view = Watching[i].Camera.transform;
                var eye = view.position;
                Field.Crests(i, sea, Height, Level, eye.x, eye.z, view.eulerAngles.y * Mathf.Deg2Rad, seconds, setting);
            }
            Hits(sea, setting * Tuning.WaveBoatSpray);
            Front();
            Fill();
            return true;
        }

        private static void Front()
        {
            var surge = Sea.Surging;
            if (surge == null || !(surge.Left >= 0.5)) return;
            for (int i = 0; i < Watching.Count; i++)
            {
                var eye = Watching[i].Camera.transform.position;
                Eyes[i] = new V3(eye.x, eye.y, eye.z);
                Edges[i] = WaveView.EdgeOf(Watching[i].Camera);
            }
            Field.Front(Edges, Eyes, Watching.Count, Pace, Ground);
        }

        private static double FrontPace(double x, double z)
        {
            var surge = Sea.Surging;
            return surge != null && surge.Surge.Front(x, z, surge.At(Sea.PictureTime), out _, out _, out double pace, out _, out _) ? pace : 0;
        }

        // The four corners of each held boat at its waterline, and the bow.
        private static void Hits(double sea, double setting)
        {
            var shape = WaveField.Shape;
            double t = Sea.PictureTime, now = Time.timeAsDouble;
            foreach (var boat in WaveBoats.All)
            {
                if (!boat.Vehicle || !boat.Body || !boat.Handed) continue;
                var at = boat.Body.position;
                bool near = false;
                foreach (var camera in Watching)
                    near |= (camera.Camera.transform.position - at).sqrMagnitude < FarBoat * FarBoat;
                if (!near || !WaveBoats.Waterline(boat, out double line)) continue;
                if (!Hulls.TryGetValue(boat.Id, out var points)) Hulls[boat.Id] = points = new HullPoint[5];
                var turn = boat.Body.rotation;
                double half = boat.Beam / 2, length = boat.Length / 2;
                for (int i = 0; i < points.Length; i++)
                {
                    double side = i == 4 ? 0 : (i < 2 ? -half : half), along = boat.MidZ + (i == 4 || i % 2 == 1 ? length : -length);
                    var p = at + turn * new Vector3((float)side, (float)line, (float)along);
                    if (Sea.IsDry(p)) continue;
                    Sea.At(p.x, p.z, t, null, out var water);
                    var speed = boat.Body.GetPointVelocity(p);
                    // The water rises, and the point moves along its slope.
                    double closing = water.Uy + speed.x * water.Gx + speed.z * water.Gz - speed.y;
                    int count = SprayField.Hit(ref points[i], Sea.Level + water.Y > p.y, closing, now, sea, setting);
                    if (count == 0) continue;
                    var at3 = new V3(p.x, Sea.Level + water.Y, p.z);
                    if (i == 4)
                    {
                        // The bow's goes to both sides, not up in front of the camera.
                        Vector3 one = turn * new Vector3(0.9f, 0f, 0.45f), other = turn * new Vector3(-0.9f, 0f, 0.45f);
                        Field.Burst(at3, one.x, one.z, count - count / 2, closing, boat.Beam);
                        Field.Burst(at3, other.x, other.z, count / 2, closing, boat.Beam);
                    }
                    else
                    {
                        var outward = turn * new Vector3((float)side, 0f, 0f);
                        Field.Burst(at3, outward.x, outward.z, count, closing, boat.Beam);
                    }
                    Thrown += count;
                }
            }
        }

        private static void Fill()
        {
            float dim = (float)(1 - 0.75 * Daylight.NightShare());
            int count = 0;
            var tile = WaveView.Tile;
            for (int i = 0; i < Watching.Count; i++)
            {
                var eye = Watching[i].Camera.transform.position;
                Eyes[i] = new V3(eye.x, eye.y, eye.z);
                Fogs[i] = WaveView.FogOf(Watching[i].Camera);
            }
            foreach (var puff in Field.Puffs)
            {
                if (!puff.Alive) continue;
                var at = new Vector3 { x = (float)puff.Place.X, y = (float)puff.Place.Y, z = (float)puff.Place.Z };
                var place = new V3(at.x, at.y, at.z);
                int nearest = SprayField.Nearest(Eyes, Watching.Count, place, out double away);
                SprayField.Look(puff, away, out double size, out double alpha);
                alpha *= Fogs[nearest].Factor(away);
                if (alpha <= 0.004) continue;
                // Nothing moves by it (the system stands still): it only turns the strip.
                var across = SprayField.Across(puff.Velocity, place - Eyes[nearest]);
                Put(ref Particles[count++], at, across, (float)size,
                    new Color32 { r = Byte(0.86f * dim), g = Byte(0.91f * dim), b = Byte(0.94f * dim), a = Byte((float)alpha) });
            }
            if (tile) _material.renderQueue = tile.sharedMaterial.renderQueue + 11;
            Hand(count);
            Shown = count;
            MostShown = Math.Max(MostShown, count);
        }

        // As Unity makes a Color32 of a Color, without asking it.
        private static byte Byte(float share) => (byte)Math.Round(Math.Max(0f, Math.Min(1f, share)) * 255f);

        private static void Put(ref ParticleSystem.Particle p, Vector3 at, V3 across, float size, Color32 colour)
        {
            var velocity = new Vector3 { x = (float)across.X, y = (float)across.Y, z = (float)across.Z };
#if NET6_0_OR_GREATER
            // The fields themselves: each setter would be a call into the game, and this is all these do.
            p.m_Position = at;
            p.m_Velocity = velocity;
            p.m_StartSize = new Vector3 { x = size, y = size, z = size };
            p.m_StartColor = colour;
            p.m_StartLifetime = 1000f;
            p.m_Lifetime = 1000f;
#else
            p.position = at;
            p.velocity = velocity;
            p.startSize = size;
            p.startColor = colour;
            p.startLifetime = 1000f;
            p.remainingLifetime = 1000f;
#endif
        }

        private static void Hand(int count)
        {
#if NET6_0_OR_GREATER
            if (_kept == null) _kept = new Il2CppStructArray<ParticleSystem.Particle>(SprayField.Most);
            Particles.AsSpan(0, count).CopyTo(_kept.AsSpan());
            _system.SetParticles(_kept, count);
#else
            _system.SetParticles(Particles, count);
#endif
        }

        private static bool Make()
        {
            var shader = Shader.Find("Sprites/Default");
            if (!shader)
            {
                if (!_saidNoShader) WeatherModule.Write.LogWarning("waves: no spray, the shader is missing");
                _saidNoShader = true;
                return false;
            }
            if (!_picture)
            {
                _picture = new Texture2D(PictureSize, PictureSize, TextureFormat.RGBA32, true)
                { hideFlags = HideFlags.DontUnloadUnusedAsset, wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color32[PictureSize * PictureSize];
                for (int y = 0; y < PictureSize; y++)
                    for (int x = 0; x < PictureSize; x++)
                    {
                        float dx = (x + 0.5f) / PictureSize * 2 - 1, dy = (y + 0.5f) / PictureSize * 2 - 1,
                              k = Mathf.Max(0f, 1 - dx * dx - dy * dy);
                        pixels[y * PictureSize + x] = new Color32(255, 255, 255, (byte)(255 * k * k + 0.5f));
                    }
                _picture.SetPixels32(pixels);
                _picture.Apply(true, true);
            }
            if (!_material) _material = new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset, mainTexture = _picture };
            var holder = new GameObject("Disasters spray");
            _system = holder.AddComponent<ParticleSystem>();
            var main = _system.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = SprayField.Most;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.simulationSpeed = 0f;
            var emission = _system.emission;
            emission.enabled = false;
            var renderer = holder.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _material;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.maxParticleSize = 10f;   // the default shrinks a puff that fills the view
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            Set(renderer, "lengthScale", 1f);
            Set(renderer, "velocityScale", 0.19f);
            _system.Play();
            return true;
        }

        // Game Pass strips setters the game itself never calls.
        private static void Set(object target, string property, float value)
        {
            var found = target.GetType().GetProperty(property);
            if (found != null && found.CanWrite) found.SetValue(target, value, null);
            else WeatherModule.Write.LogWarning($"waves: the spray's '{property}' can't be set on this build");
        }

        private static void Hide()
        {
            if (Field.Total > 0) Field.Clear();
            Hulls.Clear();
            if (_system && Shown > 0) Hand(0);
            Shown = 0;
        }

        /// <summary>Everything gone. Safe to call twice.</summary>
        internal static void End()
        {
            Field.Clear();
            Hulls.Clear();
            Watching.Clear();
            if (_system) Object.Destroy(_system.gameObject);
            if (_material) Object.Destroy(_material);
            if (_picture) Object.Destroy(_picture);
            _system = null;
#if NET6_0_OR_GREATER
            _kept = null;
#endif
            _material = null;
            _picture = null;
            _failed = false;
            Shown = 0;
        }
    }
}
