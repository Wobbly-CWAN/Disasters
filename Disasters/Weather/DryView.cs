using System;
using ModdingToolkit;

namespace Disasters.Weather
{
    /// <summary>A camera whose eye is in a dry place under the raised sea sees no sea: not ours (<see cref="WaveView"/>), and
    /// not the game's tiles, which would be a flat sheet through the room. There while the sea is raised.</summary>
    internal static class DryView
    {
        private static ModCameraHook _before, _after;
        private static bool[] _was = new bool[0];
        private static bool _hid, _said;

        /// <summary>How many camera renders went without the tiles, for the self-test.</summary>
        internal static int Hidden { get; private set; }

        internal static void Start()
        {
            if (_before != null) return;
            _before = ModCameras.OnBeforeRender(WeatherModule.Mod, "disasters dry view", Before, 5);
            _after = ModCameras.OnAfterRender(WeatherModule.Mod, "disasters dry view", _ => Restore(), 5);
        }

        /// <summary>Safe to call twice.</summary>
        internal static void Stop()
        {
            Restore();
            _before?.Dispose();
            _after?.Dispose();
            _before = _after = null;
        }

        private static void Before(ModCamera camera)
        {
            try
            {
                Restore();
                if (!camera.Camera || !Sea.IsDry(camera.Camera.transform.position)) return;
                var renderers = RaisedSea.Renderers;
                if (_was.Length < renderers.Length) _was = new bool[renderers.Length];
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (!renderers[i]) continue;
                    _was[i] = renderers[i].forceRenderingOff;
                    renderers[i].forceRenderingOff = true;
                }
                _hid = true;
                Hidden++;
                if (!_said)
                {
                    _said = true;
                    WeatherModule.Write.LogInfo("waves: a camera in a dry place sees no sea");
                }
            }
            catch (Exception e) { Sea.Fail(e); }
        }

        // What each tile was is put back, not "shown": another mod may have hidden it.
        private static void Restore()
        {
            if (!_hid) return;
            _hid = false;
            var renderers = RaisedSea.Renderers;
            for (int i = 0; i < renderers.Length && i < _was.Length; i++)
                if (renderers[i]) renderers[i].forceRenderingOff = _was[i];
        }
    }
}
