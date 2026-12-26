using System;

namespace Disasters.Flood
{
    /// <summary>Why a flood was ended before its time.</summary>
    internal enum FloodStop { None, Asked, Friend, Error }

    /// <summary>One flood that runs, without the game: its age, the phase it is in and whether it was stopped.</summary>
    internal sealed class FloodRun
    {
        internal const double MostFast = 5;
        /// <summary>Seconds after the sea is flat until the flood is over, with things still not home. The self-test sets it.
        /// </summary>
        internal static double AfterAtMost = 120;

        private readonly double _fast;
        /// <summary>For the self-test: faster than the console allows, so that a phase is reached soon.</summary>
        internal double? TestFast = null;
        /// <summary>For the self-test: the warning's own speed; null is 1.</summary>
        internal double? TestWarn = null;

        /// <param name="fast">How much faster the age runs after the warning, 1 to 5: for testing.</param>
        internal FloodRun(FloodPlan plan, double fast)
        {
            Plan = plan;
            _fast = Math.Max(1, Math.Min(MostFast, fast));
        }

        internal FloodPlan Plan { get; }
        internal double Age { get; private set; }
        internal FloodPhase Phase { get; private set; }
        internal FloodStop Stopped { get; private set; }

        /// <summary>The sea is on its way down: a new flood may take over.</summary>
        internal bool GoesDown => Stopped != FloodStop.None || Phase >= FloodPhase.Fall;

        /// <summary>Metres a second the plan moves the sea now, by the speed its age runs with.</summary>
        internal double Speed => Plan.RateAt(Age) * Pace;

        private double Pace => Phase == FloodPhase.Warning ? TestWarn ?? 1 : TestFast ?? _fast;

        /// <summary>One physics step. True when a phase was entered.</summary>
        internal bool Step(double seconds)
        {
            if (Stopped != FloodStop.None) return false;
            Age += seconds * Pace;
            // One at a time, so none is skipped: a long step enters the next on the next step.
            if (Phase == FloodPhase.After || Plan.PhaseAt(Age) <= Phase) return false;
            Phase++;
            return true;
        }

        /// <summary>False if it was stopped already or is over.</summary>
        internal bool Stop(FloodStop why)
        {
            if (why == FloodStop.None || Stopped != FloodStop.None || Phase == FloodPhase.After) return false;
            Stopped = why;
            return true;
        }

        internal bool StormWanted => Stopped == FloodStop.None && Phase <= FloodPhase.High;

        internal bool Warned => Stopped == FloodStop.None && Phase == FloodPhase.Warning;

        /// <summary>What the storm and the sky go by, 0 to 1.</summary>
        internal double WarningLevel =>
            !StormWanted ? 0 : Phase == FloodPhase.Warning && Plan.WarningTime > 0 ? LifeCurve.S(0, 1, Age / Plan.WarningTime) : 1;

        /// <summary>The height the sea may still reach, with the level it has now.</summary>
        internal double Need(double level) => Stopped == FloodStop.None && Phase < FloodPhase.Fall ? Math.Max(Plan.Peak, level) : level;
    }
}
