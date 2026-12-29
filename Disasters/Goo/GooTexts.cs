namespace Disasters.Goo
{
    internal static class GooTexts
    {
        internal const string Button = "Power plant meltdown";
        internal const string Help = "The power plant spits green goo over the island";
        internal const string StartHelp = "The alarm first, then it sputters";
        internal static string Warning(string from) => $"Power plant meltdown! Goo on a {from} wind!";
        internal const string CalledOff = "The meltdown is called off";
        internal const string Ending = "The meltdown is ending";
        internal const string Friend = "The meltdown is ending: not in online games yet";
        internal const string Error = "The meltdown stopped after an error";
        internal const string Joined = "The power plant is melting down";
        internal const string Running = "One meltdown is enough";
        internal const string Dried = "The goo has dried up";
        internal const string Avoid = "Goo on the ground! Don't step or drive in it";
        internal const string Grab = "Grab a green mop and wipe up the goo! Don't step in it";
        internal const string NoMops = "The goo will dry up by itself. Don't step in it";
        internal const string Bar = "Cleanup progress";
        internal const string Trucks = "The power plant's clean-up trucks are here! Grab a hose";
        internal static string TruckAt(int metres, string side) => $"The power plant's clean-up truck is {metres} m to the {side}! Grab a hose";
        internal const string AllClean = "All clean!";
        internal static string Cleaned(int percent) => $"All clean! You cleaned {percent}%";
        internal static string Pop(int percent) => $"+{percent}% cleaned up!";
        internal const string Other = "Not while another disaster is here";
        internal static readonly string[] SizeNames = { "A small one", "A meltdown", "A big meltdown" };
    }
}
