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
        /// <summary>Whom it heads for, by network ID.</summary>
        internal int Target;
        /// <summary>The clock when it was stopped early, and the state it had then.</summary>
        internal double? EndedAt;
        internal LifeState EndFrom;

        internal double Age(double now) => now - Born - Plan.Buildup;

        /// <summary>Gone for good, so it leaves the list. A waiting one is not.</summary>
        internal bool Over(LifeState life, double age) => life.Phase == TornadoPhase.Gone && (EndedAt.HasValue || age >= Plan.Life);
    }

    /// <summary>The warning before a tornado forms: the sirens, then wind and weather rising. One level, 0 to 1, that the
    /// storm, the sound and the wind read.</summary>
    internal static class Warning
    {
        internal const double Summoned = 15, Random = 40, Joining = 3;
        /// <summary>The rain begins a third of the way through, and thunder in the second half, as levels.</summary>
        internal static readonly double RainFrom = LifeCurve.S(0, 1, 1.0 / 3), ThunderFrom = 0.5;
        /// <summary>The wind's volume at the warning's end, as a share of the buildup's own.</summary>
        internal const double WindShare = 0.5;
        /// <summary>The wind on things at the warning's end, as a share of a gust's full strength.</summary>
        internal const double PushShare = 0.5;
        /// <summary>From these levels of <see cref="LifeState.Breeze"/> loose things slide, doors and swings move, and
        /// players feel a light push. Litter blows from the start.</summary>
        internal const double SlideFrom = 0.3, HangFrom = 0.45, PlayerFrom = 0.7;

        /// <summary>Seconds of warning for a new tornado; 0 with the sirens switched off.</summary>
        /// <param name="sounding">The sirens already sound for another tornado.</param>
        internal static double Seconds(bool summoned, bool sounding, bool sirens) =>
            !sirens ? 0 : (sounding ? Joining : summoned ? Summoned : Random) * Tuning.Warning;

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
