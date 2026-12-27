using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Weather
{
    /// <summary>The waves: how high they are, the boats on them and the picture. A fault here stops the waves only.</summary>
    internal static partial class Sea
    {
        private const double WeatherEvery = 0.5;

        private static readonly SeaStrength Rough = new SeaStrength();
        private static readonly SeaColour Colour = new SeaColour();
        private static bool _live, _failed, _noRain;
        private static double _weatherAt, _weather;

        // The sea's two clocks; nobody else reads the time for it.
        internal static double PictureTime => Time.time;
        internal static double StepTime => Time.fixedTime;

        /// <summary>Where a raised sea leaves the world dry, as under the ground; null for nowhere.</summary>
        internal static Func<Vector3, bool> Dry;
        /// <summary>0 to 1, how much of a swimmer's lift is left; null for all of it.</summary>
        internal static Func<PlayerCharacter, double> Swim;
        /// <summary>A current that carries swimmers besides the waves' water; null for none.</summary>
        internal static ModSea.Current Drift;

        internal static V3 DriftAt(double x, double z)
        {
            if (Drift == null) return default;
            Drift(x, z, out double vx, out double vz);
            return new V3(vx, 0, vz);
        }

        internal static bool IsDry(Vector3 at) => Dry != null && Dry(at);

        internal static double Height => Rough.Height;
        /// <summary>The waves, and with them who floats on them, stopped after an error.</summary>
        internal static bool Failed => _failed;
        internal static double Strength => Rough.Strength;
        /// <summary>How far the water has the storm's colour.</summary>
        internal static double Share => Colour.Share;
        /// <summary>We draw the sea this frame.</summary>
        internal static bool Drawn { get; private set; }
        /// <summary>High enough to hold boats and draw.</summary>
        internal static bool Waves { get; private set; }

        internal static bool Allowed => WeatherModule.ActiveHere && ModWorld.Kind == WorldKind.Island && OnlineGate.Allows(out _) && Tuning.Waves > 0;

        internal static void Bind()
        {
            SeaDepth.Load();
            ShoreMap.Want(Sea.Flat);
            if (SeaDepth.WayError != null) WeatherModule.Write.LogWarning("waves: no map of the streets, so their waves are as before: " + SeaDepth.WayError);
            if (SeaDepth.RoofError != null) WeatherModule.Write.LogWarning("waves: no map of the roofs, so houses hold nothing back: " + SeaDepth.RoofError);
            WaveBoats.Happened += StormSound.Hit;
            if (SeaDepth.Error != null) WeatherModule.Write.LogWarning("waves: no depth map, so they are as high by the shore: " + SeaDepth.Error);
            if (Tuning.WaveNow > 0) WeatherModule.Write.LogWarning($"waves: wavenow is {Tuning.WaveNow}, so the sea ignores the weather");
            ModWorld.Unloading += _ =>
            {
                End();
                RaisedSea.Lower();
                WaveView.Forget();
                _failed = false;
            };
        }

        /// <summary>For a storm asked for by someone; see <see cref="SeaStrength.Ask"/>.</summary>
        internal static void Ask(double? strength) => Rough.Ask(strength);

        /// <summary>See <see cref="SeaStrength.Settle"/>.</summary>
        internal static void Settle(bool ignoreWeather, double seconds) => Rough.Settle(ignoreWeather, seconds);

        internal static void Tick(float seconds)
        {
            if (_failed) { End(); return; }
            try
            {
                bool allowed = Allowed;
                if (!allowed && Rough.Height <= 0 && !Colour.Any && !SurgeLive) { End(); return; }
                if (allowed && Time.unscaledTimeAsDouble >= _weatherAt)
                {
                    _weatherAt = Time.unscaledTimeAsDouble + WeatherEvery;
                    _weather = Weather();
                }
                Rough.Tick(seconds, allowed, _weather, Tuning.WaveNow, Tuning.WaveTime, Tuning.Waves,
                           Tuning.WaveCalm, Tuning.WaveRain, Tuning.WaveStorm, Tuning.WaveDisaster);
                WaveField.Set(Rough.Height, Tuning.WaveLength);
                Colour.Tick(seconds, allowed, Rough.Height, SeaColour.Hold(RaisedSea.Up, Level), Tuning.WaveNow > 0, Rough.Hurried);
                if (!allowed && Rough.Height <= 0 && !Colour.Any && !SurgeLive) { End(); return; }
                _live = true;
                // A surge is drawn, and carries, whatever the waves' own height.
                Waves = SeaStrength.Up(Waves, Rough.Height, Rough.Goal) || SurgeLive;
                // The colour outlasts the waves, so the picture is drawn as long as either is there.
                bool look = Waves || Colour.Any;
                if (look) WaveView.Start(); else WaveView.Stop();
                Drawn = look && WaveView.Ready;
                // Its own try inside: a fault stops the spray only.
                long began = Stopwatch.GetTimestamp();
                WaveSpray.Tick(seconds);
                SeaCost.Add(SeaCost.Slot.WaveSpray, began);
                began = Stopwatch.GetTimestamp();
                StormSound.Tick(seconds);
                SeaCost.Add(SeaCost.Slot.StormSound, began);
            }
            catch (Exception e)
            {
                Fail(e);
                End();
            }
        }

        internal static void FixedTick()
        {
            if (_failed) { End(); return; }
            SurgeStep(Time.fixedDeltaTime);
            // A raised sea without waves still carries people.
            if (!_live && !RaisedSea.Up) return;
            try
            {
                if (Waves) ShoreMap.Want(ShoreLevel);
                long began = Stopwatch.GetTimestamp();
                if (Waves || WaveBoats.Righting) WaveBoats.Step(Waves);
                else if (WaveBoats.Count > 0) WaveBoats.ReleaseAll();
                SeaCost.Add(SeaCost.Slot.WaveBoats, began);
                began = Stopwatch.GetTimestamp();
                SeaPeople.Step(Waves || RaisedSea.Up);
                SeaCost.Add(SeaCost.Slot.SeaPeople, began);
                began = Stopwatch.GetTimestamp();
                SeaClimb.Step();
                SeaCost.Add(SeaCost.Slot.SeaClimb, began);
                began = Stopwatch.GetTimestamp();
                if (Waves) SeaThings.Step(); else SeaThings.ReleaseAll();
                SeaCost.Add(SeaCost.Slot.SeaThings, began);
                // After every float has dropped it.
                if (WaveBoats.Count == 0 && SeaThings.Count == 0) SeaWater.Drop();
            }
            catch (Exception e)
            {
                Fail(e);
                End();
            }
        }

        /// <summary>Also from inside the game's water step and the cameras, so it only notes it: the next tick takes everything
        /// down, and the waves stay off until the next world.</summary>
        internal static void Fail(Exception e)
        {
            if (_failed) return;
            _failed = true;
            SurgeDrop();
            WeatherModule.Write.LogError($"The waves stopped after an error: {e}");
        }

        /// <summary>The sea is flat again: who floated only because it was raised is let go.</summary>
        internal static void Lowered()
        {
            if (_live) return;
            Try(WaveBoats.ReleaseAll);
            Try(SeaPeople.End);
            Try(SeaClimb.End);
            Try(SeaThings.ReleaseAll);
            Try(SeaWater.Drop);
        }

        /// <summary>The waves and all on them as they were; the sea's level stays, it is <see cref="RaisedSea"/>'s. Safe to call
        /// twice.</summary>
        internal static void End()
        {
            if (!_live) return;
            SurgeDrop();
            _live = false;
            Waves = false;
            Try(WaveBoats.ReleaseAll);
            Try(SeaPeople.End);
            Try(SeaClimb.End);
            Try(SeaThings.ReleaseAll);
            Try(SeaWater.Drop);
            Try(WaveView.Stop);
            Try(WaveSpray.End);
            Try(StormSound.End);
            Rough.Reset();
            Colour.Reset();
            WaveField.Set(0, Tuning.WaveLength);
            _weather = _weatherAt = 0;
            Drawn = false;
        }

        private static void Try(Action step)
        {
            try { step(); }
            catch (Exception e) { WeatherModule.Write.LogError($"waves: not put back: {e}"); }
        }

        /// <summary>A sea tile, and no pond or pool above or below it.</summary>
        internal static bool IsSea(global::Water water) => water && Mathf.Abs(water.transform.position.y - (float)Level) <= 0.5f;

        private static double Weather()
        {
            var weather = GameSky.Find();
            var data = weather ? weather.GetCurrentWeatherData() : null;
            if (data == null || !data.data) return 0;
            int rain = 0;
            try { rain = Rain(data.data); }
            catch (MissingFieldException e)
            {
                if (!_noRain) WeatherModule.Write.LogWarning("waves: rain makes none on this game version: " + e.Message);
                _noRain = true;
            }
            return SeaStrength.FromWeather(data.data.bIsStorm, rain);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int Rain(WeatherDataScriptableObject data) => (int)data.rainState;

        /// <summary>The console's line.</summary>
        internal static string Line()
        {
            var weather = GameSky.Find();
            var data = weather ? weather.GetCurrentWeatherData() : null;
            var c = CultureInfo.InvariantCulture;
            return string.Format(c, "waves: strength {0:F2}, target {1:F2}, {2:F2} m, colour {12:F2}, weather {3}, {4} boats held, {9} at anchor, {10} people afloat, {11} things, {5} floats not on ours, job {6:F2} ms, {7} draws{8}",
                Rough.Strength, Rough.Target, Rough.Height, data != null && data.data ? data.data.title : "none",
                WaveBoats.Count, WaveBoats.NotOurs(), WaveView.MeanJobMs, WaveView.Draws, _failed ? ", stopped after an error" : "", WaveBoats.AtAnchor, SeaPeople.Count, SeaThings.Count, Share);
        }
    }
}
