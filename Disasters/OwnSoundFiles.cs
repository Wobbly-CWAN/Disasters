namespace Disasters
{
    /// <summary>Which recordings there are, and which of them are loops. No Unity types.</summary>
    internal static partial class OwnSounds
    {
        /// <summary>Their places in the list; of a group, the first one's.</summary>
        internal const int Siren = 0, Rumble = 3, Alarm = 5,
            Gurgle = 6, Strain = 7, Burp = 8, Blow = 10, Burst = 11, GooRumble = 14, Fall = 15, SplatSmall = 16, SplatMedium = 19,
            SplatBig = 22, Splash = 26, Step = 28, Car = 34, Mop = 36, Bubble = 39,
            Pop = 40, Pops = 12;

        internal static readonly string[] Files =
        {
            "siren-a.ogg", "siren-b.ogg", "siren-c.ogg", "rumble-a.ogg", "rumble-b.ogg", "alarm-a.ogg",
            "goo-gurgle.ogg", "goo-strain.ogg", "goo-burp-a.ogg", "goo-burp-b.ogg", "goo-blow.ogg",
            "goo-burst-a.ogg", "goo-burst-b.ogg", "goo-burst-c.ogg", "goo-rumble.ogg", "goo-fall.ogg",
            "goo-splat-s-a.ogg", "goo-splat-s-b.ogg", "goo-splat-s-c.ogg",
            "goo-splat-m-a.ogg", "goo-splat-m-b.ogg", "goo-splat-m-c.ogg",
            "goo-splat-b-a.ogg", "goo-splat-b-b.ogg", "goo-splat-b-c.ogg", "goo-splat-b-d.ogg",
            "goo-splash-a.ogg", "goo-splash-b.ogg",
            "goo-step-a.ogg", "goo-step-b.ogg", "goo-step-c.ogg", "goo-step-d.ogg", "goo-step-e.ogg", "goo-step-f.ogg",
            "goo-car-a.ogg", "goo-car-b.ogg", "goo-mop-a.ogg", "goo-mop-b.ogg", "goo-mop-c.ogg", "goo-bubble.ogg",
            "goo-pop-1.ogg", "goo-pop-2.ogg", "goo-pop-3.ogg", "goo-pop-4.ogg", "goo-pop-5.ogg", "goo-pop-6.ogg",
            "goo-pop-7.ogg", "goo-pop-8.ogg", "goo-pop-9.ogg", "goo-pop-10.ogg", "goo-pop-11.ogg", "goo-pop-12.ogg",
        };

        internal static bool Loops(int sound) => sound <= Alarm || sound == GooRumble || sound == Bubble;
    }
}
