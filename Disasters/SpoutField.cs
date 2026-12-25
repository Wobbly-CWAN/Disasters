using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>One tornado as the water torn up at its foot needs it, now.</summary>
    internal struct SpoutSource
    {
        internal int Id;
        internal V3 Foot;
        /// <summary>The foot's radius, the funnel's width by its height (times <see cref="FlyingPlan.Funnel"/> it is the
        /// funnel's radius), and how tall it stands. Metres.</summary>
        internal double Radius, Funnel, Tall;
        internal double Power;
        internal bool Super, Stopped;
    }

    /// <summary>One puff or drop of torn-up water.</summary>
    internal struct SpoutPuff
    {
        internal const int Ring = 0, Drawn = 1, Drop = 2;
        internal bool Live;
        internal int Part, Tornado;
        internal V3 At, Velocity;
        internal double Size, Alpha, Turn, Shade;

        internal double Age, Life, Angle, Out, Speed, Up, Share, Dim;
    }

    /// <summary>The water under one tornado: how wet its foot is, and where the ring and dent go.</summary>
    internal struct SpoutStir
    {
        internal V3 Foot;
        internal double Radius, Strength;
    }

    /// <summary>The water a tornado tears up where it stands on the sea, a flood or a lake: a ring of spray running round the
    /// foot, spray drawn up into the funnel and drops flung out of it. Look only. One pool for all tornados.</summary>
    internal sealed class SpoutField
    {
        /// <summary>The most puffs there are, all tornados together.</summary>
        internal const int Most = 200;
        /// <summary>How much of a picture they may cover, all added up.</summary>
        internal const double CoverCap = 0.5;
        /// <summary>Seconds for the foot to count as fully wet or dry.</summary>
        internal const double EaseSeconds = 1.2;
        private const double Wetter = 0.3, Start = 0.1, Gone = 0.01, Large = 0.01, Second = 0.6;
        private static readonly int[] Counts = { 44, 32, 34 };

        private struct State
        {
            internal double Wet, Strength;
            internal bool Lake;
            internal double Weight;
        }

        private readonly SpoutPuff[] _puffs = new SpoutPuff[Most];
        private readonly Dictionary<int, State> _states = new Dictionary<int, State>();
        private readonly List<int> _order = new List<int>(), _away = new List<int>();
        private readonly double[] _starts = new double[3];
        private readonly Rng _luck;

        internal SpoutPuff[] Puffs => _puffs;
        internal int Live { get; private set; }
        internal double Cover { get; private set; }
        /// <summary>By place, the nearest tornado first; a strength of 0 where there is none.</summary>
        internal readonly SpoutStir[] Stirs = new SpoutStir[4];

        internal SpoutField(uint seed) => _luck = new Rng(seed);

        internal double Wet(int id) => _states.TryGetValue(id, out var s) ? s.Wet : 0;

        /// <param name="depth">Metres of the sea's water at a place, over flooded land too.</param>
        /// <param name="surface">Its height there.</param>
        /// <param name="lake">A foot stands on inland water.</param>
        /// <param name="slow">Frames are slow: half as many.</param>
        internal void Tick(double seconds, IList<SpoutSource> sources, IList<DustEye> eyes, double setting, bool slow,
                           Func<double, double, double> depth, Func<double, double, double> surface, Func<V3, bool> lake)
        {
            if (seconds <= 0) return;
            Read(seconds, sources, eyes, setting, depth, lake);
            Live = 0;
            var counts = new int[3];
            for (int i = 0; i < Most; i++)
            {
                if (!_puffs[i].Live) continue;
                Move(ref _puffs[i], seconds, sources, eyes, surface);
                if (!_puffs[i].Live) continue;
                Live++;
                counts[_puffs[i].Part]++;
            }

            double most = 0;
            bool over = Cover > 0.7 * CoverCap;
            foreach (var eye in eyes)
            {
                double cover = 0;
                for (int i = 0; i < Most; i++)
                {
                    if (!_puffs[i].Live || _puffs[i].Alpha < DustField.Faintest || !DustField.Seen(_puffs[i].At, eye)) continue;
                    double one = DustField.CoverOf(_puffs[i].At, _puffs[i].Size, _puffs[i].Velocity.Length, eye);
                    cover += one;
                    // Near the limit the biggest in the picture fade early, but never at once.
                    if (over && one > Large) _puffs[i].Dim -= seconds;
                }
                most = Math.Max(most, cover);
            }
            Cover = most;

            // How many of each part there should be.
            double all = 0;
            foreach (var source in sources) all += _states[source.Id].Weight * (source.Super ? 1.4 : 1);
            double scale = Math.Max(0, setting) * (slow ? 0.5 : 1);
            double total = (Counts[0] + Counts[1] + Counts[2]) * all * scale;
            int cap = slow ? Most / 2 : Most;
            if (total > cap) scale *= cap / total;
            for (int part = 0; part < 3; part++)
            {
                double wanted = Counts[part] * all * scale;
                _starts[part] = Math.Min(8, _starts[part] + Math.Max(12, wanted) * seconds);
                for (int i = 0; i < Most && !over && _starts[part] >= 1 && counts[part] < (int)wanted && Live < Most; i++)
                {
                    if (_puffs[i].Live) continue;
                    _starts[part]--;
                    if (Begin(part, out var p, sources, depth, surface))
                    {
                        _puffs[i] = p;
                        Live++;
                        counts[part]++;
                    }
                }
            }
        }

        private void Read(double seconds, IList<SpoutSource> sources, IList<DustEye> eyes, double setting,
                          Func<double, double, double> depth, Func<V3, bool> lake)
        {
            _away.Clear();
            foreach (var id in _states.Keys)
            {
                bool there = false;
                foreach (var source in sources) there |= source.Id == id;
                if (!there) _away.Add(id);
            }
            foreach (var id in _away) _states.Remove(id);

            _order.Clear();
            for (int i = 0; i < sources.Count; i++)
            {
                var source = sources[i];
                _states.TryGetValue(source.Id, out var state);
                double want = 0;
                if (!source.Stopped && setting > 0 && source.Power > 0)
                {
                    // A lake's surface is the game's own: found only where the sea's map is dry.
                    bool sea = depth(source.Foot.X, source.Foot.Z) > Wetter;
                    bool inland = !sea && lake(source.Foot);
                    if (inland) want = 1;
                    else
                    {
                        double r = source.Radius, x = source.Foot.X, z = source.Foot.Z;
                        int wet = (sea ? 1 : 0) + (depth(x + r, z) > Wetter ? 1 : 0) + (depth(x - r, z) > Wetter ? 1 : 0)
                                  + (depth(x, z + r) > Wetter ? 1 : 0) + (depth(x, z - r) > Wetter ? 1 : 0);
                        want = wet / 5.0;
                    }
                    if (want > 0) state.Lake = inland;
                }
                double step = seconds / EaseSeconds;
                state.Wet += Math.Max(-step, Math.Min(step, want - state.Wet));
                state.Strength = state.Wet * Math.Sqrt(Math.Max(0, Math.Min(1, source.Power)));
                state.Weight = 0;
                _states[source.Id] = state;
                if (state.Strength > Gone) _order.Add(i);
            }
            // The nearest to a camera first.
            _order.Sort((a, b) => Away(sources[a].Foot, eyes).CompareTo(Away(sources[b].Foot, eyes)));
            for (int place = 0; place < Stirs.Length; place++) Stirs[place] = default;
            for (int place = 0; place < _order.Count; place++)
            {
                var source = sources[_order[place]];
                var state = _states[source.Id];
                if (place < 2)
                {
                    state.Weight = place == 0 ? 1 : Second;
                    _states[source.Id] = state;
                }
                if (place < Stirs.Length)
                    Stirs[place] = new SpoutStir { Foot = source.Foot, Radius = source.Radius, Strength = state.Lake ? 0 : state.Strength };
            }
        }

        private static double Away(V3 at, IList<DustEye> eyes)
        {
            double nearest = double.MaxValue;
            foreach (var eye in eyes) nearest = Math.Min(nearest, (at - eye.At).Flat.Length);
            return nearest;
        }

        private bool Begin(int part, out SpoutPuff p, IList<SpoutSource> sources, Func<double, double, double> depth,
                           Func<double, double, double> surface)
        {
            p = default;
            // Which tornado: by its weight.
            int chosen = -1;
            double sum = 0;
            for (int i = 0; i < sources.Count; i++)
            {
                double weight = _states[sources[i].Id].Weight * (sources[i].Super ? 1.4 : 1);
                if (weight <= 0) continue;
                sum += weight;
                if (_luck.Next01() * sum <= weight) chosen = i;
            }
            if (chosen < 0) return false;
            var s = sources[chosen];
            var state = _states[s.Id];
            double big = s.Super ? 1.5 : 1, angle = _luck.Range(-Math.PI, Math.PI);
            p = new SpoutPuff { Live = true, Part = part, Tornado = s.Id, Angle = angle, Turn = _luck.Range(-180, 180), Shade = _luck.Range(0.94, 1.05), Dim = 1 };
            switch (part)
            {
                case SpoutPuff.Ring:
                    p.Out = s.Radius * _luck.Range(1, 1.35);
                    p.Speed = _luck.Range(13, 19);
                    p.Up = s.Super ? _luck.Range(4, 9) : _luck.Range(2, 6);
                    p.Size = _luck.Range(1.8, 4) * big;
                    p.Life = _luck.Range(0.7, 1.3);
                    break;
                case SpoutPuff.Drawn:
                    p.Out = 1.08 * s.Funnel * FlyingPlan.Funnel(0);
                    p.Up = _luck.Range(10, 16);
                    p.Size = _luck.Range(1.4, 3.2) * big;
                    p.Life = 0.42 * s.Tall / p.Up;
                    break;
                default:
                    p.Share = _luck.Range(0.12, 0.35);
                    p.Out = 1.08 * s.Funnel * FlyingPlan.Funnel(p.Share);
                    p.Speed = _luck.Range(4, 9);
                    p.Size = _luck.Range(0.25, 0.6) * big;
                    p.Life = 2.5;
                    break;
            }
            double x = s.Foot.X + Math.Cos(angle) * p.Out, z = s.Foot.Z + Math.Sin(angle) * p.Out;
            if (depth(x, z) <= Start && !state.Lake) return false;
            double water = state.Lake ? s.Foot.Y : surface(x, z);
            double y = part == SpoutPuff.Drop ? water + p.Share * s.Tall : water + 0.3 * p.Size;
            p.At = new V3(x, y, z);
            return true;
        }

        private void Move(ref SpoutPuff p, double seconds, IList<SpoutSource> sources, IList<DustEye> eyes,
                          Func<double, double, double> surface)
        {
            int found = -1;
            for (int i = 0; i < sources.Count; i++)
                if (sources[i].Id == p.Tornado) found = i;
            p.Age += seconds;
            if (found < 0 || p.Age >= p.Life || p.Dim <= 0) { p.Live = false; return; }
            var s = sources[found];
            var state = _states[s.Id];
            if (state.Strength <= Gone) { p.Live = false; return; }
            double y = p.At.Y, thick, share = 0;
            switch (p.Part)
            {
                case SpoutPuff.Ring:
                    p.Angle += p.Speed / Math.Max(1, p.Out) * seconds;
                    p.Up -= 9 * seconds;
                    y += p.Up * seconds;
                    thick = 0.5 * LifeCurve.S(0, 0.15, p.Age) * (1 - LifeCurve.S(p.Life - 0.3, p.Life, p.Age));
                    break;
                case SpoutPuff.Drawn:
                    p.Angle += 1.6 * seconds;
                    share = p.Up * p.Age / Math.Max(1, s.Tall);
                    p.Out = 1.08 * s.Funnel * FlyingPlan.Funnel(share);
                    y += p.Up * seconds;
                    if (share >= 0.42) { p.Live = false; return; }
                    thick = 0.42 * LifeCurve.S(0, 0.45, p.Age) * (1 - LifeCurve.S(0.25, 0.42, share));
                    break;
                default:
                    p.Out += p.Speed * seconds;
                    p.Up -= 12 * seconds;
                    y += p.Up * seconds;
                    thick = 0.75 * LifeCurve.S(0, 0.15, p.Age) * (1 - LifeCurve.S(p.Life - 0.4, p.Life, p.Age));
                    break;
            }
            double cos = Math.Cos(p.Angle), sin = Math.Sin(p.Angle);
            var at = new V3(s.Foot.X + cos * p.Out, y, s.Foot.Z + sin * p.Out);
            // What falls is gone at the water.
            if (p.Up < 0 && p.Part != SpoutPuff.Drawn && y < (state.Lake ? s.Foot.Y : surface(at.X, at.Z))) { p.Live = false; return; }
            p.At = at;
            double round = p.Part == SpoutPuff.Ring ? p.Speed : p.Part == SpoutPuff.Drawn ? 1.6 * p.Out : 0;
            double outward = p.Part == SpoutPuff.Drop ? p.Speed : 0;
            p.Velocity = new V3(-sin * round + cos * outward, p.Up, cos * round + sin * outward);
            p.Alpha = thick * state.Strength * Math.Min(1, p.Dim) * DustField.Fade(p.At, p.Size, eyes);
        }
    }
}
