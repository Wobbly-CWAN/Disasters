using System;

namespace Disasters.Flood
{
    internal enum FloodSize { Random, Small, Medium, Big }

    internal enum FloodPhase { Warning, Climb, Streets, High, Fall, After }

    /// <summary>One flood without the game: the sea's level as a function of the seed and the age in seconds alone.</summary>
    internal sealed class FloodPlan
    {
        internal const double Flat = 6.5, Highest = 60, VillageStreets = 21.3, CityStreets = 39.3, MostSpeed = 0.25;
        internal const double Warning = 60, High = 90, After = 300;
        /// <summary>The level creeps this far up over the warning's last seconds.</summary>
        private const double CreepFrom = 40, Creep = 0.5;
        private const double Rise = 600, FallToStreets = 390, FallToFlat = 210;
        private const double Swing = 0.15, SwingTime = 45, Surge = 0.6, Surge1 = 2 * Math.PI / 40, Surge2 = 2 * Math.PI / 67;

        /// <summary>The size drawn, never Random.</summary>
        internal readonly FloodSize Size;
        /// <summary>A small flood of the village: the city stays dry.</summary>
        internal readonly bool Village;
        internal readonly double Peak, Streets;

        private readonly double _climb, _surging, _down, _out, _phase1, _phase2, _whole;
        // An early end: from what age, what level and in how long. From infinity, there is none.
        private readonly double _endAt = double.PositiveInfinity, _endFrom, _endTakes;

        /// <param name="village">Most players are on the village island below y 38: a small flood is the village's.</param>
        /// <param name="length">The "Flood length" setting, 0.5 to 1.5.</param>
        internal FloodPlan(uint seed, FloodSize size, bool village, double length = 1)
        {
            var rng = new Rng(seed);
            double draw = rng.Next01();
            Size = size != FloodSize.Random ? size : draw < 0.6 ? FloodSize.Small : draw < 0.85 ? FloodSize.Medium : FloodSize.Big;
            Village = village && Size == FloodSize.Small;
            Peak = Math.Min(Highest, Size == FloodSize.Big ? rng.Range(58, 60) : Size == FloodSize.Medium ? rng.Range(45, 48)
                            : Village ? rng.Range(25.3, 26.7) : rng.Range(41, 42));
            Streets = Village ? VillageStreets : CityStreets;
            _phase1 = rng.Range(0, 2 * Math.PI);
            _phase2 = rng.Range(0, 2 * Math.PI);

            length = Math.Max(0.5, Math.Min(1.5, length));
            double climb = Village ? 150 : 210, under = Streets - 1;
            _climb = Math.Max(climb * length, (Streets - Flat - Creep) / MostSpeed);
            _surging = (Rise - climb) * length;
            while ((Peak - Streets) * (1 + Surge) / Surged(_surging) > MostSpeed) _surging += 1;
            _whole = Surged(_surging);
            _down = Math.Max(FallToStreets * length, (Peak - under) / MostSpeed);
            _out = Math.Max(FallToFlat * length, (under - Flat) / MostSpeed);
        }

        private FloodPlan(FloodPlan of, double at, double takes)
        {
            Size = of.Size;
            Village = of.Village;
            Peak = of.Peak;
            Streets = of.Streets;
            _climb = of._climb;
            _surging = of._surging;
            _down = of._down;
            _out = of._out;
            _phase1 = of._phase1;
            _phase2 = of._phase2;
            _whole = of._whole;
            _endAt = at;
            _endFrom = of.LevelAt(at);
            _endTakes = Math.Max(0.001, takes);
        }

        /// <summary>The age a phase begins at, when nothing ends the flood early.</summary>
        internal double Begins(FloodPhase phase)
        {
            double t = 0;
            if (phase == FloodPhase.Warning) return t;
            t += Warning;
            if (phase == FloodPhase.Climb) return t;
            t += _climb;
            if (phase == FloodPhase.Streets) return t;
            t += _surging;
            if (phase == FloodPhase.High) return t;
            t += High;
            if (phase == FloodPhase.Fall) return t;
            return t + _down + _out;
        }

        /// <summary>The same flood ending now: eased from the level it has to the flat sea.</summary>
        internal FloodPlan Fall(double ageNow, double seconds) => new FloodPlan(this, ageNow, seconds);

        internal FloodPhase PhaseAt(double age)
        {
            if (age >= _endAt) return age < _endAt + _endTakes ? FloodPhase.Fall : FloodPhase.After;
            for (var phase = FloodPhase.After; phase > FloodPhase.Warning; phase--)
                if (age >= Begins(phase)) return phase;
            return FloodPhase.Warning;
        }

        /// <summary>The strength of storm the flood asks of the sea, null once it has handed the storm back.</summary>
        internal double? Storm(double age) => PhaseAt(age) <= FloodPhase.Streets ? 2 : (double?)null;

        internal double LevelAt(double age)
        {
            if (age >= _endAt)
            {
                double s = (age - _endAt) / _endTakes;
                return s >= 1 ? Flat : _endFrom + (Flat - _endFrom) * s * s * (3 - 2 * s);
            }
            var phase = PhaseAt(age);
            double t = age - Begins(phase), under = Streets - 1;
            switch (phase)
            {
                case FloodPhase.Warning: return age <= CreepFrom ? Flat : Flat + Creep * (age - CreepFrom) / (Warning - CreepFrom);
                case FloodPhase.Climb: return Flat + Creep + (Streets - Flat - Creep) * t / _climb;
                case FloodPhase.Streets: return Streets + (Peak - Streets) * Surged(t) / _whole;
                case FloodPhase.High: return Peak - Swing * (1 - Math.Cos(2 * Math.PI * t / SwingTime)) / 2;
                case FloodPhase.Fall:
                    return t < _down ? Peak + (under - Peak) * t / _down : under + (Flat - under) * (t - _down) / _out;
                default: return Flat;
            }
        }

        /// <summary>Metres a second the level rises, under 0 while it falls.</summary>
        internal double RateAt(double age)
        {
            if (age >= _endAt)
            {
                double s = (age - _endAt) / _endTakes;
                return s >= 1 ? 0 : (Flat - _endFrom) * 6 * s * (1 - s) / _endTakes;
            }
            var phase = PhaseAt(age);
            double t = age - Begins(phase), under = Streets - 1;
            switch (phase)
            {
                case FloodPhase.Warning: return age < CreepFrom ? 0 : Creep / (Warning - CreepFrom);
                case FloodPhase.Climb: return (Streets - Flat - Creep) / _climb;
                case FloodPhase.Streets:
                    return (Peak - Streets) * (1 + Surge * (Math.Sin(Surge1 * t + _phase1) + Math.Sin(Surge2 * t + _phase2)) / 2) / _whole;
                case FloodPhase.High: return -Swing * Math.PI / SwingTime * Math.Sin(2 * Math.PI * t / SwingTime);
                case FloodPhase.Fall: return t < _down ? (under - Peak) / _down : (Flat - under) / _out;
                default: return 0;
            }
        }

        // The seconds of even rising that the first t seconds of surging are worth: the integral of 1 + 0.6 x the mean of two sines.
        private double Surged(double t) =>
            t + Surge / 2 * ((Math.Cos(_phase1) - Math.Cos(Surge1 * t + _phase1)) / Surge1 + (Math.Cos(_phase2) - Math.Cos(Surge2 * t + _phase2)) / Surge2);
    }
}
