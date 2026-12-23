using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>One tornado's gusts: quiet stretches and short irregular bursts. A function of its seed and age, so the
    /// sound, the shake, the wind on loose things and another machine all have the same ones.</summary>
    internal sealed class Gusts
    {
        internal const double Weakest = 0.35;
        internal const double MinGap = 4.5, MaxGap = 11, MinLength = 1.1, MaxLength = 2.4, PairShare = 0.3, PairGap = 0.4;
        private const double Last = 3200, Attack = 0.3;

        internal struct Gust { internal double Start, Length, Strength; }

        private readonly List<Gust> _all = new List<Gust>();
        internal IReadOnlyList<Gust> All => _all;

        /// <summary>A warning's last stretch, as a share of it, has at least one gust this strong: the wind picks up.</summary>
        internal const double RiseShare = 0.4, RiseStrength = 0.85;

        internal Gusts(uint seed, double from, double warning = 0)
        {
            var rng = new Rng(seed ^ 0x71d67fffu);
            for (double at = from + rng.Range(1, MinGap); at < Last;)
            {
                var gust = new Gust { Start = at, Length = rng.Range(MinLength, MaxLength), Strength = rng.Range(Weakest, 1) };
                bool pair = rng.Next01() < PairShare;
                double gap = rng.Range(MinGap, MaxGap);
                _all.Add(gust);
                at += gust.Length;
                if (pair)
                {
                    gust = new Gust { Start = at + PairGap, Length = 0.8 * gust.Length, Strength = 0.8 * gust.Strength };
                    _all.Add(gust);
                    at = gust.Start + gust.Length;
                }
                at += gap;
            }
            if (warning > 0) Rise(from + (1 - RiseShare) * warning, from + warning);
        }

        // Added to the random ones when none of them is strong enough there; one it would overlap gives way.
        private void Rise(double after, double end)
        {
            if (_all.Exists(g => g.Start >= after && g.Start < end && g.Strength >= RiseStrength)) return;
            var rise = new Gust { Start = after, Length = MaxLength, Strength = 1 };
            _all.RemoveAll(g => g.Start < rise.Start + rise.Length && g.Start + g.Length > rise.Start);
            int next = _all.FindIndex(g => g.Start > after);
            _all.Insert(next < 0 ? _all.Count : next, rise);
        }

        /// <summary>The gust blowing at an age, or the last one before it; -1 before the first.</summary>
        internal int Index(double age)
        {
            int low = 0, high = _all.Count;
            while (low < high)
            {
                int mid = (low + high) / 2;
                if (_all[mid].Start <= age) low = mid + 1; else high = mid;
            }
            return low - 1;
        }

        /// <summary>0 in a quiet stretch, up to the gust's strength: quick to rise, slower to go.</summary>
        internal double Level(double age)
        {
            int i = Index(age);
            if (i < 0) return 0;
            var g = _all[i];
            double x = (age - g.Start) / g.Length;
            return x >= 1 ? 0 : g.Strength * LifeCurve.S(0, Attack, x) * (1 - LifeCurve.S(Attack, 1, x));
        }
    }

    /// <summary>When one player's camera may shake: never without a break in between, so it never becomes a vibration. The
    /// game rumbles the gamepad at one strength for as long as a shake lasts, so short and rare matters more than weak.</summary>
    internal sealed class ShakeGate
    {
        internal const double Quiet = 3, Least = 0.025;
        private double _free = double.MinValue;

        /// <summary>Whether a shake may start now. Being lifted comes first, whatever else shook just before.</summary>
        /// <param name="seconds">All of it, the fade included.</param>
        internal bool Ask(double now, double strength, double seconds, bool urgent = false)
        {
            if (strength < Least || (!urgent && now < _free)) return false;
            _free = now + seconds + Quiet;
            return true;
        }
    }
}
