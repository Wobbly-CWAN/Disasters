using System;
using UnityEngine;
using UnityEngine.Rendering;
using ModdingToolkit;
#if NET6_0_OR_GREATER
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#endif

namespace Disasters
{
    /// <summary>One particle system whose puffs we place ourselves every frame, so it can be shown at any age.</summary>
    internal sealed class Puffs
    {
        private readonly ParticleSystem _system;
        private readonly ParticleSystem.Particle[] _particles;
        private readonly PuffLook _look;
        /// <summary>A mesh puff's own width; particle size multiplies it.</summary>
        private readonly float _unit = 1f;
        private int _count;
#if NET6_0_OR_GREATER
        // The game's own array, kept: ours would be copied whole into a new one every frame.
        private Il2CppStructArray<ParticleSystem.Particle> _kept;
#endif

        internal int Shown { get; private set; }
        internal ParticleSystem System => _system;

        internal Puffs(Transform holder, string name, PuffLook look, int most)
        {
            _look = look;
            _particles = new ParticleSystem.Particle[most];
            var o = new GameObject("Disasters " + name);
            o.transform.SetParent(holder, false);
            _system = o.AddComponent<ParticleSystem>();
            var main = _system.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = most;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.simulationSpeed = 0f;
            var emission = _system.emission;
            emission.enabled = false;
            var renderer = o.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = look.Material;
            renderer.renderMode = look.Mode;
            renderer.maxParticleSize = 10f;   // the default shrinks a puff that fills the view
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            // Drawn along its way, twice as long as wide (Unity's own default) and longer the faster it goes.
            if (look.Mode == ParticleSystemRenderMode.Stretch) Set(renderer, "velocityScale", (float)DustField.StretchBySpeed);
            if (look.Mode == ParticleSystemRenderMode.Mesh && look.Mesh)
            {
                renderer.mesh = look.Mesh;
                var size = look.Mesh.bounds.size;
                _unit = Mathf.Max(0.01f, Mathf.Max(size.x, Mathf.Max(size.y, size.z)));
            }
            if (look.Sheet)
            {
                // Game Pass strips these setters, which the game itself never calls; there the sheet stays off.
                object sheet = _system.textureSheetAnimation;
                Set(sheet, "numTilesX", look.TilesX);
                Set(sheet, "numTilesY", look.TilesY);
                Set(sheet, "enabled", true);
            }
            _system.Play();
        }

        internal static void Set(object module, string property, object value)
        {
            var found = module.GetType().GetProperty(property);
            if (found != null && found.CanWrite) found.SetValue(module, value, null);
            else Plugin.Write.LogWarning($"puffs: '{property}' can't be set on this build");
        }

        /// <param name="clear">It shrinks away close to a camera, or one bit fills the picture.</param>
        internal void Add(Vector3 position, double size, double alpha, Color colour, double turn, bool clear = false, Vector3 velocity = default)
        {
            if (clear)
                foreach (var camera in ModCameras.All)
                    if (camera.IsValid) size *= LifeCurve.S(8, 25, Vector3.Distance(position, camera.Camera.transform.position));
            // None of it shows in a room. A stretched one reaches half its length from its middle: its size, and its speed's share.
            bool stretch = _look.Mode == ParticleSystemRenderMode.Stretch;
            float fit = Rooms.Fit(position, (float)(stretch ? size + DustField.StretchBySpeed / 2 * velocity.magnitude : size / 2));
            size *= fit;
            if (stretch) velocity *= fit;
            if (alpha <= 0.004 || size <= 0 || _count >= _particles.Length) return;
            if (_look.Cutout) { size *= alpha; alpha = 1; }
            colour.a = (float)alpha;
            var p = _particles[_count];
#if NET6_0_OR_GREATER
            // The fields themselves: each setter would be a call into the game, and this is all these do.
            float big = (float)size / _unit;
            p.m_Position = position;
            p.m_Velocity = velocity;
            p.m_StartSize = new Vector3 { x = big, y = big, z = big };
            p.m_StartColor = new Color32 { r = Byte(colour.r), g = Byte(colour.g), b = Byte(colour.b), a = Byte(colour.a) };
            p.m_Rotation = new Vector3 { z = (float)turn * Mathf.Deg2Rad };
            p.m_Flags |= (uint)ParticleSystem.Particle.Flags.Rotation3D;
            p.m_StartLifetime = 1000f;
            p.m_Lifetime = 1000f;
#else
            p.position = position;
            p.velocity = velocity;   // for its direction only: nothing here moves by itself
            p.startSize = (float)size / _unit;
            p.startColor = colour;
            p.rotation3D = new Vector3(0f, 0f, (float)turn);
            p.startLifetime = 1000f;
            p.remainingLifetime = 1000f;
#endif
            _particles[_count++] = p;
        }

#if NET6_0_OR_GREATER
        // As Unity makes a Color32 of a Color, without asking it.
        private static byte Byte(float share) => (byte)Math.Round(Math.Max(0f, Math.Min(1f, share)) * 255f);
#endif

        internal void Flush()
        {
#if NET6_0_OR_GREATER
            if (_kept == null) _kept = new Il2CppStructArray<ParticleSystem.Particle>(_particles.Length);
            _particles.AsSpan(0, _count).CopyTo(_kept.AsSpan());
            _system.SetParticles(_kept, _count);
#else
            _system.SetParticles(_particles, _count);
#endif
            Shown = _count;
            _count = 0;
        }

        internal void Hide()
        {
            _count = 0;
            if (_system) Flush();
        }
    }

    /// <summary>The colours of one tornado's sky.</summary>
    internal static class SkyColours
    {
        private static readonly Color Pale = new Color(0.72f, 0.74f, 0.77f), Dark = new Color(0.28f, 0.29f, 0.33f);
        // What night, and a storm by day, leave of a dust colour.
        private static readonly Color DustNight = new Color(0.46f, 0.50f, 0.72f), DustStorm = new Color(0.74f, 0.78f, 0.84f);
        private static readonly Color Bits = new Color(0.16f, 0.13f, 0.10f);
        // The puffs are unlit, so their night colour is ours to give.
        private static readonly Color NightCloud = new Color(0.50f, 0.52f, 0.72f);

        /// <summary>0 by day to 1 at night, blended over dusk and dawn. 0 is 6:00, 90 noon, 270 midnight.</summary>
        internal static float NightShare()
        {
            float t = ModTime.TimeOfDay;
            if (t < 90) t += 360;
            return (float)(LifeCurve.S(165, 195, t) * (1 - LifeCurve.S(345, 375, t)));
        }

        /// <summary>The cloud's colour as it gathers, pale to dark; darker for a supertornado and at night.</summary>
        internal static Color Cloud(double cover, bool super)
        {
            var c = Color.Lerp(Pale, Dark, (float)cover) * (super ? 0.7f : 1f) * Color.Lerp(Color.white, NightCloud, NightShare());
            c.a = 1f;
            return c;
        }

        /// <summary>Dust or spray by day, from what is under it.</summary>
        internal static Color Of(DustGround ground)
        {
            DustField.Colour(ground, out var r, out var g, out var b);
            return new Color((float)r, (float)g, (float)b);
        }

        /// <summary>The light on it now: the puffs are unlit, so it is multiplied in.</summary>
        /// <param name="dark">0 to 1: how far the storm has darkened the sky.</param>
        internal static Color DustLight(float dark)
        {
            float night = NightShare();
            return Color.Lerp(Color.white, DustNight, night) * Color.Lerp(Color.white, DustStorm, dark * (1 - 0.6f * night));
        }

        internal static Color Debris => Bits;
    }

    /// <summary>The cloud the funnel hangs from: it hides the funnel's top, so nothing ends in clear air.</summary>
    internal sealed class CloudCap
    {
        private readonly Puffs _puffs;
        private readonly bool _super;

        internal Puffs Puffs => _puffs;

        internal CloudCap(Transform holder, PuffLook look, SkyPlan plan, bool super)
        {
            _super = super;
            _puffs = new Puffs(holder, "cloud", look, plan.Clouds);
        }

        internal void Apply(SkyPlan plan, Vortex vortex, double? stopAge, float fade)
        {
            var colour = SkyColours.Cloud(vortex.Life.Cloud, _super);
            float ground = vortex.Foot.y;
            for (int i = 0; i < plan.Clouds; i++)
            {
                var s = plan.Cloud(i, vortex.Age, stopAge);
                var shaded = colour * (float)s.Shade;
                _puffs.Add(new Vector3((float)s.X, ground + (float)s.Y, (float)s.Z), s.Size, s.Alpha * fade, shaded, s.Turn);
            }
            _puffs.Flush();
        }
    }

    /// <summary>The dust at the foot and the dark bits rising with the spin.</summary>
    internal sealed class DustRing
    {
        private readonly Puffs _dust, _debris;
        private Vector3 _ground;
        // Over the sea's water: how far the waves hold it off the funnel's foot.
        private float _swell;
        private bool _settled, _coloured;
        private Color _colour;
        private float _nextLook;
        private DustGround _under;

        internal Puffs Dust => _dust;
        internal Puffs Debris => _debris;

        internal DustRing(Transform holder, PuffLook dustLook, PuffLook debrisLook, SkyPlan plan)
        {
            _dust = new Puffs(holder, "dust", dustLook, plan.Dusts);
            _debris = new Puffs(holder, "debris", debrisLook, plan.Debris);
        }

        internal void Apply(SkyPlan plan, Vortex vortex, double? stopAge, float fade)
        {
            // Once it has broken away, what is left settles where it was, not under the funnel.
            bool feeding = vortex.Age < FlyingPlan.BreakAge(vortex.Entry.Plan) && !stopAge.HasValue;
            if (feeding || !_settled)
            {
                _ground = vortex.Foot;
                if (Time.time >= _nextLook)
                {
                    _nextLook = Time.time + 0.5f;
                    if (Ground.Surface(_ground.x, _ground.z, _ground.y + 4, out _, out var under)) _under = under;
                }
                _settled = !feeding;
                float over = Weather.ModSea.Depth(_ground.x, _ground.z) > 0.1 ? (float)Weather.ModSea.Surface(_ground.x, _ground.z) - _ground.y : 0f;
                _swell = Mathf.MoveTowards(_swell, over, 6f * Time.deltaTime);
            }
            float floor = _ground.y + _swell;
            // Eased, or it would blink at every kerb.
            var wanted = SkyColours.Of(_under);
            _colour = _coloured ? Color.Lerp(_colour, wanted, 1.5f * Time.deltaTime) : wanted;
            _coloured = true;
            float dark = 0;
            foreach (var view in NearView.Views.Values) dark = Mathf.Max(dark, view.Dark);
            var colour = _colour * SkyColours.DustLight(dark);
            for (int i = 0; i < plan.Dusts; i++)
            {
                var s = plan.Dust(i, vortex.Age, stopAge);
                _dust.Add(new Vector3((float)s.X, floor + (float)s.Y, (float)s.Z), s.Size, s.Alpha * fade,
                          colour * (float)s.Shade, s.Turn);
            }
            _dust.Flush();
            for (int i = 0; i < plan.Debris; i++)
            {
                var s = plan.Bit(i, vortex.Age, stopAge);
                _debris.Add(new Vector3((float)s.X, floor + (float)s.Y, (float)s.Z), s.Size * fade, s.Alpha,
                            SkyColours.Debris, s.Turn, true);
            }
            _debris.Flush();
        }
    }

    /// <summary>Lightning inside a tornado: a light, no damage.</summary>
    internal sealed class CloudFlash
    {
        private readonly Light _light;

        private readonly bool _nightOnly;

        internal CloudFlash(Transform holder, bool nightOnly)
        {
            _nightOnly = nightOnly;
            var o = new GameObject("Disasters flash");
            o.transform.SetParent(holder, false);
            _light = o.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.color = new Color(0.8f, 0.85f, 1f);
            _light.intensity = 4f;
            _light.shadows = LightShadows.None;
            _light.enabled = false;
        }

        internal void Apply(SkyPlan plan, Vortex vortex, double? stopAge)
        {
            bool on = plan.Flash(vortex.Age, out var at, stopAge) && !(_nightOnly && ModTime.IsDay);
            _light.enabled = on;
            if (!on) return;
            _light.range = (float)at.Size;
            _light.transform.position = new Vector3((float)at.X, vortex.Foot.y + (float)at.Y, (float)at.Z);
        }

        internal void Hide() => _light.enabled = false;
    }
}
