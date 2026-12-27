namespace Disasters.Flood
{
    /// <summary>What a run and its event go by: the game's sea level and the storm as a function of the age in seconds.
    /// </summary>
    internal abstract class WaterPlan
    {
        /// <summary>The highest the water gets, y.</summary>
        internal abstract double Peak { get; }

        /// <summary>The height of the streets it is meant to reach, y.</summary>
        internal abstract double Streets { get; }

        /// <summary>Seconds of its warning.</summary>
        internal abstract double WarningTime { get; }

        /// <summary>Seconds of the warning the sirens sound for; the rest of it is without them.</summary>
        internal virtual double SirenFor => double.PositiveInfinity;

        internal bool SirensAt(double age) => PhaseAt(age) == FloodPhase.Warning && age < SirenFor;

        /// <summary>The age a phase begins at, when nothing ends it early.</summary>
        internal abstract double Begins(FloodPhase phase);

        internal abstract FloodPhase PhaseAt(double age);

        internal abstract double LevelAt(double age);

        /// <summary>Metres a second the level rises, under 0 while it falls.</summary>
        internal abstract double RateAt(double age);

        /// <summary>The strength of storm it asks of the sea, null once it has handed the storm back.</summary>
        internal abstract double? Storm(double age);

        /// <summary>The age until which the waves are its own.</summary>
        internal abstract double WavesUntil { get; }

        /// <summary>The strength of storm it was made with.</summary>
        internal abstract double Waves { get; }

        /// <summary>Seconds it stays at its peak.</summary>
        internal abstract double Stay { get; }

        /// <summary>Took over above its peak: it goes on down to it.</summary>
        internal abstract bool Lowers { get; }
    }
}
