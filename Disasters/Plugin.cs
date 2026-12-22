using System.Runtime.CompilerServices;
using BepInEx;
using ModdingToolkit;

// Lets the self-test project read the mod's internal members.
[assembly: InternalsVisibleTo("DisastersSelfTest")]

namespace Disasters
{
    // The attributes go on the concrete class (BepInEx does not read them from a base class).
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInDependency(ModdingToolkitPlugin.PluginGuid, MyPluginInfo.TOOLKIT_MIN)]
    // [TestedGameVersions] comes back with the first build whose self-test passes.
    [ModNetwork(NetworkSide.Host)]
    public class Plugin : ToolkitMod
    {
        internal static Plugin Instance { get; private set; }

        private void Awake()
        {
            Instance = this;
            Log.LogInfo($"Disasters on game {GameInfo.Version} ({GameInfo.Flavour})");
        }
    }
}
