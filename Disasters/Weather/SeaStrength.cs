using System;

namespace Disasters.Weather
{
    /// <summary>One number for how rough the sea is (0 calm, 1 rain, 2 storm, 3 disaster), eased slowly, and the metres it
    /// makes.</summary>
    internal sealed class SeaStrength
    {
        internal const double Most = 3;
        /// <summary>Waves this high hold boats and are drawn.</summary>
        private const double On = 0.2, Rest = 0.001;
        // The height follows no faster, so a slider doesn't throw boats; "wavenow" gets there in 10 s at most.
        private const double HeightRate = 1, NowRate = Most / 10;

        internal double Strength { get; private set; }
        internal double Target { get; private set; }
        /// <summary>The waves' height in metres, as really met.</summary>
        internal double Height { get; private set; }
        /// <summary>The height the sea is on its way to.</summary>
        internal double Goal { get; private set; }
        private double _asked, _quick;
        private bool _ignore;
        /// <summary>Asked to calm in a hurry, and not there yet.</summary>
        internal bool Hurried => _quick > 0;

        /// <summary>For a flood or a tsunami: the sea is at least this rough. Null takes it back.</summary>
        internal void Ask(double? strength) => _asked = strength ?? 0;

        /// <param name="ignoreWeather">The weather counts as calm.</param>
        /// <param name="seconds">Above 0: it calms in that time; 0 leaves a hurry already asked for.</param>
        internal void Settle(bool ignoreWeather, double seconds)
        {
            _ignore = ignoreWeather;
            if (seconds > 0) _quick = seconds;
        }

        /// <summary>What the game's weather asks for. <paramref name="rain"/>: 0 none, 1 light, 2 heavy.</summary>
        internal static double FromWeather(bool storm, int rain) => storm ? 2 : rain == 2 ? 1.5 : rain == 1 ? 1 : 0;

        internal static double Metres(double strength, double calm, double rain, double storm, double disaster)
        {
            double s = Math.Max(0, Math.Min(Most, strength));
            return s <= 1 ? calm + (rain - calm) * s : s <= 2 ? rain + (storm - rain) * (s - 1) : storm + (disaster - storm) * (s - 2);
        }

        /// <summary>Drawn from <see cref="On"/> upwards; given back once the sea has come to rest under it.</summary>
        internal static bool Up(bool was, double height, double goal) =>
            height >= On || was && !(goal < On && Math.Abs(height - goal) <= Rest);

        /// <param name="allowed">Off: the sea goes flat.</param>
        /// <param name="weather">What the weather asks for.</param>
        /// <param name="now">Above 0 replaces the weather.</param>
        /// <param name="time">Seconds from calm to a storm.</param>
        internal void Tick(double seconds, bool allowed, double weather, double now, double time,
                           double waves, double calm, double rain, double storm, double disaster)
        {
            if (!allowed)
            {
                Strength = Target = Goal = 0;
                Height = Towards(Height, 0, HeightRate * seconds);
                return;
            }
            Target = Math.Min(Most, now > 0 ? now : Math.Max(_ignore ? 0 : weather, _asked));
            double rate = (Target > Strength ? 2 : 1) / time;
            if (now > 0) rate = Math.Max(rate, NowRate);
            // Two is from a storm to calm.
            if (Target < Strength && _quick > 0) rate = Math.Max(rate, 2 / _quick);
            if (Target >= Strength) _quick = 0;
            Strength = Towards(Strength, Target, rate * seconds);
            Goal = Math.Min(SeaShape.Most, Metres(Target, calm, rain, storm, disaster) * waves);
            Height = Towards(Height, Math.Min(SeaShape.Most, Metres(Strength, calm, rain, storm, disaster) * waves), HeightRate * seconds);
        }

        internal void Reset()
        {
            Strength = Target = Height = Goal = 0;
            _asked = _quick = 0;
            _ignore = false;
        }

        private static double Towards(double from, double to, double step) =>
            Math.Abs(to - from) <= step ? to : from + Math.Sign(to - from) * step;
    }
}
