using System;
using Disasters.Flood;

namespace Disasters.Tsunami
{
    internal enum TsunamiSize { Beach, City, Farm }

    /// <summary>One tsunami without the game: the game's sea level and the storm as a function of the seed, the size, the
    /// surge's two times and the age in seconds. The surge's front is not in the level here: the sea adds it from place to
    /// place.</summary>
    internal sealed class TsunamiPlan : WaterPlan
    {
        /// <summary>What it goes by until the surge's maps say.</summary>
        internal const double NominalShore = 55, NominalCovered = 145;
        /// <summary>The soonest the surge is launched, and the least seconds from the siren until it is at the shore.
        /// </summary>
        internal const double LeastLaunch = 12, LeastToShore = 100;
        /// <summary>The least seconds from the shore to the hand-over: time to swim to a roof.</summary>
        internal const double LeastToCovered = 90;
        /// <summary>The level under a surge: the seabed by the beaches lies bare.</summary>
        internal const double Low = -1.5;
        private const double DrawFrom = 5, DrawTo = 40, HandOver = 12, High = 20, Fall = 100, Storming = 2;

        /// <summary>The lowest and highest peak of a size, drawn evenly between for each.</summary>
        internal static (double Low, double High) Peaks(TsunamiSize size) =>
            size == TsunamiSize.Farm ? (60, 70) : size == TsunamiSize.City ? (47, 51) : (15, 20.3);

        internal readonly TsunamiSize Size;

        /// <summary>The size of one that comes by itself.</summary>
        internal const TsunamiSize Own = TsunamiSize.City;

        /// <summary>The wave still moves: the strong current, boats and heavy things with it.</summary>
        internal static bool Sweeps(FloodPhase phase) => phase < FloodPhase.High;

        /// <param name="shore">When the front reaches the shore, and <paramref name="covered"/> when it has the land it gets
        /// to: the surge's own, seconds since its launch.</param>
        internal TsunamiPlan(uint seed, TsunamiSize size, double shore = NominalShore, double covered = NominalCovered)
        {
            Size = size;
            var (low, high) = Peaks(size);
            var drawn = new Rng(seed);
            Peak = drawn.Range(low, high);
            // Half of them slower than the settings and half faster.
            double luck = 2 * drawn.Next01() - 1;
            Pace = luck < 0 ? 1 + luck * (1 - Slowest) : 1 + luck * (Fastest - 1);
            Set(shore, covered);
        }

        /// <summary>The surge's times, once its maps are made. Before the age moves anything.</summary>
        internal void Set(double shore, double covered)
        {
            Shore = shore;
            Covered = Math.Max(shore + LeastToCovered, covered);
        }

        /// <summary>The slowest and the fastest pace.</summary>
        internal const double Slowest = 0.85, Fastest = 1.25;

        /// <summary>This one's speed, times the settings', over the sea and over land alike.</summary>
        internal double Pace { get; }

        /// <summary>The front's speeds, m/s, for what the settings say; never outside what a setting can be, so that a slow one
        /// on the slowest setting still outruns everyone on foot.</summary>
        internal double SeaSpeed(double setting) => Math.Max(Tuning.TsunamiSeaLeast, Math.Min(Tuning.TsunamiSeaMost, setting * Pace));
        internal double LandSpeed(double setting) => Math.Max(Tuning.TsunamiLandLeast, Math.Min(Tuning.TsunamiLandMost, setting * Pace));

        internal double Shore { get; private set; }
        /// <summary>The hand-over, seconds since the launch: when the surge has the land it gets to, but no sooner than
        /// <see cref="LeastToCovered"/> after the shore.</summary>
        internal double Covered { get; private set; }

        /// <summary>The age the surge's own clock starts at.</summary>
        internal double Launch => Math.Max(LeastLaunch, LeastToShore - Shore);

        /// <summary>The sirens sound while the sea pulls back and are silent from then on, so that the sea is heard coming.
        /// </summary>
        internal override double SirenFor => 30;

        internal override double Peak { get; }
        internal override double Streets => Size == TsunamiSize.Beach ? FloodPlan.BeachStreets : FloodPlan.CityStreets;
        internal override double WarningTime => Begins(FloodPhase.Climb);
        internal override double WavesUntil => Begins(FloodPhase.Streets);
        internal override double Waves => Storming;
        internal override double Stay => High;
        internal override bool Lowers => false;
        internal override double? Storm(double age) => age < WavesUntil ? Storming : (double?)null;

        /// <summary>Streets is the hand-over: the level comes up to where the surge's water already stands.</summary>
        internal override double Begins(FloodPhase phase)
        {
            if (phase == FloodPhase.Warning) return 0;
            if (phase == FloodPhase.Climb) return Launch + Shore;
            double over = Launch + Covered;
            if (phase == FloodPhase.Streets) return over;
            if (phase == FloodPhase.High) return over + HandOver;
            if (phase == FloodPhase.Fall) return over + HandOver + High;
            return over + HandOver + High + Fall;
        }

        internal override FloodPhase PhaseAt(double age)
        {
            for (var phase = FloodPhase.After; phase > FloodPhase.Warning; phase--)
                if (age >= Begins(phase)) return phase;
            return FloodPhase.Warning;
        }

        /// <summary>Seconds "Stop all" takes to have the sea flat: under the 30 promised, for it is counted in steps.</summary>
        internal const float StopOver = 29f;

        internal override double LevelAt(double age)
        {
            var phase = PhaseAt(age);
            double t = age - Begins(phase);
            switch (phase)
            {
                case FloodPhase.Warning: return Ease(FloodPlan.Flat, Low, age - DrawFrom, DrawTo - DrawFrom);
                case FloodPhase.Climb: return Low;
                case FloodPhase.Streets: return Ease(Low, Peak, t, HandOver);
                case FloodPhase.High: return Peak;
                case FloodPhase.Fall: return Ease(Peak, FloodPlan.Flat, t, Fall);
                default: return FloodPlan.Flat;
            }
        }

        internal override double RateAt(double age)
        {
            var phase = PhaseAt(age);
            double t = age - Begins(phase);
            switch (phase)
            {
                case FloodPhase.Warning: return Rate(FloodPlan.Flat, Low, age - DrawFrom, DrawTo - DrawFrom);
                case FloodPhase.Streets: return Rate(Low, Peak, t, HandOver);
                case FloodPhase.Fall: return Rate(Peak, FloodPlan.Flat, t, Fall);
                default: return 0;
            }
        }

        private static double Ease(double from, double to, double t, double takes)
        {
            double s = Math.Max(0, Math.Min(1, t / takes));
            return from + (to - from) * s * s * (3 - 2 * s);
        }

        private static double Rate(double from, double to, double t, double takes)
        {
            double s = Math.Max(0, Math.Min(1, t / takes));
            return (to - from) * 6 * s * (1 - s) / takes;
        }
    }
}
