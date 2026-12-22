using System;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;

namespace Disasters
{
    /// <summary>A tornado's wind: one looping 3D sound at its foot, and for a supertornado a second, lower one as a rumble.
    /// FMOD has a listener per camera, so split-screen hears it from whoever is nearest.</summary>
    internal sealed class TornadoSound
    {
        // The game's storm cyclone event is left out: measured next to the listener it adds almost nothing to the mix, a
        // ninth of what the thermal wind does.
        private static readonly string[] Events =
        {
            "event:/Objects/WeatherJob/Objects_WeatherJob_Thermal_Wind",
            "event:/Objects/WeatherStation/Objects_Weather_Storm_Plane_Interior_DoorWind",
        };

        private const float RumblePitch = 0.45f, RumbleVolume = 0.7f, SuperPitch = 0.7f, SuperMaxDistance = 600f;

        /// <summary>The event in use: the first that exists, is 3D and isn't a one-shot. Null until one is found.</summary>
        internal static string Event { get; private set; }
        private static bool _reported;

        /// <summary>For the self-test: silences the wind to hear the rest of the mix.</summary>
        internal static bool Muted;

        private readonly bool _super;
        internal EventInstance Wind;
        internal EventInstance Rumble;

        internal TornadoSound(TornadoPlan plan)
        {
            _super = plan.Kind == TornadoKind.Super;
            if (!Pick()) return;
            Wind = Start();
            if (_super) Rumble = Start();
        }

        private static bool Pick()
        {
            if (Event != null) return true;
            foreach (var path in Events)
            {
                try
                {
                    var description = RuntimeManager.GetEventDescription(path);
                    if (!description.isValid()) continue;
                    description.is3D(out bool is3D);
                    description.isOneshot(out bool oneShot);
                    if (!is3D || oneShot) continue;
                    Event = path;
                    return true;
                }
                catch (Exception e)
                {
                    Plugin.Write.LogDebug($"wind event {path}: {e.Message}");
                }
            }
            if (!_reported) Plugin.Write.LogError("No wind sound: none of the game's wind events can be used.");
            _reported = true;
            return false;
        }

        private static EventInstance Start()
        {
            try
            {
                var instance = RuntimeManager.CreateInstance(Event);   // throws when the bank isn't loaded
                instance.setVolume(0f);
                instance.start();
                return instance;
            }
            catch (Exception e)
            {
                Plugin.Write.LogError($"No wind sound: {e.Message}");
                return default;
            }
        }

        internal void Update(Vector3 foot, LifeState life, float volume)
        {
            float h = (float)life.Height;
            var position = foot + Vector3.up * (0.3f * h);
            float strength = Mathf.Clamp01((float)LifeCurve.Strength(life));
            float max = _super ? SuperMaxDistance : Mathf.Clamp(80f + 6f * h, 120f, 400f);
            float level = Muted ? 0f : (float)life.Wind * volume;
            Set(Wind, position, level, _super ? SuperPitch : Mathf.Lerp(1.15f, 0.85f, strength), 0.4f * h, max);
            if (_super) Set(Rumble, position, level * RumbleVolume, RumblePitch, 0.4f * h, max);
        }

        private static void Set(EventInstance instance, Vector3 position, float volume, float pitch, float min, float max)
        {
            if (!instance.isValid()) return;
            instance.set3DAttributes(RuntimeUtils.To3DAttributes(position));
            instance.setProperty(EVENT_PROPERTY.MINIMUM_DISTANCE, min);
            instance.setProperty(EVENT_PROPERTY.MAXIMUM_DISTANCE, max);
            instance.setVolume(volume);
            instance.setPitch(pitch);
        }

        internal void Stop()
        {
            Stop(ref Wind);
            Stop(ref Rumble);
        }

        private static void Stop(ref EventInstance instance)
        {
            if (!instance.isValid()) return;
            // An ending has already faded it to nothing: the event's own release tail would only keep a silent sound alive.
            instance.getVolume(out float volume);
            instance.stop(volume < 0.001f ? FMOD.Studio.STOP_MODE.IMMEDIATE : FMOD.Studio.STOP_MODE.ALLOWFADEOUT);
            instance.release();
            instance = default;
        }
    }
}
