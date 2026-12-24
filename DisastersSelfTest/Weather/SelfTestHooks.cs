// Every hook the storm sea hangs into the game or the toolkit, counted: on Game Pass a hook can stay silent without an error.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static readonly Dictionary<string, int> HookCalls = new Dictionary<string, int>();
        private Harmony _hookCounts;

        private static void CountCall(MethodBase __originalMethod)
        {
            string name = $"{__originalMethod.DeclaringType.Name}.{__originalMethod.Name}";
            HookCalls.TryGetValue(name, out int n);
            HookCalls[name] = n + 1;
        }

        private static readonly (Type Type, string Method)[] SeaHooks =
        {
            (typeof(WaveView), "Before"), (typeof(WaveView), "FogBefore"), (typeof(WaveView), "FogBack"), (typeof(WaveView), "NoteFog"),
            (typeof(WaveView), "Restore"), (typeof(WaveView), "NoWater"), (typeof(SeaClimb), "May"), (typeof(SeaClimb), "Climb"),
            (typeof(StormSound), "Hit"), (typeof(Sea), "Tick"), (typeof(Sea), "FixedTick"), (typeof(Sea), "End"),
        };

        private void CountHooks()
        {
            HookCalls.Clear();
            _hookCounts = new Harmony("cwan.disastersselftest.hooks");
            foreach (var (type, method) in SeaHooks)
            {
                string name = $"{type.Name}.{method}";
                try
                {
                    _hookCounts.Patch(AccessTools.Method(type, method), postfix: new HarmonyMethod(typeof(SelfTest), nameof(CountCall)));
                    HookCalls[name] = 0;
                }
                catch (Exception e) { Info($"DATA hooks: {name} not counted: {e.Message}"); }
            }
        }

        private void ReportHooks()
        {
            Info("DATA hooks: " + string.Join(", ", HookCalls.Select(h => $"{h.Key}={h.Value}")));
            var silent = HookCalls.Where(h => h.Value == 0).Select(h => h.Key).ToList();
            Check("next every sea hook was called", silent.Count == 0, silent.Count == 0 ? $"{HookCalls.Count} hooks" : "never: " + string.Join(", ", silent));
        }

        private void UncountHooks()
        {
            _hookCounts?.UnpatchSelf();
            _hookCounts = null;
        }
    }
}
