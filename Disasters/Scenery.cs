using System;
using UnityEngine;

namespace Disasters
{
    /// <summary>Everything drawn round a tornado's model. It fails on its own: it is hidden and logged once, and the
    /// tornado goes on.</summary>
    internal sealed class Scenery
    {
        private bool _propsBroken;

        internal FlyingProps Props { get; }

        internal Scenery(Vortex vortex, Transform holder) => Props = new FlyingProps(vortex, holder);

        internal void Apply()
        {
            if (_propsBroken) return;
            try { Props.Apply(); }
            catch (Exception e)
            {
                _propsBroken = true;
                Plugin.Write.LogError($"The tornado's flying props stopped after an error: {e}");
                try { Props.Hide(); }
                catch (Exception hide) { Plugin.Write.LogWarning("couldn't hide the props: " + hide.Message); }
            }
        }
    }
}
