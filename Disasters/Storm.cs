using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Disasters.Flood;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters
{
    internal enum StormState
    {
        None,
        /// <summary>The mod's own storm: the weather from before comes back when the event ends.</summary>
        Ours,
        /// <summary>It was storming already: nothing to restore.</summary>
        Borrowed,
        /// <summary>Something else holds the weather: this event runs without.</summary>
        Refused,
    }

    /// <summary>The storm a tornado comes with, always as rain. The world save never keeps any of it.</summary>
    internal static class Storm
    {
        private const double Margin = 30, VerifyAfter = 2;
        private const float HeldStrike = 1e9f, NextStrikeMin = 1f, NextStrikeMax = 15f;

        /// <summary>For the self-test: tornados start without touching the weather.</summary>
        internal static bool Off;

        internal static StormState State { get; private set; }

        private static WeatherSystem _weather;
        private static int _storm, _previous;
        private static float? _remaining;
        private static ulong? _stamp;
        private static double _checkAt;
        private static bool _checked, _failed;
        private static bool _blocked, _noBlock;
        /// <summary>The raining type from before, while ours is set.</summary>
        private static WeatherRainingType? _type;

        /// <summary>1.2's storms are snowstorms.</summary>
        internal static bool Snow => _weather && _weather.GetDefaultRainingType() == WeatherRainingType.Snow;

        internal static WeatherSystem Find() =>
            _weather ? _weather : _weather = Object.FindObjectOfType<WeatherSystem>();

        /// <summary>The weather now, for a log line.</summary>
        internal static string Now()
        {
            var weather = Find();
            return weather ? $"storm weather {weather.IsStorm()} ({State})" : "no weather";
        }

        /// <summary>Asked for, and waiting for the warning to get to the rain.</summary>
        internal static bool Pending { get; private set; }

        /// <summary>Called after a tornado has started.</summary>
        internal static void Request()
        {
            if (Off || State == StormState.Ours || State == StormState.Refused) return;
            // The game's storm brings the rain with it, so in a warning it comes a third of the way through.
            Pending = Engine.WarningLevel < Warning.RainFrom;
            if (Pending) return;
            try
            {
                var weather = Find();
                if (!weather) return;
                if (weather.IsStorm())
                {
                    State = StormState.Borrowed;
                    Rain(weather);
                    return;
                }
                State = StormState.None;
                var all = ModInterop.Items<WeatherData>(weather.GetAllWeatherData());
                int storm = -1, previous = -1;
                var current = weather.GetCurrentWeatherData();
                for (int i = 0; i < all.Count; i++)
                {
                    if (storm < 0 && all[i].data.bIsStorm) storm = i;
                    if (current != null && all[i].data == current.data) previous = i;
                }
                if (storm < 0 || previous < 0) { Warn($"no storm to set ({storm}) or no weather to go back to ({previous})"); return; }
                _storm = storm;
                _previous = previous;
                _remaining = Remaining(weather);
                var scene = Saved(weather);
                int? saved = scene != null ? scene.weatherIndex : (int?)null;
                if (!Set(weather, storm, (float)(Needed() + Margin))) return;
                // The game wrote the storm into the world save. Put back what was there, so a reload, a crash or leaving
                // in mid-event never brings the storm back.
                if (scene != null) scene.weatherIndex = saved.Value;
                _stamp = Stamp(weather);
                State = StormState.Ours;
                _checked = false;
                _checkAt = Engine.Clock.Now + VerifyAfter;
                Plugin.Write.LogInfo($"storm: weather {previous} -> {storm} ({(Snow ? "snow" : "rain")}), " +
                    $"{(_remaining.HasValue ? _remaining.Value.ToString("F0") : "?")} s were left");
                Rain(weather);
            }
            catch (Exception e)
            {
                Warn(e.ToString());
            }
        }

        /// <summary>Watches that the storm is still there, and keeps it long enough.</summary>
        internal static void Tick()
        {
            if (Pending)
            {
                // Stopped while waiting: no storm at all.
                if (!Wanted()) Pending = false;
                else if (Engine.WarningLevel >= Warning.RainFrom) Request();
            }
            if (State == StormState.Refused && Engine.Vortexes.Count == 0 && !Wanted()) End();
            if (State == StormState.None || State == StormState.Refused) return;
            var weather = Find();
            if (!weather) return;
            // The sky clears while the last funnels thin out. A new tornado asks for a new storm.
            if (!Wanted()) { End(); return; }
            // Again each time: a weather change draws a new strike time.
            if (_blocked) BlockStrikes(weather);
            StormBolts.Tick();
            if (State == StormState.Borrowed)
            {
                if (!weather.IsStorm()) TakenAway(); else Extend(weather);
                return;
            }
            bool ours = IsOurs(weather);
            if (!_checked)
            {
                if (Engine.Clock.Now < _checkAt) return;
                _checked = true;
                if (!ours || !weather.IsStorm())
                {
                    // A lock from another mod: don't fight it.
                    State = StormState.Refused;
                    Restore();
                    StormBolts.End();
                    Plugin.Write.LogInfo("storm: something else holds the weather; summoned tornados go without, random ones are dropped");
                    Engine.DropRandom();
                    return;
                }
            }
            if (!ours) { TakenAway(); return; }
            Extend(weather);
        }

        /// <summary>The event is over, or the world or the mod is going: rain and strikes are as they were, and the previous
        /// weather comes back if the storm is still ours.</summary>
        internal static void End()
        {
            var state = State;
            State = StormState.None;
            Pending = false;
            Restore();
            StormBolts.End();
            if (state != StormState.Ours) return;
            try
            {
                var weather = _weather;
                if (!weather || !IsOurs(weather)) return;
                var scene = Saved(weather);
                int? saved = scene != null ? scene.weatherIndex : (int?)null;
                if (!Set(weather, _previous, _remaining.HasValue ? Mathf.Max(1f, _remaining.Value) : (float?)null)) return;
                Plugin.Write.LogInfo($"storm: back to weather {_previous}" + (saved.HasValue && saved.Value != _previous ? $" (saved {saved})" : ""));
            }
            catch (Exception e)
            {
                Plugin.Write.LogWarning("storm: the weather couldn't be put back: " + e.Message);
            }
        }

        /// <summary>Ends it, unless a flood still wants it.</summary>
        internal static void Release()
        {
            if (!FloodEvent.StormWanted) End();
        }

        private static void TakenAway()
        {
            State = StormState.None;
            Restore();
            StormBolts.End();
            Plugin.Write.LogInfo("storm: the weather was changed" + (Engine.Vortexes.Count > 0 ? "; the tornados dissipate" : ""));
            Engine.StopTornados();
            FloodEvent.StormLost();
        }

        private static IEnumerable<VortexEntry> Entries() => Engine.Vortexes.Select(v => v.Vortex.Entry);

        private static bool Wanted() => StormShare.Wanted(Entries(), Engine.Clock.Now, FloodEvent.StormWanted);

        // Makes the storm a rainstorm, where its own type is snow. The game's strikes explode and come with rain, so they
        // are blocked first, and without that the type stays.
        private static void Rain(WeatherSystem weather)
        {
            if (!BlockStrikes(weather)) return;
            try
            {
                if (_type.HasValue || weather.GetDefaultRainingType() != WeatherRainingType.Snow) return;
                var fx = Object.FindObjectOfType<GameplayCameraFX>();
                if (!fx || !HasHeavyRain(fx))
                {
                    Plugin.Write.LogWarning("storm: no heavy rain to show; it stays snow");
                    return;
                }
                SetType(weather, WeatherRainingType.Rain);
                _type = WeatherRainingType.Snow;
                Plugin.Write.LogInfo("storm: rain instead of snow while the tornados run");
            }
            catch (MissingFieldException e)
            {
                Warn("it stays snow: " + e.Message);
            }
        }

        private static bool BlockStrikes(WeatherSystem weather)
        {
            try
            {
                HoldStrikes(weather);
                return _blocked = true;
            }
            catch (MissingFieldException e)
            {
                if (!_noBlock) Plugin.Write.LogWarning("storm: the game's lightning can't be held off, so no rain: " + e.Message);
                _noBlock = true;
                return false;
            }
        }

        // The raining type and the game's next strike, as they were. Safe to call twice.
        private static void Restore()
        {
            if (!_blocked) return;
            _blocked = false;
            var type = _type;
            _type = null;
            var weather = _weather;
            if (!weather) return;
            try
            {
                if (type.HasValue) SetType(weather, type.Value);
                NextStrikeIn(weather, UnityEngine.Random.Range(NextStrikeMin, NextStrikeMax));
            }
            catch (Exception e)
            {
                Plugin.Write.LogWarning("storm: the rain couldn't be put back: " + e.Message);
            }
        }

        private static bool IsOurs(WeatherSystem weather)
        {
            var stamp = Stamp(weather);
            if (stamp.HasValue && _stamp.HasValue) return stamp.Value == _stamp.Value;
            var current = weather.GetCurrentWeatherData();
            var all = ModInterop.Items<WeatherData>(weather.GetAllWeatherData());
            return current != null && _storm < all.Count && current.data == all[_storm].data;
        }

        // Seconds until the last live tornado is gone, or the flood is done with the storm.
        private static double Needed() => StormShare.Needed(Entries(), Engine.Clock.Now, FloodEvent.StormNeeded);

        // A tornado added to the event, or one aimed again, may outlast the storm: move the expiry, not the weather.
        private static void Extend(WeatherSystem weather)
        {
            double needed = Needed();
            if (needed <= 0) return;
            var elapsed = Elapsed(weather);
            var expire = Expire(weather);
            if (!elapsed.HasValue || !expire.HasValue) return;
            if (elapsed.Value + needed + 1 > expire.Value) SetExpire(weather, (float)(elapsed.Value + needed + Margin));
        }

        private static bool Set(WeatherSystem weather, int index, float? expire)
        {
            var set = ModInterop.Method(typeof(WeatherSystem), "ServerSetWeatherByIndex", typeof(int), typeof(bool), typeof(float?));
            if (set == null) return false;
            ModInterop.Call(set, weather, index, false, expire);
            return true;
        }

        private static double? Elapsed(WeatherSystem weather)
        {
            var stamp = Stamp(weather);
            var network = HawkNetworking.HawkNetworkManager.DefaultInstance;
            if (!stamp.HasValue || !network) return null;
            return (network.GetTimestep() - stamp.Value) / 1000.0;
        }

        private static float? Remaining(WeatherSystem weather)
        {
            var elapsed = Elapsed(weather);
            var expire = Expire(weather);
            if (elapsed.HasValue && expire.HasValue) return (float)(expire.Value - elapsed.Value);
            Warn("the weather's remaining time can't be read; it gets a new one when it comes back");
            return null;
        }

        // The game's private fields, each in a method of its own, so a build without one fails there alone.
        internal static ulong? Stamp(WeatherSystem weather)
        {
            try { return ChangedTime(weather); }
            catch (MissingFieldException) { return null; }
        }

        private static float? Expire(WeatherSystem weather)
        {
            try { return ExpireTime(weather); }
            catch (MissingFieldException) { return null; }
        }

        private static SaveWorldDataScene Saved(WeatherSystem weather)
        {
            try { return SaveOf(weather); }
            catch (MissingFieldException) { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ulong ChangedTime(WeatherSystem weather) => weather.changedTime;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float ExpireTime(WeatherSystem weather) => weather.weatherExpire;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static SaveWorldDataScene SaveOf(WeatherSystem weather) => weather.saveWorldScene;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetExpire(WeatherSystem weather, float expire) => weather.weatherExpire = expire;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void HoldStrikes(WeatherSystem weather)
        {
            // A build without either field fails here, before anything is written.
            if (weather.timeTillNextStrikeLighting < HeldStrike) weather.timeTillNextStrikeLighting = HeldStrike;
            weather.timeSinceStrikeLighting = Time.time;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void NextStrikeIn(WeatherSystem weather, float seconds)
        {
            weather.timeSinceStrikeLighting = Time.time;
            weather.timeTillNextStrikeLighting = seconds;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetType(WeatherSystem weather, WeatherRainingType type) => weather.defaultRainingType = type;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool HasHeavyRain(GameplayCameraFX fx) => fx.rainData != null && fx.rainData.heavyParticle;

        private static void Warn(string what)
        {
            if (_failed) return;
            _failed = true;
            Plugin.Write.LogWarning("storm: " + what);
        }
    }
}
