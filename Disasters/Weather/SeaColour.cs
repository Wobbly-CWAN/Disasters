using System;

namespace Disasters.Weather
{
    /// <summary>How far the water has the storm's colour, 0 to 1, eased on its own clock.</summary>
    internal sealed class SeaColour
    {
        // Waves of From metres have none of it, of Full all; seconds for the whole way; a raised sea holds it from HoldNone
        // to HoldAll.
        private const double From = 0.5, Full = 10, In = 75, Out = 150, Quick = 20, Now = 10, HoldNone = 8, HoldAll = 20;
        private double _share;
        private bool _quick;

        internal double Share => SeaShape.Smooth(0, 1, _share);
        internal bool Any => _share > 0;

        /// <summary>What a raised sea keeps at least, by its level.</summary>
        internal static double Hold(bool raised, double level) => raised ? Clamp01((level - HoldNone) / (HoldAll - HoldNone)) : 0;

        /// <summary>What the storm's blue is multiplied by: darker as the waves of a raised sea sink, as their shading goes and
        /// would leave the plain colour, which is bright.</summary>
        internal static double Deep(bool raised, double level, double height) =>
            1 - 0.22 * Hold(raised, level) * (1 - SeaShape.Smooth(1, 6, height));

        /// <param name="allowed">Off: it goes.</param>
        /// <param name="height">The waves' height as they are.</param>
        /// <param name="byHand">A height set by hand: the colour keeps up with it.</param>
        /// <param name="quick">The sea was asked to calm in a hurry; it holds until the colour rises again or is gone.</param>
        internal void Tick(double seconds, bool allowed, double height, double hold, bool byHand, bool quick)
        {
            double want = allowed ? Math.Max(Clamp01((height - From) / (Full - From)), hold) : 0;
            _quick |= quick;
            if (want > _share || _share == 0) _quick = false;
            double whole = byHand || !allowed ? Now : want > _share ? In : _quick ? Quick : Out;
            double step = seconds / whole;
            _share = Math.Abs(want - _share) <= step ? want : _share + Math.Sign(want - _share) * step;
        }

        internal void Reset()
        {
            _share = 0;
            _quick = false;
        }

        private static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
    }
}
