using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Logging;
using ModdingToolkit;
using UnityEngine;

// Lets the self-test project read the mod's internal members.
[assembly: InternalsVisibleTo("DisastersSelfTest")]

namespace Disasters
{
    // The attributes go on the concrete class (BepInEx does not read them from a base class).
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInDependency(ModdingToolkitPlugin.PluginGuid, MyPluginInfo.TOOLKIT_MIN)]
    // RELEASE-PLACEHOLDER: set from the compatibility results before pushing.
    [TestedGameVersions("1.2.0.0", "1.1.0.0", "1.0.0.3")] // builds whose self-test passed; A9 (lift) did not run on 0.9.6.5
    [ModNetwork(NetworkSide.Host)]
    public class Plugin : ToolkitMod
    {
        internal static Plugin Instance { get; private set; }
        /// <summary>The mod's log, for its other classes.</summary>
        internal static ManualLogSource Write => Instance.Log;

        private void Awake()
        {
            Instance = this;
            Log.LogInfo($"Disasters on game {GameInfo.Version} ({GameInfo.Flavour})");
            Settings.Bind(this);
            TuningConfig.Bind(this);
            Log.LogInfo(TuningConfig.Changed());
            DisasterMenu.Bind(this);
            // Builds the rules' lists now, while the game starts: at the first tornado it is a visible hitch.
            Island.Warm();
            CatchRules.Judge(new ObjectFacts { Name = "Barrel (1)" });
        }

        private void Update() => Engine.Tick(Time.deltaTime);

        private void FixedUpdate() => Engine.FixedTick();

        private void OnDestroy()
        {
            Engine.End();
            NearView.End();
            Sirens.Silence();
        }
    }
}
