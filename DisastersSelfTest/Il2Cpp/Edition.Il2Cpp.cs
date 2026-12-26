// Game Pass build of the self-test's edition-specific parts. Mono/Edition.Mono.cs has the same names for Steam.
using System;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

namespace DisastersSelfTest
{
    internal static class Edition
    {
        /// <summary>Collections of the game's own memory so far.</summary>
        internal static int Collections() => Il2CppSystem.GC.CollectionCount(0);

        internal static object HookUnityLog(Action<string, string, LogType> handler)
        {
            var cb = DelegateSupport.ConvertDelegate<Application.LogCallback>(handler);
            Application.add_logMessageReceived(cb);
            return cb;
        }

        // The interactor's key path: the checks its update makes, then its private RequestEnter.
        internal static bool PressInteract(PlayerControllerInteractor it)
        {
            if (!it.IsActionEnterExitNear() || !it.IsAllowedToActionInteract() || it.bRequestEnterExit) return false;
            var action = (object)it.nearbyAction as Il2CppObjectBase;
            it.RequestEnter(action != null && action.Pointer != IntPtr.Zero ? action.TryCast<IActionEnterExitInteract>() : null);
            return true;
        }

        internal static void UnhookUnityLog(object token) => Application.remove_logMessageReceived((Application.LogCallback)token);
    }
}
