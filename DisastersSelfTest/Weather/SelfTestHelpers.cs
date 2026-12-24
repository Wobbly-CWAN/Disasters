// The storm sea's own helpers; the rest are the self-test's.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static float _rudder;

        // Holds the throttle and the rudder (SelfTestCoast.cs's Throttle keeps the rudder straight).
        private static void Helm(ref BoatInput boatInput)
        {
            if (_throttle == 0f) return;
            boatInput.acceleration = _throttle;
            boatInput.steering = _rudder;
        }

        private IEnumerator SeaDrivenDone()
        {
            _pedal?.Harmony.UnpatchSelf();
            _pedal = null;
            if (_driven)
            {
                _driven.GetActionEnterExitInteract().RequestExit(LocalPc(0));
                yield return Wait(2f);
                // The game's copy of the car that was spawned, made when the player got in.
                var behaviour = _driven ? _driven.GetComponent<HawkNetworking.HawkNetworkBehaviour>() : null;
                if (behaviour && behaviour.networkObject != null) behaviour.networkObject.Destroy();
                _driven = null;
            }
            CleanSpawned();
            Character().GetRagdollController().Wakeup(true);
            yield return Wait(3f);
        }

        // Every frame of that long, sorted.
        private static IEnumerator FrameTimes(List<float> into, float seconds)
        {
            into.Clear();
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                into.Add(Time.unscaledDeltaTime * 1000f);
            }
            into.Sort();
        }
    }
}
