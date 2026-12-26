using System;

namespace Disasters.Flood
{
    /// <summary>Every text of the flood that a player reads.</summary>
    internal static class FloodTexts
    {
        internal const string WarningSirens = "Sirens! A flood is coming. Get to high ground";
        internal const string WarningQuiet = "The sea is about to rise. Get to high ground";
        internal const string High = "The water stops rising";
        internal const string Fall = "The storm is over. The water is going down";
        /// <summary>With a tornado still live, or in the game's own storm, the storm isn't over.</summary>
        internal const string FallInStorm = "The water is going down";
        internal const string Over = "The flood is over";
        internal const string Ending = "The flood is ending";
        internal const string CalledOff = "The flood is called off";
        internal const string Friend = "The flood is ending: not in online games yet";
        internal const string FriendInWarning = "The flood is called off: not in online games yet";
        internal const string Error = "The flood stopped after an error";
        internal const string NoFlood = "No flood: ";
        internal const string Tired = "You're getting tired. Hold on to something or climb out";
        internal const string Spent = "You can't swim much longer!";
        internal const string Job = "The flood goes on. This job may fail";
        internal const string Joined = "The island is flooding. Get to high ground";

        internal const string AgainSirens = "Sirens! The water will rise again. Get to high ground";
        internal const string Again = "The water will rise again. Get to high ground";
        internal const string Lower = "The water goes down, but not all the way";
        internal const string GoesOnHelp = "It goes on from the water's level now";

        internal const string Button = "Summon flood";
        internal const string TornadoBeside = "With the flood on, a slow PC may stutter";

        internal const string QuestionTitle = "Summon a flood?";
        internal const string Question = "Someone is on a job. The water can make it fail.";
        internal const string QuestionMountain = "Someone is on a job. The whole island goes under, so it can fail.";
        internal const string Start = "Start the flood";
        internal const string NotNow = "Not now";

        internal const string ModOff = "Disasters is off in this world";
        internal const string NotIsland = "Only on the island";
        internal const string Off = "Floods are off in this world";
        internal const string Failed = "The flood stopped after an error. Load the world again to try again";
        internal const string NoMap = "The map of the sea bed didn't load";
        internal const string Already = "Wait until the water goes down";
        internal const string Clearing = "The last flood is still being cleared up";
        internal const string NoPosition = "Wait until you are in the world";
        internal const string Dead = "Wait until you are back on your feet";
        internal const string Cutscene = "Not during a cutscene";

        /// <summary>A flood's size by the place it reaches, on the summon page and in the world's settings. A world not yet
        /// carried over may still hold Small.</summary>
        internal static string SizeName(FloodSize size) =>
            size == FloodSize.Random ? "Random" : size == FloodSize.Beach ? "Beach (small)" : size == FloodSize.Big ? "Farm (big)"
            : size == FloodSize.Mountain ? "Mountain (huge)" : "City (medium)";

        /// <summary>The button's help. The minutes go by the "Flood length" setting.</summary>
        internal static string Help(double length)
        {
            var plan = new FloodPlan(0, FloodSize.Small, length);
            var minutes = Math.Max(1, Math.Round((plan.Begins(FloodPhase.High) - FloodPlan.Warning) / 60, MidpointRounding.AwayFromZero));
            return $"A minute of warning, then the sea rises for {minutes} minutes and falls for {minutes}. Stop all ends it sooner";
        }
    }
}
