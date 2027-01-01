using System.Diagnostics;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Logging;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.SceneManagement;

// Lets the self-test project read the mod's internal members.
[assembly: InternalsVisibleTo("DisastersSelfTest")]
[assembly: InternalsVisibleTo("ModesJointTest")]

namespace Disasters
{
    // The attributes go on the concrete class (BepInEx does not read them from a base class).
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInDependency(ModdingToolkitPlugin.PluginGuid, MyPluginInfo.TOOLKIT_MIN)]
    [TestedGameVersions("1.2.0.0", "1.1.0.0", "1.0.0.3", "0.9.6.5")] // the in-game compatibility run worked on each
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
            RandomEvents.Bind(this);
            TuningConfig.Bind(this);
            Log.LogInfo(TuningConfig.Changed());
            DisasterMenu.Bind(this);
            ModGameMode.Changed += Engine.ModeChanged;
            // Builds the rules' lists now, while the game starts: at the first tornado it is a visible hitch.
            Island.Warm();
            CatchRules.Judge(new ObjectFacts { Name = "Barrel (1)" });
            Water.HighWater.Bind();
            Flood.FloodEvent.Bind();
            Goo.GooEvent.Bind();
            SlowLog.Bind();
            // Last, so a fault in the weather leaves the rest set up.
            Weather.WeatherModule.Start(this, Log, () => Settings.ActiveHere);
        }

        protected override void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            SlowLog.SceneLoaded();
            Water.DryPlaces.Loaded(scene);
            Water.Townsfolk.Loaded();
        }

        private void Update()
        {
            long began = Stopwatch.GetTimestamp();
            Engine.Tick(Time.deltaTime);
            Goo.GooEvent.Tick();
            Weather.WeatherModule.Update();
            Water.Mess.Frame();
            Cost.Add(Cost.Slot.Frame, began);
            SlowLog.Tick();
        }

        private void FixedUpdate()
        {
            SlowLog.Stepped();
            long began = Stopwatch.GetTimestamp();
            Engine.FixedTick();
            Flood.FloodEvent.FixedStep();
            Goo.GooEvent.FixedStep();
            Water.HighWater.FixedStep();
            Water.Hanging.Step();
            Water.Stalled.Step();
            Weather.WeatherModule.FixedUpdate();
            Cost.Add(Cost.Slot.Step, began);
        }

        private void LateUpdate() => Water.Stalled.Late();

        private void OnDestroy()
        {
            ModGameMode.Changed -= Engine.ModeChanged;
            Water.Stalled.Forget();
            Flood.FloodEvent.Quit();
            Goo.GooEvent.Quit();
            Engine.End();
            NearView.End();
            Sirens.Silence();
            Water.HighWater.Quit();
            Weather.WeatherModule.Stop();
        }
    }
}
