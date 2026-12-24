using System;

namespace Disasters.Weather
{
    /// <summary>One number for how rough the sea is (0 calm, 1 rain, 2 storm, 3 disaster), eased slowly, and the metres it
    /// makes.</summary>
    internal sealed class SeaStrength
    {
        internal const double Most = 3;
        // The height follows no faster, so a slider doesn't throw boats; "wavenow" gets there in 10 s at most.
        private const double HeightRate = 1, NowRate = Most / 10;

        internal double Strength { get; private set; }
        internal double Target { get; private set; }
        /// <summary>The waves' height in metres, as really met.</summary>
        internal double Height { get; private set; }
        private double _asked;

        /// <summary>For a flood or a tsunami: the sea is at least this rough. Null takes it back.</summary>
        internal void Ask(double? strength) => _asked = strength ?? 0;

        /// <summary>What the game's weather asks for. <paramref name="rain"/>: 0 none, 1 light, 2 heavy.</summary>
        internal static double FromWeather(bool storm, int rain) => storm ? 2 : rain == 2 ? 1.5 : rain == 1 ? 1 : 0;

        internal static double Metres(double strength, double calm, double rain, double storm, double disaster)
        {
            double s = Math.Max(0, Math.Min(Most, strength));
            return s <= 1 ? calm + (rain - calm) * s : s <= 2 ? rain + (storm - rain) * (s - 1) : storm + (disaster - storm) * (s - 2);
        }

        /// <param name="allowed">Off: the sea goes flat.</param>
        /// <param name="weather">What the weather asks for.</param>
        /// <param name="now">Above 0 replaces the weather.</param>
        /// <param name="time">Seconds from calm to a storm.</param>
        internal void Tick(double seconds, bool allowed, double weather, double now, double time,
                           double waves, double calm, double rain, double storm, double disaster)
        {
            if (!allowed)
            {
                Strength = Target = 0;
                Height = Towards(Height, 0, HeightRate * seconds);
                return;
            }
            Target = Math.Min(Most, now > 0 ? now : Math.Max(weather, _asked));
            double rate = (Target > Strength ? 2 : 1) / time;
            if (now > 0) rate = Math.Max(rate, NowRate);
            Strength = Towards(Strength, Target, rate * seconds);
            Height = Towards(Height, Math.Min(SeaShape.Most, Metres(Strength, calm, rain, storm, disaster) * waves), HeightRate * seconds);
        }

        internal void Reset()
        {
            Strength = Target = Height = 0;
            _asked = 0;
        }

        private static double Towards(double from, double to, double step) =>
            Math.Abs(to - from) <= step ? to : from + Math.Sign(to - from) * step;
    }
}
