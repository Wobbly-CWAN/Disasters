using System;

namespace Disasters
{
    /// <summary>One air raid siren: where it stands and how its rotor runs. The recordings are the full-speed tone; the
    /// wind-up, the wail and the wind-down come from the rotor's speed, as in a real one: the motor pulls it up fast, and
    /// without the motor it runs down slowly. So a stop fits at any moment.</summary>
    internal sealed class SirenPlan
    {
        internal readonly struct Site
        {
            internal readonly string Name;
            internal readonly double X, Y, Z;
            /// <summary>Which recording: 0 Devonport, 1 Prague, 2 tornado warning.</summary>
            internal readonly int Tone;
            internal Site(string name, double x, double y, double z, int tone) { Name = name; X = x; Y = y; Z = z; Tone = tone; }
        }

        /// <summary>On roofs, about 5 m over the rooms' ceilings.</summary>
        internal static readonly Site[] Sites =
        {
            new Site("fire station", -49, 57, -232, 0),
            new Site("TV studio", -297, 107, -89, 0),
            new Site("theme park", -188, 48, -430, 1),
            new Site("museum", -633, 79, -274, 0),
            new Site("mall", 272, 59, -226, 2),
            new Site("village post office", 543, 46, 47, 0),
            new Site("east train station", 247, 35, 264, 1),
            new Site("beach houses", -253, 58, 99, 2),
            new Site("docks", -824, 16, -437, 1),
            new Site("marina", 879, 17, -116, 0),
            new Site("farm", -1022, 69, 117, 0),
            new Site("lumber mill", -1058, 72, 785, 1),
            new Site("mountain petrol station", -538, 167, 747, 0),
            new Site("weather station", 225, 119, 682, 2),
            new Site("space centre", 1188, 41, 202, 2),
            new Site("jungle", 1384, 17, 584, 1),
            new Site("island mansions", 464, 37, -846, 0),
            new Site("golf club", 1051, 96, -1008, 1),
            new Site("resort", 488, 23, -1194, 2),
        };

        /// <summary>This many are heard at once, the loudest ones.</summary>
        internal const int MostHeard = 6;
        internal const double SoundSpeed = 343, MostLag = 4;
        // Below this speed the horn gives no tone.
        private const double Silent = 0.22, Full = 0.36;

        internal readonly int Index;
        /// <summary>Its own pitch and loudness, a little off the others.</summary>
        internal readonly double Tune, Loud;
        private readonly double _up, _down, _hold, _off, _on, _run, _rest, _startExtra, _stopExtra;
        private double _start = double.PositiveInfinity, _stop = double.NegativeInfinity;

        /// <summary>The rotor's speed as it is heard, 0 to 1.</summary>
        internal double Speed { get; private set; }

        internal SirenPlan(int index)
        {
            Index = index;
            var rng = new Rng(0x51e7a1u + (uint)index * 7919u);
            Tune = 1 + rng.Range(0.006, 0.04) * rng.Sign();
            Loud = rng.Range(0.75, 1.1);
            // Measured on the recordings: up with 1.1 s, down with 11 (Prague) to 20 s (Devonport).
            _up = rng.Range(0.9, 1.6);
            _down = rng.Range(11, 18);
            _hold = rng.Range(6, 12);
            _off = rng.Range(4.5, 6.5);
            _on = rng.Range(5.5, 8.5);
            _run = rng.Range(70, 120);
            _rest = rng.Range(22, 32);
            _startExtra = rng.Range(0, 4);
            // Short, so they are quiet by the time a warned tornado touches down; their own run-down times still part them.
            _stopExtra = rng.Range(0, 0.5);
        }

        /// <summary>A tornado is coming from this far away: the near ones sound first.</summary>
        internal void Start(double now, double tornado)
        {
            _start = now + 0.5 + Math.Min(9, 6 * tornado / 1000) + _startExtra;
            _stop = double.PositiveInfinity;
        }

        internal void Stop(double now)
        {
            if (_stop > now) _stop = now + _stopExtra;
        }

        /// <summary>Moves the rotor on. <paramref name="lag"/> is how long its sound takes to the listener.</summary>
        internal void Step(double now, double lag, double seconds)
        {
            double heard = now - lag;
            bool motor = heard >= _start && heard < _stop && Motor(heard - _start);
            double aim = motor ? 1 : 0;
            Speed = aim + (Speed - aim) * Math.Exp(-Math.Max(0, seconds) / (motor ? _up : _down));
        }

        // Up and held once, then the motor off and on for the wail. Every couple of minutes it rests, never all together.
        private bool Motor(double t)
        {
            if (t < _hold) return true;
            double u = (t - _hold) % (_run + _rest);
            return u < _run && u % (_off + _on) >= _off;
        }

        /// <summary>The level its speed gives, 0 to 1: the recordings lose 5 dB at .8 and 11 at .52.</summary>
        internal static double Level(double speed) => Math.Pow(speed, 2.1) * LifeCurve.S(Silent, Full, speed);

        private static readonly double[] Distances = { 50, 150, 400, 800, 1200, 2000, 3000 };
        private static readonly double[] Decibels = { 0, -3, -8, -14, -20, -30, -42 };

        /// <summary>How loud one at full speed is this far off, against one close by.</summary>
        internal static double Gain(double distance)
        {
            int last = Distances.Length - 1;
            if (distance <= Distances[0]) return 1;
            if (distance >= Distances[last]) return 0;
            int i = 0;
            while (distance > Distances[i + 1]) i++;
            double db = LifeCurve.Lerp(Decibels[i], Decibels[i + 1], (distance - Distances[i]) / (Distances[i + 1] - Distances[i]));
            // Out completely at the last one.
            return Math.Pow(10, db / 20) * (1 - LifeCurve.S(2400, 3000, distance));
        }

        /// <summary>The share that goes through the dull, echoing path.</summary>
        internal static double Far(double distance, bool indoors) => Math.Max(indoors ? 0.85 : 0, LifeCurve.S(100, 600, distance));

        /// <summary>Times the level: they give way to a tornado close by.</summary>
        internal static double UnderWind(double wind) => 1 - 0.5 * Math.Max(0, Math.Min(1, wind));
    }
}
