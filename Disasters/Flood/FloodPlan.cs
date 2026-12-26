using System;

namespace Disasters.Flood
{
    // Stored by name in the world's settings. Small is only what Random draws, and the console's. Mountain is only ever asked for,
    // from the summon page or the console: Random never draws it and the world's settings don't offer it.
    internal enum FloodSize { Random, Small, Medium, Big, Beach, Mountain }

    internal enum FloodPhase { Warning, Climb, Streets, High, Fall, After }

    /// <summary>The sea as a new flood finds it: its level, and metres a second, under 0 while it falls.</summary>
    internal readonly struct FloodStart
    {
        internal readonly double Level, Speed;

        internal FloodStart(double level, double speed)
        {
            Level = level;
            Speed = speed;
        }
    }

    /// <summary>One flood without the game: the sea's level as a function of the seed and the age in seconds alone.</summary>
    internal sealed class FloodPlan
    {
        internal const double Flat = 6.5, Highest = 225, CityStreets = 39.3, BeachStreets = 11.5, MostSpeed = 0.4;
        /// <summary>A mountain flood's own limit: at 0.4 m/s it would rise for 20 minutes.</summary>
        internal const double MountainSpeed = 1;
        internal const double Warning = 60, High = 90, After = 300;
        /// <summary>Taking over from a sea that goes down: its warning, the fastest it lowers, how far over the new peak it may
        /// stay, how long it brakes and the shortest rise.</summary>
        internal const double AgainWarning = 20, MostFall = 0.8, Near = 0.3, LeastBrake = 3, MostBrake = 6, BrakeBy = 0.5, LeastRise = 10;
        /// <summary>The level creeps this far up over the warning's last seconds.</summary>
        private const double CreepFrom = 40, Creep = 0.5;
        private const double BeachClimb = 45, Climb = 105, Rise = 300, FallToStreets = 195, FallToFlat = 105;
        /// <summary>In the streets the pace grows from 1 - Push to 1 + Push times its mean: the strongest push comes last.</summary>
        private const double Push = 0.5;
        private const double Swing = 0.15, SwingTime = 45, Surge = 0.6, Surge1 = 2 * Math.PI / 40, Surge2 = 2 * Math.PI / 67;

        /// <summary>The lowest and highest peak of a size, drawn evenly between for each flood. Small is what Random draws for
        /// "the city's streets". A beach one stays under the village's lowest road (20.4), and every other is over the city's
        /// streets (39.3 to 40).</summary>
        internal static (double Low, double High) Peaks(FloodSize size) =>
            size == FloodSize.Mountain ? (200, Highest) : size == FloodSize.Big ? (60, 70) : size == FloodSize.Medium ? (45, 55)
            : size == FloodSize.Beach ? (15, 20.3) : (43, 45);

        /// <summary>The middle of a size's range, for how long one takes.</summary>
        internal static double Middle(FloodSize size) => (Peaks(size).Low + Peaks(size).High) / 2;

        /// <summary>The size drawn, never Random.</summary>
        internal readonly FloodSize Size;
        internal readonly double Peak, Streets;

        private readonly double _climb, _surging, _down, _out, _phase1, _phase2, _whole, _high, _waves;
        // Taking over: the level and the speed it began with, how long it brakes, where it comes to rest and where the streets'
        // part starts from.
        private readonly bool _moving;
        private readonly double _warning = Warning, _from, _speed, _brake, _base, _foot;
        /// <summary>Took over above its peak: it goes on down to it.</summary>
        internal readonly bool Lowers;
        // An early end: from what age, what level and in how long. From infinity, there is none.
        private readonly double _endAt = double.PositiveInfinity, _endFrom, _endTakes;

        /// <param name="length">The "Flood length" setting, 0.5 to 2.</param>
        /// <param name="high">Seconds it stays at its peak.</param>
        /// <param name="waves">The strength of storm it asks of the sea.</param>
        internal FloodPlan(uint seed, FloodSize size, double length = 1, double high = High, double waves = 2, FloodStart? from = null,
                           double? peak = null)
        {
            _high = high;
            _waves = waves;
            var rng = new Rng(seed);
            double draw = rng.Next01();
            Size = size != FloodSize.Random ? size : draw < 0.6 ? FloodSize.Small : draw < 0.85 ? FloodSize.Medium : FloodSize.Big;
            // Always drawn, so that the rest of the flood is the same with a peak given.
            var (low, top) = Peaks(Size);
            double drawn = rng.Range(low, top);
            Peak = Math.Min(Highest, peak ?? drawn);
            Streets = Size == FloodSize.Beach ? BeachStreets : CityStreets;
            _phase1 = rng.Range(0, 2 * Math.PI);
            _phase2 = rng.Range(0, 2 * Math.PI);

            length = Math.Max(0.5, Math.Min(2, length));
            double climb = Size == FloodSize.Beach ? BeachClimb : Climb, under = Streets - 1;
            double most = Size == FloodSize.Mountain ? MountainSpeed : MostSpeed;
            if (from is FloodStart start)
            {
                _moving = true;
                _from = start.Level;
                _speed = Math.Min(0, start.Speed);
                double a = -_speed;
                _brake = a < 1e-6 || _from - Flat < 1e-6 ? 0
                    : Math.Min(Math.Max(LeastBrake, Math.Min(MostBrake, a / BrakeBy)), 1.6 * (_from - Flat) / a);
                // Where it comes to rest; never under the flat sea.
                double turn = _from + _speed * _brake / 2;
                Lowers = turn > Peak - Near;
                if (Lowers)
                {
                    Peak = Math.Min(Peak, turn);
                    double down = _from - Peak;
                    _warning = _climb = 0;
                    _surging = down < 1e-6 ? 0 : Math.Max(1.5 * down / Math.Max(MostFall, a), a < 1e-9 ? 3 : Math.Min(3, 3 * down / a));
                }
                else
                {
                    _warning = AgainWarning;
                    _base = turn;
                    _foot = Math.Max(Streets, turn);
                    _climb = turn >= Streets ? 0
                        : Math.Max(climb * length * (Streets - turn) / (Streets - Flat - Creep), (Streets - turn) / most);
                    _surging = Math.Max(LeastRise, (Rise - climb) * length * (Peak - _foot) / (Peak - Streets));
                    while ((Peak - _foot) * (1 + Surge) * (1 + Push) / Surged(_surging) > most) _surging += 1;
                    _whole = Surged(_surging);
                }
            }
            else
            {
                _climb = Math.Max(climb * length, (Streets - Flat - Creep) / most);
                _surging = (Rise - climb) * length;
                while ((Peak - Streets) * (1 + Surge) * (1 + Push) / Surged(_surging) > most) _surging += 1;
                _whole = Surged(_surging);
            }
            _down = Math.Max(FallToStreets * length, (Peak - under) / most);
            _out = Math.Max(FallToFlat * length, (under - Flat) / most);
        }

        private FloodPlan(FloodPlan of, double at, double takes)
        {
            Size = of.Size;
            Peak = of.Peak;
            Streets = of.Streets;
            _climb = of._climb;
            _surging = of._surging;
            _down = of._down;
            _out = of._out;
            _phase1 = of._phase1;
            _phase2 = of._phase2;
            _whole = of._whole;
            _high = of._high;
            _waves = of._waves;
            _moving = of._moving;
            _warning = of._warning;
            _from = of._from;
            _speed = of._speed;
            _brake = of._brake;
            _base = of._base;
            _foot = of._foot;
            Lowers = of.Lowers;
            _endAt = at;
            _endFrom = of.LevelAt(at);
            _endTakes = Math.Max(0.001, takes);
        }

        // A whole number of swings to a stay, so that the fall starts from the peak: 45 s with the usual 90.
        private double SwingPeriod => _high / Math.Max(1, Math.Round(_high / SwingTime));

        /// <summary>Seconds of its warning.</summary>
        internal double WarningTime => _warning;

        /// <summary>The age a phase begins at, when nothing ends the flood early.</summary>
        internal double Begins(FloodPhase phase)
        {
            double t = 0;
            if (phase == FloodPhase.Warning) return t;
            t += _warning;
            if (phase == FloodPhase.Climb) return t;
            t += _climb;
            if (phase == FloodPhase.Streets) return t;
            t += _surging;
            if (phase == FloodPhase.High) return t;
            t += _high;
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

        /// <summary>The age until which the waves are the flood's own: the top with the usual stay, and with a longer one 90 s
        /// before the fall.</summary>
        internal double WavesUntil => Begins(FloodPhase.High) + (_high - High);

        /// <summary>The strength of storm the flood was made with.</summary>
        internal double Waves => _waves;

        /// <summary>Seconds it stays at its peak.</summary>
        internal double Stay => _high;

        /// <summary>The strength of storm the flood asks of the sea, null once it has handed the storm back.</summary>
        internal double? Storm(double age) => PhaseAt(age) < FloodPhase.Fall && age < WavesUntil ? _waves : (double?)null;

        internal double LevelAt(double age)
        {
            if (age >= _endAt)
            {
                double s = (age - _endAt) / _endTakes;
                return s >= 1 ? Flat : _endFrom + (Flat - _endFrom) * s * s * (3 - 2 * s);
            }
            var phase = PhaseAt(age);
            double t = age - Begins(phase), under = Streets - 1;
            if (_moving && phase <= FloodPhase.Streets) return MovingLevel(phase, t);
            switch (phase)
            {
                case FloodPhase.Warning: return age <= CreepFrom ? Flat : Flat + Creep * (age - CreepFrom) / (Warning - CreepFrom);
                case FloodPhase.Climb: return Flat + Creep + (Streets - Flat - Creep) * t / _climb;
                case FloodPhase.Streets:
                    double u = Surged(t) / _whole;
                    return Streets + (Peak - Streets) * u * (1 - Push + Push * u);
                case FloodPhase.High: return Peak - Swing * (1 - Math.Cos(2 * Math.PI * t / SwingPeriod)) / 2;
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
            if (_moving && phase <= FloodPhase.Streets) return MovingRate(phase, t);
            switch (phase)
            {
                case FloodPhase.Warning: return age < CreepFrom ? 0 : Creep / (Warning - CreepFrom);
                case FloodPhase.Climb: return (Streets - Flat - Creep) / _climb;
                case FloodPhase.Streets:
                    return (Peak - Streets) * (1 + Surge * (Math.Sin(Surge1 * t + _phase1) + Math.Sin(Surge2 * t + _phase2)) / 2) / _whole
                           * (1 - Push + 2 * Push * Surged(t) / _whole);
                case FloodPhase.High: return -Swing * Math.PI / SwingPeriod * Math.Sin(2 * Math.PI * t / SwingPeriod);
                case FloodPhase.Fall: return t < _down ? (under - Peak) / _down : (Flat - under) / _out;
                default: return 0;
            }
        }

        // Warning, climb and streets of one that took over: it brakes, waits and rises, or goes on down to its peak.
        private double MovingLevel(FloodPhase phase, double t)
        {
            if (phase == FloodPhase.Warning) return t < _brake ? _from + _speed * (t - t * t / (2 * _brake)) : _base;
            if (phase == FloodPhase.Climb) return _base + (Streets - _base) * t / _climb;
            if (Lowers)
            {
                double v = t / _surging;
                return Peak + (_from - Peak) * (1 - v * v * (3 - 2 * v)) + _speed * _surging * v * (1 - v) * (1 - v);
            }
            double u = Surged(t) / _whole;
            return _foot + (Peak - _foot) * u * (1 - Push + Push * u);
        }

        private double MovingRate(FloodPhase phase, double t)
        {
            if (phase == FloodPhase.Warning) return t < _brake ? _speed * (1 - t / _brake) : 0;
            if (phase == FloodPhase.Climb) return (Streets - _base) / _climb;
            if (Lowers)
            {
                double v = t / _surging;
                return -6 * (_from - Peak) * v * (1 - v) / _surging + _speed * (1 - 4 * v + 3 * v * v);
            }
            return (Peak - _foot) * (1 + Surge * (Math.Sin(Surge1 * t + _phase1) + Math.Sin(Surge2 * t + _phase2)) / 2) / _whole
                   * (1 - Push + 2 * Push * Surged(t) / _whole);
        }

        // The seconds of even rising that the first t seconds of surging are worth: the integral of 1 + 0.6 x the mean of two sines.
        private double Surged(double t) =>
            t + Surge / 2 * ((Math.Cos(_phase1) - Math.Cos(Surge1 * t + _phase1)) / Surge1 + (Math.Cos(_phase2) - Math.Cos(Surge2 * t + _phase2)) / Surge2);
    }
}
