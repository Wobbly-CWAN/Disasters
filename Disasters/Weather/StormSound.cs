using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using FMOD.Studio;
using FMODUnity;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Weather
{
    /// <summary>The storm's sound, all of it the game's own events. A fault here stops the sound only.</summary>
    internal static class StormSound
    {
        internal const string WindEvent = "event:/Ambience/Amb_2D_Weather_Storm",
                              SeaEvent = "event:/Objects/WeatherStation/Objects_2D_Weather_Storm_Sea",
                              CrestEvent = "event:/Objects/WeatherStation/Objects_Weather_Storm_Splash",
                              BoatEventPath = "event:/Impacts/Impacts_BoulderSplash";
        private const float Ease = 1.5f, Silent = 0.003f, NearEvery = 0.25f, CrestEvery = 0.1f, BoatEvery = 0.6f, BoatReach = 60f;
        private const int Cameras = 4, Places = 12;

        private sealed class Ear
        {
            internal double Wet;
            internal float NextNear;
            internal readonly Crests Crests = new Crests(Places);
        }

        private static readonly Ear[] Ears = new Ear[Cameras];
        private static readonly Dictionary<string, bool> Found = new Dictionary<string, bool>();
        private static readonly List<(Vector3 At, double Value, int Boat)> Knocks = new List<(Vector3, double, int)>();
        private static readonly Dictionary<int, float> Knocked = new Dictionary<int, float>();
        private static EventInstance _wind, _sea;
        private static float _nextCrest, _other;
        private static int _otherFrame = -10;
        private static bool _failed, _noIndoors;

        /// <summary>For the self-test: the loops' levels, what has been played, and whether each loop runs.</summary>
        internal static float Wind { get; private set; }
        internal static float Surf { get; private set; }
        internal static int Splashes { get; private set; }
        internal static int BoatSplashes { get; private set; }
        internal static bool WindRuns => _wind.isValid();
        internal static bool SurfRuns => _sea.isValid();
        internal static EventInstance WindLoop => _wind;
        internal static EventInstance SurfLoop => _sea;

        /// <summary>Another's wind, 0 to 1, told every frame it blows: ours gives way.</summary>
        internal static void OtherWind(float share)
        {
            _other = share;
            _otherFrame = Time.frameCount;
        }

        /// <summary>From the physics step: noted here, played in the next tick.</summary>
        internal static void Hit(WaveBoats.Boat boat, BoatEvent what, float value)
        {
            if (what != BoatEvent.Slam && what != BoatEvent.WhiteHit || !boat.Body || Knocks.Count >= 16) return;
            var at = boat.Points == null ? boat.Body.worldCenterOfMass
                : boat.Body.position + boat.Body.rotation * new Vector3((float)boat.Bow.X, (float)boat.Bow.Y, (float)boat.Bow.Z);
            Knocks.Add((at, value, boat.Id));
        }

        internal static void Tick(float seconds)
        {
            if (_failed) return;
            try { Mix(seconds); }
            catch (Exception e)
            {
                _failed = true;
                WeatherModule.Write.LogError($"The storm's sound stopped after an error: {e}");
                Silence();
            }
        }

        private static void Mix(float seconds)
        {
            double height = Sea.Height, loud = Tuning.WaveSound, wind = 0, surf = 0, windPitch = 1, surfPitch = 1;
            double other = StormMix.Other(_other, Time.frameCount - _otherFrame);
            bool crests = Time.unscaledTime >= _nextCrest;
            if (crests) _nextCrest = Time.unscaledTime + CrestEvery;
            var cameras = ModCameras.All;
            if (height >= 0.3 && loud > 0)
                for (int i = 0; i < cameras.Count; i++)
                {
                    var camera = cameras[i];
                    if (!camera.IsValid || !camera.Camera.isActiveAndEnabled) continue;
                    var eye = camera.Camera.transform.position;
                    var ear = Ears[camera.LocalPlayerId & (Cameras - 1)] ??= new Ear();
                    if (Time.unscaledTime >= ear.NextNear)
                    {
                        ear.NextNear = Time.unscaledTime + NearEvery;
                        ear.Wet = WetRound(eye);
                    }
                    bool inside = camera.InAmbientTrigger || Indoors(camera);
                    // Not down the tunnel, which lies under the sea and is dry. While the sea is raised it sounds as ever.
                    bool under = eye.y < Sea.Surface(eye.x, eye.z, Sea.PictureTime)
                                 && !(!RaisedSea.Up && (camera.InAmbientTrigger || SeaHoles.Under(eye.x, eye.y, eye.z)));
                    var loops = StormMix.Loops(height, StormMix.Near(ear.Wet, eye.y - Sea.LevelAt(eye.x, eye.z, Sea.PictureTime)), StormMix.Gust(Time.time), inside, under, other);
                    if (loops.Wind > wind) (wind, windPitch) = (loops.Wind, loops.Pitch);
                    if (loops.Sea > surf) (surf, surfPitch) = (loops.Sea, loops.Pitch);
                    if (crests && !under) Break(ear.Crests, eye, height, inside, loud);
                }
            Wind = Mathf.MoveTowards(Wind, (float)(wind * StormMix.WindVolume * StormMix.Loud(loud)), Ease * seconds);
            Surf = Mathf.MoveTowards(Surf, (float)(surf * StormMix.SeaVolume * StormMix.Loud(loud)), Ease * seconds);
            Loop(ref _wind, WindEvent, Wind, (float)windPitch);
            Loop(ref _sea, SeaEvent, Surf, (float)surfPitch);
            Knock(loud);
        }

        // The share of the camera's own place and two rings round it that are water.
        private static double WetRound(Vector3 eye)
        {
            int wet = Sea.Depth(eye.x, eye.z) > 0 ? 1 : 0;
            for (int i = 0; i < 16; i++)
            {
                double turn = i % 8 * Math.PI / 4, far = i < 8 ? 60 : 150;
                if (Sea.Depth(eye.x + far * Math.Cos(turn), eye.z + far * Math.Sin(turn)) > 0) wet++;
            }
            return wet / 17.0;
        }

        private static void Break(Crests crests, Vector3 eye, double height, bool inside, double loud)
        {
            for (int i = 0; i < Places; i++)
            {
                double turn = i % 6 * Math.PI / 3, far = i < 6 ? 15 : 40;
                double x = eye.x + far * Math.Cos(turn), z = eye.z + far * Math.Sin(turn);
                Sea.At(x, z, Sea.PictureTime, null, out var water);
                if (!crests.Step(i, water.White, Time.unscaledTime)) continue;
                var splash = StormMix.Splash(height, inside);
                if (Once(CrestEvent, new Vector3((float)x, (float)(Sea.Level + water.Y), (float)z), splash.Volume * loud, splash.Pitch))
                    Splashes++;
            }
        }

        private static void Knock(double loud)
        {
            var cameras = ModCameras.All;
            foreach (var (at, value, boat) in Knocks)
            {
                if (Knocked.TryGetValue(boat, out float last) && Time.unscaledTime - last < BoatEvery) continue;
                bool near = false;
                for (int i = 0; i < cameras.Count; i++)
                {
                    var camera = cameras[i];
                    near |= camera.IsValid && Vector3.Distance(camera.Camera.transform.position, at) <= BoatReach;
                }
                if (!near || !Once(BoatEventPath, at, StormMix.Knock(value) * loud, 1)) continue;
                Knocked[boat] = Time.unscaledTime;
                BoatSplashes++;
            }
            Knocks.Clear();
        }

        // A game without an event is without it.
        private static bool Usable(string path)
        {
            if (Found.TryGetValue(path, out bool found)) return found;
            string error = "not in the game";
            try { found = RuntimeManager.GetEventDescription(path).isValid(); }
            catch (Exception e) { error = e.Message; }
            if (!found) WeatherModule.Write.LogWarning($"storm sound: {path}: {error}");
            return Found[path] = found;
        }

        private static void Loop(ref EventInstance instance, string path, float volume, float pitch)
        {
            if (volume < Silent)
            {
                Stop(ref instance, FMOD.Studio.STOP_MODE.ALLOWFADEOUT);
                return;
            }
            if (!instance.isValid())
            {
                if (!Usable(path)) return;
                instance = RuntimeManager.CreateInstance(path);
                instance.setVolume(volume);
                instance.start();
            }
            instance.setVolume(volume);
            instance.setPitch(pitch);
        }

        private static bool Once(string path, Vector3 at, double volume, double pitch)
        {
            if (volume < Silent || !Usable(path)) return false;
            var instance = RuntimeManager.CreateInstance(path);
            instance.set3DAttributes(RuntimeUtils.To3DAttributes(at));
            instance.setVolume((float)volume);
            instance.setPitch((float)pitch);
            instance.start();
            instance.release();
            return true;
        }

        private static void Stop(ref EventInstance instance, FMOD.Studio.STOP_MODE how)
        {
            if (!instance.isValid()) return;
            instance.stop(how);
            instance.release();
            instance = default;
        }

        private static bool Indoors(ModCamera camera)
        {
            if (_noIndoors) return false;
            try { return GameIndoors(camera); }
            catch (Exception e)
            {
                _noIndoors = true;
                WeatherModule.Write.LogWarning("storm sound: indoors is only the game's ambient areas here: " + e.Message);
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool GameIndoors(ModCamera camera)
        {
            var game = ModInterop.As<GameplayCamera>(camera.GameCamera as Object);
            var indoors = game ? game.GetGameplayCameraIndoorOutdoor() : null;
            return indoors && indoors.IsIndoors();
        }

        private static void Silence()
        {
            Stop(ref _wind, FMOD.Studio.STOP_MODE.IMMEDIATE);
            Stop(ref _sea, FMOD.Studio.STOP_MODE.IMMEDIATE);
            Wind = Surf = 0;
            Knocks.Clear();
        }

        /// <summary>Everything stopped at once. Safe to call twice.</summary>
        internal static void End()
        {
            Silence();
            Knocked.Clear();
            Array.Clear(Ears, 0, Ears.Length);
            _failed = false;
        }
    }
}
