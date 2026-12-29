namespace Disasters.Tsunami
{
    /// <summary>Every text of the tsunami that a player reads; what it shares with the flood is in the flood's.</summary>
    internal static class TsunamiTexts
    {
        /// <param name="from">The side it comes from, degrees.</param>
        internal static string Warning(double from) => $"Tsunami from the {Side(from)}! The sea pulls back. Get to high ground!";
        internal const string Over = "The tsunami is over";
        internal const string Ending = "The tsunami is ending";
        internal const string CalledOff = "The tsunami is called off";
        internal const string Friend = "The tsunami is ending: not in online games yet";
        internal const string FriendInWarning = "The tsunami is called off: not in online games yet";
        internal const string Error = "The tsunami stopped after an error";
        internal const string NoTsunami = "No tsunami: ";
        internal const string Off = "Tsunamis are off in this world";
        internal const string Job = "The tsunami goes on. This job may fail";
        internal const string Joined = "A tsunami is flooding the island. Get to high ground";

        internal const string Button = "Tsunami";
        internal const string Help = "A great wave from the sea";
        internal const string StartHelp = "Sirens first, then the wave";
        internal const string HeightHelp = "How high the water gets";

        internal const string QuestionTitle = "Summon a tsunami?";
        internal const string Question = "Someone is on a job. The water can make it fail.";
        internal const string Start = "Start the tsunami";

        private static readonly string[] Compass = { "north", "east", "south", "west" };

        internal static string Side(double from) => Compass[(int)(from / 90 + 0.5) % 4];

        internal static string SizeName(TsunamiSize size) =>
            size == TsunamiSize.Beach ? "Beach (small)" : size == TsunamiSize.Farm ? "Farm (big)" : "City (medium)";
    }
}
