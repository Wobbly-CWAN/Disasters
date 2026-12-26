using System;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Water
{
    /// <summary>"Not looking": what may be taken without anyone seeing it go. Every local player's camera counts.</summary>
    internal static class Views
    {
        /// <summary>Out of every camera's picture, or behind something solid. No valid camera counts as seen.</summary>
        /// <param name="tall">A second point this far up, or 0 for the one.</param>
        internal static bool Unseen(Vector3 at, double radius, double tall)
        {
            bool any = false;
            foreach (var view in ModCameras.All)
            {
                if (!view.IsValid || !view.Camera || !view.Camera.isActiveAndEnabled) continue;
                any = true;
                var eye = view.Camera.transform;
                double high = Math.Tan(view.Camera.fieldOfView * Math.PI / 360), wide = high * view.Camera.aspect;
                if (Sees(eye, wide, high, at, radius)) return false;
                if (tall > 0 && Sees(eye, wide, high, at + Vector3.up * (float)tall, radius)) return false;
            }
            return any;
        }

        private static bool Sees(Transform eye, double wide, double high, Vector3 at, double radius)
        {
            var local = eye.InverseTransformPoint(at);
            return Sight.InView(local.x, local.y, local.z, wide, high, radius)
                   && !Physics.Linecast(eye.position, at, Ground.Solid, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Unseen, and every local player at least this far off. Their places are read by the caller, once a look.
        /// </summary>
        internal static bool Clear(Vector3 at, double radius, double tall, float near) =>
            Floaters.Distance(at) >= near && Unseen(at, radius, tall);
    }
}
