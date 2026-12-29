namespace Disasters.Goo
{
    internal static class GooTexts
    {
        internal const string Button = "Goo leak";
        internal const string Help = "The power plant spits green goo over the island";
        internal const string StartHelp = "The alarm first, then it sputters";
        internal static string Warning(string from) => $"The power plant is leaking! Goo on a {from} wind!";
        internal const string CalledOff = "The goo leak is called off";
        internal const string Ending = "The goo leak is ending";
        internal const string Friend = "The goo leak is ending: not in online games yet";
        internal const string Error = "The goo leak stopped after an error";
        internal const string Joined = "The power plant is leaking goo";
        internal const string Running = "One goo leak is enough";
        internal const string Dried = "The goo has dried up";
        internal const string Avoid = "Goo on the ground! Don't step or drive in it";
        internal const string Other = "Not while another disaster is here";
        internal static readonly string[] SizeNames = { "A splutter", "A leak", "A big leak" };
    }
}
