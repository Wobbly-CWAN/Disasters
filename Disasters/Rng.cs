namespace Disasters
{
    /// <summary>xorshift32. Everything random about a tornado comes from one of these, so the same seed gives the same
    /// tornado on every machine. Never System.Random or UnityEngine.Random in a plan.</summary>
    internal sealed class Rng
    {
        private uint _s;

        internal Rng(uint seed)
        {
            // Spread neighbouring seeds apart (Murmur3's finaliser); xorshift must not start at 0.
            uint s = seed;
            s ^= s >> 16; s *= 0x85ebca6bu;
            s ^= s >> 13; s *= 0xc2b2ae35u;
            s ^= s >> 16;
            _s = s == 0 ? 0x9e3779b9u : s;
        }

        /// <summary>0 up to, not including, 1.</summary>
        internal double Next01()
        {
            _s ^= _s << 13;
            _s ^= _s >> 17;
            _s ^= _s << 5;
            return _s / 4294967296.0;
        }

        internal double Range(double a, double b) => a + (b - a) * Next01();

        internal int Sign() => Next01() < 0.5 ? -1 : 1;
    }
}
