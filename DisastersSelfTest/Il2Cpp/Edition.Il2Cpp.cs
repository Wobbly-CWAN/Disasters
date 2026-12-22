// Game Pass build of the self-test's edition-specific parts. Mono/Edition.Mono.cs has the same names for Steam.
using System;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace DisastersSelfTest
{
    internal static class Edition
    {
        internal static object HookUnityLog(Action<string, string, LogType> handler)
        {
            var cb = DelegateSupport.ConvertDelegate<Application.LogCallback>(handler);
            Application.add_logMessageReceived(cb);
            return cb;
        }

        internal static void UnhookUnityLog(object token) => Application.remove_logMessageReceived((Application.LogCallback)token);
    }
}
