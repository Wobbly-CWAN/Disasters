using System;

namespace Disasters
{
    /// <summary>When the game has a slow spell, from each frame's time and some running totals. Without the game. Nothing is
    /// made after the constructor.</summary>
    internal sealed class SlowRules
    {
        internal enum Say { Nothing, Began, Ended }

        /// <summary>A span this long is slow or fine by its mean frame time; with fewer frames it is neither slow nor a load.
        /// </summary>
        private const double Span = 1, SlowFrom = 60, FineUnder = 40;
        private const int SlowFrames = 3, Told = 3;
        private const double TellWindow = 60;

        // A run of frames: when it began, what it took, and the totals as it began.
        private sealed class Frames
        {
            internal double Start, Sum, Worst;
            internal int Count;
            internal readonly long[] From;

            internal Frames(int totals) => From = new long[totals];

            internal void Copy(Frames of)
            {
                Start = of.Start;
                Sum = of.Sum;
                Worst = of.Worst;
                Count = of.Count;
                Array.Copy(of.From, From, From.Length);
            }

            internal void Take(Frames more)
            {
                Sum += more.Sum;
                Worst = Math.Max(Worst, more.Worst);
                Count += more.Count;
            }
        }

        // The span being filled; the spell, or the first slow span before there is one; a first fine span in a spell, held
        // aside until it is known whether the spell is over.
        private readonly Frames _span, _spell, _fine;
        private readonly long[] _last, _to;
        private readonly double[] _told = new double[Told];
        private double _until, _lastAt;
        private bool _running, _first, _in, _said, _held;
        private int _next, _tellings, _untold;

        /// <summary>Which of three counts a frame's physics steps go into: 1, 2, or 3 and more; -1 with none.</summary>
        internal static int StepSlot(long steps) => steps <= 0 ? -1 : (int)Math.Min(steps, 3) - 1;

        /// <summary>What the line says of the picture and the steps: what was drawn twice or far, and how the slow frames ran.
        /// </summary>
        internal static string More(double fogEnd, double far, bool? mirror, long one, long two, long three) =>
            FormattableString.Invariant($", fog end {Metres(fogEnd)}, far plane {Metres(far)}, mirror {(mirror == null ? "unknown" : mirror.Value ? "on" : "off")}, frames with 1/2/3+ steps {one}/{two}/{three}");

        private static string Metres(double m) => m < 0 ? "none" : FormattableString.Invariant($"{m:F0} m");

        internal SlowRules(int totals)
        {
            _span = new Frames(totals);
            _spell = new Frames(totals);
            _fine = new Frames(totals);
            _last = new long[totals];
            _to = new long[totals];
        }

        /// <summary>Of the spell in the line to be told: when it began, its seconds, frames, mean and worst frame in ms.</summary>
        internal double Start { get; private set; }
        internal double Length { get; private set; }
        internal int Count { get; private set; }
        internal double Mean { get; private set; }
        internal double Worst { get; private set; }
        /// <summary>How much a total grew over that spell.</summary>
        internal long Since(int i) => _to[i] - _spell.From[i];

        /// <summary>Spells that weren't told and are still to be named.</summary>
        internal int Untold => _untold;
        /// <summary>How many of them the line to be told names.</summary>
        internal int Named { get; private set; }

        /// <summary>A spell is dropped without a word.</summary>
        internal void Reset() => _running = _first = _in = _said = _held = false;

        /// <param name="now">Seconds, at this frame's end.</param>
        /// <param name="ms">What this frame took.</param>
        /// <param name="totals">Running sums that only grow.</param>
        internal Say Frame(double now, double ms, long[] totals)
        {
            if (!_running)
            {
                _running = true;
                _lastAt = now - ms / 1000;
                _until = _lastAt + Span;
                Array.Copy(totals, _last, _last.Length);
                _span.Count = 0;
            }
            if (_span.Count == 0)
            {
                _span.Start = _lastAt;
                _span.Sum = _span.Worst = 0;
                Array.Copy(_last, _span.From, _last.Length);
            }
            _span.Count++;
            _span.Sum += ms;
            _span.Worst = Math.Max(_span.Worst, ms);
            _lastAt = now;
            Array.Copy(totals, _last, _last.Length);
            if (now < _until) return Say.Nothing;
            _until += Span;
            if (_until <= now) _until = now + Span;
            var say = Close(now);
            _span.Count = 0;
            return say;
        }

        private Say Close(double now)
        {
            double mean = _span.Sum / _span.Count;
            bool slow = _span.Count >= SlowFrames && mean >= SlowFrom, fine = mean < FineUnder;
            if (!_in)
            {
                if (!slow) _first = false;
                else if (!_first)
                {
                    _first = true;
                    _spell.Copy(_span);
                }
                else
                {
                    _first = false;
                    _in = true;
                    _spell.Take(_span);
                    return Begin(now);
                }
                return Say.Nothing;
            }
            if (!fine)
            {
                if (_held) _spell.Take(_fine);
                _held = false;
                _spell.Take(_span);
                return Say.Nothing;
            }
            if (!_held)
            {
                _held = true;
                _fine.Copy(_span);
                return Say.Nothing;
            }
            _held = _in = false;
            if (!_said) return Say.Nothing;
            _said = false;
            Tell(_fine.Start, _fine.From);
            return Say.Ended;
        }

        private Say Begin(double now)
        {
            // The oldest of the last few told is a window ago, or there haven't been so many.
            if (_tellings >= Told && now - _told[_next] < TellWindow)
            {
                _untold++;
                return Say.Nothing;
            }
            _told[_next] = now;
            _next = (_next + 1) % Told;
            _tellings++;
            _said = true;
            Tell(now, _last);
            return Say.Began;
        }

        private void Tell(double end, long[] totals)
        {
            Start = _spell.Start;
            Length = end - _spell.Start;
            Count = _spell.Count;
            Mean = _spell.Sum / _spell.Count;
            Worst = _spell.Worst;
            Array.Copy(totals, _to, _to.Length);
            Named = _untold;
            _untold = 0;
        }
    }
}
