using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Logging;
using ModdingToolkit;
using UnityEngine;

// Lets the self-test project read the mod's internal members.
[assembly: InternalsVisibleTo("WildWeatherSelfTest")]

namespace Disasters.Weather
{
    // The attributes go on the concrete class (BepInEx does not read them from a base class).
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInDependency(ModdingToolkitPlugin.PluginGuid, MyPluginInfo.TOOLKIT_MIN)]
    [ModNetwork(NetworkSide.Host)]
    public class Plugin : ToolkitMod
    {
        internal static Plugin Instance { get; private set; }
        /// <summary>The mod's log, for its other classes.</summary>
        internal static ManualLogSource Write => Instance.Log;

        private void Awake()
        {
            Instance = this;
            Log.LogInfo($"Wild Weather on game {GameInfo.Version} ({GameInfo.Flavour})");
            Settings.Bind(this);
            TuningConfig.Bind(this);
            Log.LogInfo(TuningConfig.Changed());
            ModConsole.Add(this, "waves", "waves", call => call.Reply(Sea.Line()));
            Sea.Bind();
        }

        private void Update() => Sea.Tick(Time.deltaTime);

        private void FixedUpdate() => Sea.FixedTick();

        private void OnDestroy() => Sea.End();
    }
}
