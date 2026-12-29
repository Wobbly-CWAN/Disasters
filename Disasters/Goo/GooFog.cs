using System;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>A bit of green fog round a leak (plan-goo-17 2). The game writes the fog anew for each camera, so ours is
    /// written only inside the camera hooks and put back after; nothing is ever left set.</summary>
    internal static class GooFog
    {
        internal static bool On = true;
        /// <summary>The share of green in the fog's colour and of its end lost, at the plant at full strength.</summary>
        internal static double Tint = FogRules.Tint, Thicken = FogRules.Thicken;

        private const int Order = 35, Cameras = 8;
        private const string Name = "disasters goo fog", Overhaul = "cwan.graphicsoverhaul";

        private static ModCameraHook _before, _after;
        private static float _weight, _endWas;
        private static Color _colourWas;
        private static bool _saved, _broken, _tintOnly, _looked;
        private static readonly float[] Kept = NewKept();

        // For the log and the self-test.
        internal static readonly float[] SeenWeight = new float[Cameras], SeenEnd = new float[Cameras], GameEnd = new float[Cameras];
        internal static readonly Color[] SeenColour = new Color[Cameras], GameColour = new Color[Cameras];
        /// <summary>The camera written last.</summary>
        internal static int Last { get; private set; }
        /// <summary>Frames we left the end under both the game's and 600 m: should be none.</summary>
        internal static int Under { get; private set; }
        internal static float Weight => _weight;
        internal static bool Hooked => _before != null || _after != null;

        private static float[] NewKept()
        {
            var kept = new float[Cameras];
            for (int i = 0; i < kept.Length; i++) kept[i] = -1f;
            return kept;
        }

        /// <summary>In Update, as a leak begins.</summary>
        internal static void Begin()
        {
            _broken = false;
            Under = 0;
            try
            {
                if (!_looked)
                {
                    _looked = true;
                    _tintOnly = OverhaulHere();
                    if (_tintOnly) Plugin.Write.LogInfo("goo fog: Graphics Overhaul is here, tint only");
                }
                if (_before != null) return;
                _before = ModCameras.OnBeforeRender(Plugin.Instance, Name, Before, Order);
                _after = ModCameras.OnAfterRender(Plugin.Instance, Name, After, Order);
            }
            catch (Exception e) { Stops(e); }
        }

        private static bool OverhaulHere()
        {
            try
            {
#if NET6_0_OR_GREATER
                return BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins.ContainsKey(Overhaul);
#else
                return BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey(Overhaul);
#endif
            }
            catch (Exception) { return false; }
        }

        /// <summary>In Update, every frame.</summary>
        internal static void Tick(float dt)
        {
            if (_before == null && _weight == 0f) return;
            try
            {
                double target = 0;
                var plan = GooEvent.Plan;
                if (plan != null && !_broken)
                {
                    double lying = GooCover.Rules != null ? GooCover.Lying
                        : GooEvent.Cleaning ? 1 - GooClean.Ledger.Progress : 1;
                    target = FogRules.Strength(GooEvent.Age, plan.Bursts[0].Time, GooEvent.StoppedAt, lying);
                }
                _weight = Mathf.MoveTowards(_weight, (float)target, 0.33f * dt);
                if (plan == null && _weight == 0f) Unhook();
            }
            catch (Exception e) { Stops(e); }
        }

        /// <summary>At once, outside rendering. Harmless twice.</summary>
        internal static void End()
        {
            _weight = 0f;
            Unhook();
        }

        private static void Unhook()
        {
            After(null);
            _before?.Dispose();
            _after?.Dispose();
            _before = _after = null;
            for (int i = 0; i < Cameras; i++) Kept[i] = -1f;
        }

        private static void Stops(Exception e)
        {
            if (!_broken) Plugin.Write.LogWarning("the goo's fog stops: " + e);
            _broken = true;
        }

        private static void Before(ModCamera camera)
        {
            if (_broken) return;
            try
            {
                if (_weight <= 0.001f || !On || !RenderSettings.fog || camera.InAmbientTrigger || !camera.IsValid) return;
                int id = camera.LocalPlayerId;
                if (id < 0 || id >= Cameras) return;
                var eye = camera.Camera.transform.position;
                float place = (float)FogRules.Place(CoverRules.Distance(eye.x, eye.z));
                Kept[id] = Kept[id] < 0f ? place : Mathf.MoveTowards(Kept[id], place, 0.5f * Time.deltaTime);
                float w = _weight * Kept[id];
                _colourWas = RenderSettings.fogColor;
                _endWas = RenderSettings.fogEndDistance;
                _saved = true;
                var colour = _colourWas;
                FogRules.Colour(colour.r, colour.g, colour.b, w, Tint, SkyColours.NightShare(), out colour.r, out colour.g, out colour.b);
                RenderSettings.fogColor = colour;
                float end = _endWas;
                if (RenderSettings.fogMode == FogMode.Linear)
                {
                    end = (float)FogRules.End(_endWas, w, Thicken, _tintOnly || Weather.ModSea.FogPushed || NearView.FogPushed);
                    RenderSettings.fogEndDistance = end;
                }
                SeenWeight[id] = w;
                SeenEnd[id] = end;
                SeenColour[id] = colour;
                GameEnd[id] = _endWas;
                GameColour[id] = _colourWas;
                Last = id;
                if (end < Mathf.Min(_endWas, 600f) - 0.5f) Under++;
            }
            catch (Exception e) { Stops(e); }
        }

        private static void After(ModCamera camera)
        {
            if (!_saved) return;
            _saved = false;
            RenderSettings.fogColor = _colourWas;
            RenderSettings.fogEndDistance = _endWas;
        }
    }
}
