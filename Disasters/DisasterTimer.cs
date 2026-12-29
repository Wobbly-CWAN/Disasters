using System;
using System.Collections.Generic;
using System.Globalization;

namespace Disasters
{
    /// <summary>How often disasters come by themselves. Stored by name in the world's settings.</summary>
    internal enum Pace { Off, VeryRare, Rare, Sometimes, Often, VeryOften }

    /// <summary>What the draw picks from. A later kind goes at the end.</summary>
    internal enum DisasterKind { Tornado, Supertornado, Flood, Tsunami }

    /// <summary>When the next disaster comes by itself, and which. One gap for all of them, kept in averages, so another
    /// level keeps the share already waited. It counts only the time it is handed.</summary>
    internal sealed class DisasterTimer
    {
        internal const double Least = 0.3, Most = 1.7, Rest = 300, Settle = 120, Retry = 15, Hold = 600;

        private readonly Rng _rng;
        private double _rest = Settle, _retry, _heldFor;

        internal double Gap { get; private set; }
        internal double Waited { get; private set; }
        /// <summary>The kind drawn that couldn't start yet.</summary>
        internal DisasterKind? Held { get; private set; }

        internal DisasterTimer(uint seed)
        {
            _rng = new Rng(seed ^ 0x4cf5ad43);
            Gap = Draw();
        }

        internal DisasterTimer(uint seed, double gap, double waited)
        {
            _rng = new Rng(seed ^ 0x4cf5ad43);
            Gap = gap;
            Waited = waited;
        }

        /// <summary>Seconds of play from the start of one to the start of the next, on average.</summary>
        internal static double Average(Pace p) =>
            p == Pace.VeryOften ? 1044 : p == Pace.Often ? 2700 : p == Pace.Sometimes ? 7200 : p == Pace.Rare ? 28800
            : p == Pace.VeryRare ? 129600 : double.PositiveInfinity;

        internal double Left(Pace p) => p == Pace.Off ? double.PositiveInfinity : Math.Max(0, Gap - Waited) * Average(p);

        /// <summary>Seconds of play still to pass before anything may come.</summary>
        internal double Resting => _rest;

        /// <summary>One step. A kind back means: start one of it now, then call <see cref="Started"/> or
        /// <see cref="NotNow"/>.</summary>
        /// <param name="counts">This is play time.</param>
        /// <param name="live">A disaster is live.</param>
        /// <param name="shares">By <see cref="DisasterKind"/>; 0 never comes.</param>
        /// <param name="can">Whether one of a kind could start now. Asked only when one is due.</param>
        internal DisasterKind? Tick(double seconds, Pace pace, bool counts, bool live, IReadOnlyList<double> shares,
                                    Func<DisasterKind, bool> can)
        {
            if (live) _rest = Rest;
            if (!counts || pace == Pace.Off) return null;
            double sum = 0;
            for (int i = 0; i < shares.Count; i++) sum += shares[i];
            if (sum <= 0) return null;
            double average = Average(pace);
            Waited = Math.Max(Waited, Math.Min(Waited + seconds / average, Gap + Hold / average));
            if (live) return null;
            _rest = Math.Max(0, _rest - seconds);
            _retry = Math.Max(0, _retry - seconds);
            if (Held is DisasterKind held)
            {
                _heldFor += seconds;
                if (shares[(int)held] <= 0) Held = null;
            }
            if (Waited < Gap || _rest > 0 || _retry > 0) return null;
            if (Held == null)
            {
                Held = Pick(shares, null);
                _heldFor = 0;
            }
            if (can(Held.Value)) return Held;
            if (_heldFor >= Hold && Pick(shares, can) is DisasterKind other) return other;
            _retry = Retry;
            return null;
        }

        /// <summary>One has started: the next gap begins, less what this one came late.</summary>
        internal void Started(Pace pace)
        {
            double over = pace == Pace.Off ? 0 : (Waited - Gap) * Average(pace);
            Waited = pace == Pace.Off ? 0 : Math.Max(0, Math.Min(Hold, over)) / Average(pace);
            Gap = Draw();
            Held = null;
            _retry = 0;
        }

        /// <summary>It didn't start: again in a while.</summary>
        internal void NotNow() => _retry = Retry;

        /// <summary>For the self-test.</summary>
        internal void NoRest() => _rest = 0;

        /// <summary>For the self-test.</summary>
        internal void Due() => Waited = Gap;

        private double Draw() => _rng.Range(Least, Most);

        // By share, among those that can start if asked. Null: none.
        private DisasterKind? Pick(IReadOnlyList<double> shares, Func<DisasterKind, bool> can)
        {
            var open = new double[shares.Count];
            double sum = 0;
            for (int i = 0; i < shares.Count; i++)
                if (shares[i] > 0 && (can == null || can((DisasterKind)i))) sum += open[i] = shares[i];
            if (sum <= 0) return null;
            double at = _rng.Next01() * sum;
            int last = 0;
            for (int i = 0; i < open.Length; i++)
            {
                if (open[i] <= 0) continue;
                last = i;
                if ((at -= open[i]) < 0) break;
            }
            return (DisasterKind)last;
        }
    }

    internal enum TextState { Damaged, Good, Newer }

    /// <summary>The timer's file, one per world.</summary>
    internal static class TimerText
    {
        private const string Head = "disasters-timer ";

        internal static string Write(DisasterTimer timer) => string.Format(CultureInfo.InvariantCulture,
            "{0}1\ngap = {1:F6}\nwaited = {2:F6}\n", Head, timer.Gap, timer.Waited);

        /// <summary>Null for no text, a damaged one or a newer one.</summary>
        internal static DisasterTimer Read(string text, uint seed) =>
            Parse(text, out var gap, out var waited) == TextState.Good ? new DisasterTimer(seed, gap, waited) : null;

        internal static TextState Check(string text) => Parse(text, out _, out _);

        private static TextState Parse(string text, out double gap, out double waited)
        {
            gap = waited = double.NaN;
            if (text == null) return TextState.Damaged;
            var lines = text.Split('\n');
            var first = lines[0].TrimEnd('\r');
            if (!first.StartsWith(Head, StringComparison.Ordinal)
                || !int.TryParse(first.Substring(Head.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int version)
                || version < 1) return TextState.Damaged;
            if (version > 1) return TextState.Newer;
            foreach (var line in lines)
            {
                int at = line.IndexOf('=');
                if (at < 0) continue;
                var name = line.Substring(0, at).Trim();
                if (name != "gap" && name != "waited") continue;
                if (!double.TryParse(line.Substring(at + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                    return TextState.Damaged;
                if (name == "gap") gap = value;
                else waited = value;
            }
            // NaN, a missing line's too, fails every comparison.
            return gap >= DisasterTimer.Least && gap <= DisasterTimer.Most && waited >= 0 && waited <= 3 ? TextState.Good : TextState.Damaged;
        }
    }

    /// <summary>Nobody has moved for a while: that time isn't play.</summary>
    internal sealed class IdleRule
    {
        internal const double After = 300, Far = 1;

        private readonly Dictionary<int, (double X, double Y, double Z)> _kept = new Dictionary<int, (double X, double Y, double Z)>();
        private bool _moved;
        private double _still;

        internal bool Away => _still >= After;

        internal void Saw(int key, double x, double y, double z)
        {
            if (_kept.TryGetValue(key, out var was))
            {
                double dx = x - was.X, dy = y - was.Y, dz = z - was.Z;
                if (dx * dx + dy * dy + dz * dz <= Far * Far) return;
            }
            _kept[key] = (x, y, z);
            _moved = true;
        }

        internal void Pass(double seconds)
        {
            _still = _moved ? 0 : _still + seconds;
            _moved = false;
        }

        internal void Clear()
        {
            _kept.Clear();
            _moved = false;
            _still = 0;
        }
    }

    /// <summary>What a setting from before <see cref="Pace"/> becomes: the order between players' choices stays.</summary>
    internal static class OldPace
    {
        internal static Pace From(Frequency old) =>
            old == Frequency.Off ? Pace.Off : old == Frequency.Rare ? Pace.Sometimes : old == Frequency.Often ? Pace.VeryOften : Pace.Often;
    }
}
