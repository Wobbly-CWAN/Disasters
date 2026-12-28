namespace Disasters.Weather
{
    /// <summary>The fine-tuning numbers: the waves' own. Plain fields, so the tests read them without the game;
    /// <c>TuningConfig</c> fills them from the mod's settings.</summary>
    internal static class Tuning
    {
        /// <summary>All waves' height; 0 is the game's flat sea.</summary>
        internal static double Waves = 1;
        /// <summary>The height really met, in metres, in calm, rain, a storm and a disaster's storm.</summary>
        internal static double WaveCalm = 0.1, WaveRain = 1.5, WaveStorm = 12, WaveDisaster = 16;
        /// <summary>For trying out: above 0 replaces the weather.</summary>
        internal static double WaveNow = 0;
        /// <summary>Seconds from calm to a storm's waves; how long the waves are.</summary>
        internal static double WaveTime = 90, WaveLength = 1;
        /// <summary>How hard breaking crests hit a boat, 0: they never tip one over; seconds until an empty one turns up again.</summary>
        internal static double WaveFlip = 1, WaveRight = 20;
        /// <summary>How much higher than the game's a boat's weight sits in high waves, in metres.</summary>
        internal static double WaveHighWeight = BoatRules.HighWeight;
        /// <summary>How much a drifting boat turns its side to the waves in a high sea; 0: as the game has it.</summary>
        internal static double WaveAcross = 1;
        /// <summary>How hard an empty boat's anchor line pulls; 0: they drift as the waves take them.</summary>
        internal static double WaveAnchor = 1;
        /// <summary>Whether people float in the waves (over 0.5); 0: they sink as in the game.</summary>
        internal static double WaveSwim = 1;
        // Climbing out at ledges (0 or 1), and how high over the water a ledge may be.
        internal static double WaveClimb = 1;
        internal static double ClimbReach = 1.25;
        // The swim animation: on (over 0.5), the body's lean forward in degrees, the strokes' speed, the arms' circle in degrees.
        internal static double SwimPose = 1, SwimLean = 58, SwimRate = 1, SwimArms = 72;
        /// <summary>How loud the storm's own sound is.</summary>
        internal static double WaveSound = 1;
        /// <summary>How heavy big boats feel in the waves; 0: they bob like small ones.</summary>
        internal static double WaveWeight = 1;
        /// <summary>How easily a surge's front rolls boats over; 0: they are laid flat.</summary>
        internal static double SurgeRoll = 1;
        /// <summary>How strongly a surge's water pulls everything along.</summary>
        internal static double SurgeCurrent = 1;
        /// <summary>How much white; over 0.5, boats ride on our own lift.</summary>
        internal static double WaveFoam = 1.4, WaveLift = 0;
        /// <summary>How far one sees over a stormy sea, in metres; 0 keeps the game's own fog.</summary>
        internal static double WaveFog = 400;
        /// <summary>How much spray a boat throws up when it hits a wave.</summary>
        internal static double WaveBoatSpray = 1;
        /// <summary>How far waves run up the shore and back; 0: the edge stands still.</summary>
        internal static double WaveShore = 1;
        /// <summary>How high waves are in flooded streets (0: flat water there); the highest in open streets in a storm, in
        /// metres; how high for the water's depth; how much houses hold them back.</summary>
        internal static double WaveStreets = 1, WaveStreetHigh = 2.4, WaveStreetDeep = 0.8, WaveShelter = 1;
        /// <summary>How much of the sea's big waves runs over flooded land (0: only the small ones), and how high they may be
        /// for the water's depth.</summary>
        internal static double WaveLand = 1, WaveLandDeep = 0.8;
        /// <summary>The small waves and ripples, the spray and how dark high waves look.</summary>
        internal static double WaveRipples = 1, WaveSpray = 1, WaveDark = 1;
    }
}
