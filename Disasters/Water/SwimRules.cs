using System;

namespace Disasters.Water
{
    /// <summary>How long one swimmer has swum in high water, without the game.</summary>
    internal struct SwimClock
    {
        internal const double Fade = 10, Rests = 2, Warns = 10;

        private double _standing;
        private bool _tired, _spent;

        internal double For { get; private set; }

        /// <summary>The line this step brings: 0 none, 1 getting tired, 2 about spent. Each once until rested.</summary>
        internal int Says { get; private set; }

        /// <summary>How tired the swimming looks: 0 until the warning, 0.5 when the lift starts to go, 1 when it is gone.</summary>
        internal double Weary(double limit) => limit <= 0 ? 0 : Math.Max(0, Math.Min(1, (For - (limit - Warns)) / (Warns + Fade)));

        /// <param name="resting">Holds something, sits, is in a dry place or dead.</param>
        /// <param name="limit">Seconds of swimming; 0 is never tired.</param>
        /// <returns>How much of the sea's lift is left, 0 to 1.</returns>
        internal double Step(double seconds, bool afloat, bool standing, bool resting, double limit)
        {
            Says = 0;
            _standing = standing ? _standing + seconds : 0;
            if (resting || _standing >= Rests - 1e-9)
            {
                For = 0;
                _tired = _spent = false;
            }
            else if (afloat) For += seconds;
            // Neither, as in the air or a wave's trough: the time stays.
            if (limit <= 0) return 1;
            if (!_spent && For >= limit - 1e-9)
            {
                _tired = _spent = true;
                Says = 2;
            }
            else if (!_tired && For > 0 && For >= limit - Warns - 1e-9)
            {
                _tired = true;
                Says = 1;
            }
            return 1 - Math.Max(0, Math.Min(1, (For - limit) / Fade));
        }
    }
}
