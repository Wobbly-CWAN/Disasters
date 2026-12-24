// Steam build of the self-test's edition-specific parts. Il2Cpp/Edition.Il2Cpp.cs has the same names for Game Pass.
using System;
using System.Reflection;
using UnityEngine;

namespace DisastersSelfTest
{
    internal static class Edition
    {
        /// <summary>Collections of the game's memory so far.</summary>
        internal static int Collections() => GC.CollectionCount(0);

        internal static object HookUnityLog(Action<string, string, LogType> handler)
        {
            Application.LogCallback cb = (msg, st, type) => handler(msg, st, type);
            Application.logMessageReceived += cb;
            return cb;
        }

        // The interactor's key path: the checks its update makes, then its private RequestEnter. Reflected: not public here.
        internal static bool PressInteract(PlayerControllerInteractor it)
        {
#pragma warning disable CWAN006 // Steam-only file: the members are fields here
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var type = typeof(PlayerControllerInteractor);
            var nearby = type.GetField("nearbyAction", any);
            var requesting = type.GetField("bRequestEnterExit", any);
            var enter = type.GetMethod("RequestEnter", any);
#pragma warning restore CWAN006
            if (nearby == null || requesting == null || enter == null) return false;
            if (!it.IsActionEnterExitNear() || !it.IsAllowedToActionInteract() || (bool)requesting.GetValue(it)) return false;
            enter.Invoke(it, new[] { nearby.GetValue(it) });
            return true;
        }

        internal static void UnhookUnityLog(object token) => Application.logMessageReceived -= (Application.LogCallback)token;
    }
}
