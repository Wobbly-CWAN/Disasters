using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>Whether any player on this PC sees a tornado. A few rays, for one tornado at a time and only once it is old
    /// enough to die.</summary>
    internal static class Watchers
    {
        private static double _next;
        private static int _turn;

        /// <summary>For the self-test: rays and looks so far.</summary>
        internal static int Rays { get; private set; }
        internal static int Looks { get; private set; }

        /// <summary>For the self-test: the next look may come at once.</summary>
        internal static void Reset() => _next = 0;

        /// <summary>Looks at the next one that needs it. One that is seen gets the time noted.</summary>
        internal static void Tick(double now)
        {
            int count = Engine.Vortexes.Count;
            if (now < _next || count == 0) return;
            _next = now + Sight.Every;
            for (int i = 0; i < count; i++)
            {
                var vortex = Engine.Vortexes[_turn++ % count].Vortex;
                var plan = vortex.Entry.Plan;
                if (plan.Settled || vortex.Entry.EndedAt.HasValue || vortex.Age < plan.Stay - Sight.Delay) continue;
                Looks++;
                if (Seen(vortex)) vortex.SeenAt = now;
                return;
            }
        }

        private static bool Seen(Vortex vortex)
        {
            bool any = false;
            var cameras = ModCameras.All;
            for (int i = 0; i < cameras.Count; i++)
            {
                var camera = cameras[i];
                if (!camera.IsValid || !camera.Camera.isActiveAndEnabled) continue;
                any = true;
                if (Sees(camera, vortex)) return true;
            }
            // Nobody to ask, while a player is changed or a film runs: not the moment to end it.
            return !any;
        }

        private static bool Sees(ModCamera player, Vortex vortex)
        {
            var camera = player.Camera;
            var eye = camera.transform.position;
            var foot = vortex.Foot;
            var plan = vortex.Entry.Plan;
            var life = vortex.Life;
            double d = new Vector2(eye.x - foot.x, eye.z - foot.z).magnitude;
            if (d < LifeCurve.PullRadius(plan, life)) return true;
            // A cave's fog, or a hall's, hides everything outside.
            if (NearView.Views.TryGetValue(player.LocalPlayerId, out var view) && view.Held) return false;
            if (!Sight.Near(d, RenderSettings.fog ? RenderSettings.fogEndDistance : 1e6, plan.Kind == TornadoKind.Super, life.Height, life.Tall)) return false;
            double high = Mathf.Tan(0.5f * camera.fieldOfView * Mathf.Deg2Rad), wide = high * camera.aspect;
            foreach (double part in Sight.Parts)
            {
                var at = foot + Vector3.up * (float)(part * life.Tall);
                var local = camera.transform.InverseTransformPoint(at);
                if (!Sight.InView(local.x, local.y, local.z, wide, high, life.Width * life.Height * FlyingPlan.Funnel(part))) continue;
                Rays++;
                if (Physics.Linecast(eye, at, Ground.Solid, QueryTriggerInteraction.Ignore)) continue;
                if (!Sight.Behind(eye.x, eye.y, eye.z, at.x, at.y, at.z)) return true;
            }
            return false;
        }
    }
}
