using System;

namespace Disasters
{
    internal enum BangKind { Hit, Junk, Big }

    /// <summary>When a tornado bangs by itself, between the hits of what it really carries: irregular, denser close by and in
    /// gusts, and now and then a big one. Never an even beat.</summary>
    internal sealed class BangPlan
    {
        /// <summary>At most this many sound at once, over all tornados: the wind and the game keep their voices.</summary>
        internal const int MostVoices = 8;
        internal const double LeastGap = 0.35, HitGap = 0.15, HitSpeed = 7, BigReach = 60;
        private const double MeanGap = 5, BigGapFrom = 18, BigGapTo = 40;

        private readonly Rng _rng;
        private double _next = double.NaN, _nextBig = double.NaN, _last = double.MinValue;

        internal BangPlan(uint seed) { _rng = new Rng(seed ^ 0x3ad8025fu); }

        /// <summary>How far its bangs are heard: farther for a bigger one.</summary>
        internal static double Reach(double height) => Math.Min(900, 250 + 1.5 * height);

        /// <summary>Whether it bangs now.</summary>
        /// <param name="distance">From the nearest listener.</param>
        internal bool Ask(double now, double distance, double height, double gust, out BangKind kind)
        {
            kind = BangKind.Junk;
            double near = 1 - distance / Reach(height), often = Tuning.Bangs * near * (0.6 + 1.4 * gust);
            if (near <= 0 || Tuning.Bangs <= 0) { _next = _nextBig = double.NaN; return false; }
            if (double.IsNaN(_next)) { _next = now + Wait(often); _nextBig = now + _rng.Range(BigGapFrom, BigGapTo) / Tuning.Bangs; }
            if (now - _last < LeastGap) return false;
            // The big one waits for a gust.
            if (now >= _nextBig && gust > 0.35)
            {
                _nextBig = now + _rng.Range(BigGapFrom, BigGapTo) / Tuning.Bangs;
                _next = Math.Max(_next, now + 1);
                _last = now;
                kind = BangKind.Big;
                return true;
            }
            if (now < _next) return false;
            _next = now + Wait(often);
            _last = now;
            return true;
        }

        private double Wait(double often) =>
            Math.Min(20, LeastGap - MeanGap / 2 / Math.Max(0.05, often) * Math.Log(1 - 0.98 * _rng.Next01()));

        /// <summary>The event's volume: up to 1, a big one up to 2. A hit's strength is how much speed it took off.</summary>
        internal static double Volume(BangKind kind, double distance, double height, double hit = 0)
        {
            double near = Math.Max(0, 1 - distance / Reach(height));
            double own = kind == BangKind.Big ? 2 : kind == BangKind.Hit ? Math.Min(1, 0.4 + hit / 40) : 0.55;
            return own * near * near;
        }

        internal int Pick(int count) => Math.Min(count - 1, (int)(_rng.Next01() * count));
        internal double Between(double from, double to) => _rng.Range(from, to);
    }
}
