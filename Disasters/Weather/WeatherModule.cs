using System;
using BepInEx.Logging;
using ModdingToolkit;
using UnityEngine;

// The weather: everything in this folder. It uses nothing from the mod outside it (WeatherRuleTests checks that): the mod hands
// over what it needs here, calls these four, and asks everything else through ModSea.
namespace Disasters.Weather
{
    internal static class WeatherModule
    {
        private static Func<bool> _activeHere;

        /// <summary>The mod, for the toolkit's patches and camera hooks.</summary>
        internal static ToolkitMod Mod { get; private set; }
        internal static ManualLogSource Write { get; private set; }
        /// <summary>The mod is on in this world, and the player is in free roam.</summary>
        internal static bool ActiveHere => _activeHere();

        /// <param name="activeHere">The mod's switch for the world.</param>
        internal static void Start(ToolkitMod mod, ManualLogSource log, Func<bool> activeHere)
        {
            Mod = mod;
            Write = log;
            _activeHere = activeHere;
            TuningConfig.Bind(mod);
            Write.LogInfo(TuningConfig.Changed());
            ModConsole.Add(mod, "waves", "waves", call => call.Reply(Sea.Line()));
            Sea.Bind();
            // After the sea's own, which takes the waves down.
            ModWorld.Unloading += _ => SeaMirror.Forget();
        }

        internal static void Update()
        {
            Sea.Tick(Time.deltaTime);
            SeaMirror.Tick();
        }

        internal static void FixedUpdate() => Sea.FixedTick();

        internal static void Stop()
        {
            Sea.End();
            RaisedSea.Lower();
            SeaMirror.Restore();
        }
    }
}
