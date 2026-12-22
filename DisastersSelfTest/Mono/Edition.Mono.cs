// Steam build of the self-test's edition-specific parts. Il2Cpp/Edition.Il2Cpp.cs has the same names for Game Pass.
using System;
using UnityEngine;

namespace DisastersSelfTest
{
    internal static class Edition
    {
        internal static object HookUnityLog(Action<string, string, LogType> handler)
        {
            Application.LogCallback cb = (msg, st, type) => handler(msg, st, type);
            Application.logMessageReceived += cb;
            return cb;
        }

        internal static void UnhookUnityLog(object token) => Application.logMessageReceived -= (Application.LogCallback)token;
    }
}
