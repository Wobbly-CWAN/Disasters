using System;

namespace Disasters.Weather
{
    /// <summary>How loud the storm's sound is, without the game: two loops by the sea's height and how near the water is, and
    /// splashes where crests break.</summary>
    internal static class StormMix
    {
        internal const float WindVolume = 1.2f, SeaVolume = 2.6f;
        private const double Inside = 0.4, Under = 0.3, UnderPitch = 0.8;
        /// <summary>The part of our wind that gives way to another's.</summary>
        private const double Ducked = 0.85;

        /// <summary>What the loops make of the wavesound setting: all of it up to 1, less of what is over, or they clip.</summary>
        internal static double Loud(double wavesound) => wavesound <= 1 ? wavesound : 1 + 0.4 * (wavesound - 1);

        /// <summary>The wind's swell, at a time in seconds.</summary>
        internal static double Gust(double t) =>
            1 + 0.15 * (Math.Sin(2 * Math.PI * t / 17) + Math.Sin(2 * Math.PI * t / 7.3) + Math.Sin(2 * Math.PI * t / 3.1));

        /// <summary>How much of the sea a camera has round it, 0 to 1.</summary>
        /// <param name="wet">The share of the places round it that are water.</param>
        /// <param name="over">Metres over the sea's level.</param>
        internal static double Near(double wet, double over) =>
            Math.Min(1, 1.5 * wet) * (1 - 0.8 * BoatRules.Clamp((over - 30) / 170, 0, 1));

        /// <summary>The two loops' shares for one camera, before their own volumes, and their pitch.</summary>
        /// <param name="other">Another wind's share, 0 to 1.</param>
        internal static (double Wind, double Sea, double Pitch) Loops(double height, double near, double gust, bool inside, bool under,
                                                                     double other)
        {
            double wind = SeaShape.Smooth(1, 12, height) * (0.4 + 0.6 * near) * gust * (1 - Ducked * BoatRules.Clamp(other, 0, 1));
            double sea = SeaShape.Smooth(0.3, 10, height) * near;
            // Over a storm's waves they only get deeper: a disaster's sea sounds bigger.
            double pitch = 1 - 0.1 * BoatRules.Clamp((height - 12) / 4, 0, 1);
            double room = (inside ? Inside : 1) * (under ? Under : 1);
            return (wind * room, sea * room, under ? pitch * UnderPitch : pitch);
        }

        /// <summary>A crest's splash: how loud (0 to 1) and at what pitch.</summary>
        internal static (double Volume, double Pitch) Splash(double height, bool inside)
        {
            double big = SeaShape.Smooth(2, 12, height);
            return (big * (inside ? Inside : 1), 1.1 - 0.3 * big);
        }

        /// <summary>A crest or a slam against a boat, by its number.</summary>
        internal static double Knock(double value) => 0.5 * BoatRules.Clamp(value / 12, 0, 1);

        /// <summary>Another's share of the wind, which counts only while it is told again.</summary>
        internal static double Other(double share, int framesSince) => framesSince < 2 ? share : 0;
    }

    /// <summary>Which of the watched places make a splash now: one whose water turns white, not too soon after any other, and
    /// not the same place again for a while.</summary>
    internal sealed class Crests
    {
        private const double Breaking = 0.5, Between = 0.7, Again = 4;
        private readonly double[] _white, _last;
        private double _any = double.NegativeInfinity;

        internal Crests(int places)
        {
            _white = new double[places];
            _last = new double[places];
            for (int i = 0; i < places; i++) _last[i] = double.NegativeInfinity;
        }

        internal bool Step(int place, double white, double now)
        {
            bool broke = white >= Breaking && _white[place] < Breaking;
            _white[place] = white;
            if (!broke || now - _any < Between || now - _last[place] < Again) return false;
            _any = _last[place] = now;
            return true;
        }
    }
}
