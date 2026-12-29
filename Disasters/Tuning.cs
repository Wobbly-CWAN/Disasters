namespace Disasters
{
    /// <summary>The fine-tuning numbers, multipliers with 1 as the design, but for the tsunami's speeds. Plain fields, so the tests read them without
    /// the game; <c>TuningConfig</c> fills them from the mod's settings.</summary>
    internal static class Tuning
    {
        /// <summary>A share of the design height, for normal ones and for supertornados.</summary>
        internal static double Size = 1, SuperSize = 1;
        /// <summary>How wide the funnel is for its height.</summary>
        internal static double Width = 1;
        /// <summary>The three rings' radii.</summary>
        internal static double Lift = 1, Drag = 1, Wind = 1;
        /// <summary>How hard it drags and lifts.</summary>
        internal static double Strength = 1;
        /// <summary>How rough it is on planes and helicopters: the drag, the blows and how many blow up. 0 leaves them alone.</summary>
        internal static double Aircraft = 1;
        /// <summary>How loud the wind is, and how far it carries.</summary>
        internal static double Sound = 1, Hearing = 1;
        /// <summary>How loud the mod's own low rumble and its air raid sirens are.</summary>
        internal static double Rumble = 1, Sirens = 1;
        /// <summary>How loud the goo's own sounds are; its alarm goes by <see cref="Sirens"/>.</summary>
        internal static double GooSound = 1;
        /// <summary>How long the warning before a tornado forms is.</summary>
        internal static double Warning = 1;
        /// <summary>How long the sirens stay quiet after they've sounded.</summary>
        internal static double SirenPause = 1;
        internal static double Bangs = 1, Shake = 1;
        /// <summary>How long it stays before it may die, and how soon its path leads off the map.</summary>
        internal static double Lifetime = 1;
        /// <summary>Seconds of buildup and ending; how fast it travels; how far off it starts.</summary>
        internal static double Buildup = 1, Ending = 1, Speed = 1, Distance = 1;
        /// <summary>Flying junk, and the dust and bits.</summary>
        internal static double Props = 1, Debris = 1;
        /// <summary>The water torn up where a tornado stands on water.</summary>
        internal static double Spout = 1;
        /// <summary>1 keeps the storm's look out of buildings, 0 shows it everywhere.</summary>
        internal static double Rooms = 1;
        /// <summary>How many real things it may hold.</summary>
        internal static double Objects = 1;
        /// <summary>A tsunami's front over the open sea and over land: metres a second, not multipliers.</summary>
        internal static double TsunamiSea = 60, TsunamiLand = 28;
        /// <summary>The least and the most they can be set to.</summary>
        internal const float TsunamiSeaLeast = 26, TsunamiSeaMost = 80, TsunamiLandLeast = 20, TsunamiLandMost = 40;
        /// <summary>How easily a tsunami rolls boats over.</summary>
        internal static double TsunamiRoll = 1;
        /// <summary>How strongly a tsunami's water pulls everything along.</summary>
        internal static double TsunamiCurrent = 1;
        /// <summary>The flood's floating things: a tier 0 to 3, or -1 by the frame times; the current; the cars' lean.</summary>
        internal static double FloatTier = -1, FloatCurrent = 1, FloatLean = 1;
        /// <summary>What a flood leaves: the number of stains and bits, and how much faster it is cleaned up.</summary>
        internal static double Mess = 1, Clean = 1;
    }
}
