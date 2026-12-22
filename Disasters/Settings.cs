using ModdingToolkit;

namespace Disasters
{
    /// <summary>The per-world settings.</summary>
    internal static class Settings
    {
        internal static WorldConfigFile File { get; private set; }
        internal static WorldSetting<bool> Active { get; private set; }

        internal static void Bind(ToolkitMod mod)
        {
            File = WorldConfig.For(mod);
            Active = File.UseActivation("Disasters on in this world");
        }
    }
}
