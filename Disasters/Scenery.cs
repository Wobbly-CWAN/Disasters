using System;
using UnityEngine;

namespace Disasters
{
    /// <summary>Everything drawn round a tornado's model: cloud, dust, debris, flashes and flying props. Each part fails
    /// alone: it is hidden and logged once, and the tornado goes on.</summary>
    internal sealed class Scenery
    {
        /// <summary>Test only: these parts throw when next drawn ("cloud", "dust", "flash", "props").</summary>
        internal static string Fault;

        private const double FadeInLate = 2;

        private readonly Vortex _vortex;
        private readonly Transform _holder;
        private SkyPlan _plan;
        private bool _cloudBroken, _dustBroken, _flashBroken, _propsBroken, _late;
        private double? _cloudFrom, _dustFrom;

        internal CloudCap Cloud { get; private set; }
        internal DustRing Ring { get; private set; }
        internal FlyingProps Props { get; }

        internal Scenery(Vortex vortex, Transform holder)
        {
            _vortex = vortex;
            _holder = holder;
            Props = new FlyingProps(vortex, holder);
        }

        internal void Apply()
        {
            var entry = _vortex.Entry;
            double? stopAge = entry.EndedAt.HasValue ? entry.Age(entry.EndedAt.Value) : (double?)null;
            if (!_propsBroken)
                try { Test("props"); Props.Apply(); }
                catch (Exception e) { _propsBroken = Broken("flying props", e); Quietly(Props.Hide); }
            if (!LookAssets.Done) { _late = true; return; }
            try { if (_plan == null) _plan = new SkyPlan(entry.Plan, entry.Order); }
            catch (Exception e) { _cloudBroken = _dustBroken = _flashBroken = Broken("sky", e); return; }

            var life = _vortex.Life;
            _plan.Raised = life.Tall / Math.Max(1e-6, life.Height * entry.Plan.Spec.Stretch);

            if (!_cloudBroken)
                try
                {
                    Test("cloud");
                    var look = LookAssets.Cloud;
                    if (Cloud == null && look != null) Cloud = new CloudCap(_holder, look, _plan, entry.Plan.Kind == TornadoKind.Super);
                    Cloud?.Apply(_plan, _vortex, stopAge, Fade(ref _cloudFrom));
                }
                catch (Exception e) { _cloudBroken = Broken("cloud", e); Quietly(() => Cloud?.Puffs.Hide()); }

            if (!_dustBroken)
                try
                {
                    Test("dust");
                    var look = LookAssets.Puff;
                    // Soft puffs for the dust; the bits stay cut-outs.
                    if (Ring == null && look != null) Ring = new DustRing(_holder, LookAssets.Dust ?? LookAssets.Cloud ?? look, look, _plan);
                    Ring?.Apply(_plan, _vortex, stopAge, Fade(ref _dustFrom));
                }
                catch (Exception e) { _dustBroken = Broken("dust", e); Quietly(() => { Ring?.Dust.Hide(); Ring?.Debris.Hide(); }); }

            if (!_flashBroken)
                try
                {
                    Test("flash");
                    if (_flash == null) _flash = new CloudFlash(_holder, entry.Plan.Kind != TornadoKind.Super);
                    _flash.Apply(_plan, _vortex, stopAge);
                }
                catch (Exception e) { _flashBroken = Broken("flashes", e); Quietly(() => _flash?.Hide()); }
        }

        /// <summary>Nothing of it, while the fog hides it from everyone.</summary>
        internal void Hide()
        {
            Quietly(Props.Hide);
            Quietly(() => Cloud?.Puffs.Hide());
            Quietly(() => { Ring?.Dust.Hide(); Ring?.Debris.Hide(); });
            Quietly(() => _flash?.Hide());
        }

        private CloudFlash _flash;

        // Loaded in the middle of a tornado: the puffs come in over a moment instead of all at once.
        private float Fade(ref double? from)
        {
            if (!_late) return 1f;
            if (from == null) from = _vortex.Age;
            return (float)LifeCurve.S(0, FadeInLate, _vortex.Age - from.Value);
        }

        private static void Test(string part)
        {
            if (Fault == part) throw new InvalidOperationException("test fault in " + part);
        }

        private static bool Broken(string what, Exception e)
        {
            Plugin.Write.LogError($"The tornado's {what} stopped after an error: {e}");
            return true;
        }

        private static void Quietly(Action hide)
        {
            try { hide(); }
            catch (Exception e) { Plugin.Write.LogWarning("couldn't hide a broken part: " + e.Message); }
        }
    }
}
