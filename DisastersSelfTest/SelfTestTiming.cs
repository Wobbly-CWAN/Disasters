// Which machine's clock the timing checks are judged by: the owner's desktop. Test only, never in the mod.
using System;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static bool? _timing;

        // The owner's desktop, under Proton.
        private static bool TimingMachine
        {
            get
            {
                if (_timing == null)
                {
                    string proton = Environment.GetEnvironmentVariable("STEAM_COMPAT_DATA_PATH"), gpu = SystemInfo.graphicsDeviceName;
                    _timing = proton != null && gpu.Contains("3060");
                    Info($"DATA timing machine {_timing}: STEAM_COMPAT_DATA_PATH {proton ?? "not set"}, graphics '{gpu}'");
                }
                return _timing.Value;
            }
        }

        /// <summary>A check of a cost: judged on the timing machine, only said elsewhere.</summary>
        private static void Timed(string name, bool pass, string detail)
        {
            if (TimingMachine) Check(name, pass, detail);
            else Info($"DATA (timing, judged on the desktop) {name}: {(pass ? "within" : "over")} the limit, {detail}");
        }
    }
}
