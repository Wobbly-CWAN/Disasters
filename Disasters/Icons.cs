using ModdingToolkit;

namespace Disasters
{
    /// <summary>
    /// The icons of the mods menu's entries: every entry has one. Our own drawings, from Icons/*.svg (Icons/export.sh makes the
    /// PNGs). The game's tornado pictures are clothes, and its red cross isn't sure to be loaded, so none of its sprites are used.
    /// </summary>
    internal static class Icons
    {
        internal static readonly ModIcon Root = Own("disasters.png");
        internal static readonly ModIcon Tornado = Own("tornado.png");
        internal static readonly ModIcon Supertornado = Own("supertornado.png");
        internal static readonly ModIcon Flood = Own("flood.png");
        internal static readonly ModIcon Tsunami = Own("tsunami.png");
        internal static readonly ModIcon Goo = Own("goo.png");
        internal static readonly ModIcon Stop = Own("stop.png");
        // The rows of the summon pages.
        internal static readonly ModIcon Start = Own("start.png");
        internal static readonly ModIcon Height = Own("height.png");
        internal static readonly ModIcon Mountain = Own("mountain.png");
        internal static readonly ModIcon Waves = Own("waves.png");
        internal static readonly ModIcon Rise = Own("rise.png");
        internal static readonly ModIcon Clock = Own("clock.png");
        internal static readonly ModIcon Size = Own("size.png");
        internal static readonly ModIcon Count = Own("count.png");
        internal static readonly ModIcon Normal = Own("normal.png");

        private static ModIcon Own(string file) => ModIcon.FromResource(typeof(Icons).Assembly, file);
    }
}
