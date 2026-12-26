using System;
using FMOD.Studio;
using FMODUnity;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>A tornado's wind: two looping 3D sounds at its foot, gusts and a roar. The level is set here from the
    /// cameras' distances, and the events only give the direction. FMOD has a listener per camera, so split-screen hears
    /// it from whoever is nearest.</summary>
    internal sealed partial class TornadoSound
    {
        private const string GustsPath = "event:/Objects/WeatherJob/Objects_WeatherJob_Thermal_Wind",
                             RoarPath = "event:/Objects/WeatherStation/Objects_Weather_Storm_Cyclone",
                             SparePath = "event:/Objects/WeatherStation/Objects_Weather_Storm_Plane_Interior_DoorWind";

        private const float MinDistance = 30f, MaxDistance = 4000f, PulledDistance = 8f, Ease = 1.5f;
        // Don't raise these: louder clips.
        private const float GustsVolume = 0.4f, RoarVolume = 2f, GustsAlone = 0.7f, RoarAlone = 2.5f;
        private const float OtherTornado = 0.5f, FurtherTornado = 0.3f, Indoors = 0.6f, SplitScreen = 1.25f;
        // Low sound goes through walls.
        private const float RumbleIndoors = 0.8f, WideSpread = 120f;
        // Of OwnSounds.Loud.
        private const float RumbleLevel = 0.22f;

        /// <summary>The events in use, or null. The spare stands in for the roar when neither can be used.</summary>
        internal static string GustsEvent { get; private set; }
        internal static string RoarEvent { get; private set; }
        private static bool _picked;

        /// <summary>For the self-test: silences the wind to hear the rest of the mix.</summary>
        internal static bool Muted;

        private static float _loudest;
        private static int _loudestFrame = -1;
        /// <summary>The loudest tornado's gain this frame.</summary>
        internal static float Level => Time.frameCount - _loudestFrame <= 1 ? _loudest : 0f;

        private readonly bool _super;
        internal EventInstance Gusts;
        internal EventInstance Roar;
        /// <summary>The mod's own low loop under them.</summary>
        internal FMOD.Channel Rumble;
        private readonly int _take;
        private readonly float _tune;
        private float _rumble;
        /// <summary>0 to 1, how far it stands on water: the gusts hiss louder there.</summary>
        internal float Wet;
        /// <summary>This tornado's eased gain.</summary>
        internal float Own { get; private set; }
        /// <summary>The events' distance range couldn't be set, so the source is pulled in toward the camera.</summary>
        private bool _pull;
        private bool _started;
        /// <summary>The gusts' part of this tornado, eased between 0 and 1; below 0 before the first update.</summary>
        private float _hiss = -1f;
        private bool _noGusts;

        internal TornadoSound(TornadoPlan plan)
        {
            _super = plan.Kind == TornadoKind.Super;
            _take = (int)(plan.Seed & 1);
            _tune = (float)new Rng(plan.Seed ^ 0x2f0b4c47u).Range(0.93, 1.07) * (_super ? 0.85f : 1f);
            Pick();
            if (RoarEvent != null) Roar = Start(RoarEvent);
        }

        private static void Pick()
        {
            if (_picked) return;
            _picked = true;
            if (Usable(GustsPath)) GustsEvent = GustsPath;
            if (Usable(RoarPath)) RoarEvent = RoarPath;
            if (GustsEvent == null && RoarEvent == null && Usable(SparePath)) RoarEvent = SparePath;
            if (GustsEvent == null && RoarEvent == null) Plugin.Write.LogError("No wind sound: none of the game's wind events can be used.");
        }

        private static bool Usable(string path)
        {
            try
            {
                var description = RuntimeManager.GetEventDescription(path);
                if (!description.isValid()) return false;
                description.is3D(out bool is3D);
                description.isOneshot(out bool oneShot);
                return is3D && !oneShot;
            }
            catch (Exception e)
            {
                Plugin.Write.LogDebug($"wind event {path}: {e.Message}");
                return false;
            }
        }

        private EventInstance Start(string path)
        {
            try
            {
                var instance = RuntimeManager.CreateInstance(path);   // throws when the bank isn't loaded
                instance.setVolume(0f);
                if (instance.setProperty(EVENT_PROPERTY.MINIMUM_DISTANCE, MinDistance) != FMOD.RESULT.OK
                    || instance.setProperty(EVENT_PROPERTY.MAXIMUM_DISTANCE, MaxDistance) != FMOD.RESULT.OK)
                    _pull = true;
                instance.start();
                return instance;
            }
            catch (Exception e)
            {
                Plugin.Write.LogError($"No wind sound: {e.Message}");
                return default;
            }
        }

        internal void Update(Vector3 foot, LifeState life, int place, double gust)
        {
            float h = (float)life.Height;
            var position = foot + Vector3.up * (0.3f * h);
            float strength = Mathf.Clamp01((float)LifeCurve.Strength(life));

            double loudest = 0, rumble = 0;
            int listeners = 0;
            var nearest = Vector3.zero;
            float nearestDistance = 0f;
            var cameras = ModCameras.All;
            for (int i = 0; i < cameras.Count; i++)
            {
                var camera = cameras[i];
                if (!camera.IsValid || !camera.Camera.isActiveAndEnabled) continue;
                var eye = camera.Camera.transform.position;
                float d = new Vector2(eye.x - foot.x, eye.z - foot.z).magnitude;
                float others = place == 0 ? 1f : place < 3 ? OtherTornado : FurtherTornado;
                double g = Gain(d, h * life.Slim, life.Wind, _super) * others * (camera.InAmbientTrigger ? Indoors : 1f);
                rumble = Math.Max(rumble, RumbleGain(d, h * life.Slim, life.Wind, gust) * others * (camera.InAmbientTrigger ? RumbleIndoors : 1f));
                if (listeners++ == 0 || g > loudest)
                {
                    loudest = g;
                    nearest = eye;
                    nearestDistance = d;
                }
            }
            if (listeners > 0)
            {
                float target = Mathf.Min(1f, (float)loudest * (listeners > 1 ? SplitScreen : 1f));
                // Eased so that a camera cut doesn't click.
                Own = _started ? Mathf.MoveTowards(Own, target, Ease * Time.deltaTime) : target;
                _rumble = _started ? Mathf.MoveTowards(_rumble, (float)rumble, Ease * Time.deltaTime) : (float)rumble;
                _started = true;
                if (_pull) position = nearest + (position - nearest).normalized * Mathf.Min(nearestDistance, PulledDistance);
            }
            if (Time.frameCount != _loudestFrame) _loudest = 0f;
            _loudestFrame = Time.frameCount;
            _loudest = Mathf.Max(_loudest, Own);

            TwoVoices(place);
            float gusts = Roar.isValid() ? GustsVolume : GustsAlone;
            float roar = GustsEvent != null && !_noGusts ? RoarVolume : RoarAlone;
            float level = Muted ? 0f : Own * (float)(GustLevel(gust, nearestDistance) * Math.Min(1.4, Tuning.Sound));
            float far = (float)(FarPitch(nearestDistance, h) * GustPitch(gust));
            // With no camera the sounds stay where they were.
            bool move = listeners > 0 || !_pull;
            Set(Gusts, move, position, level * gusts * _hiss * (float)Hiss(nearestDistance, h) * (1f + 0.25f * Wet), (_super ? 0.6f : 0.8f) * far);
            // Three have one at most: more would only add mud.
            float own = Muted || place >= 3 ? 0f : RumbleLevel * (float)(Tuning.Rumble * Math.Min(1.4, Tuning.Sound));
            OwnSounds.Set(ref Rumble, OwnSounds.Rumble + _take, false, position, _rumble * own, _tune, WideSpread);
            Set(Roar, move, position, level * roar, (_super ? 0.7f : Mathf.Lerp(1.15f, 0.85f, strength)) * far);
        }

        // The gusts event has only two voices in the game, so the two first places get it. One that drops to the third
        // fades out and keeps its voice; from the fourth it is given up.
        private void TwoVoices(int place)
        {
            float target = place < 2 ? 1f : 0f;
            _hiss = _hiss < 0f ? target : Mathf.MoveTowards(_hiss, target, Ease * Time.deltaTime);
            if (place >= 3)
            {
                Stop(ref Gusts);
                _hiss = 0f;
            }
            else if (place < 2 && !Gusts.isValid() && !_noGusts && GustsEvent != null)
            {
                Gusts = Start(GustsEvent);
                _noGusts = !Gusts.isValid();
            }
        }

        private static void Set(EventInstance instance, bool move, Vector3 position, float volume, float pitch)
        {
            if (!instance.isValid()) return;
            if (move) instance.set3DAttributes(RuntimeUtils.To3DAttributes(position));
            instance.setVolume(volume);
            instance.setPitch(pitch);
        }

        internal void Stop()
        {
            Stop(ref Gusts);
            Stop(ref Roar);
            OwnSounds.Stop(ref Rumble);
        }

        private static void Stop(ref EventInstance instance)
        {
            if (!instance.isValid()) return;
            // An ending has already faded it to nothing. Otherwise the picture goes in this frame, so the sound does too.
            instance.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
            instance.release();
            instance = default;
        }
    }
}
