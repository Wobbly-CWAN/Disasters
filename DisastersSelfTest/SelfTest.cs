using System.Collections;
using BepInEx;
using ModdingToolkit.Testing;

namespace DisastersSelfTest
{
    // Never released. The toolkit's runner starts the game, loads a save slot, runs WorldChecks and quits.
    [BepInPlugin("cwan.disastersselftest", "DisastersSelfTest", "0.0.1")]
    [BepInDependency("cwan.moddingtoolkit")]
    // Soft, so a mod that failed to load is a FAIL line below instead of a silent skip of the whole test.
    [BepInDependency("cwan.disasters", BepInDependency.DependencyFlags.SoftDependency)]
    public class SelfTest : SelfTestPlugin
    {
        protected override IEnumerator WorldChecks()
        {
            Check("Disasters is loaded", PluginLoaded("cwan.disasters"));
            yield break;
        }
    }
}
