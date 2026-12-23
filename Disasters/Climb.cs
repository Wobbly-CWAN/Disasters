using System;

namespace Disasters
{
    /// <summary>Whether something solid is in the way: how far off, and which way it faces.</summary>
    internal delegate bool Feeler(V3 from, V3 way, double reach, out double distance, out V3 normal);

    /// <summary>Takes someone lifted round what is in their way: out from under a ledge or a canopy first, straight up along
    /// a wall, and only over the roof in toward the funnel. Without it the pull holds them against the wall while the lift
    /// holds them under its ledge, and they hang there. It only turns the speed they are given, so nobody is ever put
    /// anywhere: walls stop them as before.</summary>
    internal sealed class Climb
    {
        private const double LookEvery = 0.1, SearchEvery = 0.3, Body = 0.7, Over = 9, AheadOver = 16, OutSpeed = 7, Gap = 0.6, GiveUp = 2.5;
        private const int Ways = 12;
        private static readonly double[] Rings = { 1.5, 3, 5, 8, 12, 18, 26 };

        private double _nextLook = double.NegativeInfinity, _nextSearch, _outSince, _roof;
        private bool _under, _hasOut, _stop;
        private V3 _out;
        private int _skip, _walls;
        private V3 _wallA, _wallB;

        /// <summary>Something is in the way right now.</summary>
        internal bool Busy => _under || _stop || _walls > 0;

        private static readonly V3 Up = new V3(0, 1, 0);

        private static V3 Way(int i) => new V3(Math.Cos(i * 2 * Math.PI / Ways), 0, Math.Sin(i * 2 * Math.PI / Ways));

        // Something over the body's width there: the middle and four points round it that aren't inside a wall.
        private static bool Covered(V3 at, double body, double reach, Feeler feel, out double roof)
        {
            roof = reach;
            bool any = false;
            for (int i = -1; i < 4; i++)
            {
                var side = i < 0 ? default : Way(i * 3);
                if (i >= 0 && feel(at, side, body, out _, out _)) continue;
                if (!feel(at + side * body, Up, reach, out var far, out _)) continue;
                any = true;
                roof = Math.Min(roof, far);
            }
            return any;
        }

        /// <param name="wanted">The speed the lift wants.</param>
        /// <param name="climb">How fast it goes up when nothing slows it.</param>
        /// <param name="half">Half its width.</param>
        internal V3 Steer(V3 wanted, V3 position, double climb, double half, double now, Feeler feel)
        {
            double body = Math.Max(Body, half);
            if (now >= _nextLook)
            {
                _nextLook = now + LookEvery;
                Look(wanted, position, body, now, feel);
            }
            if (_under)
            {
                if (!_hasOut) return new V3(0, climb, 0);
                var to = (_out - position).Flat;
                double far = to.Length;
                var go = far > 0.1 ? to * (Math.Min(OutSpeed, 2 + 3 * far) / far) : default;
                // Not pressed up against it, or its grip would hold them.
                go.Y = _roof > body + 1.5 ? Math.Min(climb, 2 * (_roof - body - 1.5)) : -1;
                return go;
            }
            if (_stop) return new V3(0, climb, 0) + Off();
            if (_walls == 0) return wanted;
            var along = Slide(wanted.Flat) + Off();
            along.Y = Math.Max(climb, wanted.Y);
            return along;
        }

        // A little away from the walls, so that none of them grips.
        private V3 Off() => (_walls > 0 ? _wallA * Gap : default) + (_walls > 1 ? _wallB * Gap : default);

        private V3 Slide(V3 v)
        {
            v = Without(v, _wallA);
            if (_walls < 2) return v;
            v = Without(v, _wallB);
            // Into a corner: only up.
            return v.X * _wallA.X + v.Z * _wallA.Z < -1e-6 ? default : v;
        }

        private static V3 Without(V3 v, V3 wall)
        {
            double into = v.X * wall.X + v.Z * wall.Z;
            return into < 0 ? v - wall * into : v;
        }

        private void Look(V3 wanted, V3 position, double body, double now, Feeler feel)
        {
            bool was = _under;
            _under = Covered(position, body, body + Over, feel, out _roof);
            _walls = 0;
            _stop = false;
            if (_under)
            {
                if (!was) { _hasOut = false; _nextSearch = now; _skip = 0; }
                // That way out doesn't work: the next one.
                if (_hasOut && now - _outSince > GiveUp) { _hasOut = false; _skip++; _nextSearch = now; }
                if (_hasOut && (_out - position).Flat.Length < 0.3) { _hasOut = false; _nextSearch = now; }
                if (!_hasOut && now >= _nextSearch) Search(position, body, now, feel);
                return;
            }
            _hasOut = false;
            var flat = wanted.Flat;
            for (int i = 0; i < 2 && flat.Length > 0.5; i++)
            {
                double speed = flat.Length;
                if (!feel(position, flat * (1 / speed), body + 1 + 0.45 * speed, out _, out var normal)) break;
                var facing = normal.Flat;
                if (facing.Length < 0.3) break;
                facing = facing * (1 / facing.Length);
                if (_walls++ == 0) _wallA = facing; else _wallB = facing;
                flat = Slide(flat);
            }
            // Not in under something on the way: up past it first.
            double go = flat.Length;
            for (int i = 1; i <= 2 && go > 0.5 && !_stop; i++)
                _stop = Covered(position + flat * (0.25 * i), body, AheadOver, feel, out _);
        }

        // The nearest place with open sky that nothing is in front of.
        private void Search(V3 position, double body, double now, Feeler feel)
        {
            _nextSearch = now + SearchEvery;
            int skip = _skip;
            foreach (double ring in Rings)
                for (int i = 0; i < Ways; i++)
                {
                    var way = Way(i);
                    if (feel(position, way, ring + body, out _, out _)) continue;
                    var at = position + way * ring;
                    if (Covered(at, body, AheadOver, feel, out _)) continue;
                    if (skip-- > 0) continue;
                    _out = at;
                    _hasOut = true;
                    _outSince = now;
                    return;
                }
            _skip = 0;
        }
    }
}
