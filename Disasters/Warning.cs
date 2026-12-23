using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>What is decided about one live tornado. The host's copy is all another machine would need.</summary>
    internal sealed class VortexEntry
    {
        internal int Id;
        /// <summary>Its place among the live ones: later ones are quieter.</summary>
        internal int Order;
        internal TornadoPlan Plan;
        /// <summary>The clock when its buildup begins; later than now while its warning sounds.</summary>
        internal double Born;
        /// <summary>Seconds of warning before the buildup; 0 for none.</summary>
        internal double Warning;
        /// <summary>The sirens sound in its warning; not for a later one of a random group, whose wait is no warning of
        /// its own.</summary>
        internal bool Siren = true;
        /// <summary>Whom it heads for, by network ID.</summary>
        internal int Target;
        /// <summary>The clock when it was stopped early, and the state it had then.</summary>
        internal double? EndedAt;
        internal LifeState EndFrom;
        /// <summary>The clock when it was decided that it dies by itself, and why. The plan's life ends with it.</summary>
        internal double? DiesAt;
        internal EndCause Cause;

        /// <summary>The host's decision: from now on it dissipates, watched or not.</summary>
        internal void Die(double now, EndCause cause)
        {
            DiesAt = now;
            Cause = cause;
            Plan.BeginEnd(Age(now));
        }

        internal double Age(double now) => now - Born - Plan.Buildup;

        /// <summary>Gone for good, so it leaves the list. A waiting one is not.</summary>
        internal bool Over(LifeState life, double age) => life.Phase == TornadoPhase.Gone && (EndedAt.HasValue || age >= Plan.Life);
    }

    /// <summary>When the sirens may sound: once, then not for 5 minutes (times <see cref="Tuning.SirenPause"/>) from the
    /// start of their wind-down.</summary>
    internal sealed class SirenPause
    {
        internal const double Length = 300;
        private double _since = double.NegativeInfinity;
        private int _world;
        // Heard at least once since they wound up; muted ones don't count as having sounded.
        private bool _heard;

        /// <summary>The sirens' motors are ordered on.</summary>
        internal bool Sounding { get; private set; }

        /// <summary>Whether a tornado whose warning starts now gets the sirens.</summary>
        /// <param name="world">The world loaded now: the pause ends with it.</param>
        /// <param name="running">A warning with the sirens is on.</param>
        /// <param name="audible">The sirens are not muted.</param>
        internal bool Free(double now, int world, bool running, bool audible)
        {
            if (Tuning.SirenPause <= 0) return true;
            if ((running && audible) || (Sounding && _heard)) return false;
            return world != _world || now >= _since + Length * Tuning.SirenPause;
        }

        /// <param name="warning">A warning with the sirens is on.</param>
        internal void Tick(double now, int world, bool warning, bool audible)
        {
            if (warning) _heard |= audible;
            else if (Sounding)
            {
                if (_heard) { _since = now; _world = world; }
                _heard = false;
            }
            Sounding = warning;
        }

        /// <summary>Cut off with their world or the mod: no wind-down.</summary>
        internal void Cut() => Sounding = _heard = false;
    }

    /// <summary>The warning before a tornado forms: the sirens, then wind and weather rising. One level, 0 to 1, that the
    /// storm, the sound and the wind read.</summary>
    internal static class Warning
    {
        /// <summary>Seconds, however the tornado was started.</summary>
        internal const double Length = 40;
        /// <summary>The rain begins a third of the way through, and thunder in the second half, as levels.</summary>
        internal static readonly double RainFrom = LifeCurve.S(0, 1, 1.0 / 3), ThunderFrom = 0.5;
        /// <summary>The wind's volume at the warning's end, as a share of the buildup's own.</summary>
        internal const double WindShare = 0.5;
        /// <summary>The wind on things at the warning's end, as a share of a gust's full strength.</summary>
        internal const double PushShare = 0.5;
        /// <summary>From these levels of <see cref="LifeState.Breeze"/> loose things slide, doors and swings move, and
        /// players feel a light push. Litter blows from the start.</summary>
        internal const double SlideFrom = 0.3, HangFrom = 0.45, PlayerFrom = 0.7;

        /// <summary>Seconds of warning for a new tornado, sirens or not.</summary>
        internal static double Seconds() => Length * Tuning.Warning;

        /// <summary>Its warning is on: what the sirens sound for. It ends as the tornado starts to form, or at once when
        /// stopped.</summary>
        internal static bool Running(VortexEntry e, double now) =>
            e.Siren && e.Warning > 0 && !e.EndedAt.HasValue && now < e.Born;

        internal static bool Running(IEnumerable<VortexEntry> entries, double now)
        {
            foreach (var e in entries)
                if (Running(e, now)) return true;
            return false;
        }

        /// <summary>One tornado's level: 0 until its warning starts, 1 from its buildup on.</summary>
        internal static double Level(VortexEntry e, double now) =>
            e.Warning <= 0 || now >= e.Born ? 1 : LifeCurve.S(0, 1, (now - (e.Born - e.Warning)) / e.Warning);

        /// <summary>The event's level: 1 once any tornado has begun to form, 0 with none that isn't stopped.</summary>
        internal static double Level(IEnumerable<VortexEntry> entries, double now)
        {
            double most = 0;
            foreach (var e in entries)
                if (!e.EndedAt.HasValue) most = Math.Max(most, Level(e, now));
            return most;
        }

        /// <summary>A tornado's life with its warning put before it: wind that rises from nothing and goes on into the
        /// buildup. Nothing of the tornado shows or pulls until then.</summary>
        internal static LifeState Shape(LifeState state, TornadoPlan plan, double age, double warning)
        {
            if (warning <= 0) return state;
            if (age < -plan.Buildup)
            {
                double level = LifeCurve.S(0, 1, (age + plan.Buildup + warning) / warning);
                if (level <= 0) return state;
                state.Phase = TornadoPhase.Warning;
                state.Unseen = true;
                state.Wind = plan.Spec.BuildupWind * WindShare * level;
                state.Breeze = level;
            }
            else if (age < 0)
            {
                double x = (age + plan.Buildup) / plan.Buildup;
                state.Wind = LifeCurve.Lerp(plan.Spec.BuildupWind, 1, state.Power) * LifeCurve.Lerp(WindShare, 1, LifeCurve.S(0, 0.8, x));
                state.Breeze = 1;
            }
            // Its own wind takes over as it grows.
            else state.Breeze = 1 - LifeCurve.S(0, 1, age / plan.Growth);
            return state;
        }

        /// <summary>The wind ring the tornado will have at its full size, round where it stands now.</summary>
        internal static Twister Ring(Twister own, TornadoPlan plan)
        {
            own.Height = plan.Height;
            own.Power = 1;
            return own;
        }

        /// <summary>A gust's strength on a thing: the warning's wind or the tornado's own, the stronger one.</summary>
        /// <param name="own">The tornado's gust now times its share there.</param>
        /// <param name="gust">The gust now, 0 to 1.</param>
        internal static double Push(double own, double gust, double breeze, Twister ring, V3 at) =>
            Math.Max(own, gust * PushShare * breeze * Catch.WindShare(ring, Catch.Distance(ring, at)));
    }
}
